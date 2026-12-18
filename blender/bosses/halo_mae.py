"""python blender/bosses/halo_mae.py  (NumPy e Pillow)"""
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
SPRITE = ROOT / "assets/art/coruja_mae/olho_halo.png"
PREV = ROOT / "build/previews"
ICE = np.array([127, 224, 255], dtype="f")


def smooth(t):
    t = np.clip(t, 0, 1)
    return t*t*(3-2*t)


def noise(rng, size, grid, octaves):
    field = np.zeros(size[::-1], dtype="f")
    for i in range(octaves):
        knots = rng.standard_normal((grid[1] << i, grid[0] << i), dtype="f")
        field += .55**i * np.asarray(Image.fromarray(knots).resize(size, Image.Resampling.BICUBIC))
    return (field-field.mean())/field.std()


def drift(field, wind):
    """Deslocamento vertical dos fiapos ao longo do vento."""
    h, w = field.shape
    y = np.clip(np.arange(h)[:, None] + wind, 0, h-1)
    j = np.minimum(y.astype(int), h-2)
    x = np.arange(w)
    return field[j, x] + (y-j)*(field[j+1, x]-field[j, x])


def halo():
    rng = np.random.default_rng(214)
    size = (256, 256)
    y, x = np.mgrid[:256, :256] - 127.5
    r = np.hypot(x, 1.2*y)
    wind = noise(rng, size, (5, 4), 3)
    strands = drift(noise(rng, size, (6, 21), 4), 5*wind)
    # O vento afeta a luz espalhada, preservando o centro do marcador.
    spread = .41*np.exp(-.5*(r/28)**2) + .21*np.exp(-.5*(r/52)**2)
    spread *= 1 + smooth(r/33)*.23*np.tanh(.8*strands+.45*wind)
    alpha = (.38*np.exp(-.5*(r/11)**2) + spread)*smooth((106-r)/40)
    sprite = Image.new("RGB", size, "white")
    sprite.putalpha(Image.fromarray(np.rint(255*alpha).astype("uint8")))
    return sprite


def fog(size, seed):
    rng = np.random.default_rng(seed)
    w, h = size
    wind = noise(rng, size, (6, 3), 4)
    banks = drift(noise(rng, size, (7, 8), 6), 15*wind)
    thin = drift(noise(rng, size, (16, 30), 4), 7*wind)
    y, x = np.ogrid[-1:1:complex(h), -1:1:complex(w)]
    light = .5 + .34*wind + .25*banks + .10*thin - .3*x*x - .24*y
    return [198, 214, 226] + light[..., None]*13


def paint(rgb, alpha, color):
    rgb += alpha[..., None]*(color-rgb)


def proof(rgb):
    return Image.fromarray(np.clip(np.rint(rgb), 0, 255).astype("uint8"))


def sheet(mask):
    size = (512, 512)
    alpha = np.asarray(mask.resize(size, Image.Resampling.BILINEAR), dtype="f")/255
    y, x = np.ogrid[:512, :512]
    checks = np.where((x//24+y//24)%2, 110, 79)[..., None] + np.array([0., 5., 11.])
    paint(checks, alpha, 255)
    mist = fog(size, 2140)
    paint(mist, .35*alpha, ICE)
    return proof(np.hstack((checks, mist)))


def scene(mask, distance, opacity):
    w, h = 1440, 504
    rgb = fog((w, h), 2140+distance)
    scale = (w*29/36)/distance  # Mesma lente da chegada, em pixels por metro.
    half = round(9*.86*scale)
    alpha = np.asarray(mask.resize((2*half, 2*half), Image.Resampling.BILINEAR), dtype="f")/255
    eyes = [w//2 + side*round(1.5*scale) for side in (-1, 1)]
    rows = min(h//2, half)
    for cx in eyes:
        patch = rgb[h//2-rows:h//2+rows, cx-half:cx+half]
        paint(patch, opacity*alpha[half-rows:half+rows], ICE)

    # Reconstitui só o núcleo de Blizzard.composite em 1,45 s. O halo fica
    # por baixo e não soma luz à íris. A névoa substitui toda a malha.
    radius = .265*(eyes[1]-eyes[0])
    y, x = np.ogrid[:h, :w]
    for cx in eyes:
        dx, dy = (x+.5-cx)/radius, (y+.5-h/2)/radius
        r2 = dx**2 + dy**2
        lid = np.clip((dy+.45+np.sign(cx-w/2)*.45*dx)*7, 0, 1)
        glow = 1.2*np.exp(-2*r2**2)*lid + .33*np.exp(-.37*r2) + .083*np.exp(-.043*r2)
        core = np.minimum(255, [115, 128, 156] + glow[..., None]*[61, 177, 255])
        paint(rgb, smooth((1.39-np.sqrt(r2))/.65)*smooth((lid+.12)/.83), core)

    frame = proof(rgb)
    ImageDraw.Draw(frame).text((28, 25), f"{distance} m", font=ImageFont.load_default(23), fill="#334d65")
    return frame


def main():
    SPRITE.parent.mkdir(parents=True, exist_ok=True)
    PREV.mkdir(parents=True, exist_ok=True)
    sprite = halo()
    sprite.save(SPRITE)
    mask = sprite.getchannel("A")
    sheet(mask).save(PREV / "coruja_mae_halo_folha.png")
    near, far = scene(mask, 20, .35), scene(mask, 45, .22)
    pair = Image.new("RGB", (near.width, 2*near.height+4), "#344759")
    pair.paste(near)
    pair.paste(far, (0, near.height+4))
    pair.save(PREV / "coruja_mae_halo_olhos.png")


if __name__ == "__main__":
    main()
