"""v2lib - construtor de malhas dos chefes/minichefes v2 (Arquipelago Perdido).

Tudo e modelado no ESPACO DA MALHA do peixe base (Blender: X comprido, Z para cima; Unity = (x, -y, z)).
Diferencas para o fishgen (v1):
  - Model junta pecas (verts+faces) com cor por face e PESOS DE OSSO EXPLICITOS por vertice: cada peca pode ter
    uma "ancora" (ponto onde os pesos sao avaliados) -> dentes, arpoes, cristais e cracas ficam rigidos.
  - Os pesos vem de uma funcao wfn(p) -> {osso: peso} ajustada ao perfil de pesos da malha original (ref/*.json).
  - A exportacao continua sendo a H.export_model (mesmo formato .htfm); o Model se passa por "bone_ref".
"""
import bpy, bmesh, json, math, os, random, sys
from mathutils import Vector, Matrix, kdtree
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import htflib as H

V = Vector
ROOT = os.path.abspath(os.path.join(H.HERE, ".."))
REF = os.path.join(H.HERE, "ref")
PI = math.pi

# ------------------------------------------------------------------ utilidades numericas
def lerp(a, b, f):
    return a + (b - a) * f

def clamp(x, a=0.0, b=1.0):
    return a if x < a else b if x > b else x

def smooth(f):
    f = clamp(f)
    return f * f * (3 - 2 * f)

def pl(x, tab):
    """Interpolacao linear por partes: tab = [(x0, y0), (x1, y1), ...] crescente em x."""
    if x <= tab[0][0]:
        return tab[0][1]
    for i in range(len(tab) - 1):
        a, b = tab[i], tab[i + 1]
        if x <= b[0]:
            return lerp(a[1], b[1], (x - a[0]) / max(1e-9, b[0] - a[0]))
    return tab[-1][1]

def pchip(xs, ys):
    """Interpolador cubico monotono (Fritsch-Carlson): sem ondulacao entre as estacoes."""
    n = len(xs)
    h = [xs[i + 1] - xs[i] for i in range(n - 1)]
    d = [(ys[i + 1] - ys[i]) / h[i] for i in range(n - 1)]
    m = [0.0] * n
    m[0], m[-1] = d[0], d[-1]
    for i in range(1, n - 1):
        if d[i - 1] * d[i] <= 0:
            m[i] = 0.0
        else:
            w1, w2 = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]
            m[i] = (w1 + w2) / (w1 / d[i - 1] + w2 / d[i])
    def f(x):
        if x <= xs[0]:
            return ys[0]
        if x >= xs[-1]:
            return ys[-1]
        i = 0
        while x > xs[i + 1]:
            i += 1
        t = (x - xs[i]) / h[i]
        t2, t3 = t * t, t * t * t
        return ((2 * t3 - 3 * t2 + 1) * ys[i] + (t3 - 2 * t2 + t) * h[i] * m[i]
                + (-2 * t3 + 3 * t2) * ys[i + 1] + (t3 - t2) * h[i] * m[i + 1])
    return f

def hsh(*a):
    """Ruido deterministico 0..1 a partir de inteiros/floats."""
    x = 0x9E3779B1
    for v in a:
        k = int(math.floor(v * 1000.0)) & 0xffffffff
        x ^= k + 0x9E3779B9 + ((x << 6) & 0xffffffff) + (x >> 2)
        x = (x * 0x85EBCA6B) & 0xffffffff
        x ^= x >> 13
    return (x & 0xffff) / 65535.0

def rot_y(deg, pivot=(0, 0, 0)):
    p = V(pivot)
    return Matrix.Translation(p) @ Matrix.Rotation(math.radians(deg), 4, 'Y') @ Matrix.Translation(-p)

def rot_axis(deg, axis, pivot=(0, 0, 0)):
    p = V(pivot)
    return Matrix.Translation(p) @ Matrix.Rotation(math.radians(deg), 4, V(axis)) @ Matrix.Translation(-p)

# ------------------------------------------------------------------ primitivas -> (verts, faces)
def loft(rings, cap0=True, cap1=True, closed=True):
    n = len(rings[0])
    verts = [V(p) for r in rings for p in r]
    faces = []
    for i in range(len(rings) - 1):
        for k in range(n if closed else n - 1):
            k2 = (k + 1) % n
            faces.append((i * n + k, i * n + k2, (i + 1) * n + k2, (i + 1) * n + k))
    if cap0:
        faces.append(tuple(range(n)))
    if cap1:
        faces.append(tuple(range((len(rings) - 1) * n, len(rings) * n)))
    return verts, faces

