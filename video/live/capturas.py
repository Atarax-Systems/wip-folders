"""Capturas reales de WIP Folders para el video «live».

    python capturas.py

Copia demo/ a «C:\\Users\\Public\\Documents\\Mis proyectos», junto con WipFolders.exe y wip-folders.html (modo
portátil: no toca la carpeta ni las preferencias de la copia instalada). Abre el programa con la depuración remota de
WebView2, lo maneja con Playwright y guarda en capturas/ una imagen por paso, y en capturas.json y capturas.js los
recuadros de lo que importa en cada una (en píxeles de la imagen). Al final cierra el programa y borra la carpeta.
Requiere Windows y Python con playwright.
"""
import base64, json, os, shutil, subprocess, time, urllib.request
from pathlib import Path
from playwright.sync_api import sync_playwright

AQUI = Path(__file__).resolve().parent
RAIZ = AQUI.parent.parent
SALIDA = AQUI / "capturas"
PUERTO = 9333 + int(time.time()) % 500       # uno nuevo cada vez, por si quedó otro WebView2 abierto
ANCHO, ALTO, ESCALA = 1760, 990, 2            # vista CSS; la imagen sale de 3520 × 1980, nítida al acercarse
DIALOGO_PS = AQUI / "ventana.ps1"


MARCA = ".wip-folders-live"       # señal de que la carpeta la creó este script (empieza por punto: no se lista)


def preparar():
    # En Acceso público: la ruta que muestran los cuadros del programa no lleva el nombre del usuario.
    carpeta = Path(os.environ.get("PUBLIC", r"C:\Users\Public")) / "Documents" / "Mis proyectos"
    borrar(carpeta)
    shutil.copytree(AQUI / "demo", carpeta)
    (carpeta / MARCA).write_text("")
    for f in ("WipFolders.exe", "wip-folders.html"):
        shutil.copy2(RAIZ / f, carpeta / f)
    return carpeta


def borrar(carpeta):
    if not carpeta.exists():
        return
    if not (carpeta / MARCA).exists():
        raise SystemExit(f"{carpeta} ya existe y no es de este script: no se toca.")
    for _ in range(20):                 # WebView2 tarda en soltar sus archivos
        shutil.rmtree(carpeta, ignore_errors=True)
        if not carpeta.exists():
            return
        time.sleep(0.5)
    raise SystemExit(f"No se pudo borrar {carpeta}.")


def esperar_puerto():
    for _ in range(60):
        try:
            urllib.request.urlopen(f"http://127.0.0.1:{PUERTO}/json", timeout=1)
            return
        except OSError:
            time.sleep(0.5)
    raise SystemExit("WebView2 no abrió el puerto de depuración.")


class Camara:
    def __init__(self, pg, cdp):
        self.pg, self.cdp, self.datos = pg, cdp, {}
        # Píxeles de la imagen por píxel CSS (el zoom de 110 % del programa achica la vista CSS).
        self.escala = ANCHO * ESCALA / pg.evaluate("innerWidth")

    def caja(self, objetivo):
        if isinstance(objetivo, str):
            objetivo = self.pg.locator(objetivo)
        b = objetivo.bounding_box() if hasattr(objetivo, "as_element") else objetivo.first.bounding_box()
        return [round(v * self.escala, 1) for v in (b["x"], b["y"], b["width"], b["height"])] if b else None

    def foto(self, nombre, **objetivos):
        self.pg.wait_for_timeout(450)
        self.pg.mouse.move(-10, -10) if nombre.endswith("_") else None
        # Por CDP: la captura de Playwright sale a escala CSS en WebView2.
        png = self.cdp.send("Page.captureScreenshot", {"format": "png"})["data"]
        (SALIDA / f"{nombre.rstrip('_')}.png").write_bytes(base64.b64decode(png))
        self.datos[nombre.rstrip('_')] = {k: self.caja(v) for k, v in objetivos.items()}
        print("  ", nombre.rstrip('_'))


EDICION = "#arbol input:not([type=checkbox])"     # el campo con que se edita una tarea en el lugar


