"""Coruja-mãe | blender -b --factory-startup -P blender/bosses/anims_mae.py

Sem argumentos, exporta e gera todas as prévias. Depois de --, use json para
só exportar ou nomes de clipes e/ou nevoa para renderizar a partir do JSON.
"""
import json
import math
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
from typing import NamedTuple

import bpy
from mathutils import Matrix, Quaternion, Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import bosslib as B
from anims import FPS, X, Y, kf, owl, r5, ss

FILE = Path(B.ANIMS) / "boss_214_mae.anim.json"
PREV = Path(B.PREV)
BASE = "Albatross"


class P(NamedTuple):
    # Graus. Olhar em relação ao horizonte (+ para baixo), não ao peito.
    # Na malha, os pés estão abaixo do pivô e a frente é -Y, logo avanço = -X.
    asa: float
    ponta: float
    recuo: float
    dobra: float
    peito: float
    olhar: float
    pes: float
    cauda: float
    bico: float = 0
    torcao: float = 0
    guinada: float = 0
    banco: float = 0
    assimetria: float = 0

    def bones(self):
        d = owl(self.asa + self.assimetria, self.asa - self.assimetria,
                self.ponta, self.recuo, self.dobra, self.peito + self.olhar,
                self.guinada, self.bico, self.cauda, self.pes, self.peito)
        d["body"].insert(0, (Y, self.banco))
        for side in ("r", "l"):
            d["wing_" + side].append((X, self.torcao))
            d["wing2_" + side].append((X, self.torcao * .4))
        return d


def motion(*keys):
    """Hermite monotônica por canal. Passa pelos acentos sem frear em toda chave."""
    times, poses = zip(*keys)
    tangents = []
    for i, t in enumerate(times):
        if i == 0 or i == len(keys) - 1:
            tangents.append([0] * len(P._fields))
            continue
        slopes = []
        for a, b, c in zip(*poses[i-1:i+2]):
            left = (b-a)/(t-times[i-1])
            right = (c-b)/(times[i+1]-t)
            slopes.append(2*left*right/(left+right) if left*right > 0 else 0)
        tangents.append(slopes)

    def sample(t):
        for i, (a, b) in enumerate(zip(times, times[1:])):
            if t <= b:
                u = (t-a)/(b-a)
                f = ss(t, a, b)
                return P(*(v + (w-v)*f + (b-a)*u*(1-u)*((1-u)*m-u*n)
                           for v, w, m, n in zip(poses[i], poses[i+1], tangents[i], tangents[i+1])))
        return poses[-1]
    return sample


GLIDE = P(9, -5, 4, 4, 2, 8, 39, -3)
HOVER = P(14, -6, -10, 8, 49, 5, -25, -17, 0, 10)
HIGH = P(38, 6, -5, -5, 3, 15, 42, -6, 0, -10)
LOW = P(1, -11, 32, 22, -6, 9, -68, 5, 6, -6)
DIVE = P(46, 6, 39, 32, -6, 27, -75, 9, 0, -7)
MANTLE = P(-4, -41, -10, -11, 15, 29, -40, -7, 0, 11)
COIL = P(54, -21, 24, 32, 43, 10, -22, -18, 0, -12)


def chick(t):
    # Pancada, trava, três pedidos de socorro. Os ombros perdem o sincronismo.
    hit = kf(t, [(0, 0), (.1, 1), (.25, 0)])
    strain = ss(t, .08, .29)*(1-ss(t, 2.14, 2.6))
    call = jaw = 0
    for i, start in enumerate((.35, 1.15, 1.95)):
        u = t-start
        call += kf(u, [(-.18, 0), (.03, 1), (.18, .91), (.46, 0)])
        jaw += kf(u, [(-.12, 0), (0, 34+i*2), (.12, 32), (.32, 0)])
    phase = math.tau*(2.65*t + .11*math.sin(8*t))
    tremor = math.sin(math.tau*7*t)*strain
    right = math.sin(phase)
    left = math.sin(phase*.91 + 1.2)
    return P(9-27*hit+strain*(13+10*(right+left)), -5-23*strain+9*strain*math.sin(phase-.8),
             4+27*strain+18*hit, 4+23*strain, 2+23*hit+strain*32+12*call+2*tremor,
             8+14*hit-42*strain-27*call+tremor, 39-63*strain-30*hit,
             -3-19*strain+6*strain*left, jaw, 7*strain, 9*strain*math.sin(4*t),
             -13*hit+2*tremor, 10*strain*(right-left)+11*hit)


