"""Helpers do grupo linguados/bacalhaus (linguado_polar, linguado_remendado, bacalhau_artico, bacalhau_zumbi).
Complementa o plib.py (que nao pode ser editado): loft com etiqueta por face, olho com raio em qualquer direcao,
nadadeira de raios (franja/leque) com espessura, ponto de costura em X, manchas por inset e uma vista de perto.

Referencial do plib: X = comprimento (cabeca em -X), Z para cima, Y largura, metros.
"""
import sys
sys.dont_write_bytecode = True
import bpy, bmesh, math, os, random
from mathutils import Vector, Matrix
import plib as P
H = P.H

# ---------------------------------------------------------------- malha por secoes com etiqueta por face
def loft(name, rows, color, caps=(True, True), post=None, skip=()):
    """Como P.section_mesh, mas cada face guarda a etiqueta tag = segmento*100 + i (i = face entre os pontos
    i-1 e i do anel); tampas: -1 (primeira) e -2 (ultima). post(bm, rings, lay) pode editar a malha (inset,
    empurrar vertices) antes da pintura. color: '#hex' ou fn(centro, normal, tag) -> '#hex'."""
    bm = bmesh.new()
    lay = bm.faces.layers.int.new("tag")
    rings = [[bm.verts.new(p) for p in row] for row in rows]
    M = len(rows[0])
    for s, (lo, hi) in enumerate(zip(rings, rings[1:])):
        for i in range(M):
            if i in skip:
                continue
            f = bm.faces.new((lo[i - 1], lo[i], hi[i], hi[i - 1]))
            f[lay] = s * 100 + i
    if caps[0]:
        bm.faces.new(rings[0])[lay] = -1
    if caps[1]:
        bm.faces.new(rings[-1])[lay] = -2
    if post:
        post(bm, rings, lay)
    return finish(name, bm, color)

def finish(name, bm, color, recalc=True):
    if recalc:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = H.mesh_from_bm(name, bm)
    o = H.new_obj(name, me, "default", "none")
    if callable(color):
        att = o.data.attributes.get("tag")
        H.paint(o, lambda c, n, f: color(c, n, att.data[f.index].value if att else 0))
    else:
        H.set_color(o, color)
    return o

def tag_faces(bm, lay, faces, value):
    for f in faces:
        f[lay] = value

# ---------------------------------------------------------------- olho (o aro do pinguim, raio em qualquer direcao)
def eye_at(body, start, d, r, up_hint=(0, 0, 1), iris="#060814", white="#ffffff", rim=None, look=(0.0, 0.0),
           pupil=0.62, glint=True, along=(1, 0, 0)):
    """Igual ao P.eye (aro facetado, pupila, reflexo quadrado), mas assentado onde o raio start->d bate em
    `body`. Serve para olho de cima (linguado) e para olho em peca separada (torre). pupil: raio da pupila
    em fracao do aro. Devolve a lista de pecas."""
    start, d = Vector(start), Vector(d).normalized()
    inv = body.matrix_world.inverted()
    hit, p, n, _ = body.ray_cast(inv @ start, (inv.to_3x3() @ d).normalized())
    assert hit, f"olho nao achou {body.name} a partir de {tuple(start)}"
    p = body.matrix_world @ p
    n = (body.matrix_world.to_3x3() @ n).normalized()
    tx = Vector(along)
    side = (tx - n * tx.dot(n)).normalized()
    up = n.cross(side).normalized()
    if up.dot(Vector(up_hint)) < 0:
        up = -up
    def point(a, b, dd):
        return p + side * a + up * b + n * dd
    ox, oy = -look[0] * r * 0.35, look[1] * r * 0.35
    rings = [[point(rr * math.cos(a) + (ox if k == 2 else 0), rr * math.sin(a) + (oy if k == 2 else 0), depth)
              for a in P.angles(8)]
             for k, (rr, depth) in enumerate([(r, -r * 0.17), (r * 0.94, r * 0.17), (r * pupil, r * 0.25)])]
    rim_col = rim or white
    out = [P.section_mesh("aro", rings,
                          lambda c, nn, f: iris if f.index == 17 else (rim_col if f.index < 8 else white))]
    if glint:
        bm = bmesh.new()
        hx, hy = ox - r * 0.30, oy + r * 0.12
        bm.faces.new([bm.verts.new(point(hx + a, hy + b, r * 0.30)) for a, b in
                      [(0, 0), (r * 0.30, 0), (r * 0.30, r * 0.30), (0, r * 0.30)]])
        out.append(P._finish("reflexo", bm, white))
    return out, (p, n, side, up)

