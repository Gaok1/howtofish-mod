"""Especies novas do Arquipelago Perdido (peixes, minichefes, chefe megalodon) - definicoes para fishgen.
Uso: blender --background --factory-startup --python creatures.py -- [ids...] [--preview saida.png] [--no-export]
"""
import bpy, bmesh, math, os, sys, json
from mathutils import Vector
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import htflib as H
import fishgen as F

ROOT = os.path.abspath(os.path.join(H.HERE, ".."))
REF = os.path.join(H.HERE, "ref")

def ref_len(name):
    d = json.load(open(os.path.join(REF, "_index.json"), encoding="utf-8"))[name]
    return d["size"][0]

def stripes(colors, period, t, offset=0.0):
    k = int(math.floor((t + offset) / period))
    return colors[k % len(colors)]

# ---------------------------------------------------------------- extras
def horn(length=0.6, color="#f0ead0"):
    def fn(ctx):
        h, w, zc = ctx.at(0.02)
        ln = length * ctx.L
        o = H.prim("cone", f"{ctx.spec['id']}_horn", loc=(ctx.x(0) - ln / 2 + ctx.L * 0.02, 0, zc + h * 0.08),
                   radius=ctx.L * 0.032, depth=ln, segments=7, rot=(0, -90, 0))
        bm = bmesh.new(); bm.from_mesh(o.data)
        bmesh.ops.subdivide_edges(bm, edges=[e for e in bm.edges if abs((e.verts[0].co - e.verts[1].co).z) > 0.3 * ln / ctx.L * 0 + 1e-6], cuts=7)
        bm.to_mesh(o.data); bm.free()
        # espiral: cor alterna conforme angulo + posicao ao longo
        H.paint(o, lambda c, n, f: color if int((math.atan2(n.y, n.z) / (2 * math.pi) * 3 + c.x / (ln / 7)) * 2) % 2 else "#cbbf98")
        ctx.add(o)
    return fn

def lure(color="#7dfc6a"):
    def fn(ctx):
        h, w, zc = ctx.at(0.15)
        x = ctx.x(0.15); z = ctx.top(0.15)
        pts = [(x, z), (x - ctx.L * 0.08, z + h * 0.6), (x - ctx.L * 0.22, z + h * 0.75), (x - ctx.L * 0.3, z + h * 0.5)]
        for i in range(len(pts) - 1):
            a, b = Vector((pts[i][0], 0, pts[i][1])), Vector((pts[i + 1][0], 0, pts[i + 1][1]))
            m = (a + b) / 2
            d = b - a
            o = H.prim("cyl", f"{ctx.spec['id']}_stalk{i}", loc=m, radius=ctx.L * 0.008, depth=d.length, segments=5, color="#2a2a2a")
            o.rotation_euler = d.to_track_quat('Z', 'Y').to_euler()
            ctx.add(o)
        bulb = H.prim("ico", f"{ctx.spec['id']}_bulb", loc=(pts[-1][0], 0, pts[-1][1] - ctx.L * 0.02), radius=ctx.L * 0.04, color=color)
        bulb["glow"] = True
        ctx.add(bulb)
    return fn

def crystals(n=5, color="#9ff0ff"):
    def fn(ctx):
        for i in range(n):
            t = 0.25 + 0.5 * i / max(1, n - 1)
            z = ctx.top(t)
            hh = ctx.L * (0.09 + 0.05 * ((i * 7) % 3))
            o = H.prim("cone", f"{ctx.spec['id']}_cry{i}", loc=(ctx.x(t), 0, z + hh / 2 - ctx.L * 0.01), radius=ctx.L * 0.03,
                       depth=hh, segments=5, rot=(0, -15 + i * 6, i * 40), color=color)
            ctx.add(o)
    return fn