def menu(pg, loc):
    """Clic derecho hasta que se abre el menú: la página lo cierra si la ventana pierde el foco."""
    for _ in range(6):
        loc.click(button="right")
        pg.wait_for_timeout(250)
        if pg.locator(".menu").count():
            return
    raise RuntimeError("El menú no se abrió.")


def escribir(pg, texto):
    """Letra por letra, como al teclear. (keyboard.type llega dos veces a WebView2.)"""
    for c in texto:
        pg.keyboard.insert_text(c)
        pg.wait_for_timeout(35)


def centrar(pg, loc):
    """Lleva la fila al centro de la vista. La página vuelve a dibujar filas al guardar: se reintenta."""
    for _ in range(10):
        try:
            loc.evaluate("e => e.scrollIntoView({block: 'center'})")
            pg.wait_for_timeout(250)
            return
        except Exception:
            pg.wait_for_timeout(300)
    raise RuntimeError("No se pudo mostrar la fila.")


def fila_tarea(pg, texto):
    return pg.locator(".fila.f-tarea", has_text=texto).first


def guion(pg, cam):
    pg.wait_for_selector(".fila.f-tarea")
    # Que se vean las completadas: así se nota lo que se marca.
    if pg.is_checked("#ocultarHechas"):
        pg.click("#ocultarHechas")
    pg.mouse.move(-10, -10)
    cam.foto("inicio_", lateral="#lateral", arbol="#arbol", stats="#stats", chips="#chips", buscar="#buscar",
             google="#btnGoogle", tags="#btnTags", releer="#btnReleer", tema="#tema")

    # Panel de carpetas
    alfa = pg.locator("#lateral .l-fila", has_text="Proyecto Alfa").first
    cam.foto("panel_antes", fila=alfa)
    alfa.click()
    cam.foto("panel_despues", fila=alfa, arbol="#arbol")
    pg.locator("#lateral .l-fila", has_text="Mis proyectos").first.click()

    # Vencimientos
    venc = pg.locator("#chips .chip.vencidas")
    cam.foto("vencidas_antes", chip=venc)
    venc.click()
    cam.foto("vencidas_despues", chip=venc, arbol="#arbol")
    venc.click()

    # Buscar
    pg.click("#buscar")
    escribir(pg, "@ana")
    cam.foto("buscar", buscar="#buscar", arbol="#arbol")
    pg.fill("#buscar", "")
    pg.keyboard.press("Escape")

    # Tags
    pg.click("#btnTags")
    cam.foto("tags", boton="#btnTags", dialogo="#dlgTags form")
    pg.keyboard.press("Escape")

    # Marcar una tarea
    t = fila_tarea(pg, "Enviar la cotización")
    centrar(pg, t)
    cam.foto("marcar_antes", casilla=t.locator("input"), fila=t)
    t.locator("input").click()
    cam.foto("marcar_despues", casilla=t.locator("input"), fila=t, aviso="#estado")

    # Editar en el lugar: doble clic, agregar un vencimiento escrito y Enter
    t = fila_tarea(pg, "Llevar el auto a la revisión")
    centrar(pg, t)
    h = t.element_handle()          # mientras se edita, el texto está en un campo: se sigue la fila misma
    t.locator(".texto").dblclick()
    t = h
    pg.keyboard.press("End")
    escribir(pg, " @diego dd:2026-12-27")
    cam.foto("editar", fila=EDICION)
    pg.keyboard.press("Enter")
    t = fila_tarea(pg, "Llevar el auto a la revisión")
    cam.foto("editado", fila=t)

    # Menú de una tarea
    t = fila_tarea(pg, "Comprar regalos de Navidad")
    menu(pg, t.locator(".texto"))
    cam.foto("menu_tarea", fila=t, menu=".menu")
    pg.locator(".menu button, .menu [role=menuitem]", has_text="vencimiento").first.click()
    cam.foto("calendario", fila=t, menu=".menu, .calendario, [class*=cal]")
    pg.locator("button.cal-atajo", has_text="+1 semana").first.click()
    pg.wait_for_timeout(300)
    if pg.locator("button.cal-atajo", has_text="Aplicar").count():
        pg.locator("button.cal-atajo", has_text="Aplicar").first.click()
    t = fila_tarea(pg, "Comprar regalos de Navidad")
    cam.foto("con_fecha_", fila=t)

    # Subtarea
    t = fila_tarea(pg, "Preparar la reunión de equipo")
    centrar(pg, t)
    menu(pg, t.locator(".texto"))
    t = t.element_handle()
    pg.locator(".menu button, .menu [role=menuitem]", has_text="Agregar subtarea").first.click()
    escribir(pg, "Reservar la sala")
    cam.foto("subtarea", fila=EDICION, madre=fila_tarea(pg, "Preparar la reunión de equipo"))
    pg.keyboard.press("Enter")
    pg.keyboard.press("Escape")

    # Archivos con «(wip)» en el nombre
    m = pg.locator(".fila.f-marcado").first
    centrar(pg, m)
    cam.foto("marcado_", fila=m, responder=fila_tarea(pg, "Responder"))
    menu(pg, m)
    cam.foto("marcado_menu", fila=m, menu=".menu")
    pg.keyboard.press("Escape")

    # Tema oscuro
    pg.evaluate("window.scrollTo(0, 0)")
    pg.click("#tema [data-tema=oscuro]")
    cam.foto("oscuro_", tema="#tema")
    pg.click("#tema [data-tema=auto]")


