"""Gerador parametrico de peixes no estilo do jogo (low poly facetado).

Referencial de modelagem (Blender): X = comprimento, CABECA em -X, rabo em +X; Z = para cima; Y = largura.
Exportacao com axis="mesh" + pesos de osso copiados do peixe base do jogo (BoneRef) -> a malha nova entra no
SkinnedMeshRenderer do clone e anima com os ossos originais.

Especie (dict):
  id, base (malha de referencia em blender/ref), length (m, padrao = comprimento do base)
  body: [(t, altura, largura, z_centro)] fracoes do comprimento; t 0 = focinho, 1 = pedunculo do rabo
  body_frac: parte do comprimento ocupada pelo corpo (o resto e a nadadeira caudal)
  tail: {"shape": fork|round|lunate|spade, "h": altura (fracao), "notch": 0..1}
  dorsal / anal: [{"t0","t1","h","peak": 0..1 (onde e mais alta), "spines": n, "color"}]
  pectoral: {"t","len","w","color"}; eye: {"t","z","r"}; mouth: {"z","open"}
  color(t, zr, part) -> '#hex'  (t 0..1 ao longo, zr -1..1 de baixo para cima, part: body|fin|tail|eye|...)
  extras: [fn(ctx)] cria objetos extras (chifre, isca luminosa, cristais...)
"""
import bpy, bmesh, math, os, random, sys
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import htflib as H

RING = 10

def lerp(a, b, f):
    return a + (b - a) * f

def profile(body, t):
    for i in range(len(body) - 1):
        a, b = body[i], body[i + 1]
        if a[0] <= t <= b[0]:
            f = (t - a[0]) / max(1e-6, b[0] - a[0])
            # suaviza (smoothstep) para curvas mais organicas
            f = f * f * (3 - 2 * f)
            return tuple(lerp(a[k], b[k], f) for k in range(1, 4))
    return tuple(body[-1][1:4]) if t > body[-1][0] else tuple(body[0][1:4])

class Ctx:
    def __init__(self, spec):
        self.spec = spec
        self.L = spec["length"]
        self.Lb = self.L * spec.get("body_frac", 0.78)
        self.x0 = -self.L / 2
        self.objs = []

    def x(self, t):
        return self.x0 + t * self.Lb

    def at(self, t):
        h, w, zc = profile(self.spec["body"], t)
        return h * self.L, w * self.L, zc * self.L

    def top(self, t):
        h, w, zc = self.at(t)
        return zc + h / 2

    def bottom(self, t):
        h, w, zc = self.at(t)
        return zc - h / 2

    def add(self, o):
        self.objs.append(o)
        return o

def _color_fn(ctx, part):
    spec = ctx.spec
    def fn(c, n, f):
        t = (c.x - ctx.x0) / ctx.Lb
        h, w, zc = ctx.at(min(max(t, 0), 1))
        zr = (c.z - zc) / max(1e-4, h / 2)
        return spec["color"](t, max(-1.5, min(1.5, zr)), part, c)
    return fn

