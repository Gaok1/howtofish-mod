"""Biblioteca comum dos modelos do Arquipelago Perdido (Blender 4.5, rodar com --background).

Convencoes (valem para TODO modelo do mod):
- Estilo do jogo: low poly, faces de cor chapada. A cor vem da paleta 32x32 do jogo (palette.png): cada face
  aponta o UV para o centro de UM pixel. Use paint(obj, fn) ou set_color(obj, cor) - nunca textura propria.
- Escala: 1 unidade Blender = 1 metro. Nivel do mar = z 0 (o plugin alinha z 0 com a agua do jogo).
-  Z para cima no Blender; a exportacao converte para Unity (Y para cima,
  mao esquerda): unity = (bx, bz, by) e inverte a ordem dos vertices de cada triangulo.
- Cada objeto exportado vira uma "parte" no jogo. Propriedades do objeto (obj["htf_mat"], obj["htf_col"]):
    htf_mat: "level"  terreno/pedra/areia (material Level do jogo)
             "default" props, construcoes, armas, peixes (material Default)
             "windy"  folhagem que balanca com o vento (WindyDecorations)
             "glow"   emissivo (lanternas, cristais, corais brilhantes) - cor da paleta com emissao
    htf_col: "mesh" colisor de malha (chao, construcoes) | "box" caixa | "none" sem colisao
    htf_smooth: True para sombreamento suave (peixes); padrao chapado
- Marcadores: objetos EMPTY com nome "M_<nome>" viram pontos no arquivo (posicao + rotacao Y).
- Formato de saida (.htfm, JSON): ver export_model().
"""
import bpy, bmesh, json, math, os, random
from mathutils import Vector, Matrix, kdtree

HERE = os.path.dirname(os.path.abspath(__file__))
PALETTE_PATH = os.path.join(HERE, "palette.png")

# ---------------------------------------------------------------- paleta
_pal = None

def palette():
    """Lista [(x, y, (r,g,b))] dos 1024 pixels; y=0 e a linha de CIMA da imagem."""
    global _pal
    if _pal is None:
        img = bpy.data.images.load(PALETTE_PATH, check_existing=True)
        w, h = img.size
        px = list(img.pixels)
        _pal = []
        for y in range(h):
            for x in range(w):
                i = ((h - 1 - y) * w + x) * 4  # Blender guarda de baixo para cima
                _pal.append((x, y, (px[i], px[i + 1], px[i + 2])))
    return _pal

def _srgb_to_lin(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4

def hexrgb(h):
    h = h.lstrip('#')
    # a paleta e lida em sRGB (bytes/255), entao a comparacao tambem e em sRGB
    return tuple(int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))

_uv_cache = {}

def uv_for(color):
    """UV (centro do pixel) da cor da paleta mais proxima. color: '#rrggbb' ou (r,g,b) em sRGB 0..1."""
    key = color if isinstance(color, str) else tuple(round(c, 4) for c in color)
    if key in _uv_cache:
        return _uv_cache[key]
    c = hexrgb(color) if isinstance(color, str) else color
    best = min(palette(), key=lambda p: sum((p[2][i] - c[i]) ** 2 for i in range(3)))
    x, y = best[0], best[1]
    uv = ((x + 0.5) / 32.0, 1.0 - (y + 0.5) / 32.0)
    _uv_cache[key] = uv
    return uv

def paint(obj, fn):
    """fn(face_center_world, face_normal_world, face) -> cor. Pinta cada face com um pixel da paleta."""
    me = obj.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    uvl = me.uv_layers.active.data
    mw = obj.matrix_world
    nm = mw.to_3x3().inverted().transposed()
    for f in me.polygons:
        c = fn(mw @ f.center, (nm @ f.normal).normalized(), f)
        u, v = uv_for(c)
        for li in f.loop_indices:
            uvl[li].uv = (u, v)

def set_color(obj, color):
    paint(obj, lambda c, n, f: color)

# ---------------------------------------------------------------- utilidades de modelagem
def new_obj(name, me, mat="default", col="none", parent=None, smooth=False):
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o["htf_mat"] = mat
    o["htf_col"] = col
    o["htf_smooth"] = smooth
    if parent:
        o.parent = parent
    return o

def mesh_from_bm(name, bm):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    return me

