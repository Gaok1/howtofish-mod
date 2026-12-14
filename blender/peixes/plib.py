"""Kit dos peixes novos das ilhas (1.2.3): as ferramentas do pinguim (blender/critters/pinguim.py) adaptadas
para peixe, a exportacao com os ossos do peixe base e a folha de comparacao com o peixe original do jogo.

Referencial de modelagem (o mesmo de fishgen.py e das malhas em blender/ref): Blender X = comprimento, CABECA em -X,
Z para cima, Y = largura. A malha do jogo (Unity) vira Blender por (x, -y, z), e a exportacao com axis="mesh" desfaz.
Medidas em metros, no tamanho final do peixe (`length`). O plugin encaixa a malha nos ossos do base dividindo por
k = length / comprimento do base e depois aumenta o esqueleto por k.

Uso tipico (um arquivo por especie, blender/peixes/<id>.py):
    import plib as P
    P.clear()
    corpo = P.section_mesh("corpo", rows, pinta)          # secoes transversais medidas, como o pinguim
    olhos = P.eye(corpo, x=-.30, z=.05, r=.018)
    P.export("estrela", [corpo, *olhos], base="SeaUrchin")
    P.sheet(["estrela"])                                   # build/previews/peixes/estrela.png
"""
import sys
sys.dont_write_bytecode = True
import bpy, bmesh, json, math, os
from mathutils import Vector, Matrix
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import htflib as H

ROOT = os.path.dirname(os.path.dirname(HERE))
REF = os.path.join(ROOT, "blender", "ref")
MODELS = os.path.join(ROOT, "assets", "models")
PREVIEWS = os.path.join(ROOT, "build", "previews", "peixes")

def clear():
    H.clear_scene()

# ---------------------------------------------------------------- malhas (copiadas do pinguim)
def _finish(name, bm, color):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    o = H.new_obj(name, H.mesh_from_bm(name, bm), "default", "none")
    if callable(color):
        H.paint(o, color)
    else:
        H.set_color(o, color)
    return o

def angles(segs):
    return [2 * math.pi * (i + 0.5) / segs for i in range(segs)]

def section_mesh(name, rows, color):
    """Liga secoes transversais (listas de pontos com a MESMA quantidade de vertices) e fecha as pontas.
    color: '#hex' ou fn(centro, normal, face) -> '#hex' (face.index segue a ordem anel a anel)."""
    bm = bmesh.new()
    rings = [[bm.verts.new(p) for p in row] for row in rows]
    for lo, hi in zip(rings, rings[1:]):
        for i in range(len(lo)):
            bm.faces.new((lo[i - 1], lo[i], hi[i], hi[i - 1]))
    bm.faces.new(rings[0])
    bm.faces.new(rings[-1])
    return _finish(name, bm, color)

def tube(name, pts, radii, segs, color, up=(0, 0, 1)):
    """Tubo ao longo de pts. radii: r ou (r_lateral, r_na_direcao_up) por ponto."""
    pts = [Vector(p) for p in pts]
    n = len(pts)
    bm = bmesh.new()
    rs = []
    for i, p in enumerate(pts):
        t = (pts[1] - pts[0]) if i == 0 else (pts[-1] - pts[-2]) if i == n - 1 else (pts[i + 1] - pts[i - 1])
        t.normalize()
        upv = Vector(up)
        if abs(t.dot(upv)) > 0.95:
            upv = Vector((0, 1, 0))
        u = t.cross(upv).normalized()
        v = u.cross(t).normalized()
        r = radii[i]
        ru, rv = r if isinstance(r, (tuple, list)) else (r, r)
        rs.append([bm.verts.new(p + u * ru * math.cos(a) + v * rv * math.sin(a)) for a in angles(segs)])
    for a, b in zip(rs, rs[1:]):
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(rs[0]); bm.faces.new(rs[-1])
    return _finish(name, bm, color)

def rot(r):
    return Matrix.Rotation(math.radians(r[2]), 4, 'Z') @ Matrix.Rotation(math.radians(r[1]), 4, 'Y') \
        @ Matrix.Rotation(math.radians(r[0]), 4, 'X')

def box(name, loc, size, color, r=(0, 0, 0), bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bm.transform(Matrix.Diagonal((size[0], size[1], size[2], 1)))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=1, affect='EDGES')
    bm.transform(Matrix.Translation(loc) @ rot(r))
    return _finish(name, bm, color)

