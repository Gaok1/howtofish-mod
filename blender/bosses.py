"""Chefoes com forma propria: Jamanta-Trovao (base Manta) e Coruja-das-Neves Colossal (base Albatross).
Modelados no espaco de malha do base (Blender = (x, -y, z) do Unity), exportados com axis="mesh" + pesos do base.
Uso: blender --background --factory-startup --python bosses.py -- [jamanta] [coruja] [--preview out.png]
"""
import bpy, bmesh, json, math, os, random, sys
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import htflib as H

ROOT = os.path.abspath(os.path.join(H.HERE, ".."))
REF = os.path.join(H.HERE, "ref")

def load_ref(name):
    d = json.load(open(os.path.join(REF, name + ".json"), encoding="utf-8"))
    v, t, uv = d["v"], d["t"], d["uv"]
    n = len(v) // 3
    me = bpy.data.meshes.new(name + "_src")
    me.from_pydata([(v[3 * i], -v[3 * i + 1], v[3 * i + 2]) for i in range(n)], [],
                   [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)])
    me.uv_layers.new(name="UVMap")
    o = H.new_obj(name + "_src", me)
    return o

def hsh(*a):
    return (hash(tuple(round(x, 2) for x in a)) & 0xffff) / 65535.0

def seg(name, a, b, r, color, segments=5, r2=None):
    a, b = Vector(a), Vector(b)
    d = b - a
    o = H.prim("cyl", name, loc=(a + b) / 2, radius=r, radius2=r if r2 is None else r2, depth=d.length, segments=segments, color=color)
    o.rotation_euler = d.to_track_quat('Z', 'Y').to_euler()
    return o

# ================================================================== JAMANTA-TROVAO
def jamanta():
    body = load_ref("Manta")
    # asas um pouco mais varridas para tras e pontudas
    for v in body.data.vertices:
        y = abs(v.co.y)
        if y > 0.6:
            f = (y - 0.6) / 1.8
            v.co.x += f * f * 0.45
            v.co.z += f * f * 0.12  # pontas levemente erguidas
    def col(c, n, f):
        x, y = c.x, abs(c.y)
        if n.z < -0.2:  # barriga clara
            return "#e8edf0" if y < 1.6 else "#9fb0c8"
        # dorso: azul tempestade com manchas
        if hsh(int(x * 6), int(y * 6)) > 0.86:
            return "#2b3d6e"
        return "#18223f" if y < 1.2 else "#223060"
    H.paint(body, col)
    parts = [body]
    glow = []
    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    def surf(x, y):
        hit = bvh.ray_cast(Vector((x, y, 2.0)), Vector((0, 0, -1)))
        return hit[0].z if hit[0] else None
    def bolt(name, a, b, r, color):
        za, zb = surf(a[0], a[1]), surf(b[0], b[1])
        if za is None or zb is None:
            return
        glow.append(seg(name, (a[0], a[1], za + 0.03), (b[0], b[1], zb + 0.03), r, color, 4))
    # raios em zigue-zague sobre as asas (glow), seguindo a varredura da asa
    for side in (-1, 1):
        prev = None
        for i in range(8):
            yy = 0.3 + i * 0.25
            f = max(0, (yy - 0.6) / 1.8)
            xc = -0.15 + f * f * 0.45 + yy * 0.12
            p = (xc + (0.16 if i % 2 else -0.12), side * yy)
            if prev:
                bolt(f"bolt{side}{i}", prev, p, 0.035, "#ffe84a")
            prev = p
        prev = None
        for i in range(5):
            yy = 0.5 + i * 0.25
            f = max(0, (yy - 0.6) / 1.8)
            xc = 0.45 + f * f * 0.45 + yy * 0.05
            p = (xc + (0.1 if i % 2 else -0.06), side * yy)
            if prev:
                bolt(f"boltb{side}{i}", prev, p, 0.025, "#9ff4ff")
            prev = p
    # cristais eletricos na espinha
    for i in range(5):
        x = -0.55 + i * 0.32
        z = surf(x, 0) or 0.1
        hh = 0.32 - abs(i - 1.5) * 0.06
        o = H.prim("cone", f"spine{i}", loc=(x, 0, z + hh / 2 - 0.02), radius=0.07, depth=hh, segments=4, rot=(0, 18, 45), color="#7fe8ff")
        glow.append(o)
    # chifres cefalicos (nadadeiras da boca) enrolados
    for side in (-1, 1):
        for k in range(4):
            a = k / 4
            p0 = Vector((-1.45 - 0.12 * math.sin(a * 2.4), side * (0.32 + 0.05 * k), 0.02 + 0.08 * math.sin(a * 3)))
            p1 = Vector((-1.45 - 0.12 * math.sin((a + .25) * 2.4), side * (0.32 + 0.05 * (k + 1)), 0.02 + 0.08 * math.sin((a + .25) * 3)))
            parts.append(seg(f"horn{side}{k}", p0 + Vector((-0.08 * k, 0, 0)), p1 + Vector((-0.08 * (k + 1), 0, 0)), 0.07 - k * 0.012, "#141b33", 6))
    # olhos brilhantes
    for side in (-1, 1):
        glow.append(H.prim("ico", f"eye{side}", loc=(-1.22, side * 0.36, (surf(-1.22, side * 0.36) or 0.05) + 0.01), radius=0.06, color="#ffe84a"))
    # cauda-chicote com ferrao eletrico
    prev = Vector((0.85, 0, 0.03))
    for i in range(5):
        nxt = prev + Vector((0.3, 0, 0.02 * math.sin(i)))
        parts.append(seg(f"tail{i}", prev, nxt, 0.05 * (1 - i / 7) + 0.012, "#18223f" if i % 2 else "#2b3d6e", 5))
        prev = nxt
    glow.append(H.prim("cone", "stinger", loc=prev + Vector((0.12, 0, 0)), radius=0.06, depth=0.28, segments=4, rot=(0, 90, 0), color="#9ff4ff"))
    return parts, glow, "Manta"