# Nas recuperações a mão dobra e fica para trás antes de ultrapassar o cotovelo.
stroke = motion(
    (0, GLIDE), (.25, P(12,-9,6,10,2,8,39,-4)),
    (.72, P(46,-15,13,23,0,8,41,-7,0,-11)),
    (.91, P(43,6,5,3,-2,8,40,-5,0,-4)),
    (1.22, P(-11,19,-8,-4,3,8,38,3,0,10)),
    (1.48, P(-37,-6,-5,3,6,8,36,6,0,8)),
    (1.64, P(-31,-18,3,13,5,8,36,4,0,1)), (2, GLIDE))


def cruise(t):
    bank = math.sin(math.pi*t/2)
    return stroke(t % 2)._replace(banco=1.4*bank, assimetria=2*bank)


def hover(t):
    phase = math.pi*t
    s, c = math.sin(phase), math.cos(phase)
    return P(12+43*s, 16*math.sin(phase-.9), -12+12*c, 4+25*max(0,c)**2,
             50-4*s, 5, -25-6*math.cos(phase-.45), -16-6*s, 0, 8-14*c)


def skim(t):
    a = math.tau*t
    s = math.sin(a)
    return LOW._replace(asa=1+3*s, ponta=-11+4*math.sin(a-.7), peito=-6+2*s,
                        cauda=5-4*s, banco=3*s, assimetria=-2*s)


def dive(t):
    s = math.sin(math.tau*t/.8)
    return DIVE._replace(asa=46+2*s, dobra=32-3*s, cauda=9+3*s, peito=-6-s)