def fin(name, outline, thick, color, axis="y"):
    """Nadadeira com espessura a partir do contorno 2D (lista de (a, b)). axis="y": contorno no plano XZ
    (dorsal, anal, caudal); axis="z": no plano XY (peitoral deitada). A borda afina para fora sozinha se o
    contorno tiver o bordo de fora longe da base; para raios visiveis, alterne a espessura com fin_rays."""
    bm = bmesh.new()
    h = thick / 2
    if axis == "y":
        top = [bm.verts.new((a, h, b)) for a, b in outline]
        bot = [bm.verts.new((a, -h, b)) for a, b in outline]
    else:
        top = [bm.verts.new((a, b, h)) for a, b in outline]
        bot = [bm.verts.new((a, b, -h)) for a, b in outline]
    n = len(outline)
    bm.faces.new(top)
    bm.faces.new(list(reversed(bot)))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((top[i], top[j], bot[j], bot[i]))
    return _finish(name, bm, color)

def join(name, pieces, mat="default"):
    """Junta varias pecas numa parte so (mantem os UVs da paleta e aplica as transformacoes)."""
    verts, faces, uvs = [], [], []
    for p in pieces:
        me = p.data
        base = len(verts)
        verts += [p.matrix_world @ v.co for v in me.vertices]
        uvd = me.uv_layers.active.data
        for poly in me.polygons:
            faces.append([base + me.loops[li].vertex_index for li in poly.loop_indices])
            uvs.append([tuple(uvd[li].uv) for li in poly.loop_indices])
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    uvl = me.uv_layers.new(name="UVMap")
    for poly, fuv in zip(me.polygons, uvs):
        for li, uv in zip(poly.loop_indices, fuv):
            uvl.data[li].uv = uv
    me.update()
    for p in pieces:
        m = p.data
        bpy.data.objects.remove(p, do_unlink=True)
        if m.users == 0:
            bpy.data.meshes.remove(m)
    return H.new_obj(name, me, mat, "none")

# ---------------------------------------------------------------- olhos (o aro do pinguim, projetado no corpo)
def eye(body, x, z, r, sides=(-1, 1), iris="#060814", white="#ffffff", rim=None, look=(0.0, 0.0)):
    """Olho no estilo do pinguim: aro facetado, pupila e reflexo quadrado, assentado na superficie de `body`
    por ray cast lateral em (x, z). look: (frente, cima) desloca a pupila dentro do aro, em fracao do raio.
    Devolve a lista de pecas (junte com o corpo ou use como parte propria)."""
    out = []
    for s in sides:
        start = Vector((x, s * 2.0, z))
        hit, p, n, _ = body.ray_cast(body.matrix_world.inverted() @ start, Vector((0, -s, 0)))
        assert hit, f"olho nao achou o corpo em x={x} z={z}"
        p = body.matrix_world @ p
        n = (body.matrix_world.to_3x3() @ n).normalized()
        tx = Vector((1, 0, 0))
        side = (tx - n * tx.dot(n)).normalized()        # tangente ao longo do corpo, para o rabo
        up = n.cross(side).normalized()
        if up.z < 0:
            up = -up
        def point(a, b, d):
            return p + side * a + up * b + n * d
        ox, oy = -look[0] * r * 0.35, look[1] * r * 0.35
        rings = [[point(rr * math.cos(a) + (ox if k == 2 else 0), rr * math.sin(a) + (oy if k == 2 else 0), depth)
                  for a in angles(8)]
                 for k, (rr, depth) in enumerate([(r, -r * 0.17), (r * 0.94, r * 0.17), (r * 0.62, r * 0.25)])]
        rim_col = rim or white
        out.append(section_mesh("aro", rings, lambda c, nn, f: iris if f.index == 17 else (rim_col if f.index < 8 else white)))
        bm = bmesh.new()
        hx, hy = ox - r * 0.30, oy + r * 0.12
        bm.faces.new([bm.verts.new(point(hx + a, hy + b, r * 0.30)) for a, b in
                      [(0, 0), (r * 0.30, 0), (r * 0.30, r * 0.30), (0, r * 0.30)]])
        out.append(_finish("reflexo", bm, white))
    return out

# ---------------------------------------------------------------- referencia (peixe base do jogo)
def ref(base):
    with open(os.path.join(REF, base + ".json"), encoding="utf-8") as f:
        return json.load(f)

def ref_len(base):
    b = ref(base)["bounds"]
    return b["max"][0] - b["min"][0]