def frames(path, up=V((0, 0, 1))):
    """Referenciais (t, u, w) ao longo de um caminho (transporte paralelo simples)."""
    path = [V(p) for p in path]
    out = []
    u_prev = None
    for i, p in enumerate(path):
        a = path[max(0, i - 1)]
        b = path[min(len(path) - 1, i + 1)]
        t = (b - a)
        t = t.normalized() if t.length > 1e-9 else V((1, 0, 0))
        if u_prev is None:
            u = V(up).cross(t)
            if u.length < 1e-4:
                u = V((0, 1, 0)).cross(t)
                if u.length < 1e-4:
                    u = V((1, 0, 0)).cross(t)
        else:
            u = u_prev - t * u_prev.dot(t)
            if u.length < 1e-6:
                u = V(up).cross(t)
        u.normalize()
        w = t.cross(u).normalized()
        out.append((t, u, w))
        u_prev = u
    return out

def tube(path, radii, n=6, up=V((0, 0, 1)), cap=True, squash=(1.0, 1.0), twist=0.0, phase=0.0):
    """Tubo ao longo de um caminho. radii: numero ou lista. squash: achatamento (u, w). twist: graus por ponto."""
    path = [V(p) for p in path]
    if not isinstance(radii, (list, tuple)):
        radii = [radii] * len(path)
    fr = frames(path, up)
    rings = []
    for i, p in enumerate(path):
        t, u, w = fr[i]
        r = radii[i]
        ring = []
        for k in range(n):
            a = 2 * PI * k / n + math.radians(phase + twist * i)
            ring.append(p + (u * math.cos(a) * squash[0] + w * math.sin(a) * squash[1]) * r)
        rings.append(ring)
    return loft(rings, cap, cap)

def spike(base, tip, r, n=4, up=V((0, 0, 1)), squash=(1.0, 1.0), phase=0.0):
    return tube([base, tip], [r, 0.0], n, up, True, squash, 0.0, phase)

def box(c, size, m=None):
    sx, sy, sz = size[0] / 2, size[1] / 2, size[2] / 2
    vs = [V((x, y, z)) for x in (-sx, sx) for y in (-sy, sy) for z in (-sz, sz)]
    if m is not None:
        vs = [m @ v for v in vs]
    vs = [v + V(c) for v in vs]
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    return vs, faces

def ico(c, r, scale=(1, 1, 1), sub=1, m=None):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
    vs = [V((v.co.x * scale[0], v.co.y * scale[1], v.co.z * scale[2])) for v in bm.verts]
    if m is not None:
        vs = [m @ v for v in vs]
    vs = [v + V(c) for v in vs]
    bm.verts.index_update()
    faces = [tuple(v.index for v in f.verts) for f in bm.faces]
    bm.free()
    return vs, faces

def plate(pts, vec):
    """Poligono (lista de pontos 3D) extrudado pelo vetor vec."""
    n = len(pts)
    vs = [V(p) for p in pts] + [V(p) + V(vec) for p in pts]
    faces = [tuple(range(n)), tuple(range(n, 2 * n))]
    for i in range(n):
        j = (i + 1) % n
        faces.append((i, j, n + j, n + i))
    return vs, faces

def tooth(base, tip, wdir, tw, tt):
    """Dente triangular achatado: base retangular (tw ao longo de wdir, tt de espessura) + ponta."""
    base, tip, wdir = V(base), V(tip), V(wdir).normalized()
    ax = (tip - base).normalized()
    td = ax.cross(wdir)
    if td.length < 1e-6:
        td = V((0, 1, 0))
    td.normalize()
    vs = [base - wdir * tw / 2 - td * tt / 2, base + wdir * tw / 2 - td * tt / 2,
          base + wdir * tw / 2 + td * tt / 2, base - wdir * tw / 2 + td * tt / 2, tip]
    return vs, [(0, 1, 2, 3), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)]

