"""Bichinho da Geleira: pinguim selvagem (~0.75 m, esguio), partes rigidas separadas para animar por codigo.
Uso: blender --background --factory-startup --python pinguim.py
Saida: assets/models/critter_pinguim.htfm (axis="world") e build/previews/critter_pinguim.png.
Blender: Z para cima, bicho olhando para +Y, esquerda do bicho = -X, direita = +X. Origem no chao entre os pes.
"""
import sys
sys.dont_write_bytecode = True
import bpy, bmesh, json, math, os
from mathutils import Vector, Matrix
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import htflib as H

ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, "assets", "models", "critter_pinguim.htfm")
PREV = os.path.join(ROOT, "build", "previews", "critter_pinguim.png")

# Preto azulado da plumagem e tons quentes dos pes, na paleta do jogo.
INK, SLATE, BLACK = "#18191e", "#282d43", "#060814"
WHITE, PEACH, SALMON, CORAL = "#ffffff", "#ffbea1", "#f09050", "#f07b50"

# ---------------------------------------------------------------- helpers (copiados/adaptados de npcs/npclib_bichos)
def _finish(name, bm, color):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    o = H.new_obj(name, H.mesh_from_bm(name, bm), "default", "none")
    if callable(color):
        H.paint(o, color)
    else:
        H.set_color(o, color)
    return o

def _angles(segs):
    return [2 * math.pi * (i + 0.5) / segs for i in range(segs)]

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
        rs.append([bm.verts.new(p + u * ru * math.cos(a) + v * rv * math.sin(a)) for a in _angles(segs)])
    for a, b in zip(rs, rs[1:]):
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(rs[0]); bm.faces.new(rs[-1])
    return _finish(name, bm, color)

def _rot(rot):
    return Matrix.Rotation(math.radians(rot[2]), 4, 'Z') @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y') \
        @ Matrix.Rotation(math.radians(rot[0]), 4, 'X')

def box(name, loc, size, color, rot=(0, 0, 0), bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bm.transform(Matrix.Diagonal((size[0], size[1], size[2], 1)))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=1, affect='EDGES')
    bm.transform(Matrix.Translation(loc) @ _rot(rot))
    return _finish(name, bm, color)

def join(name, pieces):
    """Junta varias pecas numa parte so (mantem os UVs da paleta)."""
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
        bpy.data.meshes.remove(m)
    return H.new_obj(name, me, "default", "none")

# Medidas em metros. O perfil de referencia tem testa baixa, nuca quase reta
# e peito bem alto. A gola penetra na base arredondada da cabeca ao girar.
NECK = (0, .011, .623)
SHOULDER = (.115, -.016, .479)
ANKLE = (.066, .020, .041)
BEAK_TIP = (0, .184, .744)
COLO = (0, .153, .277)

def section_mesh(name, rows, color):
    """Liga secoes transversais com a mesma quantidade de vertices."""
    bm = bmesh.new()
    rings = [[bm.verts.new(p) for p in row] for row in rows]
    for lo, hi in zip(rings, rings[1:]):
        for i in range(len(lo)):
            bm.faces.new((lo[i-1], lo[i], hi[i], hi[i-1]))
    bm.faces.new(rings[0])
    bm.faces.new(rings[-1])
    return _finish(name, bm, color)

def build_corpo():
    # z, meia largura, frente, costas, abertura do peito branco em cada lado
    profile = [
        (.006, .082, .080, -.086, 121),
        (.045, .106, .097, -.113, 120),
        (.137, .130, .127, -.135, 116),
        (.268, .148, .153, -.145, 112),
        (.375, .145, .151, -.136, 108),
        (.463, .130, .134, -.117, 100),
        (.540, .101, .114, -.087,  79),
        (.586, .092, .105, -.080,  57),
        (.627, .087, .100, -.076,  38),
        (.646, .066, .080, -.056,  38),
    ]
    rows = []
    for z, width, front, back, edge in profile:
        # Quatro paineis de cada lado da divisao, para nao formar degraus.
        half = [edge*i/4 for i in range(4)] + [edge+(180-edge)*i/4 for i in range(5)]
        row = []
        for i in range(-8, 8):
            a = math.copysign(math.radians(half[abs(i)]), i)
            h = z
            if z == .627:
                h -= .015 * (max(0, 1 - abs(abs(i)-4)/4))**2
            if z == .006:
                h += .021 * max(0, math.cos(a))
            row.append((width*math.sin(a), (front+back)/2 + (front-back)/2*math.cos(a), h))
        rows.append(row)
    def plumage(c, n, f):
        level, panel = divmod(f.index, 16)
        if level < 8 and 5 <= panel <= 12:
            return WHITE
        return INK
    body = section_mesh("peito", rows, plumage)
    # Leque baixo, com as pontas das retrizes quase tocando o chao.
    tail = []
    for s in (-1, 0, 1):
        tail.append(tube("cauda", [(s*.032,-.077,.069), (s*.047,-.160,.032),
                                   (s*.062,-.265+.035*abs(s),.012)],
                         [(.057,.044),(.044,.028),(.009,.005)], 4, INK if s else SLATE))
    return join("corpo", [body] + tail)