def eyepatch_bandana():
    def fn(ctx):
        e = ctx.spec["eye"]
        h, w, zc = ctx.at(e["t"])
        r = e["r"] * ctx.L
        z = zc + e["z"] * h / 2
        yb = w / 2 * 0.95
        p = H.prim("cyl", f"{ctx.spec['id']}_patch", loc=(ctx.x(e["t"]), -(yb + r * 0.2), z), radius=r * 1.5, depth=r * 0.4,
                   segments=6, rot=(90, 0, 0), color="#121212")
        ctx.add(p)
        strap = H.prim("cube", f"{ctx.spec['id']}_strap", loc=(ctx.x(e["t"]), 0, z), size=(r * 0.5, w * 1.04, r * 0.5),
                       rot=(-25, 0, 0), color="#121212")
        ctx.add(strap)
        tb = 0.18
        hb, wb, zb = ctx.at(tb)
        band = H.prim("cyl", f"{ctx.spec['id']}_band", loc=(ctx.x(tb), 0, zb + hb * 0.18), radius=1.0, depth=ctx.L * 0.07,
                      segments=8, rot=(0, 90, 0), color="#d23b2e")
        band.scale = (hb * 0.56, wb * 0.56, 1)
        ctx.add(band)
        knot = H.prim("cone", f"{ctx.spec['id']}_knot", loc=(ctx.x(tb) + ctx.L * 0.07, 0, zb + hb * 0.62), radius=ctx.L * 0.04,
                      depth=ctx.L * 0.12, segments=4, rot=(0, 120, 0), color="#d23b2e")
        ctx.add(knot)
    return fn

def coin_emblem():
    """Dobrao: medalhao de moeda em relevo nos dois lados (anel + caveirinha estilizada)."""
    def fn(ctx):
        t = 0.52
        h, w, zc = ctx.at(t)
        for side in (-1, 1):
            ring = H.prim("cyl", f"{ctx.spec['id']}_coin{side}", loc=(ctx.x(t), side * w * 0.5, zc), radius=h * 0.27,
                          depth=ctx.L * 0.012, segments=10, rot=(90, 0, 0), color="#c98d1c")
            ctx.add(ring)
            core = H.prim("cyl", f"{ctx.spec['id']}_coinc{side}", loc=(ctx.x(t), side * (w * 0.5 + ctx.L * 0.006), zc), radius=h * 0.19,
                          depth=ctx.L * 0.012, segments=10, rot=(90, 0, 0), color="#ffe066")
            ctx.add(core)
            sk = H.prim("cube", f"{ctx.spec['id']}_coins{side}", loc=(ctx.x(t), side * (w * 0.5 + ctx.L * 0.012), zc + h * 0.03),
                        size=(h * 0.12, ctx.L * 0.01, h * 0.12), color="#8a5a12")
            ctx.add(sk)
    return fn

def ribs():
    """Peixe-esqueleto: costelas brancas aparentes."""
    def fn(ctx):
        for i in range(6):
            t = 0.32 + i * 0.075
            h, w, zc = ctx.at(t)
            for side in (-1, 1):
                o = H.prim("cube", f"{ctx.spec['id']}_rib{i}{side}", loc=(ctx.x(t), side * w * 0.4, zc - h * 0.02),
                           size=(ctx.L * 0.02, ctx.L * 0.012, h * 0.5), rot=(side * 18, 0, 0), color="#f1ead6")
                ctx.add(o)
    return fn

# ---------------------------------------------------------------- especies
def sp_leao():  # Peixe-Leao (Recife) - venenoso, ataca
    def col(t, zr, part, c):
        if part == "fin":
            return "#f4e6d0" if int(c.z * 60 + c.x * 30) % 2 else "#c8402e"
        if part == "tail":
            return "#c43a2c" if int((c.x + 5) * 40) % 2 else "#f4e2c8"
        if zr < -0.55: return "#f6e6cf"
        return stripes(["#c43a2c", "#f4e2c8", "#8f2a22", "#f4e2c8"], 0.07, t)
    return dict(id="leao", base="RedSnapper", length=ref_len("RedSnapper"), body_frac=0.74,
                body=[(0, .08, .06, -.02), (.18, .30, .16, 0), (.5, .33, .15, .01), (.85, .16, .08, 0), (1, .08, .05, 0)],
                tail={"shape": "fork", "h": .34, "notch": .8}, dorsal=[{"t0": .2, "t1": .85, "h": .34, "peak": .25, "spines": 7}],
                anal=[{"t0": .62, "t1": .86, "h": .12, "peak": .4}], pectoral={"t": .3, "len": .35, "w": .16, "droop": 40, "yaw": 45},
                eye={"t": .14, "z": .3, "r": .035}, color=col)

