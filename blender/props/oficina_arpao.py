"""Bancada da Oficina do Arpao (1.2.1): mesa de madeira com morsa, rolo de corda, ponta de arpao e placa.
Uso: blender --background --factory-startup --python oficina_arpao.py
Saida: assets/models/prop_oficina_arpao.htfm (axis="world") e build/previews/prop_oficina_arpao.png.
Blender: frente da bancada para -Y (o jogador fica em -Y), Z para cima, origem no chao no meio da bancada.
"""
import sys
sys.dont_write_bytecode = True
import bpy, bmesh, math, os
from mathutils import Matrix
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import htflib as H

ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, "assets", "models", "prop_oficina_arpao.htfm")
PREV = os.path.join(ROOT, "build", "previews", "prop_oficina_arpao.png")
MADEIRA, MADEIRA_E, FERRO, CORDA, BRONZE, PLACA = "#8a5a12", "#5a3a10", "#3a3a40", "#d8c08a", "#c98d1c", "#f4e2c8"


def box(name, c, s, color, bevel=0.01, rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bm.transform(Matrix.Diagonal((s[0], s[1], s[2], 1)))
    if bevel:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=1, affect='EDGES')
    o = H.new_obj(name, H.mesh_from_bm(name, bm), "default", "none")
    H.set_color(o, color)
    o.location = c
    o.rotation_euler = [math.radians(a) for a in rot]
    return o


def ring(name, r, tube, c, color, segs=14, axis="z"):
    bm = bmesh.new()
    loops = []
    for i in range(segs):
        a = 2 * math.pi * i / segs
        ca, sa = math.cos(a), math.sin(a)
        q = []
        for rr, dz in ((r - tube, -tube), (r + tube, -tube), (r + tube, tube), (r - tube, tube)):
            q.append(bm.verts.new((rr * ca, rr * sa, dz)))
        loops.append(q)
    for i in range(segs):
        a, b = loops[i], loops[(i + 1) % segs]
        for k in range(4):
            bm.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    o = H.new_obj(name, H.mesh_from_bm(name, bm), "default", "none")
    H.set_color(o, color)
    o.location = c
    if axis == "y":
        o.rotation_euler = (math.radians(90), 0, 0)
    return o


def bancada():
    p = [box("tampo", (0, 0, 0.82), (1.2, 0.55, 0.06), MADEIRA)]
    for x in (-0.54, 0.54):
        for y in (-0.22, 0.22):
            p.append(box(f"perna{x}{y}", (x, y, 0.4), (0.07, 0.07, 0.8), MADEIRA_E))
    p.append(box("trave", (0, 0.22, 0.18), (1.1, 0.05, 0.06), MADEIRA_E))
    p.append(box("prateleira", (0, 0, 0.2), (1.1, 0.45, 0.03), MADEIRA_E))
    # morsa na ponta esquerda
    p += [box("morsa_base", (-0.42, -0.12, 0.88), (0.16, 0.14, 0.06), FERRO),
          box("morsa_a", (-0.47, -0.12, 0.96), (0.04, 0.12, 0.12), FERRO),
          box("morsa_b", (-0.37, -0.12, 0.96), (0.04, 0.12, 0.12), FERRO),
          box("morsa_fuso", (-0.42, -0.22, 0.95), (0.02, 0.12, 0.02), FERRO, 0.004)]
    # rolo de corda e ponta de arpao no tampo
    for k in range(3):
        p.append(ring(f"corda{k}", 0.11, 0.022, (0.18, 0.06, 0.875 + 0.04 * k), CORDA))
    p += [box("haste", (0.0, -0.14, 0.87), (0.5, 0.025, 0.025), FERRO, 0.004),
          box("ponta", (0.28, -0.14, 0.87), (0.09, 0.07, 0.015), BRONZE, 0.004, rot=(0, 0, 45)),
          box("farpa_e", (0.21, -0.17, 0.87), (0.07, 0.015, 0.012), BRONZE, 0.003, rot=(0, 0, 35)),
          box("farpa_d", (0.21, -0.11, 0.87), (0.07, 0.015, 0.012), BRONZE, 0.003, rot=(0, 0, -35))]
    # placa pendurada na frente
    p += [box("placa", (0.32, -0.285, 0.66), (0.34, 0.02, 0.16), PLACA, 0.006),
          box("placa_borda", (0.32, -0.29, 0.66), (0.38, 0.012, 0.2), MADEIRA_E, 0.004),
          box("placa_risco1", (0.32, -0.298, 0.69), (0.24, 0.006, 0.02), MADEIRA_E, 0.002),
          box("placa_risco2", (0.32, -0.298, 0.64), (0.18, 0.006, 0.02), MADEIRA_E, 0.002)]
    bpy.ops.object.select_all(action='DESELECT')
    for o in p:
        o.select_set(True)
    bpy.context.view_layer.objects.active = p[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = "bancada"
    o["htf_mat"] = "default"
    o["htf_col"] = "box"
    return o


if __name__ == "__main__":
    H.clear_scene()
    o = bancada()
    H.export_model(OUT, objects=[o], axis="world")
    H.render_preview(PREV, target=(0, 0, 0.6), dist=2.6, elev=22, azim=-120, size=(1000, 700), lens=40, water=False)
    print("[oficina] ok")
