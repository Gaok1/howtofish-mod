import sys, os, math, bpy, bmesh
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import htflib as H
from mathutils import Vector
H.clear_scene()
# ilhota de teste
bm = bmesh.new()
bmesh.ops.create_circle(bm, cap_ends=True, segments=24, radius=6)
me = H.mesh_from_bm("T_ground", bm)
g = H.new_obj("T_ground", me, "level", "mesh")
bpy.context.view_layer.objects.active = g
bm = bmesh.new(); bm.from_mesh(g.data)
bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=3, use_grid_fill=True)
for v in bm.verts:
    r = v.co.length; v.co.z = max(-1.5, 1.2*math.cos(min(r/6,1)*math.pi/2) - 0.4) + 0.15*math.sin(v.co.x*2)*math.cos(v.co.y*2)
bm.to_mesh(g.data); bm.free()
H.paint(g, lambda c,n,f: "#e8d39a" if c.z < 0.35 else "#6fae3c")
# coqueiro
trunk = H.prim("cyl", "P_trunk", loc=(0,0,1.8), depth=3.2, radius=0.18, radius2=0.12, segments=6, color="#8a5a2b", col="box")
for i in range(6):
    a = i*60
    leaf = H.prim("cube", f"F_leaf{i}", size=(1.8,0.45,0.05), loc=(math.cos(math.radians(a))*0.9, math.sin(math.radians(a))*0.9, 3.3), rot=(0,-18,a), mat="windy", color="#3f8f2f")
H.prim("ico", "D_coco", radius=0.16, loc=(0.15,0,3.2), color="#5a3a1a")
H.marker("npc", (2,1,0.5), 90)
H.export_model(os.path.join(H.HERE, "..", "build", "previews", "palm_test.htfm"))
H.render_preview(os.path.join(H.HERE, "..", "build", "previews", "palm_test.png"), target=(0,0,1), dist=14)