def fin(rows, origin, A, B, thick, nu=4, prof=None, taper=0.55, warp=None, min_t=0.12):
    """Nadadeira/asa em grade com perfil de lente (borda fina, meio grosso).
    rows: [(b, a_le, a_te)] da raiz para a ponta - b = distancia ao longo de B, a_* ao longo de A.
    thick: espessura maxima na raiz. warp(p, b_frac) -> p desloca os pontos (curvatura, diedro)."""
    origin, A, B = V(origin), V(A).normalized(), V(B).normalized()
    N = A.cross(B).normalized()
    prof = prof or [0.0, 0.9, 1.0, 0.7, 0.0] if nu == 4 else (prof or [math.sin(PI * i / nu) ** 0.7 for i in range(nu + 1)])
    bmax = max(abs(r[0]) for r in rows) or 1.0
    b0 = rows[0][0]
    verts, faces = [], []
    nr = len(rows)
    W = nu + 1
    for (b, le, te) in rows:
        f = clamp((b - b0) / max(1e-9, bmax - b0))
        tk = thick * max(min_t, (1 - f) ** taper)
        for side in (1, -1):
            for i in range(W):
                a = lerp(le, te, i / nu)
                p = origin + A * a + B * b
                if warp:
                    p = warp(p, f)
                verts.append(p + N * (side * tk * prof[i] / 2))
    def idx(r, side, i):
        return r * 2 * W + (0 if side > 0 else W) + i
    for r in range(nr - 1):
        for i in range(nu):
            faces.append((idx(r, 1, i), idx(r, 1, i + 1), idx(r + 1, 1, i + 1), idx(r + 1, 1, i)))
            faces.append((idx(r, -1, i), idx(r + 1, -1, i), idx(r + 1, -1, i + 1), idx(r, -1, i + 1)))
    for i in range(nu):
        faces.append((idx(0, 1, i), idx(0, -1, i), idx(0, -1, i + 1), idx(0, 1, i + 1)))
        r = nr - 1
        faces.append((idx(r, 1, i), idx(r, 1, i + 1), idx(r, -1, i + 1), idx(r, -1, i)))
    return verts, faces

def xform(geo, m):
    return [m @ v for v in geo[0]], geo[1]

# ------------------------------------------------------------------ corpo de peixe (secoes)
class Body:
    """Corpo por estacoes: (x, zc, ht, hb, w[, e]) - centro z, altura acima/abaixo do centro, meia largura,
    expoente da superelipse (1 = elipse, <1 = mais quadrado). Angulo phi: 0 = topo, pi/2 = lado +Y, pi = barriga."""

    def __init__(self, stations, e=0.9):
        xs = [s[0] for s in stations]
        self.x0, self.x1 = xs[0], xs[-1]
        self.f = [pchip(xs, [s[k] for s in stations]) for k in range(1, 5)]
        self.fe = pchip(xs, [(s[5] if len(s) > 5 else e) for s in stations])

    def par(self, x):
        return tuple(f(x) for f in self.f) + (self.fe(x),)

    def pt(self, x, phi, out=0.0):
        zc, ht, hb, w, e = self.par(x)
        s, c = math.sin(phi), math.cos(phi)
        y = math.copysign(abs(s) ** e, s) * w
        z = zc + math.copysign(abs(c) ** e, c) * (ht if c >= 0 else hb)
        p = V((x, y, z))
        if out:
            p += self.nrm(x, phi) * out
        return p

    def nrm(self, x, phi):
        d = 1e-3
        a = self.pt(x, phi + d) - self.pt(x, phi - d)
        b = self.pt(min(self.x1, x + d), phi) - self.pt(max(self.x0, x - d), phi)
        n = a.cross(b)
        if n.length < 1e-12:
            return V((0, math.sin(phi), math.cos(phi)))
        n.normalize()
        # garante que aponta para fora
        if n.dot(V((0, math.sin(phi), math.cos(phi)))) < 0:
            n = -n
        return n

    def top(self, x):
        zc, ht, hb, w, e = self.par(x)
        return zc + ht

    def bot(self, x):
        zc, ht, hb, w, e = self.par(x)
        return zc - hb

    def ring(self, x, phis):
        return [self.pt(x, p) for p in phis]

def even_phis(n, phim=None, km=None):
    """Angulos do anel. Com phim/km: o vertice km (e o espelhado) fica exatamente na linha da boca phim."""
    if phim is None:
        return [2 * PI * k / n for k in range(n)]
    out = []
    h = n // 2
    for k in range(n):
        kk = k if k <= h else n - k
        if kk <= km:
            a = phim * kk / km
        else:
            a = phim + (PI - phim) * (kk - km) / (h - km)
        out.append(a if k <= h else -a)
    return out

