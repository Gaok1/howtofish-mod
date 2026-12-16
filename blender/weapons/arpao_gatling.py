"""Leque de porão (C, rodada 4). Projeto em metros, sólidos em mm.
A exportação e as prévias usam Blender. As poses também rodam no Python com NumPy.
"""

import json
import math
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import numpy as np

if __name__ == "__main__":
    import sys

    sys.dont_write_bytecode = True
    here = Path(__file__).resolve().parent
    sys.path[:0] = [str(here), str(here.parent)]

from animlib import Rpiv, pt
from arpao_mag import REEL

PARENTS = {
    "GatTambor": "Gun",
    **{f"GatPa{i}": "GatTambor" for i in range(1, 5)},
    "GatEstrela": "Gun",
    "GatBraco": "Mag",
    "GatDescida": "Gun",
    "GatCaixa": "Gun",
    "GatCorredica": "Gun",
    "GatBoca": "Gun",
    "GatPresilha": "Gun",
    "GatEscora": "Gun",
    "GatIda": "Gun",
    "GatVolta": "Gun",
}
DRUM = np.array([0, 0.704, -0.113])
MOUTH = np.array([-0.154, 0.501, -0.071])
STAR = np.array([-0.188, 0.407, -0.128])
ARM = np.array([-0.065, -0.062, -0.086])
HANDLE = ARM + [-0.066, 0.074, 0.021]
OPEN = 166
PHASE = 148
KNOB = pt(Rpiv("x", PHASE, REEL) @ Rpiv("x", OPEN, ARM), HANDLE)
BRACE = (0.056, 0.316, -0.012)
PULLEY = np.array([0, 0.371, -0.133])


def blade_angle(i):
    return (-45, 45, -135, 135)[i]


def line(i):
    h = 1 if i else -1
    a = np.array([0.098, -0.018, -0.070 + h * 0.029])
    b = PULLEY + [0.051, 0, h * 0.030]
    return a, b


def _export_layers(w, objs, export):
    """O teto de export_weapon é por modelo (3500). Valida base e kit em
    separado, com os mesmos índices de osso, antes de split_closed_barrel.
    O arquivo final conserva a ordem de todas as partes preexistentes.
    """
    import weapons_v2 as W

    base, kit = [], []
    for o in objs:
        (kit if o["htf_group"].startswith("gat_") else base).append(o)
    name = "weapon_arpao.htfm"
    with TemporaryDirectory() as tmp, patch.object(W, "OUT_MODELS", tmp):
        path = Path(tmp) / name
        n = export(w, base)
        model = json.loads(path.read_text())
        k = export(w, kit)
        assert k <= 2200, k
        extra = json.loads(path.read_text())
    model["parts"].extend(extra["parts"])
    for bone, count in extra["tris_per_bone"].items():
        counts = model["tris_per_bone"]
        counts[bone] = counts.get(bone, 0) + count
    for key, fn in (("min", min), ("max", max)):
        model["bounds"][key] = list(map(fn, model["bounds"][key], extra["bounds"][key]))
    # Weapon.mark só recebe posição e htflib arredonda a 0,1 mm.
    model["markers"]["gat_boca"]["rotY"] = 180.0
    model["markers"]["gat_punho"]["pos"] = (KNOB * [1, -1, 1]).round(8).tolist()
    (Path(W.OUT_MODELS) / name).write_text(json.dumps(model, separators=(",", ":")))
    print(f"[gatling] {n} + {k} = {n + k} tris")
    return n + k


