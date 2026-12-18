"""blender -b --factory-startup -P blender/bosses/nevoa_mae.py"""
import math
from pathlib import Path
import sys
from tempfile import TemporaryDirectory

import bpy
from mathutils import Vector
import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import bosslib as B
from anims_mae import P, mist_pass, scene_for

ATLAS = Path(B.ROOT) / "assets/art/coruja_mae/nevoa_volume.png"
PREV = Path(B.PREV)
SCALE = 8 * 1.15
SIZE = (1536, 720)


def smooth(x):
    t = np.clip(x, 0, 1)
    return t*t*(3-2*t)


def fbm(rng, x, y, octaves=5):
    """Ruído de gradiente. Gira a malha em cada oitava para esconder os eixos."""
    field = 0
    for i in range(octaves):
        x, y = .8*x-.6*y+rng.random(), .6*x+.8*y+rng.random()
        a, b = np.floor(x).astype(int), np.floor(y).astype(int)
        u, v = x-a, y-b
        a -= a.min()
        b -= b.min()
        theta = rng.uniform(0, math.tau, (b.max()+2, a.max()+2))
        gx, gy = np.cos(theta), np.sin(theta)

        def dot(dx, dy):
            return gx[b+dy, a+dx]*(u-dx) + gy[b+dy, a+dx]*(v-dy)

        s, t = smooth(u), smooth(v)
        layer = ((1-s)*dot(0, 0) + s*dot(1, 0))*(1-t) + ((1-s)*dot(0, 1) + s*dot(1, 1))*t
        field += .56**i * layer
        x, y = 2.08*x, 2.08*y
    return (field-field.mean())/field.std()


def bleed(rgb, mask):
    # Prolonga só a cor, inclusive nos cantos. O alfa continua exatamente zero.
    while not mask.all():
        for axis in (0, 1):
            for step in (-1, 1):
                src = np.s_[1:] if step == 1 else np.s_[:-1]
                dst = np.s_[:-1] if step == 1 else np.s_[1:]
                valid = mask.swapaxes(0, axis)
                color = rgb.swapaxes(0, axis)
                fill = valid[src] & ~valid[dst]
                color[dst][fill] = color[src][fill]
                valid[dst] |= fill


def cell(index):
    rng = np.random.default_rng(21460 + index)
    y, x = (np.mgrid[:256, :256] - 127.5)/100
    trail = index >= 4
    if trail:
        # O eixo dos fiapos se curva no vento. Comprimir só a altura preserva o comprimento.
        y = 3.35*(y - .046*np.sin(4.5*x + index*2.7))
    stretch = .61 if trail else 1
    dx = fbm(rng, x*stretch*1.6, y*1.3, 4)
    dy = fbm(rng, x*stretch*1.3, y*1.7, 4)
    u, v = x + .096*dx, y + .11*dy
    # Variação de espessura, canais de ar e filamentos nas dobras.
    folds = fbm(rng, u*stretch*2.15, v*2.65)
    fine = fbm(rng, u*stretch*4.3, v*5.8)
    vein = np.exp(-1.65*(folds + .18*fine + 1.25)**2)
    thickness = np.exp(-1.95*(u*u+v*v) + .40*folds + .21*fine - .86*vein)
    # Extinção óptica no miolo e uma queda longa até a faixa de segurança de 28 px.
    radius = (abs(x)**2.7 + abs(y)**2.7)**(1/2.7)
    alpha = -np.expm1(-1.62*thickness) * smooth((1-radius)/.61)
    alpha = np.rint(230*alpha/alpha.max()).astype('uint8')
    light = smooth(.58 - .65*y + .105*dx + .065*fine + .035*folds)
    rgb = np.rint([186, 194, 204] + light[..., None]*[69, 61, 51]).astype('uint8')
    bleed(rgb, alpha > 0)
    return np.dstack((rgb, alpha))


