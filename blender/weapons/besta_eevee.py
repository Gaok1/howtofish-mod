"""Renders de apresentacao da Besta Baleeira com EEVEE (luz, sombra, emissao do glow), fora do pipeline Workbench.
  blender --background --factory-startup --python-exit-code 1 --python blender/weapons/besta_eevee.py
Saida: build/previews/besta_eevee_34.png (3/4 de frente, com maos, pose Idle), besta_eevee_carga.png (meio da carga),
       besta_eevee_virote.png (o virote de perto), besta_eevee_fp.png (camera real do jogo, pose Idle)."""
import bpy, os, sys, math
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(ROOT, "blender"))
import htflib as H
import animlib as A
import anims_v2_render as V
import anims_v2_clips as C
import besta_anims as BA

PREV = os.path.join(ROOT, "build", "previews")


def glow_material():
    m = bpy.data.materials.get("HTF_Glow")
    if m:
        return m
    m = bpy.data.materials.new("HTF_Glow"); m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = bpy.data.images.load(H.PALETTE_PATH, check_existing=True); tex.interpolation = 'Closest'
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
    bsdf.inputs["Emission Strength"].default_value = 3.0
    bsdf.inputs["Roughness"].default_value = 0.35
    return m


def setup_eevee(size):
    sc = bpy.context.scene
    try:
        sc.render.engine = 'BLENDER_EEVEE_NEXT'
    except TypeError:
        sc.render.engine = 'BLENDER_EEVEE'
    sc.eevee.taa_render_samples = 48
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = False
    sc.view_settings.view_transform = 'Standard'
    sc.view_settings.look = 'None'
    world = sc.world or bpy.data.worlds.new("w"); sc.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (0.78, 0.86, 0.92, 1.0); bg.inputs[1].default_value = 0.9
    for o in [o for o in sc.objects if o.type == 'LIGHT']:
        bpy.data.objects.remove(o, do_unlink=True)
    sun = bpy.data.lights.new("sun", 'SUN'); sun.energy = 3.2; sun.color = (1.0, 0.96, 0.88); sun.angle = math.radians(6)
    so = bpy.data.objects.new("sun", sun); sc.collection.objects.link(so)
    so.rotation_euler = (math.radians(52), math.radians(-18), math.radians(35))
    fill = bpy.data.lights.new("fill", 'AREA'); fill.energy = 60; fill.color = (0.70, 0.85, 1.0); fill.size = 3.0
    fo = bpy.data.objects.new("fill", fill); sc.collection.objects.link(fo)
    return so, fo


def place_fill(fo, pos, tgt):
    fo.location = Vector(pos)
    fo.rotation_euler = (Vector(tgt) - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()


def main():
    ctx = BA.make_besta()
    skins, _ = A.load_weapon_skins(os.path.join(ROOT, "assets", "models", "weapon_besta.htfm"))
    st = V.Stage(skins)
    gm = glow_material()
    for sk, o in st.items:
        if sk.material == "glow":
            o.data.materials.clear(); o.data.materials.append(gm)
        for p in o.data.polygons:
            p.use_smooth = False
    game = ctx.views[1]
    shots = [("34", ("Idle", 0.0), (1600, 1000), (-1.35, -0.95, 0.80), (0.0, 0.22, 0.03), 32, True),
             ("carga", ("Fire", 0.82), (1600, 1000), (-1.25, -0.70, 0.55), (0.0, 0.05, 0.04), 32, True),
             ("virote", ("Idle", 0.0), (1600, 1000), (-0.75, 0.05, 0.42), (0.0, 0.50, 0.10), 30, False),
             ("fp", ("Idle", 0.0), (1600, 900), None, None, game["fov"], True)]
    for tag, (clip, t), size, eye, tgt, fov, hands in shots:
        so, fo = setup_eevee(size)
        P = ctx.clips[clip]["pose"](t)
        st.pose(P)
        for sk, o in st.items:
            o.hide_render = (sk not in skins) and not hands
        frame = P.world(ctx.gun) @ A.inv(ctx.B.world(ctx.gun)) @ ctx.PH
        if eye is None:
            V.camera(A.pt(ctx.PH, game["eye"]), A.pt(ctx.PH, game["tgt"]), fov)
            place_fill(fo, V.u2b(A.pt(ctx.PH, game["eye"]) + np.array([-0.6, 0.8, 0.2])), V.u2b(A.pt(frame, (0, 0.2, 0.05))))
        else:
            V.camera(A.pt(frame, eye), A.pt(frame, tgt), fov, up=A.vec(frame, (0, 0, 1)))
            place_fill(fo, V.u2b(A.pt(frame, (-0.9, -0.3, 1.2))), V.u2b(A.pt(frame, tgt)))
        bpy.context.scene.camera.data.clip_start = 0.005
        bpy.context.scene.render.filepath = os.path.join(PREV, f"besta_eevee_{tag}.png")
        bpy.ops.render.render(write_still=True)
        print("[besta] eevee:", bpy.context.scene.render.filepath)


if __name__ == "__main__":
    main()