def sp_cirurgiao():  # Peixe-Cirurgiao-Azul (Recife)
    def col(t, zr, part, c):
        if part == "tail": return "#f2d02c" if c.x > 0.0 else "#2343a8"
        if part == "fin": return "#1a2f7a"
        if 0.25 < t < 0.8 and 0.05 < zr < 0.55 and abs(zr - 0.3 - (t - .5) * .6) < .18: return "#121838"
        return "#3b6fe0" if zr > -0.3 else "#5a8af0"
    return dict(id="cirurgiao", base="Angelfish", length=ref_len("Angelfish") * 1.3, body_frac=0.8,
                body=[(0, .1, .05, 0), (.15, .45, .12, .02), (.5, .55, .12, 0), (.85, .3, .07, 0), (1, .1, .04, 0)],
                tail={"shape": "lunate", "h": .4}, dorsal=[{"t0": .15, "t1": .9, "h": .1, "peak": .6}],
                anal=[{"t0": .45, "t1": .9, "h": .09, "peak": .5}], pectoral={"t": .3, "len": .18, "w": .1},
                eye={"t": .14, "z": .3, "r": .05}, color=col)

def sp_moreia():  # Moreia-Pintada (Recife) - ataca
    def col(t, zr, part, c):
        if part in ("fin", "tail"): return "#3a5a1a"
        if (int(c.x * 40) + int(c.z * 40) + int(c.y * 40)) % 3 == 0: return "#f0e060"
        return "#3f6b22" if zr > -0.4 else "#9cab40"
    return dict(id="moreia", base="Eel", length=ref_len("Eel") * 1.2, body_frac=0.95, rings=16,
                body=[(0, .05, .04, -.005), (.05, .11, .08, 0), (.12, .095, .075, 0), (.8, .085, .065, 0), (1, .03, .02, 0)],
                tail={"shape": "round", "h": .08}, dorsal=[{"t0": .1, "t1": 1.0, "h": .03, "peak": .5}],
                anal=[{"t0": .5, "t1": 1.0, "h": .025, "peak": .5}], mouth={"z": -.01},
                eye={"t": .05, "z": .45, "r": .018}, eye_color="#f5d020", color=col)

def sp_gelo():  # Peixe-de-Gelo (Geleira) - quase transparente, cristais
    def col(t, zr, part, c):
        if part in ("fin", "tail"): return "#cfeefa"
        return "#bfe6f2" if zr > 0 else "#e8f8ff"
    return dict(id="gelo", base="Char", length=ref_len("Char") * 1.4, body_frac=0.78,
                body=[(0, .05, .05, -.01), (.2, .17, .12, 0), (.55, .18, .11, 0), (.88, .07, .05, 0), (1, .05, .03, 0)],
                tail={"shape": "fork", "h": .3}, dorsal=[{"t0": .3, "t1": .5, "h": .1, "peak": .3}],
                anal=[{"t0": .6, "t1": .8, "h": .06}], pectoral={"t": .25, "len": .2, "w": .08},
                eye={"t": .1, "z": .3, "r": .045}, eye_color="#1d3c6e", color=col, extras=[crystals(4)])

def sp_pinguim():  # Pinguim-Pescador (Geleira) - sim, um pinguim
    def col(t, zr, part, c):
        if part == "fin": return "#1b1b22"
        if part == "tail": return "#1b1b22"
        if t < 0.06 and zr < 0.2: return "#f2a21e"  # bico
        if zr < 0.1 and t > 0.12: return "#f4f4f2"
        if 0.08 < t < 0.2 and -0.1 < zr < 0.35: return "#f7d34a"
        return "#1f2129"
    return dict(id="pinguim", base="Bass", length=ref_len("Bass"), body_frac=0.88, belly=1.25,
                body=[(0, .03, .03, .02), (.07, .16, .14, .02), (.15, .22, .19, 0), (.5, .36, .3, -.02), (.85, .26, .22, 0), (1, .08, .08, 0)],
                tail={"shape": "round", "h": .12, "thick": .05}, pectoral={"t": .38, "len": .32, "w": .1, "droop": 55, "yaw": 70},
                eye={"t": .12, "z": .35, "r": .03}, color=col, square=0.05)

