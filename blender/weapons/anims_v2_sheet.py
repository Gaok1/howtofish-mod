"""Monta as tiras de previa das animacoes (venv: PIL). Uso: python anims_v2_sheet.py <manifesto.json>
manifesto: {"out":..., "title":..., "subtitle":..., "rows":[{"label":..., "cells":[{"img":..., "cap":...}]}], "cell":[w,h]}"""
import json, sys
from PIL import Image, ImageDraw, ImageFont

BG = (222, 217, 206)


def font(sz, bold=True):
    for f in (("arialbd.ttf",) if bold else ()) + ("arial.ttf", "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(f, sz)
        except Exception:
            pass
    return ImageFont.load_default()


def main(path):
    m = json.load(open(path, encoding="utf-8"))
    cw, ch = m["cell"]
    rows = m["rows"]
    ncol = max(len(r["cells"]) for r in rows)
    top = 64 if m.get("subtitle") else 44
    W, Hh = ncol * cw, top + sum(r.get("h", ch) + 26 for r in rows)
    im = Image.new("RGB", (W, Hh), BG)
    dr = ImageDraw.Draw(im)
    dr.text((14, 8), m["title"], fill=(40, 50, 55), font=font(26))
    if m.get("subtitle"):
        dr.text((14, 40), m["subtitle"], fill=(90, 100, 105), font=font(15, False))
    y = top
    for r in rows:
        h = r.get("h", ch)
        for k, c in enumerate(r["cells"]):
            x = k * cw
            tile = Image.new("RGB", (cw, h), tuple(r.get("bg", (206, 214, 220))))
            try:
                g = Image.open(c["img"]).convert("RGBA")
                a = g.getchannel("A")
                g = Image.merge("RGBA", [q.point(lambda v: int(255 * (v / 255) ** 0.62)) for q in g.split()[:3]] + [a])
                if g.size != (cw, h):       # mantem a proporcao (a camera do jogo e 16:9): corta os lados
                    sc = h / g.height
                    g = g.resize((max(1, int(g.width * sc)), h), Image.LANCZOS)
                    if g.width > cw:
                        x0 = (g.width - cw) // 2
                        g = g.crop((x0, 0, x0 + cw, h))
                tile.paste(g, ((cw - g.width) // 2, 0), g)
            except Exception as e:
                ImageDraw.Draw(tile).text((8, 8), str(e)[:60], fill=(200, 0, 0))
            im.paste(tile, (x, y))
            dr.rectangle([x, y, x + cw - 1, y + h - 1], outline=(170, 165, 155))
            if k == 0 and r.get("label"):
                dr.text((x + 6, y + 4), r["label"], fill=(60, 70, 75), font=font(13))
            dr.text((x + 6, y + h + 4), c.get("cap", ""), fill=(40, 50, 55), font=font(14))
        y += h + 26
    im.save(m["out"])
    print("[anims] previa:", m["out"])


if __name__ == "__main__":
    main(sys.argv[1])
