"""Confere e normaliza um lote baixado do Explorar do ElevenLabs (navegador_baixar.js + recebe_navegador.py).

uso: python shared/sfx/eleven_explore/normaliza_lote.py lote_AAAA-MM-DD.json
O JSON do lote lista {nome, id, dur, desc, link} de cada efeito (o retorno de cada download). Para cada um: confere se
eleven_explore/<nome>.wav chegou, mede duração, média e pico, e grava shared/sfx/<nome>.wav em mono 48 kHz, com o
silêncio do começo cortado e o pico em −1 dB (o padrão da seção 2b do CATALOGO.md). Imprime a tabela da conferência.
"""
import json
import pathlib
import shutil
import subprocess
import sys

import numpy as np

HERE = pathlib.Path(__file__).resolve().parent
SFX = HERE.parent
ROOT = SFX.parents[1]
FF = shutil.which("ffmpeg") or "ffmpeg"  # Linux: ffmpeg do PATH (copia do nabla-zero)
SR = 48000


def load(p):
    raw = subprocess.run([FF, "-v", "error", "-i", str(p), "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"],
                         check=True, capture_output=True).stdout
    return np.frombuffer(raw, np.float32).copy()


def save(p, x):
    subprocess.run([FF, "-v", "error", "-y", "-f", "f32le", "-ar", str(SR), "-ac", "1", "-i", "-", "-c:a", "pcm_s16le", str(p)],
                   input=x.astype(np.float32).tobytes(), check=True)


def db(v):
    return 20 * np.log10(max(v, 1e-9))


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    lote = json.loads(pathlib.Path(sys.argv[1]).read_text(encoding="utf-8"))
    falta = []
    print(f"{'nome':16} {'dur':>5} {'média':>7} {'pico':>6}  descrição")
    for it in lote:
        src = HERE / f"{it['nome']}.wav"
        if not src.exists():
            falta.append(it["nome"]); print(f"{it['nome']:16}  FALTA"); continue
        x = load(src)
        w = 480
        lv = np.sqrt(np.mean(x[: len(x) // w * w].reshape(-1, w) ** 2, axis=1))
        on = np.flatnonzero(lv > max(lv.max() * 0.05, 1e-5))
        x = x[max(0, on[0] * w - int(0.01 * SR)):] if len(on) else x
        mean, peak = db(np.sqrt(np.mean(x ** 2))), db(np.abs(x).max())
        y = x * (10 ** ((-1 - peak) / 20))
        save(SFX / f"{it['nome']}.wav", y)
        it.update(dur_real=round(float(len(x) / SR), 2), media_db=round(float(mean - peak - 1), 1))
        print(f"{it['nome']:16} {len(x) / SR:5.2f} {mean - peak - 1:7.1f} {-1:6.1f}  {it['desc'][:70]}")
    pathlib.Path(sys.argv[1]).write_text(json.dumps(lote, ensure_ascii=False, indent=2), encoding="utf-8")
    print("faltam:", falta or "nenhum")


if __name__ == "__main__":
    main()
