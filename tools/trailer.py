# -*- coding: utf-8 -*-
"""
Monta o trailer das lutas a partir das tomadas gravadas no jogo pelo comando `qa_trailer <chefe>`
(Dev/DevBridge.Rec.cs: pastas com f_00001.jpg... + audio.wav e a lista tomadas.txt).

    python tools/trailer.py <pasta rec> <saida.mp4> [--folha folha.jpg]

O que faz:
  1. escolhe, em cada tomada, o trecho com mais acao (soma da diferenca entre quadros seguidos: claroes, respingos
     e o chefe se mexendo pesam mais que a camera girando). `CORTES` permite fixar um trecho a mao;
  2. corta o audio de cada trecho (com entrada e saida suaves, para nao estalar);
  3. escreve a lista de montagem e chama o Blender (tools/trailer_blender.py), que junta tudo com os cartoes de
     titulo, as legendas dos ataques e gera o MP4 (H.264 + AAC, 1280x720, 30 quadros/s).

Precisa do Pillow (para medir a acao) e do Blender em D:\\tools\\blender.
"""
import glob
import json
import os
import struct
import subprocess
import sys
import wave

from PIL import Image, ImageChops, ImageStat

FPS = 30
BLENDER_GLOB = r"D:\tools\blender\*\blender.exe"
SONS = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "assets", "sounds")

# chefe -> (titulo, ilha, som do cartao)
CHEFES = [
    ("jamanta", "JAMANTA-TROVÃO", "Recife Coral", "jamanta_raio.wav"),
    ("coruja", "CORUJA-DAS-NEVES", "Geleira do Norte", "coruja_grito.wav"),
    ("megalodon", "MEGALODON", "Cemitério de Navios", "megalodon_rugido.wav"),
]

# duracao (s) do trecho de cada tomada; o padrao e 2,8 s
DURACAO = {
    "jamanta_1_chegada": 2.4, "jamanta_2_tempestade": 2.6, "jamanta_3_mergulho": 3.0, "jamanta_5_fase2": 3.2,
    "coruja_1_chegada": 2.2, "coruja_2_rasante": 3.2, "coruja_5_fase2": 3.2,
    "megalodon_1_cerco": 2.6, "megalodon_2_bote": 3.6, "megalodon_3_mordida": 3.2, "megalodon_6_bote_duplo": 3.4,
}
# trecho fixado a mao: nome -> segundo inicial. A escolha automatica se engana quando a camera gira depressa (o giro
# conta como "acao"); estes foram conferidos na folha de contato de cada tomada.
CORTES = {
    "jamanta_2_tempestade": 0.4, "jamanta_5_fase2": 1.4,
    "coruja_3_chuva": 0.2, "coruja_4_grito": 0.2,
    "megalodon_2_bote": 1.2, "megalodon_3_mordida": 0.0, "megalodon_4_rugido": 0.0, "megalodon_6_bote_duplo": 1.0,
}


def atividade(quadros):
    """Diferenca media entre quadros seguidos (em miniatura), um numero por quadro."""
    prev = None
    out = []
    for f in quadros:
        im = Image.open(f).convert("L").resize((96, 54))
        out.append(0.0 if prev is None else ImageStat.Stat(ImageChops.difference(im, prev)).mean[0])
        prev = im
    return out


def melhor_trecho(act, n):
    """Indice inicial da janela de n quadros com mais atividade (deixando 4 quadros de respiro antes do pico)."""
    if n >= len(act):
        return 0
    soma = sum(act[:n])
    best, best_i = soma, 0
    for i in range(1, len(act) - n + 1):
        soma += act[i + n - 1] - act[i - 1]
        if soma > best:
            best, best_i = soma, i
    return max(0, best_i - 4)