def eye_bulge(body, start, d, r, segs=6, skin="#ffffff", lid=None, white="#ffffff", iris="#060814",
              height=1.0, along=(1, 0, 0), up_hint=(0, 0, 1), look=(0.0, 0.0), glint=True, lid_w=1.18,
              pupil=0.58):
    """Olho saltado numa peca so (torrinha + aro + pupila), para olho que sai do corpo (linguado) ou olho
    grande. Aneis: base enterrada, borda de pele, aro branco, pupila (tampa). Tags: segmento 0 = pele,
    1 = palpebra (lid), 2 = branco, -2 = pupila."""
    start, d = Vector(start), Vector(d).normalized()
    p, n = surface(body, start, d)
    assert p is not None, f"olho nao achou {body.name}"
    tx = Vector(along)
    side = (tx - n * tx.dot(n)).normalized()
    up = n.cross(side).normalized()
    if up.dot(Vector(up_hint)) < 0:
        up = -up
    def point(a, b, dd):
        return p + side * a + up * b + n * dd
    ox, oy = -look[0] * r * 0.30, look[1] * r * 0.30
    spec = [(1.45, -0.35, 0), (lid_w, 0.50 * height, 0), (1.0, 0.72 * height, 0), (pupil, 0.92 * height, 1)]
    rows = [[point(r * rr * math.cos(a) + ox * k, r * rr * math.sin(a) + oy * k, r * dd)
             for a in angles_(segs)] for rr, dd, k in spec]
    def color(c, nn, tag):
        if tag == -2:
            return iris
        s = tag // 100
        return skin if s == 0 else (lid or skin) if s == 1 else white
    out = [loft("olho", rows, color, caps=(False, True))]
    if glint:
        bm = bmesh.new()
        hx, hy = ox - r * 0.32, oy + r * 0.10
        bm.faces.new([bm.verts.new(point(hx + a, hy + b, r * (0.93 * height + 0.03))) for a, b in
                      [(0, 0), (r * 0.28, 0), (r * 0.28, r * 0.28), (0, r * 0.28)]])
        out.append(P._finish("reflexo", bm, white))
    return out

def angles_(segs):
    return [2 * math.pi * (i + 0.5) / segs for i in range(segs)]

# ---------------------------------------------------------------- borrao (mancha) por inset de faces escolhidas
def blotch(bm, lay, faces, rx, ry, turn, tag, rnd, lift=0.0015, keep_tag=None):
    """Mancha que segue a malha: inset das faces (1 ou 2 vizinhas no anel), os cantos vao para uma elipse torta
    (raios rx, ry em metros, girada `turn` graus) em volta do centro e sobem `lift` na normal. As faces de dentro
    ganham a etiqueta `tag`; as do anel do inset ficam com keep_tag (padrao: a etiqueta da primeira face)."""
    keep = faces[0][lay] if keep_tag is None else keep_tag
    res = bmesh.ops.inset_region(bm, faces=faces, thickness=0.002, depth=0.0, use_even_offset=True)
    for nf in res["faces"]:
        nf[lay] = keep
    verts = {v for f in faces for v in f.verts}
    c = sum((v.co for v in verts), Vector()) / len(verts)
    nrm = sum((f.normal for f in faces), Vector()).normalized()
    ex = (Vector((1, 0, 0)) - nrm * nrm.x).normalized()
    ey = nrm.cross(ex)
    t0 = math.radians(turn)
    for v in verts:
        d = v.co - c
        a = math.atan2(d.dot(ey), d.dot(ex)) - t0
        k = rnd.uniform(0.85, 1.15)
        px, py = rx * k * math.cos(a), ry * k * math.sin(a)
        v.co = c + ex * (px * math.cos(t0) - py * math.sin(t0)) + ey * (px * math.sin(t0) + py * math.cos(t0)) \
            + nrm * lift
    for f in faces:
        f[lay] = tag

# ---------------------------------------------------------------- nadadeira de raios
def ray_fin(name, base, tips, normal, thick, color, mid=None, ridge=0.0):
    """Nadadeira com espessura: para cada estacao k um anel [base+n*t/2, (meio+), ponta, (meio-), base-n*t/2].
    base/tips: listas de pontos (base enterrada no corpo, ponta = bordo de fora). normal: vetor do plano da
    nadadeira (ou lista por estacao). thick: espessura na base (numero ou lista). mid: fracao (0..1) do
    caminho base->ponta onde entra um anel do meio (da a quina do raio); ridge: quanto o meio sobe nas
    estacoes pares (raios) em relacao as impares (membrana). Faces etiquetadas: tag = estacao*100 + i."""
    n = len(base)
    normals = normal if isinstance(normal, (list, tuple)) and isinstance(normal[0], (list, tuple, Vector)) \
        else [normal] * n
    th = thick if isinstance(thick, (list, tuple)) else [thick] * n
    rows = []
    for k in range(n):
        b, t, nv = Vector(base[k]), Vector(tips[k]), Vector(normals[k]).normalized()
        h = th[k] / 2
        if mid is None:
            rows.append([b + nv * h, t, b - nv * h])
        else:
            m = b.lerp(t, mid)
            hm = h * (0.55 + (ridge if k % 2 == 0 else -ridge * 0.5))
            rows.append([b + nv * h, m + nv * hm, t, m - nv * hm, b - nv * h])
    # a face entre base de baixo e base de cima fica enterrada no corpo: nao existe (economia de triangulos)
    return loft(name, rows, color, skip=(0,))

