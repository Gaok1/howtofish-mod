"""Biblioteca das lutas de chefe (Arquipelago Perdido): carrega .htfm, posa pelos ossos do base, monta fx e
storyboards. Blender 4.5 headless. Nao edita htflib; so usa.

Espacos:
- "mesh" (peixes/chefes): Unity (x, y, z) -> Blender (x, -y, z). X = comprimento, Z = cima (no Blender).
- "world" (fx/props):     Unity (x, y, z) -> Blender (x, z, y). Frente do Unity (+Z) = +Y do Blender.
"""
import bpy, bmesh, json, math, os, sys
from mathutils import Vector as V, Matrix, Quaternion

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(ROOT, "blender"))
import htflib as H

MODELS = os.path.join(ROOT, "assets", "models")
ANIMS = os.path.join(ROOT, "assets", "anims")
PREV = os.path.join(ROOT, "build", "previews")
REF = os.path.join(ROOT, "blender", "ref")
D = math.radians

# hierarquia real dos ossos (decomp/dump/items.txt: caminhos "Albatross/Armature/body/wing_l/wing2_l" etc.)
RIGS = {
    "Manta": {"body": None, "wing_r": "body", "wing_l": "body"},
    "Albatross": {"body": None, "tail": "body", "wing_r": "body", "wing2_r": "wing_r", "foot_r": "body",
                  "wing_l": "body", "wing2_l": "wing_l", "foot_l": "body", "head": "body", "beak": "head"},
    "BlueShark": {"Bone": None, "Bone.001": "Bone"},
}
S = Matrix.Diagonal((1, -1, 1, 1))   # espelho Blender(mesh) <-> Unity(mesh)


class Rig:
    """Ossos do base em espaco de malha do Blender. world[b] = matriz de descanso (inversa da bindpose)."""

    def __init__(self, base):
        self.base = base
        d = json.load(open(os.path.join(REF, base + ".json"), encoding="utf-8"))
        self.bones = d["bones"]
        self.parent = RIGS[base]
        self.world_u = {}
        for i, b in enumerate(self.bones):
            m = Matrix([d["bindposes"][i][r * 4:r * 4 + 4] for r in range(4)])
            self.world_u[b] = m.inverted()
        self.pivot = {b: (S @ self.world_u[b] @ S).translation.copy() for b in self.bones}

    def order(self):
        out = []
        def rec(p):
            for b in self.bones:
                if self.parent[b] == p:
                    out.append(b); rec(b)
        rec(None)
        return out

    def fk(self, rots):
        """rots: {osso: [(eixo(x,y,z no espaco de malha do Blender), graus), ...]} -> {osso: Matrix delta (Blender)}.
        Cada osso gira em torno do proprio pivo (ja levado pelo pai); eixos no espaco de malha em descanso."""
        delta = {}
        for b in self.order():
            p = self.parent[b]
            dp = delta[p] if p else Matrix.Identity(4)
            m = Matrix.Identity(4)
            for axis, deg in rots.get(b, []):
                m = m @ Matrix.Rotation(D(deg), 4, V(axis))
            pv = self.pivot[b]
            delta[b] = dp @ Matrix.Translation(pv) @ m @ Matrix.Translation(-pv)
        return delta

    def local_unity(self, delta):
        """{osso: (pos(x,y,z), quat(x,y,z,w))} local no Unity. Raiz: relativa ao espaco de malha (ver doc)."""
        out = {}
        wu = {b: (S @ delta[b] @ S) @ self.world_u[b] for b in self.bones}
        for b in self.bones:
            p = self.parent[b]
            m = wu[b] if p is None else wu[p].inverted() @ wu[b]
            loc, q, sc = m.decompose()
            out[b] = ((loc.x, loc.y, loc.z), (q.x, q.y, q.z, q.w))
        return out