def dialogo(exe, args, nombre):
    """Abre un cuadro del programa (--tarea, --nuevo), lo fotografía con PrintWindow y lo cierra."""
    p = subprocess.Popen([str(exe), *args])
    try:
        subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(DIALOGO_PS),
                        "-Proceso", str(p.pid), "-Salida", str(SALIDA / f"{nombre}.png")], check=True)
        print("  ", nombre)
    finally:
        p.kill()


def cerrar_webview():
    """Al matar WipFolders.exe, sus procesos de WebView2 siguen vivos con el puerto abierto: se cierran también."""
    subprocess.run(["powershell", "-NoProfile", "-Command",
                    "Get-CimInstance Win32_Process -Filter \"Name='msedgewebview2.exe'\" | "
                    f"Where-Object {{ $_.CommandLine -match 'remote-debugging-port={PUERTO}' }} | "
                    "ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }"])


def main():
    SALIDA.mkdir(exist_ok=True)
    for f in SALIDA.glob("*.png"):
        f.unlink()
    carpeta = preparar()
    exe = carpeta / "WipFolders.exe"
    env = dict(os.environ, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=f"--remote-debugging-port={PUERTO}")
    app = subprocess.Popen([str(exe)], cwd=carpeta, env=env)
    try:
        esperar_puerto()
        with sync_playwright() as p:
            nav = p.chromium.connect_over_cdp(f"http://127.0.0.1:{PUERTO}")
            pg = next(x for c in nav.contexts for x in c.pages if "wip.example" in x.url)
            cdp = pg.context.new_cdp_session(pg)
            cdp.send("Emulation.setDeviceMetricsOverride", {"width": ANCHO, "height": ALTO, "deviceScaleFactor": ESCALA, "mobile": False})
            pg.reload()
            pg.wait_for_selector(".fila.f-tarea")
            print("   vista:", pg.evaluate("[innerWidth, innerHeight, devicePixelRatio]"))
            cam = Camara(pg, cdp)
            guion(pg, cam)
            cdp.send("Emulation.clearDeviceMetricsOverride")
    finally:
        app.kill()
        cerrar_webview()
    dialogo(exe, ["--tarea", "Revisar", str(carpeta / "Proyecto Alfa" / "Contrato.pdf")], "explorador_tarea")
    dialogo(exe, ["--nuevo", str(carpeta / "Personal")], "explorador_nuevo")
    borrar(carpeta)
    texto = json.dumps(cam.datos, ensure_ascii=False, indent=1)
    (SALIDA / "capturas.json").write_text(texto, encoding="utf-8")
    (SALIDA / "capturas.js").write_text("window.CAPTURAS = " + texto + ";\n", encoding="utf-8")       # para animacion.html
    print("Listo:", SALIDA)


if __name__ == "__main__":
    main()