def sp_groenlandia():  # Tubarao-da-Groenlandia (Geleira) - ataca
    def col(t, zr, part, c):
        if part in ("fin", "tail"): return "#5d6670"
        if t < 0.08 and zr > 0.2: return "#c8d4dc"  # olho opaco / parasita
        return "#6b7682" if zr > -0.35 else "#9aa6ae"
    return dict(id="groenlandia", base="Dogfish", length=ref_len("Dogfish") * 1.1, body_frac=0.8,
                body=[(0, .06, .06, -.02), (.12, .17, .16, 0), (.45, .2, .19, 0), (.85, .09, .07, .01), (1, .05, .03, .02)],
                tail={"shape": "spade", "h": .26}, dorsal=[{"t0": .45, "t1": .58, "h": .06}, {"t0": .72, "t1": .82, "h": .05}],
                pectoral={"t": .22, "len": .17, "w": .1, "droop": 30}, eye={"t": .08, "z": .35, "r": .02},
                eye_color="#bfe0e8", color=col)

def sp_esqueleto():  # Peixe-Esqueleto (Cemiterio) - ataca
    def col(t, zr, part, c):
        if part in ("fin", "tail"): return "#5a6b52"
        return "#4a5a44" if zr > -0.2 else "#2d3a2c"
    return dict(id="esqueleto", base="Piranha", length=ref_len("Piranha"), body_frac=0.8,
                body=[(0, .1, .07, -.03), (.2, .36, .16, 0), (.55, .38, .15, 0), (.88, .12, .06, 0), (1, .07, .04, 0)],
                tail={"shape": "fork", "h": .34}, dorsal=[{"t0": .45, "t1": .7, "h": .12, "spines": 3}],
                anal=[{"t0": .55, "t1": .75, "h": .09, "spines": 2}], pectoral={"t": .3, "len": .15, "w": .08},
                eye={"t": .14, "z": .35, "r": .05}, eye_color="#8dff6a", eye_shine=False, color=col, extras=[ribs()])

def sp_pirata():  # Peixe-Pirata (Cemiterio)
    def col(t, zr, part, c):
        if part in ("fin", "tail"): return "#3d5f8a"
        return "#6a8fb8" if zr > -0.3 else "#e8e2d0"
    s = dict(id="pirata", base="Cod", length=ref_len("Cod"), body_frac=0.8,
             body=[(0, .08, .07, -.02), (.2, .28, .2, 0), (.55, .27, .18, 0), (.88, .1, .06, 0), (1, .06, .04, 0)],
             tail={"shape": "fork", "h": .3}, dorsal=[{"t0": .3, "t1": .5, "h": .1}, {"t0": .55, "t1": .75, "h": .08}],
             anal=[{"t0": .55, "t1": .78, "h": .07}], pectoral={"t": .3, "len": .15, "w": .08},
             eye={"t": .14, "z": .35, "r": .04}, color=col)
    s["extras"] = [eyepatch_bandana()]
    return s

def sp_dobrao():  # Dobrao (Cemiterio) - peixe-moeda de ouro
    def col(t, zr, part, c):
        if part in ("fin", "tail"): return "#d89a1c"
        return "#f2c230" if zr > -0.2 else "#ffd84a"
    return dict(id="dobrao", base="Bluegill", length=ref_len("Bluegill") * 1.2, body_frac=0.82,
                body=[(0, .1, .05, 0), (.15, .5, .1, 0), (.5, .62, .1, 0), (.85, .45, .08, 0), (1, .1, .04, 0)],
                tail={"shape": "round", "h": .3}, dorsal=[{"t0": .3, "t1": .8, "h": .06}],
                pectoral={"t": .35, "len": .12, "w": .06}, eye={"t": .14, "z": .25, "r": .045}, color=col,
                extras=[coin_emblem()])

# minichefes e chefe com forma de peixe
def sp_barracuda():  # Barracuda-Rei (mini, Recife)
    def col(t, zr, part, c):
        if part in ("fin", "tail"): return "#3b4f5e"
        if zr > 0.1 and int(t * 18) % 2 == 0: return "#2c3a46"
        return "#7d95a6" if zr > -0.3 else "#d8e2e8"
    return dict(id="barracuda", base="Tuna", length=ref_len("Tuna") * 1.15, body_frac=0.82,
                body=[(0, .04, .035, -.02), (.15, .1, .08, 0), (.5, .12, .09, 0), (.88, .06, .04, 0), (1, .035, .02, 0)],
                tail={"shape": "fork", "h": .2}, dorsal=[{"t0": .35, "t1": .45, "h": .07, "spines": 2}, {"t0": .68, "t1": .76, "h": .05}],
                anal=[{"t0": .68, "t1": .76, "h": .05}], pectoral={"t": .22, "len": .09, "w": .04},
                mouth={"z": -.005}, eye={"t": .08, "z": .3, "r": .018}, color=col)