def ghost(base, length=None, name=None):
    """Malha do peixe base no referencial de modelagem, escalada para `length` (padrao: tamanho original).
    Fica fora da exportacao e do render; serve para medir e para ray cast."""
    d = ref(base)
    v, t = d["v"], d["t"]
    s = (length / ref_len(base)) if length else 1.0
    n = len(v) // 3
    me = bpy.data.meshes.new(name or ("REF_" + base))
    me.from_pydata([(v[3 * i] * s, -v[3 * i + 1] * s, v[3 * i + 2] * s) for i in range(n)], [],
                   [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)])
    o = bpy.data.objects.new(me.name, me)
    bpy.context.scene.collection.objects.link(o)
    o.hide_render = True
    o["htf_skip"] = True
    return o

def measure(base, length=None, slices=14):
    """Silhueta do peixe base em fatias ao longo de X: [(x, z_baixo, z_cima, meia_largura)], ja escalada para
    `length`. Ponto de partida para a tabela de secoes; NAO copie, use para saber onde o osso dobra."""
    d = ref(base)
    v = d["v"]
    s = (length / ref_len(base)) if length else 1.0
    pts = [(v[3 * i] * s, -v[3 * i + 1] * s, v[3 * i + 2] * s) for i in range(len(v) // 3)]
    x0 = min(p[0] for p in pts); x1 = max(p[0] for p in pts)
    out = []
    for k in range(slices):
        a = x0 + (x1 - x0) * k / slices; b = x0 + (x1 - x0) * (k + 1) / slices
        sl = [p for p in pts if a <= p[0] <= b]
        if sl:
            out.append((round((a + b) / 2, 4), round(min(p[2] for p in sl), 4), round(max(p[2] for p in sl), 4),
                        round(max(abs(p[1]) for p in sl), 4)))
    return out

class _ScaledBoneRef(H.BoneRef):
    """Pesos do vertice mais proximo do base, procurando no tamanho do base (o plugin divide por k)."""
    def __init__(self, path, s):
        super().__init__(path)
        self.s = s

    def transfer(self, verts):
        return super().transfer([(x * self.s, y * self.s, z * self.s) for x, y, z in verts])

# ---------------------------------------------------------------- exportacao
def export(fid, pieces, base, length=None, glow=(), glass=(), parts=None, out_dir=MODELS):
    """Grava assets/models/fish_<fid>.htfm (axis="mesh").
    pieces: objetos que viram a parte principal (juntados num objeto <fid>, material default).
    glow: objetos emissivos (viram a parte <fid>_glow, material glow: a cor da paleta acende).
    glass: objetos translucidos (parte <fid>_glass, material de vidro/gelo do mod).
    parts: {nome: [objetos]} partes extras com nome proprio (ex.: patins no lugar de ShoeL/ShoeR do Dripper).
    Base com ossos: pesos transferidos do base. Base rigida (MeshFilter: SeaUrchin, DripFish): sem pesos."""
    d = ref(base)
    L = length or ref_len(base)
    objs = [join(fid, list(pieces))]
    if glow:
        objs.append(join(fid + "_glow", list(glow), mat="glow"))
    if glass:
        objs.append(join(fid + "_glass", list(glass), mat="glass"))
    for nm, ps in (parts or {}).items():
        objs.append(join(nm, list(ps)))
    rigid = bool(d.get("rigid")) or not d.get("bw")
    bone_ref = None if rigid else _ScaledBoneRef(os.path.join(REF, base + ".json"), ref_len(base) / L)
    path = os.path.join(out_dir, f"fish_{fid}.htfm")
    data = H.export_model(path, objects=objs, bone_ref=bone_ref, axis="mesh",
                          extra={"base": base, "length": round(L, 4), "rigid": rigid})
    tris = {p["name"]: len(p["t"]) // 3 for p in data["parts"]}
    print(f"[plib] {fid}: base={base} length={L:.3f} rigid={rigid} tris={tris} total={sum(tris.values())}")
    return path

# ---------------------------------------------------------------- folha de comparacao
def _mk(name, verts, faces, uv, mat):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    uvl = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        for li in poly.loop_indices:
            vi = me.loops[li].vertex_index
            uvl.data[li].uv = (uv[2 * vi], uv[2 * vi + 1])
    me.materials.append(mat)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o

def _load_htfm(path, mat, glowmat):
    d = json.load(open(path, encoding="utf-8"))
    objs = []
    for p in d["parts"]:
        v, t = p["v"], p["t"]
        n = len(v) // 3
        o = _mk(p["name"], [(v[3 * i], -v[3 * i + 1], v[3 * i + 2]) for i in range(n)],
                [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)], p["uv"],
                glowmat if p["material"] == "glow" else mat)
        objs.append(o)
    return objs, d

def _load_ref(base, mat):
    d = ref(base)
    v, t = d["v"], d["t"]
    n = len(v) // 3
    return [_mk(base, [(v[3 * i], -v[3 * i + 1], v[3 * i + 2]) for i in range(n)],
                [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)], d["uv"], mat)]

def _group(objs, loc, rx=0.0, rz=0.0):
    root = bpy.data.objects.new("grp", None)
    bpy.context.scene.collection.objects.link(root)
    for o in objs:
        o.parent = root
    root.location = loc
    root.rotation_mode = 'ZYX'                          # gira em Z (3/4) e depois inclina para a camera
    root.rotation_euler = (math.radians(rx), 0, math.radians(rz))
    return root

def sheet(ids, out=None, with_drip=True, px_per_m=900, max_px=2400):
    """Folha de conferencia, lida dos .htfm GRAVADOS. Uma linha por modelo: o peixe base do jogo (em cima,
    referencia de estilo e de tamanho), depois o novo e o _drip. Colunas: perfil, 3/4 de frente, de cima.
    Tamanho real (a escala entre linhas e a do jogo). Saida: build/previews/peixes/<ids>.png."""
    H.clear_scene()
    mat = H.palette_material()
    glowmat = bpy.data.materials.get("HTF_Glow") or mat
    rows = []
    for fid in ids:
        _, d = _load_htfm(os.path.join(MODELS, f"fish_{fid}.htfm"), mat, glowmat)
        for o in list(bpy.context.scene.objects):
            bpy.data.objects.remove(o, do_unlink=True)
        rows.append(("ref", d["base"], ref_len(d["base"])))
        rows.append(("htfm", os.path.join(MODELS, f"fish_{fid}.htfm"), d["length"]))
        dp = os.path.join(MODELS, f"fish_{fid}_drip.htfm")
        if with_drip and os.path.exists(dp):
            rows.append(("htfm", dp, d["length"]))
    L = max(r[2] for r in rows)
    gap = L * 0.35
    colw = L + gap
    y = 0.0
    for kind, src, ln in rows:
        rowh = 0.0
        for col, (rx, rz) in enumerate([(0, 0), (12, 38), (90, 0)]):
            objs = _load_ref(src, mat) if kind == "ref" else _load_htfm(src, mat, glowmat)[0]
            g = _group(objs, (col * colw, 0, y), rx, rz)
            bpy.context.view_layer.update()
            zs = [(o.matrix_world @ Vector(c)).z for o in objs for c in o.bound_box]
            rowh = max(rowh, max(zs) - min(zs))
        y -= max(rowh, L * 0.45) + gap
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in bpy.context.scene.objects if o.type == 'MESH' for c in o.bound_box]
    x0, x1 = min(p.x for p in pts) - gap / 2, max(p.x for p in pts) + gap / 2
    z0, z1 = min(p.z for p in pts) - gap / 2, max(p.z for p in pts) + gap / 2
    W, Hh = x1 - x0, z1 - z0
    sc = bpy.context.scene
    bg = (0.62, 0.68, 0.72)
    cd = bpy.data.cameras.new("cam"); cd.type = 'ORTHO'
    cam = bpy.data.objects.new("cam", cd); sc.collection.objects.link(cam)
    cam.location = ((x0 + x1) / 2, -30, (z0 + z1) / 2)
    cam.rotation_euler = (math.radians(90), 0, 0)
    cd.ortho_scale = max(W, Hh)
    sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_shadows = False; sh.show_cavity = True
    sh.cavity_type = 'WORLD'; sh.background_type = 'VIEWPORT'; sh.background_color = bg
    sc.world = sc.world or bpy.data.worlds.new("w")
    sc.world.use_nodes = False
    sc.world.color = bg
    scale = min(px_per_m, max_px / max(W, Hh))
    sc.render.resolution_x, sc.render.resolution_y = int(W * scale), int(Hh * scale)
    sc.render.resolution_percentage = 100
    sc.view_settings.view_transform = 'Standard'
    out = out or os.path.join(PREVIEWS, "_".join(ids) + ".png")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    sc.render.filepath = out
    bpy.ops.render.render(write_still=True)
    print(f"[plib] folha: {out}  (linhas: {[r[0] + ':' + os.path.basename(str(r[1])) for r in rows]})")
    return out
