#!/usr/bin/env python3
"""Relevo das ilhas na carta do Radar Nautico, a partir da medicao em jogo pelos colisores.

    # 1) no jogo (DevMode): tools/qa.sh 120 "radar_medir 40,41,42"
    #    -> BepInEx/plugins/ArquipelagoPerdido/dev/out/relevo/<id>.bin + <id>.json
    # 2) aqui (precisa de numpy, scipy e pillow):
    nix-shell -p "python3.withPackages (ps: [ ps.numpy ps.scipy ps.pillow ])" \
        --run "python3 tools/radar_relevo.py <pasta da medicao> [ids]"

Grava assets/art/radar/land<id>.png (carta, 768 px), blip<id>.png (radar pequeno, 192 px) e relevo.json (largura em
metros que a textura cobre e as cotas de cada ilha), que o mod poe no lugar das do Radar Nautico (Islands/RadarRelevo.cs),
e prévias lado a lado (antiga x nova) em build/previews/radar/relevo_<id>.png.

Estilo copiado das texturas do radar (decomp/radar/RadarNautico.Art.land*.png): fundo transparente, halo verde por
fora, costa grossa clara, preenchimento verde-escuro que clareia por faixa de altura, curvas de nivel finas.
A textura fica centrada no ponto da ilha (IslandPosition, o mesmo do radar) e o norte fica para cima.
"""
import json
import os
import sys

import numpy as np
from PIL import Image
from scipy import ndimage

RAIZ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SAIDA = os.environ.get("RADAR_SAIDA") or os.path.join(RAIZ, "assets", "art", "radar")
PREVIAS = os.environ.get("RADAR_PREVIAS") or os.path.join(RAIZ, "build", "previews", "radar")
ANTIGAS = os.path.join(os.path.dirname(RAIZ), "decomp", "radar")  # worktree: ../../../decomp; repo: decomp
for cand in (os.path.join(RAIZ, "decomp", "radar"), "/home/gaok1/Pessoal/howtofish-mod/decomp/radar"):
    if os.path.isdir(cand):
        ANTIGAS = cand
        break

# do Atlas do radar: largura (m) e cotas originais de cada ilha
ORIGINAL = {
    0: (34, [1, 2, 4, 6]), 1: (42, [0.25, 0.5, 1]), 2: (46, [0.4, 0.8, 1.6]), 3: (58, [1, 2, 4, 6, 8, 12]),
    4: (140, [4, 8, 16, 24, 32, 40]), 40: (94, [1, 2, 3, 4]), 41: (132, [2, 4, 8, 12, 16]), 42: (108, [1, 2, 4, 6, 8, 10]),
}

TRANSP = (15, 100, 75)
HALO = (22, 133, 92)
COSTA = (160, 255, 183)
LINHA_BAIXA = (57, 222, 120)
LINHA_ALTA = (114, 255, 149)
BORDA_DENTRO = (22, 120, 76)
FAIXA_0 = np.array((13, 84, 53), float)
FAIXA_N = np.array((40, 138, 82), float)


def ler(pasta, ilha):
    meta = json.load(open(os.path.join(pasta, f"{ilha}.json"), encoding="utf-8"))
    n = meta["n"]
    alt = np.fromfile(os.path.join(pasta, f"{ilha}.bin"), dtype="<f4").reshape(n, n)
    return meta, alt


def amostrar(meta, alt, largura, px):
    """Altura em cada pixel da textura (px x px cobrindo 'largura' m em volta do centro), interpolada da grade."""
    cx, cz, meia, passo = meta["cx"], meta["cz"], meta["meia"], meta["passo"]
    t = (np.arange(px) + 0.5) / px * largura - largura / 2
    x = cx + t[None, :].repeat(px, 0)
    z = cz - t[:, None].repeat(px, 1)  # linha 0 = norte
    col = (x - (cx - meia)) / passo - 0.5
    row = ((cz + meia) - z) / passo - 0.5
    a = np.where(alt < -50, -3.0, alt).astype(float)  # sem chao: mar fundo
    return ndimage.map_coordinates(a, [row, col], order=1, mode="nearest")