def build_cabeca():
    profile = [(.560,.047,.052,-.034), (.589,.073,.084,-.064),
               (.625,.084,.094,-.073), (.661,.090,.112,-.074),
               (.697,.088,.131,-.066), (.724,.076,.130,-.046),
               (.742,.051,.114,-.012), (.750,.027,.095,.042)]
    angles = [math.radians(a) for a in (-155,-130,-100,-70,-35,0,35,70,100,130,155,180)]
    rows = [[(w*math.sin(a), (fr+bk)/2+(fr-bk)/2*math.cos(a), z)
             for a in angles] for z,w,fr,bk in profile]
    head = section_mesh("nuca", rows, INK)
    # Duas mandibulas em uma so malha. Friso salmao entre as bordas escuras.
    rows = []
    for y,z,w,h in [(.093,.694,.035,.028), (.155,.730,.017,.014), (BEAK_TIP[1],BEAK_TIP[2],.004,.003)]:
        rows.append([(x*w, y, z+t*h) for x,t in
                     [(0,1),(.84,.62),(1,.05),(.96,-.43),(0,-1),
                      (-.96,-.43),(-1,.05),(-.84,.62)]])
    def mandible(c,n,f):
        if f.index < 8 and f.index % 8 in (3,6):
            return CORAL
        return SLATE if n.z > .4 else BLACK
    beak = section_mesh("bico_escuro", rows, mandible)
    return join("cabeca", [head,beak])

def eye_frame(head, s):
    # O aro e a piscada usam a mesma tangente, inclusive com a cabeca inclinada.
    start = Vector((s*.22,.171,.692))
    hit, p, normal, _ = head.ray_cast(start, Vector((-s,-.62,0)).normalized())
    assert hit
    side = Vector((normal.y,-normal.x,0)).normalized()
    return p, side, side.cross(normal).normalized(), normal

def build_eyes(head):
    eyes, crosses = [], []
    for s in (-1,1):
        p, side, up, n = eye_frame(head, s)
        def point(x,y,d):
            return p + side*x + up*y + n*d
        # Aro facetado branco, pupila preta e um reflexo quadrado.
        rings = [[point(r*math.cos(a),r*math.sin(a),depth) for a in _angles(8)]
                 for r,depth in [(.018,-.003),(.017,.003),(.012,.0045)]]
        eye = section_mesh("aro", rings, lambda c,n,f: BLACK if f.index == 17 else WHITE)
        eyes.append(eye)
        basis = Matrix((side,up,n)).transposed().to_4x4()
        bm = bmesh.new()
        bm.faces.new([bm.verts.new(point(x,y,.0053)) for x,y in
                      [(0,.002),(.006,.002),(.006,.008),(0,.008)]])
        eyes.append(_finish("reflexo", bm, WHITE))
        for a in (-45,45):
            cross = box("xis", (0,0,0), (.044,.008,.007), WHITE, rot=(0,0,a))
            cross.data.transform(Matrix.Translation(point(0,0,.002)) @ basis)
            crosses.append(cross)
    return join("olhos",eyes), join("olhos_x",crosses)

def build_asa(s):
    # Ombro embutido, bordo de ataque longo e ponta curvada para tras.
    # O jogo ja abre as asas em oito graus na pose de descanso.
    shape = [(.108,-.012,.494,.030,.017),(.136,-.021,.434,.052,.022),
             (.150,-.043,.342,.049,.020),(.146,-.061,.245,.040,.016),
             (.138,-.079,.166,.025,.012),(.131,-.097,.126,.005,.005)]
    def wing(c,n,f):
        if n.x*s < -.55:
            return WHITE
        return SLATE if n.y < -.6 else INK
    return tube("asa_d" if s>0 else "asa_e", [(s*x,y,z) for x,y,z,w,d in shape],
                [(w,d) for x,y,z,w,d in shape], 6, wing, up=(1,0,0))

