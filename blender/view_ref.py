"""Renderiza malhas originais do jogo (blender/ref/*.json) para estudar o estilo e os eixos.
Uso: blender --background --factory-startup --python view_ref.py -- <saida.png> <malha> [<malha> ...]
Espaco da malha Unity (x,y,z) -> Blender (x,-y,z) (espelho; inverte o giro dos triangulos)."""
import bpy, json, math, os, sys
from mathutils import Vector
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import htflib as H

args = sys.argv[sys.argv.index("--") + 1:]
out, names = args[0], args[1:]
H.clear_scene()
REF = os.path.join(H.HERE, "ref")

def load(name):
    d = json.load(open(os.path.join(REF, name + ".json"), encoding="utf-8"))
    v, t, uv = d["v"], d["t"], d["uv"]
    n = len(v) // 3
    me = bpy.data.meshes.new(name)
    me.from_pydata([(v[3 * i], -v[3 * i + 1], v[3 * i + 2]) for i in range(n)], [],
                   [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)])
    uvl = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        for li in poly.loop_indices:
            vi = me.loops[li].vertex_index
            uvl.data[li].uv = (uv[2 * vi], uv[2 * vi + 1])
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o, d

x = 0.0
objs = []
for nm in names:
    o, d = load(nm)
    size = max(d["bounds"]["max"][i] - d["bounds"]["min"][i] for i in range(3))
    s = 1.0 / size
    o.scale = (s, s, s)
    o.location = (x, 0, 0)
    x += 1.4
    objs.append(o)
# eixos de referencia: vermelho +X, verde +Y(blender), azul +Z
for i, (axis, col) in enumerate([((1, 0, 0), "#e03030"), ((0, 1, 0), "#30c030"), ((0, 0, 1), "#3050e0")]):
    c = H.prim("cyl", f"ax{i}", loc=Vector(axis) * 0.3 + Vector((-1.2, 0, 0)), radius=0.03, depth=0.6, color=col)
    c.rotation_euler = Vector(axis).to_track_quat('Z', 'Y').to_euler()
H.render_preview(out, target=(x / 2 - 0.9, 0, 0), dist=x * 1.1 + 2, elev=25, azim=-60, size=(1800, 700), lens=50, water=False)