def extra_model(w):
    import weapons_v2 as W
    from arpao_mag import RUST, RUST_O as OX, RUST_D as BURNT

    IRON, STEEL, DARK, LIGHT, WOOD = W.IRON, W.STEEL, W.DARK, W.LSTEEL, W.DRIFT3
    w.bones.extend(PARENTS)
    for name, parent in PARENTS.items():
        w.bind_alias[name] = w.bind_alias.get(parent, parent)
    for name, p in (("tambor", DRUM), ("estrela", STAR), ("boca", MOUTH), ("punho", KNOB)):
        w.mark("gat_" + name, p)

    def put(name, g, bone, origin=(0, 0, 0)):
        w.put(g.sc(0.001, 0.001, 0.001).mv(*origin), bone, group="gat_" + name)

    def board(p, size, col, angle=0):
        return W.box(*size, 0, col).rot("X", angle).mv(*p)

    # Faixas de cor na própria malha. O recorte escuro dos tubos é um
    # rebaixo cônico, sem tampas sobrepostas ou uma segunda parede paralela.
    def banded(profile, colors, n=7, **kwargs):
        return W.lathe(profile, n, lambda k, j: colors[max(0, min(k, len(colors) - 1))], **kwargs)

    def cog(r, tip, count, width, col):
        # Dentes triangulares com flancos inclinados e uma face clara de referência.
        outline = []
        for i in range(count):
            for f, rad in ((-0.5, r), (-0.095, tip), (0.095, tip)):
                a = math.tau * (i + f) / count
                outline.append((rad * math.cos(a), rad * math.sin(a)))
        rows = [[(x, y, z) for y, z in outline] for x in (-width / 2, width / 2)]
        return W.loft(rows, lambda k, j: col if k else LIGHT if j == 1 else BURNT if j % 3 == 1 else IRON)

    for j in range(4):
        g = W.slab([(-14, 23), (10, 39), (13, 73), (-12, 89)], 24, 0, IRON)
        g.add(W.disc(16, 80, RUST if j in (0, 3) else STEEL, 4).rot("X", 30).mv(z=79))
        for i in range(2):
            col = (RUST, IRON, IRON, DARK, IRON, BURNT, IRON, DARK)[2 * j + i]
            rim = RUST if j in (1, 3) and not i else STEEL
            tube = banded(
                [(-54, 18), (-48, 21), (-36, 21), (25, 21), (33, 24), (49, 24), (54, 21), (54, 15), (29, 0)],
                [STEEL, BURNT, col, DARK, rim, LIGHT, STEEL, W.INK],
                7,
                ph=0.22 + 0.35 * i,
            )
            g.add(tube.mv(z=107).rot("Y", -19 + 38 * i))
        put(f"pa{j + 1}", g.rot("Y", blade_angle(j)).mv(y=31 if j < 2 else -31), f"GatPa{j + 1}", DRUM)

    hub = banded(
        [
            (-99, 36),
            (-90, 42),
            (-71, 42),
            (-63, 41),
            (63, 41),
            (71, 42),
            (90, 42),
            (99, 36),
            (99, 20),
            (88, 13),
        ],
        [STEEL, BURNT, RUST, IRON, RUST, BURNT, RUST, LIGHT, DARK, W.INK],
        10,
    )
    put("tambor", hub, "GatTambor", DRUM)
    put(
        "luva",
        banded(
            [(329, 17), (348, 21), (371, 21), (549, 16), (582, 17), (607, 13), (614, 0)],
            [IRON, W.BRASS, STEEL, IRON],
            7,
            cz=-113,
        ),
        "GatDescida",
    )

    # Boca em U, aberta do lado da fita.
    frame = W.slab(
        [(-104, -57), (102, -57), (102, 48), (-104, 48), (-104, 24), (72, 24), (72, -31), (-104, -31)],
        61,
        0,
        IRON,
        x=30,
    )
    for j in (3, 4):
        frame.c[j] = BURNT
    frame.add(W.sweep([(30, 0, -52), (30, 0, 64), (30, 0, 72)], [0, 8, 0], 5, LIGHT))
    frame.add(W.sweep([(32, 86, -9), (67, 86, -9), (152, 86, -48)], [0, 20, 0], 5, RUST))
    frame.add(W.sweep([(29, -84, -45), (-14, -94, -48)], [10, 0], 5, RUST, ph=0.52))
    put("boca", frame, "GatBoca", MOUTH)
    teeth = cog(33, 56, 6, 34, RUST).rot("Z", 90)
    teeth.add(banded([(-45, 9), (-31, 19), (-9, 17), (0, 0)], [LIGHT, IRON], 6))
    put("estrela", teeth, "GatEstrela", STAR)

    # Mesma ponta de fx_esteira_ponta. O engate final é a origem da boca.
    hook = [(-38, -21, 0), (15, -18, 0), (25, 4, 0), (12, 26, 0), (-3, 25, 0), (-12, 12, 0)]
    g = W.lathe([(-81, 20, IRON), (-53, 20, RUST), (11, 20, STEEL), (39, 20)], 3, ph=0.51).mv(x=-39)
    g.add(W.sweep(hook, [7, 15, 13, 12, 10, 0], 5, [RUST, OX, STEEL, LIGHT, LIGHT], ph=math.pi / 2))
    put("presilha", g, "GatPresilha", MOUTH)

    # Dois suportes pelo lado de fora da mão de apoio.
    g = board((67, 319, 6), (95, 30, 24), BURNT)
    g.add(
        W.sweep(
            [(27, -42, 0), (74, -42, 0), (86, -42, -12), (86, -42, -45)],
            [12, 15, 14, 0],
            5,
            [IRON, STEEL, RUST],
        )
    )
    put("ponte", g, "Gun")
    put(
        "corredica", W.slab([(299, -114), (329, -114), (335, -14), (313, 6)], 23, 0, IRON, x=32), "GatCorredica"
    )
    shoe = W.disc(26, 64, IRON, 7).mv(12, 329, -127)
    shoe.add(W.sweep([(21, 330, -128), (23, 292, -151), (23, 289, -178)], [14, 14, 8], 5, [RUST, STEEL]))
    put("sapata", shoe, "GatDescida")
    g = banded(
        [(0, 18), (31, 18), (42, 15), (240, 15), (249, 18), (290, 18)], [IRON, RUST, W.WALNUT, RUST, IRON], 6
    )
    put("escora", g.rot("X", -23), "GatEscora", BRACE)

    wheel = cog(24, 36, 6, 23, BURNT).rot("X", 90).mv(x=87)
    wheel.add(W.sweep([(84, 0, 0), (108, 0, 0), (138, 0, 0)], [0, 14, 0], 5, STEEL))
    put("catraca", wheel, "Mag", REEL)
    g = W.slab([(-14, -8), (8, -13), (24, 0), (78, 7), (88, 21), (72, 35), (9, 19), (-14, 12)], 22, 0, RUST)
    g.c[4] = STEEL
    put("braco", g.rot("X", OPEN), "GatBraco", ARM)
    g = (
        banded(
            [(-98, 15), (-90, 19), (-81, 15), (-31, 16), (-24, 20), (-6, 11), (3, 0)],
            [IRON, WOOD, W.WOOD_L, STEEL, BURNT],
            7,
        )
        .rot("Z", -90)
        .mv(0, 74, 21)
    )
    put("pomo", g.rot("X", OPEN), "GatBraco", ARM)

    for i, bone in enumerate(("GatIda", "GatVolta")):
        a, b = line(i)
        length = 1000 * np.linalg.norm(b - a)
        y = 73 if i else length - 87
        cable = banded(
            [(0, 5), (y, 5), (y + 4, 8), (y + 22, 8), (y + 26, 5), (length, 5)],
            [W.ROPE2 if i else W.ROPE1, BURNT, WOOD, BURNT, W.ROPE2 if i else W.ROPE1],
            5,
        )
        cable.aim(b - a)
        h = 1 if i else -1
        cable.add(
            W.sweep([(5, -24, -28 * h), (3, -15, -6 * h), (0, 8, 0)], [0, 6, 0], 5, [BURNT, STEEL], ph=0.6)
        )
        put(("ida", "volta")[i], cable, bone, a)
    g = banded(
        [(9, 12), (27, 15), (38, 34), (63, 34), (70, 24), (78, 12)], [IRON, DARK, RUST, BURNT, STEEL], 9
    ).rot("Z", -90)
    put("roldana", g, "GatDescida", PULLEY)

    # Adaptador só para a próxima exportação desta instância. Restaura antes
    # de qualquer I/O, inclusive antes de export_workshop_prop.
    export = W.export_weapon

    def export_once(weapon, objs):
        W.export_weapon = export
        if weapon is w:
            return _export_layers(w, objs, export)
        return export(weapon, objs)

    W.export_weapon = export_once


