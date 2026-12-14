"""Ajudas do grupo Geleira (salvelino, truta_cristal). Nao mexe no plib: so le os .htfm gravados.

folha_vidro(fid): a mesma folha do kit (peixe do jogo em cima, novo e drip embaixo; perfil, 3/4 e cima), mas
renderizada no EEVEE com a parte `glass` translucida e a `glow` acesa, que e o que se ve no jogo. A folha do kit
(Workbench) pinta tudo opaco: o filme plastico do salvelino e a casca da truta escondem o que esta por baixo.
Saida: build/previews/peixes/<fid>_vidro.png.
"""
import os, math, json
import bpy
from mathutils import Vector
import plib as P

def _materiais():
    pal = P.H.palette_material()
    vidro = bpy.data.materials.new("geleira_vidro")
    vidro.use_nodes = True
    b = vidro.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (0.78, 0.93, 1.0, 1)
    b.inputs["Alpha"].default_value = 0.30
    b.inputs["Roughness"].default_value = 0.10
    vidro.surface_render_method = 'BLENDED'
    vidro.use_backface_culling = False
    luz = bpy.data.materials.new("geleira_luz")
    luz.use_nodes = True
    nt = luz.node_tree
    b = nt.nodes.get("Principled BSDF")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = pal.node_tree.nodes["Image Texture"].image
    tex.interpolation = 'Closest'
    nt.links.new(tex.outputs["Color"], b.inputs["Base Color"])
    nt.links.new(tex.outputs["Color"], b.inputs["Emission Color"])
    b.inputs["Emission Strength"].default_value = 2.0
    return pal, vidro, luz

def _carrega(src, pal, vidro, luz):
    if not src.endswith(".htfm"):
        return P._load_ref(src, pal)
    d = json.load(open(src, encoding="utf-8"))
    objs = []
    for p in d["parts"]:
        v, t = p["v"], p["t"]
        n = len(v) // 3
        m = vidro if p["material"] == "glass" else luz if p["material"] == "glow" else pal
        objs.append(P._mk(p["name"], [(v[3 * i], -v[3 * i + 1], v[3 * i + 2]) for i in range(n)],
                          [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)], p["uv"], m))
    return objs

def folha_vidro(fid, out=None, max_px=2400):
    P.H.clear_scene()
    pal, vidro, luz = _materiais()
    base = json.load(open(os.path.join(P.MODELS, f"fish_{fid}.htfm"), encoding="utf-8"))["base"]
    linhas = [base, os.path.join(P.MODELS, f"fish_{fid}.htfm"), os.path.join(P.MODELS, f"fish_{fid}_drip.htfm")]
    L = P.ref_len(base)
    gap = L * 0.35
    z = 0.0
    for src in linhas:
        rowh = 0.0
        for col, (rx, rz) in enumerate([(0, 0), (12, 38), (90, 0)]):
            objs = _carrega(src, pal, vidro, luz)
            P._group(objs, (col * (L + gap), 0, z), rx, rz)
            bpy.context.view_layer.update()
            zs = [(o.matrix_world @ Vector(c)).z for o in objs for c in o.bound_box]
            rowh = max(rowh, max(zs) - min(zs))
        z -= max(rowh, L * 0.45) + gap
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in bpy.context.scene.objects if o.type == 'MESH' for c in o.bound_box]
    x0, x1 = min(p.x for p in pts) - gap / 2, max(p.x for p in pts) + gap / 2
    z0, z1 = min(p.z for p in pts) - gap / 2, max(p.z for p in pts) + gap / 2
    W, Hh = x1 - x0, z1 - z0
    sc = bpy.context.scene
    cd = bpy.data.cameras.new("cam"); cd.type = 'ORTHO'
    cam = bpy.data.objects.new("cam", cd); sc.collection.objects.link(cam)
    cam.location = ((x0 + x1) / 2, -30, (z0 + z1) / 2)
    cam.rotation_euler = (math.radians(90), 0, 0)
    cd.ortho_scale = max(W, Hh)
    sc.camera = cam
    sc.render.engine = 'BLENDER_EEVEE'
    sc.world = sc.world or bpy.data.worlds.new("w")
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.30, 0.42, 0.55, 1)       # agua fria, para o vidro aparecer
    bg.inputs["Strength"].default_value = 0.9
    sol = bpy.data.objects.new("sol", bpy.data.lights.new("sol", 'SUN'))
    sol.data.energy = 3.0
    sol.rotation_euler = (math.radians(40), math.radians(-20), math.radians(-30))
    sc.collection.objects.link(sol)
    sc.view_settings.view_transform = 'Standard'
    k = max_px / max(W, Hh)
    sc.render.resolution_x, sc.render.resolution_y = int(W * k), int(Hh * k)
    sc.render.resolution_percentage = 100
    out = out or os.path.join(P.PREVIEWS, f"{fid}_vidro.png")
    sc.render.filepath = out
    bpy.ops.render.render(write_still=True)
    print(f"[geleira] folha com vidro: {out}")
    return out
