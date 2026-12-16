# WIP Folders

English · [Español](README.md)

Gathers every task list stored in `.wip` files in a folder and its subfolders into a single window. Each `.wip` is plain text with Markdown-style checkboxes, kept right next to the documents it refers to. WIP Folders shows them as a folder tree and writes every change to its file instantly.

The app is in English and Spanish: it follows your Windows language, and the **ES** / **EN** buttons next to the theme buttons switch it.

![WIP Folders showing the sample lists: folders on the left, tasks with tags and due dates](imagenes/screenshot-wip-folders.png)

## Download

**[⬇ Download WIP Folders for Windows](https://github.com/Atarax-Systems/wip-folders/releases/latest/download/WipFolders-Setup.exe)** (latest version, 2.5 MB)

Other versions and release notes: [Releases](https://github.com/Atarax-Systems/wip-folders/releases).

## Installation

1. Double-click `WipFolders-Setup.exe`. It installs for your user only, without administrator rights. The installer and the app follow your Windows language (English or Spanish).
2. If Windows shows **"Windows protected your PC"**, click **More info** and then **Run anyway**. The warning appears because the installer has no paid digital signature; the source code is right here for anyone to check.
3. Leave **Copy the sample lists** checked (recommended): they go to `Documents\WIP Folders - ejemplo` and open when setup finishes. The samples are in Spanish.

Requires Windows 10 or 11 with [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2), which ships with Windows 11.

To uninstall: Settings → Apps → WIP Folders. Your `.wip` files are not deleted.

## What a .wip looks like

```
# Project Alpha #alpha
- [ ] Finish the design @ana !alta dd:2026-12-31
  > ana 2026-12-11: Payments part still missing
  - [x] Define the resources
- [ ] Review [Plan](plans/plan.pdf)
```

- `@person`, `#project`, `!priority`: tags; one click filters by them. Priorities are `!alta`, `!media`, `!baja` (or `!high`, `!medium`, `!low`).
- `dd:2026-12-31`: due date. It can be sent to Google Calendar.
- A file with `(wip …)` in its name, such as `Report (wip review dd-2026-12-31).docx`, appears in the list with its tags and due date.

## For AI assistants

[`SKILL.md`](skill/wip-folders/SKILL.md) (in Spanish) teaches the `.wip` format to an AI assistant, so it can read your lists, add tasks or tell you what is due. Setup places it in `%LOCALAPPDATA%\Programs\WipFolders\skill\wip-folders`; it does not enable it in any assistant.

- **Claude Code:** copy the `wip-folders` folder into `.claude\skills` in your user folder or your project.
- **Other assistants:** add the file to their instructions or attach it to the conversation.

## Documentation

- [Manual](https://atarax-systems.github.io/wip-folders/manual-wip-folders-en.html)
- [Cheat sheet (PDF)](https://atarax-systems.github.io/wip-folders/cheat-sheet-wip-folders-en.pdf)
- [Connecting Google Calendar](GOOGLE-CALENDAR.md) (in Spanish)

## Building from source

With the .NET SDK and PowerShell 7:

```powershell
pwsh -File fuente\construir.ps1
```

This builds `WipFolders.exe` and installs it on this computer. To build the installer, with [Inno Setup 6](https://jrsoftware.org/isinfo.php):

```powershell
ISCC.exe fuente\instalador.iss
```

The installer is written to `instalador\WipFolders-Setup.exe`. When publishing a version, upload it to the release under that same name: the download link always points to the latest one.

## License

Open source under the [MIT](LICENSE) license: you may use, modify and distribute it, keeping the copyright notice.