def previews(tmp):
    """Tiras dos arquivos em disco. A cena de conceito não participa do bake.
    blender -b --factory-startup --python-exit-code 1 -P blender/weapons/arpao_gatling.py
    Após --, use prova para rascunhos ou o nome de um clipe para uma tira.
    """
    import sys
    import subprocess
    import bpy
    from PIL import Image, ImageDraw, ImageFont
    import anims_v2_render as V
    import anims_v2_clips as C
    import animlib as A
    import arpao_mag as AM
    from gatling_conceitos import light, paper

    root = Path(__file__).resolve().parents[2]
    out = root / "build/previews/gatling6"
    out.mkdir(exist_ok=True, parents=True)
    args = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    proof = "prova" in args
    ctx = C.make("arpao")
    clips = json.loads((root / "assets/anims/arpao.anim.json").read_text())["clips"]
    skins, model = A.load_weapon_skins(root / "assets/models/weapon_arpao.htfm")
    mouth = np.array(model["markers"]["gat_boca"]["pos"]) * [1, -1, 1]
    st = V.Stage(skins)
    # Elo do jogo. A transformação da ponta é lida do osso animado.
    (elo,) = json.loads((root / "assets/models/fx_esteira_elo.htfm").read_text())["parts"]
    verts = V.u2b(np.array(elo["v"]).reshape(-1, 3))
    links = [
        st.add_static(np.array(elo["v"]).reshape(-1, 3), np.array(elo["t"]).reshape(-1, 3), elo["uv"])
        for _ in range(23)
    ]

    def belt(name, pose, frame):
        visible = name == "GatArm" and pose.loc[pose.idx("GatPresilha")][2][0] > 0.1
        for o in links:
            o.hide_render = not bool(visible)
        if not visible:
            return
        m = pose.world("GatPresilha") @ A.inv(ctx.B.world("Gun")) @ ctx.PH
        pos = A.pt(m, mouth)
        tangent = A.vec(m, (-1, 0, 0))
        u = np.linspace(0, 1, 120)[:, None]
        path = pos + u * tangent * 0.74 + u**1.65 * A.vec(frame, (0.25, -0.87, -1.04))
        dist = np.r_[0, np.linalg.norm(np.diff(path, axis=0), axis=1).cumsum()]

        def along(s):
            return np.array([np.interp(s, dist, v) for v in path.T])

        for i, o in enumerate(links):
            s = 0.068 + 0.056 * i
            x = along(s - 0.018) - along(s + 0.018)
            x /= np.linalg.norm(x)
            z = np.cross(A.vec(frame, (0, 1, 0)), x)
            z /= np.linalg.norm(z)
            v = verts @ np.stack([x, np.cross(x, z), z]) + along(s)
            o.data.vertices.foreach_set("co", V.u2b(v).reshape(-1))
            o.data.update()

    # Anéis opcionais da rodada 4, também lidos do HTFM. Escala e afastamentos
    # usados em HarpoonSight, no referencial do arpão da rodada aprovada.
    sights = []
    length = 1.327
    height = 0.044 + 0.022 * length
    for tag, offset in (("tras", 0.5), ("frente", 0.09)):
        for part in json.loads((root / f"assets/models/sight_arpao_{tag}.htfm").read_text())["parts"]:
            v = np.array(part["v"]).reshape(-1, 3)
            local = V.u2b(v) * length + [0, 0.612 - offset * length, height]
            sights.append((st.add_static(v, np.array(part["t"]).reshape(-1, 3), part["uv"]), local))

    light()
    sc = bpy.context.scene
    sc.cycles.samples = 2 if proof else 12
    sc.render.resolution_x = w = 352 if proof else 640
    sc.render.resolution_y = h = w * 9 // 16
    sc.render.filepath = str(Path(tmp) / "cell.png")
    fontfile = subprocess.check_output(["fc-match", "-f", "%{file}", "DejaVu Sans:style=Bold"], text=True)

    def font(n):
        return ImageFont.truetype(fontfile, round(n * w / 640))

    def sample(cl, t, pose=None):
        if pose is None:
            pose = ctx.B.copy()
        for b, channels in cl["bones"].items():
            values = {}
            for key, keys in channels.items():
                a = np.array(keys)
                values[key] = [np.interp(t, a[:, 0], v) for v in a[:, 1:].T]
            pose.set_local(b, **values)
        return pose

    def show(name, t, mag=None, phase=0):
        cl = clips[name]
        pose = sample(cl, t)
        base = not name.startswith("Gat")
        if base:
            sample(clips["GatGuardada"], 0, pose)
        if mag is None:
            mag = name.endswith("Mag") or name in ("Fire", "GatArm", "GatIdle")
        visible = AM.visible_groups(cl.get("events", ()), t, 0 if name.startswith("Reload") else 3)
        frame = pose.world("Gun") @ A.inv(ctx.B.world("Gun")) @ ctx.PH
        if phase:
            for bone, tag, deg in (
                ("GatTambor", "gat_tambor", 15 * phase),
                ("GatEstrela", "gat_estrela", -20 * phase),
            ):
                p = np.asarray(model["markers"][tag]["pos"]) * [1, -1, 1]
                pose.set_world(bone, frame @ Rpiv("y", deg, p) @ ctx.iPH @ ctx.B.world(bone))
        st.pose(pose)
        for sk, o in st.items:
            tag = sk.name.removeprefix("weapon_arpao_")
            if tag.startswith("gat_"):
                o.hide_render = tag == "gat_presilha" and float(pose.loc[pose.idx("GatPresilha")][2][0]) < 0.01
            elif tag.startswith("mag_"):
                o.hide_render = not mag or tag not in visible
                if (
                    not base
                    and not o.hide_render
                    and tag.startswith(("mag_box", "mag_follower", "mag_round", "mag_gate"))
                ):
                    box = pose.world("GatCaixa") @ A.inv(pose.world("Gun"))
                    v = sk.deform(pose) @ box[:3, :3].T + box[:3, 3]
                    o.data.vertices.foreach_set("co", V.u2b(v).reshape(-1))
                    o.data.update()
            elif tag == "cano":
                o.hide_render = mag
        for o, local in sights:
            o.data.vertices.foreach_set("co", V.u2b(local @ frame[:3, :3].T + frame[:3, 3]).reshape(-1))
            o.data.update()
        belt(name, pose, frame)
        return frame

    def shot(frame, fp, right=False):
        if fp:
            V.camera(ctx.eye_h, ctx.eye_h + [0, 0, 1], 90).data.clip_start = 0.005
        else:
            V.camera(
                A.pt(frame, (2.4 if right else -2.4, 0.40, 0.42)),
                A.pt(frame, (0, 0.215, -0.101)),
                ortho=0.855,
                up=A.vec(frame, (0, 0, 1)),
            )
        return render()

    def render():
        bpy.ops.render.render(write_still=True)
        with Image.open(sc.render.filepath) as im:
            return paper(im.convert("RGBA"), True)

    frames = {
        "GatMountMag": [0, 4, 8, 12, 16, 20, 23, 26, 28, 31, 34, 36],
        "GatMount": [0, 4, 8, 12, 16, 20, 23, 26, 28, 31, 34, 36],
        "GatUnmountMag": [0, 3, 6, 8, 11, 13, 16, 19, 22, 24, 27, 30],
        "GatUnmount": [0, 3, 6, 8, 11, 13, 16, 19, 22, 24, 27, 30],
    }
    if not any(x.startswith("Gat") for x in args) or "GatGuardada" in args:
        cases = [
            ("Idle", 0, False, "Idle  ·  sem carregador"),
            ("Idle", 0, True, "Idle  ·  com carregador"),
            ("Reload", 2.5, False, "Reload  ·  2,50 s"),
            ("ReloadMag", 1.5333, True, "ReloadMag  ·  1,53 s"),
            ("ReloadLastMag", 0.4333, True, "ReloadLastMag  ·  0,43 s"),
            ("InspectMag", 1.1, True, "InspectMag  ·  1,10 s"),
        ]
        gap = w // 32
        row = h + 3 * gap
        sheet = Image.new("RGB", (3 * w + 4 * gap, len(cases) * row + 5 * gap), "#172127")
        dr = ImageDraw.Draw(sheet)
        dr.text((gap, gap * 2), "LEQUE DE PORÃO   /   GatGuardada", font=font(36), fill="#f1eee5", anchor="lm")
        for i, label in enumerate(("1ª PESSOA   /   90°", "PERFIL ESQUERDO", "PERFIL DIREITO")):
            dr.text((gap + i * (w + gap), 4 * gap), label, font=font(19), fill="#ffab70", anchor="lm")
        for j, (name, t, mag, label) in enumerate(cases):
            frame = show(name, t, mag)
            y = gap * 5 + j * row
            for i in range(3):
                cell = shot(frame, i == 0, i == 2)
                sheet.paste(cell, (gap + i * (w + gap), y))
                if j < 2:
                    variant = "com" if mag else "sem"
                    view = ("fp", "esquerda", "direita")[i]
                    cell.save(out / f"guardada_{variant}_mag_{view}.png")
            dr.text((gap, y + h + gap), label, font=font(23), fill="#f1eee5", anchor="lm")
        sheet.save(out / "guardada.png")

    for name, fr in frames.items():
        if any(x.startswith("Gat") for x in args) and name not in args:
            continue
        cl = clips[name]
        sep = w // 80
        margin = sep * 3
        cap = w // 14
        row = h + cap
        n = len(fr) // 4
        title = w // 7
        bg = "#172127"
        hi = "#ffab70"
        fg = "#f1eee5"
        sheet = Image.new("RGB", (4 * w + 2 * margin + 3 * sep, title + len(fr) // 2 * row + margin * 2), bg)
        dr = ImageDraw.Draw(sheet)
        dr.text((margin, title // 2), "LEQUE DE PORÃO   /   " + name, font=font(37), fill=fg, anchor="lm")
        dr.text(
            (sheet.width - margin, title // 2),
            f"ARPÃO BALEEIRO     •     {cl['length']:.2f} s     /     30 FPS",
            font=font(23),
            fill=hi,
            anchor="rm",
        )
        for j, f in enumerate(fr):
            t = round(f / 30, 4)
            frame = show(name, t)
            for side in range(2):
                y = title + (side * n + j // 4) * row + side * margin
                x = margin + (w + sep) * (j % 4)
                sheet.paste(shot(frame, not side), (x, y))
                dr.text((x, y + h + cap // 2), f"{t:.2f} s", font=font(21), fill=fg, anchor="lm")
                if j == 0:
                    dr.text(
                        (x + w, y + h + cap // 2),
                        "1ª PESSOA   /   90°" if not side else "PERFIL",
                        font=font(19),
                        fill=hi,
                        anchor="rm",
                    )
                else:
                    unlock, latch = (6, 24) if name.startswith("GatUnmount") else (8, 34)
                    beat = {unlock: "DESTRAVA", latch: "ENCAIXE"}.get(f, "")
                    dr.text((x + w, y + h + cap // 2), beat, font=font(19), fill=hi, anchor="rm")
        sheet.save(out / f"anim_arpao_{name.lower()}.png")

    # Vista do conjunto completo e teste da abertura central com as malhas
    # exportadas em 24 fases. A mira em si tem uma conta no centro.
    if not any(x.startswith("Gat") for x in args):
        sc.render.resolution_x, sc.render.resolution_y = 1600, 900
        for mag in (False, True):
            frame = show("Idle", 0, mag)
            V.camera(
                A.pt(frame, (2.4, 1.96, 0.92)),
                A.pt(frame, (0.04, 0.235, -0.086)),
                ortho=0.76,
                up=A.vec(frame, (0, 0, 1)),
            )
            render().save(out / ("conjunto_guardada_" + ("com" if mag else "sem") + "_mag.png"))
            V.camera(
                A.pt(frame, (0, -0.35, height)), A.pt(frame, (0, 0.49, height)), 26, up=A.vec(frame, (0, 0, 1))
            )
            render().save(out / ("mira_guardada_" + ("com" if mag else "sem") + "_mag.png"))
        frame = show("GatArm", 0.5)
        V.camera(
            A.pt(frame, (-2.4, 1.94, 0.98)),
            A.pt(frame, (-0.175, 0.21, -0.174)),
            ortho=0.93,
            up=A.vec(frame, (0, 0, 1)),
        )
        render().save(out / "conjunto.png")
        V.camera(
            A.pt(frame, (0, -0.35, height)), A.pt(frame, (0, 0.49, height)), 26, up=A.vec(frame, (0, 0, 1))
        )
        render().save(out / "mira.png")
        sc.render.resolution_x, sc.render.resolution_y = 800, 450
        sc.cycles.samples = 2
        for o, _ in sights:
            o.hide_render = True
        y, x = np.ogrid[-40:40, -40:40]
        opening = (x + 0.5) ** 2 + (y + 0.5) ** 2 <= 26**2
        for j in range(-2, 24):
            frame = show("Idle", 0, mag=j == -1) if j < 0 else show("GatArm", 0.5, phase=j)
            V.camera(
                A.pt(frame, (0, -0.35, height)), A.pt(frame, (0, 0.49, height)), 26, up=A.vec(frame, (0, 0, 1))
            )
            bpy.ops.render.render(write_still=True)
            with Image.open(sc.render.filepath) as im:
                assert not np.array(im.crop((360, 185, 440, 265)))[:, :, 3][opening].any(), j
        print("[gatling] Mira livre guardada com e sem carregador e montada em 24/24 fases")


if __name__ == "__main__":
    with TemporaryDirectory() as tmp:
        previews(tmp)