def faixa_aa(campo, nivel, meia_larg):
    """Alfa de uma linha de 2*meia_larg px de largura onde 'campo' cruza 'nivel' (distancia pelo gradiente)."""
    gy, gx = np.gradient(campo)
    g = np.maximum(np.hypot(gx, gy), 1e-4)
    d = np.abs(campo - nivel) / g
    return np.clip(meia_larg + 0.5 - d, 0, 1)


def misturar(base, cor, alfa):
    a = alfa[..., None]
    return base * (1 - a) + np.array(cor, float) * a


def desenhar(h, cotas, px):
    k = px / 768.0  # tudo foi medido na textura de 768
    suave = ndimage.gaussian_filter(h, sigma=max(0.8, 1.4 * k))
    terra = (h > 0).astype(float)
    m = ndimage.gaussian_filter(terra, sigma=max(0.7, 1.5 * k))
    gy, gx = np.gradient(m)
    gm = np.maximum(np.hypot(gx, gy), 1e-4)
    a_terra = np.clip((m - 0.5) / gm + 0.5, 0, 1)
    dentro = a_terra > 0.5

    # faixas de altura
    banda = np.zeros_like(h)
    for c in cotas:
        banda += suave >= c
    t = banda / max(1, len(cotas))
    cor = FAIXA_0[None, None, :] * (1 - t[..., None]) + FAIXA_N[None, None, :] * t[..., None]
    # perto da costa, por dentro, um pouco mais claro (como o radar)
    dist = ndimage.distance_transform_edt(dentro)
    borda = np.clip(1 - dist / (26 * k), 0, 1) ** 1.5 * 0.8
    cor = misturar(cor, BORDA_DENTRO, borda)
    # curvas de nivel
    for i, c in enumerate(cotas):
        a = faixa_aa(suave, c, max(0.7, 1.4 * k)) * a_terra
        cor = misturar(cor, LINHA_ALTA if i >= len(cotas) / 2 else LINHA_BAIXA, a)
    # costa
    a_costa = faixa_aa(m, 0.5, 5.5 * k if px >= 384 else 2.2)
    cor = misturar(cor, COSTA, a_costa)

    # halo por fora
    halo = np.clip(ndimage.gaussian_filter(a_costa, sigma=10 * k if px >= 384 else 3.0) * 2.4, 0, 1) * 0.72
    alfa = np.maximum(np.maximum(a_terra, a_costa), halo)
    fundo = np.zeros_like(cor) + np.array(TRANSP, float)
    fundo = misturar(fundo, HALO, np.clip(halo / 0.72, 0, 1))
    w = np.maximum(a_terra, a_costa)[..., None]
    rgb = cor * w + fundo * (1 - w)
    img = np.dstack([np.clip(rgb, 0, 255), np.clip(alfa * 255, 0, 255)]).astype(np.uint8)
    return Image.fromarray(img, "RGBA"), suave, dentro


def rotulo(c):
    s = f"{c:g}".replace(".", ",")
    return f"{s} m"


def cotas_da(ilha, topo):
    base = ORIGINAL.get(ilha, (100, [1, 2, 4, 8]))[1]
    cotas = [c for c in base if c < topo - 0.3]
    while cotas and topo - cotas[-1] > 2 * (cotas[-1] - (cotas[-2] if len(cotas) > 1 else 0)) + 4:
        cotas.append(round(cotas[-1] + (cotas[-1] - (cotas[-2] if len(cotas) > 1 else 0)), 2))
    return cotas or [min(base[0], max(0.25, topo / 2))]