# ================================================================== CORUJA-DAS-NEVES COLOSSAL
def coruja():
    # Espaco do albatroz (Blender): cabeca em -Y, asas em X (pontas em +-2.0), Z para cima.
    WHITE, SPOT, GREY = "#f2f2ee", "#3a3a44", "#c9ced6"
    parts, glow = [], []
    def owl_col(c, n, f):
        # coruja-das-nevas: branca com pintas escuras (mais pintas nas costas e asas)
        dens = 0.18 if n.z > 0 else 0.06
        if abs(c.x) > 0.5: dens += 0.08
        return SPOT if hsh(int(c.x * 9), int(c.y * 9), int(c.z * 9)) < dens else (WHITE if n.z > -0.4 else GREY)
    def ell(name, loc, rad, segs=10, rings=7):
        o = H.prim("sphere", name, loc=loc, radius=1.0, segments=segs, rings=rings)
        o.scale = rad
        return o
    body = ell("body", (0, 0.02, -0.06), (0.42, 0.55, 0.36))
    head = ell("head", (0, -0.47, 0.08), (0.34, 0.3, 0.3), 10, 7)
    for o in (body, head):
        H.jitter(o, 0.012, seed=len(o.name))
        H.paint(o, owl_col)
        parts.append(o)
    # disco facial (branco puro), olhos enormes gelo, bico
    disc = H.prim("cyl", "disc", loc=(0, -0.66, 0.06), radius=1.0, depth=0.06, segments=10, rot=(90, 0, 0), color="#fbfbf8")
    disc.scale = (0.26, 0.22, 1)
    parts.append(disc)
    for side in (-1, 1):
        ring = H.prim("cyl", f"eyering{side}", loc=(side * 0.11, -0.70, 0.11), radius=0.095, depth=0.03, segments=8, rot=(90, 0, 0), color="#20242c")
        parts.append(ring)
        glow.append(H.prim("cyl", f"eye{side}", loc=(side * 0.11, -0.715, 0.11), radius=0.075, depth=0.03, segments=8, rot=(90, 0, 0), color="#7fe8ff"))
        parts.append(H.prim("cyl", f"pupil{side}", loc=(side * 0.11, -0.735, 0.11), radius=0.035, depth=0.02, segments=6, rot=(90, 0, 0), color="#0a0c10"))
        # sobrancelha brava
        brow = H.prim("cube", f"brow{side}", loc=(side * 0.12, -0.70, 0.2), size=(0.16, 0.05, 0.035), rot=(0, side * -22, 0), color="#3a3a44")
        parts.append(brow)
        # tufos (orelhas)
        tuft = H.prim("cone", f"tuft{side}", loc=(side * 0.2, -0.47, 0.34), radius=0.07, depth=0.2, segments=4, rot=(0, side * 25, 0), color=WHITE)
        parts.append(tuft)
    beak = H.prim("cone", "beak", loc=(0, -0.75, 0.01), radius=0.05, depth=0.13, segments=4, rot=(110, 0, 0), color="#2a2a30")
    parts.append(beak)
    # coroa de cristais de gelo (glow)
    for i, (x, h) in enumerate([(-0.12, 0.16), (0, 0.24), (0.12, 0.16)]):
        glow.append(H.prim("cone", f"crown{i}", loc=(x, -0.44, 0.33 + h / 2), radius=0.045, depth=h, segments=4, rot=(0, x * 120, 45), color="#9ff4ff"))
    # asas largas e arredondadas, com "dedos" de pena na ponta
    for side in (-1, 1):
        pts = [(0.25, -0.22), (0.9, -0.36), (1.5, -0.34), (1.85, -0.25)]
        # dedos
        for k in range(5):
            x = 1.95 - k * 0.06
            y0 = -0.2 + k * 0.11
            pts += [(x + 0.12, y0 + 0.03), (x - 0.02, y0 + 0.08)]
        pts += [(1.55, 0.3), (1.0, 0.32), (0.55, 0.3), (0.25, 0.22)]
        bm = bmesh.new()
        vs = [bm.verts.new((side * x, y, 0)) for x, y in pts]
        if side < 0:
            vs = list(reversed(vs))
        f = bm.faces.new(vs)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])
        bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=2, use_grid_fill=True)
        ext = bmesh.ops.extrude_face_region(bm, geom=bm.faces[:])
        bmesh.ops.translate(bm, vec=Vector((0, 0, 0.06)), verts=[e for e in ext["geom"] if isinstance(e, bmesh.types.BMVert)])
        # dobra (diedro): pontas sobem
        for v in bm.verts:
            ax = abs(v.co.x)
            v.co.z += 0.04 * max(0, ax - 0.3) ** 1.5 - 0.03
            if ax > 0.9:  # leve curva para tras na ponta
                v.co.y += 0.05 * (ax - 0.9)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        me = H.mesh_from_bm(f"wing{side}", bm)
        w = H.new_obj(f"wing{side}", me)
        def wing_col(c, n, f, side=side):
            # barras escuras nas penas
            if abs(c.x) > 1.2 and int(abs(c.x) * 9) % 3 == 0 and int(c.y * 12) % 2 == 0:
                return SPOT
            if n.z < -0.4:
                return GREY
            return SPOT if hsh(int(c.x * 14), int(c.y * 14), side) < 0.12 else WHITE
        H.paint(w, wing_col)
        parts.append(w)
    # cauda em leque
    tail_pts = [(-0.12, 0.38), (-0.26, 0.78), (-0.1, 0.84), (0, 0.8), (0.1, 0.84), (0.26, 0.78), (0.12, 0.38)]
    bm = bmesh.new()
    vs = [bm.verts.new((x, y, -0.05)) for x, y in tail_pts]
    f = bm.faces.new(list(reversed(vs)))
    ext = bmesh.ops.extrude_face_region(bm, geom=[f])
    bmesh.ops.translate(bm, vec=Vector((0, 0, 0.05)), verts=[e for e in ext["geom"] if isinstance(e, bmesh.types.BMVert)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    tail = H.new_obj("tail", H.mesh_from_bm("tail", bm))
    H.paint(tail, lambda c, n, f: SPOT if int(c.y * 14) % 3 == 0 else WHITE)
    parts.append(tail)
    # pernas emplumadas + garras
    for side in (-1, 1):
        leg = H.prim("cyl", f"leg{side}", loc=(side * 0.1, 0.16, -0.3), radius=0.07, radius2=0.09, depth=0.2, segments=6, color=WHITE)
        parts.append(leg)
        for k in range(4):
            a = math.radians(-50 + k * 33) if k < 3 else math.radians(180)
            d = Vector((math.sin(a) * 0.1, -math.cos(a) * 0.1, -0.04))
            base = Vector((side * 0.1, 0.16, -0.4))
            parts.append(seg(f"talon{side}{k}", base, base + d, 0.022, "#16161a", 4, r2=0.006))
    return parts, glow, "Albatross"

def join(objs, name, mat):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name
    o["htf_mat"] = mat
    o["htf_col"] = "none"
    return o

BUILDERS = {"jamanta": jamanta, "coruja": coruja}

if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    preview = None
    if "--preview" in args:
        i = args.index("--preview"); preview = args[i + 1]; del args[i:i + 2]
    ids = args or list(BUILDERS)
    H.clear_scene()
    x = 0.0
    for bid in ids:
        parts, glow, base = BUILDERS[bid]()
        main = join(parts, f"boss_{bid}", "default")
        objs = [main]
        if glow:
            objs.append(join(glow, f"boss_{bid}_glow", "glow"))
        H.export_model(os.path.join(ROOT, "assets", "models", f"boss_{bid}.htfm"), objects=objs,
                       bone_ref=H.BoneRef(os.path.join(REF, base + ".json")), axis="mesh", extra={"base": base})
        for o in objs:
            o.location.x += x
        x += 5.0
    if preview:
        H.render_preview(preview, target=(x / 2 - 2.5, 0, 0), dist=x * 1.1 + 3, elev=38, azim=-115, size=(1800, 900), lens=40, water=False)
