"""Mochila do pescador (1.2.70): tres tamanhos na mesma mochila, um por cima do outro, e a banca da loja.
Uso: python mochila.py   (modulo bpy) ou blender --background --factory-startup --python mochila.py
Saida: assets/models/mochila.htfm       (axis="mesh": espaco da malha do Character, presa no osso Body)
       assets/models/item_mochila.htfm (axis="world": o item na mao e no chao)
       assets/models/prop_mochila.htfm  (axis="world": a banca de madeira com a mochila em cima)
Partes da mochila: n1 (sempre), n2 (media e grande), n3 e n3_luz (so a grande).
Blender: o jogador olha para +Y, as costas dele ficam em -Y, Z para cima, origem nos pes.
"""
import sys
sys.dont_write_bytecode = True
import bpy, bmesh, math, os
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import htflib as H

ROOT = os.path.dirname(os.path.dirname(HERE))
MODELS = os.path.join(ROOT, "assets", "models")
LONA, LONA_E, LONA_C = "#2f8f8a", "#1f6a6c", "#58b5a4"
COURO, COURO_E, LATAO = "#8a4f24", "#5a3218", "#e0b040"
MANTA, MANTA_E, CORDA = "#d8683c", "#a8452a", "#d8c08a"
MADEIRA, MADEIRA_E, PLACA, METAL = "#9a6a30", "#5a3a10", "#f4e2c8", "#4a4a52"
VIDRO, LUZ = "#9fd8e0", "#ffd35a"


def finish(name, bm, color, mat="default"):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    o = H.new_obj(name, H.mesh_from_bm(name, bm), mat, "none")
    H.set_color(o, color) if not callable(color) else H.paint(o, color)
    return o