def clips():
    # Duração, laço, função de pose, marcadores de jogo.
    return {
        "FilhoteChama": (2.6, False, chick, [(t, "pio") for t in (.35, 1.15, 1.95)]),
        "MaeChegada": (3., True, motion(
            (0, HIGH), (.85, P(36,5,-4,-4,4,15,42,-4,0,-9)),
            (1.6, P(43,4,-3,-3,1,15,44,-8,0,-12)),
            (1.78, P(29,14,-7,-5,0,15,42,-7,0,-4)),
            (1.9, P(2,19,-11,-4,3,15,38,0,0,9)),
            (2.2, P(-39,-4,-6,1,9,15,33,8,0,12)),
            (2.34, P(-34,-18,2,13,8,15,34,7,0,5)),
            (2.68, P(14,-22,12,23,4,15,39,0,0,-10)),
            (3, HIGH)), [(1.9, "batida")]),
        "MaeRugido": (2.2, False, motion(
            (0, HIGH), (.42, P(1,-4,1,0,49,5,-27,-21,0,20)),
            (.65, P(16,-11,-6,8,54,-8,-29,-22,0,16)),
            (.96, P(61,-1,-14,6,59,-38,-31,-19,2,1)),
            (1.08, P(49,12,-19,-6,56,-30,-34,-17,10,5)),
            (1.2, P(13,18,-18,-9,35,12,-42,-9,39,18)),
            (1.49, P(-39,-6,-12,2,29,16,-40,3,38,14)),
            (1.68, P(-32,-21,-4,14,32,12,-36,-2,31,7)),
            (2.2, HOVER)), [(1.2, "rugido")]),
        "MaeVoo": (4., True, cruise, []),
        "MaePairar": (2., True, hover, []),
        "MaeRasanteAviso": (1.1, False, motion(
            (0, GLIDE), (.28, P(3,-17,7,14,24,8,2,-11)),
            (.72, P(61,-9,15,14,43,8,-16,-19,0,-9)),
            (.88, P(57,8,22,9,32,8,-29,-15,4,-11)),
            (1.1, P(10,-15,38,33,-12,9,-62,6,6,-8))), [(1.1, "rasante_inicio")]),
        "MaeRasante": (1., True, skim, []),
        "MaeRasanteSaida": (1.5, False, motion(
            (0, skim(0)), (.36, P(56,-12,9,16,24,3,-46,-18,5,-9)),
            (.49, P(48,11,-4,0,39,-4,-28,-22,0,2)),
            (.86, P(-42,1,-12,-3,42,-9,3,-9,0,17)),
            (1.03, P(-36,-19,-2,14,31,-4,19,-2,0,7)), (1.5, GLIDE)), []),
        "MaeGarrasAviso": (1., False, motion(
            (0, HOVER), (.32, P(19,-12,-3,13,30,26,7,-10)),
            (.75, P(59,1,12,4,21,27,40,-13,0,-8)),
            (1, P(54,8,32,24,4,27,34,-5,0,-10))), [(1., "mergulho")]),
        "MaeGarrasMergulho": (.8, True, dive, []),
        "MaeGarrasImpacto": (1.1, False, motion(
            (0, DIVE), (.05, P(41,10,28,30,5,28,-80,8)),
            (.24, P(11,16,-6,-6,25,32,-57,-2,11,12)),
            (.49, P(-9,-36,-16,-13,12,34,-38,-10,6,14)),
            (.72, P(1,-43,-12,-11,17,27,-42,-6,0,9)),
            (.95, MANTLE), (1.1, MANTLE)), [(.05, "impacto")]),
        "MaeDecola": (1.3, False, motion(
            (0, MANTLE), (.24, P(56,-7,-4,8,32,16,-38,-20,0,-6)),
            (.35, P(23,19,-16,-6,39,7,-29,-18,4,16)),
            (.61, P(-44,-4,-11,1,44,-5,-13,-5,0,19)),
            (.79, P(-30,-23,2,20,32,-6,10,-3,0,4)),
            (1.12, P(20,-13,9,14,12,3,32,-7,0,-7)), (1.3, GLIDE)), [(.35, "rajada")]),
        "MaeGrito": (1.9, False, motion(
            (0, HOVER), (.33, P(-4,-14,3,15,35,14,-11,-5)),
            (1., P(38,-8,9,18,55,-25,-26,-19,0,-6)),
            (1.3, P(47,4,10,12,60,-40,-30,-23,0,-8)),
            (1.4, P(18,7,-9,-4,36,13,-35,-12,39,12)),
            (1.57, P(0,-6,-16,-8,30,18,-35,-5,39,17)),
            (1.9, P(12,-8,-10,6,43,9,-26,-15,33,10))), [(1.4, "grito_golpe")]),
        "MaeChuva": (1.4, False, motion(
            (0, HOVER), (.3, P(2,-17,6,13,39,0,-17,-10)),
            (.94, P(58,-5,-11,1,50,-48,-24,-20,7,-9)),
            (1.2, P(48,8,-21,-7,47,-63,-26,-16,36,-5)),
            (1.4, P(18,3,-13,3,46,-12,-25,-15,9,8))), [(1.2, "chuva_solta")]),
        "MaePenasAviso": (.8, False, motion(
            (0, HOVER), (.24, P(2,-19,-9,8,38,10,-19,-11,0,14)),
            (.62, P(48,-26,17,27,44,10,-22,-16,0,-9)), (.8, COIL)), []),
        "MaePenas": (.55, False, motion(
            (0, COIL), (.1, P(49,-6,17,23,41,10,-22,-14,0,-6)),
            (.25, P(2,12,-28,-13,27,11,-28,-5,8,19)),
            (.32, P(-12,-2,-33,-16,25,12,-29,-1,6,21)),
            (.44, P(18,-26,-6,14,34,10,-25,-9,0,4)), (.55, COIL)), [(.25, "penas_solta")]),
        "MaePio": (.8, False, motion(
            (0, GLIDE), (.19, P(23,-8,9,12,12,-21,33,-8)),
            (.3, P(20,1,4,3,5,13,31,-3,36,5)),
            (.44, P(12,5,-2,0,2,16,32,2,29,7)),
            (.65, P(4,-2,0,4,4,5,37,1)), (.8, GLIDE)), [(.3, "pio")]),
        "MaeMorte": (3., False, motion(
            (0, GLIDE), (.23, P(42,-18,14,19,36,-51,6,-17,29,-4,13,-11,16)),
            (.52, P(-17,7,-10,3,24,-32,-24,-9,22,12,18,-18,-17)),
            (.93, P(38,-14,11,23,9,-6,9,3,12,-6,5,10,-21)),
            (1.2, P(8,16,16,7,-8,24,16,-5,9,6,-9,17,14)),
            (1.65, P(-49,-22,12,7,-12,53,-15,-19,13,9,-24,-7,-8)),
            (2., P(-28,-24,21,16,-6,42,-8,-8,8,2,-18,-12,7)),
            (2.58, P(-39,-28,16,13,-9,49,-13,-14,11,6,-21,-9,4))), [(1.2, "queda")]),
    }