def prim(kind, name, size=(1, 1, 1), loc=(0, 0, 0), rot=(0, 0, 0), mat="default", col="none", color=None,
         segments=8, rings=6, depth=1.0, radius=0.5, radius2=None):
    """Primitivas low poly: cube, cyl, cone, sphere, ico, torus."""
    bm = bmesh.new()
    if kind == "cube":
        bmesh.ops.create_cube(bm, size=1.0)
    elif kind == "cyl":
        bmesh.ops.create_cone(bm, cap_ends=True, segments=segments, radius1=radius, radius2=radius if radius2 is None else radius2, depth=depth)
    elif kind == "cone":
        bmesh.ops.create_cone(bm, cap_ends=True, segments=segments, radius1=radius, radius2=0.0 if radius2 is None else radius2, depth=depth)
    elif kind == "sphere":
        bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=rings, radius=radius)
    elif kind == "ico":
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=radius)
    else:
        raise ValueError(kind)
    me = mesh_from_bm(name, bm)
    o = new_obj(name, me, mat, col)
    o.location = loc
    o.rotation_euler = [math.radians(a) for a in rot]
    o.scale = size
    if color:
        set_color(o, color)
    return o

def jitter(obj, amount, seed=0):
    rnd = random.Random(seed)
    for v in obj.data.vertices:
        v.co += Vector((rnd.uniform(-amount, amount), rnd.uniform(-amount, amount), rnd.uniform(-amount, amount)))

def marker(name, loc, rot_y_deg=0.0):
    """Ponto de referencia exportado (NPC, loja, spawn...). rot_y_deg: para onde olha, em graus no plano."""
    e = bpy.data.objects.new("M_" + name, None)
    bpy.context.scene.collection.objects.link(e)
    e.location = loc
    e.rotation_euler = (0, 0, math.radians(rot_y_deg))
    return e

def clear_scene():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for me in list(bpy.data.meshes):
        bpy.data.meshes.remove(me)

# ---------------------------------------------------------------- exportacao
_AXIS = "world"

def _to_unity(v):
    """world: cenario/props/armas (Blender Z-up -> Unity Y-up). mesh: espaco de malha dos modelos originais do
    jogo (peixes, chefes, barco: X comprido, Z para cima) -> (x, -y, z). As duas sao espelhos: o giro inverte."""
    if _AXIS == "mesh":
        return (v[0], -v[1], v[2])
    return (v[0], v[2], v[1])

def _part_data(o, depsgraph, bone_ref=None):
    ev = o.evaluated_get(depsgraph)
    me = ev.to_mesh()
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.transform(o.matrix_world)
    uvl = bm.loops.layers.uv.active
    smooth = bool(o.get("htf_smooth", False))
    verts, norms, uvs, tris = [], [], [], []
    index = {}
    bm.normal_update()
    for f in bm.faces:
        ids = []
        for l in f.loops:
            p = l.vert.co
            n = l.vert.normal if smooth else f.normal
            uv = l[uvl].uv if uvl else (0.5, 0.5)
            key = (round(p.x, 5), round(p.y, 5), round(p.z, 5), round(n.x, 3), round(n.y, 3), round(n.z, 3), round(uv[0], 4), round(uv[1], 4))
            i = index.get(key)
            if i is None:
                i = len(verts)
                index[key] = i
                verts.append(_to_unity(p))
                norms.append(_to_unity(n))
                uvs.append((uv[0], uv[1]))
            ids.append(i)
        tris.append((ids[0], ids[2], ids[1]))  # inverte a ordem: mao direita -> esquerda
    bm.free()
    ev.to_mesh_clear()
    r = lambda x: round(x, 5)
    part = {
        "name": o.name,
        "material": o.get("htf_mat", "default"),
        "collider": o.get("htf_col", "none"),
        "v": [r(c) for v in verts for c in v],
        "n": [round(c, 4) for v in norms for c in v],
        "uv": [round(c, 5) for v in uvs for c in v],
        "t": [i for t in tris for i in t],
    }
    if bone_ref is not None:
        part.update(bone_ref.transfer(verts))
    return part