def load_htfm(name, rig=None, delta=None, scale=1.0, xf=None, suffix=""):
    """Importa um .htfm para a cena (um objeto por parte). delta: {osso: Matrix} do Rig.fk (skinning linear).
    xf: Matrix aplicada depois da escala (posicao/rotacao no mundo do storyboard)."""
    d = json.load(open(os.path.join(MODELS, name + ".htfm"), encoding="utf-8"))
    axis = d.get("axis", "world")
    objs = []
    for part in d["parts"]:
        v, t, uv = part["v"], part["t"], part["uv"]
        n = len(v) // 3
        if axis == "mesh":
            pts = [V((v[3 * i], -v[3 * i + 1], v[3 * i + 2])) for i in range(n)]
        else:
            pts = [V((v[3 * i], v[3 * i + 2], v[3 * i + 1])) for i in range(n)]
        if rig is not None and delta is not None and "bw" in part:
            bw = part["bw"]
            mats = [delta[b] for b in rig.bones]
            for i in range(n):
                q = V((0, 0, 0)); tot = 0.0
                for k in range(4):
                    w = bw[8 * i + 4 + k]
                    if w > 0:
                        q += (mats[int(bw[8 * i + k])] @ pts[i]) * w; tot += w
                if tot > 0:
                    pts[i] = q / tot
        m = Matrix.Scale(scale, 4)
        if xf is not None:
            m = xf @ m
        pts = [m @ p for p in pts]
        me = bpy.data.meshes.new(part["name"] + suffix)
        me.from_pydata(pts, [], [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)])
        uvl = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li, vi in zip(poly.loop_indices, poly.vertices):
                uvl.data[li].uv = (uv[2 * vi], uv[2 * vi + 1])
        o = H.new_obj(part["name"] + suffix, me, mat=part.get("material", "default"))
        objs.append(o)
    return objs


def xform(loc=(0, 0, 0), yaw=0.0, pitch=0.0, roll=0.0):
    """Matriz de mundo do storyboard: modelo com +X = frente. yaw em Z, pitch (nariz para cima +) em Y, roll em X."""
    return Matrix.Translation(V(loc)) @ Matrix.Rotation(D(yaw), 4, 'Z') @ Matrix.Rotation(D(-pitch), 4, 'Y') @ Matrix.Rotation(D(roll), 4, 'X')


