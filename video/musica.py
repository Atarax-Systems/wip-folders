"""Pista de fondo sintetizada: optimista, ~100 BPM, Re mayor (I–V–vi–IV).

Pad cálido + arpegio tipo marimba + bajo suave + percusión ligera, con reverberación.
Termina en un acorde de tónica que se apaga en el último segundo. Determinista (semilla fija).

Uso: generar(total_segundos, ruta_wav)   ·   python musica.py 78 prueba.wav
"""
import sys
import wave

import numpy as np
from scipy.signal import butter, fftconvolve, sosfilt

SR = 48000
BPM = 100
BEAT = 60 / BPM
BAR = 4 * BEAT
RNG = np.random.default_rng(7)


def hz(midi):
    return 440.0 * 2 ** ((midi - 69) / 12)


# Re – La – Si m – Sol  (raíz, tercera, quinta) en MIDI
ACORDES = [(62, 66, 69), (57, 61, 64), (59, 62, 66), (55, 59, 62)]


def env(n, a, r, sustain_until=None):
    """Envolvente lineal de ataque y salida (en muestras)."""
    e = np.ones(n)
    a = max(1, min(a, n))
    e[:a] = np.linspace(0, 1, a)
    if r > 0:
        r = min(r, n)
        e[-r:] *= np.linspace(1, 0, r)
    return e


def lp(x, f, orden=2):
    return sosfilt(butter(orden, f, "low", fs=SR, output="sos"), x)


def hp(x, f, orden=2):
    return sosfilt(butter(orden, f, "high", fs=SR, output="sos"), x)


def bp(x, f1, f2):
    return sosfilt(butter(2, [f1, f2], "band", fs=SR, output="sos"), x)


def sierra(f, n, armonicos=10):
    t = np.arange(n) / SR
    return sum(np.sin(2 * np.pi * f * k * t) / k for k in range(1, armonicos + 1))


def pad(notas, dur):
    n = int(dur * SR)
    izq, der = np.zeros(n), np.zeros(n)
    for m in list(notas) + [notas[0] - 12]:
        f = hz(m)
        izq += sierra(f * 0.997, n) + 0.6 * sierra(f * 1.004, n)
        der += sierra(f * 1.003, n) + 0.6 * sierra(f * 0.996, n)
    e = env(n, int(0.5 * SR), int(0.9 * SR))
    return lp(izq * e, 1100) * 0.06, lp(der * e, 1100) * 0.06


def marimba(f, dur=0.9):
    n = int(dur * SR)
    t = np.arange(n) / SR
    x = np.sin(2 * np.pi * f * t) + 0.25 * np.sin(2 * np.pi * f * 4.0 * t) * np.exp(-t * 30)
    x += 0.12 * np.sin(2 * np.pi * f * 2.0 * t)
    return x * np.exp(-t * 5.5) * env(n, int(0.004 * SR), int(0.02 * SR))


def bajo(f, dur):
    n = int(dur * SR)
    t = np.arange(n) / SR
    x = np.sin(2 * np.pi * f * t) + 0.3 * np.sin(2 * np.pi * 2 * f * t)
    return lp(x * env(n, int(0.01 * SR), int(0.15 * SR)) * (0.7 + 0.3 * np.exp(-t * 3)), 400)


def bombo():
    n = int(0.3 * SR)
    t = np.arange(n) / SR
    fase = 2 * np.pi * np.cumsum(45 + 80 * np.exp(-t * 35)) / SR
    return np.sin(fase) * np.exp(-t * 14)


def shaker():
    n = int(0.08 * SR)
    t = np.arange(n) / SR
    return hp(RNG.standard_normal(n), 6500) * np.exp(-t * 60)


def chasquido():
    n = int(0.18 * SR)
    t = np.arange(n) / SR
    return bp(RNG.standard_normal(n), 1200, 3500) * np.exp(-t * 28)


def reverb(x, segundos=2.2, semilla=1):
    n = int(segundos * SR)
    t = np.arange(n) / SR
    ir = np.random.default_rng(semilla).standard_normal(n) * np.exp(-t * 3.2)
    ir = lp(ir, 5000)
    ir /= np.sqrt(np.sum(ir ** 2))
    return fftconvolve(x, ir)[: len(x)]


def poner(buf, x, t, gan=1.0):
    i = int(t * SR)
    if i >= len(buf):
        return
    j = min(len(buf), i + len(x))
    buf[i:j] += gan * x[: j - i]