def lugares(suave, dentro, cotas, px):
    """Onde escrever cada cota: o ponto mais longe das bordas da faixa [c, proxima)."""
    saida = []
    for i, c in enumerate(cotas):
        alto = cotas[i + 1] if i + 1 < len(cotas) else 1e9
        faixa = dentro & (suave >= c) & (suave < alto)
        if faixa.sum() < 30:
            continue
        lab, n = ndimage.label(faixa)
        maior = 1 + int(np.argmax(ndimage.sum(faixa, lab, range(1, n + 1))))
        d = ndimage.distance_transform_edt(lab == maior)
        y, x = np.unravel_index(int(np.argmax(d)), d.shape)
        saida.append([round(x / px - 0.5, 4), round(y / px - 0.5, 4), rotulo(c)])
    return saida


def previa(ilha, nova, largura_nova):
    antiga_p = os.path.join(ANTIGAS, f"RadarNautico.Art.land{ilha}.png")
    tela = Image.new("RGBA", (768 * 2 + 30, 800), (6, 28, 24, 255))
    if os.path.exists(antiga_p):
        antiga = Image.open(antiga_p).convert("RGBA")
        larg_ant = ORIGINAL.get(ilha, (largura_nova,))[0]
        # mesma escala (m por pixel) que a nova, para comparar
        lado = max(8, int(round(768 * larg_ant / largura_nova)))
        a = antiga.resize((lado, lado), Image.LANCZOS)
        tela.alpha_composite(a, (int(384 - lado / 2), int(400 - lado / 2)))
    tela.alpha_composite(nova, (768 + 30, 16))
    os.makedirs(PREVIAS, exist_ok=True)
    tela.convert("RGB").save(os.path.join(PREVIAS, f"relevo_{ilha}.png"))


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(2)
    pasta = sys.argv[1]
    ilhas = [int(x) for x in (sys.argv[2].split(",") if len(sys.argv) > 2 else ["40", "41", "42"])]
    os.makedirs(SAIDA, exist_ok=True)
    jpath = os.path.join(SAIDA, "relevo.json")
    tabela = json.load(open(jpath, encoding="utf-8")) if os.path.exists(jpath) else {}
    for ilha in ilhas:
        meta, alt = ler(pasta, ilha)
        terra = alt > 0
        if not terra.any():
            print(f"ilha {ilha}: nada acima da agua")
            continue
        n, passo, meia = meta["n"], meta["passo"], meta["meia"]
        rr, cc = np.nonzero(terra)
        dx = np.abs((cc + 0.5) * passo - meia).max()
        dz = np.abs((rr + 0.5) * passo - meia).max()
        precisa = 2 * (max(dx, dz) + 1.0) / 0.9  # 5 % de folga de cada lado para o halo
        largura = float(max(ORIGINAL.get(ilha, (0,))[0], np.ceil(precisa)))
        topo = float(alt.max())
        cotas = cotas_da(ilha, topo)
        h = amostrar(meta, alt, largura, 768)
        img, suave, dentro = desenhar(h, cotas, 768)
        img.save(os.path.join(SAIDA, f"land{ilha}.png"), optimize=True)
        hb = amostrar(meta, alt, largura, 192)
        blip, _, _ = desenhar(hb, cotas[::2] if len(cotas) > 3 else cotas, 192)
        blip.save(os.path.join(SAIDA, f"blip{ilha}.png"), optimize=True)
        tabela[str(ilha)] = {"largura": largura, "cotas": lugares(suave, dentro, cotas, 768)}
        previa(ilha, img, largura)
        print(f"ilha {ilha} ({meta.get('nome')}): {terra.sum() * passo * passo:.0f} m2 de terra, topo {topo:.1f} m, "
              f"extensao {2 * dx:.0f} x {2 * dz:.0f} m -> largura {largura:.0f} m (antes {ORIGINAL.get(ilha, ('?',))[0]}), "
              f"cotas {cotas}")
    with open(jpath, "w", encoding="utf-8") as f:
        json.dump(tabela, f, ensure_ascii=False, indent=1, sort_keys=True)
        f.write("\n")


if __name__ == "__main__":
    main()