# ------------------------------------------------------------------ construtor de fx
class Fx:
    """Junta triangulos/quads por material e cor; vira objetos <nome> (default) e <nome>_glow."""

    def __init__(self, name):
        self.name = name
        self.geo = {"default": ([], [], []), "glow": ([], [], [])}

    def add(self, verts, faces, color, mat="glow", m=None):
        vs, fs, cs = self.geo[mat]
        b = len(vs)
        for p in verts:
            p = V(p)
            vs.append(m @ p if m is not None else p)
        for f in faces:
            fs.append(tuple(b + i for i in f)); cs.append(color)

    def quad_strip_ring(self, r0, r1, z0, z1, n, color, mat="glow", a0=0.0, a1=360.0, m=None):
        closed = abs((a1 - a0) - 360.0) < 1e-6
        k = n if closed else n + 1
        verts, faces = [], []
        for i in range(k):
            a = D(a0 + (a1 - a0) * i / n)
            verts.append((math.cos(a) * r0, math.sin(a) * r0, z0))
            verts.append((math.cos(a) * r1, math.sin(a) * r1, z1))
        for i in range(n):
            j = (i + 1) % k
            faces.append((2 * i, 2 * j, 2 * j + 1, 2 * i + 1))
        self.add(verts, faces, color, mat, m)

    def prism(self, pts, thick, color, mat="glow", m=None, axis=(0, 0, 1)):
        """Poligono convexo (lista de pontos no plano) extrudado por thick ao longo de axis (centrado)."""
        ax = V(axis).normalized() * (thick / 2)
        n = len(pts)
        verts = [V(p) - ax for p in pts] + [V(p) + ax for p in pts]
        faces = [tuple(range(n - 1, -1, -1)), tuple(range(n, 2 * n))]
        for i in range(n):
            j = (i + 1) % n
            faces.append((i, j, n + j, n + i))
        self.add(verts, faces, color, mat, m)

    def spike(self, base_c, tip, r, n, color, mat="glow", m=None, color2=None):
        base_c, tip = V(base_c), V(tip)
        d = (tip - base_c).normalized()
        u = d.orthogonal().normalized(); w = d.cross(u)
        verts = [base_c + (u * math.cos(2 * math.pi * i / n) + w * math.sin(2 * math.pi * i / n)) * r for i in range(n)] + [tip]
        for i in range(n):
            self.add([verts[i], verts[(i + 1) % n], verts[n]], [(0, 1, 2)], color2 if (color2 and i % 2) else color, mat, m)
        self.add(verts[:n], [tuple(range(n - 1, -1, -1))], color, mat, m)

    def tube(self, path, radii, n, color, mat="glow", m=None, color2=None, cap=True):
        path = [V(p) for p in path]
        rings = []
        for i, p in enumerate(path):
            d = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
            u = d.orthogonal().normalized() if i == 0 else (rings[-1][1] - rings[-1][1].project(d)).normalized()
            w = d.cross(u)
            r = radii[i] if isinstance(radii, (list, tuple)) else radii
            rings.append(([p + (u * math.cos(2 * math.pi * k / n) + w * math.sin(2 * math.pi * k / n)) * r for k in range(n)], u))
        for i in range(len(rings) - 1):
            a, b = rings[i][0], rings[i + 1][0]
            for k in range(n):
                self.add([a[k], a[(k + 1) % n], b[(k + 1) % n], b[k]], [(0, 1, 2, 3)], color2 if (color2 and (i + k) % 2) else color, mat, m)
        if cap:
            self.add(rings[0][0], [tuple(range(n - 1, -1, -1))], color, mat, m)
            self.add(rings[-1][0], [tuple(range(n))], color, mat, m)

    def build(self, xf=None, scale=1.0, suffix=""):
        objs = []
        for mat, (vs, fs, cs) in self.geo.items():
            if not fs:
                continue
            me = bpy.data.meshes.new(self.name + suffix)
            mm = Matrix.Scale(scale, 4)
            if xf is not None:
                mm = xf @ mm
            me.from_pydata([mm @ p for p in vs], [], fs)
            uvl = me.uv_layers.new(name="UVMap")
            for poly, c in zip(me.polygons, cs):
                u, v = H.uv_for(c)
                for li in poly.loop_indices:
                    uvl.data[li].uv = (u, v)
            bm = bmesh.new(); bm.from_mesh(me)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
            bm.to_mesh(me); bm.free()
            nm = self.name + ("" if mat == "default" else "_glow") + suffix
            objs.append(H.new_obj(nm, me, mat=mat))
        return objs

    def ntris(self):
        return sum(len(f) - 2 for mat in self.geo.values() for f in mat[1])

    def scaled(self, sx, sy, sz):
        """Copia com escala nao uniforme (para storyboard: aneis esticados)."""
        c = Fx(self.name)
        for mat, (vs, fs, cs) in self.geo.items():
            c.geo[mat] = ([V((p.x * sx, p.y * sy, p.z * sz)) for p in vs], list(fs), list(cs))
        return c


# ------------------------------------------------------------------ render
def setup_render(bg=(0.04, 0.08, 0.13)):
    sc = bpy.context.scene
    mat = H.palette_material()
    for o in sc.objects:
        if o.type == 'MESH' and not o.data.materials:
            o.data.materials.append(mat)
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'TEXTURE'
    sh.show_shadows = False
    sh.show_cavity = True
    sh.cavity_type = 'BOTH'
    w = sc.world or bpy.data.worlds.new("w")
    sc.world = w
    w.use_nodes = False
    w.color = bg
    sh.background_type = 'WORLD'
    sc.view_settings.view_transform = 'Standard'
    sc.render.film_transparent = False