def sp_narval():  # Narval Bravo (mini, Geleira)
    def col(t, zr, part, c):
        if part in ("fin", "tail"): return "#5b6a78"
        if zr > -0.1 and (int(c.x * 9) + int(c.z * 11)) % 4 == 0: return "#3e4a56"
        return "#8796a3" if zr > -0.25 else "#dfe7ec"
    return dict(id="narval", base="GoblinShark", length=ref_len("GoblinShark") * 0.95, body_frac=0.82,
                body=[(0, .08, .08, 0), (.1, .17, .16, 0), (.45, .21, .2, 0), (.85, .1, .08, .01), (1, .05, .03, .01)],
                tail={"shape": "lunate", "h": .26}, pectoral={"t": .2, "len": .1, "w": .06},
                eye={"t": .09, "z": .1, "r": .015}, color=col, extras=[horn(0.42)])

def sp_orca():  # Orca-Mirim (mini, Geleira)
    def col(t, zr, part, c):
        if part == "fin" or part == "tail": return "#16161c"
        if 0.08 < t < 0.18 and 0.1 < zr < 0.6: return "#f4f4f2"  # mancha do olho
        if zr < -0.15 and t < 0.75: return "#f4f4f2"
        return "#16161c"
    return dict(id="orca", base="BlueShark", length=ref_len("BlueShark"), body_frac=0.82,
                body=[(0, .08, .08, -.01), (.12, .22, .2, 0), (.45, .27, .24, 0), (.85, .12, .1, .01), (1, .06, .04, .01)],
                tail={"shape": "lunate", "h": .3}, dorsal=[{"t0": .38, "t1": .55, "h": .3, "peak": .25}],
                pectoral={"t": .22, "len": .18, "w": .1, "droop": 35}, eye={"t": .1, "z": .1, "r": .015}, color=col)

def sp_fantasma():  # Tubarao-Fantasma (mini, Cemiterio)
    def col(t, zr, part, c):
        if part in ("fin", "tail"): return "#5be38a"
        return "#9ef0b8" if zr > -0.2 else "#d4ffe0"
    return dict(id="fantasma", base="GoblinShark", length=ref_len("GoblinShark"), body_frac=0.8, mat="glow",
                body=[(0, .05, .05, -.02), (.1, .14, .13, 0), (.45, .19, .17, 0), (.85, .08, .06, .01), (1, .04, .03, .02)],
                tail={"shape": "spade", "h": .28}, dorsal=[{"t0": .42, "t1": .55, "h": .14, "peak": .3}],
                pectoral={"t": .22, "len": .16, "w": .1, "droop": 30}, eye={"t": .07, "z": .3, "r": .02},
                eye_color="#0c2a14", color=col)

