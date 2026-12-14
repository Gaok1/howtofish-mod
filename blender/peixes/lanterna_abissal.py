"""Lanterna-Abissal (Cemiterio de Navios), base Anglerfish, morde (AttackingFish). Grupo Bocudos.

Referencia: peixe-pescador corcunda das profundezas (Melanocetus johnsonii). O que faz a especie ser reconhecida:
1. Corpo globoso, quase so cabeca: dorso alto e redondo como uma corcova, cauda curta saindo da bola.
2. Boca imensa em V aberta para a frente; a mandibula de baixo e uma tigela funda que passa da ponta do focinho
   (prognata).
3. Poucos dentes longos, finos e curvos para dentro, de tamanhos alternados, enraizados numa gengiva escura.
4. Ilicio (a "vara") nascendo da testa, arqueado por cima da boca; aqui a isca da ponta e uma lanterna de navio
   pendurada no gancho, com o vidro verde aceso (parte glow).
5. Olho minusculo; peitoral pequena num "braco" carnudo; dorsal e anal pequenas la atras, cauda em leque.
Diferenca para o peixe_lobo (mesmo esqueleto): bola alta e curta com a vara e a lanterna na frente, contra o corpo
comprido e baixo de dorsal corrida do peixe-lobo.

Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/lanterna_abissal.py
Saidas: assets/models/fish_lanterna_abissal.htfm, fish_lanterna_abissal_drip.htfm,
build/previews/peixes/lanterna_abissal.png
"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import plib as P
import bmesh, math
from mathutils import Vector

FID, BASE = "lanterna_abissal", "Anglerfish"
H = P.H

# ---------------------------------------------------------------- paleta (pixels de blender/palette.png)
PELE, PELE_E, PELE_C = "#2f2c1d", "#25311e", "#433e28"   # oliva-escuro, musgo-escuro, barriga
MANCHA = "#18160d"
LABIO = "#524d43"
BOCA, GENGIVA = "#3c1414", "#792828"
DENTE, DENTE_R = "#ffffff", "#ebe3c1"
OLHO_ARO = "#a59c87"
LATAO, LATAO_E = "#a88439", "#54411c"                    # latao da lanterna
VIDRO = "#72fb8d"                                        # vidro verde aceso (glow)

# ---------------------------------------------------------------- kit do script
def hsh(*k):
    s = 0.0
    for i, v in enumerate(k):
        s += (v + 1.37) * (12.9898 + 31.71 * i)
    return (math.sin(s) * 43758.5453) % 1.0

def loft(name, rows, color, cap0=True, cap1=True, zip_last=False):
    """Como P.section_mesh, mas a cor recebe (nivel, painel, centro, normal) e a ultima secao pode ser 'zipada':
    rows[-1] = topo + fundo invertido com os mesmos pontos vira uma borda fina sem n-gon (borda recortada de
    nadadeira sem tampa atravessando os recortes). Painel i liga o vertice i-1 ao i do anel."""
    bm = bmesh.new()
    n = len(rows[0])
    rings = [[bm.verts.new(p) for p in r] for r in rows[:-1]]
    if zip_last:
        half = n // 2
        edge = [bm.verts.new(rows[-1][j]) for j in range(half)]
        rings.append([edge[j] if j < half else edge[n - 1 - j] for j in range(n)])
    else:
        rings.append([bm.verts.new(p) for p in rows[-1]])
    meta = []
    for lv, (lo, hi) in enumerate(zip(rings, rings[1:])):
        for i in range(n):
            vs = [lo[i - 1], lo[i], hi[i], hi[i - 1]]
            if vs[2] is vs[3]:
                vs = vs[:3]
            bm.faces.new(vs)
            meta.append((lv, i))
    if cap0:
        bm.faces.new(rings[0]); meta.append((-1, 0))
    if cap1 and not zip_last:
        bm.faces.new(rings[-1]); meta.append((len(rings) - 1, -1))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    cols = []
    for f, (lv, pn) in zip(bm.faces, meta):
        cols.append(color(lv, pn, f.calc_center_median(), f.normal) if callable(color) else color)
    me = H.mesh_from_bm(name, bm)
    o = H.new_obj(name, me, "default", "none")
    uvl = me.uv_layers.new(name="UVMap")
    for poly, c in zip(me.polygons, cols):
        uv = H.uv_for(c)
        for li in poly.loop_indices:
            uvl.data[li].uv = uv
    return o

def tube_rows(pts, radii, segs, up=(0, 0, 1), phase=0.5):
    pts = [Vector(p) for p in pts]
    n = len(pts)
    rows = []
    for i, p in enumerate(pts):
        t = (pts[1] - pts[0]) if i == 0 else (pts[-1] - pts[-2]) if i == n - 1 else (pts[i + 1] - pts[i - 1])
        t.normalize()
        upv = Vector(up)
        if abs(t.dot(upv)) > 0.95:
            upv = Vector((0, 1, 0)) if abs(t.y) < .9 else Vector((1, 0, 0))
        u = t.cross(upv).normalized()
        v = u.cross(t).normalized()
        r = radii[i]
        ru, rv = r if isinstance(r, (tuple, list)) else (r, r)
        rows.append([p + u * ru * math.cos(2 * math.pi * (k + phase) / segs) + v * rv * math.sin(2 * math.pi * (k + phase) / segs)
                     for k in range(segs)])
    return rows

def tube(name, pts, radii, segs, color, up=(0, 0, 1), cap0=True, cap1=True, phase=0.5):
    return loft(name, tube_rows(pts, radii, segs, up, phase), color, cap0, cap1)

def fan(name, roots, tips, t_root, t_tip, color, rows=(0, .5, 1), scallop=.84, sag=None, mem=.55, cap=False):
    """Nadadeira de raios: raios de roots[i] a tips[i]; entre dois raios a membrana (mais fina) termina recuada
    (scallop), o que recorta a borda. Espessura afina da base para a borda; a borda e zipada (sem tampa).
    Painel do topo entre as colunas c-1 e c; colunas pares sao raios. color(nivel, painel, centro, normal)."""
    cols = []
    K = len(roots)
    for i in range(K):
        cols.append((Vector(roots[i]), Vector(tips[i]), True))
        if i < K - 1:
            r = (Vector(roots[i]) + Vector(roots[i + 1])) / 2
            t = (Vector(tips[i]) + Vector(tips[i + 1])) / 2
            cols.append((r, r + (t - r) * scallop, False))
    C = len(cols)
    out = []
    for ti, t in enumerate(rows):
        top, bot = [], []
        for ci, (r, tp, ray) in enumerate(cols):
            p = r.lerp(tp, t)
            if sag:
                p = p + Vector(sag(t, ci / (C - 1)))
            a = cols[min(ci + 1, C - 1)][0] - cols[max(ci - 1, 0)][0]
            nrm = a.cross(tp - r).normalized()
            th = 0.0 if ti == len(rows) - 1 else (t_root + (t_tip - t_root) * t) * (1.0 if ray else mem) / 2
            top.append(p + nrm * th)
            bot.append(p - nrm * th)
        out.append(top + bot[::-1])
    return loft(name, out, color, cap0=cap, zip_last=True)

def setor(pn, C):
    """Painel de uma nadadeira de fan() -> (setor entre dois raios, lado) para pintar faixas que seguem a malha."""
    if 1 <= pn <= C - 1:
        return (pn - 1) // 2, "cima"
    if C + 1 <= pn <= 2 * C - 1:
        return (2 * C - 1 - pn) // 2, "baixo"
    return -1, "borda"

def ntris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)

def mirror(pts):
    return [(x, -y, z) for x, y, z in pts]

def ao_longo(path, u):
    """Ponto na fracao u (0..1) do comprimento da polilinha."""
    path = [Vector(p) for p in path]
    segs = [(a, b, (b - a).length) for a, b in zip(path, path[1:])]
    alvo = u * sum(l for _, _, l in segs)
    for a, b, l in segs:
        if alvo <= l:
            return a.lerp(b, alvo / l)
        alvo -= l
    return path[-1]


# ---------------------------------------------------------------- corpo (secoes medidas)
ANG = [0, 25, 50, 75, 95, 115, 140, 162, 180, -162, -140, -115, -95, -75, -50, -25]
NA = len(ANG)
J_LABIO = (5, 11)                                # vertices a +-115: borda do labio de cima nos aneis da frente

# x, topo, cintura, fundo, meia largura. Nos aneis da frente (0..6) o fundo e o ceu da boca, que sobe com a linha
# do labio de cima; do anel 6 (canto da boca) para o 7 o fundo despenca: essa parede e a garganta.
SECOES = [
    (-0.338, 0.078, 0.066, 0.056, 0.030),   # 0 ponta do focinho
    (-0.330, 0.124, 0.072, 0.046, 0.072),
    (-0.312, 0.164, 0.070, 0.030, 0.110),
    (-0.285, 0.194, 0.062, 0.012, 0.138),
    (-0.250, 0.214, 0.050, -0.008, 0.156),
    (-0.212, 0.226, 0.040, -0.026, 0.166),
    (-0.172, 0.232, 0.030, -0.042, 0.171),  # 6 canto da boca
    (-0.146, 0.234, 0.020, -0.200, 0.172),  # 7 atras da garganta: corpo inteiro
    (-0.108, 0.232, 0.010, -0.206, 0.170),  # corcova
    (-0.060, 0.218, 0.002, -0.198, 0.161),
    (-0.012, 0.194, -0.002, -0.178, 0.146),
    (0.038, 0.162, -0.004, -0.148, 0.122),
    (0.088, 0.124, -0.004, -0.112, 0.092),
    (0.136, 0.088, -0.004, -0.078, 0.062),
    (0.180, 0.060, -0.004, -0.054, 0.042),
    (0.212, 0.048, -0.004, -0.044, 0.032),  # pedunculo
    (0.232, 0.044, -0.004, -0.041, 0.027),
]
BOCA_K = 6

def corte(k, x, zt, zm, zb, w, nt=2.2, nb=2.3):
    row = []
    for j, a in enumerate(ANG):
        ar = math.radians(a)
        s, c = math.sin(ar), math.cos(ar)
        n = nt if c >= 0 else nb
        y = w * math.copysign(abs(s) ** (2 / n), s)
        h = (zt - zm) if c >= 0 else (zm - zb)
        z = zm + h * math.copysign(abs(c) ** (2 / n), c)
        if k >= 2:                                   # pele mole: cada vertice varia um pouco
            f = 1 + .04 * (hsh(k, j, 9) - .5) * 2
            y *= f
            z = zm + (z - zm) * f
        row.append((x, y, z))
    return row

def cor_corpo(lv, pn, c, n):
    if lv == -1:
        return PELE
    a0, a1 = ANG[pn - 1], ANG[pn]
    am = min(abs(a0), abs(a1))
    if lv < BOCA_K and am >= 115:
        return BOCA                                  # ceu da boca
    if lv == BOCA_K and am >= 140 and n.x < -.2:
        return BOCA                                  # garganta (parede que olha para a boca)
    # Pele de veludo lisa, como a do pescador do jogo: tres tons em faixas de angulo (dorso, flanco, barriga) que
    # caem nas arestas dos aneis; o facetado faz o resto. (Rodada 2: sem os quadrados de mancha sorteados, que
    # pareciam remendo.)
    if am >= 140 or n.z < -.7:
        return PELE_C
    if am < 50:
        return PELE_E
    return PELE

def build_corpo():
    rows = [corte(k, *s) for k, s in enumerate(SECOES)]
    return loft("corpo", rows, cor_corpo), rows

# ---------------------------------------------------------------- boca: tigela de baixo, labios, gengiva, agulhas
# x, largura de fora, de dentro, altura do labio, piso, fundo do queixo
MAND = [
    (-0.374, 0.040, 0.004, -0.088, -0.094, -0.100),
    (-0.365, 0.086, 0.068, -0.086, -0.104, -0.124),
    (-0.341, 0.126, 0.108, -0.080, -0.124, -0.156),
    (-0.300, 0.152, 0.135, -0.070, -0.140, -0.184),
    (-0.256, 0.166, 0.149, -0.060, -0.150, -0.202),
    (-0.210, 0.173, 0.156, -0.052, -0.152, -0.212),
    (-0.165, 0.175, 0.156, -0.045, -0.150, -0.214),
    (-0.135, 0.166, 0.146, -0.070, -0.150, -0.208),   # atras do canto a tigela afunda no corpo
    (-0.110, 0.150, 0.130, -0.100, -0.150, -0.196),
]

def mand_corte(x, wo, wi, zl, zf, zb):
    H_ = zl - zb
    right = [(.6 * wo, zb + .07 * H_), (.92 * wo, zb + .42 * H_), (wo, zl - .16 * H_),
             ((wo + wi) / 2, zl), (wi, zl - .012), (.7 * wi, zf + .3 * (zl - zf))]
    left = [(-y, z) for y, z in reversed(right)]
    return [(x, y, z) for y, z in [(0, zb)] + right + [(0, zf)] + left]

def cor_mand(lv, pn, c, n):
    if lv == -1:
        return PELE_C
    if 5 <= pn <= 10:
        return GENGIVA if pn in (5, 10) else BOCA
    return PELE_C if n.z < -.5 else PELE

CENTRO_BOCA = Vector((-0.235, 0.0, 0.0))

def agulha(root, tip, r):
    """Dente de agulha: raiz grossa enterrada na gengiva, curva para dentro, ponta fina."""
    root, tip = Vector(root), Vector(tip)
    dentro = CENTRO_BOCA - root; dentro.z = 0; dentro.normalize()
    mid = root.lerp(tip, .5) - dentro * .006
    return tube("dente", [root, mid, tip], [r * 1.2, r * .62, r * .08], 4,
                lambda lv, pn, c, n: DENTE_R if lv == 0 else DENTE, cap0=False)

def build_boca(rows):
    pcs = [loft("mandibula", [mand_corte(*m) for m in MAND], cor_mand, cap1=False)]
    # Labio de baixo: na crista da tigela, do canto direito, pela ponta do queixo, ao canto esquerdo.
    right = [(x, (wo + wi) / 2, zl + .004) for x, wo, wi, zl, zf, zb in MAND[6:0:-1]]
    lb = right + [(-0.377, 0.0, -0.086)] + mirror(right[::-1])
    pcs.append(tube("labio_baixo", lb, [(.009, .008) if abs(p[1]) < .14 else (.006, .005) for p in lb], 5,
                    lambda lv, pn, c, n: LABIO))
    # Labio de cima: nos vertices a +-115 graus dos aneis da frente (a borda do ceu da boca).
    jR, jL = J_LABIO
    right = [rows[k][jR] for k in range(BOCA_K, 0, -1)]
    left = [rows[k][jL] for k in range(1, BOCA_K + 1)]
    lc = right + [tuple(Vector(rows[0][8]) + Vector((-.003, 0, -.002)))] + left
    pcs.append(tube("labio_cima", lc, [(.009, .008) if abs(p[1]) < .14 else (.006, .005) for p in lc], 5,
                    lambda lv, pn, c, n: LABIO))
    # Agulhas de baixo (para cima e para dentro) e de cima (para baixo e para dentro), longas e curtas alternadas.
    for i, u in enumerate((.14, .24, .33, .42, .5, .58, .67, .76, .86)):
        p = ao_longo(lb, u)
        dentro = CENTRO_BOCA - p; dentro.z = 0; dentro.normalize()
        L = .058 if i % 2 == 0 else .034
        if i in (0, 8):
            L = .030
        root = p + dentro * .008 + Vector((0, 0, -.004))
        pcs.append(agulha(root, root + dentro * L * .30 + Vector((0, 0, L)), .0068 if L > .04 else .0055))
    for i, u in enumerate((.17, .28, .39, .5, .61, .72, .83)):
        p = ao_longo(lc, u)
        dentro = CENTRO_BOCA - p; dentro.z = 0; dentro.normalize()
        L = .050 if i % 2 == 1 else .030
        root = p + dentro * .007 + Vector((0, 0, .004))
        pcs.append(agulha(root, root + dentro * L * .30 + Vector((0, 0, -L)), .0062 if L > .04 else .005))
    return pcs

# ---------------------------------------------------------------- nadadeiras
def cor_fin(lv, pn, c, n):
    return PELE_C if lv >= 1 else PELE_E

def build_peitoral(s):
    # Braco carnudo curto e um leque pequeno na ponta, virado para tras.
    pcs = [tube("braco", [(-0.100, s * .150, -.050), (-0.084, s * .180, -.062), (-0.070, s * .196, -.068)],
                [.020, .016, .013], 6, lambda lv, pn, c, n: PELE, cap0=False)]
    roots = [(-0.074, s * .194, z) for z in (-.084, -.074, -.064, -.054, -.044)]
    tips = []
    for a in (-55, -28, 0, 28, 55):
        ar = math.radians(a)
        tips.append((-0.074 + .060 * math.cos(ar), s * .206, -.064 + .044 * math.sin(ar)))
    pcs.append(fan("peitoral", roots, tips, .010, .003, cor_fin, rows=(0, .6, 1), scallop=.9))
    return pcs

def build_dorsal():
    ks = (11, 12, 13)
    roots = [(SECOES[k][0], 0, SECOES[k][1] - .010) for k in ks]
    tips = [(SECOES[k][0] + .030, 0, SECOES[k][1] + h) for k, h in zip(ks, (.040, .046, .030))]
    return fan("dorsal", roots, tips, .012, .003, cor_fin, rows=(0, .6, 1), scallop=.9)

def build_anal():
    ks = (11, 12, 13)
    roots = [(SECOES[k][0], 0, SECOES[k][3] + .010) for k in ks]
    tips = [(SECOES[k][0] + .030, 0, SECOES[k][3] - h) for k, h in zip(ks, (.030, .036, .024))]
    return fan("anal", roots, tips, .012, .003, cor_fin, rows=(0, .6, 1), scallop=.9)

def build_caudal():
    x0 = SECOES[-1][0] - .012
    roots = [(x0, 0, z) for z in (-.030, -.015, 0, .015, .030)]
    tips = []
    for a in (-38, -18, 0, 18, 38):
        ar = math.radians(a)
        tips.append((x0 + .095 * math.cos(ar) + .004, 0, .118 * math.sin(ar)))
    def cor(lv, pn, c, n):
        sec, lado = setor(pn, 9)
        return PELE_C if lv >= 1 else (PELE if sec % 2 else PELE_E)
    return fan("caudal", roots, tips, .016, .004, cor, rows=(0, .6, 1), scallop=.86)

# ---------------------------------------------------------------- vara (ilicio) e lanterna de navio
VARA = [(-0.215, 0.0, 0.214), (-0.240, 0.0, 0.270), (-0.290, 0.0, 0.312), (-0.360, 0.0, 0.326),
        (-0.420, 0.0, 0.306), (-0.446, 0.0, 0.272), (-0.440, 0.0, 0.252)]
GANCHO = Vector(VARA[-1])

def build_vara():
    rad = [.011, .009, .0075, .0065, .0058, .0052, .0045]
    def cor(lv, pn, c, n):
        return PELE_C if lv >= 4 else PELE
    return [tube("vara", VARA, rad, 5, cor, cap0=False)]

def build_lanterna(topo):
    """Lanterna de navio pendurada pela alca em `topo` (ponto do gancho). Devolve (metal, vidro)."""
    E = 1.25
    eixo = Vector((topo.x - .002, 0, topo.z - .012 * E))      # ponto mais alto do chapeu
    metal, vidro = [], []
    cor_m = lambda lv, pn, c, n: LATAO if n.z > -.2 else LATAO_E
    def anel(z, r, segs=8):
        return [eixo + Vector((r * math.cos(2 * math.pi * (i + .5) / segs), r * math.sin(2 * math.pi * (i + .5) / segs), z))
                for i in range(segs)]
    # Alca: meio aro de arame passando pelo gancho.
    alca = [eixo + Vector((.016 * E * math.cos(t), 0, .002 + .016 * E * math.sin(t)))
            for t in [math.pi * i / 6 for i in range(7)]]
    metal.append(tube("alca", alca, [.0022 * E] * 7, 4, cor_m))
    # Chapeu com chaminé: degrau da chaminé, aba larga.
    chapeu = [anel(-.000 * E, .007 * E), anel(-.010 * E, .009 * E), anel(-.013 * E, .016 * E),
              anel(-.020 * E, .027 * E), anel(-.024 * E, .029 * E), anel(-.027 * E, .022 * E)]
    metal.append(loft("chapeu", chapeu, cor_m))
    # Vidro bojudo (aceso).
    globo = [anel(-.026 * E, .019 * E), anel(-.040 * E, .025 * E), anel(-.056 * E, .025 * E), anel(-.070 * E, .019 * E)]
    vidro.append(loft("vidro", globo, lambda lv, pn, c, n: VIDRO))
    # Quatro grades de arame em volta do vidro, curvas para fora.
    for i in range(4):
        t = 2 * math.pi * (i + .5) / 4
        d = Vector((math.cos(t), math.sin(t), 0))
        pts = [eixo + d * .022 * E + Vector((0, 0, -.025 * E)), eixo + d * .030 * E + Vector((0, 0, -.048 * E)),
               eixo + d * .022 * E + Vector((0, 0, -.072 * E))]
        metal.append(tube("grade", pts, [.0024 * E] * 3, 4, cor_m))
    # Base (deposito de oleo) com aba embaixo.
    base = [anel(-.068 * E, .022 * E), anel(-.072 * E, .027 * E), anel(-.084 * E, .027 * E), anel(-.088 * E, .024 * E)]
    metal.append(loft("base", base, cor_m))
    return metal, vidro

# ---------------------------------------------------------------- montagem
def monta(drip=False):
    P.clear()
    corpo, rows = build_corpo()
    olhos = P.eye(corpo, x=-0.236, z=0.130, r=0.011, rim=OLHO_ARO, look=(0.5, 0.2))
    pcs = [corpo, *olhos, *build_boca(rows), *build_peitoral(1), *build_peitoral(-1), build_dorsal(), build_anal(),
           build_caudal(), *build_vara()]
    if drip:
        metal, luz = build_abajur(GANCHO, corpo)
    else:
        metal, luz = build_lanterna(GANCHO)
    pcs += metal
    conta = {}
    for o in pcs + luz:
        nm = o.name.split(".")[0]
        conta[nm] = conta.get(nm, 0) + ntris(o)
    print(f"[lanterna_abissal{'_drip' if drip else ''}] tris por peca:", conta, "total", sum(conta.values()))
    return pcs, luz

# ---------------------------------------------------------------- drip: abajur de sala da vovo
# A lanterna de navio virou o abajur da sala: cupula de tecido creme em sino, galao dourado na boca e franja vinho
# pendurada em volta, lampada amarela acesa por dentro (e o forro da cupula aceso, parte glow), corrente de puxar
# com a bolinha. Na testa, onde a vara nasce, um paninho de croche com furinhos (o abajur "em cima da mesinha").
TECIDO, TECIDO_E = "#ebd7c1", "#bc9271"                  # creme da cupula e a costura dos gomos
GALAO = "#f0bb50"                                        # galao dourado
FRANJA, FRANJA_E = "#a83939", "#792828"                  # franja vinho
LUZ, FORRO = "#fff7a1", "#ffe8a1"                        # lampada e forro acesos (glow)
CROCHE, CROCHE_E = "#ffffff", "#ebe3c1"

def build_abajur(topo, corpo):
    """Abajur pendurado no gancho da vara (`topo`) e o paninho de croche na testa. Devolve (pecas, acesas)."""
    metal, luz = [], []
    cor_m = lambda lv, pn, c, n: LATAO if n.z > -.2 else LATAO_E
    S = 16                                               # gomos da cupula
    E = 1.2                                              # escala do abajur (a silhueta tem de pesar)
    eixo = Vector((topo.x, 0, topo.z))
    def anel(z, r, segs=S):
        return [eixo + Vector((E * r * math.cos(2 * math.pi * (i + .5) / segs),
                               E * r * math.sin(2 * math.pi * (i + .5) / segs), E * z)) for i in range(segs)]
    # Argola no gancho e a haste curta ate a cupula (o "pino" de latao do abajur).
    argola = [eixo + Vector((.009 * math.cos(t), 0, -.004 + .009 * math.sin(t))) for t in
              [2 * math.pi * i / 8 for i in range(9)]]
    metal.append(tube("argola", argola, [.0018] * 9, 4, cor_m, cap0=False, cap1=False))
    metal.append(tube("pino", [eixo + Vector((0, 0, -.012)), eixo + Vector((0, 0, -.024 * E))], [.0045, .0045], 6, cor_m))
    # Cupula em sino, casca com espessura: por fora tecido creme em gomos (costura a cada dois gomos), galao
    # dourado em cima e na boca; por dentro o forro aceso. A boca e festonada (os gomos descem alternados).
    fora = [(-.022, .020), (-.028, .029), (-.044, .045), (-.064, .058), (-.078, .064), (-.087, .067)]
    rows = [anel(z, r) for z, r in fora]
    for k in (-2, -1):                                               # festao: a boca desce em bicos alternados
        rows[k] = [p + Vector((0, 0, -.006 * E * (i % 2))) for i, p in enumerate(rows[k])]
    def cor_cupula(lv, pn, c, n):
        if lv in (-1, 0, 4):
            return GALAO
        return TECIDO_E if pn % 4 == 0 else TECIDO
    metal.append(loft("cupula", rows, cor_cupula, cap0=True, cap1=False))
    forro = [[Vector((eixo.x + (p.x - eixo.x) * .93, p.y * .93, p.z + .001)) for p in row]
             for row in (rows[-1], rows[3], rows[1])]          # so e visto de baixo: tres aneis bastam
    f = loft("forro", forro, lambda lv, pn, c, n: FORRO, cap0=False, cap1=True)
    # o forro e visto por dentro: vira as faces para o eixo
    bm = bmesh.new(); bm.from_mesh(f.data)
    bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bm.to_mesh(f.data); bm.free()
    luz.append(f)
    # Franja: fios vinho pendurados na boca da cupula, um por gomo e um entre gomos, os do festao mais compridos.
    boca = rows[-1]
    for i in range(S):
        a0 = boca[i]
        for k, u in enumerate((0.0, 0.5)):
            p = a0.lerp(boca[(i + 1) % S], u) if u else a0
            r = Vector((p.x - eixo.x, p.y, 0)).normalized()
            L = (.026 if (i % 2 and not u) else .020) * E
            tip = p + r * .004 + Vector((0, 0, -L))
            metal.append(tube("franja", [p + Vector((0, 0, .002)), tip], [.0024, .0015], 3,
                              lambda lv, pn, c, n: FRANJA if lv == 0 else FRANJA_E))
    # Bocal de latao e lampada acesa, com a ponta aparecendo abaixo da boca da cupula.
    metal.append(tube("bocal", [eixo + Vector((0, 0, -.024 * E)), eixo + Vector((0, 0, -.044 * E))], [.010 * E, .011 * E], 6, cor_m))
    bulbo = [anel(-.044, .010, 8), anel(-.056, .019, 8), anel(-.074, .022, 8), anel(-.090, .016, 8), anel(-.098, .006, 8)]
    luz.append(loft("lampada", bulbo, lambda lv, pn, c, n: LUZ))
    # Corrente de puxar: bolinhas de latao descendo do bocal, saindo pela boca, com a pera na ponta.
    for k in range(5):
        c = eixo + Vector((.016 * E, .004, (-.050 - .012 * k) * E))
        metal.append(tube("corrente", [c + Vector((0, 0, .003)), c - Vector((0, 0, .003))], [.0022, .0022], 4, cor_m))
    pera = eixo + Vector((.016 * E, .004, -.116 * E))
    metal.append(tube("pera", [pera + Vector((0, 0, .006)), pera, pera - Vector((0, 0, .008))], [.003, .0055, .001], 6,
                      lambda lv, pn, c, n: GALAO))
    # Paninho de croche na testa, assentado na pele por ray cast: miolo e aros creme/branco, um aro de furinhos
    # (a pele escura aparece) e a borda em bicos.
    base = Vector(VARA[0])
    def pele(d, r):
        hit, p, n, _ = corpo.ray_cast(Vector((base.x + d.x * r, d.y * r, 1.0)), Vector((0, 0, -1)))
        assert hit, "paninho fora da cabeca"
        return p + n * .0025, n
    # So a face de cima e uma saia que entra na pele (a de baixo nunca aparece).
    R = [.012, .027, .035, .054]                         # miolo, aro estreito de furinhos, renda com bicos
    N = 20
    rows = []
    for k, r in enumerate(R):
        row = []
        for i in range(N):
            t = 2 * math.pi * (i + .5) / N
            rr = r * (1.16 if (k == len(R) - 1 and i % 2 == 0) else 1.0)     # borda em bicos
            row.append(pele(Vector((math.cos(t) * 1.15, math.sin(t), 0)), rr)[0])
        rows.append(row)
    rows.append([p - Vector((0, 0, .006)) for p in rows[-1]])
    def cor_croche(lv, pn, c, n):
        if lv == 1:
            return PELE if pn % 2 else CROCHE                 # aro de furinhos (a pele aparece)
        if lv == 0:
            return CROCHE_E
        return CROCHE
    pano = loft("paninho", rows, cor_croche, cap0=False, cap1=False)
    if sum(f.normal.z for f in pano.data.polygons) < 0:        # superficie aberta: garante a face para cima
        bm = bmesh.new(); bm.from_mesh(pano.data)
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
        bm.to_mesh(pano.data); bm.free()
    return metal + [pano], luz

if __name__ == "__main__":
    pcs, luz = monta()
    P.export(FID, pcs, base=BASE, glow=luz)
    pcs, luz = monta(drip=True)
    P.export(FID + "_drip", pcs, base=BASE, glow=luz)
    P.sheet([FID])
