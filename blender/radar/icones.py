"""Ícones e provas de tamanho do Radar Náutico. Na raiz do projeto, execute

nix-shell -p "python3.withPackages (ps: [ ps.numpy ps.pillow ])" --run "python3 blender/radar/icones.py"
"""
import json
import subprocess
from functools import lru_cache
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
REF = ROOT / "build/radar_ref"
ART = ROOT / "assets/art/radar"
PREV = ROOT / "build/previews/radar"
INK, LIGHT, GREEN = "#04241E", "#ECFFF6", "#37C995"
SIZE = 512
SPAN = 450


def model_top():
    """Projeção ortogonal da malha visível, com o pivô Unity em (256, 256)."""
    model = json.loads((ROOT / "assets/models/aviao.htfm").read_text())
    parts = [p for p in model["parts"] if p["collider"] == "none"]
    palette = np.asarray(Image.open(ROOT / "blender/palette.png").convert("RGB"))
    wing = next(p for p in parts if p["name"] == "aviao_asa")
    scale = SPAN / np.ptp(wing["v"][::3])
    aa = 3
    dim = SIZE * aa
    rgba = np.zeros((dim, dim, 4), dtype=np.uint8)
    depth = np.full((dim, dim), -np.inf)

    for p in parts:
        # +Z é o nariz, +Y é a altura. A paleta tem uma cor por face.
        xyz = np.array(p["v"]).reshape(-1, 3)
        xy = xyz[:, [0, 2]] * [scale * aa, -scale * aa] + dim / 2 - .5
        uv = np.array(p["uv"]).reshape(-1, 2)
        colors = palette[((1 - uv[:, 1]) * 32).astype(int), (uv[:, 0] * 32).astype(int)]
        normals = np.array(p["n"]).reshape(-1, 3)
        light = .78 + .29 * np.maximum(0, normals @ [-.42, .81, .4])
        rgb = np.clip(colors * light[:, None], 0, 255).astype(np.uint8)
        # Interpolar a altura em cada triângulo para resolver sobreposições.
        for i, j, k in np.array(p["t"]).reshape(-1, 3):
            a, b, c = xy[[i, j, k]]
            dx, dy = b - a
            ex, ey = c - a
            det = dx * ey - ex * dy
            if abs(det) < 1e-6:
                continue
            x0, y0 = np.ceil(np.minimum(np.minimum(a, b), c)).astype(int)
            x1, y1 = np.floor(np.maximum(np.maximum(a, b), c)).astype(int) + 1
            if x0 >= x1 or y0 >= y1:
                continue
            y, x = np.ogrid[y0:y1, x0:x1]
            u = ((x - a[0]) * ey - (y - a[1]) * ex) / det
            v = ((y - a[1]) * dx - (x - a[0]) * dy) / det
            h = (1 - u - v) * xyz[i, 1] + u * xyz[j, 1] + v * xyz[k, 1]
            local = depth[y0:y1, x0:x1]
            visible = (u >= 0) & (v >= 0) & (u + v <= 1) & (h > local)
            local[visible] = h[visible]
            rgba[y0:y1, x0:x1][visible] = (*rgb[i], 255)
    return Image.fromarray(rgba).resize((SIZE, SIZE), Image.Resampling.LANCZOS)