def sp_megalodon():  # MEGALODON (chefe, Cemiterio) - no espaco do BlueShark; o plugin aumenta a escala
    def col(t, zr, part, c):
        if part in ("fin", "tail"): return "#3e4c58"
        if part == "teeth": return "#f6f2e4"
        if zr > 0.3 and (int(c.x * 23) + int(c.y * 31)) % 7 == 0: return "#8a96a0"  # cicatrizes
        return "#323c48" if zr > -0.25 else "#dfe4e6"
    def teeth(ctx):
        L = ctx.L
        th = 0.2
        h, w, zc = ctx.at(th)
        xh, zh = ctx.x(th), ctx.bottom(th) + h * 0.18          # dobradica da mandibula
        xt, zt = ctx.x(0.0) + L * 0.035, ctx.bottom(0.04) - L * 0.09  # ponta da mandibula (aberta)
        ang = math.degrees(math.atan2(zh - zt, xh - xt))
        jl = math.hypot(xh - xt, zh - zt)
        jaw = H.prim("cube", "meg_jaw", loc=((xh + xt) / 2, 0, (zh + zt) / 2 - L * 0.02), size=(jl, w * 0.78, L * 0.045),
                     rot=(0, -ang, 0), color="#e4e8ea")
        ctx.add(jaw)
        gum = H.prim("cube", "meg_gape", loc=((xh + xt) / 2 + L * 0.01, 0, (zh + zt) / 2 + L * 0.035),
                     size=(jl * 0.95, w * 0.62, L * 0.07), rot=(0, -ang * 0.55, 0), color="#7a1c1c")
        ctx.add(gum)
        n = 7
        for i in range(n):
            f = (i + 0.5) / n
            for side in (-1, 1):
                # dentes de cima (apontando para baixo), na borda do focinho
                t = 0.02 + 0.16 * f
                hu, wu, zu = ctx.at(t)
                o = H.prim("cone", f"meg_tu{i}{side}", loc=(ctx.x(t), side * wu * 0.36, ctx.bottom(t) + hu * 0.05),
                           radius=L * 0.017, depth=L * 0.06, segments=3, rot=(180, 0, 0), color="#f6f2e4")
                ctx.add(o)
                # dentes de baixo (apontando para cima), na mandibula
                xj = xt + (xh - xt) * f
                zj = zt + (zh - zt) * f
                o = H.prim("cone", f"meg_tl{i}{side}", loc=(xj, side * w * 0.3, zj + L * 0.02),
                           radius=L * 0.015, depth=L * 0.05, segments=3, rot=(0, 0, 0), color="#f6f2e4")
                ctx.add(o)
    return dict(id="megalodon", base="BlueShark", length=ref_len("BlueShark"), body_frac=0.8,
                body=[(0, .12, .12, .0), (.1, .26, .24, 0), (.4, .31, .27, 0), (.85, .12, .09, .01), (1, .06, .04, .02)],
                tail={"shape": "lunate", "h": .42}, dorsal=[{"t0": .36, "t1": .52, "h": .22, "peak": .3},
                                                          {"t0": .8, "t1": .86, "h": .04}],
                anal=[{"t0": .78, "t1": .84, "h": .04}], pectoral={"t": .22, "len": .24, "w": .12, "droop": 25},
                eye={"t": .1, "z": .35, "r": .018}, eye_shine=False, color=col, extras=[teeth])

# ---------------------------------------------------------------- Recife 1.2.0: borboleta, trombeta, garoupa
def false_eye(t=0.78, zr=0.35, r=0.07):
    """Peixe-borboleta: falso olho perto da cauda (anel branco + miolo preto em relevo) nos dois lados."""
    def fn(ctx):
        h, w, zc = ctx.at(t)
        z = zc + zr * h / 2
        yb = (w / 2) * math.sqrt(max(0.05, 1 - zr * zr)) * 0.95
        for side in (-1, 1):
            ring = H.prim("cyl", f"{ctx.spec['id']}_fe{side}", loc=(ctx.x(t), side * yb, z), radius=ctx.L * r,
                          depth=ctx.L * 0.012, segments=8, rot=(90, 0, 0), color="#ffffff")
            ctx.add(ring)
            core = H.prim("cyl", f"{ctx.spec['id']}_fec{side}", loc=(ctx.x(t), side * (yb + ctx.L * 0.006), z),
                          radius=ctx.L * r * 0.68, depth=ctx.L * 0.012, segments=8, rot=(90, 0, 0), color="#101018")
            ctx.add(core)
    return fn

def snout_tip(color="#c8402e"):
    """Peixe-trombeta: boquinha em anel na ponta do focinho."""
    def fn(ctx):
        h, w, zc = ctx.at(0.0)
        lip = H.prim("cyl", f"{ctx.spec['id']}_lip", loc=(ctx.x(0) + ctx.L * 0.006, 0, zc), radius=max(h, w) * 0.62,
                     radius2=max(h, w) * 0.45, depth=ctx.L * 0.02, segments=7, rot=(0, 90, 0), color=color)
        ctx.add(lip)
        # barbilhao no queixo, tipico do peixe-trombeta
        hb, wb, zb = ctx.at(0.05)
        bar = H.prim("cone", f"{ctx.spec['id']}_barb", loc=(ctx.x(0.05), 0, zb - hb * 0.5 - ctx.L * 0.008), radius=ctx.L * 0.004,
                     depth=ctx.L * 0.018, segments=4, rot=(0, 180, 0), color="#f0c08a")
        ctx.add(bar)
    return fn