def export_model(path, objects=None, bone_ref=None, extra=None, axis="world"):
    """Grava o .htfm (JSON). Formato:
    {"version":1, "parts":[{name, material, collider, v:[x,y,z...], n:[...], uv:[u,v...], t:[i...],
                            (opcional) bw:[b0,b1,b2,b3,w0,w1,w2,w3 ...]}],
     "markers":{nome:{"pos":[x,y,z], "rotY":graus}}, "bounds":{min,max}, ...extra}
    Coordenadas em espaco Unity (Y para cima), metros, relativas a origem do Blender."""
    global _AXIS
    _AXIS = axis
    depsgraph = bpy.context.evaluated_depsgraph_get()
    objs = objects if objects is not None else [o for o in bpy.context.scene.objects if o.type == 'MESH' and not o.hide_render]
    parts = [_part_data(o, depsgraph, bone_ref) for o in objs if o.type == 'MESH']
    markers = {}
    for o in bpy.context.scene.objects:
        if o.type == 'EMPTY' and o.name.startswith("M_"):
            p = o.matrix_world.translation
            # angulo no plano: Blender gira em Z (anti-horario visto de cima); Unity gira em Y (horario)
            markers[o.name[2:]] = {"pos": [round(c, 4) for c in _to_unity(p)], "rotY": round(-math.degrees(o.matrix_world.to_euler().z), 2)}
    allv = [p["v"] for p in parts]
    xs = [v[i] for v in allv for i in range(0, len(v), 3)]
    ys = [v[i] for v in allv for i in range(1, len(v), 3)]
    zs = [v[i] for v in allv for i in range(2, len(v), 3)]
    data = {"version": 1, "axis": axis, "parts": parts, "markers": markers,
            "bounds": {"min": [min(xs), min(ys), min(zs)], "max": [max(xs), max(ys), max(zs)]} if xs else None}
    if extra:
        data.update(extra)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, separators=(",", ":"))
    nv = sum(len(p["v"]) // 3 for p in parts)
    nt = sum(len(p["t"]) // 3 for p in parts)
    print(f"[htf] {os.path.basename(path)}: {len(parts)} partes, {nv} vertices, {nt} triangulos, {len(markers)} marcadores")
    return data

# ---------------------------------------------------------------- referencia de ossos (peixes/armas)
class BoneRef:
    """Malha original do jogo (exportada por tools/export_refs.py) para transferir pesos de osso.
    Cada vertice novo copia os pesos do vertice original mais proximo (espaco da malha, Unity)."""

    def __init__(self, ref_json):
        with open(ref_json, encoding="utf-8") as f:
            self.ref = json.load(f)
        v = self.ref["v"]
        self.n = len(v) // 3
        self.kd = kdtree.KDTree(self.n)
        for i in range(self.n):
            self.kd.insert((v[3 * i], v[3 * i + 1], v[3 * i + 2]), i)
        self.kd.balance()

    def transfer(self, verts):
        bw = self.ref["bw"]
        out = []
        for p in verts:
            co, i, d = self.kd.find(p)
            out.extend(bw[8 * i: 8 * i + 8])
        return {"bw": out}

    def import_ghost(self, name="REF"):
        """Coloca a malha original na cena (convertida para Blender) para alinhar o modelo novo."""
        v = self.ref["v"]; t = self.ref["t"]
        me = bpy.data.meshes.new(name)
        verts = [(v[3 * i], v[3 * i + 2], v[3 * i + 1]) for i in range(self.n)]
        faces = [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)]
        me.from_pydata(verts, [], faces)
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)
        o.hide_render = True
        return o

# ---------------------------------------------------------------- previa (sneak peek)
def palette_material():
    m = bpy.data.materials.get("HTF_Palette")
    if m:
        return m
    m = bpy.data.materials.new("HTF_Palette")
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(PALETTE_PATH, check_existing=True)
    tex.interpolation = 'Closest'
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.9
    return m

def render_preview(path, target=(0, 0, 0), dist=40.0, elev=32.0, azim=35.0, size=(1280, 800), lens=35, water=True, water_z=0.0):
    """Renderiza uma previa com o Workbench (rapido, sem GPU). Cores = paleta (textura sem filtro)."""
    sc = bpy.context.scene
    mat = palette_material()
    for o in sc.objects:
        if o.type == 'MESH':
            o.data.materials.clear()
            o.data.materials.append(mat)
    if water and not bpy.data.objects.get("_preview_water"):
        bpy.ops.mesh.primitive_plane_add(size=600, location=(target[0], target[1], water_z))
        w = bpy.context.active_object
        w.name = "_preview_water"
        wm = bpy.data.materials.new("_water"); wm.diffuse_color = (0.08, 0.32, 0.55, 1)
        w.data.materials.append(wm)
        w.color = (0.13, 0.42, 0.62, 1)
    cam_data = bpy.data.cameras.new("_cam"); cam_data.lens = lens; cam_data.clip_end = 2000
    cam = bpy.data.objects.new("_cam", cam_data); sc.collection.objects.link(cam)
    a, e = math.radians(azim), math.radians(elev)
    tv = Vector(target)
    cam.location = tv + Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e))) * dist
    cam.rotation_euler = (tv - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'TEXTURE'
    sh.show_shadows = True
    sh.shadow_intensity = 0.45
    sh.show_cavity = True
    sh.cavity_type = 'WORLD'
    sh.background_type = 'VIEWPORT' if hasattr(sh, 'background_type') else sh.background_type
    sc.world = sc.world or bpy.data.worlds.new("w")
    sc.display.shading.background_type = 'VIEWPORT' if False else sc.display.shading.background_type
    sc.render.film_transparent = False
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.filepath = path
    sc.view_settings.view_transform = 'Standard'
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)
    print(f"[htf] previa: {path}")