class Icon:
    """Desenha meios perfis em pixels a partir do eixo longitudinal."""
    aa = 8

    def __init__(self):
        self.image = Image.new("RGBA", (SIZE * self.aa,) * 2)
        self.draw = ImageDraw.Draw(self.image)

    def profile(self, color, right, offset=0):
        # Com offset, réplica independente de cada lado da asa.
        full = right + [(-x, y) for x, y in reversed(right)]
        for side in (1, -1) if offset else (1,):
            self.draw.polygon([((256 + side * (offset + x)) * self.aa, y * self.aa)
                               for x, y in full], fill=color)

    def finish(self):
        # A média em alfa pré-multiplicado mantém o contorno sem halos.
        img = self.image.resize((SIZE, SIZE), Image.Resampling.BOX)
        # ImageDraw inclui os dois extremos de uma aresta. Espelhar a
        # metade esquerda evita uma coluna residual à direita do eixo.
        left = img.crop((0, 0, SIZE // 2, SIZE))
        img.paste(left.transpose(Image.Transpose.FLIP_LEFT_RIGHT), (SIZE // 2, 0))
        return img


def plane():
    icon = Icon()
    shape = icon.profile
    # Perfil traçado sobre model_top, a 34,4 px/m. Encurtar o leque de
    # penas, estreitar a junção da cauda e expor as boias sob a asa.
    shape(INK, [(10, 96), (52, 146), (64, 186), (62, 287), (37, 338),
                (68, 346), (87, 369), (87, 418), (22, 418), (0, 432)])
    shape(INK, [(18, 264), (24, 291), (21, 321), (0, 341)], offset=125)
    shape(INK, [(203, 186), (225, 200), (213, 215), (225, 228), (225, 246),
                (212, 252), (223, 271), (219, 291), (205, 290), (208, 323),
                (185, 333), (154, 291)])
    shape(LIGHT, [(0, 121), (31, 158), (43, 192), (39, 281), (20, 333),
                  (20, 359), (54, 367), (64, 379), (64, 396), (16, 396), (0, 406)])
    shape(LIGHT, [(10, 266), (9, 311), (0, 320)], offset=125)
    shape(LIGHT, [(195, 210), (202, 216), (176, 224), (204, 229), (204, 238),
                  (175, 241), (201, 259), (199, 268), (170, 258), (188, 297),
                  (178, 297), (151, 267)])
    shape(INK, [(20, 182), (32, 199), (32, 249), (0, 275)])
    shape(GREEN, [(12, 197), (18, 205), (18, 242), (0, 256)])
    return icon.finish()


def boat():
    icon = Icon()
    shape = icon.profile
    # Costados largos e espelho de popa plano, para distinguir da seta.
    shape(INK, [(0, 36), (66, 111), (93, 166), (103, 228), (103, 354),
                (90, 476)])
    shape(LIGHT, [(0, 74), (45, 126), (69, 174), (78, 230), (78, 353),
                  (68, 451)])
    shape(INK, [(0, 169), (56, 193), (56, 319)])
    shape(GREEN, [(0, 208), (39, 224), (39, 301)])
    return icon.finish()


def reference(name):
    return Image.open(REF / f"{name}.png").convert("RGBA")


def background(w, h):
    return reference("screen").resize((w, h), Image.Resampling.BICUBIC)


def place(canvas, icon, x, y, size=SIZE, heading=0):
    # Girar antes da redução, mantendo o centro até nos cantos da seta.
    if heading:
        icon = icon.rotate(-heading, Image.Resampling.BICUBIC, expand=True)
    width = 2 * round(size * icon.width / SIZE / 2)
    tile = icon.resize((width, width), Image.Resampling.LANCZOS)
    canvas.alpha_composite(tile, (x - width // 2, y - width // 2))


@lru_cache
def preview_font(size):
    try:
        path = subprocess.check_output(
            ["fc-match", "-f", "%{file}", "DejaVu Sans:style=Bold"], text=True)
        return ImageFont.truetype(path, size)
    except (OSError, subprocess.CalledProcessError):
        return ImageFont.load_default(size=size)


def label(canvas, x, y, text, size=18, color=LIGHT):
    ImageDraw.Draw(canvas).text((x, y), text, font=preview_font(size), fill=color, anchor="mm")


def comparison(aircraft):
    canvas = background(1152, 544)
    for x, title, im in [(288, "MODELO   /   AVIAO.HTFM", model_top()),
                         (864, "ÍCONE   /   AVIAO.PNG", aircraft)]:
        label(canvas, x, 43, title, 18, GREEN)
        place(canvas, im, x, 270)
        draw = ImageDraw.Draw(canvas)
        # Mesma envergadura e mesma linha transversal nos dois desenhos.
        for side in (-1, 1):
            edge = x + side * (SPAN // 2)
            draw.line((edge, 491, edge, 501), GREEN)
            draw.line((edge, 496, x + side * 47, 496), "#276854")
            draw.line((edge + side * 12, 270, edge + side * 30, 270), GREEN)
        label(canvas, x, 496, "450 px", 16)
    canvas.convert("RGB").save(PREV / "aviao_topo.png")


def sheet(icons):
    canvas = background(2208, 1632)
    draw = ImageDraw.Draw(canvas)
    titles = ("AVIÃO", "BARCO", "SETA", "JOGADOR")
    for i, (title, im) in enumerate(zip(titles, icons)):
        x = 348 + i * 524
        label(canvas, x, 51, title, 25)
        for y, angle in [(337, 0), (872, 45)]:
            place(canvas, im, x, y, SIZE, angle)
    for y, angle in [(337, 0), (872, 45)]:
        label(canvas, 68, y - 13, f"{angle}°", 22, GREEN)
        label(canvas, 68, y + 17, "512 px", 16)
    draw.line((48, 605, 2160, 605), "#184737")
    draw.line((48, 1200, 2160, 1200), "#276854", 2)
    draw.line((1104, 1240, 1104, 1584), "#276854")
    for left, angle in [(102, 0), (1182, 45)]:
        label(canvas, left, 1254, f"{angle}°", 22, GREEN)
        for i, title in enumerate(titles):
            label(canvas, left + 225 + i * 212, 1254, title, 17, GREEN)
        for y, size in [(1337, 96), (1430, 40), (1504, 24), (1568, 18)]:
            label(canvas, left, y, f"{size} px")
            for i, im in enumerate(icons):
                place(canvas, im, left + 225 + i * 212, y, size, angle)
    canvas.convert("RGB").save(PREV / "icones.png")


def chart(icons):
    canvas = reference("screen")
    place(canvas, reference("land41"), 384, 384, 520)
    for icon, params in zip(icons, [(319, 275, 32, 36), (434, 411, 28, 322),
                                    (322, 386, 34, 63), (371, 355, 18, 0)]):
        place(canvas, icon, *params)
    canvas.convert("RGB").save(PREV / "icones_carta.png")


if __name__ == "__main__":
    ART.mkdir(parents=True, exist_ok=True)
    PREV.mkdir(parents=True, exist_ok=True)
    aircraft, vessel = plane(), boat()
    aircraft.save(ART / "aviao.png")
    vessel.save(ART / "barco.png")
    markers = (aircraft, vessel, reference("boat"), reference("player"))
    comparison(aircraft)
    sheet(markers)
    chart(markers)