def grouper_extras():
    """Garoupa-coral: labio inferior saliente, cantos da boca e pintas azuis em relevo nos dois lados."""
    def fn(ctx):
        sid = ctx.spec["id"]
        h, w, zc = ctx.at(0.04)
        lip = H.prim("cube", f"{sid}_lip", loc=(ctx.x(0.02) - ctx.L * 0.01, 0, zc - h * 0.42), size=(ctx.L * 0.07, w * 0.95, h * 0.32),
                     rot=(0, -12, 0), color="#a82a22")
        ctx.add(lip)
        hm, wm, zm = ctx.at(0.07)
        for side in (-1, 1):
            m = H.prim("cube", f"{sid}_mouth{side}", loc=(ctx.x(0.06), side * wm * 0.47, zm - hm * 0.12),
                       size=(ctx.L * 0.07, ctx.L * 0.008, ctx.L * 0.012), rot=(0, -8, 0), color="#5a1410")
            ctx.add(m)
        import random as _r
        rnd = _r.Random(7)
        k = 0
        for i in range(26):
            t = rnd.uniform(0.12, 0.9)
            zr = rnd.uniform(-0.6, 0.75)
            hh, ww, zz = ctx.at(t)
            y = (ww / 2) * math.sqrt(max(0.05, 1 - zr * zr)) * 0.97
            for side in (-1, 1):
                d = H.prim("cyl", f"{sid}_dot{k}", loc=(ctx.x(t), side * y, zz + zr * hh / 2), radius=ctx.L * rnd.uniform(0.011, 0.017),
                           depth=ctx.L * 0.008, segments=5, rot=(90, 0, rnd.uniform(-20, 20)), color="#38c8f0")
                ctx.add(d)
                k += 1
    return fn

def sp_borboleta():  # Peixe-borboleta (Recife) - disco amarelo, faixa no olho, falso olho
    def col(t, zr, part, c):
        if part == "tail": return "#fff2a8" if c.x > 0.0 else "#f2c230"
        if part == "dfin":  # dorsal/anal: amarelo mais escuro com borda preta
            return "#101018" if abs(zr) > 1.35 else "#d89a1c"
        if part == "fin": return "#f2c230"
        if 0.07 < t < 0.17 and zr > -0.75: return "#101018"   # faixa preta que esconde o olho
        if 0.17 < t < 0.2 and zr > -0.6: return "#ffffff"
        if t < 0.06: return "#f09050"                       # focinho alaranjado
        if zr < -0.45: return "#fff2a8"
        return "#ffd84a"
    return dict(id="borboleta", base="Angelfish", length=ref_len("Angelfish") * 1.2, body_frac=0.84, rings=14,
                body=[(0, .05, .03, -.01), (.08, .2, .07, 0), (.3, .6, .11, .02), (.62, .62, .1, .02), (.9, .3, .06, 0), (1, .1, .04, 0)],
                tail={"shape": "round", "h": .3}, dorsal=[{"t0": .18, "t1": .95, "h": .2, "peak": .5, "spines": 6, "part": "dfin"}],
                anal=[{"t0": .45, "t1": .95, "h": .16, "peak": .55, "part": "dfin"}], pectoral={"t": .3, "len": .14, "w": .08},
                eye={"t": .12, "z": .3, "r": .045}, color=col, extras=[false_eye(0.8, 0.4, 0.06)])

def sp_trombeta():  # Peixe-trombeta (Recife) - tubo comprido com focinho de trombeta
    def col(t, zr, part, c):
        if part in ("fin", "tail"): return "#f07b50"
        if t < 0.24: return "#f09050" if zr > -0.3 else "#ffbea1"
        if (int(t * 26) % 4 == 0) and zr > -0.5: return "#5a7ae0"   # faixas finas azuis/lilas
        if (int(c.x * 30) + int(c.z * 50)) % 7 == 0 and zr > -0.2: return "#3a2030"  # pintas escuras
        return "#f07b50" if zr > -0.35 else "#ffbea1"
    return dict(id="trombeta", base="Gar", length=ref_len("Gar"), body_frac=0.88, rings=18, square=0.05,
                body=[(0, .04, .036, 0), (.2, .042, .036, 0), (.3, .11, .085, .005), (.6, .13, .1, .005), (.92, .065, .05, 0), (1, .045, .03, 0)],
                tail={"shape": "round", "h": .15}, dorsal=[{"t0": .3, "t1": .55, "h": .03, "spines": 8}, {"t0": .72, "t1": .88, "h": .07, "peak": .4}],
                anal=[{"t0": .72, "t1": .88, "h": .065, "peak": .4}], pectoral={"t": .34, "len": .07, "w": .04},
                eye={"t": .26, "z": .4, "r": .02}, eye_color="#3a1810", color=col, extras=[snout_tip()])