def generar(total, ruta):
    n = int(total * SR) + SR
    L = {k: np.zeros(n) for k in ("pad", "arp", "bajo", "perc")}
    R = {k: np.zeros(n) for k in ("pad", "arp", "bajo", "perc")}

    compases = max(2, int((total - 3.5) // BAR))   # el último compás es el acorde final
    # Arpegio en corcheas (índices sobre raíz/tercera/quinta + octavas)
    patron_a = [0, 2, 4, 2, 5, 2, 4, 3]
    patron_b = [0, 2, 4, 5, 6, 5, 4, 2]

    for c in range(compases):
        t0 = c * BAR
        final = c == compases - 1
        raiz, ter, qui = ACORDES[0] if final else ACORDES[c % 4]
        escala = [raiz, ter, qui, raiz + 12, ter + 12, qui + 12, raiz + 24]

        # Pad: cada acorde se solapa con el siguiente
        dur_pad = (total - t0 + 0.2) if final else BAR + 0.9
        pl, pr = pad((raiz, ter, qui), dur_pad)
        poner(L["pad"], pl, t0)
        poner(R["pad"], pr, t0)

        if final:
            # Golpe final: tónica en marimba, bajo y bombo, que resuenan hasta el fin
            for k, m in enumerate((raiz, qui, raiz + 12, ter + 12)):
                x = marimba(hz(m), 2.5)
                poner(L["arp"], x, t0 + k * 0.03, 0.30 if k % 2 else 0.22)
                poner(R["arp"], x, t0 + k * 0.03, 0.22 if k % 2 else 0.30)
            poner(L["bajo"], bajo(hz(raiz - 24), 3.0), t0, 0.35)
            poner(R["bajo"], bajo(hz(raiz - 24), 3.0), t0, 0.35)
            k = bombo()
            poner(L["perc"], k, t0, 0.35)
            poner(R["perc"], k, t0, 0.35)
            break

        patron = patron_b if (c // 8) % 2 else patron_a
        for i, idx in enumerate(patron):
            x = marimba(hz(escala[idx]))
            pan = 0.35 * np.sin(i * 0.9)
            g = 0.28 if i % 2 == 0 else 0.20
            poner(L["arp"], x, t0 + i * BEAT / 2, g * (1 - pan))
            poner(R["arp"], x, t0 + i * BEAT / 2, g * (1 + pan))

        intro = c < 2
        if not intro:
            # Bajo: tiempos 1 y 3, con un anticipo en el "y" del 4
            for b, d in ((0, 1.8 * BEAT), (2, 1.3 * BEAT), (3.5, 0.45 * BEAT)):
                x = bajo(hz(raiz - 24), d)
                poner(L["bajo"], x, t0 + b * BEAT, 0.33)
                poner(R["bajo"], x, t0 + b * BEAT, 0.33)
        if c >= 4:
            for b in (0, 2, 2.5):
                k = bombo()
                poner(L["perc"], k, t0 + b * BEAT, 0.30)
                poner(R["perc"], k, t0 + b * BEAT, 0.30)
            for b in (1, 3):
                s = chasquido()
                poner(L["perc"], s, t0 + b * BEAT, 0.10)
                poner(R["perc"], s, t0 + b * BEAT + 0.008, 0.10)
            for i in range(16):
                s = shaker()
                g = 0.045 if i % 2 else 0.025
                poner(L["perc"], s, t0 + i * BEAT / 4, g * (1.2 if i % 4 == 2 else 0.8))
                poner(R["perc"], s, t0 + i * BEAT / 4 + 0.004, g * (0.8 if i % 4 == 2 else 1.2))

    izq = L["pad"] + L["arp"] + L["bajo"] + L["perc"]
    der = R["pad"] + R["arp"] + R["bajo"] + R["perc"]
    fuente_rev_l = L["pad"] + L["arp"] + 0.4 * L["perc"]
    fuente_rev_r = R["pad"] + R["arp"] + 0.4 * R["perc"]
    izq = izq + 0.32 * reverb(fuente_rev_l, semilla=1)
    der = der + 0.32 * reverb(fuente_rev_r, semilla=2)

    m = int(total * SR)
    izq, der = izq[:m], der[:m]
    fade_in, fade_out = int(0.8 * SR), int(2.5 * SR)
    for x in (izq, der):
        x[:fade_in] *= np.linspace(0, 1, fade_in)
        x[-fade_out:] *= np.linspace(1, 0, fade_out) ** 2
    est = np.stack([izq, der], axis=1)
    est = est / np.max(np.abs(est)) * 0.89
    with wave.open(str(ruta), "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((est * 32767).astype("<i2").tobytes())
    return ruta


if __name__ == "__main__":
    generar(float(sys.argv[1]) if len(sys.argv) > 1 else 78, sys.argv[2] if len(sys.argv) > 2 else "musica.wav")