# ------------------------------------------------------------------ modelo
class Model:
    flips = 0
    nonman = 0
    def __init__(self, name, base, wfn, bones):
        self.name, self.base, self.wfn, self.bones = name, base, wfn, bones
        self.verts = []          # (Vector, ancora ou None)
        self.vkey = {}
        self.tris = {"default": [], "glow": []}   # (i, j, k, cor)
        self.objs = []
        self.scale = 1.0

    def _vi(self, p, anchor, w=None):
        key = (round(p.x, 5), round(p.y, 5), round(p.z, 5),
               None if anchor is None else (round(anchor.x, 3), round(anchor.y, 3), round(anchor.z, 3)), id(w) if w is not None else 0)
        i = self.vkey.get(key)
        if i is None:
            i = len(self.verts)
            self.vkey[key] = i
            self.verts.append((V(p), None if anchor is None else V(anchor), w))
        return i

    def add(self, geo, color, mat="default", anchor=None, m=None, recalc=True, orient=None, weld=1e-5, w=None):
        """Acrescenta uma peca. color: '#hex' ou fn(centro, normal) -> '#hex'. anchor: ponto rigido para os pesos.
        w: pesos proprios da peca - dict {osso: peso} ou fn(p) -> dict (no lugar da funcao geral do modelo)."""
        verts, faces = geo
        if m is not None:
            verts = [m @ V(v) for v in verts]
        self._add(verts, faces, color, mat, anchor, recalc, orient, weld, w)

    def _add(self, verts, faces, color, mat, anchor, recalc, orient, weld, w=None):
        bm = bmesh.new()
        bv = [bm.verts.new(V(v)) for v in verts]
        for f in faces:
            ids = []
            for i in f:
                if i not in ids:
                    ids.append(i)
            if len(ids) < 3:
                continue
            try:
                bm.faces.new([bv[i] for i in ids])
            except ValueError:
                pass
        if weld:
            bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=weld)
        # remove faces degeneradas
        dead = [f for f in bm.faces if f.calc_area() < 1e-10]
        if dead:
            bmesh.ops.delete(bm, geom=dead, context='FACES')
        if recalc:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
            # pecas finas as vezes saem do avesso: confere pelo volume com sinal (pecas fechadas)
            if all(e.is_manifold for e in bm.edges):
                if bm.calc_volume(signed=True) < 0:
                    bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
                    Model.flips += 1
            else:
                Model.nonman += 1
                if os.environ.get("V2_DEBUG"):
                    c = sum((v.co for v in bm.verts), V((0, 0, 0))) / len(bm.verts)
                    print("[v2] peca aberta com recalc:", len(bm.verts), "verts em", tuple(round(x, 2) for x in c))
        bm.normal_update()
        if orient is not None:
            o = V(orient)
            tot = sum((f.normal.dot(o) * f.calc_area() for f in bm.faces), 0.0)
            if tot < 0:
                bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
                bm.normal_update()
        cols = []
        for f in bm.faces:
            cols.append(color(f.calc_center_median(), f.normal.copy()) if callable(color) else color)
        lay = bm.faces.layers.int.new("ci")
        for i, f in enumerate(bm.faces):
            f[lay] = i
        bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='SHORT_EDGE', ngon_method='BEAUTY')
        anc = None if anchor is None else V(anchor)
        out = self.tris[mat]
        for f in bm.faces:
            if f.calc_area() < 1e-10:
                continue
            a, b, c = [self._vi(v.co, anc, w) for v in f.verts]
            out.append((a, b, c, cols[f[lay]]))
        bm.free()

    def ntris(self):
        return sum(len(t) for t in self.tris.values())

    # ---- pesos
    def weights(self, i):
        p, a, wo = self.verts[i]
        if isinstance(wo, dict):
            w = wo
        else:
            w = (wo or self.wfn)(a if a is not None else p)
        items = sorted(((b, x) for b, x in w.items() if x > 1e-4), key=lambda t: -t[1])[:4]
        tot = sum(x for b, x in items) or 1.0
        return [(b, x / tot) for b, x in items]

    def transfer(self, verts):
        """Interface do htflib.BoneRef: verts no espaco Unity (x, -y, z), ja escalados."""
        out = []
        for p in verts:
            co, i, d = self._kd.find((p[0], -p[1], p[2]))
            ws = self._wcache[i]
            bs = [b for b, x in ws] + [0] * (4 - len(ws))
            xs = [round(x, 4) for b, x in ws] + [0.0] * (4 - len(ws))
            out.extend(bs + xs)
        return {"bw": out}

    # ---- objetos do Blender
    def build(self, scale=1.0, pose=None, suffix=""):
        """Cria os objetos (um por material). pose: {osso: Matrix} deforma por skinning linear (teste)."""
        self.scale = scale
        self._wcache = [self.weights(i) for i in range(len(self.verts))]
        pos = []
        for i, (p, a, _w) in enumerate(self.verts):
            if pose:
                q = V((0, 0, 0))
                for b, x in self._wcache[i]:
                    mm = pose.get(self.bones[b])
                    q += (mm @ p if mm is not None else p) * x
                p = q
            pos.append(p * scale)
        self._kd = kdtree.KDTree(len(pos))
        for i, p in enumerate(pos):
            self._kd.insert(p, i)
        self._kd.balance()
        objs = []
        for mat, tris in self.tris.items():
            if not tris:
                continue
            used = sorted({i for t in tris for i in t[:3]})
            remap = {g: l for l, g in enumerate(used)}
            me = bpy.data.meshes.new(self.name + suffix)
            me.from_pydata([pos[g] for g in used], [], [(remap[a], remap[b], remap[c]) for a, b, c, col in tris])
            uvl = me.uv_layers.new(name="UVMap")
            for poly, t in zip(me.polygons, tris):
                u, v = H.uv_for(t[3])
                for li in poly.loop_indices:
                    uvl.data[li].uv = (u, v)
            nm = self.name + ("" if mat == "default" else "_" + mat) + suffix
            o = H.new_obj(nm, me, mat=mat)
            objs.append(o)
        self.objs = objs
        return objs

    def export(self, path, length_factor=None):
        """length_factor: None = chefe sem campo length (k=1). Numero f = modelo f vezes maior que o base:
        os vertices saem escalados por f e length = f * comprimento do base (o C# divide de volta e escala os ossos)."""
        f = length_factor or 1.0
        objs = self.build(scale=f)
        extra = {"base": self.base}
        if length_factor is not None:
            idx = json.load(open(os.path.join(REF, "_index.json"), encoding="utf-8"))[self.base]
            extra["length"] = round(idx["size"][0] * f, 4)
        H.export_model(path, objects=objs, bone_ref=self, axis="mesh", extra=extra)
        return objs

