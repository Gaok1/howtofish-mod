"""Monta as previas das armas v2 (roda no venv, precisa de PIL + numpy):
  build/previews/weapons_v2.png      - as 6 armas lado a lado (renders 3/4 do Blender, fundo neutro)
  build/previews/weapons_v2_ref.png  - cada arma nova (preenchida, lida do .htfm exportado) com a malha original
                                       do jogo por cima em arame vermelho, no ESPACO DA MALHA (vista lateral + de cima),
                                       com os pivos dos ossos (bindposes) e os marcadores muzzle/grip.
Chamado automaticamente por weapons_v2.py; pode rodar sozinho: python weapons_v2_sheet.py"""
import json, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
PREV = os.path.join(ROOT, "build", "previews")
TMP = os.path.join(PREV, "wv2")
INFO = [("tridente", "Tridente de Coral", "Knife", (2, 1), (2, 0)),
        ("espada_peixe", "Peixe-Espada Congelado", "Knife", (2, 1), (2, 0)),
        ("arpao", "Arpão Baleeiro", "Sniperrifle", (1, 2), (1, 0)),
        ("escopeta_glacial", "Escopeta Glacial", "Shotgun", (0, 2), (0, 1)),
        ("garrucha", "Garrucha Pirata", "Pistol", (1, 2), (1, 0)),
        ("canhao_mao", "Canhão de Mão", "Shotgun", (0, 2), (0, 1))]
BG = (222, 217, 206)