def sp_garoupa():  # Garoupa-coral (Recife) - robusta, vermelha com pintas azuis
    def col(t, zr, part, c):
        if part in ("fin", "tail"):
            return "#38c8f0" if abs(zr) > 0.85 or (part == "tail" and c.x > 0.25 * ctx_len[0]) else "#c43a2c"
        if zr < -0.55: return "#f07b50"
        return "#c43a2c" if zr > -0.1 else "#d23b2e"
    ctx_len = [ref_len("Amberjack")]
    return dict(id="garoupa", base="Amberjack", length=ref_len("Amberjack"), body_frac=0.8, rings=16, belly=1.15,
                body=[(0, .14, .12, -.04), (.12, .3, .2, -.01), (.35, .34, .2, 0), (.7, .26, .15, 0), (.92, .12, .08, 0), (1, .09, .06, 0)],
                tail={"shape": "round", "h": .32, "thick": .03}, dorsal=[{"t0": .3, "t1": .55, "h": .09, "spines": 5}, {"t0": .58, "t1": .86, "h": .11, "peak": .5}],
                anal=[{"t0": .62, "t1": .86, "h": .09, "peak": .5}], pectoral={"t": .3, "len": .18, "w": .12, "droop": 30},
                mouth={"z": -.03}, eye={"t": .13, "z": .45, "r": .032}, color=col, extras=[grouper_extras()])

SPECIES = {f().get("id"): f for f in [sp_leao, sp_cirurgiao, sp_moreia, sp_gelo, sp_pinguim, sp_groenlandia,
                                       sp_esqueleto, sp_pirata, sp_dobrao, sp_barracuda, sp_narval, sp_orca,
                                       sp_fantasma, sp_megalodon, sp_borboleta, sp_trombeta, sp_garoupa]}
FISH = ["leao", "cirurgiao", "moreia", "borboleta", "trombeta", "garoupa", "gelo", "pinguim", "groenlandia", "esqueleto", "pirata", "dobrao"]

def make(sid, drip=False, export=True):
    spec = SPECIES[sid]()
    if drip:
        spec["id"] = sid + "_drip"
    ctx = F.build(spec)
    if drip:
        F.drip_extras(ctx)
    glow_parts = [o for o in ctx.objs if o.get("glow")]
    rest = [o for o in ctx.objs if not o.get("glow")]
    ctx.objs = rest
    main = F.join(ctx, spec["id"])
    objs = [main]
    if glow_parts:
        g = F.Ctx(spec); g.objs = glow_parts
        go = F.join(g, spec["id"] + "_glow"); go["htf_mat"] = "glow"
        objs.append(go)
    if export:
        H.export_model(os.path.join(ROOT, "assets", "models", f"fish_{spec['id']}.htfm"), objects=objs,
                       bone_ref=H.BoneRef(os.path.join(REF, spec["base"] + ".json")), axis="mesh",
                       extra={"base": spec["base"], "length": spec["length"]})
    return objs, spec

if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    preview = None
    if "--preview" in args:
        i = args.index("--preview"); preview = args[i + 1]; del args[i:i + 2]
    export = "--no-export" not in args
    args = [a for a in args if not a.startswith("--")]
    ids = args or list(SPECIES)
    H.clear_scene()
    placed = []
    for sid in ids:
        for drip in (False, True):
            if drip and sid not in FISH:
                continue
            objs, spec = make(sid, drip, export)
            placed.append((objs, spec))
    if preview:
        # grade: normal em cima, drip embaixo, cada um normalizado para ~1 m
        col = 0
        for objs, spec in placed:
            drip = spec["id"].endswith("_drip")
            s = 1.0 / spec["length"]
            for o in objs:
                o.scale = (s, s, s)
                o.location = (col * 1.3, 0, -0.7 if drip else 0.0)
            if not drip:
                col_cur = col
            col = col if not drip else col
            if drip or spec["id"].split("_")[0] not in FISH:
                col += 1
        H.render_preview(preview, target=(col * 1.3 / 2 - 0.65, 0, -0.3), dist=col * 1.65 + 2, elev=12, azim=-90,
                         size=(2000, 760), lens=50, water=False)