# ------------------------------------------------------------------ pesos por base (perfil medido nas malhas originais)
def w_fish(tab):
    def f(p):
        w = pl(p.x, tab)
        return {0: 1 - w, 1: w}
    return f

W_BLUESHARK = w_fish([(-0.30, 0), (-0.2, 0.03), (0.0, 0.11), (0.1, 0.29), (0.2, 0.5), (0.45, 0.7), (0.7, 0.85), (0.9, 1.0)])
W_TUNA = w_fish([(-0.95, 0), (-0.6, 0.06), (-0.4, 0.11), (-0.15, 0.2), (-0.04, 0.32), (0.08, 0.68), (0.25, 0.8), (0.5, 0.9), (0.85, 1.0)])
W_GOBLIN = w_fish([(-0.35, 0), (-0.2, 0.03), (-0.07, 0.18), (0.07, 0.65), (0.2, 0.94), (0.3, 1.0)])

def w_manta(p):
    y = abs(p.y)
    w = pl(y, [(0.15, 0), (0.5, 0.12), (0.7, 0.3), (0.82, 0.55), (1.05, 0.7), (1.3, 0.8), (1.55, 0.93), (1.75, 0.97), (2.4, 0.98)])
    # cabeca e chifres cefalicos nao batem com a asa; a cauda (x grande, perto do eixo) tambem nao
    w *= smooth((p.x + 1.15) / 0.5)
    b = 2 if p.y < 0 else 1  # Blender -y = Unity +y = wing_l (osso 2); Blender +y = wing_r (osso 1)
    return {0: 1 - w, b: w}

# Albatroz (Blender): cabeca em -Y, asas em X. Ossos: 0 body, 1 tail, 2 wing_r(x<0), 3 wing2_r, 4 foot_r, 5 wing_l(x>0),
# 6 wing2_l, 7 foot_l, 8 head, 9 beak
def w_alba_wing(p):
    x = abs(p.x)
    r = p.x < 0
    wi, wo = (2, 3) if r else (5, 6)
    root = pl(x, [(0.10, 0.0), (0.22, 0.75), (0.34, 1.0)])     # corpo -> asa
    outer = pl(x, [(0.2, 0.05), (0.5, 0.12), (0.7, 0.25), (0.86, 0.5), (1.0, 0.72), (1.1, 0.87), (1.3, 1.0)])
    return {0: 1 - root, wi: root * (1 - outer), wo: root * outer}

def find_ref_bone_pos(base):
    import numpy as np
    d = json.load(open(os.path.join(REF, base + ".json"), encoding="utf-8"))
    out = {}
    for i, b in enumerate(d["bones"]):
        mi = np.linalg.inv(np.array(d["bindposes"][i]).reshape(4, 4))
        out[b] = V((mi[0, 3], -mi[1, 3], mi[2, 3]))   # Unity -> Blender
    return out

