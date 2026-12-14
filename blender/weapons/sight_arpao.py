"""Alca de mira propria do Arpao (1.2.0): mira traseira de anel (peep) e mira dianteira com tunel e conta brilhante.
Uso: blender --background --factory-startup --python sight_arpao.py
Saida: assets/models/sight_arpao_tras.htfm, sight_arpao_frente.htfm (axis="world") e build/previews/sight_arpao.png.

Blender: linha de visada no eixo +Y (vira +Z no Unity), Z para cima. A ORIGEM de cada peca fica EXATAMENTE na linha de
visada (centro do anel traseiro / ponta da conta dianteira): o plugin poe as duas origens sobre a mesma reta e alinha essa
reta com o centro da tela. Medidas para um arpao de 1 m; o plugin escala pelo comprimento real do arpao.
As pernas descem bastante (ate z = -0.07): o que sobrar fica escondido dentro do cano.
"""
import sys
sys.dont_write_bytecode = True
import bpy, bmesh, math, os
from mathutils import Vector, Matrix
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import htflib as H

ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, "assets", "models")
PREV = os.path.join(ROOT, "build", "previews", "sight_arpao.png")

BRONZE, BRONZE_D, DARK, BEAD = "#c98d1c", "#8a5a12", "#141414", "#7dfc6a"


def ring(name, r, tube, depth, segs, color, z=0.0, y=0.0):
    """Anel facetado (secao quadrada) em volta do eixo Y: visto de tras e um circulo."""
    bm = bmesh.new()
    loops = []
    for i in range(segs):
        a = 2 * math.pi * i / segs
        c, s = math.cos(a), math.sin(a)
        quad = []
        for rr, dy in ((r - tube, -depth / 2), (r + tube, -depth / 2), (r + tube, depth / 2), (r - tube, depth / 2)):
            quad.append(bm.verts.new((rr * c, y + dy, z + rr * s)))
        loops.append(quad)
    for i in range(segs):
        a, b = loops[i], loops[(i + 1) % segs]
        for k in range(4):
            k2 = (k + 1) % 4
            bm.faces.new((a[k], a[k2], b[k2], b[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    o = H.new_obj(name, H.mesh_from_bm(name, bm), "default", "none")
    H.set_color(o, color)
    return o


def box(name, center, size, color, bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bm.transform(Matrix.Diagonal((size[0], size[1], size[2], 1)))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=1, affect='EDGES')
    bm.transform(Matrix.Translation(center))
    o = H.new_obj(name, H.mesh_from_bm(name, bm), "default", "none")
    H.set_color(o, color)
    return o


def join(name, pieces, mat="default"):
    bpy.ops.object.select_all(action='DESELECT')
    for p in pieces:
        p.select_set(True)
    bpy.context.view_layer.objects.active = pieces[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if len(pieces) > 1:
        bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name
    o["htf_mat"] = mat
    o["htf_col"] = "none"
    return o


def traseira():
    """Anel de mira (peep) com duas orelhas de protecao e um pe largo preso no cano."""
    p = [
        ring("t_anel", 0.0115, 0.0035, 0.006, 12, BRONZE),
        box("t_haste", (0, 0, -0.035), (0.007, 0.006, 0.047), BRONZE_D, 0.001),
        box("t_pe", (0, 0, -0.064), (0.03, 0.022, 0.012), BRONZE_D, 0.002),
        box("t_orelha_e", (-0.021, 0, -0.012), (0.005, 0.008, 0.042), BRONZE, 0.001),
        box("t_orelha_d", (0.021, 0, -0.012), (0.005, 0.008, 0.042), BRONZE, 0.001),
        box("t_ponte", (0, 0, -0.034), (0.047, 0.008, 0.006), BRONZE_D, 0.001),
    ]
    return [join("traseira", p)]


def frente():
    """Tunel (anel grande) com um pino fino no meio e a conta brilhante na ponta, na origem."""
    body = [
        ring("f_tunel", 0.019, 0.003, 0.014, 14, BRONZE),
        box("f_pino", (0, 0, -0.019), (0.0035, 0.005, 0.034), DARK),
        box("f_perna_e", (-0.012, 0, -0.033), (0.005, 0.012, 0.03), BRONZE_D, 0.001),
        box("f_perna_d", (0.012, 0, -0.033), (0.005, 0.012, 0.03), BRONZE_D, 0.001),
        box("f_pe", (0, 0, -0.058), (0.03, 0.026, 0.024), BRONZE_D, 0.002),
    ]
    bead = H.prim("ico", "f_conta", loc=(0, 0, -0.0015), radius=0.0032, color=BEAD)
    return [join("frente", body), join("conta", [bead], "glow")]


if __name__ == "__main__":
    H.clear_scene()
    t = traseira()
    H.export_model(os.path.join(OUT, "sight_arpao_tras.htfm"), objects=t, axis="world")
    f = frente()
    H.export_model(os.path.join(OUT, "sight_arpao_frente.htfm"), objects=f, axis="world")
    # previa: as duas pecas na distancia de uso (40 cm), vistas de lado e de tras
    for o in f:
        o.location = (0, 0.4, 0)
    H.render_preview(PREV, target=(0, 0.2, -0.02), dist=0.55, elev=10, azim=-60, size=(1100, 700), lens=50, water=False)
    print("[sight] ok")
