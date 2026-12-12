"""Folha de conferencia: le os .htfm EXPORTADOS (valida a exportacao) e renderiza todos juntos em 3 angulos.
Linha 1: perfil (lado). Linha 2: de frente/3-4. Linha 3: de cima.
Uso: blender --background --factory-startup --python qa_sheet.py -- <saida.png> <arquivo.htfm> [...]
"""
import bpy, json, math, os, sys
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import htflib as H

args = sys.argv[sys.argv.index("--") + 1:]
out, files = os.path.abspath(args[0]), [os.path.abspath(f) for f in args[1:]]
H.clear_scene()
mat = H.palette_material()
glowmat = bpy.data.materials.new("glow"); glowmat.use_nodes = True

def load(path):
    d = json.load(open(path, encoding="utf-8"))
    axis = d.get("axis", "world")
    objs = []
    for p in d["parts"]:
        v, t, uv = p["v"], p["t"], p["uv"]
        n = len(v) // 3
        if axis == "mesh":
            verts = [(v[3 * i], -v[3 * i + 1], v[3 * i + 2]) for i in range(n)]
        else:
            verts = [(v[3 * i], v[3 * i + 2], v[3 * i + 1]) for i in range(n)]
        faces = [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)]
        me = bpy.data.meshes.new(p["name"])
        me.from_pydata(verts, [], faces)
        uvl = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li in poly.loop_indices:
                vi = me.loops[li].vertex_index
                uvl.data[li].uv = (uv[2 * vi], uv[2 * vi + 1])
        me.materials.append(mat)
        o = bpy.data.objects.new(p["name"], me)
        bpy.context.scene.collection.objects.link(o)
        objs.append(o)
    # agrupa num pai e normaliza
    root = bpy.data.objects.new(os.path.basename(path), None)
    bpy.context.scene.collection.objects.link(root)
    for o in objs:
        o.parent = root
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    ctr = (mn + mx) / 2
    size = max(mx - mn)
    for o in objs:
        o.location -= ctr
    return root, size, objs

entries = [load(f) for f in files]
cell = 1.3
views = [(0, 0, 0), (0, 0, math.radians(-60)), (math.radians(80), 0, 0)]  # lado, 3/4 frente, cima
for col, (root, size, objs) in enumerate(entries):
    for row, rot in enumerate(views):
        r = root if row == 0 else root.copy()
        if row:
            bpy.context.scene.collection.objects.link(r)
            for o in objs:
                c = o.copy(); c.parent = r
                bpy.context.scene.collection.objects.link(c)
        s = 1.0 / size
        r.scale = (s, s, s)
        r.rotation_euler = rot
        r.location = (col * cell, 0, -row * cell)
ncols = len(entries)
cam_data = bpy.data.cameras.new("cam"); cam_data.type = 'ORTHO'
cam_data.ortho_scale = max(ncols * cell, 3 * cell * (1800 / 1100)) * 1.02
cam = bpy.data.objects.new("cam", cam_data); bpy.context.scene.collection.objects.link(cam)
cam.location = ((ncols - 1) * cell / 2, -20, -cell)
cam.rotation_euler = (math.radians(90), 0, 0)
sc = bpy.context.scene
sc.camera = cam
sc.render.engine = 'BLENDER_WORKBENCH'
sh = sc.display.shading
sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_shadows = False; sh.show_cavity = True; sh.cavity_type = 'WORLD'
sc.render.resolution_x = 1800
sc.render.resolution_y = max(400, int(1800 * 3 / max(ncols, 3)))
sc.render.filepath = out
sc.view_settings.view_transform = 'Standard'
bpy.ops.render.render(write_still=True)
print("[qa]", out)