# ------------------------------------------------------------------ detalhes de superficie
def ribbon_on(body, pts, width, lift=0.006, taper=True):
    """Faixa em relevo sobre o corpo (cicatriz, risco): pts = [(x, phi)] ; centro elevado, bordas embutidas."""
    P, Nn = [], []
    for x, phi in pts:
        P.append(body.pt(x, phi)); Nn.append(body.nrm(x, phi))
    verts, faces = [], []
    n = len(P)
    for i in range(n):
        t = (P[min(n - 1, i + 1)] - P[max(0, i - 1)]).normalized()
        s = Nn[i].cross(t).normalized()
        f = i / (n - 1)
        w = width * (math.sin(PI * f) ** 0.5 if taper else 1.0) + (0.0 if taper else 0)
        w = max(w, width * 0.08)
        verts += [P[i] + s * w / 2 - Nn[i] * 0.003, P[i] + Nn[i] * lift, P[i] - s * w / 2 - Nn[i] * 0.003]
    for i in range(n - 1):
        a, b = i * 3, (i + 1) * 3
        faces += [(a, b, b + 1, a + 1), (a + 1, b + 1, b + 2, a + 2)]
    return verts, faces

def patch_on(body, cx, cphi, outline, lift=0.005, sub=1):
    """Placa sobre o corpo: outline = [(dx, ds)] em metros (ds = ao longo da circunferencia). Leque a partir do centro."""
    zc, ht, hb, w, e = body.par(cx)
    rad = max(0.02, (w + (ht + hb) / 2) / 2)
    c = body.pt(cx, cphi, lift)
    verts = [c]
    for dx, ds in outline:
        verts.append(body.pt(cx + dx, cphi + ds / rad, lift * 0.25))
    n = len(outline)
    faces = [(0, 1 + i, 1 + (i + 1) % n) for i in range(n)]
    return verts, faces

def barnacle(p, n, r, h, seed=0):
    """Craca: tronco de cone com boca escura. Devolve [(geo, cor)]."""
    rnd = random.Random(seed)
    p, n = V(p), V(n).normalized()
    tip = p + n * h
    body_geo = tube([p - n * r * 0.4, tip], [r, r * 0.55], n=5, phase=rnd.uniform(0, 72))
    mouth = tube([tip - n * h * 0.02, tip + n * h * 0.03], [r * 0.38, r * 0.3], n=5, phase=rnd.uniform(0, 72))
    return [(body_geo, rnd.choice(["#cfc6ae", "#b9ae94", "#d8d2c0"])), (mouth, "#2a2622")]

