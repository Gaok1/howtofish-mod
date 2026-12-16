"""Armas v2 do Arquipelago Perdido - REVAMP skinado nos ossos das armas originais do jogo.

Uso:
  blender --background --factory-startup --python blender/weapons/weapons_v2.py [-- <id> ...]
Sem argumentos: gera as 6 armas, exporta assets/models/weapon_<id>.htfm e monta as previas
build/previews/weapons_v2.png e build/previews/weapons_v2_ref.png (via weapons_v2_sheet.py no venv).

Como funciona
- Cada arma e modelada num "referencial de projeto": metros, +Y = frente (cano / ponta), +Z = cima, +X = direita.
- Uma matriz M leva o projeto para o ESPACO DA MALHA da arma base do jogo (em coords Blender = (x,-y,z) da malha):
    Knife:       projeto (x,y,z) -> Blender (-x, z, y)   (lamina ao longo de +Z da malha; fio para +Y Blender)
    Pistol:      escala 1/0.03                            (a malha da pistola esta em unidades de 3 cm; cano +Y Blender)
    Shotgun:     projeto (x,y,z) -> Blender (-y, x, z)   (boca do cano em -X da malha)
    Sniperrifle: identidade                               (boca do cano em +Y Blender = -Y da malha)
- Cada peca e posta com W.put(geo, osso, material). No export cada vertice recebe peso 1.0 no osso da peca
  (bw = [indice,0,0,0, 1,0,0,0]; indice na lista "bones" do arquivo, que usa os NOMES de osso do jogo).
- As bindposes da ref valem para os vertices (mesmo espaco); elas vao copiadas no campo "bindposes" do .htfm.
"""
import bpy, bmesh, json, math, os, sys, random, subprocess
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(ROOT, "blender"))
import htflib as H

OUT_MODELS = os.path.join(ROOT, "assets", "models")
PREV = os.path.join(ROOT, "build", "previews")
TMP = os.path.join(PREV, "wv2")
VENV_PY = os.environ.get("HTF_SHEET_PY", "python3")

# ------------------------------------------------------------------ cores (hex -> pixel mais proximo da paleta)
BRASS, GOLD, BRONZE, DBRONZE = '#e8b84a', '#ffe08a', '#b07a3c', '#7a5428'
IRON, STEEL, LSTEEL, DARK, INK = '#3c4c58', '#6c7c88', '#a9bcc8', '#1e262c', '#101214'
WOOD, WOOD_L, WALNUT, DWALNUT = '#a8683c', '#c08850', '#6e4426', '#4a2c1a'
DRIFT1, DRIFT2, DRIFT3 = '#c4b49c', '#a8977e', '#857460'
ROPE1, ROPE2 = '#e6d2a8', '#c2a878'
ICE, ICE2, ICE3, FROST = '#bff0ff', '#8fdcf5', '#5fb8e0', '#eefcff'
GLOW_C, GLOW_B = '#50e5f0', '#50a8f0'
CORAL = ['#b03468', '#e0487c', '#f0607c', '#f07b50', '#ffa070', '#ffc8a8']


# ------------------------------------------------------------------ geometria
class Geo:
    """Malha solta: vertices (Vector), faces (indices) e uma cor por face."""

    def __init__(self, v=None, f=None, c=None):
        self.v, self.f, self.c = v or [], f or [], c or []

    def add(self, o):
        n = len(self.v)
        self.v += [p.copy() for p in o.v]
        self.f += [tuple(i + n for i in fc) for fc in o.f]
        self.c += list(o.c)
        return self

    def copy(self):
        return Geo().add(self)

    def xf(self, m):
        self.v = [m @ p for p in self.v]
        if m.determinant() < 0:
            self.f = [tuple(reversed(fc)) for fc in self.f]
        return self

    def mv(self, x=0.0, y=0.0, z=0.0):
        d = Vector((x, y, z))
        self.v = [p + d for p in self.v]
        return self

    def rot(self, axis, deg, piv=(0, 0, 0)):
        p = Vector(piv)
        return self.xf(Matrix.Translation(p) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-p))

    def sc(self, sx=1.0, sy=1.0, sz=1.0, piv=(0, 0, 0)):
        p = Vector(piv)
        self.v = [Vector((p.x + (q.x - p.x) * sx, p.y + (q.y - p.y) * sy, p.z + (q.z - p.z) * sz)) for q in self.v]
        if sx * sy * sz < 0:
            self.f = [tuple(reversed(fc)) for fc in self.f]
        return self

    def aim(self, d):
        """Gira a peca (modelada ao longo de +Y) para apontar na direcao d."""
        q = Vector((0, 1, 0)).rotation_difference(Vector(d).normalized())
        return self.xf(q.to_matrix().to_4x4())

    def mirrored(self):
        return self.copy().sc(sx=-1.0)

    def both(self):
        """A peca + o espelho em X."""
        return self.copy().add(self.mirrored())

    def jit(self, amt, seed=0):
        r = random.Random(seed)
        self.v = [p + Vector((r.uniform(-amt, amt), r.uniform(-amt, amt), r.uniform(-amt, amt))) for p in self.v]
        return self

    def paint(self, col):
        self.c = [col] * len(self.f)
        return self


def loft(rows, col, cap=True):
    """Liga aneis (listas de pontos com o mesmo tamanho). Anel degenerado (raio 0) vira ponta.
    col: cor ou fn(k, j) -> cor (k = faixa; -1 e len-1 = tampas; j = lado)."""
    g = Geo()
    n = len(rows[0])
    shade = col if callable(col) else (lambda k, j: col)
    idx = []
    for row in rows:
        row = [Vector(p) for p in row]
        if max((p - row[0]).length for p in row) < 1e-7:
            g.v.append(row[0]); idx.append([len(g.v) - 1] * n)
        else:
            s = len(g.v); g.v += row; idx.append(list(range(s, s + n)))
    def face(ids, c):
        out = []
        for i in ids:
            if not out or out[-1] != i:
                out.append(i)
        if len(out) > 1 and out[0] == out[-1]:
            out.pop()
        if len(out) >= 3:
            g.f.append(tuple(out)); g.c.append(c)
    if cap:
        face(list(reversed(idx[0])), shade(-1, 0))
    for k in range(len(rows) - 1):
        for j in range(n):
            a, b = idx[k][j], idx[k][(j + 1) % n]
            a2, b2 = idx[k + 1][j], idx[k + 1][(j + 1) % n]
            face([a, b, b2, a2], shade(k, j))
    if cap:
        face(idx[-1], shade(len(rows) - 1, 0))
    return g


def lathe(prof, segs=8, col=None, sx=1.0, sz=1.0, ph=None, cx=0.0, cz=0.0, cap=True):
    """Peca torneada ao longo de +Y. prof: [(y, raio[, cor da faixa que comeca aqui])]."""
    ph = math.pi / segs if ph is None else ph
    rows = [[(cx + p[1] * math.cos(ph + math.tau * j / segs) * sx, p[0], cz + p[1] * math.sin(ph + math.tau * j / segs) * sz)
             for j in range(segs)] for p in prof]
    cols = [p[2] if len(p) > 2 else None for p in prof]
    def shade(k, j):
        k = min(max(k, 0), len(prof) - 1)
        c = cols[k]
        if c is None:
            c = col(k, j) if callable(col) else col
        while c is None and k > 0:      # ultima entrada sem cor: herda a anterior
            k -= 1
            c = cols[k]
        return c
    return loft(rows, shade, cap)


def sweep(pts, radii, segs=6, col=None, ph=0.0, flat=1.0):
    """Tubo ao longo de um caminho (raio 0 = ponta). col: cor, lista por faixa ou fn(k,j). flat achata 1 eixo."""
    pts = [Vector(p) for p in pts]
    first = (pts[1] - pts[0]).normalized()
    guide = Vector((1, 0, 0)) if abs(first.x) < .85 else Vector((0, 1, 0))
    rows = []
    for i, (p, r) in enumerate(zip(pts, radii)):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(0, i - 1)]).normalized()
        u = (guide - t * guide.dot(t)).normalized()
        v = t.cross(u)
        rows.append([p + r * math.cos(ph + math.tau * j / segs) * u + r * flat * math.sin(ph + math.tau * j / segs) * v for j in range(segs)])
        guide = u
    if isinstance(col, (list, tuple)):
        cl = list(col)
        shade = lambda k, j: cl[min(max(k, 0), len(cl) - 1)]
    else:
        shade = col
    return loft(rows, shade)


def _inset(poly, d):
    n = len(poly)
    area = sum(poly[i][0] * poly[(i + 1) % n][1] - poly[(i + 1) % n][0] * poly[i][1] for i in range(n))
    sgn = 1.0 if area > 0 else -1.0
    out = []
    for i in range(n):
        p0, p1, p2 = Vector(poly[i - 1]), Vector(poly[i]), Vector(poly[(i + 1) % n])
        e1, e2 = (p1 - p0).normalized(), (p2 - p1).normalized()
        n1, n2 = Vector((-e1.y, e1.x)) * sgn, Vector((-e2.y, e2.x)) * sgn
        k = max(1.0 + n1.dot(n2), 0.35)
        out.append(p1 + (n1 + n2) * (d / k))
    return out