def font(sz):
    for f in ("arialbd.ttf", "arial.ttf", "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(f, sz)
        except Exception:
            pass
    return ImageFont.load_default()

def sheet(tag, out, cell=(900, 560), cols=2, title="Arsenal do Arquipélago — v2"):
    items = [i for i in INFO if os.path.exists(os.path.join(TMP, f"{i[0]}_{tag}.png"))]
    if not items:
        return
    rows = (len(items) + cols - 1) // cols
    W, Hh = cols * cell[0], rows * cell[1] + 70
    im = Image.new("RGB", (W, Hh), BG)
    dr = ImageDraw.Draw(im)
    dr.text((30, 16), title, fill=(40, 50, 55), font=font(36))
    for k, it in enumerate(items):
        x0, y0 = (k % cols) * cell[0], 70 + (k // cols) * cell[1]
        r = Image.open(os.path.join(TMP, f"{it[0]}_{tag}.png")).convert("RGBA")
        # o Workbench sai escuro: clareia (gama) so o RGB para as cores ficarem perto da paleta real
        a = r.getchannel("A")
        r = Image.merge("RGBA", [c.point(lambda x: int(255 * (x / 255) ** 0.62)) for c in r.split()[:3]] + [a])
        bb = r.getbbox()
        if bb:
            r = r.crop(bb)
        s = min((cell[0] - 70) / r.width, (cell[1] - 90) / r.height)
        r = r.resize((max(1, int(r.width * s)), max(1, int(r.height * s))), Image.LANCZOS)
        im.paste(r, (x0 + (cell[0] - r.width) // 2, y0 + (cell[1] - 50 - r.height) // 2 + 5), r)
        tris = ""
        p = os.path.join(ROOT, "assets", "models", f"weapon_{it[0]}.htfm")
        if os.path.exists(p):
            d = json.load(open(p, encoding="utf-8"))
            tris = f"{sum(len(q['t']) // 3 for q in d['parts'])} tris · ossos: {', '.join(d['bones'])}"
        dr.text((x0 + 30, y0 + cell[1] - 52), it[1], fill=(40, 50, 55), font=font(26))
        dr.text((x0 + 30, y0 + cell[1] - 22), tris, fill=(90, 100, 105), font=font(15))
        dr.rectangle([x0, y0, x0 + cell[0] - 1, y0 + cell[1] - 1], outline=(200, 195, 184))
    im.save(out)
    print("[wv2] previa:", out)

# ---------------------------------------------------------------- sobreposicao com a ref
PAL = np.array(Image.open(os.path.join(ROOT, "blender", "palette.png")).convert("RGB"))
FLIP = np.array([1, -1, 1.0])   # malha -> coords Blender (so para desenhar igual aos estudos)

def panel(wid, base, ax, ay, Wpx, label):
    d = json.load(open(os.path.join(ROOT, "assets", "models", f"weapon_{wid}.htfm"), encoding="utf-8"))
    ref = json.load(open(os.path.join(ROOT, "blender", "ref", base + ".json"), encoding="utf-8"))
    rv = np.array(ref["v"]).reshape(-1, 3) * FLIP
    rt = np.array(ref["t"]).reshape(-1, 3)
    allv = [rv] + [np.array(p["v"]).reshape(-1, 3) * FLIP for p in d["parts"]]
    cat = np.concatenate(allv)
    mn, mx = cat.min(0), cat.max(0)
    pad = 0.04 * (mx[ax] - mn[ax])
    s = (Wpx - 40) / (mx[ax] - mn[ax] + 2 * pad)
    Hpx = int((mx[ay] - mn[ay] + 2 * pad) * s) + 40
    SS = 2
    im = Image.new("RGB", (Wpx * SS, Hpx * SS), (246, 244, 238))
    dr = ImageDraw.Draw(im, "RGBA")
    P = lambda p: ((20 + (p[ax] - mn[ax] + pad) * s) * SS, (Hpx - 20 - (p[ay] - mn[ay] + pad) * s) * SS)
    az = 3 - ax - ay
    tris = []
    for p in d["parts"]:
        v = np.array(p["v"]).reshape(-1, 3) * FLIP
        nrm = np.array(p["n"]).reshape(-1, 3) * FLIP
        uv = np.array(p["uv"]).reshape(-1, 2)
        t = np.array(p["t"]).reshape(-1, 3)
        for a, b, c in t:
            u, w_ = uv[a]
            col = PAL[min(31, int((1 - w_) * 32)), min(31, int(u * 32))].astype(float)
            sh = 0.72 + 0.28 * abs(nrm[a][az])
            if p["material"] == "glow":
                sh = 1.0
            tris.append((max(v[a][az], v[b][az], v[c][az]), [P(v[a]), P(v[b]), P(v[c])], tuple(int(x * sh) for x in col)))
    tris.sort(key=lambda q: q[0])
    for _, pts, col in tris:
        dr.polygon(pts, fill=col + (255,))
    for tri in rt:
        pts = [P(rv[i]) for i in tri]
        dr.line(pts + [pts[0]], fill=(225, 30, 30, 120), width=SS)
    f = font(13 * SS)
    for i, b in enumerate(ref["bones"]):
        if b not in d["bones"]:
            continue
        pos = np.linalg.inv(np.array(ref["bindposes"][i]).reshape(4, 4))[:3, 3] * FLIP
        x, y = P(pos)
        dr.ellipse([x - 5 * SS, y - 5 * SS, x + 5 * SS, y + 5 * SS], outline=(0, 0, 0, 255), width=2 * SS)
        dr.text((x + 7 * SS, y - 16 * SS), b, fill=(0, 0, 0, 255), font=f)
    for nm, mk in d["markers"].items():
        x, y = P(np.array(mk["pos"]) * FLIP)
        dr.line([x - 9 * SS, y, x + 9 * SS, y], fill=(0, 110, 255, 255), width=2 * SS)
        dr.line([x, y - 9 * SS, x, y + 9 * SS], fill=(0, 110, 255, 255), width=2 * SS)
        dr.text((x + 8 * SS, y + 4 * SS), nm, fill=(0, 80, 220, 255), font=f)
    dr.text((8 * SS, 4 * SS), label, fill=(40, 50, 55, 255), font=f)
    return im.resize((Wpx, Hpx), Image.LANCZOS)

def overlay(out, Wpx=1150):
    cells = []
    for wid, title, base, side, top in INFO:
        pth = os.path.join(ROOT, "assets", "models", f"weapon_{wid}.htfm")
        if not os.path.exists(pth) or '"bones"' not in open(pth, encoding="utf-8").read()[-3000:]:
            continue      # arquivo antigo (v1, sem ossos)
        a = panel(wid, base, side[0], side[1], Wpx, f"{title}  x  ref {base} (arame vermelho) — lateral, espaço da malha")
        b = panel(wid, base, top[0], top[1], Wpx, "de cima")
        c = Image.new("RGB", (Wpx, a.height + b.height + 6), (255, 255, 255))
        c.paste(a, (0, 0)); c.paste(b, (0, a.height + 6))
        cells.append(c)
    if not cells:
        return
    cols = 2
    colh = [0] * cols
    pos = []
    for k, c in enumerate(cells):
        j = int(np.argmin(colh))
        pos.append((j, colh[j])); colh[j] += c.height + 14
    im = Image.new("RGB", (cols * (Wpx + 14), max(colh)), (255, 255, 255))
    for c, (j, y) in zip(cells, pos):
        im.paste(c, (j * (Wpx + 14), y))
    im.save(out)
    print("[wv2] previa:", out)

if __name__ == "__main__":
    sheet("a", os.path.join(PREV, "weapons_v2.png"))
    sheet("fp", os.path.join(TMP, "weapons_v2_fp.png"), title="Arsenal v2 — segundo ângulo (frente/esquerda)")
    overlay(os.path.join(PREV, "weapons_v2_ref.png"))