# ------------------------------------------------------------------ cabeca com boca aberta + corpo
def fish_hull(M, body, xs, skin, nseg=16, mouth=None, jit=(0.28, 0.22), keep=3, mat="default"):
    """Casco do peixe. xs: posicoes dos aneis (crescente, focinho -> pedunculo).
    mouth = dict(x0=inicio da boca, xh=dobradica, phim=fn(x) angulo da linha da boca, km=indice do vertice da linha,
                 open=graus, inside='#cor', tongue='#cor', throat='#cor', chin=avanco do queixo, jaw_w=escala Y,
                 palate=arco do ceu da boca (fracao), blend=dist. para voltar aos angulos normais)
    Devolve info para dentes: dict(up=fn(x)->ponto da borda de cima (lado +Y), lo=fn(x)->ponto da borda da mandibula
    (fechada), jawm=Matrix da mandibula aberta, front_up=[pontos], front_lo=[pontos])."""
    h = nseg // 2
    xs = sorted(set(xs))
    if mouth:
        xs = sorted(set(list(xs) + [mouth["x0"], mouth["xh"]]))
    fixed = set(xs[:keep]) | {xs[-1]}
    if mouth:
        fixed |= {mouth["x0"], mouth["xh"]}
    kmj = mouth.get("km", 5) if mouth else -1
    def jpt(x, phis, k):
        """Ponto do anel com tremida deterministica (simetrica em Y) para quebrar a grade regular."""
        k %= nseg
        kk = min(k, nseg - k)
        ph = phis[k]
        if x in fixed or not jit:
            return body.pt(x, ph)
        i = xs.index(x)
        dx = min(xs[i] - xs[i - 1], xs[i + 1] - xs[i])
        if mouth and kk == kmj and x <= mouth["xh"] + 1e-9:
            return body.pt(x, ph)
        jx = (hsh(i, kk, 11) - 0.5) * 2 * jit[0] * dx
        jp = 0.0 if kk in (0, h) else (hsh(i, kk, 23) - 0.5) * 2 * jit[1] * (2 * PI / nseg)
        if mouth and kk == kmj:
            jp = 0.0
        return body.pt(clamp(x + jx, body.x0, body.x1), ph + (jp if k <= h else -jp))
    if not mouth:
        ph = even_phis(nseg)
        rings = [[jpt(x, ph, k) for k in range(nseg)] for x in xs]
        M.add(loft(rings, True, True), skin, mat=mat)
        return {}
    x0, xh, km = mouth["x0"], mouth["xh"], mouth.get("km", 5)
    phim_f = mouth["phim"]
    blend = mouth.get("blend", 0.25)
    nominal = 2 * PI * km / nseg
    def phim(x):
        if x <= xh:
            return phim_f(x)
        return lerp(phim_f(xh), nominal, smooth((x - xh) / blend))
    inside, tongue, throat = mouth.get("inside", "#8a1f24"), mouth.get("tongue", "#b8454a"), mouth.get("throat", "#2a0a0e")
    snout_x = [x for x in xs if x <= x0 + 1e-9]
    head_x = [x for x in xs if x0 - 1e-9 <= x <= xh + 1e-9]
    body_x = [x for x in xs if x >= xh - 1e-9]
    # focinho (aneis completos antes da boca)
    def capcol(base_col, xcap, sign, col):
        def f(c, n):
            if abs(c.x - xcap) < 1e-4 and n.x * sign > 0.9:
                return col
            return base_col(c, n) if callable(base_col) else base_col
        return f
    if len(snout_x) > 1:
        rings = [[jpt(x, even_phis(nseg, phim(x), km), k) for k in range(nseg)] for x in snout_x]
        M.add(loft(rings, True, True), capcol(skin, x0, 1, inside), mat=mat)
    # corpo (da dobradica para tras) - tampa da frente = garganta
    rings = [[jpt(x, even_phis(nseg, phim(x), km), k) for k in range(nseg)] for x in body_x]
    M.add(loft(rings, True, True), capcol(skin, xh, -1, throat), mat=mat)
    # maxila (arco de cima + ceu da boca)
    NP = 3
    pal = mouth.get("palate", 0.35)
    def upper_ring(x):
        ph = even_phis(nseg, phim(x), km)
        arc = [jpt(x, ph, k) for k in list(range(km, -1, -1)) + list(range(nseg - 1, nseg - km - 1, -1))]
        # arc vai de +Y (linha da boca) pelo topo ate -Y ; agora o ceu da boca de -Y de volta a +Y
        a, b = arc[-1], arc[0]
        zc, ht, hb, w, e = body.par(x)
        ch = []
        for i in range(1, NP + 1):
            f = i / (NP + 1)
            p = a.lerp(b, f)
            p.z += pal * ht * math.sin(PI * f)
            ch.append(p)
        return arc + ch
    def is_chord(c, x_lo, x_hi):
        return x_lo - 1e-4 <= c.x <= x_hi + 1e-4
    up_rings = [upper_ring(x) for x in head_x]
    narc = 2 * km + 1
    def up_col(c, n):
        if n.z < -0.25 and abs(n.x) < 0.9:
            # ceu da boca: face de baixo cujo centro esta acima da linha da boca
            pm = body.pt(c.x, phim(c.x))
            if c.z > pm.z - 1e-4 and abs(c.y) < abs(pm.y) - 1e-4:
                return inside
        if abs(n.x) > 0.9 and (abs(c.x - x0) < 1e-4 or abs(c.x - xh) < 1e-4):
            return inside
        return skin(c, n) if callable(skin) else skin
    M.add(loft(up_rings, True, True), up_col, mat=mat)
    # mandibula (arco de baixo + lingua), construida fechada e girada na dobradica
    chin = mouth.get("chin", 0.05)
    jw = mouth.get("jaw_w", 0.95)
    def lower_ring(x):
        ph = even_phis(nseg, phim(x), km)
        arc = [jpt(x, ph, k) for k in range(km, nseg - km + 1)]   # +Y (linha) -> barriga -> -Y
        a, b = arc[-1], arc[0]
        zc, ht, hb, w, e = body.par(x)
        ch = []
        for i in range(1, NP + 1):
            f = i / (NP + 1)
            p = a.lerp(b, f)
            p.z -= 0.18 * hb * math.sin(PI * f)
            ch.append(p)
        ring = arc + ch
        return [V((p.x, p.y * jw, p.z)) for p in ring]
    lo_rings = [lower_ring(x) for x in head_x]
    # queixo arredondado
    r0 = lo_rings[0]
    ctr = sum(r0, V((0, 0, 0))) / len(r0)
    chin_ring = [ctr + (p - ctr) * 0.45 + V((-chin, 0, 0)) for p in r0]
    lo_rings = [chin_ring] + lo_rings
    hinge = body.pt(xh, phim(xh))
    jawm = rot_y(-mouth.get("open", 20.0), (xh, 0, hinge.z))   # cabeca em -X: abrir = ponta desce
    nlo = h - km
    def lo_col_closed(c, n):
        return None
    def lo_col(c, n):
        ci = jawm.inverted() @ c
        ni = jawm.inverted().to_3x3() @ n
        if ni.z > 0.35:
            pm = body.pt(clamp(ci.x, x0, xh), phim(clamp(ci.x, x0, xh)))
            if abs(ci.y) < abs(pm.y) * jw - 1e-4:
                return tongue
        if ni.x > 0.9 and abs(ci.x - xh) < 1e-4:
            return throat
        return skin(ci, ni) if callable(skin) else skin
    M.add(loft(lo_rings, True, True), lo_col, m=jawm, mat=mat)
    def up_pt(x, side=1):
        p = body.pt(x, phim(x))
        return V((p.x, p.y * side, p.z))
    def lo_pt(x, side=1):
        p = body.pt(x, phim(x))
        return V((p.x, p.y * side * jw, p.z))
    ph0 = even_phis(nseg, phim(x0), km)
    front_up = [body.pt(x0, ph0[k]) for k in range(km, nseg - km + 1)]
    front_lo = [V((p.x - chin, ctr.y + (p.y * jw - ctr.y) * 0.45, ctr.z + (p.z - ctr.z) * 0.45)) for p in
                [body.pt(x0, ph0[km]), body.pt(x0, ph0[nseg - km])]]
    return {"up": up_pt, "lo": lo_pt, "jawm": jawm, "front_up": front_up, "front_lo": front_lo, "phim": phim,
            "hinge": hinge}