def flat(name, size, loc, color):
    """Plano chapado de cor fixa (agua/chao do storyboard), fora da paleta."""
    bpy.ops.mesh.primitive_plane_add(size=size, location=loc)
    o = bpy.context.active_object
    o.name = name
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    tex = m.node_tree.nodes.new("ShaderNodeTexImage")
    img = bpy.data.images.new(name + "_c", 4, 4)
    img.pixels = [c for _ in range(16) for c in (*color, 1)]
    tex.image = img
    m.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    o.data.materials.append(m)
    return o


def render(path, target, dist, elev, azim, size=(1000, 620), lens=50, ortho=None):
    sc = bpy.context.scene
    cd = bpy.data.cameras.new("_cam")
    cd.lens = lens; cd.clip_start = 0.05; cd.clip_end = 5000
    if ortho:
        cd.type = 'ORTHO'; cd.ortho_scale = ortho
    cam = bpy.data.objects.new("_cam", cd)
    sc.collection.objects.link(cam)
    a, e = D(azim), D(elev)
    tv = V(target)
    cam.location = tv + V((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e))) * dist
    cam.rotation_euler = (tv - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)


def human(loc=(0, 0, 0), color="#ff6a00", facing=0.0, height=1.8):
    s = height / 1.8
    parts = [((0, 0, 1.62), (0.24, 0.22, 0.26)), ((0, 0, 1.18), (0.42, 0.24, 0.58)),
             ((-0.11, 0, 0.45), (0.17, 0.2, 0.9)), ((0.11, 0, 0.45), (0.17, 0.2, 0.9)),
             ((-0.29, 0, 1.12), (0.12, 0.14, 0.62)), ((0.29, 0, 1.12), (0.12, 0.14, 0.62))]
    for i, (c, sz) in enumerate(parts):
        o = H.prim("cube", "_human", color=color)
        o.scale = (sz[0] * s, sz[1] * s, sz[2] * s)
        o.location = V(loc) + Matrix.Rotation(D(facing), 4, 'Z') @ (V(c) * s)
        o.rotation_euler = (0, 0, D(facing))


def boat(loc=(0, 0, 0), yaw=0.0):
    """Barquinho de referencia (5 m), so para escala no storyboard."""
    f = Fx("_boat")
    hull = [(-2.4, -0.9, 0.5), (1.6, -0.9, 0.5), (2.7, 0, 0.6), (1.6, 0.9, 0.5), (-2.4, 0.9, 0.5)]
    low = [(-2.1, -0.6, -0.25), (1.4, -0.6, -0.25), (2.1, 0, -0.2), (1.4, 0.6, -0.25), (-2.1, 0.6, -0.25)]
    n = len(hull)
    f.add(hull + low, [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)] + [tuple(range(n))], "#8a5a33", "default")
    f.prism([(-2.2, -0.75, 0.52), (1.5, -0.75, 0.52), (2.3, 0, 0.58), (1.5, 0.75, 0.52), (-2.2, 0.75, 0.52)], 0.06, "#c79a5e", "default")
    f.build(xf=Matrix.Translation(V(loc)) @ Matrix.Rotation(D(yaw), 4, 'Z'))


def stack(out, files, cols=1, keep=False):
    import numpy as np
    ims = []
    for fpath in files:
        im = bpy.data.images.load(fpath)
        w, h = im.size
        ims.append(np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4))
        bpy.data.images.remove(im)
    rows = []
    for r in range(0, len(ims), cols):
        row = ims[r:r + cols]
        while len(row) < cols:
            row.append(np.zeros_like(ims[0]))
        rows.append(np.concatenate(row, axis=1))
    full = np.concatenate(list(reversed(rows)), axis=0)
    h, w = full.shape[:2]
    im = bpy.data.images.new("_stack", w, h, alpha=True)
    im.pixels = full.ravel()
    im.filepath_raw = out
    im.file_format = 'PNG'
    im.save()
    bpy.data.images.remove(im)
    if not keep:
        for fpath in files:
            os.remove(fpath)
    print("[boss] previa:", out)