def build_pe(s):
    # Palma achatada em tres pontas, unida pelas membranas entre os dedos.
    x,y,_ = ANKLE
    foot = [tube("tornozelo", [(0,-.005,.067),(0,.002,.019)], [.030,.025], 6, SALMON)]
    outline = [(-.033,-.033),(-.043,.046),(-.058,.127),(-.044,.134),
               (-.022,.115),(-.009,.152),(.009,.152),(.022,.115),
               (.044,.134),(.058,.127),(.043,.046),(.033,-.033)]
    rows = [[(a,b,.0) for a,b in outline],
            [(a,b,.012 if b>.1 else .023) for a,b in outline],
            [(a*.66,.045+b*.34,.034) for a,b in outline]]
    foot.append(section_mesh("palma", rows, lambda c,n,f: PEACH if n.z>.2 else SALMON))
    for i in (-1,0,1):
        tip = .151 if not i else .130
        foot.append(tube("unha", [(i*.049,tip-.009,.011),(i*.057,tip+.019,.004)],
                         [(.010,.008),(.003,.003)], 3, SLATE))
    rot = Matrix.Translation((x*s,y,0)) @ Matrix.Rotation(math.radians(-10*s),4,'Z')
    for part in foot:
        part.data.transform(rot)
    return join("pe_d" if s>0 else "pe_e",foot)

# ---------------------------------------------------------------- cena
H.clear_scene()
head = build_cabeca()
parts = [build_corpo(), head, *build_eyes(head),
         build_asa(-1), build_asa(1), build_pe(-1), build_pe(1)]
H.marker("piv_cabeca", tuple(NECK))
H.marker("piv_asa_e", (-SHOULDER[0], SHOULDER[1], SHOULDER[2]))
H.marker("piv_asa_d", SHOULDER)
H.marker("piv_pe_e", (-ANKLE[0], ANKLE[1], ANKLE[2]))
H.marker("piv_pe_d", ANKLE)
H.marker("bico", BEAK_TIP)
H.marker("colo", COLO)
H.export_model(OUT, objects=parts, axis="world")

# ---------------------------------------------------------------- validacao (le o arquivo gravado)
d = json.load(open(OUT, encoding="utf-8"))
need_parts = ["corpo", "cabeca", "olhos", "olhos_x", "asa_e", "asa_d", "pe_e", "pe_d"]
need_marks = ["piv_cabeca", "piv_asa_e", "piv_asa_d", "piv_pe_e", "piv_pe_d", "bico", "colo"]
names = [p["name"] for p in d["parts"]]
total = 0
for p in d["parts"]:
    nt = len(p["t"]) // 3
    total += nt
    ys = p["v"][1::3]
    print(f"[pinguim] parte {p['name']:8s} {nt:4d} tris  mat={p['material']} col={p['collider']}  y(unity) {min(ys):.3f}..{max(ys):.3f}")
print(f"[pinguim] total {total} tris")
print("[pinguim] partes OK" if names == need_parts else f"[pinguim] ERRO partes: {names}")
miss = [m for m in need_marks if m not in d["markers"]]
print("[pinguim] marcadores OK" if not miss else f"[pinguim] ERRO marcadores faltando: {miss}")
assert names == need_parts and not miss and 500 <= total <= 1200
assert d["bounds"]["min"][1] == 0 and d["bounds"]["max"][1] == .75
for m in need_marks:
    if m in d["markers"]:
        print(f"[pinguim] marcador {m:10s} pos(unity)={d['markers'][m]['pos']}")
print(f"[pinguim] bounds {d['bounds']}  (altura = {d['bounds']['max'][1] - d['bounds']['min'][1]:.3f} m, chao y={d['bounds']['min'][1]:.4f})")

# ---------------------------------------------------------------- previa: le o .htfm + boneco do jogo ao lado
H.clear_scene()
mat = H.palette_material()

def mk(name, verts, faces, uv):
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

def load_critter(skip):
    objs = []
    for p in d["parts"]:
        if p["name"] in skip:
            continue
        v, t = p["v"], p["t"]
        n = len(v) // 3
        objs.append(mk(p["name"], [(v[3 * i], v[3 * i + 2], v[3 * i + 1]) for i in range(n)],
                       [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)], p["uv"]))
    return objs

def load_ref(name):
    r = json.load(open(os.path.join(ROOT, "blender", "ref", name + ".json"), encoding="utf-8"))
    v, t = r["v"], r["t"]
    n = len(v) // 3
    return mk(name, [(v[3 * i], -v[3 * i + 1], v[3 * i + 2]) for i in range(n)],
              [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)], r["uv"])