def sheet():
    ATLAS.parent.mkdir(parents=True, exist_ok=True)
    PREV.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.hstack([cell(i) for i in range(6)])).save(ATLAS)
    atlas = Image.open(ATLAS)
    y, x = np.ogrid[:256, :1536]
    check = np.where((x//16+y//16)%2, 166, 126).astype('uint8')
    proof = Image.new("RGB", (1536, 512), "#253548")
    proof.paste(Image.fromarray(check), (0, 0))
    for row in (0, 256):
        proof.paste(atlas, (0, row), atlas)
    proof.save(PREV/"coruja_mae_nevoa_volume_folha.png")
    return [atlas.crop((i*256, 0, (i+1)*256, 256)).resize((128, 128), Image.Resampling.BOX)
            for i in range(6)]


def shroud(delta):
    """Uma distribuição em espaço dos ossos para as duas câmeras. Medidas em metros."""
    rng = np.random.default_rng(214)
    rand = rng.uniform
    layers = []

    def bank(bone, anchor, count, spread, radii, trail=False):
        for i in range(count):
            offset = rand(-1, 1, 3) * spread
            pos = SCALE*(delta[bone] @ (Vector(anchor) + Vector(offset)/SCALE))
            if trail:
                pos.y += rand(3, 14)
                angle = rand(-.36, .36)
            else:
                angle = rand(0, math.tau)
            shape = 4+i%2 if trail else i%4
            # Níveis 5 a 10 de uma rampa de dez, com opacidade máxima de 0,5.
            layers.append((pos, rand(*radii), angle, shape, rng.integers(5, 11)/20))

    bank("body", (0, 0, 0), 20, (7, 10, 9), (11, 22))
    bank("head", (0, -.48, .09), 10, (6, 6, 6), (8, 14))
    bank("tail", (0, .72, 0), 14, (8, 6, 7), (15, 25))
    for side, sign in (("r", -1), ("l", 1)):
        bank("wing_"+side, (.67*sign, 0, 0), 9, (4, 9, 7), (9, 18))
        bank("wing2_"+side, (1.62*sign, 0, 0), 12, (6, 8, 6), (8, 17))
        bank("wing2_"+side, (1.49*sign, 0, 0), 12, (8, 6, 6), (12, 24), True)
    return layers


def compose(sc, tmp, textures, layers, eyes, distance):
    w, h = SIZE
    cam = sc.camera
    view = Vector((.13, -1, -.255)).normalized()
    cam.location = Vector((0, -1, .45)) + distance*view
    cam.rotation_euler = (-view).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = str(tmp/"raw.png")
    bpy.ops.render.render(write_still=True)
    raw = np.asarray(Image.open(tmp/"raw.png"), dtype="f")
    depth = np.asarray(Image.open(tmp/"mistdepth.png"), dtype="f")*(85/65535)
    focus = w*cam.data.lens/cam.data.sensor_width
    y, x = np.ogrid[:h, :w]
    ray = np.sqrt(1 + ((x-w/2)/focus)**2 + ((y-h/2)/focus)**2).astype("f")
    inv = cam.matrix_world.inverted()

    def project(point):
        a, b, z = inv @ point
        return -z, w/2-focus*a/z, h/2+focus*b/z

    # Fundo claro, fog exp2 e a silhueta fria da mãe contra a luz.
    mist = np.array([223, 235, 245], "f")
    sky = mist + ((.45-y/h)*31 - 44*(x/w-.44)**2)[..., None]
    density = .014 if distance == 60 else .022
    seen = np.exp(-(density*depth)**2)
    shade = raw[:, :, :3]*(.24 if distance == 60 else .66) + [12, 22, 34]
    bird = shade*seen[..., None] + mist*(1-seen[..., None])
    image = Image.fromarray(np.clip(sky+(bird-sky)*raw[:, :, 3:]/255, 0, 255).astype("uint8"))
    # O passe Mist mede distância ao olho, e os planos estão em Z de câmera.
    zbuf = depth/ray
    planes = [(*project(p), r, angle, i, a) for p, r, angle, i, a in layers]
    for z, cx, cy, radius, angle, i, opacity in sorted(planes, reverse=True):
        size = focus*radius/z
        left, top = max(0, int(cx-size)), max(0, int(cy-size))
        right, bottom = min(w, math.ceil(cx+size)), min(h, math.ceil(cy+size))
        if right <= left or bottom <= top:
            continue
        # Inversa da rotação e da escala, amostrando a célula já reduzida a 128.
        c, s = math.cos(angle)*64/size, math.sin(angle)*64/size
        dx, dy = left-cx, top-cy
        matrix = (c, s, 64+c*dx+s*dy, -s, c, 64-s*dx+c*dy)
        through = math.exp(-(density*z)**2)
        tint = np.array([.86, .90, .95, opacity])
        tex = np.asarray(textures[i])*tint
        tex[:, :, :3] = mist + (tex[:, :, :3]-mist)*through
        plane = Image.fromarray(np.rint(tex).astype("uint8")).transform(
            (right-left, bottom-top), Image.Transform.AFFINE, matrix, Image.Resampling.BILINEAR)
        alpha = np.array(plane.getchannel("A"))
        alpha[zbuf[top:bottom, left:right] < z] = 0
        image.paste(plane, (left, top), Image.fromarray(alpha))

    # Anéis luminosos sem fog, presos aos marcadores da íris.
    rgb = np.array(image, dtype="f")
    for eye in eyes:
        z, u, v = project(eye)
        r = np.hypot(x-u, y-v)/(.67*focus/z)
        glow = .68*np.exp(-((r-.85)/.25)**2) + .32*np.exp(-.62*r*r) + .12*np.exp(-.08*r*r)
        rgb += glow[..., None]*[54, 181, 255]
    image = Image.fromarray(np.clip(rgb, 0, 255).astype("uint8"))
    ImageDraw.Draw(image).text((28, 25), f"{distance} m", font=ImageFont.load_default(23), fill="#334d65")
    return image


def main():
    textures = sheet()
    rig = B.Rig("Albatross")
    sc, skin = scene_for(rig)
    delta = rig.fk(P(21, -26, 4, -3, 20, 15, 20, -12, torcao=-6, banco=-4).bones())
    skin.pose(delta)
    for ob, _ in skin.parts:
        ob.scale = (SCALE,)*3
    eyes = []
    for name in ("olho_r", "olho_l"):
        x, y, z = skin.data["markers"][name]["pos"]
        eyes.append(SCALE*(delta["head"] @ Vector((x, -y, z))))
    layers = shroud(delta)
    sc.camera.data.lens = 33
    sc.render.resolution_x, sc.render.resolution_y = SIZE
    sc.cycles.samples = 24
    w, h = SIZE
    proof = Image.new("RGB", (w, 2*h+4), "#344759")
    with TemporaryDirectory() as folder:
        tmp = Path(folder)
        mist_pass(sc, tmp)
        for row, distance in enumerate((60, 25)):
            proof.paste(compose(sc, tmp, textures, layers, eyes, distance), (0, row*(h+4)))
    proof.save(PREV/"coruja_mae_nevoa_volume.png")


if __name__ == "__main__":
    main()