def build_body(ctx):
    spec = ctx.spec
    n_rings = spec.get("rings", 12)
    bm = bmesh.new()
    mouth = spec.get("mouth", {})
    # ponta do focinho
    h0, w0, zc0 = ctx.at(0)
    tip = bm.verts.new((ctx.x(0), 0, zc0 + mouth.get("z", 0) * ctx.L))
    rings = []
    sq = spec.get("square", 0.15)  # quanto o corte transversal tende ao quadrado
    for i in range(1, n_rings + 1):
        t = i / n_rings
        h, w, zc = ctx.at(t)
        ring = []
        for k in range(RING):
            a = 2 * math.pi * k / RING + math.pi / 2
            ca, sa = math.cos(a), math.sin(a)
            # superelipse leve
            e = 2.0 / (2.0 + sq * 4)
            y = (abs(ca) ** e) * math.copysign(1, ca) * w / 2
            z = (abs(sa) ** e) * math.copysign(1, sa) * h / 2
            # barriga mais cheia que o dorso
            if z < 0:
                z *= spec.get("belly", 1.0)
            ring.append(bm.verts.new((ctx.x(t), y, zc + z)))
        rings.append(ring)
    for k in range(RING):
        bm.faces.new((tip, rings[0][(k + 1) % RING], rings[0][k]))
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(RING):
            k2 = (k + 1) % RING
            bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))
    # tampa no pedunculo
    bm.faces.new(list(reversed(rings[-1])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = H.mesh_from_bm(spec["id"] + "_body", bm)
    o = H.new_obj(spec["id"] + "_body", me)
    H.jitter(o, ctx.L * spec.get("jitter", 0.006), seed=hash(spec["id"]) & 0xffff)
    H.paint(o, _color_fn(ctx, "body"))
    return ctx.add(o)

def fin_prism(ctx, name, pts, thick, normal_axis="y", part="fin", center=None):
    """Poligono plano (lista de (a,b) no plano escolhido) extrudado com espessura. normal_axis y: plano XZ;
    z: plano XY. center: deslocamento 3D."""
    bm = bmesh.new()
    vs = []
    cx, cy, cz = center or (0, 0, 0)
    for a, b in pts:
        if normal_axis == "y":
            vs.append(bm.verts.new((cx + a, cy - thick / 2, cz + b)))
        else:
            vs.append(bm.verts.new((cx + a, cy + b, cz - thick / 2)))
    f = bm.faces.new(vs)
    ext = bmesh.ops.extrude_face_region(bm, geom=[f])
    off = Vector((0, thick, 0)) if normal_axis == "y" else Vector((0, 0, thick))
    bmesh.ops.translate(bm, vec=off, verts=[e for e in ext["geom"] if isinstance(e, bmesh.types.BMVert)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = H.mesh_from_bm(name, bm)
    o = H.new_obj(name, me)
    H.paint(o, _color_fn(ctx, part))
    return ctx.add(o)

def build_tail(ctx):
    spec = ctx.spec
    tl = spec.get("tail", {})
    shape = tl.get("shape", "fork")
    xp = ctx.x(1.0)
    h, w, zc = ctx.at(1.0)
    Lt = ctx.L - ctx.Lb
    Ht = tl.get("h", 0.45) * ctx.L
    th = max(0.004, ctx.L * tl.get("thick", 0.025))
    b = h * 0.5
    if shape == "fork":
        notch = tl.get("notch", 0.55)
        pts = [(-Lt * 0.15, -b), (Lt * 0.35, -Ht * 0.25), (Lt, -Ht / 2), (Lt * notch, 0),
               (Lt, Ht / 2), (Lt * 0.35, Ht * 0.25), (-Lt * 0.15, b)]
    elif shape == "lunate":
        pts = [(-Lt * 0.1, -b), (Lt * 0.5, -Ht * 0.3), (Lt * 1.05, -Ht / 2), (Lt * 0.62, -Ht * 0.12),
               (Lt * 0.55, 0), (Lt * 0.62, Ht * 0.12), (Lt * 1.05, Ht / 2), (Lt * 0.5, Ht * 0.3), (-Lt * 0.1, b)]
    elif shape == "spade":  # tubarao: lobo de cima maior
        pts = [(-Lt * 0.1, -b), (Lt * 0.55, -Ht * 0.35), (Lt * 0.5, -Ht * 0.05), (Lt * 1.0, Ht * 0.62),
               (Lt * 0.25, Ht * 0.12), (-Lt * 0.1, b)]
    else:  # round
        pts = [(-Lt * 0.1, -b), (Lt * 0.5, -Ht * 0.42), (Lt * 0.92, -Ht * 0.25), (Lt, 0),
               (Lt * 0.92, Ht * 0.25), (Lt * 0.5, Ht * 0.42), (-Lt * 0.1, b)]
    return fin_prism(ctx, spec["id"] + "_tail", pts, th, "y", "tail", center=(xp, 0, zc))

def build_dorsal(ctx, key="dorsal", up=True):
    spec = ctx.spec
    out = []
    for i, d in enumerate(spec.get(key, [])):
        t0, t1 = d["t0"], d["t1"]
        n = 6
        base = []
        for j in range(n + 1):
            t = lerp(t0, t1, j / n)
            z = (ctx.top(t) - ctx.L * 0.01) if up else (ctx.bottom(t) + ctx.L * 0.01)
            base.append((ctx.x(t), z))
        peak = d.get("peak", 0.35)
        hh = d["h"] * ctx.L * (1 if up else -1)
        spines = d.get("spines", 0)
        top = []
        if spines:
            for j in range(spines * 2 + 1):
                f = j / (spines * 2)
                x = lerp(base[0][0], base[-1][0], f)
                env = (1 - abs(f - peak) / max(peak, 1 - peak)) ** 0.7
                tall = env * hh * (1.0 if j % 2 == 0 else 0.45)
                bz = lerp(base[0][1], base[-1][1], f)
                top.append((x + ctx.L * 0.02, bz + tall))
        else:
            xa, za = base[0]
            xb, zb = base[-1]
            xp = lerp(xa, xb, peak)
            top = [(xp + ctx.L * 0.03, lerp(za, zb, peak) + hh), (xb + ctx.L * 0.04, zb + hh * 0.25)]
        pts = base + list(reversed(top)) if up else list(reversed(base)) + top
        if not up:
            pts = base + list(reversed(top))
        th = max(0.003, ctx.L * 0.018)
        # pontos relativos: x, z absolutos
        o = fin_prism(ctx, f"{spec['id']}_{key}{i}", [(p[0], p[1]) for p in pts], th, "y", d.get("part", "fin"))
        out.append(o)
    return out

def build_pectoral(ctx):
    spec = ctx.spec
    p = spec.get("pectoral")
    if not p:
        return
    t = p["t"]
    h, w, zc = ctx.at(t)
    ln = p["len"] * ctx.L
    wd = p.get("w", 0.08) * ctx.L
    zoff = p.get("z", -0.15) * h
    for side in (-1, 1):
        pts = [(0, 0), (ln * 0.9, side * wd * 0.3), (ln, side * wd), (ln * 0.2, side * wd * 0.8)]
        o = fin_prism(ctx, f"{spec['id']}_pec{side}", pts, max(0.003, ctx.L * 0.012), "z", "fin",
                      center=(ctx.x(t), side * w * 0.42, zc + zoff))
        o.rotation_euler = (side * math.radians(p.get("droop", 25)), 0, side * math.radians(p.get("yaw", 25)))
        o.data.transform(Matrix.Identity(4))

def build_eyes(ctx):
    spec = ctx.spec
    e = spec.get("eye", {"t": 0.12, "z": 0.25, "r": 0.04})
    t = e["t"]
    h, w, zc = ctx.at(t)
    r = e["r"] * ctx.L
    z = zc + e["z"] * h / 2
    # largura do corpo na altura do olho
    yb = (w / 2) * math.sqrt(max(0.05, 1 - (e["z"]) ** 2)) * 0.92
    col = spec.get("eye_color", "#101010")
    for side in (-1, 1):
        o = H.prim("ico", f"{spec['id']}_eye{side}", loc=(ctx.x(t), side * yb, z), radius=r, color=col)
        o.scale = (1, 0.55, 1)
        ctx.add(o)
        if spec.get("eye_shine", True):
            s = H.prim("cube", f"{spec['id']}_shine{side}", loc=(ctx.x(t) - r * 0.35, side * (yb + r * 0.45), z + r * 0.35),
                       size=(r * 0.4, r * 0.25, r * 0.4), color="#f4f4f4")
            ctx.add(s)

def build(spec):
    ctx = Ctx(spec)
    build_body(ctx)
    build_tail(ctx)
    build_dorsal(ctx, "dorsal", True)
    build_dorsal(ctx, "anal", False)
    build_pectoral(ctx)
    build_eyes(ctx)
    for fn in spec.get("extras", []):
        fn(ctx)
    return ctx

def join(ctx, name):
    """Junta tudo num objeto so (uma parte no .htfm), aplicando transformacoes."""
    bpy.ops.object.select_all(action='DESELECT')
    objs = [o for o in ctx.objs if o.name in bpy.data.objects]
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name
    o["htf_mat"] = ctx.spec.get("mat", "default")
    o["htf_col"] = "none"
    return o

# ------------------------------------------------------------------ "drip" (versao estilosa / shiny)
def drip_extras(ctx, style="shades"):
    """Acessorios da versao shiny: oculos escuros + corrente de ouro (o jogo base chama shiny de 'Drip')."""
    spec = ctx.spec
    e = spec.get("eye", {"t": 0.12, "z": 0.25, "r": 0.04})
    t = e["t"]
    h, w, zc = ctx.at(t)
    r = e["r"] * ctx.L
    z = zc + e["z"] * h / 2
    yb = (w / 2) * 0.98
    if style in ("shades", "both"):
        for side in (-1, 1):
            g = H.prim("cube", f"{spec['id']}_shade{side}", loc=(ctx.x(t), side * (yb + r * 0.25), z),
                       size=(r * 3.0, r * 0.5, r * 1.9), color="#141414")
            ctx.add(g)
        bar = H.prim("cube", f"{spec['id']}_shadebar", loc=(ctx.x(t) - r * 0.2, 0, z + r * 0.75),
                     size=(r * 0.8, yb * 2 + r * 0.9, r * 0.4), color="#141414")
        ctx.add(bar)
    if style in ("chain", "both", "shades"):
        # colar: anel de elos dourados abracando o corpo logo atras da cabeca + medalhao embaixo
        tc = min(1.0, t + 0.2)
        hc, wc, zcc = ctx.at(tc)
        n = 14
        for k in range(n):
            a = 2 * math.pi * k / n
            y = math.cos(a) * (wc * 0.5 + ctx.L * 0.012)
            zz = zcc + math.sin(a) * (hc * 0.5 + ctx.L * 0.012)
            link = H.prim("cube", f"{spec['id']}_chain{k}", loc=(ctx.x(tc), y, zz), size=[ctx.L * 0.032] * 3,
                          rot=(math.degrees(a), 45, 0), color="#f2c230")
            ctx.add(link)
        pend = H.prim("cyl", f"{spec['id']}_pend", loc=(ctx.x(tc) - ctx.L * 0.015, 0, zcc - hc * 0.5 - ctx.L * 0.045),
                      radius=ctx.L * 0.04, depth=ctx.L * 0.015, segments=6, rot=(90, 0, 0), color="#ffd84a")
        ctx.add(pend)
