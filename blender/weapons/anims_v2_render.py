"""Previas das animacoes (Blender Workbench): deforma as malhas com skinning de verdade (animlib) e renderiza
tiras de quadros. Usado por anims_v2.py."""
import bpy, json, math, os, sys
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(ROOT, "blender"))
import htflib as H
import animlib as A

REF = os.path.join(ROOT, "blender", "ref")
_hands = None


def hands():
    global _hands
    if _hands is None:
        _hands = [A.load_ref_skin(os.path.join(REF, "LeftHand.json")), A.load_ref_skin(os.path.join(REF, "RightHand.json"))]
    return _hands


def u2b(v):
    """Unity (x,y,z) -> Blender (x,z,y)."""
    v = np.asarray(v, float)
    return v[..., [0, 2, 1]]


class Stage:
    """Cena com as malhas (arma + maos + extras estaticos); pose() atualiza os vertices."""

    def __init__(self, skins, with_hands=True, hand_uv=None):
        H.clear_scene()
        self.items = []
        self.mat = H.palette_material()
        allsk = list(skins) + (hands() if with_hands else [])
        for k, sk in enumerate(allsk):
            me = bpy.data.meshes.new(f"sk{k}")
            me.from_pydata([tuple(p) for p in u2b(sk.v)], [], [(int(a), int(c), int(b)) for a, b, c in sk.t])
            uvl = me.uv_layers.new(name="UVMap")
            if sk.uv is not None:
                li = np.array([l.vertex_index for l in me.loops])
                uvl.data.foreach_set("uv", sk.uv[li].reshape(-1))
            me.materials.append(self.mat)
            o = bpy.data.objects.new(me.name, me)
            bpy.context.scene.collection.objects.link(o)
            self.items.append((sk, o))

    def pose(self, P):
        pts = []
        for sk, o in self.items:
            v = u2b(sk.deform(P))
            o.data.vertices.foreach_set("co", v.reshape(-1))
            o.data.update()
            pts.append(v)
        return pts

    def add_static(self, verts_unity, tris, uv, name="extra"):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(p) for p in u2b(verts_unity)], [], [(int(a), int(c), int(b)) for a, b, c in tris])
        uvl = me.uv_layers.new(name="UVMap")
        li = np.array([l.vertex_index for l in me.loops])
        uvl.data.foreach_set("uv", np.asarray(uv, float).reshape(-1, 2)[li].reshape(-1))
        me.materials.append(self.mat)
        o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
        return o


def setup_render(size, transparent=False):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'
    sh.show_shadows = False
    sh.show_cavity = True; sh.cavity_type = 'BOTH'
    sh.show_object_outline = True
    sh.object_outline_color = (0.12, 0.12, 0.14)
    sc.display.render_aa = '5'
    sc.render.film_transparent = True
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.resolution_percentage = 100


def camera(eye, target, fov=50.0, ortho=None, up=(0, 1, 0)):
    """eye/target em Unity (espaco holder). fov vertical em graus; ortho = altura visivel em metros."""
    sc = bpy.context.scene
    for o in [o for o in sc.objects if o.name.startswith("_cam")]:
        bpy.data.objects.remove(o, do_unlink=True)
    cd = bpy.data.cameras.new("_cam"); cd.clip_start = 0.01; cd.clip_end = 100
    cam = bpy.data.objects.new("_cam", cd); sc.collection.objects.link(cam)
    e, t = Vector(u2b(eye)), Vector(u2b(target))
    cam.location = e
    d = (t - e).normalized()
    upb = Vector(u2b(up))
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler() if abs(d.dot(upb)) > 0.999 else _look(d, upb)
    if ortho:
        cd.type = 'ORTHO'; cd.ortho_scale = ortho; cd.sensor_fit = 'VERTICAL'
    else:
        cd.sensor_fit = 'VERTICAL'; cd.sensor_height = 24.0
        cd.lens = 12.0 / math.tan(math.radians(fov) / 2)
    sc.camera = cam
    return cam


def _look(d, up):
    z = -d
    x = up.cross(z).normalized()
    y = z.cross(x)
    m = Matrix((x, y, z)).transposed()
    return m.to_euler()


def render(path):
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