def slab(outline, t, bev=None, col=None, x=0.0):
    """Silhueta no plano YZ (outline = [(y,z)]) extrudada em X com espessura t e chanfro bev."""
    bev = t * 0.25 if bev is None else bev
    bev = min(bev, t * 0.49)
    if bev > 0:
        ins = _inset(outline, bev)
        rows = [[(x - t / 2, p[0], p[1]) for p in ins], [(x - t / 2 + bev, p[0], p[1]) for p in outline],
                [(x + t / 2 - bev, p[0], p[1]) for p in outline], [(x + t / 2, p[0], p[1]) for p in ins]]
    else:
        rows = [[(x - t / 2, p[0], p[1]) for p in outline], [(x + t / 2, p[0], p[1]) for p in outline]]
    return loft(rows, col)


def _from_bm(bm, col):
    g = Geo([v.co.copy() for v in bm.verts], [tuple(v.index for v in f.verts) for f in bm.faces])
    g.c = [col] * len(g.f)
    bm.free()
    return g


def box(sx, sy, sz, bev=0.0, col=None):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))
    if bev > 0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bev, segments=1, affect='EDGES', profile=0.5)
    bm.verts.index_update()
    return _from_bm(bm, col)


def ball(r, col, sub=1):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
    bm.verts.index_update()
    return _from_bm(bm, col)


def gem(r, col, segs=6, rings=4):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=r)
    bm.verts.index_update()
    return _from_bm(bm, col)


def disc(r, t, col, segs=8, bev=0.0):
    """Disco fino com eixo em +X (olho, parafuso, medalhao)."""
    prof = [(-t / 2, r - bev), (-t / 2 + bev, r), (t / 2 - bev, r), (t / 2, r - bev)] if bev > 0 else [(-t / 2, r), (t / 2, r)]
    return lathe(prof, segs, col).rot('Z', -90)


def wrap(y0, y1, r, turns, cols=(ROPE1, ROPE2), segs=7, bulge=1.14):
    """Amarracao de corda: torneado em zigue-zague com voltas de cor alternada."""
    prof = []
    for i in range(turns):
        a = y0 + (y1 - y0) * i / turns
        b = y0 + (y1 - y0) * (i + 0.5) / turns
        prof += [(a, r, cols[i % 2]), (b, r * bulge, cols[i % 2])]
    prof.append((y1, r, cols[0]))
    return lathe(prof, segs)


def shard(L, r, col, segs=4, seed=0, tipcol=None):
    """Cristal/estilhaco pontudo ao longo de +Y (base em 0)."""
    rnd = random.Random(seed)
    ph = rnd.uniform(0, 3)
    return lathe([(-0.1 * L, r * 0.55, col), (0.28 * L, r, tipcol or col), (L, 0.0)], segs, ph=ph, sx=rnd.uniform(.8, 1.15), sz=rnd.uniform(.8, 1.15))


def rune(strokes, h, col, t=0.0012, w=0.16):
    """Runa: tracos [(y0,z0,y1,z1)] num quadrado unitario, altura h. Fica no plano YZ, relevo em X."""
    g = Geo()
    for (a, b, c, d) in strokes:
        p0, p1 = Vector((a * h, b * h)), Vector((c * h, d * h))
        e = (p1 - p0).normalized(); nrm = Vector((-e.y, e.x)) * (w * h / 2)
        ext = e * (w * h / 2)
        g.add(slab([p0 - ext - nrm, p1 + ext - nrm, p1 + ext + nrm, p0 - ext + nrm], t, 0, col))
    return g

RUNES = [
    [(-.3, -.5, -.3, .5), (-.3, .5, .3, .15), (.3, .15, -.3, -.1)],          # thurisaz
    [(0, -.5, 0, .5), (0, .5, .35, .2), (0, .1, .35, -.2)],                   # fehu-ish
    [(-.3, -.5, .3, .5), (.3, -.5, -.3, .5)],                                 # gebo
    [(0, -.5, 0, .5), (-.35, .15, 0, .5), (.35, .15, 0, .5)],                 # tiwaz
    [(-.3, -.5, -.3, .5), (.3, -.5, .3, .5), (-.3, .25, .3, -.25)],           # hagalaz
    [(0, -.5, 0, .5), (-.3, -.2, .3, .2)],                                    # nauthiz
]


# ------------------------------------------------------------------ arma (colecao de pecas por osso/material)
class Weapon:
    def __init__(self, wid, base, bones, m, title):
        self.id, self.base, self.bones, self.m, self.title = wid, base, bones, m, title
        self.items = {}     # (osso, material, grupo) -> Geo
        self.markers = {}

    def put(self, geo, bone, mat="default", group=""):
        assert bone in self.bones, bone
        assert len(geo.c) == len(geo.f) and all(geo.c), (bone, "face sem cor")
        self.items.setdefault((bone, mat, group), Geo()).add(geo)
        return geo

    def mark(self, name, p):
        self.markers[name] = Vector(p)