# ------------------------------------------------------------------ previa
def setup_render(bg=(0.035, 0.07, 0.11)):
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
    sh.cavity_ridge_factor = 1.0
    sh.cavity_valley_factor = 1.0
    w = sc.world or bpy.data.worlds.new("w")
    sc.world = w
    w.use_nodes = False
    w.color = bg
    sh.background_type = 'WORLD'
    sc.view_settings.view_transform = 'Standard'
    sc.render.film_transparent = False

def render(path, target, dist, elev, azim, size=(1800, 900), lens=50, ortho=None):
    sc = bpy.context.scene
    cd = bpy.data.cameras.new("_cam")
    cd.lens = lens
    cd.clip_start = 0.01
    cd.clip_end = 5000
    if ortho:
        cd.type = 'ORTHO'
        cd.ortho_scale = ortho
    cam = bpy.data.objects.new("_cam", cd)
    sc.collection.objects.link(cam)
    a, e = math.radians(azim), math.radians(elev)
    tv = V(target)
    cam.location = tv + V((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e))) * dist
    cam.rotation_euler = (tv - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)
    print("[v2] previa:", path)

def human(loc=(0, 0, 0), height=1.8, color="#ff6a00", facing=0.0):
    """Silhueta humana simples (referencia de escala), em pe sobre loc."""
    s = height / 1.8
    parts = [((0, 0, 1.62), (0.24, 0.22, 0.26)),            # cabeca
             ((0, 0, 1.18), (0.42, 0.24, 0.58)),            # tronco
             ((-0.11, 0, 0.45), (0.17, 0.2, 0.9)), ((0.11, 0, 0.45), (0.17, 0.2, 0.9)),   # pernas
             ((-0.29, 0, 1.12), (0.12, 0.14, 0.62)), ((0.29, 0, 1.12), (0.12, 0.14, 0.62))]  # bracos
    objs = []
    for i, (c, sz) in enumerate(parts):
        o = H.prim("cube", f"_human{i}", loc=(0, 0, 0), size=(1, 1, 1), color=color)
        o.scale = (sz[0] * s, sz[1] * s, sz[2] * s)
        m = Matrix.Rotation(math.radians(facing), 4, 'Z')
        o.location = V(loc) + m @ (V(c) * s)
        o.rotation_euler = (0, 0, math.radians(facing))
        objs.append(o)
    return objs

def place(objs, loc=(0, 0, 0), scale=1.0, rot=(0, 0, 0)):
    for o in objs:
        o.location = loc
        o.scale = (scale, scale, scale)
        o.rotation_euler = [math.radians(a) for a in rot]