def group(objs, x, rotz):
    root = bpy.data.objects.new("root", None)
    bpy.context.scene.collection.objects.link(root)
    for o in objs:
        o.parent = root
    root.location = (x, 0, 0)
    root.rotation_euler = (0, 0, math.radians(rotz))
    return root

# camera em -Y olhando para +Y: girar 180 = de frente
group([load_ref("Character"), load_ref("CharacterHead")], 0.0, 180)
group(load_critter({"olhos_x"}), 0.95, 180)          # frente
group(load_critter({"olhos_x"}), 1.58, 180 + 38)     # 3/4
group(load_critter({"olhos_x"}), 2.22, 90)           # perfil (olhando para a esquerda da imagem)
group(load_critter({"olhos"}), 2.86, 180)            # desmaiado (olhos_x visiveis), so para conferir
bpy.context.view_layer.update()

sc = bpy.context.scene
bg = (0.62, 0.68, 0.72)
cd = bpy.data.cameras.new("cam"); cd.type = 'ORTHO'
cam = bpy.data.objects.new("cam", cd); sc.collection.objects.link(cam)
W, Hh = 3.85, 1.62
cx, cz = 1.21, 0.70
el = math.radians(8)
cam.location = (cx, -30 * math.cos(el), cz + 30 * math.sin(el))
cam.rotation_euler = (math.radians(90) - el, 0, 0)
cd.ortho_scale = W
sc.camera = cam
sc.render.engine = 'BLENDER_WORKBENCH'
sh = sc.display.shading
sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_shadows = False; sh.show_cavity = True; sh.cavity_type = 'WORLD'
sh.background_type = 'VIEWPORT'; sh.background_color = bg
sc.world = sc.world or bpy.data.worlds.new("w")
sc.world.use_nodes = False
sc.world.color = bg
sc.render.resolution_x, sc.render.resolution_y = int(W * 440), int(Hh * 440)
sc.render.resolution_percentage = 100
sc.render.filepath = PREV
sc.view_settings.view_transform = 'Standard'
bpy.ops.render.render(write_still=True)
print("[pinguim] previa:", PREV)

# Verifica as rotacoes sobre os marcadores lidos do arquivo, como em PenguinLife.
def pose(x, view, opening=8, yaw=0, pitch=0, dead=False, kick=0, swim=False):
    objects = load_critter({"olhos" if dead else "olhos_x"})
    def turn(axis, angle):
        return Matrix.Rotation(math.radians(-angle), 4, axis)
    for o in objects:
        name = o.name.split(".")[0]
        key = "cabeca" if name.startswith("olhos") else name
        if key == "corpo":
            continue
        px,pz,py = d["markers"]["piv_"+key]["pos"]
        pivot = Matrix.Translation((px,py,pz))
        sign = 1 if px>0 else -1
        if key == "cabeca":
            r = turn('Z',yaw) @ turn('X',pitch)
        elif key.startswith("asa"):
            r = turn('Y',sign*opening)
        else:
            r = turn('X',sign*kick + (60 if swim else 0))
        o.data.transform(pivot @ r @ pivot.inverted())
    if swim:
        pivot = Matrix.Translation((0,0,.375))
        for o in objects:
            o.data.transform(pivot @ turn('X',80) @ pivot.inverted())
    return group(objects,x,view)

def sheet(filename, width, center, elev=6, pixels=1680):
    for o in sc.objects:
        if o.type == 'MESH':
            o.hide_render = o.parent not in current
    el = math.radians(elev)
    cam.location = (center,-30*math.cos(el),.38+30*math.sin(el))
    cam.rotation_euler = (math.pi/2-el,0,0)
    cd.ortho_scale = width
    sc.render.resolution_x, sc.render.resolution_y = pixels, round(pixels*.98/width)
    sc.render.filepath = os.path.join(os.path.dirname(PREV),filename)
    bpy.ops.render.render(write_still=True)

current = [pose(0,90), pose(.59,180), pose(1.19,215,pitch=10)]
sheet("pinguim_geleira.png",1.86,.61)
current = [pose(0,180,80,75,40,kick=22),pose(.89,170,1.6,-12,-15,dead=True),
           pose(1.45,25,18,50,-40),pose(2.18,90,28,0,-70,swim=True)]
sheet("pinguim_poses.png",3.42,1.08,12,2000)