M_KNIFE = Matrix(((-1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
M_PISTOL = Matrix.Scale(1 / 0.03, 4)
M_SHOTGUN = Matrix(((0, -1, 0, 0), (1, 0, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)))
M_SNIPER = Matrix.Identity(4)
KNIFE_B = ["Knife"]
PISTOL_B = ["Gun", "Slide", "Hammer", "Trigger", "Mag"]
SHOTGUN_B = ["Gun", "Barrels", "Latch", "ShellL", "ShellR"]
SNIPER_B = ["Gun", "Bolt", "Mag", "MagRelease", "Trigger"]


def build_objects(w):
    """Cria os objetos Blender (ja no espaco da malha da ref) e os marcadores."""
    H.clear_scene()
    objs = []
    for (bone, mat, group), g in w.items.items():
        g = g.copy().xf(w.m)
        me = bpy.data.meshes.new(f"{bone}_{mat}{group}")
        me.from_pydata([tuple(p) for p in g.v], [], g.f)
        me.update()
        bm = bmesh.new(); bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])   # cada peca e um solido fechado: normais para fora
        bm.to_mesh(me); bm.free()
        o = H.new_obj(me.name, me, mat, "none")
        o["htf_bone"] = bone
        o["htf_group"] = group
        cols = g.c
        H.paint(o, lambda c, n, f: cols[f.index])
        objs.append(o)
    for name, p in w.markers.items():
        H.marker(name, w.m @ p)
    return objs


def export_weapon(w, objs):
    """Grava weapon_<id>.htfm skinado: partes juntadas por material (+grupo), bw rigido por osso."""
    path = os.path.join(OUT_MODELS, f"weapon_{w.id}.htfm")
    data = H.export_model(path, objects=objs, axis="mesh")
    ref = json.load(open(os.path.join(ROOT, "blender", "ref", w.base + ".json"), encoding="utf-8"))
    merged, pieces = {}, {}
    for part, o in zip(data["parts"], objs):
        bi = w.bones.index(o["htf_bone"])
        nv = len(part["v"]) // 3
        key = (part["material"], o["htf_group"])
        name = f"weapon_{w.id}" + ("" if key[0] == "default" else "_" + key[0]) + ("_" + key[1] if key[1] else "")
        m = merged.setdefault(key, {"name": name, "material": key[0], "collider": "none", "v": [], "n": [], "uv": [], "t": [], "bw": []})
        base = len(m["v"]) // 3
        m["v"] += part["v"]; m["n"] += part["n"]; m["uv"] += part["uv"]
        m["t"] += [i + base for i in part["t"]]
        m["bw"] += [bi, 0, 0, 0, 1.0, 0.0, 0.0, 0.0] * nv
        pieces[o["htf_bone"]] = pieces.get(o["htf_bone"], 0) + len(part["t"]) // 3
    data["parts"] = [merged[k] for k in sorted(merged)]
    data["skeleton"] = w.base                       # malha/arma base do jogo (ref blender/ref/<base>.json)
    data["bones"] = w.bones                         # nomes de osso do jogo; bw indexa ESTA lista
    alias = getattr(w, "bind_alias", {})            # osso novo filho de Gun com local identidade usa a bindpose do pai
    data["bindposes"] = {b: ref["bindposes"][ref["bones"].index(alias.get(b, b))] for b in w.bones}   # copia da ref (16 floats, linha a linha)
    data["tris_per_bone"] = pieces
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, separators=(",", ":"))
    tris = sum(len(p["t"]) // 3 for p in data["parts"])
    # validacao
    for p in data["parts"]:
        nv = len(p["v"]) // 3
        assert len(p["bw"]) == 8 * nv and len(p["n"]) == 3 * nv and len(p["uv"]) == 2 * nv
        assert max(p["t"]) < nv
        assert all(0 <= p["bw"][8 * i] < len(w.bones) and p["bw"][8 * i + 4] == 1.0 for i in range(nv))
    print(f"[wv2] weapon_{w.id}: {tris} tris | partes {[p['name'] for p in data['parts']]} | por osso {pieces} | marcadores {list(data['markers'])}")
    limit = {"arpao": 3500, "kar98": 15000}.get(w.id, 2500)      # arpao: o arquivo leva as 4 variantes do seguidor, o cano fechado e o aberto (so um de cada ligado)
    assert tris <= limit, f"{w.id}: {tris} triangulos (> {limit})"
    return tris


def render_views(w, objs):
    """Previas individuais (fundo transparente) no referencial de projeto; a folha final e montada no venv."""
    minv = w.m.inverted()
    for o in objs:
        o.matrix_world = minv
    bpy.context.view_layer.update()
    sc = bpy.context.scene
    mat = H.palette_material()
    pts = []
    for o in objs:
        o.data.materials.clear(); o.data.materials.append(mat)
        pts += [o.matrix_world @ v.co for v in o.data.vertices]
    cen = sum(pts, Vector()) / len(pts)
    mn = Vector([min(p[i] for p in pts) for i in range(3)]); mx = Vector([max(p[i] for p in pts) for i in range(3)])
    cen = (mn + mx) / 2
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'
    sh.show_shadows = False
    sh.show_cavity = True; sh.cavity_type = 'BOTH'
    sh.show_object_outline = False
    sc.display.render_aa = '8'
    sc.render.film_transparent = True
    sc.view_settings.view_transform = 'Standard'
    for tag, azim, elev, size in (("a", -52, 22, (1500, 900)), ("fp", -205, 30, (1100, 900))):
        cd = bpy.data.cameras.new("_cam"); cd.type = 'ORTHO'; cd.clip_end = 100; cd.clip_start = 0.001
        cam = bpy.data.objects.new("_cam", cd); sc.collection.objects.link(cam)
        a, e = math.radians(azim), math.radians(elev)
        d = Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
        cam.location = cen + d * 5
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        bpy.context.view_layer.update()
        inv = cam.matrix_world.inverted()
        cp = [inv @ p for p in pts]
        wdt = max(p.x for p in cp) - min(p.x for p in cp); hgt = max(p.y for p in cp) - min(p.y for p in cp)
        ox = (max(p.x for p in cp) + min(p.x for p in cp)) / 2; oy = (max(p.y for p in cp) + min(p.y for p in cp)) / 2
        cam.location += cam.matrix_world.to_3x3() @ Vector((ox, oy, 0))
        cd.ortho_scale = max(wdt, hgt * size[0] / size[1]) * 1.08
        sc.camera = cam
        sc.render.resolution_x, sc.render.resolution_y = size
        sc.render.filepath = os.path.join(TMP, f"{w.id}_{tag}.png")
        bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(cam, do_unlink=True)


# ================================================================== 1. TRIDENTE DE CORAL (base Knife)
def tridente():
    w = Weapon("tridente", "Knife", KNIFE_B, M_KNIFE, "Tridente de Coral")
    K = "Knife"
    rnd = random.Random(7)
    # haste de madeira de deriva (torta, com nos) - em dois trechos; o punho fica sob a amarracao de corda
    def shaft(y0, y1, n, r0, r1, seed):
        r = random.Random(seed)
        rows = []
        for i in range(n + 1):
            t = i / n
            y = y0 + (y1 - y0) * t
            rad = (r0 + (r1 - r0) * t) * r.uniform(0.9, 1.12)
            ox, oz = (r.uniform(-.0022, .0022), r.uniform(-.0022, .0022)) if 0 < i < n else (0, 0)
            rows.append([(ox + rad * math.cos(.3 + math.tau * j / 7), y, oz + rad * math.sin(.3 + math.tau * j / 7)) for j in range(7)])
        return loft(rows, lambda k, j: [DRIFT1, DRIFT2, DRIFT1, DRIFT3, DRIFT2, DRIFT1, DRIFT2][(k * 3 + j) % 7] if (k + j) % 5 else DRIFT3)
    w.put(shaft(-0.200, -0.110, 3, 0.0135, 0.0145, 1), K)
    w.put(shaft(0.004, 0.345, 8, 0.0145, 0.0125, 2), K)
    # punho: corda enrolada (onde a mao fecha, igual ao cabo da faca: y -0.124..0.012, raio ~0.016)
    w.put(wrap(-0.114, 0.006, 0.0150, 10), K)
    # pomo: no de coral + anel de bronze
    w.put(lathe([(-0.206, 0.0165, BRONZE), (-0.198, 0.0165)], 7), K)
    w.put(lathe([(-0.238, 0.0, CORAL[1]), (-0.232, 0.012, CORAL[1]), (-0.220, 0.019, CORAL[2]), (-0.208, 0.016, CORAL[0]), (-0.204, 0.010)], 6).jit(0.0012, 3), K)
    # guarda: anel de corda grossa + conchinha/estrela pendurada num cordao
    w.put(lathe([(0.004, 0.017, ROPE2), (0.010, 0.0215, ROPE1), (0.018, 0.0215, ROPE2), (0.024, 0.016)], 7), K)
    w.put(sweep([(0, 0.014, -0.019), (0.004, 0.006, -0.034), (0.002, -0.004, -0.050)], [0.0022, 0.0022, 0.0022], 4, ROPE2), K)
    star = [(math.cos(math.tau * i / 10 + .3) * (0.017 if i % 2 == 0 else 0.007), math.sin(math.tau * i / 10 + .3) * (0.017 if i % 2 == 0 else 0.007)) for i in range(10)]
    w.put(slab(star, 0.007, 0.0025, CORAL[4]).rot('Y', 25).mv(0.002, -0.010, -0.062), K)
    w.put(gem(0.0045, FROST, 5, 3).mv(0.002, -0.004, -0.050), K)
    # amarracoes perto da cabeca + pontas soltas da corda
    w.put(wrap(0.262, 0.286, 0.0150, 2, (ROPE2, ROPE1)), K)
    w.put(wrap(0.312, 0.350, 0.0158, 3), K)
    w.put(sweep([(0.010, 0.318, 0.012), (0.022, 0.300, 0.020), (0.026, 0.276, 0.024)], [0.0028, 0.0026, 0.002], 4, ROPE1), K)
    w.put(sweep([(-0.010, 0.330, -0.012), (-0.022, 0.318, -0.024), (-0.024, 0.298, -0.034)], [0.0028, 0.0026, 0.002], 4, ROPE2), K)
    # cabeca de coral: tronco, aro em volta da perola e 3 pontas (abrem no plano da lamina = Z do projeto)
    cc = (0, 0.410, 0)
    w.put(lathe([(0.340, 0.0165, CORAL[0]), (0.352, 0.021, CORAL[0]), (0.372, 0.0235, CORAL[1]), (0.392, 0.019)], 7, sx=0.85).jit(0.001, 5), K)
    ring = [(0, cc[1] + 0.030 * math.sin(math.tau * i / 8), 0.030 * math.cos(math.tau * i / 8)) for i in range(9)]
    w.put(sweep(ring[:-1] + [ring[0]], [0.0115] * 9, 6, lambda k, j: CORAL[1] if (k + j) % 3 else CORAL[2], flat=1.15), K)
    w.put(gem(0.0235, GLOW_C, 8, 5).sc(1.0, 1.0, 1.0).mv(*cc), K, "glow")
    w.put(gem(0.008, FROST, 5, 3).mv(0.019, cc[1] + 0.008, 0.008), K, "glow")
    w.put(gem(0.008, FROST, 5, 3).mv(-0.019, cc[1] + 0.008, 0.008), K, "glow")
    grad = lambda n: [CORAL[min(5, 1 + int(4.2 * i / max(1, n - 1)))] for i in range(n)]
    def prong(pts, radii, seed, segs=6):
        return sweep(pts, radii, segs, grad(len(pts) - 1), ph=.4).jit(0.0009, seed)
    # ponta central
    w.put(prong([(0, 0.436, 0), (0, 0.480, 0.002), (0, 0.535, -0.002), (0, 0.590, 0.001), (0, 0.630, 0), (0, 0.672, 0)],
                [0.0165, 0.0180, 0.0150, 0.0135, 0.0100, 0.0], 11), K)
    for s in (-1, 1):
        # pontas laterais em S
        w.put(prong([(0, 0.412, s * 0.034), (0, 0.428, s * 0.060), (0, 0.458, s * 0.082), (0, 0.505, s * 0.090), (0, 0.555, s * 0.083),
                     (0, 0.598, s * 0.078), (0, 0.636, s * 0.080)],
                    [0.0150, 0.0165, 0.0155, 0.0140, 0.0125, 0.0095, 0.0], 20 + s), K)
        # farpas (viradas para tras) nas pontas
        w.put(sweep([(0, 0.604, s * 0.082), (0, 0.586, s * 0.100), (0, 0.566, s * 0.108)], [0.0085, 0.006, 0.0], 5, [CORAL[4], CORAL[5]]), K)
        w.put(sweep([(0, 0.632, s * 0.004), (0, 0.612, s * 0.022), (0, 0.594, s * 0.029)], [0.0085, 0.006, 0.0], 5, [CORAL[4], CORAL[5]]), K)
        # galhinhos de coral
        w.put(sweep([(0, 0.470, s * 0.090), (0.004, 0.476, s * 0.108), (0.002, 0.490, s * 0.118)], [0.0085, 0.0075, 0.0045], 5, [CORAL[2], CORAL[3]]), K)
        w.put(sweep([(0, 0.440, s * 0.072), (-0.006, 0.430, s * 0.090), (-0.004, 0.432, s * 0.102)], [0.008, 0.007, 0.004], 5, [CORAL[1], CORAL[2]]), K)
        w.put(sweep([(s * 0.004, 0.500, 0), (s * 0.020, 0.512, s * 0.006), (s * 0.027, 0.528, s * 0.004)], [0.008, 0.007, 0.004], 5, [CORAL[2], CORAL[3]]), K)
        w.put(sweep([(0, 0.535, s * 0.080), (s * 0.014, 0.545, s * 0.074), (s * 0.019, 0.560, s * 0.074)], [0.007, 0.006, 0.0035], 5, [CORAL[3], CORAL[4]]), K)
    w.mark("muzzle", (0, 0.672, 0))
    w.mark("grip", (0, -0.055, 0))
    return w


# ================================================================== 2. PEIXE-ESPADA CONGELADO (base Knife)
def espada_peixe():
    w = Weapon("espada_peixe", "Knife", KNIFE_B, M_KNIFE, "Peixe-Espada Congelado")
    K = "Knife"
    NAVY, BLUE, SILVER, BELLY = '#1f4468', '#2f6a9c', '#a4c0d4', '#e4f0f6'
    # nadadeira caudal (pomo) em V, virada para tras
    tail = [(-0.108, 0.011), (-0.140, 0.030), (-0.188, 0.064), (-0.172, 0.030), (-0.152, 0.0), (-0.172, -0.030), (-0.188, -0.064), (-0.140, -0.030), (-0.108, -0.011)]
    w.put(slab(tail, 0.012, 0.004, NAVY), K)
    # cabo: pedunculo do rabo enrolado em corda (punho da faca: y -0.124..0.012)
    w.put(wrap(-0.116, 0.004, 0.0150, 9, ('#d8b890', '#b08860')), K)
    w.put(sweep([(0.012, -0.108, -0.010), (0.020, -0.122, -0.022), (0.018, -0.140, -0.030)], [0.0026, 0.0024, 0.002], 4, '#d8b890'), K)
    # guarda: colar de gelo com estilhacos
    w.put(lathe([(0.002, 0.020, ICE2), (0.008, 0.029, ICE), (0.020, 0.031, ICE2), (0.030, 0.021)], 6, sx=0.85, sz=1.25).jit(0.0015, 2), K)
    for i, (dz, dy, L, r) in enumerate([(1, .15, .050, .012), (-1, .1, .046, .012), (1, -.5, .030, .009), (-1, -.55, .032, .009)]):
        w.put(shard(L, r, ICE, 4, i, FROST).aim((0.15 * (-1) ** i, dy, dz)).mv(0, 0.016, dz * 0.022), K)
    # corpo do peixe (cabeca para a frente; o bico e a lamina)
    secs = [(0.022, 0.000, 0.0125, 0.0165), (0.060, 0.002, 0.0200, 0.0330), (0.115, 0.004, 0.0265, 0.0500), (0.185, 0.005, 0.0280, 0.0550),
            (0.250, 0.005, 0.0250, 0.0480), (0.300, 0.004, 0.0200, 0.0350), (0.336, 0.004, 0.0120, 0.0180)]
    n = 8
    rows = [[(rx * math.cos(math.tau * j / n), y, cz + rz * math.sin(math.tau * j / n)) for j in range(n)] for y, cz, rx, rz in secs]
    side_cols = [BLUE, NAVY, NAVY, BLUE, SILVER, BELLY, BELLY, SILVER]   # j=0 flanco alto ... 1,2 dorso ... 5,6 barriga
    w.put(loft(rows, lambda k, j: side_cols[j]), K)
    # bico-espada (lamina) e mandibula
    bill = [(0.326, 0.006, 0.0090, 0.0150), (0.400, 0.006, 0.0068, 0.0125), (0.500, 0.004, 0.0050, 0.0095), (0.575, 0.002, 0.0034, 0.0060), (0.615, 0.001, 0, 0)]
    rows = [[(rx * math.cos(math.tau * j / 4), y, cz + rz * math.sin(math.tau * j / 4)) for j in range(4)] for y, cz, rx, rz in bill]
    w.put(loft(rows, lambda k, j: ['#c4d8e4', '#8fb0c8', '#8fb0c8', '#c4d8e4'][j] if k % 2 == 0 else ['#b4cad8', '#7ea2bc', '#7ea2bc', '#b4cad8'][j]), K)
    w.put(sweep([(0, 0.322, -0.008), (0, 0.352, -0.008), (0, 0.384, -0.004)], [0.009, 0.006, 0.0], 5, SILVER), K)
    # nadadeiras
    w.put(slab([(0.165, 0.052), (0.205, 0.080), (0.288, 0.128), (0.274, 0.082), (0.300, 0.036), (0.235, 0.050)], 0.009, 0.003, NAVY), K)
    w.put(slab([(0.060, 0.030), (0.052, 0.052), (0.092, 0.042), (0.100, 0.036)], 0.007, 0.002, NAVY), K)
    w.put(slab([(0.095, -0.040), (0.070, -0.070), (0.115, -0.058), (0.140, -0.046)], 0.007, 0.002, BLUE), K)
    for s in (-1, 1):
        fin = slab([(0, 0), (-0.062, -0.012), (-0.050, 0.004), (-0.010, 0.014)], 0.006, 0.002, NAVY)
        w.put(fin.rot('Z', s * -28).rot('Y', s * 20).mv(s * 0.0235, 0.262, -0.018), K)
        # olhao de brinquedo + branquia
        w.put(disc(0.0125, 0.006, '#fff4c8', 8, 0.0015).mv(s * 0.0185, 0.298, 0.012), K)
        w.put(disc(0.0070, 0.004, INK, 6).mv(s * 0.0215, 0.300, 0.012), K)
        w.put(gem(0.0028, '#ffffff', 4, 3).mv(s * 0.0240, 0.303, 0.0155), K)
        w.put(slab([(0.268, 0.024), (0.262, 0.000), (0.268, -0.024), (0.272, -0.024), (0.267, 0.000), (0.272, 0.024)], 0.004, 0, NAVY).rot('Y', s * 0).mv(s * 0.0245, 0, 0.004), K)
        # escamas de gelo que brilham (losangos nos flancos)
        for i, (y, z) in enumerate([(0.085, 0.014), (0.118, -0.006), (0.118, 0.030), (0.152, 0.012), (0.185, -0.008), (0.186, 0.032), (0.220, 0.012)]):
            # x da superficie do corpo nesse ponto
            for a, b in zip(secs, secs[1:]):
                if a[0] <= y <= b[0]:
                    t = (y - a[0]) / (b[0] - a[0])
                    rx, rz, cz = a[2] + (b[2] - a[2]) * t, a[3] + (b[3] - a[3]) * t, a[1] + (b[1] - a[1]) * t
            xs = rx * math.sqrt(max(0.05, 1 - ((z - cz) / rz) ** 2))
            d = 0.0135 if i % 2 == 0 else 0.0115
            sc_ = slab([(-d, 0), (0, d * .72), (d, 0), (0, -d * .72)], 0.0036, 0.0015, GLOW_C if i % 3 else GLOW_B)
            w.put(sc_.mv(s * (xs - 0.0002), y, z), K, "glow")
    # crosta de gelo e pingentes (gelo opaco) + alguns cristais brilhantes
    for i, (y, z, dy, dz, L, r) in enumerate([(0.105, -0.043, -.2, -1, .034, .010), (0.150, -0.049, -.1, -1, .046, .012), (0.196, -0.049, 0, -1, .036, .010),
                                               (0.236, -0.042, .15, -1, .026, .008), (0.130, 0.052, -.4, 1, .030, .010), (0.040, 0.020, -.6, 1, .026, .008)]):
        w.put(shard(L, r, ICE, 4, 10 + i, FROST).aim((0, dy, dz)).mv(0, y, z), K)
    for i, (y, z, dy, dz, L, r) in enumerate([(0.172, -0.052, -.1, -1, .028, .007), (0.340, 0.018, .5, 1, .030, .008), (0.345, -0.006, .6, -1, .024, .007)]):
        w.put(shard(L, r, GLOW_C, 4, 30 + i).aim((0, dy, dz)).mv(0, y, z), K, "glow")
    w.put(lathe([(0.318, 0.019, ICE2), (0.330, 0.0215, ICE), (0.346, 0.016)], 6, sx=0.8, sz=1.1, cz=0.004).jit(0.001, 4), K)
    w.mark("muzzle", (0, 0.615, 0.001))
    w.mark("grip", (0, -0.055, 0))
    return w


# ================================================================== 3. ARPAO BALEEIRO (base Sniperrifle)
def arpao():
    w = Weapon("arpao", "Sniperrifle", SNIPER_B, M_SNIPER, "Arpao Baleeiro")
    G = "Gun"
    ZB = 0.013                                   # eixo do cano (igual ao do rifle)
    # coronha de madeira com punho de pistola (punho no lugar do punho do rifle: y -0.265..-0.16, z -0.04..-0.133)
    stock = [(-0.447, 0.034), (-0.447, -0.080), (-0.428, -0.090), (-0.330, -0.052), (-0.268, -0.050), (-0.262, -0.070),
             (-0.275, -0.126), (-0.266, -0.137), (-0.212, -0.137), (-0.203, -0.126), (-0.170, -0.046), (-0.150, -0.034),
             (0.020, -0.034), (0.020, -0.012), (-0.200, -0.006), (-0.250, 0.016), (-0.325, 0.040), (-0.420, 0.040)]
    w.put(slab(stock, 0.040, 0.008, WOOD), G)
    # soleira de latao + bochecha de madeira clara + cauda de baleia de latao embutida (dos dois lados)
    w.put(slab([(-0.455, 0.036), (-0.455, -0.082), (-0.440, -0.090), (-0.440, 0.041)], 0.043, 0.006, BRASS), G)
    w.put(slab([(-0.420, 0.040), (-0.330, 0.040), (-0.300, 0.030), (-0.300, 0.022), (-0.420, 0.022)], 0.044, 0.008, WOOD_L), G)
    fluke = [(-0.345, -0.030), (-0.362, -0.004), (-0.392, 0.012), (-0.380, -0.004), (-0.3665, -0.012), (-0.388, -0.024),
             (-0.412, -0.022), (-0.398, -0.038), (-0.372, -0.040), (-0.352, -0.038)]
    w.put(slab(fluke, 0.003, 0.001, BRASS).mv(0.0203).both(), G)
    # punho: faixas de corda + pomo de latao
    w.put(slab([(-0.277, -0.124), (-0.270, -0.140), (-0.208, -0.140), (-0.201, -0.124)], 0.042, 0.006, BRASS), G)
    # caixa da culatra (ferro) com calha aberta em cima para o ferrolho; anel frontal de latao
    w.put(lathe([(-0.196, 0.016, IRON), (-0.190, 0.021, IRON), (-0.030, 0.021, IRON), (-0.030, 0.026, BRASS), (-0.022, 0.028, BRASS),
                 (0.050, 0.028, IRON), (0.058, 0.024, BRASS), (0.066, 0.022)], 8, cz=ZB - 0.010, sz=0.95), G)
    w.put(box(0.050, 0.150, 0.006, 0.002, BRASS).mv(0, -0.085, -0.020), G)        # chapa lateral de latao
    # massa de mira traseira
    w.put(slab([(-0.012, 0.030), (-0.012, 0.044), (-0.006, 0.044), (0.002, 0.030)], 0.016, 0.003, BRASS), G)
    # fuste de madeira sob o cano (apoio da mao esquerda: y 0.03..0.25) com ponteira de latao
    fore = [(0.020, -0.012), (0.020, -0.050), (0.060, -0.058), (0.200, -0.054), (0.262, -0.040), (0.276, -0.022), (0.276, 0.004), (0.060, 0.004)]
    w.put(slab(fore, 0.046, 0.010, WOOD), G)
    w.put(slab([(0.262, -0.044), (0.290, -0.022), (0.290, 0.006), (0.268, 0.006), (0.268, -0.020), (0.254, -0.036)], 0.048, 0.008, BRASS), G)
    for y in (0.090, 0.150, 0.210):             # ranhuras de pega
        w.put(box(0.048, 0.008, 0.030, 0.002, WALNUT).mv(0, y, -0.030), G)
    # cano de latao com aros de ferro e boca alargada
    w.put(lathe([(0.060, 0.0200, BRASS), (0.110, 0.0185, IRON), (0.122, 0.0205, IRON), (0.134, 0.0185, BRASS), (0.300, 0.0165, IRON),
                 (0.312, 0.0190, IRON), (0.324, 0.0165, BRASS), (0.470, 0.0150, IRON), (0.482, 0.0175, IRON), (0.494, 0.0150, BRASS),
                 (0.575, 0.0150, BRASS), (0.590, 0.0200, GOLD), (0.606, 0.0220, GOLD), (0.612, 0.0200, BRASS), (0.612, 0.0125, DARK),
                 (0.560, 0.0125, DARK)], 10, cz=ZB), G)
    w.put(slab([(0.560, 0.027), (0.566, 0.040), (0.578, 0.040), (0.588, 0.029)], 0.006, 0.0015, IRON), G)       # massa de mira
    # olhal da corda sob a boca + linha que desce para o carretel
    w.put(sweep([(0, 0.545, -0.001), (0, 0.540, -0.016), (0, 0.552, -0.022), (0, 0.564, -0.016), (0, 0.560, -0.001)], [0.003] * 5, 4, IRON), G)
    # guarda-mato de latao
    w.put(sweep([(0, -0.168, -0.046), (0, -0.160, -0.064), (0, -0.140, -0.072), (0, -0.116, -0.068), (0, -0.106, -0.036)],
                [0.0032] * 5, 4, BRASS, ph=math.pi / 4, flat=1.0).sc(sx=2.4), G)
    # gatilho (osso Trigger; pivo do jogo em y -0.137, z -0.035)
    w.put(slab([(-0.1405, -0.036), (-0.1335, -0.036), (-0.1345, -0.048), (-0.1300, -0.057), (-0.1330, -0.059), (-0.1400, -0.050)], 0.006, 0.0015, GOLD), "Trigger")
    # ferrolho (osso Bolt): cilindro de aco na calha + alavanca com bola de latao para a direita
    w.put(lathe([(-0.200, 0.0085, LSTEEL), (-0.194, 0.0115, STEEL), (-0.184, 0.0115, LSTEEL), (-0.178, 0.0100, LSTEEL), (-0.034, 0.0100, STEEL), (-0.030, 0.0085)],
                8, cz=ZB + 0.004), "Bolt")
    w.put(sweep([(0.006, -0.166, ZB + 0.006), (0.030, -0.166, ZB + 0.000), (0.050, -0.170, ZB - 0.012)], [0.0052, 0.0048, 0.0045], 5, STEEL), "Bolt")
    w.put(ball(0.0115, GOLD).mv(0.055, -0.171, ZB - 0.016), "Bolt")
    # trava do carretel (osso MagRelease): alavanquinha atras do carretel
    w.put(slab([(-0.106, -0.034), (-0.098, -0.034), (-0.094, -0.060), (-0.100, -0.082), (-0.108, -0.080), (-0.103, -0.060)], 0.012, 0.003, STEEL), "MagRelease")
    w.put(disc(0.006, 0.016, BRASS, 6).mv(0, -0.102, -0.040), "MagRelease")
    # garfo que segura o carretel (Gun)
    for s in (-1, 1):
        w.put(slab([(-0.058, -0.034), (-0.026, -0.034), (-0.030, -0.066), (-0.042, -0.078), (-0.054, -0.066)], 0.005, 0.0015, IRON).mv(s * 0.0275), G)
    # carretel de corda (osso Mag, no lugar do pente: y -0.093..0.008, z -0.115..-0.02) com manivela
    cy, cz = -0.042, -0.070
    drum = lathe([(-0.022, 0.030, BRASS), (-0.022, 0.043, BRASS), (-0.017, 0.043, BRASS), (-0.017, 0.031, ROPE1), (-0.0085, 0.0345, ROPE2), (0.0, 0.031, ROPE1),
                  (0.0085, 0.0345, ROPE2), (0.017, 0.031, BRASS), (0.017, 0.043, BRASS), (0.022, 0.043, BRASS), (0.022, 0.030, BRASS)], 10)
    w.put(drum.rot('Z', -90).mv(0, cy, cz), "Mag")
    for s in (-1, 1):
        w.put(disc(0.012, 0.004, IRON, 6).mv(s * 0.024, cy, cz), "Mag")
        for a in range(4):                       # furos decorativos do flange
            w.put(disc(0.006, 0.002, DBRONZE, 5).mv(s * 0.0225, cy + 0.027 * math.cos(a * math.pi / 2 + .6), cz + 0.027 * math.sin(a * math.pi / 2 + .6)), "Mag")
    w.put(sweep([(-0.024, cy, cz), (-0.034, cy, cz), (-0.034, cy - 0.020, cz - 0.016), (-0.046, cy - 0.020, cz - 0.016)], [0.003, 0.003, 0.003, 0.003], 4, IRON), "Mag")
    w.put(lathe([(-0.010, 0.0055, WOOD_L), (0.010, 0.0055)], 6).rot('Z', -90).mv(-0.050, cy - 0.020, cz - 0.016), "Mag")
    # ponta solta da corda saindo do carretel
    w.put(sweep([(0.004, cy + 0.026, cz + 0.020), (0.006, cy + 0.050, cz + 0.022), (0.004, cy + 0.066, cz + 0.014)], [0.003, 0.003, 0.0026], 4, ROPE1), "Mag")
    # ARPAO (osso Mag, parte separada "harpoon"): haste de aco saindo da boca + cabeca farpada + argola e corda
    HP = "harpoon"
    w.put(lathe([(0.500, 0.0060, STEEL), (0.752, 0.0060, LSTEEL), (0.760, 0.0085, LSTEEL), (0.772, 0.0070)], 6, cz=ZB), "Mag", group=HP)
    head = [(0.764, 0.000), (0.776, 0.012), (0.752, 0.030), (0.800, 0.018), (0.872, 0.000), (0.800, -0.018), (0.752, -0.030), (0.776, -0.012)]
    w.put(slab(head, 0.008, 0.0035, LSTEEL).mv(z=ZB), "Mag", group=HP)
    w.put(slab([(0.770, 0.000), (0.790, 0.013), (0.850, 0.000), (0.790, -0.013)], 0.008, 0.0035, STEEL).mv(z=0).rot('Y', 90).mv(z=ZB), "Mag", group=HP)
    w.put(lathe([(0.640, 0.0095, BRASS), (0.650, 0.0095)], 6, cz=ZB), "Mag", group=HP)
    w.put(sweep([(0, 0.645, ZB - 0.008), (0.003, 0.630, ZB - 0.030), (0, 0.600, ZB - 0.040), (-0.002, 0.572, ZB - 0.034), (0, 0.553, ZB - 0.030)],
                [0.003, 0.003, 0.003, 0.003, 0.0028], 4, ROPE1), "Mag", group=HP)
    w.mark("muzzle", (0, 0.612, ZB))
    w.mark("grip", (0, -0.215, -0.085))
    w.mark("left_hand", (0, 0.140, -0.050))
    return w


# ================================================================== base de cano basculante (Shotgun)
def break_action(w, wood, wood_cap, metal, metal2, trim):
    """Pecas comuns da escopeta e do canhao no osso Gun: bascula, coronha/punho, guarda-mato, gatilhos, pino."""
    G = "Gun"
    # coronha curta / punho (mesmo lugar do punho da escopeta do jogo)
    grip = [(-0.020, 0.004), (-0.060, -0.011), (-0.120, -0.043), (-0.170, -0.071), (-0.179, -0.083), (-0.152, -0.101),
            (-0.140, -0.098), (-0.104, -0.078), (-0.074, -0.064), (-0.024, -0.058)]
    w.put(slab(grip, 0.038, 0.009, wood), G)
    w.put(slab([(-0.160, -0.064), (-0.172, -0.070), (-0.184, -0.084), (-0.153, -0.105), (-0.141, -0.100), (-0.146, -0.090)], 0.042, 0.008, wood_cap), G)
    # bascula (caixa do mecanismo): bloco traseiro + mesa sob os canos
    rec = [(-0.030, 0.004), (-0.022, 0.012), (0.0105, 0.012), (0.0105, -0.0262), (0.084, -0.0262), (0.092, -0.034), (0.092, -0.050), (0.084, -0.058), (-0.030, -0.058)]
    w.put(slab(rec, 0.072, 0.007, metal), G)
    w.put(slab([(-0.032, -0.020), (-0.032, -0.060), (-0.018, -0.060), (-0.018, 0.000), (-0.024, 0.006)], 0.050, 0.006, trim), G)   # cinta entre madeira e metal
    # pino da dobradica (pivo do osso Barrels: y 0.072, z -0.041)
    w.put(disc(0.0075, 0.078, trim, 8, 0.002).mv(0, 0.072, -0.041), G)
    # guarda-mato e dois gatilhos
    w.put(sweep([(0, -0.020, -0.057), (0, -0.019, -0.080), (0, -0.032, -0.095), (0, -0.055, -0.098), (0, -0.069, -0.088), (0, -0.073, -0.066)],
                [0.0026] * 6, 4, trim, ph=math.pi / 4).sc(sx=2.6), G)
    for x, y in ((-0.005, -0.040), (0.005, -0.051)):
        w.put(slab([(y - 0.003, -0.058), (y + 0.003, -0.058), (y + 0.002, -0.072), (y + 0.006, -0.082), (y + 0.003, -0.084), (y - 0.003, -0.074)], 0.004, 0.001, metal2).mv(x), G)


def latch_lever(w, col, tabgeo, tabmat="default"):
    """Trava (osso Latch): disco no pivo (y 0.005, z 0.010) + alavanca para tras acompanhando o dorso do punho."""
    L = "Latch"
    w.put(lathe([(0.0, 0.0085, col), (0.004, 0.0085, col), (0.006, 0.006)], 8).aim((0, 0, 1)).mv(0, 0.002, 0.0105), L)
    w.put(slab([(0.008, 0.0115), (0.008, 0.0165), (-0.022, 0.0150), (-0.058, 0.0010), (-0.070, -0.0060), (-0.073, -0.0110), (-0.066, -0.0120), (-0.050, -0.0050), (-0.022, 0.0100)],
               0.010, 0.003, col), L)
    w.put(tabgeo.mv(0, -0.066, -0.004), L, tabmat)


# ================================================================== 4. ESCOPETA GLACIAL (base Shotgun)
def escopeta_glacial():
    w = Weapon("escopeta_glacial", "Shotgun", SHOTGUN_B, M_SHOTGUN, "Escopeta Glacial")
    G, B = "Gun", "Barrels"
    FSTEEL, FSTEEL2 = '#4a6478', '#6e8ca0'
    break_action(w, DWALNUT, FSTEEL2, FSTEEL, LSTEEL, LSTEEL)
    # runas que brilham: na lateral da bascula e na coronha
    for s in (-1, 1):
        for i, y in enumerate((-0.012, 0.012, 0.036, 0.060)):
            r = rune(RUNES[(i + (0 if s > 0 else 2)) % 6], 0.017, GLOW_C).mv(s * 0.0362, y, -0.042)
            w.put(r, G, "glow")
        for i, (y, z) in enumerate(((-0.062, -0.034), (-0.084, -0.046), (-0.106, -0.058), (-0.128, -0.070))):
            r = rune(RUNES[(i + 3 + (0 if s > 0 else 1)) % 6], 0.014, GLOW_B).rot('X', -29).mv(s * 0.0192, y, z)
            w.put(r, G, "glow")
        # cristal de gelo no pomo
        w.put(shard(0.022, 0.007, ICE, 4, 3 + s, FROST).aim((s * .5, -1, -.3)).mv(s * 0.012, -0.172, -0.090), G)
    # CANOS (osso Barrels): dois tubos, nervura, telha de madeira, gelo
    ZC, XC = -0.0085, 0.0180
    for s in (-1, 1):
        tube = lathe([(0.011, 0.0145, DARK), (0.011, 0.0172, FSTEEL), (0.020, 0.0172, FSTEEL2), (0.026, 0.0165, FSTEEL), (0.150, 0.0165, FSTEEL2),
                      (0.156, 0.0165, FSTEEL), (0.262, 0.0165, LSTEEL), (0.266, 0.0180, LSTEEL), (0.283, 0.0180, LSTEEL), (0.286, 0.0165, FROST),
                      (0.286, 0.0130, FROST), (0.270, 0.0130)], 8, cx=s * XC, cz=ZC)
        tube.c[0] = DARK       # fundo da camara (culatra aberta)
        w.put(tube, B)
        # brilho ciano dentro das bocas
        w.put(lathe([(0.268, 0.0128, GLOW_C), (0.2775, 0.0128, GLOW_C), (0.2775, 0.006)], 8, cx=s * XC, cz=ZC), B, "glow")
    w.put(slab([(0.012, 0.004), (0.012, 0.0105), (0.270, 0.0105), (0.280, 0.004)], 0.010, 0.002, FSTEEL), B)       # nervura
    w.put(slab([(0.274, 0.008), (0.276, 0.016), (0.282, 0.016), (0.284, 0.008)], 0.005, 0.001, GOLD), B)          # massa de mira
    w.put(slab([(0.012, -0.0262), (0.012, -0.020), (0.092, -0.020), (0.092, -0.0262)], 0.030, 0.0, FSTEEL), B)     # ressalto entre os canos
    fore = [(0.094, -0.024), (0.094, -0.050), (0.104, -0.058), (0.230, -0.054), (0.262, -0.042), (0.268, -0.024)]
    w.put(slab(fore, 0.062, 0.010, DWALNUT), B)
    w.put(slab([(0.255, -0.046), (0.272, -0.038), (0.274, -0.022), (0.262, -0.022), (0.262, -0.036), (0.250, -0.042)], 0.064, 0.008, FSTEEL2), B)
    for s in (-1, 1):
        for i, y in enumerate((0.130, 0.166, 0.202)):
            w.put(rune(RUNES[(i + 1 + (0 if s > 0 else 3)) % 6], 0.015, GLOW_C).mv(s * 0.0312, y, -0.039), B, "glow")
    # crosta de gelo abracando os canos (2 aneis irregulares) + estilhacos e pingentes
    def crust(y0, y1, seed):
        return lathe([(y0, 0.0185, ICE2), (y0 + 0.006, 0.0225, ICE), (y1 - 0.006, 0.0235, ICE2), (y1, 0.0185)], 7, sx=1.82, cz=ZC + 0.001).jit(0.0022, seed)
    w.put(crust(0.176, 0.212, 1), B)
    w.put(crust(0.236, 0.262, 2), B)
    spikes = [(0.184, 0.018, .3, -.2, 1, .036, .010), (0.200, -0.020, -.4, .1, 1, .028, .009), (0.250, -0.006, .1, .3, 1, .034, .010),
              (0.190, 0.030, 1, -.1, .3, .026, .008), (0.246, -0.032, -1, .2, .2, .028, .008), (0.196, -0.030, -1, -.2, .5, .022, .007),
              (0.252, 0.030, 1, .3, .4, .024, .008)]
    for i, (y, x, dx, dy, dz, L, r) in enumerate(spikes):
        w.put(shard(L, r, ICE, 4, 40 + i, FROST).aim((dx, dy, dz)).mv(x, y, ZC + (0.016 if dz > .6 else 0.004)), B)
    for i, (y, x, L) in enumerate(((0.240, 0.026, .034), (0.252, -0.012, .046), (0.262, 0.008, .030), (0.186, -0.024, .030))):   # pingentes
        w.put(shard(L, 0.007, ICE2, 4, 60 + i, FROST).aim((0, .05, -1)).mv(x, y, ZC - 0.018), B)
    for i, (y, x, dx, dz, L) in enumerate(((0.206, 0.004, .1, 1, .030), (0.242, 0.022, .5, 1, .026), (0.180, -0.012, -.3, 1, .022))):
        w.put(shard(L, 0.0075, GLOW_C, 4, 70 + i).aim((dx, -.15, dz)).mv(x, y, ZC + 0.017), B, "glow")
    # trava (Latch) com cristalzinho brilhante de apoio do polegar
    latch_lever(w, LSTEEL, gem(0.0075, GLOW_C, 6, 4).sc(1.0, 1.2, 0.8), "glow")
    # cartuchos de gelo (ShellL = esquerda = x negativo; ShellR = direita)
    for bone, s in (("ShellL", -1), ("ShellR", 1)):
        w.put(lathe([(0.0080, 0.0150, BRASS), (0.0125, 0.0150, BRASS), (0.0125, 0.0128, GOLD), (0.0300, 0.0128, FROST)], 8, cx=s * XC, cz=ZC), bone)
        w.put(lathe([(0.0300, 0.0128, GLOW_C), (0.0800, 0.0128, GLOW_B), (0.0900, 0.0100, GLOW_C), (0.0980, 0.0040)], 6, cx=s * XC, cz=ZC), bone, "glow")
        w.put(disc(0.0060, 0.0016, DBRONZE, 6).rot('Z', 90).mv(s * XC, 0.0078, ZC), bone)       # espoleta
    w.mark("muzzle", (0, 0.286, ZC))
    w.mark("grip", (0, -0.100, -0.058))
    w.mark("left_hand", (0, 0.170, -0.045))
    return w


# ================================================================== 6. CANHAO DE MAO (base Shotgun)
def canhao_mao():
    w = Weapon("canhao_mao", "Shotgun", SHOTGUN_B, M_SHOTGUN, "Canhao de Mao")
    G, B = "Gun", "Barrels"
    CB, CB2, CB3 = '#b8843c', '#946428', '#d8a850'      # bronze do canhao
    break_action(w, WOOD, BRASS, IRON, BRASS, BRASS)
    ZC = -0.0050
    # escudo da culatra (Gun): disco de ferro atras do cano com rebites
    w.put(lathe([(-0.012, 0.030, IRON), (-0.006, 0.0375, IRON), (0.0100, 0.0375, DARK)], 10, cz=ZC), G)
    for a in range(5):
        an = math.pi * (0.1 + 0.2 * a)
        w.put(gem(0.0035, BRASS, 5, 3).mv(0.032 * math.cos(an), -0.009, ZC + 0.032 * math.sin(an)), G)
    # tachas de latao e faixa de corda no punho
    for s in (-1, 1):
        for y, z in ((-0.050, -0.030), (-0.130, -0.074)):
            w.put(disc(0.0045, 0.003, BRASS, 6).mv(s * 0.0195, y, z), G)
    # CANO (osso Barrels): canhao de bronze com aros, boca larga
    can = lathe([(0.0110, 0.0320, DARK), (0.0110, 0.0372, CB3), (0.0210, 0.0372, CB), (0.0240, 0.0338, CB), (0.0860, 0.0328, CB3), (0.0890, 0.0362, CB3),
                 (0.0990, 0.0362, CB), (0.1020, 0.0318, CB), (0.1700, 0.0296, CB3), (0.1730, 0.0326, CB3), (0.1810, 0.0326, CB), (0.1840, 0.0288, CB2),
                 (0.2420, 0.0272, CB), (0.2640, 0.0300, CB), (0.2860, 0.0385, CB3), (0.2960, 0.0400, CB3), (0.3020, 0.0370, CB2), (0.3020, 0.0270, DARK),
                 (0.2300, 0.0240, INK)], 12, cz=ZC)
    can.c[0] = DARK
    w.put(can, B)
    for s in (-1, 1):                              # munhoes (pinos laterais) + golfinhos (alcas) em cima
        w.put(disc(0.0085, 0.014, CB2, 8, 0.002).mv(s * 0.036, 0.135, ZC), B)
    w.put(sweep([(0, 0.112, ZC + 0.030), (0, 0.118, ZC + 0.046), (0, 0.140, ZC + 0.050), (0, 0.160, ZC + 0.046), (0, 0.164, ZC + 0.029)], [0.0045] * 5, 5, CB3).sc(sx=1.5), B)
    w.put(slab([(0.288, 0.0340), (0.290, 0.0420), (0.297, 0.0420), (0.299, 0.0340)], 0.005, 0.001, CB3).mv(z=ZC), B)
    # pavio aceso no ouvido do canhao (corda + brasa glow + faiscas)
    w.put(lathe([(0.0, 0.006, IRON), (0.004, 0.006, IRON), (0.004, 0.003)], 6).aim((0, 0, 1)).mv(0, 0.052, ZC + 0.0325), B)
    w.put(sweep([(0, 0.052, ZC + 0.034), (0.002, 0.054, ZC + 0.048), (0.008, 0.046, ZC + 0.058), (0.012, 0.034, ZC + 0.062)], [0.0026, 0.0026, 0.0026, 0.0024], 4, ROPE2), B)
    w.put(ball(0.0058, '#ff9a30').mv(0.013, 0.031, ZC + 0.0625), B, "glow")
    for i, (dx, dy, dz) in enumerate(((.4, -1, .6), (-.6, -.5, 1), (.9, .1, .7))):
        w.put(shard(0.010, 0.0022, '#ffe060', 3, 80 + i).aim((dx, dy, dz)).mv(0.013 + dx * .007, 0.031 + dy * .007, ZC + 0.0625 + dz * .007), B, "glow")
    w.put(slab([(0.012, -0.0262), (0.012, -0.020), (0.092, -0.020), (0.092, -0.0262)], 0.030, 0.0, IRON), B)
    # berco de madeira sob o cano (apoio da mao esquerda) com cintas de ferro
    bed = [(0.094, -0.022), (0.094, -0.052), (0.104, -0.060), (0.236, -0.056), (0.262, -0.044), (0.266, -0.022)]
    w.put(slab(bed, 0.064, 0.010, WOOD), B)
    for y in (0.118, 0.228):
        w.put(lathe([(y, 0.0345, IRON), (y + 0.010, 0.0345)], 12, cz=ZC, sz=1.0), B)
        w.put(slab([(y, -0.062), (y, -0.020), (y + 0.010, -0.020), (y + 0.010, -0.062)], 0.067, 0.002, IRON), B)
    # trava (Latch): alavanca de ferro com argola de latao
    latch_lever(w, STEEL, lathe([(-0.003, 0.008, BRASS), (0.003, 0.008, BRASS), (0.003, 0.004)], 8).rot('Z', -90))
    # ShellL = bala de canhao preta (+ bucha de pano); ShellR = saquinho de polvora com pavio aceso
    w.put(gem(0.0138, DARK, 8, 5).mv(-0.0181, 0.024, ZC - 0.0036), "ShellL")
    w.put(gem(0.0040, STEEL, 4, 3).mv(-0.0235, 0.016, ZC + 0.003), "ShellL")          # brilho da bala
    w.put(lathe([(0.040, 0.0125, '#d8c8a8'), (0.052, 0.0135, '#b8a888'), (0.064, 0.0110)], 6, cx=-0.0181, cz=ZC - 0.0036), "ShellL")
    w.put(lathe([(0.016, 0.0070, ROPE2), (0.020, 0.0100, '#b83a30'), (0.026, 0.0136, '#d84a38'), (0.058, 0.0136, '#b83a30'), (0.066, 0.0090, '#b83a30'), (0.070, 0.0040)],
                7, cx=0.0181, cz=ZC - 0.0036), "ShellR")
    w.put(sweep([(0.0181, 0.017, ZC - 0.0036), (0.0181, 0.011, ZC - 0.002), (0.0181, 0.0085, ZC + 0.002)], [0.0024, 0.0024, 0.0022], 4, ROPE1), "ShellR")
    w.put(ball(0.0045, '#ff9a30').mv(0.0181, 0.0085, ZC + 0.004), "ShellR", "glow")
    w.mark("muzzle", (0, 0.302, ZC))
    w.mark("grip", (0, -0.100, -0.058))
    w.mark("left_hand", (0, 0.170, -0.048))
    return w


# ================================================================== 5. GARRUCHA PIRATA (base Pistol)
def skull(r, bone=GOLD, eye=DBRONZE):
    """Caveirinha em relevo, olhando para +X (cranio, mandibula, olhos, nariz)."""
    g = Geo()
    g.add(gem(r, bone, 7, 5).sc(0.42, 1.0, 0.95))
    g.add(box(r * 0.5, r * 1.05, r * 0.75, r * 0.12, bone).mv(r * 0.12, 0, -r * 0.95))
    for s in (-1, 1):
        g.add(disc(r * 0.30, r * 0.3, eye, 6).mv(r * 0.47, s * r * 0.40, -r * 0.10))
        g.add(box(r * 0.2, r * 0.10, r * 0.34, 0, eye).mv(r * 0.33, s * r * 0.26, -r * 1.16))
    g.add(box(r * 0.2, r * 0.10, r * 0.34, 0, eye).mv(r * 0.33, 0, -r * 1.16))
    g.add(slab([(-r * .16, -r * .62), (0, -r * .34), (r * .16, -r * .62)], r * 0.3, 0, eye).mv(r * 0.47))
    return g


def garrucha():
    w = Weapon("garrucha", "Pistol", PISTOL_B, M_PISTOL, "Garrucha Pirata")
    G = "Gun"
    ZB = 0.0225                                   # eixo do cano
    # coronha/punho de madeira (punho no lugar do punho da pistola) + armacao
    body = [(-0.060, 0.006), (-0.066, -0.004), (-0.068, -0.030), (-0.073, -0.070), (-0.078, -0.097), (-0.071, -0.104), (-0.026, -0.104),
            (-0.019, -0.097), (-0.016, -0.070), (-0.010, -0.036), (-0.004, -0.017), (0.010, -0.013), (0.060, -0.013), (0.084, -0.008),
            (0.088, 0.000), (0.088, 0.006)]
    w.put(slab(body, 0.029, 0.006, WOOD), G)
    w.put(slab([(0.020, 0.004), (0.020, 0.0125), (0.084, 0.0125), (0.088, 0.006), (0.088, 0.004)], 0.024, 0.004, WOOD), G)
    # ponteira e cinta de latao, soleira de latao no fundo do punho
    w.put(slab([(0.078, -0.012), (0.078, 0.015), (0.092, 0.015), (0.092, -0.004), (0.087, -0.012)], 0.031, 0.004, BRASS), G)
    w.put(slab([(-0.081, -0.094), (-0.072, -0.1065), (-0.025, -0.1065), (-0.016, -0.094), (-0.0165, -0.088), (-0.0785, -0.088)], 0.0325, 0.005, BRASS), G)
    w.put(slab([(-0.064, 0.008), (-0.069, -0.004), (-0.069, -0.022), (-0.063, -0.022), (-0.063, -0.004), (-0.058, 0.008)], 0.020, 0.003, BRASS), G)   # espiga traseira
    # vareta sob o cano
    w.put(lathe([(0.024, 0.0026, WALNUT), (0.094, 0.0026, BRASS), (0.100, 0.0034, BRASS), (0.104, 0.0026)], 6, cz=-0.0150), G)
    w.put(lathe([(0.040, 0.0042, BRASS), (0.048, 0.0042)], 6, cz=-0.0150), G)
    # chapas laterais de latao (fecho) com parafusos + caveira dourada no punho (dos dois lados)
    plate = [(-0.050, -0.002), (-0.056, 0.004), (-0.050, 0.0065), (0.022, 0.0065), (0.034, 0.002), (0.022, -0.004), (-0.030, -0.006)]
    for s in (-1, 1):
        w.put(slab(plate, 0.0024, 0.0008, BRASS).mv(s * 0.0150), G)
        for y in (-0.044, 0.020):
            w.put(disc(0.0022, 0.0016, DBRONZE, 6).mv(s * 0.0166, y, 0.001), G)
        sk = skull(0.0115).rot('X', 7)
        if s < 0:
            sk.sc(sx=-1)
        w.put(sk.mv(s * 0.0128, -0.047, -0.052), G)
        w.put(slab([(-0.061, -0.040), (-0.036, -0.034), (-0.030, -0.052), (-0.033, -0.072), (-0.060, -0.078), (-0.065, -0.058)], 0.0015, 0.0, DWALNUT).mv(s * 0.0142), G)
    # cano de latao boca-de-sino, aros de ferro
    w.put(lathe([(-0.047, 0.0085, IRON), (-0.043, 0.0118, IRON), (0.022, 0.0118, BRASS), (0.030, 0.0112, IRON), (0.036, 0.0128, IRON), (0.041, 0.0112, BRASS),
                 (0.086, 0.0100, IRON), (0.090, 0.0120, IRON), (0.095, 0.0104, BRASS), (0.106, 0.0125, BRASS), (0.118, 0.0170, GOLD), (0.128, 0.0228, GOLD),
                 (0.132, 0.0236, BRASS), (0.134, 0.0215, DARK), (0.116, 0.0120, INK), (0.100, 0.0085, INK)], 10, cz=ZB), G)
    # guarda-mato de latao
    w.put(sweep([(0, 0.053, -0.012), (0, 0.051, -0.028), (0, 0.041, -0.0375), (0, 0.010, -0.0375), (0, 0.000, -0.032), (0, -0.007, -0.020)],
                [0.0020] * 6, 4, BRASS, ph=math.pi / 4).sc(sx=3.0), G)
    # gatilho (osso Trigger; pivo y 0.0231, z -0.0071)
    w.put(slab([(0.0205, -0.006), (0.0270, -0.006), (0.0245, -0.016), (0.0250, -0.024), (0.0292, -0.0300), (0.0272, -0.0320), (0.0212, -0.0265), (0.0196, -0.016)],
               0.0045, 0.0012, GOLD), "Trigger")
    # "Slide" = bloco da culatra (boxlock) com cacoleta e fuzil (frizzen); recua no tiro como o ferrolho da pistola
    S = "Slide"
    w.put(lathe([(-0.040, 0.0150, DBRONZE), (-0.038, 0.0172, BRONZE), (0.016, 0.0172, BRASS), (0.018, 0.0182, BRASS), (0.023, 0.0182, BRONZE), (0.025, 0.0160)],
                8, cz=ZB, sx=0.93), S)
    for s in (-1, 1):                              # orelhas que abracam o cao
        w.put(box(0.0085, 0.020, 0.024, 0.002, BRONZE).mv(s * 0.0105, -0.049, 0.0195), S)
    w.put(box(0.018, 0.012, 0.004, 0.001, DBRONZE).mv(0, -0.028, 0.0400), S)                    # cacoleta
    w.put(slab([(-0.0305, 0.0415), (-0.0125, 0.0415), (-0.0125, 0.0450), (-0.0215, 0.0450), (-0.0265, 0.0580), (-0.0320, 0.0580)], 0.015, 0.003, LSTEEL), S)   # fuzil
    w.put(sweep([(0.0, -0.010, 0.0395), (0.0, 0.004, 0.0420), (0.0, 0.012, 0.0395)], [0.0022, 0.0022, 0.0018], 4, GOLD).sc(sx=2.0), S)      # mola do fuzil
    w.put(slab([(0.012, 0.039), (0.013, 0.046), (0.018, 0.046), (0.020, 0.039)], 0.004, 0.001, GOLD), S)                                   # mira
    # cao de pederneira (osso Hammer; pivo y -0.0534, z 0.0153)
    Hm = "Hammer"
    cock = [(-0.0590, 0.0090), (-0.0480, 0.0090), (-0.0465, 0.0190), (-0.0500, 0.0290), (-0.0470, 0.0380), (-0.0400, 0.0395), (-0.0400, 0.0440),
            (-0.0470, 0.0450), (-0.0400, 0.0480), (-0.0400, 0.0525), (-0.0520, 0.0545), (-0.0600, 0.0600), (-0.0660, 0.0590), (-0.0600, 0.0500),
            (-0.0575, 0.0380), (-0.0610, 0.0250)]
    w.put(slab(cock, 0.0080, 0.0022, IRON), Hm)
    w.put(disc(0.0042, 0.0100, BRASS, 6).mv(0, -0.0534, 0.0153), Hm)
    w.put(slab([(-0.0445, 0.0438), (-0.0330, 0.0452), (-0.0445, 0.0484)], 0.0070, 0.0015, '#d8d0c0'), Hm)       # pederneira
    w.put(lathe([(0.0535, 0.0030, BRASS), (0.0600, 0.0030, BRASS), (0.0600, 0.0046, GOLD), (0.0635, 0.0046, GOLD), (0.0650, 0.0030)], 6).aim((0, 0, 1)).mv(0, -0.0465, 0), Hm)
    # "Mag" = cartucho de polvora: bolsinha de couro com anel de latao (pomo do punho) + cartucho de papel e bala de chumbo
    ax = Vector((0, 0.012, 0.094)).normalized()
    LEATH, LEATH2 = '#8a4a2a', '#6a3418'
    pouch = lathe([(-0.0200, 0.0030, ROPE1), (-0.0170, 0.0052, LEATH2), (-0.0150, 0.0110, LEATH), (-0.0080, 0.0148, LEATH2), (-0.0020, 0.0140, BRASS),
                   (0.0015, 0.0150, BRASS), (0.0015, 0.0090, '#d8c8a0'), (0.0500, 0.0090, '#b8a880'), (0.0540, 0.0060)], 7, sx=0.86)
    w.put(pouch.aim(ax).mv(0, -0.0485, -0.1065), "Mag")
    w.put(gem(0.0078, STEEL, 6, 4).mv(*(Vector((0, -0.0485, -0.1065)) + ax * 0.058)), "Mag")
    w.put(sweep([(0.005, -0.050, -0.122), (0.010, -0.054, -0.127), (0.011, -0.058, -0.131)], [0.0018, 0.0018, 0.0015], 4, ROPE1), "Mag")
    w.mark("muzzle", (0, 0.134, ZB))
    w.mark("grip", (0, -0.044, -0.055))
    return w


BUILDERS = {}
BUILDERS["arpao"] = arpao
BUILDERS["escopeta_glacial"] = escopeta_glacial
BUILDERS["garrucha"] = garrucha
BUILDERS["canhao_mao"] = canhao_mao
BUILDERS["tridente"] = tridente
BUILDERS["espada_peixe"] = espada_peixe
ORDER = ["tridente", "espada_peixe", "arpao", "escopeta_glacial", "garrucha", "canhao_mao"]


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ids = [a for a in args if a in BUILDERS] or [i for i in ORDER if i in BUILDERS]
    os.makedirs(TMP, exist_ok=True)
    summary = {}
    for wid in ids:
        w = BUILDERS[wid]()
        objs = build_objects(w)
        summary[wid] = export_weapon(w, objs)
        if "--norender" not in args:
            render_views(w, objs)
    print("[wv2] resumo:", summary)
    sheet = os.path.join(HERE, "weapons_v2_sheet.py")
    if os.path.exists(sheet) and "--norender" not in args:
        subprocess.run([VENV_PY, sheet] + ids, check=False)


if __name__ == "__main__":
    main()