def export(rig):
    rest = {b: {"lp": list(map(r5, p)), "lr": list(map(r5, q))}
            for b, (p, q) in rig.local_unity(rig.fk({})).items()}
    out = dict(boss="coruja_mae", id=214, base=BASE, mode="bones", fps=FPS,
               interp="linear", parents=rig.parent, rest=rest,
               notes="Rotação local = descanso * inverse(rest.lr) * lr. Posições constantes.",
               clips={})
    for name, (length, loop, pose, events) in clips().items():
        bones = {b: dict(lp=[[0., *rest[b]["lp"]], [length, *rest[b]["lp"]]], lr=[])
                 for b in rig.bones}
        for i in range(round(length*FPS)+1):
            t = i/FPS
            local = rig.local_unity(rig.fk(pose(t).bones()))
            for b, (_, q) in local.items():
                track = bones[b]["lr"]
                if track and sum(a*c for a,c in zip(track[-1][1:], q)) < 0:
                    q = [-x for x in q]
                track.append([t, *map(r5, q)])
        out["clips"][name] = dict(length=length, loop=loop, bones=bones, sounds=[],
                                   events=[dict(t=t, name=e) for t,e in events])
    FILE.write_text(json.dumps(out, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")


def quat(x, y, z, w):
    return Quaternion((w, x, y, z)).normalized()


def playback(rig, data, clip):
    """Reproduz os lr gravados. Conjuga o delta local pela bindpose de cada osso."""
    bases = {b: B.S @ rig.world_u[b] for b in rig.bones}
    inv = {b: m.inverted() for b, m in bases.items()}
    rest = {b: quat(*v["lr"]).inverted() for b, v in data["rest"].items()}
    frames = []
    for i in range(round(clip["length"] * FPS)+1):
        delta = {}
        for b in rig.order():
            q = quat(*clip["bones"][b]["lr"][i][1:])
            m = bases[b] @ (rest[b] @ q).to_matrix().to_4x4() @ inv[b]
            parent = rig.parent[b]
            delta[b] = delta[parent] @ m if parent else m
        frames.append(delta)
    return frames


class Skin:
    """Uma carga do HTFM. Mesma soma ponderada de B.load_htfm para cada quadro."""
    def __init__(self, model, rig):
        import numpy as np
        self.rig = rig
        self.parts = []
        self.data = json.loads((Path(B.MODELS)/(model+".htfm")).read_text())
        for ob, p in zip(B.load_htfm(model), self.data["parts"]):
            xyz = np.array(p["v"]).reshape(-1, 3)*[1, -1, 1]
            bw = np.array(p["bw"]).reshape(-1, 8)
            weights = bw[:, 4:]/bw[:, 4:].sum(axis=1, keepdims=True)
            points = np.column_stack([xyz, np.ones(len(xyz))])
            groups = []
            for index in range(len(rig.bones)):
                rows, slots = np.where((bw[:, :4] == index) & (weights > 0))
                groups.append((rows, points[rows]*weights[rows, slots, None]))
            self.parts.append((ob, groups))

    def deform(self, delta):
        import numpy as np
        mats = [np.array(delta[b])[:3].T for b in self.rig.bones]
        for ob, groups in self.parts:
            xyz = np.zeros((len(ob.data.vertices), 3))
            for (rows, points), mat in zip(groups, mats):
                xyz[rows] += points @ mat
            yield ob, xyz

    def pose(self, delta):
        for ob, xyz in self.deform(delta):
            ob.data.vertices.foreach_set("co", xyz.astype("f").ravel())
            ob.data.update()


def scene_for(rig, chick=False):
    from coruja_mae import studio
    B.H.clear_scene()
    skin = Skin("boss_coruja" if chick else "boss_coruja_mae", rig)
    studio()
    sc = bpy.context.scene
    sc.render.film_transparent = True
    sc.render.image_settings.color_mode = "RGBA"
    sc.render.image_settings.compression = 10
    sc.render.use_persistent_data = True
    sc.cycles.samples = 9
    sc.cycles.max_bounces = 0
    sc.cycles.use_denoising = False
    cam = bpy.data.objects.new("Câmera", bpy.data.cameras.new("Lente"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, skin


# Azimute em relação à frente, elevação, oito instantes a 20 fps.
# Reservar o quadro exato de cada golpe, inclusive os eventos na última chave.
SHOTS = {
    "FilhoteChama": (13, 16, [0,2,7,16,23,31,39,52]),
    "MaeChegada": (0, -14, [0,20,32,36,38,44,49,55]),
    "MaeRugido": (22, -7, [0,8,15,20,24,30,36,44]),
    "MaeVoo": (26, 13, [0,15,23,30,40,55,64,71]),
    "MaePairar": (32, -7, range(0,40,5)),
    "MaeRasanteAviso": (37, 7, [0,5,9,13,16,18,20,22]),
    "MaeRasante": (24, -15, [0,3,5,8,10,13,15,18]),
    "MaeRasanteSaida": (37, 3, [0,4,8,12,17,21,25,30]),
    "MaeGarrasAviso": (32, -14, [0,3,6,9,12,15,18,20]),
    "MaeGarrasMergulho": (14, -24, range(0,16,2)),
    "MaeGarrasImpacto": (20, -9, [0,1,3,5,7,10,14,22]),
    "MaeDecola": (28, 1, [0,3,5,7,10,13,19,26]),
    "MaeGrito": (39, -6, [0,7,15,21,26,28,32,38]),
    "MaeChuva": (27, 4, [0,6,11,16,20,24,26,28]),
    "MaePenasAviso": (31, 8, [0,2,5,7,9,12,14,16]),
    "MaePenas": (30, 14, [0,2,4,5,6,7,9,11]),
    "MaePio": (46, -9, [0,2,4,6,8,10,13,16]),
    "MaeMorte": (19, 4, [0,5,10,18,24,33,40,60]),
}


def frame_camera(sc, skin, frames, azimuth, elev):
    import numpy as np
    az, el = map(math.radians, (azimuth-90, elev))
    view = Vector((math.cos(az)*math.cos(el), math.sin(az)*math.cos(el), math.sin(el)))
    q = view.to_track_quat("Z", "Y")
    basis = np.array(q.to_matrix())[:, :2]
    lo, hi = np.full(2, 100.), np.full(2, -100.)
    for delta in frames:
        for _, points in skin.deform(delta):
            xy = points @ basis
            lo, hi = np.minimum(lo, xy.min(axis=0)), np.maximum(hi, xy.max(axis=0))
    sc.render.resolution_x, sc.render.resolution_y = 1024, 720
    cam = sc.camera
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 1.105*max((hi-lo)*[1, 1024/720])
    cam.rotation_euler = q.to_euler()
    cam.location = q @ Vector((*((lo+hi)/2), 12))


def video(path, size):
    cmd = ["ffmpeg", "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24",
           "-s", "%dx%d" % size, "-r", str(FPS), "-i", "-", "-c:v", "libx264",
           "-crf", "15", "-pix_fmt", "yuv420p", "-movflags", "+faststart", str(path)]
    return subprocess.Popen(cmd, stdin=subprocess.PIPE)


def sheet(path, name, clip, cells):
    from PIL import Image, ImageDraw, ImageFont
    width, height = 512, 360
    ink, frost = "#d5ebf8", "#7fe8ff"
    strip = Image.new("RGB", (8*width, height+96), "#091827")
    draw = ImageDraw.Draw(strip)
    font = ImageFont.load_default(21)
    small = ImageFont.load_default(17)
    draw.text((20,24), name, font=font, anchor="lm", fill=ink)
    label = "LOOP" if clip["loop"] else "UMA VEZ"
    draw.text((strip.width-20,24), f'{label}    /    {clip["length"]:.2f} s    /    20 fps',
              font=small, anchor="rm", fill=frost)
    events = {round(e["t"]*FPS): e["name"] for e in clip["events"]}
    for i, (frame, cell) in enumerate(cells.items()):
        x = i*width
        strip.paste(cell.resize((width,height), Image.Resampling.LANCZOS), (x,48))
        draw.line((x,48,x,height+48), fill="#091827", width=2)
        label = f"{frame/FPS:.2f} s"
        if frame in events:
            label += "    /    " + events[frame]
            draw.rectangle((x+2,height+46,x+width-1,height+48), fill=frost)
        draw.text((x+width/2,height+71), label, font=font, anchor="mm",
                  fill=frost if frame in events else ink)
    strip.save(path)


def preview(sc, skin, name, clip, frames, tmp):
    from PIL import Image
    az, el, marks = SHOTS[name]
    frame_camera(sc, skin, frames, az, el)
    size = sc.render.resolution_x, sc.render.resolution_y
    bg = Image.linear_gradient("L").resize(size).point(lambda p: 255-p)
    bg = Image.composite(Image.new("RGB",size,"#102339"), Image.new("RGB",size,"#36607b"), bg)
    path = PREV / ("coruja_mae_anim_" + name)
    cells = {}
    sc.render.filepath = str(tmp/"pose.png")
    with video(path.with_suffix(".mp4"), size) as enc:
        for i, delta in enumerate(frames):
            if i == len(frames)-1 and i not in marks:
                break
            skin.pose(delta)
            bpy.ops.render.render(write_still=True)
            with Image.open(sc.render.filepath) as fg:
                im = bg.copy()
                im.paste(fg, mask=fg.getchannel("A"))
            if i in marks:
                cells[i] = im
            if i < len(frames)-1:
                enc.stdin.write(im.tobytes())
    if enc.returncode:
        raise RuntimeError(path)
    assert list(cells) == list(marks)
    sheet(path.with_suffix(".png"), name, clip, cells)


def main(args):
    rig = B.Rig(BASE)
    if not args or "json" in args:
        export(rig)
    data = json.loads(FILE.read_text(encoding="utf-8"))
    with TemporaryDirectory() as folder:
        tmp = Path(folder)
        for is_chick in (True, False):
            names = [n for n in data["clips"] if (n == "FilhoteChama") == is_chick
                     and (not args or n in args)]
            if names:
                sc, skin = scene_for(rig, is_chick)
                for name in names:
                    clip = data["clips"][name]
                    preview(sc, skin, name, clip, playback(rig, data, clip), tmp)
        if not args or "nevoa" in args:
            mist(rig, playback(rig, data, data["clips"]["MaeChegada"]), tmp)


def glacier():
    """Seracs em planos sucessivos, abrindo um corredor no gelo."""
    import random
    rng = random.Random(214)
    colors = [(0.012, .045, .105), (.018, .115, .21), (.06, .24, .36),
              (.15, .45, .61), (.45, .78, .88), (.86, .97, 1)]
    mats = []
    for rgb in colors:
        m = bpy.data.materials.new("Geleira")
        m.use_nodes = True
        m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*rgb, 1)
        mats.append(m)
    faces, vertices, shades = [], [], []

    def tri(a, b, c, index):
        i = len(vertices)
        faces.append((i,i+1,i+2))
        vertices.extend([a,b,c])
        shades.append(index)

    def shard(x, y, radius, height, lean):
        phase = rng.uniform(0, math.tau)
        rings = []
        for h, r in [(-.1, 1), (.72, .68), (1, .24)]:
            ring = []
            for j in range(5):
                a = phase + math.tau*j/5
                ring.append((x+lean*h+radius*r*math.cos(a), y+radius*r*math.sin(a),
                             height*(h+rng.uniform(-.16,.05))))
            rings.append(ring)
        for j in range(5):
            for k in range(2):
                a,b = rings[k][j-1], rings[k][j]
                c,d = rings[k+1][j], rings[k+1][j-1]
                shade = rng.randrange(3) + k
                tri(a,b,c,shade)
                tri(c,d,a,shade+rng.randrange(2))
            tri(rings[2][j-1],rings[2][j],(x+lean,y,1.06*height),5)

    for side in [-1,1]:
        for depth in (60, 36, 21, 12, 8):
            for j in range(9):
                y = depth*rng.uniform(.85,1.2)
                side_frac = rng.uniform(.2 if depth > 28 else .37, .69)
                h = y*rng.uniform(.18,.65)*side_frac
                shard(side*y*side_frac, y, y*rng.uniform(.028,.094), h,
                      side*rng.uniform(-.23,.32)*h)
        for j in range(70):
            y = rng.uniform(5,35)
            shard(side*y*rng.uniform(.16,.66),y,rng.uniform(.1,.72),rng.uniform(.08,.63),.1)
    for j in range(34):
        x = rng.uniform(-35,35)
        shard(x,72,rng.uniform(2,6),rng.uniform(3,11),rng.uniform(-3,3))
    tri((-100,-10,0),(100,-10,0),(0,150,0),4)
    mesh = bpy.data.meshes.new("Passagem")
    mesh.from_pydata(vertices, [], faces)
    B.H.new_obj("Geleira",mesh)
    for mat in mats:
        mesh.materials.append(mat)
    mesh.polygons.foreach_set("material_index", shades)


def mist_pass(sc, tmp):
    # Saída linear separada para compor os bancos de névoa em função da distância.
    sc.view_layers[0].use_pass_mist = True
    settings = sc.world.mist_settings
    settings.use_mist = True
    settings.start, settings.depth, settings.falloff = 0, 85, "LINEAR"
    tree = bpy.data.node_groups.new("Bruma", "CompositorNodeTree")
    sc.compositing_node_group = tree
    layers = tree.nodes.new("CompositorNodeRLayers")
    dist = tree.nodes.new("CompositorNodeOutputFile")
    dist.directory = str(tmp)
    dist.file_name = "mist"
    dist.format.media_type = "IMAGE"
    dist.format.file_format = "PNG"
    dist.format.color_mode = "BW"
    dist.format.color_depth = "16"
    dist.save_as_render = False
    dist.file_output_items.clear()
    dist.file_output_items.new("FLOAT", "depth")
    tree.links.new(layers.outputs["Mist"], dist.inputs[0])
    tree.interface.new_socket(name="Image", in_out="OUTPUT", socket_type="NodeSocketColor")
    output = tree.nodes.new("NodeGroupOutput")
    tree.links.new(layers.outputs["Image"], output.inputs[0])


def approach(sc, skin, delta, t):
    from bpy_extras.object_utils import world_to_camera_view
    cam = sc.camera
    cam.location = (0,0,1.8)
    cam.data.lens = 29
    cam.rotation_euler = (math.radians(104 + 17*ss(t,1.53,2.32) + 7*ss(t,2.35,3.16)),0,0)
    # 8 vezes o filhote de 1,15 m. A trajetória só existe na prévia.
    pos = Vector((0, 68-17*t, 11.4 + 4.1*ss(t,1.54,2.17) - 3.8*ss(t,2.2,3)))
    skin.pose(delta)
    for ob, _ in skin.parts:
        ob.scale = (9.2,)*3
        ob.location = pos
    bpy.context.view_layer.update()
    eyes = []
    for name in ("olho_r","olho_l"):
        x,y,z = skin.data["markers"][name]["pos"]
        point = pos + 9.2*(delta["head"] @ Vector((x,-y,z)))
        u,v,_ = world_to_camera_view(sc,cam,point)
        eyes.append((u,1-v))
    return eyes


class Blizzard:
    """Composição do passe Mist. Camadas de vento deslizam a velocidades diferentes."""
    def __init__(self, size):
        import numpy as np
        from PIL import Image
        w,h = size
        self.size = size
        self.y, self.x = np.ogrid[:h,:w]
        self.x = self.x.astype("f")/w
        self.y = self.y.astype("f")/h
        rng = np.random.default_rng(214)
        self.clouds = []
        for i in range(2):
            tex = np.zeros((h*2, w*2), dtype="f")
            for j in range(7):
                noise = rng.standard_normal((12 << j, (9+i*3) << j), dtype="f")
                tex += .64**j*np.array(Image.fromarray(noise).resize((2*w,2*h), Image.Resampling.BICUBIC))
            self.clouds.append(tex)
        self.flakes = rng.random((1500,4))

    def composite(self, tmp, eyes, t):
        import numpy as np
        from PIL import Image, ImageDraw, ImageFilter
        w,h = self.size
        x,y = self.x,self.y
        tilt = ss(t,1.53,2.32) + .42*ss(t,2.35,3.16)
        def cloud(i, speed):
            dx = round(w*(.1+t*speed))
            dy = round(h*(.54-tilt*.27-t*speed*.26))
            return self.clouds[i][dy:dy+h, dx:dx+w]
        a,b = cloud(0,.038), cloud(1,.107)
        d = np.asarray(Image.open(tmp/"mistdepth.png"),dtype="f")*(85/65535)
        raw = np.asarray(Image.open(tmp/"raw.png"), dtype="f")
        center = np.exp(-((x-.5)**2*6+(y-.36)**2*2.6))
        light = np.clip(.19 + .64*center + .21*y + .095*a + .032*b, 0, 1.05)
        sky = np.array([32,67,107], "f") + light[:,:,None]*np.array([190,176,146], "f")
        # A contraluz expõe só o contorno à distância. A luz frontal chega depois.
        reveal = np.clip((51-d)/32, 0, 1)**2
        shade = raw[:,:,:3] * (reveal*.90+.048)[:,:,None] * np.array([.66,.86,1.], "f") + np.array([4,14,30], "f")
        bank = np.exp(-((y-.71-.39*tilt)/.21)**2)
        density = np.clip(.013 + .004*b + .001*a + .033*bank, .006, .065)
        through = np.exp(-density*d) * (raw[:,:,3]/255)
        color = sky+(shade-sky)*through[:,:,None]
        # O brilho acompanha os marcadores da cabeça mesmo durante a batida.
        radius = (eyes[1][0]-eyes[0][0])*.265*w
        for u,v in eyes:
            dx, dy = (x-u)*w/radius, (y-v)*h/radius
            r2 = dx**2 + dy**2
            lid = np.clip((dy + .45 + math.copysign(.45,u-.5)*dx)*7, 0, 1)
            glow = np.exp(-r2**2*2.)*lid*1.2 + np.exp(-r2*.37)*.33 + np.exp(-r2*.043)*.083
            color += glow[:,:,None]*np.array([61,177,255],"f")*(.22+.78*ss(t,.28,1.1))
        vignette = np.clip(1.06 - .91*(x-.5)**2 - .62*(y-.47)**2, .6, 1)
        im = Image.fromarray(np.clip(color*vignette[:,:,None],0,255).astype("uint8"))
        for layer in range(2):
            snow = Image.new("L", self.size)
            draw = ImageDraw.Draw(snow)
            for x0,y0,s,phase in self.flakes[0:1380] if layer == 0 else self.flakes[1380:]:
                speed = (.04+.11*s)*(1+2*layer)
                px = w*((x0-speed*t+.012*math.sin(t*3+phase*9))%1)
                py = h*((y0+speed*t*.65+.39*tilt)%1)
                r = w*(.00038+.00073*s)*(1+layer*1.4)
                draw.line((px,py,px-r*2.7,py+r), fill=int(42+phase*133), width=max(1,round(r)))
            snow = snow.filter(ImageFilter.GaussianBlur(w*(.00033+.0011*layer)))
            im.paste((227,249,255), mask=snow)
        return im


def mist(rig, frames, tmp):
    sc, skin = scene_for(rig)
    glacier()
    mist_pass(sc, tmp)
    size = (1600,900)
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.filepath = str(tmp/"raw.png")
    storm = Blizzard(size)
    path = PREV/"coruja_mae_chegada_nevoa"
    with video(path.with_suffix(".mp4"), size) as enc:
        for i,delta in enumerate(frames[:-1]):
            t = i/FPS
            eyes = approach(sc, skin, delta, t)
            sc.cycles.samples = 5 + round(12*ss(t, 1.65, 2.8))
            bpy.ops.render.render(write_still=True)
            im = storm.composite(tmp, eyes, t)
            if i == 29:
                im.save(path.with_suffix(".png"))
            enc.stdin.write(im.tobytes())
    if enc.returncode:
        raise RuntimeError(path)


if __name__ == "__main__":
    main(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