def box(name, c, s, color, bevel=0.008, segs=1, taper=1.0, rot=(0, 0, 0), mat="default"):
    """Caixa chanfrada; taper < 1 estreita o topo."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bm.transform(Matrix.Diagonal((s[0], s[1], s[2], 1)))
    for v in bm.verts:
        if v.co.z > 0:
            v.co.x *= taper
            v.co.y *= taper
    if bevel:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=segs, affect='EDGES', profile=0.5)
    e = Matrix.Rotation(math.radians(rot[2]), 4, 'Z') @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y') @ Matrix.Rotation(math.radians(rot[0]), 4, 'X')
    bm.transform(Matrix.Translation(c) @ e)
    return finish(name, bm, color, mat)


def cyl(name, a, b, r, color, segs=10, r2=None, mat="default"):
    """Cilindro do ponto a ao ponto b."""
    a, b = Vector(a), Vector(b)
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r, radius2=r if r2 is None else r2, depth=(b - a).length)
    bm.transform(Matrix.Translation((a + b) / 2) @ (b - a).to_track_quat('Z', 'Y').to_matrix().to_4x4())
    return finish(name, bm, color, mat)


def strap(name, path, width, thick, color, side=None):
    """Tira de couro ao longo de um caminho 3D. 'side' e a direcao da largura (padrao X)."""
    side = Vector(side or (1, 0, 0)).normalized()
    pts = [Vector(p) for p in path]
    bm = bmesh.new()
    rings = []
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        n = t.cross(side).normalized()
        s = n.cross(t).normalized()
        rings.append([bm.verts.new(p + s * sx * width / 2 + n * sn * thick / 2) for sx, sn in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    for a, b in zip(rings, rings[1:]):
        for k in range(4):
            bm.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]))
    bm.faces.new(rings[0])
    bm.faces.new(rings[-1])
    return finish(name, bm, color)


def buckle(x, y, z):
    return [box("fivela", (x, y, z), (0.034, 0.012, 0.028), LATAO, 0.003),
            box("fivela_i", (x, y - 0.005, z), (0.016, 0.008, 0.012), COURO_E, 0)]


# fundo da mochila encosta nas costas; BACK e a pele/roupa do boneco nessa altura
BACK = -0.090
W, D, Z0, Z1 = 0.29, 0.155, 0.60, 0.985
CY = BACK - D / 2
FRONT = BACK - D


def nivel1():
    p = [box("corpo", (0, CY, (Z0 + Z1) / 2), (W, D, Z1 - Z0),
             lambda c, n, f: LONA_E if n.z < -0.5 or c.z < Z0 + 0.03 else LONA, 0.034, 2, 0.93)]
    # reforco de couro no fundo
    p.append(box("fundo", (0, CY, Z0 + 0.028), (W + 0.012, D + 0.012, 0.062), COURO, 0.022))
    # aba: sai das costas, passa por cima e desce na frente
    topo = Z1 + 0.006
    aba = [(0, BACK - 0.012, topo - 0.03), (0, BACK - 0.03, topo + 0.008), (0, CY, topo + 0.018), (0, FRONT + 0.02, topo + 0.004),
           (0, FRONT - 0.008, topo - 0.045), (0, FRONT - 0.013, topo - 0.13), (0, FRONT - 0.010, topo - 0.165)]
    p.append(strap("aba", aba, W + 0.014, 0.018, COURO))
    p.append(strap("aba_borda", [(0, FRONT - 0.016, topo - 0.150), (0, FRONT - 0.015, topo - 0.176)], W + 0.022, 0.018, COURO_E))
    # bolso da frente
    p.append(box("bolso", (0, FRONT - 0.018, Z0 + 0.125), (0.185, 0.055, 0.135), LONA_C, 0.016, 1, 0.95))
    p.append(box("bolso_aba", (0, FRONT - 0.026, Z0 + 0.186), (0.195, 0.052, 0.030), COURO, 0.008))
    p += buckle(0, FRONT - 0.052, Z0 + 0.172)
    # duas tiras com fivela prendendo a aba
    for s in (-1, 1):
        x = s * 0.088
        p.append(strap("tira", [(x, FRONT - 0.026, topo - 0.06), (x, FRONT - 0.029, topo - 0.15), (x, FRONT - 0.026, Z0 + 0.195), (x, FRONT - 0.005, Z0 + 0.175)], 0.026, 0.008, COURO_E))
        p += buckle(x, FRONT - 0.034, topo - 0.135)
    # alca de mao
    p.append(strap("pega", [(-0.04, BACK - 0.026, topo), (-0.034, BACK - 0.024, topo + 0.038), (0.034, BACK - 0.024, topo + 0.038), (0.04, BACK - 0.026, topo)], 0.022, 0.010, COURO_E, side=(0, 1, 0)))
    # anzol de enfeite no bolso
    p += [cyl("anzol1", (0.045, FRONT - 0.050, Z0 + 0.145), (0.045, FRONT - 0.050, Z0 + 0.095), 0.004, LATAO, 5),
          cyl("anzol2", (0.045, FRONT - 0.050, Z0 + 0.095), (0.026, FRONT - 0.050, Z0 + 0.083), 0.004, LATAO, 5),
          cyl("anzol3", (0.026, FRONT - 0.050, Z0 + 0.083), (0.017, FRONT - 0.050, Z0 + 0.104), 0.004, LATAO, 5, 0.001)]
    return p


def alcas():
    """Alcas dos ombros: por cima, na frente do peito e de volta por baixo do braco."""
    p = []
    for s in (-1, 1):
        path = [(s * 0.082, BACK - 0.004, 0.955), (s * 0.084, -0.078, 1.040), (s * 0.086, -0.040, 1.079), (s * 0.086, 0.004, 1.088),
                (s * 0.086, 0.046, 1.074), (s * 0.085, 0.084, 1.022), (s * 0.084, 0.102, 0.940), (s * 0.090, 0.100, 0.850),
                (s * 0.108, 0.086, 0.770), (s * 0.136, 0.048, 0.715), (s * 0.145, 0.000, 0.690), (s * 0.136, -0.056, 0.672), (s * 0.118, BACK - 0.010, 0.662)]
        p.append(strap("alca", path, 0.040, 0.016, COURO))
        p.append(box("alca_fivela", (s * 0.089, 0.110, 0.870), (0.050, 0.012, 0.030), LATAO, 0.003))
    return p


def alcas_soltas():
    """As mesmas alcas com a mochila na mao ou no chao: encostadas nas costas dela."""
    p = []
    for s in (-1, 1):
        x = s * 0.082
        p.append(strap("alca", [(x, BACK - 0.006, 0.955), (x, BACK + 0.026, 0.935), (x, BACK + 0.046, 0.860), (x, BACK + 0.046, 0.770), (x, BACK + 0.028, 0.690), (x, BACK - 0.010, 0.660)], 0.040, 0.014, COURO))
        p.append(box("alca_fivela", (x, BACK + 0.054, 0.770), (0.050, 0.012, 0.030), LATAO, 0.003))
    return p


def nivel2():
    p = []
    for s in (-1, 1):
        x = s * (W / 2 + 0.026)
        p.append(box("lado", (x, CY, Z0 + 0.115), (0.062, 0.115, 0.170), LONA_C, 0.018, 1, 0.95))
        p.append(box("lado_aba", (x, CY, Z0 + 0.200), (0.068, 0.121, 0.032), COURO, 0.009))
        p.append(box("lado_fivela", (s * (W / 2 + 0.062), CY, Z0 + 0.185), (0.010, 0.026, 0.026), LATAO, 0.003))
    # cobertor enrolado embaixo
    z = Z0 - 0.050
    p.append(cyl("rolo", (-0.175, CY, z), (0.175, CY, z), 0.055, MANTA, 12))
    for s in (-1, 1):
        p.append(cyl("rolo_ponta", (s * 0.170, CY, z), (s * 0.180, CY, z), 0.040, MANTA_E, 12))
        p.append(cyl("rolo_miolo", (s * 0.172, CY, z), (s * 0.184, CY, z), 0.018, MANTA, 8))
        p.append(cyl("rolo_tira", (s * 0.088 - 0.013, CY, z), (s * 0.088 + 0.013, CY, z), 0.060, COURO_E, 12))
    return p


def nivel3():
    p = []
    # saco de cima, amarrado na aba
    z = Z1 + 0.078
    p.append(box("saco", (0, CY, z), (0.285, 0.145, 0.120), lambda c, n, f: LONA_E if n.z < -0.4 else LONA_C, 0.040, 2, 0.94))
    for s in (-1, 1):
        x = s * 0.075
        p.append(strap("saco_tira", [(x, FRONT - 0.004, Z1 - 0.01), (x, CY - 0.078, z), (x, CY - 0.050, z + 0.062), (x, CY + 0.050, z + 0.062), (x, CY + 0.076, z), (x, BACK - 0.02, Z1 - 0.01)], 0.024, 0.008, COURO_E))
        p += buckle(x, CY - 0.083, z - 0.004)
    # rolo de corda no lado esquerdo
    cx = -(W / 2 + 0.030)
    for k in range(3):
        bm = bmesh.new()
        prev = None
        first = None
        n = 12
        for i in range(n):
            a = 2 * math.pi * i / n
            ring = [bm.verts.new((cx + dx - 0.004 + 0.016 * (k - 1), CY + math.cos(a) * (0.046 + dr), Z0 + 0.285 + math.sin(a) * (0.046 + dr))) for dx, dr in ((-0.008, -0.009), (0.008, -0.009), (0.008, 0.009), (-0.008, 0.009))]
            if prev:
                for j in range(4):
                    bm.faces.new((prev[j], prev[(j + 1) % 4], ring[(j + 1) % 4], ring[j]))
            else:
                first = ring
            prev = ring
        for j in range(4):
            bm.faces.new((prev[j], prev[(j + 1) % 4], first[(j + 1) % 4], first[j]))
        p.append(finish("corda", bm, CORDA))
    # vara de pesca curta presa no lado direito
    vx = W / 2 + 0.040
    p += [cyl("vara_cabo", (vx, CY + 0.045, 0.640), (vx, CY + 0.045, 0.800), 0.011, COURO_E, 8),
          cyl("vara", (vx, CY + 0.045, 0.790), (vx + 0.020, CY + 0.030, 1.330), 0.007, MADEIRA, 7, 0.003),
          cyl("carretilha", (vx + 0.010, CY + 0.045, 0.820), (vx + 0.040, CY + 0.045, 0.820), 0.026, METAL, 10)]
    for z1, t in ((0.93, 0.26), (1.10, 0.57), (1.26, 0.87)):
        p.append(box("passador", (vx + 0.020 * t, CY + 0.045 - 0.015 * t, z1), (0.016, 0.016, 0.010), LATAO, 0))
    # lanterna pendurada na frente (o vidro brilha, parte n3_luz)
    lx, ly = -0.112, FRONT - 0.056
    p += [box("lant_base", (lx, ly, Z0 + 0.070), (0.044, 0.044, 0.012), METAL, 0.003),
          box("lant_topo", (lx, ly, Z0 + 0.132), (0.046, 0.046, 0.014), METAL, 0.005, 1, 0.6),
          strap("lant_alca", [(lx, ly, Z0 + 0.136), (lx, ly + 0.010, Z0 + 0.165), (lx, FRONT - 0.005, Z0 + 0.178)], 0.008, 0.006, METAL)]
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.append(box("lant_haste", (lx + sx * 0.018, ly + sy * 0.018, Z0 + 0.100), (0.005, 0.005, 0.054), METAL, 0))
    return p


def luz():
    return [box("luz", (-0.112, FRONT - 0.056, Z0 + 0.100), (0.028, 0.028, 0.046), LUZ, 0.004, mat="glow")]


def join(parts, name, mat="default", col="none"):
    bpy.ops.object.select_all(action='DESELECT')
    for o in parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name
    o["htf_mat"], o["htf_col"] = mat, col
    return o


def mochila():
    return [join(nivel1() + alcas(), "n1"), join(nivel2(), "n2"), join(nivel3(), "n3"), join(luz(), "n3_luz", "glow")]


def banca():
    """Caixote com tampo, placa e a mochila grande em cima. Frente para -Y."""
    p = [box("tampo", (0, 0, 0.60), (0.92, 0.62, 0.05), MADEIRA, 0.010)]
    for i in range(4):
        z = 0.085 + i * 0.135
        cor = MADEIRA if i % 2 == 0 else "#8a5a12"
        p += [box("ripa_f", (0, -0.265, z), (0.80, 0.028, 0.118), cor, 0.006), box("ripa_t", (0, 0.265, z), (0.80, 0.028, 0.118), cor, 0.006),
              box("ripa_e", (-0.395, 0, z), (0.028, 0.50, 0.118), cor, 0.006), box("ripa_d", (0.395, 0, z), (0.028, 0.50, 0.118), cor, 0.006)]
    for x in (-0.40, 0.40):
        for y in (-0.27, 0.27):
            p.append(box("canto", (x, y, 0.290), (0.060, 0.060, 0.580), MADEIRA_E, 0.008))
    p += [box("placa_borda", (0, -0.296, 0.330), (0.46, 0.020, 0.250), MADEIRA_E, 0.006), box("placa", (0, -0.306, 0.330), (0.41, 0.016, 0.200), PLACA, 0.004)]
    # desenho de mochila na placa
    p += [box("ic_corpo", (0, -0.316, 0.315), (0.105, 0.008, 0.110), LONA, 0.003), box("ic_aba", (0, -0.320, 0.357), (0.115, 0.008, 0.040), COURO, 0.003),
          box("ic_bolso", (0, -0.321, 0.295), (0.060, 0.006, 0.040), LONA_C, 0.002), box("ic_pega", (0, -0.316, 0.388), (0.040, 0.006, 0.018), COURO_E, 0.002)]
    # moedas no tampo
    for i, (x, y) in enumerate(((0.33, -0.17), (0.36, -0.10), (0.29, -0.12))):
        p.append(cyl("moeda", (x, y, 0.625), (x, y, 0.637 + 0.010 * (i == 0)), 0.026, LATAO, 10))
    return join(p, "banca", "default", "box")


def build():
    H.clear_scene()
    m = mochila()
    H.export_model(os.path.join(MODELS, "mochila.htfm"), objects=m, axis="mesh")
    return m


def build_item():
    """Item na mao e no chao: centro da mochila na origem, partes separadas por tamanho."""
    H.clear_scene()
    m = [join(nivel1() + alcas_soltas(), "n1"), join(nivel2(), "n2"), join(nivel3(), "n3"), join(luz(), "n3_luz", "glow")]
    for o in m:
        o.data.transform(Matrix.Translation((0, -CY, -(Z0 + Z1) / 2)))
    H.export_model(os.path.join(MODELS, "item_mochila.htfm"), objects=m, axis="world")
    return m


def build_shop():
    H.clear_scene()
    b = banca()
    m = mochila()
    for o in m:
        o.name = "mostra_" + o.name
        o.data.transform(Matrix.Translation((-0.04, -CY + 0.02, 0.625 - 0.492)))  # a base do rolo (0.495) apoia no tampo
    H.export_model(os.path.join(MODELS, "prop_mochila.htfm"), objects=[b] + m, axis="world")
    return [b] + m


if __name__ == "__main__":
    build()
    build_item()
    build_shop()
    print("[mochila] ok")
