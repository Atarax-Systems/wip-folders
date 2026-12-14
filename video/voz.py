"""Narración con una voz neuronal de Microsoft (edge-tts): un .wav por escena en audio/, a partir del campo «habla» de guion.json.

    python voz.py <carpeta> [voz]     carpeta: 90s, 90s-en, historia o historia-en; voz: python -m edge_tts --list-voices
    python voz.py historia es-CL-CatalinaNeural
    python voz.py historia --solo cierre    solo esas escenas

La voz y la velocidad por omisión salen de config.json de la carpeta: {"voz": "...", "velocidad": "+8%"}.

Necesita internet: el texto se envía al servicio de voz de Microsoft.
"""
import asyncio, json, subprocess, sys
from pathlib import Path

import edge_tts

RAIZ = Path(__file__).resolve().parent
ARGS = sys.argv[1:]
if not ARGS or not (RAIZ / ARGS[0] / "guion.json").exists():
    sys.exit("Indica la carpeta del video: python voz.py 90s | 90s-en | historia | historia-en")
AQUI = (RAIZ / ARGS.pop(0)).resolve()
CONFIG = json.loads((AQUI / "config.json").read_text(encoding="utf-8")) if (AQUI / "config.json").exists() else {}
SOLO = ARGS[ARGS.index("--solo") + 1:] if "--solo" in ARGS else []
ARGS = ARGS[:ARGS.index("--solo")] if "--solo" in ARGS else ARGS
VOZ = ARGS[0] if ARGS else CONFIG.get("voz", "es-MX-DaliaNeural")
VELOCIDAD = CONFIG.get("velocidad", "+8%")


async def main():
    guion = json.loads((AQUI / "guion.json").read_text(encoding="utf-8"))
    for e in guion:
        if SOLO and e["id"] not in SOLO:
            continue
        mp3 = AQUI / "audio" / f"{e['id']}.mp3"
        await edge_tts.Communicate(e.get("habla", e["texto"]), VOZ, rate=VELOCIDAD).save(str(mp3))
        # A .wav, sin el silencio del principio y del final.
        recorte = "silenceremove=start_periods=1:start_threshold=-50dB,areverse,silenceremove=start_periods=1:start_threshold=-50dB,areverse"
        subprocess.run(["ffmpeg", "-y", "-v", "error", "-i", str(mp3), "-af", recorte, "-ar", "48000", "-ac", "1",
                        str(AQUI / "audio" / f"{e['id']}.wav")], check=True)
        mp3.unlink()
        print(e["id"], "listo")


asyncio.run(main())
