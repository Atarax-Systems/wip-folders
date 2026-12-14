"""Construye un video: narración (audio/*.wav), animación (Chromium, fotograma a fotograma) y música.

    python construir.py <carpeta>               todo; carpeta: 90s, 90s-en, historia, historia-en o live
    python construir.py <carpeta> --vista [t…]  solo unos fotogramas de prueba en <carpeta>/vista/
    python construir.py <carpeta> --audio       solo la mezcla de audio (<carpeta>/audio/mezcla.wav)

Cada carpeta tiene guion.json, animacion.html, audio/ y config.json:
    {"salida": "../videos/nombre.mp4", "total": 90}    total: duración fija en segundos, o null para la natural de la narración
Sin narración ni música ("audio": false en config.json), cada escena dura lo que dice su "dur" en guion.json y no hace
falta audio/.
"""
import json, math, subprocess, sys, wave
from pathlib import Path

RAIZ = Path(__file__).resolve().parent
AQUI = RAIZ
FPS = 30
TOTAL = 90.0
PAUSA_ANTES, MIN_COLA = 0.4, 1.6      # segundos antes de la voz y mínimos después


def duracion_wav(p):
    with wave.open(str(p)) as w:
        return w.getnframes() / w.getframerate()


def linea_de_tiempo(total=None, con_audio=True):
    global TOTAL
    guion = json.loads((AQUI / "guion.json").read_text(encoding="utf-8"))
    if not con_audio:
        t = 0.0
        for e in guion:
            e.update(inicio=round(t, 3), voz=0)
            t += e["dur"]
        TOTAL = float(total) if total else t
        (AQUI / "timeline.js").write_text("window.TIMELINE = " + json.dumps(guion, ensure_ascii=False, indent=1) + ";\n", encoding="utf-8")
        return guion
    for e in guion:
        e["vozDur"] = round(duracion_wav(AQUI / "audio" / f"{e['id']}.wav"), 3)
    base = [e["vozDur"] + PAUSA_ANTES + MIN_COLA for e in guion]
    # Sin duración fija: la natural, con un segundo de aire por escena, redondeada al segundo.
    TOTAL = float(total) if total else float(math.ceil(sum(base) + len(guion)))
    sobra = TOTAL - sum(base)
    assert sobra >= 0, f"La narración no cabe en {TOTAL}s (faltan {-sobra:.1f}s)"
    # lo que sobra: la mitad al cierre, el resto repartido
    extra = [sobra * 0.5 / (len(guion) - 1)] * (len(guion) - 1) + [sobra * 0.5]
    t = 0.0
    for e, b, x in zip(guion, base, extra):
        e.update(inicio=round(t, 3), dur=round(b + x, 3), voz=PAUSA_ANTES)
        t += b + x
    (AQUI / "timeline.js").write_text("window.TIMELINE = " + json.dumps(guion, ensure_ascii=False, indent=1) + ";\n", encoding="utf-8")
    return guion


def fotogramas(tiempos, salida_ffmpeg=None, carpeta=None):
    from playwright.sync_api import sync_playwright
    with sync_playwright() as p:
        nav = p.chromium.launch(channel="chrome")
        pag = nav.new_page(viewport={"width": 1920, "height": 1080})
        pag.goto((AQUI / "animacion.html").as_uri())
        pag.wait_for_function("window.render && document.fonts.status === 'loaded'")
        pag.wait_for_timeout(300)
        for i, t in enumerate(tiempos):
            pag.evaluate(f"render({t:.4f})")
            png = pag.screenshot(type="png")
            if salida_ffmpeg:
                salida_ffmpeg.stdin.write(png)
            else:
                (carpeta / f"t{t:05.1f}.png").write_bytes(png)
            if i % 150 == 0:
                print(f"  {t:5.1f}s", flush=True)
        nav.close()


def audio(guion):
    """Voces en su sitio + pista musical (musica.py) que baja sola cuando habla la voz."""
    import musica
    pista = musica.generar(TOTAL, AQUI / "audio" / "musica.wav")
    entradas, filtros = [], []
    for i, e in enumerate(guion):
        entradas += ["-i", str(AQUI / "audio" / f"{e['id']}.wav")]
        ms = int((e["inicio"] + e["voz"]) * 1000)
        filtros.append(f"[{i}:a]aresample=48000,adelay={ms}|{ms},apad[v{i}]")
    n = len(guion)
    entradas += ["-i", str(pista)]
    voces = ("".join(f"[v{i}]" for i in range(n)) + f"amix=inputs={n}:normalize=0,atrim=0:{TOTAL},volume=1.15,"
             "aformat=channel_layouts=stereo,asplit[voz][llave]")
    musica_f = (f"[{n}:a]volume=0.26[m0];"
                "[m0][llave]sidechaincompress=threshold=0.015:ratio=4:attack=60:release=600:makeup=1[mus]")
    filtros += [voces, musica_f, "[voz][mus]amix=inputs=2:normalize=0,alimiter=limit=0.89[out]"]
    salida = AQUI / "audio" / "mezcla.wav"
    subprocess.run(["ffmpeg", "-y", "-v", "error", *entradas, "-filter_complex", ";".join(filtros), "-map", "[out]",
                    "-t", str(TOTAL), str(salida)], check=True)
    return salida


def main():
    global AQUI
    args = sys.argv[1:]
    if not args or args[0].startswith("--") or not (RAIZ / args[0] / "config.json").exists():
        sys.exit("Indica la carpeta del video: python construir.py 90s | 90s-en | historia | historia-en | live")
    AQUI = (RAIZ / args.pop(0)).resolve()
    config = json.loads((AQUI / "config.json").read_text(encoding="utf-8"))
    con_audio = config.get("audio", True)
    guion = linea_de_tiempo(config.get("total"), con_audio)
    for e in guion:
        print(f"{e['id']:<9} {e['inicio']:6.2f}s  {e['dur']:5.2f}s")
    print(f"total     {TOTAL:6.2f}s")
    if "--vista" in args:
        carpeta = AQUI / "vista"
        carpeta.mkdir(exist_ok=True)
        tiempos = [float(x) for x in args[args.index("--vista") + 1:]] or [e["inicio"] + e["dur"] * 0.7 for e in guion]
        fotogramas(tiempos, carpeta=carpeta)
        return
    sonido = []
    if con_audio:
        mezcla = audio(guion)
        if "--audio" in args:
            print("Listo:", mezcla)
            return
        sonido = ["-i", str(mezcla), "-c:a", "aac", "-b:a", "192k", "-shortest"]
    destino = (AQUI / config["salida"]).resolve()
    destino.parent.mkdir(exist_ok=True)
    ff = subprocess.Popen(["ffmpeg", "-y", "-v", "error", "-f", "image2pipe", "-framerate", str(FPS), "-i", "-",
                           *sonido[:2], "-c:v", "libx264", "-preset", "slow", "-crf", "18", "-pix_fmt", "yuv420p",
                           *sonido[2:], "-movflags", "+faststart", str(destino)],
                          stdin=subprocess.PIPE)
    fotogramas([i / FPS for i in range(int(TOTAL * FPS))], salida_ffmpeg=ff)
    ff.stdin.close()
    ff.wait()
    print("Listo:", destino)


if __name__ == "__main__":
    main()