# ---------------------------------------------------------------- costura em X (linha em relevo)
def stitch(name, p, n, t, size, w, h, color, cross=True):
    """Ponto de costura assentado na superficie (p, normal n, direcao t): cada perna e um losango em relevo
    (4 triangulos, sem face escondida). cross=False: um ponto so (perna unica ao longo de t)."""
    p, n, t = Vector(p), Vector(n).normalized(), Vector(t)
    t = (t - n * t.dot(n)).normalized()
    b = n.cross(t).normalized()
    legs = [(t + b).normalized(), (t - b).normalized()] if cross else [t]
    bm = bmesh.new()
    for a in legs:
        s = n.cross(a).normalized()
        A = bm.verts.new(p - a * size / 2 + n * h * 0.2)
        B = bm.verts.new(p + a * size / 2 + n * h * 0.2)
        L = bm.verts.new(p - s * w / 2 + n * h * 0.2)
        R = bm.verts.new(p + s * w / 2 + n * h * 0.2)
        T = bm.verts.new(p + n * h)
        for f in [(A, L, T), (L, B, T), (B, R, T), (R, A, T)]:
            face = bm.faces.new(f)
            if face.normal.dot(n) < 0:
                face.normal_flip()
    return finish(name, bm, color, recalc=False)

def surface(obj, start, d):
    """Ponto e normal (mundo) onde o raio bate no objeto."""
    inv = obj.matrix_world.inverted()
    hit, p, n, _ = obj.ray_cast(inv @ Vector(start), (inv.to_3x3() @ Vector(d)).normalized())
    if not hit:
        return None, None
    return obj.matrix_world @ p, (obj.matrix_world.to_3x3() @ n).normalized()

# ---------------------------------------------------------------- utilidades
def bez(p0, p1, p2, t):
    p0, p1, p2 = Vector(p0), Vector(p1), Vector(p2)
    return p0 * (1 - t) ** 2 + p1 * 2 * (1 - t) * t + p2 * t * t

def lerp(a, b, t):
    return a + (b - a) * t

def interp(table, x, col):
    """Interpolacao linear numa tabela [(x, c1, c2, ...)] ordenada por x."""
    if x <= table[0][0]:
        return table[0][col]
    for a, b in zip(table, table[1:]):
        if a[0] <= x <= b[0]:
            u = (x - a[0]) / (b[0] - a[0])
            return a[col] + (b[col] - a[col]) * u
    return table[-1][col]

def xform(obj, m):
    obj.data.transform(m)
    return obj

def tri_count(objs):
    t = 0
    for o in objs:
        for p in o.data.polygons:
            t += len(p.vertices) - 2
    return t

# ---------------------------------------------------------------- vista de perto (conferencia extra, fora do P.sheet)
def closeup(fid, out, views=((0, 0), (90, 0), (20, 35), (-20, 200)), px=2000, drip=False):
    """Renderiza o .htfm gravado em varias vistas, maior que a folha, para ver detalhe."""
    H.clear_scene()
    mat = H.palette_material()
    glowmat = bpy.data.materials.get("HTF_Glow") or mat
    path = os.path.join(P.MODELS, f"fish_{fid}{'_drip' if drip else ''}.htfm")
    objs0, d = P._load_htfm(path, mat, glowmat)
    L = d["length"]
    for o in objs0:
        bpy.data.objects.remove(o, do_unlink=True)
    gap = L * 0.25
    cols = 2
    for k, (rx, rz) in enumerate(views):
        objs = P._load_htfm(path, mat, glowmat)[0]
        P._group(objs, ((k % cols) * (L + gap), 0, -(k // cols) * (L * 0.75 + gap)), rx, rz)
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in bpy.context.scene.objects if o.type == 'MESH' for c in o.bound_box]
    x0, x1 = min(p.x for p in pts) - gap / 3, max(p.x for p in pts) + gap / 3
    z0, z1 = min(p.z for p in pts) - gap / 3, max(p.z for p in pts) + gap / 3
    sc = bpy.context.scene
    cd = bpy.data.cameras.new("cam"); cd.type = 'ORTHO'
    cam = bpy.data.objects.new("cam", cd); sc.collection.objects.link(cam)
    cam.location = ((x0 + x1) / 2, -30, (z0 + z1) / 2); cam.rotation_euler = (math.radians(90), 0, 0)
    cd.ortho_scale = max(x1 - x0, z1 - z0); sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_shadows = False; sh.show_cavity = True
    sh.cavity_type = 'WORLD'; sh.background_type = 'VIEWPORT'; sh.background_color = (0.62, 0.68, 0.72)
    sc.world = sc.world or bpy.data.worlds.new("w")
    sc.world.use_nodes = False
    sc.world.color = (0.62, 0.68, 0.72)
    s = px / max(x1 - x0, z1 - z0)
    sc.render.resolution_x, sc.render.resolution_y = int((x1 - x0) * s), int((z1 - z0) * s)
    sc.render.resolution_percentage = 100
    sc.view_settings.view_transform = 'Standard'
    sc.render.filepath = out
    os.makedirs(os.path.dirname(out), exist_ok=True)
    bpy.ops.render.render(write_still=True)
    return out