def cortar_audio(src, dst, t0, t1):
    """Copia [t0, t1] s do WAV com 40 ms de entrada/saida suaves. Devolve False se nao houver audio."""
    if not os.path.exists(src):
        return False
    with wave.open(src, "rb") as w:
        ch, sw, rate, total = w.getnchannels(), w.getsampwidth(), w.getframerate(), w.getnframes()
        a, b = int(t0 * rate), min(total, int(t1 * rate))
        if sw != 2 or b <= a:
            return False
        w.setpos(a)
        raw = w.readframes(b - a)
    n = len(raw) // 2
    s = list(struct.unpack("<%dh" % n, raw))
    fade = int(0.04 * rate) * ch
    for i in range(min(fade, n)):
        k = i / float(fade)
        s[i] = int(s[i] * k)
        s[n - 1 - i] = int(s[n - 1 - i] * k)
    with wave.open(dst, "wb") as o:
        o.setnchannels(ch); o.setsampwidth(2); o.setframerate(rate)
        o.writeframes(struct.pack("<%dh" % n, *s))
    return True


def main():
    if len(sys.argv) < 3:
        print(__doc__); sys.exit(1)
    rec, saida = os.path.abspath(sys.argv[1]), os.path.abspath(sys.argv[2])
    folha = sys.argv[sys.argv.index("--folha") + 1] if "--folha" in sys.argv else None
    tmp = os.path.join(rec, "_montagem")
    os.makedirs(tmp, exist_ok=True)

    legendas = {}
    lista = os.path.join(rec, "tomadas.txt")
    if os.path.exists(lista):
        for line in open(lista, encoding="utf-8-sig"):
            p = line.strip().split(";")
            if len(p) >= 3:
                legendas[p[0]] = p[2]

    secoes, miniaturas = [], []
    for chave, titulo, ilha, som in CHEFES:
        tomadas = []
        for d in sorted(glob.glob(os.path.join(rec, chave + "_*"))):
            nome = os.path.basename(d)
            quadros = sorted(glob.glob(os.path.join(d, "f_*.jpg")))
            if len(quadros) < FPS:
                continue
            n = min(len(quadros), int(DURACAO.get(nome, 2.8) * FPS))
            i0 = int(CORTES[nome] * FPS) if nome in CORTES else melhor_trecho(atividade(quadros), n)
            i0 = max(0, min(i0, len(quadros) - n))
            wav = os.path.join(tmp, nome + ".wav")
            tem_som = cortar_audio(os.path.join(d, "audio.wav"), wav, i0 / FPS, (i0 + n) / FPS)
            tomadas.append({"nome": nome, "quadros": quadros[i0:i0 + n], "audio": wav if tem_som else None,
                            "legenda": legendas.get(nome, "")})
            miniaturas += [quadros[i0 + n // 6], quadros[i0 + n // 2], quadros[i0 + n * 5 // 6]]
            print("%-26s trecho %.1f-%.1f s de %.1f s" % (nome, i0 / FPS, (i0 + n) / FPS, len(quadros) / FPS))
        if tomadas:
            cartao = os.path.join(SONS, som)
            secoes.append({"titulo": titulo, "ilha": ilha, "som": cartao if os.path.exists(cartao) else None, "tomadas": tomadas})

    if not secoes:
        print("nenhuma tomada em", rec); sys.exit(1)

    if folha and miniaturas:
        w, h, cols = 320, 180, 6
        rows = (len(miniaturas) + cols - 1) // cols
        sheet = Image.new("RGB", (w * cols, h * rows))
        for i, f in enumerate(miniaturas):
            sheet.paste(Image.open(f).resize((w, h)), ((i % cols) * w, (i // cols) * h))
        sheet.save(folha, quality=85)

    edl = os.path.join(tmp, "montagem.json")
    json.dump({"fps": FPS, "saida": saida, "secoes": secoes,
               "abertura": ["ARQUIPÉLAGO PERDIDO", "as lutas dos chefes"],
               "fim": ["ARQUIPÉLAGO PERDIDO", "mod para How to Fish"]},
              open(edl, "w", encoding="utf-8"), ensure_ascii=False, indent=1)

    blender = sorted(glob.glob(BLENDER_GLOB))
    if not blender:
        print("Blender nao encontrado em", BLENDER_GLOB); sys.exit(1)
    script = os.path.join(os.path.dirname(os.path.abspath(__file__)), "trailer_blender.py")
    r = subprocess.run([blender[-1], "--background", "--factory-startup", "--python", script, "--", edl])
    sys.exit(r.returncode)


if __name__ == "__main__":
    main()
