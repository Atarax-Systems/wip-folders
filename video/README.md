# Videos de WIP Folders

```
video/
  videos/          los videos terminados
    wip-folders-90s.mp4        explicativo, 90 s, español
    wip-folders-90s-en.mp4     explicativo, 90 s, inglés
    wip-folders-historia.mp4   historia (crear un .wip y abrirlo), español
    wip-folders-story-en.mp4   historia, inglés
    wip-folders-live.mp4       cómo usarlo, con capturas reales del programa, sin audio
  90s/  90s-en/  historia/  historia-en/
                   un video cada una: guion.json, animacion.html, config.json, audio/
  live/            el video con capturas reales: guion.json, animacion.html, config.json,
                   capturas.py (hace las capturas), demo/ (la carpeta de ejemplo), capturas/
  construir.py     arma el video (fotogramas + voz + música, o solo fotogramas)
  voz.py           genera la narración con edge-tts
  musica.py        sintetiza la música de fondo
  muestras.py      muestras de pronunciación de «WIP» (muestras/)
  logo.png
```

## Regenerar un video

```
python voz.py historia                  narración (solo si cambió el guion; necesita internet)
python voz.py historia --solo cierre    solo algunas escenas
python construir.py historia            video completo en videos/
python construir.py historia --vista 12 30   fotogramas de prueba en historia/vista/
```

- `guion.json`: `texto` es el subtítulo; `habla` es lo que se lee en voz alta («Uip», «Whip», «dot whip»…).
- `config.json`: `salida`, `total` (segundos fijos, o `null` para la duración de la narración), `voz` y `velocidad`.
  Con `"audio": false` no hay narración ni música: cada escena dura su `dur` de `guion.json`.

## Video «live»

```
python live/capturas.py                 capturas nuevas (abre WipFolders.exe con live/demo y lo maneja solo)
python construir.py live                video completo en videos/wip-folders-live.mp4
```

Las capturas se rehacen solo si cambió la página o el programa. `capturas.py` usa la copia portátil del programa en
`C:\Users\Public\Documents\Mis proyectos` y la borra al terminar: no toca la copia instalada ni sus preferencias.
- Requiere Python con `playwright`, `edge-tts`, `numpy` y `scipy`, además de Chrome y ffmpeg.
