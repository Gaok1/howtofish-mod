"""Peixe-pedra-de-coral (Recife Coral), base Stonefish, morde (AttackingFish). Grupo Bocudos.

Referencia: peixe-pedra verrugoso (Synanceia verrucosa). O que faz a especie ser reconhecida:
1. Boca enorme virada para cima: a mandibula de baixo e a ponta da cara e sobe ate o labio; a fenda da boca desce
   da frente ate o canto, escondido embaixo da bochecha (cara de ranzinza).
2. Olhos pequenos no alto da cabeca, em cupulas, com um sulco entre eles e uma cova funda logo atras.
3. Cabeca larga e chata embaixo (assenta no fundo), mais larga que alta; o corpo cai em cunha ate um pedunculo
   curto e grosso, cauda arredondada.
4. Peitorais enormes em leque, carnudas, abertas para os lados e caidas ate o fundo.
5. Dorsal escondida na pele: crista de verrugas sobre os espinhos, do cangote ate a cauda.
6. Pele de pedra; aqui coberta de crosta de alga coralina, alga e coral (a "pedra viva").

Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/pedra_coral.py
Saidas: assets/models/fish_pedra_coral.htfm, fish_pedra_coral_drip.htfm, build/previews/peixes/pedra_coral.png
"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import plib as P
import bmesh, math
from mathutils import Vector

FID, BASE = "pedra_coral", "Stonefish"
H = P.H

# ---------------------------------------------------------------- paleta (pixels de blender/palette.png)
ROCHA, ROCHA_E, ROCHA_C = "#766a61", "#524a43", "#a59687"
BARRIGA = "#a59c87"
CORALINA = "#a1839c"          # crosta de alga coralina (lilas apagado, cresce nas faces de cima)
MUSGO = "#728576"
ALGA, ALGA_C = "#3a7f46", "#92f45c"
LABIO = "#bc8f71"
BOCA, GENGIVA = "#541c1c", "#a83939"
DENTE = "#ebe3c1"
CORAL, CORAL_C = "#c74fef", "#f999ff"
TUBO, TUBO_C = "#f07b50", "#f0d150"   # coral-copinho laranja (Tubastraea)
ESPONJA, ESPONJA_E = "#f0bb50", "#3c2f14"
CEREBRO, CEREBRO_E = "#c3bb74", "#8a8552"
BORDA = "#bca371"
OLHO_ARO = "#a84039"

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

# ---------------------------------------------------------------- corpo (secoes medidas)
ANG = [0, 30, 60, 90, 120, 150, 180, -150, -120, -90, -60, -30]
NA = len(ANG)

# x, topo, cintura (altura da maior largura), fundo, meia largura
SECOES = [
    (-0.306, 0.094, 0.070, 0.050, 0.030),   # ponta do focinho, atras do labio de cima
    (-0.297, 0.108, 0.062, 0.020, 0.062),
    (-0.280, 0.124, 0.048, -0.014, 0.094),
    (-0.258, 0.136, 0.030, -0.052, 0.118),
    (-0.232, 0.144, 0.010, -0.085, 0.136),  # cupulas dos olhos
    (-0.205, 0.142, -0.006, -0.104, 0.146), # cupulas dos olhos
    (-0.176, 0.122, -0.018, -0.115, 0.150), # cova atras dos olhos
    (-0.140, 0.140, -0.026, -0.120, 0.145),
    (-0.100, 0.162, -0.030, -0.120, 0.132),
    (-0.058, 0.172, -0.032, -0.113, 0.114), # corcova
    (-0.010, 0.158, -0.032, -0.102, 0.094),
    (0.042, 0.130, -0.032, -0.088, 0.073),
    (0.098, 0.098, -0.031, -0.073, 0.054),
    (0.158, 0.066, -0.029, -0.060, 0.039),
    (0.218, 0.042, -0.026, -0.052, 0.029),
    (0.290, 0.025, -0.021, -0.045, 0.019),  # pedunculo (a raiz da caudal entra nele e cobre o fim)
]
OLHO_K = (4, 5)
COVA_K = 6

def corte(k, x, zt, zm, zb, w, nt=2.3, nb=3.6):
    row = []
    for j, a in enumerate(ANG):
        ar = math.radians(a)
        s, c = math.sin(ar), math.cos(ar)
        n = nt if c >= 0 else nb
        y = w * math.copysign(abs(s) ** (2 / n), s)
        h = (zt - zm) if c >= 0 else (zm - zb)
        z = zm + h * math.copysign(abs(c) ** (2 / n), c)
        # pele de pedra: cada vertice sai ou entra um pouco (fora da boca); a barriga fica lisa (assenta no fundo)
        if k >= 3 and abs(a) < 150:
            f = 1 + .08 * (hsh(k, j) - .5) * 2
            y *= f
            z = zm + (z - zm) * f
        if k in OLHO_K:
            if abs(a) == 30: z += .026; y *= .92
            if abs(a) == 60: z += .008
            if a == 0: z -= .012
        if k == COVA_K and abs(a) <= 30:
            z -= .012
        if 8 <= k <= 14 and a == 0:            # crista de verrugas sobre os espinhos
            z += .020 if k % 2 == 0 else .006
        row.append((x + .004 * (hsh(j, k, 3) - .5), y, z))
    return row

# Rodada 2: antes cada face sorteava pedra clara/escura e crosta/musgo, e o corpo virava uma colcha de quadrados.
# Agora a cor sao MANCHAS contiguas desenhadas no espaco (anel, angulo): cada mancha e uma elipse em niveis de anel e
# graus, com a borda um pouco irregular, e a face entra ou nao inteira (a borda cai na aresta). A crosta coralina
# cresce no alto, onde bate luz (testa entre as cupulas dos olhos e corcova), o musgo nas costas para a cauda, a
# pedra tem sombras escuras atras da bochecha e uma sela no pedunculo, e manchas claras baixas no flanco.
MANCHAS = [  # nivel do centro, angulo do centro, raio em niveis, raio em graus, cor
    (3.6, 0, 1.9, 48, CORALINA),      # testa e cupulas dos olhos
    (8.8, 18, 1.8, 58, CORALINA),     # corcova (escorre para o lado direito)
    (6.4, 100, 0.9, 26, CORALINA),    # respingo no flanco direito
    (12.2, -30, 1.2, 44, MUSGO),      # costas para a cauda
    (10.4, -104, 0.9, 26, MUSGO),     # tufo baixo no flanco esquerdo
    (6.0, 84, 0.8, 24, ROCHA_E),      # sombra atras da bochecha
    (6.0, -84, 0.8, 24, ROCHA_E),
    (14.0, 0, 0.8, 80, ROCHA_E),      # sela escura no pedunculo
    (8.0, 118, 1.0, 22, ROCHA_C),     # manchas claras baixas
    (9.0, -120, 1.0, 22, ROCHA_C),
    (2.6, 104, 0.8, 22, ROCHA_C),     # bochecha
    (2.6, -104, 0.8, 22, ROCHA_C),
]

def _meio(pn):
    a0, a1 = math.radians(ANG[pn - 1]), math.radians(ANG[pn])
    return math.degrees(math.atan2(math.sin(a0) + math.sin(a1), math.cos(a0) + math.cos(a1)))

def mancha(lv, pn):
    am = _meio(pn)
    for i, (l0, a0, rl, ra, cor) in enumerate(MANCHAS):
        da = (am - a0 + 180) % 360 - 180
        d = ((lv + .5 - l0) / rl) ** 2 + (da / ra) ** 2
        if d < 1 + .6 * (hsh(lv, pn, i) - .5):          # borda roida, mas a mancha continua inteira
            return cor
    return None

def cor_corpo(lv, pn, c, n):
    if lv == -1:
        return BOCA                             # garganta (fundo da boca)
    a0, a1 = ANG[pn - 1], ANG[pn]
    if lv <= 1 and min(abs(a0), abs(a1)) >= 90:
        return BOCA
    if n.z < -.55:
        return BARRIGA
    return mancha(lv, pn) or ROCHA

def build_corpo():
    rows = [corte(k, *s) for k, s in enumerate(SECOES)]
    return loft("corpo", rows, cor_corpo, cap1=False)

# ---------------------------------------------------------------- boca: mandibula em cocho, labios e dentes
# x, largura de fora, largura de dentro, altura do labio, piso da boca, fundo do queixo
MAND = [
    (-0.354, 0.034, 0.002, 0.066, 0.064, 0.012),
    (-0.343, 0.072, 0.038, 0.073, 0.034, -0.036),
    (-0.314, 0.100, 0.072, 0.059, -0.004, -0.072),
    (-0.277, 0.113, 0.087, 0.035, -0.018, -0.093),
    (-0.242, 0.116, 0.090, 0.015, -0.022, -0.101),
]

def mand_corte(x, wo, wi, zl, zf, zb):
    H_ = zl - zb
    right = [(.74 * wo, zb + .13 * H_), (wo, zl - .016),
             ((wo + wi) / 2, zl),
             (wi, zl - .012), (.6 * wi, zf)]
    left = [(-y, z) for y, z in reversed(right)]
    return [(x, y, z) for y, z in [(0, zb)] + right + [(0, zf)] + left]

def cor_mand(lv, pn, c, n):
    if lv == -1:
        return ROCHA_C                          # frente do queixo
    if 4 <= pn <= 9:
        return GENGIVA if pn in (4, 9) else BOCA
    return ROCHA_C if n.z < -.3 else ROCHA

def labio_baixo_pts():
    right = [(x, (wo + wi) / 2, zl + .004) for x, wo, wi, zl, zf, zb in (MAND[4], MAND[2], MAND[1])]
    return right + [(-0.357, 0.0, 0.071)] + mirror(right[::-1])

LABIO_CIMA = [(-0.238, 0.110, 0.030), (-0.282, 0.082, 0.078), (-0.303, 0.036, 0.094)]

def labio_cima_pts():
    return LABIO_CIMA + [(-0.307, 0.0, 0.096)] + mirror(LABIO_CIMA[::-1])

def dente(root, tip, r, bend, segs):
    root, tip = Vector(root), Vector(tip)
    mid = root.lerp(tip, .5) + Vector(bend)
    return tube("dente", [root, mid, tip], [r, r * .66, r * .1], segs, lambda lv, pn, c, n: DENTE, cap0=False)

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

CENTRO_BOCA = Vector((-0.290, 0.0, 0.0))

def build_boca():
    pcs = [loft("mandibula", [mand_corte(*m) for m in MAND], cor_mand, cap1=False)]
    lb = labio_baixo_pts()
    rb = [(.007, .006) if abs(p[1]) > .1 else (.012, .010) for p in lb]
    pcs.append(tube("labio_baixo", lb, rb, 4, lambda lv, pn, c, n: LABIO, phase=0))
    lc = labio_cima_pts()
    rc = [(.007, .006) if abs(p[1]) > .1 else (.011, .009) for p in lc]
    pcs.append(tube("labio_cima", lc, rc, 4, lambda lv, pn, c, n: LABIO, phase=0))
    # Dentes de baixo: cone curvo de raiz grossa enterrada na borda de dentro do labio, ponta para cima e para
    # dentro da boca; os da frente maiores.
    for u in (.24, .34, .44, .56, .66, .76):
        p = ao_longo(lb, u)
        dentro = (CENTRO_BOCA - p); dentro.z = 0; dentro.normalize()
        big = 1.0 - abs(u - .5) * 1.2
        root = p + dentro * .009 + Vector((0, 0, -.003))
        tip = root + dentro * .007 + Vector((0, 0, .016 + .010 * big))
        pcs.append(dente(root, tip, .0058 + .0016 * big, -dentro * .003, 3))
    # Dentes de cima: dois caninos curtos atras do labio, ponta para baixo.
    for u in (.36, .64):
        p = ao_longo(lc, u)
        dentro = (CENTRO_BOCA - p); dentro.z = 0; dentro.normalize()
        root = p + dentro * .004 + Vector((0, 0, -.004))
        tip = root - dentro * .004 + Vector((0, 0, -.019))
        pcs.append(dente(root, tip, .0056, dentro * .002, 3))
    return pcs

# ---------------------------------------------------------------- nadadeiras
def cor_leque(C, borda=BORDA):
    def f(lv, pn, c, n):
        sec, lado = setor(pn, C)
        if sec < 0:
            return ROCHA_E
        if lv >= 1:
            return borda if sec % 2 == 0 else ROCHA_C
        return ROCHA_E if sec % 2 else ROCHA
    return f

def build_peitoral(s):
    # Leque largo, quase horizontal, apoiado no fundo: abre para o lado e para tras da cabeca.
    roots = [(-0.200, .130, -.046), (-0.166, .138, -.058), (-0.132, .136, -.066), (-0.098, .126, -.071),
             (-0.064, .112, -.073)]
    tips = [(-0.238, .208, -.066), (-0.192, .246, -.086), (-0.136, .260, -.098), (-0.080, .238, -.104),
            (-0.034, .188, -.102)]
    if s < 0:
        roots, tips = mirror(roots), mirror(tips)
    sag = lambda t, u: (0, 0, -.010 * math.sin(math.pi * t))
    return fan("peitoral", roots, tips, .024, .007, cor_leque(9), rows=(0, .6, 1), sag=sag, scallop=.92)

def build_caudal():
    roots = [(0.276, 0, z) for z in (-.040, -.027, -.014, -.001, .012)]
    tips = []
    for a in (-52, -26, 0, 25, 48):
        ar = math.radians(a)
        tips.append((0.290 + .156 * math.cos(ar), 0, -.016 + .140 * math.sin(ar)))
    return fan("caudal", roots, tips, .028, .006, cor_leque(9, ROCHA_C), rows=(0, .7, 1), scallop=.93)

def build_anal():
    roots = [(x, 0, -.048) for x in (.160, .195, .228)]
    tips = [(.178, 0, -.086), (.215, 0, -.090), (.250, 0, -.074)]
    return fan("anal", roots, tips, .016, .005, cor_leque(5), rows=(0, 1), scallop=.92)

# ---------------------------------------------------------------- a pedra viva: coral de galho, coral-cerebro, alga
def galho(pts, r0, ponta, segs=4):
    nl = len(pts) - 1
    rad = [r0 * (1 - .45 * i / nl) for i in range(len(pts))]
    return tube("coral", pts, rad, segs, lambda lv, pn, c, n: ponta if lv >= nl - 1 else CORAL, cap0=False)

def build_coral(galhos=True):
    pcs = []
    if not galhos:
        return pcs + build_vida()
    # Coral de galho na corcova, fora do centro: tronco curto que abre num tufo de seis pontas curvas e claras.
    base = Vector((-0.064, 0.016, 0.168))
    fork = base + Vector((.004, .002, .026))
    pcs.append(galho([base - Vector((0, 0, .02)), fork], .017, CORAL, segs=5))
    for d in [(-.040, .026, .046), (.030, -.026, .058), (-.012, -.036, .050), (.036, .030, .044),
              (-.026, -.004, .066), (.012, .038, .060)]:
        d = Vector(d)
        mid = fork + d * .45 + Vector((0, 0, .010))
        pcs.append(galho([fork, mid, fork + d], .011, CORAL_C))
    return pcs + build_vida()

def build_vida():
    pcs = []
    # Coral-copinho laranja no cangote esquerdo: tres tubos curtos com a boca amarela (polipo) em cima.
    for (x, y, h, r, tz) in [(-0.150, -0.058, .026, .010, (-.15, -.25)), (-0.128, -0.070, .020, .009, (.2, -.35)),
                             (-0.160, -0.080, .016, .008, (-.1, -.55))]:
        z0 = 0.118
        d = Vector((tz[0], tz[1], 1)).normalized()
        pts = [Vector((x, y, z0 - .010)), Vector((x, y, z0)) + d * h]
        pcs.append(tube("copinho", pts, [r * .85, r * 1.1], 6,
                        lambda lv, pn, c, n: TUBO_C if pn == -1 else TUBO, cap0=False))
    # Alga: uma fita larga saindo de cima de cada olho e deitando para tras (sobrancelha de ranzinza).
    def fita(p0, d, comp, larg, side):
        p0, d, side = Vector(p0), Vector(d).normalized(), Vector(side).normalized()
        pts = [p0 + d * comp * t + side * .008 * math.sin(t * 4) + Vector((0, 0, .010 * math.sin(t * 3))) for t in (0, .5, 1)]
        return tube("alga", pts, [(larg, .002), (larg * .9, .0018), (larg * .35, .001)], 3,
                    lambda lv, pn, c, n: ALGA_C if lv >= 1 else ALGA, up=tuple(d.cross(side)), cap0=False)
    for s_ in (-1, 1):
        pcs.append(fita((-0.228, s_ * .050, .160), (1, s_ * .35, .35), .052, .012, (0, s_, 0)))
    return pcs

# ---------------------------------------------------------------- drip: caranguejo-ermitao morando nas costas
# A pedra viva virou endereco: um ermitao laranja de concha espiral se mudou para a corcova (no lugar do coral de
# galho), sai da concha olhando para a frente por cima da cabeca do peixe, garra grande levantada, pernas
# agarradas no dorso.
CONCHA, CONCHA_F, CONCHA_B = "#ffdaa8", "#a0602e", "#ebcdc1"
CARANG, CARANG_E, CARANG_C = "#f07b50", "#a84039", "#ffbea1"
PRETO = "#060814"

def build_eremita():
    pcs = []
    # Concha: tubo em espiral conica (cada volta encosta na anterior); faixa marrom segue a espiral (painel fixo).
    A = Vector((0.30, 0.10, 1.0)).normalized()          # eixo, apontando para a ponta da espira
    U = Vector((0.0, -1.0, 0.0))
    U = (U - A * U.dot(A)).normalized()
    V = A.cross(U)
    C = Vector((-0.030, 0.040, 0.190))
    pts, rad = [], []
    n, voltas, L, R0, r0 = 13, 2.3, .120, .040, .046
    for i in range(n):
        t = i / (n - 1)
        th = 2 * math.pi * voltas * t
        g = 1 - t
        pts.append(C + A * L * t ** .8 + (U * math.cos(th) + V * math.sin(th)) * R0 * g)
        rad.append(r0 * g ** 1.1 + .0025)
    def cor_concha(lv, pn, c, nn):
        if lv == -1:
            return CARANG_E
        if lv == 0:
            return CONCHA_B                             # labio da abertura
        return CONCHA_F if pn in (1, 2) else CONCHA
    pcs.append(tube("concha", pts, rad, 6, cor_concha, up=tuple(A)))
    ap = pts[0]                                         # centro da abertura
    fr = (pts[0] - pts[1]); fr.z = 0; fr.normalize()    # para onde a abertura olha (frente do ermitao)
    lado = Vector((0, 0, 1)).cross(fr).normalized()
    up = Vector((0, 0, 1))
    E = 1.45                                            # escala do ermitao
    def P_(f, l, u):
        return ap + (fr * f + lado * l + up * u) * E
    cor = lambda c1, c2=None: (lambda lv, pn, c, nn: (c2 or c1) if lv % 2 else c1)
    # Cabeca/carapaca saindo da abertura.
    pcs.append(tube("carapaca", [P_(-.012, 0, -.004), P_(.014, 0, .000), P_(.030, 0, .004)],
                    [(.020 * E, .016 * E), (.018 * E, .015 * E), (.010 * E, .009 * E)], 6, cor(CARANG, CARANG), cap0=False))
    # Olhos no pedunculo.
    for s_ in (-1, 1):
        base = P_(.026, s_ * .007, .010)
        topo = P_(.034, s_ * .016, .040)
        pcs.append(tube("pedunculo", [base, topo], [.0035 * E, .003 * E], 4, cor(CARANG_C), cap0=False))
        pcs.append(tube("olho", [topo - up * .002 * E, topo + (up * .006 + fr * .002) * E, topo + up * .011 * E],
                        [.0055 * E, .0062 * E, .001], 5, cor(PRETO)))
        # Antena: fina, comprida, para a frente e para cima.
        pcs.append(tube("antena", [P_(.030, s_ * .004, .006), P_(.070, s_ * .022, .030), P_(.110, s_ * .040, .024)],
                        [.0018 * E, .0013 * E, .0005], 3, cor(CARANG_E), cap0=False))
    # Garra grande (direita), levantada: braco, palma bojuda, dedo fixo e dedo movel abertos.
    def garra(s_, k):
        k *= E
        out = []
        kk = k / E
        ombro, cot, pulso = P_(.010, s_ * .016, -.006), P_(.030, s_ * .040 * kk, .010 * kk), P_(.050 * kk, s_ * .042 * kk, .030 * kk)
        out.append(tube("braco", [ombro, cot, pulso], [.0055 * k, .005 * k, .0055 * k], 5, cor(CARANG, CARANG_E), cap0=False))
        palma_f = pulso + fr * .030 * k + up * .010 * k
        out.append(tube("palma", [pulso, pulso.lerp(palma_f, .5) + up * .002, palma_f],
                        [(.010 * k, .012 * k), (.013 * k, .015 * k), (.009 * k, .011 * k)], 6, cor(CARANG), cap0=False))
        fixo = palma_f + fr * .026 * k - up * .006 * k
        movel = palma_f + fr * .022 * k + up * .016 * k
        dedo = lambda lv, pn, c, nn: CARANG_C if lv >= 1 else CARANG
        out.append(tube("dedo", [palma_f - up * .004 * k, palma_f.lerp(fixo, .5) - up * .002 * k, fixo],
                        [.0055 * k, .004 * k, .0008], 4, dedo, cap0=False))
        out.append(tube("dedo", [palma_f + up * .004 * k, palma_f.lerp(movel, .5) + up * .004 * k, movel],
                        [.0050 * k, .0035 * k, .0008], 4, dedo, cap0=False))
        return out
    pcs += garra(-1, 1.0)                               # garra grande do lado que a folha mostra
    pcs += garra(1, .62)
    # Duas pernas de cada lado agarradas no dorso: coxa sobe e abre, canela desce, ponta clara fincada na pele.
    for s_ in (-1, 1):
        for f in (.006, -.012):
            quadril = P_(f, s_ * .014, -.010)
            joelho = P_(f + .010, s_ * .034, .006)
            tornoz = P_(f + .016, s_ * .046, -.016)
            pe = P_(f + .020, s_ * .048, -.030)
            pcs.append(tube("perna", [quadril, joelho, tornoz, pe], [.0050 * E, .0046 * E, .0036 * E, .0008], 4,
                            lambda lv, pn, c, nn: CARANG_C if lv >= 2 else (CARANG_E if lv == 1 else CARANG), cap0=False))
    return pcs

# ---------------------------------------------------------------- montagem
def monta(drip=False):
    P.clear()
    corpo = build_corpo()
    olhos = P.eye(corpo, x=-0.220, z=0.150, r=0.015, rim=OLHO_ARO, look=(0.3, 0.4))
    pcs = [corpo, *olhos, *build_boca(), build_peitoral(1), build_peitoral(-1), build_caudal(), build_anal(),
           *build_coral(galhos=not drip)]
    if drip:
        pcs += build_eremita()
    conta = {}
    for o in pcs:
        nm = o.name.split(".")[0]
        conta[nm] = conta.get(nm, 0) + ntris(o)
    print(f"[pedra_coral{'_drip' if drip else ''}] tris por peca:", conta, "total", sum(conta.values()))
    return pcs

if __name__ == "__main__":
    P.export(FID, monta(), base=BASE)
    P.export(FID + "_drip", monta(drip=True), base=BASE)
    P.sheet([FID])
