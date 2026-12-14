"""Deixa um som no padrao do jogo: mono 44,1 kHz PCM16, silencio cortado no comeco e no fim (para casar com o
quadro da animacao), pico em -1 dB, com 4 ms de rampa nas pontas.

uso:  python tools/prepara_som.py entrada.wav saida.wav [--limiar-ini -42] [--limiar-fim -50]
      python tools/prepara_som.py --mistura base.wav camada.wav saida.wav --ganho 0.7 --atraso-ms 0 [--do-pico]
      (--do-pico: a camada entra a partir do transiente mais forte dela, nao do comeco)
"""
import argparse, subprocess, wave, shutil
import numpy as np

SR = 44100
FF = shutil.which("ffmpeg") or "ffmpeg"


def ler(p):
    raw = subprocess.run([FF, "-v", "error", "-i", str(p), "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"],
                         capture_output=True, check=True).stdout
    return np.frombuffer(raw, dtype=np.float32).astype(np.float64)


def db(x):
    return 20 * np.log10(np.maximum(np.abs(x), 1e-9))


def envelope(x, ms=5):
    n = max(1, int(SR * ms / 1000))
    return np.sqrt(np.convolve(x * x, np.ones(n) / n, mode="same"))


def aparar(x, ini=-42.0, fim=-50.0):
    e = db(envelope(x))
    pico = e.max()
    on = np.argmax(e > pico + ini)                       # primeiro ponto acima do limiar (relativo ao pico)
    off = len(e) - np.argmax(e[::-1] > pico + fim)       # ultimo ponto acima do limiar do fim
    on = max(0, on - int(SR * 0.002))                    # 2 ms de folga antes do ataque
    return x[on:off]


def rampa(x, ms=4):
    n = min(len(x) // 2, int(SR * ms / 1000))
    if n > 0:
        x = x.copy(); r = np.linspace(0, 1, n); x[:n] *= r; x[-n:] *= r[::-1]
    return x


def normaliza(x, alvo_db=-1.0):
    return x * (10 ** (alvo_db / 20) / max(np.abs(x).max(), 1e-9))


def gravar(p, x):
    y = np.clip(x, -1, 1)
    with wave.open(str(p), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((y * 32767).astype("<i2").tobytes())


def main():
    a = argparse.ArgumentParser()
    a.add_argument("arquivos", nargs="+")
    a.add_argument("--mistura", action="store_true")
    a.add_argument("--ganho", type=float, default=0.7)
    a.add_argument("--atraso-ms", type=float, default=0.0)
    a.add_argument("--do-pico", action="store_true")
    a.add_argument("--limiar-ini", type=float, default=-42.0)
    a.add_argument("--limiar-fim", type=float, default=-50.0)
    o = a.parse_args()
    if o.mistura:
        base, cam, out = o.arquivos
        b = aparar(ler(base), o.limiar_ini, o.limiar_fim)
        c = ler(cam)
        if o.do_pico:
            pk = int(np.argmax(envelope(c, 3)))
            c = c[max(0, pk - int(SR * 0.006)):]
        c = aparar(c, o.limiar_ini, o.limiar_fim)
        d = int(SR * o.atraso_ms / 1000)
        n = max(len(b), d + len(c))
        y = np.zeros(n); y[:len(b)] += b / max(np.abs(b).max(), 1e-9); y[d:d + len(c)] += o.ganho * c / max(np.abs(c).max(), 1e-9)
    else:
        src, out = o.arquivos
        y = aparar(ler(src), o.limiar_ini, o.limiar_fim)
    y = normaliza(rampa(y))
    gravar(out, y)
    print(f"{out}: {len(y) / SR:.3f} s")


if __name__ == "__main__":
    main()
