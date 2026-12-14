"""Prateleira de parede da armaria (1.2.1): tabua com duas maos-francesas, no estilo das prateleiras da armaria do jogo.
Uso: blender --background --factory-startup --python prateleira.py
Saida: assets/models/prop_prateleira.htfm (axis="world") e build/previews/prop_prateleira.png.
Blender: comprimento em X (2,4 m), a parede fica em +Y (a tabua sai da parede para -Y), Z para cima. Origem no meio da
tabua, encostada na parede, na altura do TOPO da tabua (onde a arma apoia).
"""
import sys
sys.dont_write_bytecode = True
import bpy, bmesh, os
from mathutils import Matrix
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import htflib as H

ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, "assets", "models", "prop_prateleira.htfm")
PREV = os.path.join(ROOT, "build", "previews", "prop_prateleira.png")
TABUA, ESCURO = "#3e4a44", "#2a2a2a"
L, D, T = 2.4, 0.26, 0.04


def box(name, center, size, color, bevel=0.006):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bm.transform(Matrix.Diagonal((size[0], size[1], size[2], 1)))
    bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=1, affect='EDGES')
    bm.transform(Matrix.Translation(center))
    o = H.new_obj(name, H.mesh_from_bm(name, bm), "default", "none")
    H.set_color(o, color)
    return o


def prateleira():
    p = [box("tabua", (0, -D / 2, -T / 2), (L, D, T), TABUA),
         box("borda", (0, -D + 0.012, 0.012), (L, 0.024, 0.024), TABUA, 0.004)]
    for x in (-L / 2 + 0.25, L / 2 - 0.25):
        p.append(box(f"mao_v{x:+.1f}", (x, -0.015, -0.14), (0.04, 0.03, 0.22), ESCURO, 0.004))
        o = box(f"mao_d{x:+.1f}", (x, -0.1, -0.11), (0.035, 0.2, 0.03), ESCURO, 0.004)
        o.rotation_euler = (0.75, 0, 0)
        p.append(o)
    bpy.ops.object.select_all(action='DESELECT')
    for o in p:
        o.select_set(True)
    bpy.context.view_layer.objects.active = p[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = "prateleira"
    o["htf_mat"] = "default"
    o["htf_col"] = "box"
    return o


if __name__ == "__main__":
    H.clear_scene()
    o = prateleira()
    H.export_model(OUT, objects=[o], axis="world")
    H.render_preview(PREV, target=(0, 0, -0.1), dist=3.2, elev=20, azim=-150, size=(1000, 600), lens=40, water=False)
    print("[prateleira] ok")
