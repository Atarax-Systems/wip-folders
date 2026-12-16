# WIP Folders

[English](README.en.md) · Español

Reúne en una sola ventana todas las listas de tareas guardadas en archivos `.wip` de una carpeta y sus subcarpetas. Cada `.wip` es texto simple, con casillas al estilo Markdown, que vive junto a los documentos a los que se refiere. WIP Folders los muestra como un árbol de carpetas y escribe cada cambio al instante en su archivo.

Está en español e inglés: sigue el idioma de Windows, y los botones **ES** / **EN**, junto a los del tema, lo cambian.

![WIP Folders mostrando las listas de ejemplo: carpetas a la izquierda y tareas con etiquetas y vencimientos](imagenes/captura-wip-folders.png)

## Descarga

**[⬇ Descargar WIP Folders para Windows](https://github.com/Atarax-Systems/wip-folders/releases/latest/download/WipFolders-Setup.exe)** (última versión, 2,5 MB)

Otras versiones y novedades: [Releases](https://github.com/Atarax-Systems/wip-folders/releases).

## Instalación

1. Abre `WipFolders-Setup.exe` con doble clic. Se instala solo para tu usuario, sin permisos de administrador.
2. Si Windows muestra **«Windows protegió su PC»**, pulsa **Más información** y luego **Ejecutar de todas formas**. El aviso aparece porque el instalador no tiene firma digital de pago; el código está aquí, a la vista.
3. Deja marcada la casilla **Copiar las listas de ejemplo** (recomendado): quedan en `Documentos\WIP Folders - ejemplo` y se abren al terminar.

Requiere Windows 10 u 11 con [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2), que ya viene con Windows 11.

Para desinstalar: Configuración → Aplicaciones → WIP Folders. Tus archivos `.wip` no se borran.

## Así se ve un .wip

```
# Proyecto Alfa #alfa
- [ ] Cerrar el diseño @ana !alta dd:2026-12-31
  > ana 2026-12-11: Falta la parte de pagos
  - [x] Definir los recursos
- [ ] Revisar [Plano](planos/plano.pdf)
```

- `@persona`, `#proyecto`, `!prioridad`: etiquetas; un clic filtra por ellas.
- `dd:2026-12-31`: vencimiento. Se puede enviar a Google Calendar.
- Un archivo con `(wip …)` en el nombre, como `Informe (wip revisar dd-2026-12-31).docx`, aparece en la lista con sus etiquetas y su fecha.

## Para asistentes de IA

[`SKILL.md`](skill/wip-folders/SKILL.md) enseña el formato `.wip` a un asistente de IA, para que pueda leer tus listas, agregar tareas o decirte qué vence. Al instalar queda en `%LOCALAPPDATA%\Programs\WipFolders\skill\wip-folders`; el instalador no la activa en ningún asistente.

- **Claude Code:** copia la carpeta `wip-folders` en `.claude\skills` de tu usuario o de tu proyecto.
- **Otros asistentes:** agrega el archivo a sus instrucciones o adjúntalo a la conversación.

## Documentación

- [Manual](https://atarax-systems.github.io/wip-folders/manual-wip-folders.html) · [English](https://atarax-systems.github.io/wip-folders/manual-wip-folders-en.html)
- [Cheat sheet (PDF)](https://atarax-systems.github.io/wip-folders/cheat-sheet-wip-folders.pdf) · [English](https://atarax-systems.github.io/wip-folders/cheat-sheet-wip-folders-en.pdf)
- [Conectar Google Calendar](GOOGLE-CALENDAR.md)

## Compilar desde el código

Con el SDK de .NET y PowerShell 7:

```powershell
pwsh -File fuente\construir.ps1
```

Compila `WipFolders.exe` y lo instala en este equipo. Para generar el instalador, con [Inno Setup 6](https://jrsoftware.org/isinfo.php):

```powershell
ISCC.exe fuente\instalador.iss
```

El instalador queda en `instalador\WipFolders-Setup.exe`. Al publicar una versión, súbelo con ese mismo nombre al release: el enlace de descarga apunta siempre al último.

## Licencia

Código abierto con licencia [MIT](LICENSE): puedes usarlo, modificarlo y distribuirlo, manteniendo el aviso de autoría.
