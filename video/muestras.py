"""Muestras de pronunciación de WIP: video/muestras/opciones.mp3 (cada opción precedida de su número)."""
import asyncio, subprocess
from pathlib import Path
import edge_tts
AQUI = Path(__file__).resolve().parent / "muestras"
FRASE = "{} Folders parte de una idea simple. Un archivo punto {} es texto plano."
OPCIONES = [("es-MX-DaliaNeural", "Uip", "uip"), ("es-MX-DaliaNeural", "Wip", "wip"),
            ("es-MX-DaliaNeural", "Huip", "huip"), ("es-MX-DaliaNeural", "Whip", "whip"),
            ("es-US-PalomaNeural", "Wip", "wip"), ("en-US-AvaMultilingualNeural", "WIP", "WIP")]
async def main():
    partes = []
    for i, (voz, a, b) in enumerate(OPCIONES, 1):
        n, f = AQUI / f"n{i}.mp3", AQUI / f"o{i}.mp3"
        await edge_tts.Communicate(f"Opción {i}.", "es-MX-JorgeNeural").save(str(n))
        await edge_tts.Communicate(FRASE.format(a, b), voz, rate="+8%").save(str(f))
        partes += [n, f]
    lista = AQUI / "lista.txt"
    lista.write_text("".join(f"file '{p.name}'\n" for p in partes), encoding="utf-8")
    subprocess.run(["ffmpeg", "-y", "-v", "error", "-f", "concat", "-safe", "0", "-i", str(lista), "-af", "apad=pad_dur=0.3",
                    "-ar", "48000", str(AQUI / "opciones.mp3")], check=True)
    for p in partes + [lista]: p.unlink()
asyncio.run(main())
