"""Peixe-lobo (Geleira do Norte), base Anglerfish, morde (AttackingFish). Grupo Bocudos.

Referencia: peixe-lobo-do-atlantico (Anarhichas lupus). O que faz a especie ser reconhecida (e o que a separa do
peixe-pescador, que usa o mesmo esqueleto):
1. Corpo alongado, quase de enguia, achatado dos lados e afinando sem pedunculo marcado ate uma cauda pequena e
   redonda; altura do corpo ~1/4 do comprimento (o pescador e uma bola).
2. Cabecao rombudo: testa alta e convexa que cai quase reta ate o focinho curto; bochecha cheia, olho pequeno no
   alto da cabeca, quase no perfil.
3. Labios grossos e boca terminal; caninos conicos e grossos para FORA na frente das duas mandibulas (presas de
   lobo) e molares redondos atras.
4. Dorsal longa e continua da nuca ate a cauda, de altura quase constante; anal longa da metade do corpo ate a
   cauda; peitoral grande e redonda logo atras do operculo; sem pelvica.
5. Cinza-azulado com 10 faixas verticais escuras e irregulares que descem do dorso e continuam na dorsal; barriga
   clara.

Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/peixe_lobo.py
Saidas: assets/models/fish_peixe_lobo.htfm, fish_peixe_lobo_drip.htfm, build/previews/peixes/peixe_lobo.png
"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import plib as P
import bmesh, math
from mathutils import Vector

FID, BASE = "peixe_lobo", "Anglerfish"
H = P.H

# ---------------------------------------------------------------- paleta (pixels de blender/palette.png)
AZUL, AZUL_E, AZUL_C = "#616f76", "#434d52", "#8794a5"   # cinza-azulado do flanco, do dorso e claro
FAIXA = "#31373b"                                        # faixas escuras
BARRIGA, BARRIGA_C = "#a5a6a8", "#cccccc"
LABIO = "#8794a5"
BOCA, GENGIVA = "#5e3737", "#bc7171"
DENTE, DENTE_R = "#ebe3c1", "#c3bb74"                    # marfim e a raiz amarelada
OLHO_ARO = "#a59c87"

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


# ---------------------------------------------------------------- corpo (perfil medido + aneis onde a cor muda)
# Rodada 2: o corpo atras da cabeca era um cone (tabela com largura caindo em linha reta) e as faixas eram niveis
# inteiros com profundidades em degrau (xadrez). Agora o PERFIL e uma tabela de secoes-chave interpolada sem
# overshoot (PCHIP), e os aneis do corpo nao ficam em x fixo: cada faixa tem dois aneis proprios (borda da frente e
# de tras) que se inclinam para tras e se estreitam ao descer pelo flanco. A faixa e exatamente o nivel entre os
# dois aneis, a borda de cima/baixo cai num vertice da secao, e a dorsal nasce nos mesmos aneis (a faixa continua
# na nadadeira).
ANG = [0, 22, 46, 70, 94, 120, 150, 180, -150, -120, -94, -70, -46, -22]   # 0 = dorso, 180 = barriga
NA = len(ANG)

# x, topo, cintura (altura da maior largura), fundo, meia largura
CABECA = [
    (-0.358, 0.012, 0.000, -0.010, 0.022),   # 0 ponta do focinho (labio de cima embaixo)
    (-0.350, 0.050, 0.006, -0.014, 0.046),
    (-0.334, 0.094, 0.012, -0.020, 0.066),   # testa cai quase reta ate o focinho
    (-0.311, 0.122, 0.016, -0.030, 0.082),
    (-0.284, 0.138, 0.016, -0.048, 0.093),   # 4 olho
    (-0.254, 0.144, 0.012, -0.076, 0.100),   # 5 canto da boca, bochecha
    (-0.222, 0.144, 0.004, -0.094, 0.102),
    (-0.194, 0.139, 0.000, -0.098, 0.099),   # 7 borda do operculo (aba levantada so no flanco)
]
# Corpo: dorso quase reto que so cai no ultimo terco; barriga cheia logo atras da peitoral; visto de cima a largura
# fica cheia ate o meio e afina em curva (nao em reta) ate a cauda.
CORPO = [
    (-0.187, 0.136, -0.002, -0.091, 0.090),  # logo atras da guelra: o dorso continua a nuca, sem degrau
    (-0.130, 0.132, -0.006, -0.095, 0.089),  # barriga cheia
    (-0.080, 0.128, -0.008, -0.094, 0.087),
    (-0.030, 0.123, -0.008, -0.090, 0.084),
    (0.020, 0.116, -0.008, -0.084, 0.079),   # corpo cheio ate o meio (visto de cima nao e cone)
    (0.070, 0.105, -0.008, -0.075, 0.070),
    (0.120, 0.092, -0.007, -0.063, 0.058),
    (0.170, 0.076, -0.006, -0.051, 0.044),   # so o ultimo terco afina
    (0.215, 0.060, -0.005, -0.039, 0.030),
    (0.255, 0.045, -0.004, -0.029, 0.019),
    (0.292, 0.032, -0.003, -0.021, 0.011),   # fim do corpo (a caudal nasce aqui)
]
PERFIL = CABECA + CORPO
OLHO_K, OPERC_K = 4, 7
CORPO_K0 = len(CABECA)                         # primeiro anel do corpo (atras da guelra)

def _pchip(xs, ys):
    """Interpolacao cubica monotona (Fritsch-Carlson): passa nos pontos e nao estufa no degrau do operculo."""
    n = len(xs)
    h = [xs[i + 1] - xs[i] for i in range(n - 1)]
    d = [(ys[i + 1] - ys[i]) / h[i] for i in range(n - 1)]
    m = [d[0]] + [0.0 if d[i - 1] * d[i] <= 0 else
                  (w1 + w2) / ((w1 / d[i - 1]) + (w2 / d[i]))
                  for i in range(1, n - 1)
                  for w1, w2 in [(2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1])]] + [d[-1]]
    def f(x):
        if x <= xs[0]:
            return ys[0]
        if x >= xs[-1]:
            return ys[-1]
        i = max(k for k in range(n - 1) if xs[k] <= x)
        t = (x - xs[i]) / h[i]
        h00, h10 = 2 * t ** 3 - 3 * t ** 2 + 1, t ** 3 - 2 * t ** 2 + t
        h01, h11 = -2 * t ** 3 + 3 * t ** 2, t ** 3 - t ** 2
        return h00 * ys[i] + h10 * h[i] * m[i] + h01 * ys[i + 1] + h11 * h[i] * m[i + 1]
    return f

_PF = [_pchip([s[0] for s in PERFIL], [s[i] for s in PERFIL]) for i in (1, 2, 3, 4)]

def perfil(x):
    return [f(x) for f in _PF]

def quilha(x):
    """Quanto o dorso afina em quilha (onde a dorsal nasce): nada na cabeca, cheio no corpo."""
    return .42 * min(1.0, max(0.0, (x + 0.200) / 0.060))

def secao(x, a, folga=0.0):
    """Ponto da pele na posicao x e no angulo a (graus, 0 = dorso, + = lado direito/+Y), afastado `folga` metros
    para fora do eixo da secao. A secao nao e uma elipse: dorso em quilha, maior largura abaixo do meio,
    barriga redonda."""
    zt, zm, zb, w = perfil(x)
    ar = math.radians(a)
    s, c = math.sin(ar), math.cos(ar)
    n = 2.1 if c >= 0 else 2.5
    y = w * math.copysign(abs(s) ** (2 / n), s)
    if c > 0:
        y *= 1 - quilha(x) * c ** 3
    h = (zt - zm) if c >= 0 else (zm - zb)
    z = zm + h * math.copysign(abs(c) ** (2 / n), c)
    p = Vector((x, y, z))
    if folga:
        d = Vector((0, y, z - zm))
        if d.length > 1e-6:
            p += d.normalized() * folga
    return p

# Faixas do peixe-lobo (10, como no bicho): x do centro no dorso, largura no dorso, ate que angulo descem
# (sempre um vertice de ANG) e quanto se inclinam para tras ate a barriga. Larguras, inclinacoes e profundidades
# variam como no peixe de verdade (faixas irregulares, umas mais curtas).
FAIXAS = [
    (-0.150, 0.026, 94, .004),
    (-0.104, 0.032, 120, .010),
    (-0.059, 0.026, 94, -.002),
    (-0.014, 0.033, 120, .012),
    (0.030, 0.024, 70, .002),
    (0.071, 0.030, 120, .010),
    (0.111, 0.025, 94, .000),
    (0.150, 0.027, 120, .008),
    (0.189, 0.022, 94, .005),
    (0.226, 0.020, 70, .003),
]

def _anel_faixa(c, wt, fundo, lean, lado):
    def f(a):
        m = min(1.0, abs(a) / fundo)
        largura = wt * (1 - .62 * m)                    # sela larga no dorso, cunha fina no flanco
        return c + lado * largura / 2 + lean * (abs(a) / 180) ** .8
    return f

def aneis_corpo():
    """Lista de funcoes x(a) dos aneis do corpo, em ordem, e o nivel (indice do anel da frente) de cada faixa."""
    xs = [lambda a: CORPO[0][0]]
    niveis = []
    for c, wt, fundo, lean in FAIXAS:
        niveis.append((CORPO_K0 + len(xs) - 1 + 1, fundo))
        xs.append(_anel_faixa(c, wt, fundo, lean, -1))
        xs.append(_anel_faixa(c, wt, fundo, lean, +1))
    for x in (0.262, CORPO[-1][0]):
        xs.append(lambda a, x=x: x)
    return xs, niveis

ANEIS_CORPO, NIVEIS_FAIXA = aneis_corpo()

def faixa(lv):
    """Angulo ate onde desce a faixa do nivel lv (None = sem faixa)."""
    for l, fundo in NIVEIS_FAIXA:
        if l == lv:
            return fundo
    return None

def anel_cabeca(k):
    x = CABECA[k][0]
    row = []
    for j, a in enumerate(ANG):
        p = secao(x, a)
        if k in (OLHO_K, OLHO_K + 1) and abs(a) == 46:          # arco da sobrancelha sobre o olho
            p.y *= 1.06; p.z += .004
        if k in (5, 6) and 70 <= abs(a) <= 120:                 # bochecha cheia
            p.y *= 1.05
        if k == OPERC_K and 70 <= abs(a) <= 150:                # aba do operculo levantada (so no flanco)
            p.y *= 1.03
        if 3 <= k <= 6:                                         # cabeca nao e torneada: um pouco de calombo
            f = 1 + .03 * (hsh(k, j, 5) - .5) * 2
            p.y *= f
        row.append(tuple(p))
    return row

def build_corpo():
    rows = [anel_cabeca(k) for k in range(len(CABECA))]
    for i, fx in enumerate(ANEIS_CORPO):
        row = []
        for a in ANG:
            p = secao(fx(a), a)
            if i == 0 and abs(a) <= 46:                          # nuca: o 1o anel do corpo emenda na cabeca
                q = Vector(rows[OPERC_K][ANG.index(a)])
                p = Vector((p.x, q.y * .97, q.z - .002))
            row.append(tuple(p))
        rows.append(tuple(row))
    # aneis nao podem se cruzar em nenhum angulo
    for j in range(NA):
        xs = [r[j][0] for r in rows]
        assert all(b > a for a, b in zip(xs, xs[1:])), f"aneis cruzando no angulo {ANG[j]}"
    return loft("corpo", rows, cor_corpo, cap1=True), rows

def cor_corpo(lv, pn, c, n):
    if lv == -1:
        return AZUL_C
    a0, a1 = ANG[pn - 1], ANG[pn]
    amin, amax = min(abs(a0), abs(a1)), max(abs(a0), abs(a1))
    if lv >= len(CABECA) + len(ANEIS_CORPO) - 1:
        return AZUL                                          # tampa do fim do corpo
    if amin >= 150:
        return BARRIGA_C if lv < CORPO_K0 else BARRIGA
    if lv == OPERC_K:
        if amax <= 70:                                       # por cima a nuca continua o dorso
            return AZUL
        if amin >= 70 and amax <= 150:
            return AZUL_E                                    # fenda da guelra: curta e baixa, na frente da peitoral
        return BARRIGA if amin >= 150 else AZUL_E
    f = faixa(lv)
    if f is not None and amax <= f:
        return FAIXA
    if lv < OPERC_K:                                         # cabeca: topo escuro pintado, bochecha clara
        if amax <= 46:                                       # topo mosqueado nos tons do dorso (nao e capacete)
            h = hsh(lv, pn, 2)
            return FAIXA if h > .78 else (AZUL_E if h > .40 else AZUL)
        if amin >= 120:
            return BARRIGA_C
        return AZUL_C if amin >= 94 else AZUL
    if amin >= 120:
        return AZUL_C                                        # flanco de baixo clareia ate a barriga
    return AZUL_E if amax <= 22 else AZUL

# ---------------------------------------------------------------- boca: mandibula entreaberta, labios grossos, presas
# x, largura de fora, de dentro, altura do labio, piso, fundo do queixo
MAND = [
    (-0.356, 0.020, 0.002, -0.052, -0.054, -0.064),
    (-0.349, 0.040, 0.022, -0.054, -0.062, -0.080),
    (-0.331, 0.058, 0.042, -0.054, -0.068, -0.092),
    (-0.303, 0.070, 0.055, -0.050, -0.070, -0.100),
    (-0.272, 0.077, 0.062, -0.044, -0.068, -0.103),
    (-0.242, 0.078, 0.060, -0.040, -0.064, -0.100),
]

def mand_corte(x, wo, wi, zl, zf, zb):
    H_ = zl - zb
    right = [(.62 * wo, zb + .06 * H_), (.94 * wo, zb + .45 * H_), ((wo + wi) / 2, zl), (wi, zl - .006), (.6 * wi, zf)]
    left = [(-y, z) for y, z in reversed(right)]
    return [(x, y, z) for y, z in [(0, zb)] + right + [(0, zf)] + left]

def cor_mand(lv, pn, c, n):
    if lv == -1:
        return AZUL_C
    if 4 <= pn <= 9:
        return GENGIVA if pn in (4, 9) else BOCA
    return BARRIGA_C if n.z < -.5 else AZUL

def labio_baixo_pts():
    right = [(x, (wo + wi) / 2, zl + .003) for x, wo, wi, zl, zf, zb in (MAND[4], MAND[3], MAND[2], MAND[1])]
    return right + [(-0.360, 0.0, -0.049)] + mirror(right[::-1])

LABIO_CIMA = [(-0.258, 0.082, -0.036), (-0.296, 0.074, -0.022), (-0.326, 0.058, -0.012), (-0.347, 0.034, -0.007)]

def labio_cima_pts():
    return LABIO_CIMA + [(-0.358, 0.0, -0.006)] + mirror(LABIO_CIMA[::-1])

def presa(root, tip, r, bend, segs=5):
    """Canino conico grosso: raiz amarelada enterrada no labio, ponta marfim curva."""
    root, tip = Vector(root), Vector(tip)
    mid = root.lerp(tip, .45) + Vector(bend)
    return tube("dente", [root, mid, tip], [r, r * .72, r * .08], segs,
                lambda lv, pn, c, n: DENTE_R if lv == 0 else DENTE, cap0=False)

def build_boca():
    pcs = [loft("mandibula", [mand_corte(*m) for m in MAND], cor_mand, cap1=False)]
    lb = labio_baixo_pts()
    rb = [(.010, .009) if abs(p[1]) < .06 else (.007, .006) for p in lb]
    pcs.append(tube("labio_baixo", lb, rb, 5, lambda lv, pn, c, n: LABIO))
    lc = labio_cima_pts()
    rc = [(.011, .010) if abs(p[1]) < .06 else (.007, .006) for p in lc]
    pcs.append(tube("labio_cima", lc, rc, 5, lambda lv, pn, c, n: LABIO))
    # Presas de cima: dois pares grossos na frente, para baixo, para a frente e abrindo para fora; passam na frente
    # do labio de baixo (presas de lobo para fora).
    for y, L, r in [(.012, .046, .0092), (.032, .036, .0078)]:
        for s in (-1, 1):
            root = Vector((-0.350 + 55 * y * y, s * y, -0.004))
            tip = root + Vector((-.018, s * (.006 + y * .35), -L))
            pcs.append(presa(root, tip, r, (-.006, 0, 0)))
    # Presas de baixo: entre as de cima, para cima, para a frente e para fora, passando na frente do labio de cima.
    for y, L, r in [(.022, .040, .0088), (.044, .028, .0070)]:
        for s in (-1, 1):
            root = Vector((-0.352 + 50 * y * y, s * y, -0.050))
            tip = root + Vector((-.020, s * (.008 + y * .35), L))
            pcs.append(presa(root, tip, r, (-.007, 0, 0)))
    # Molares: domos baixos no piso da boca, atras das presas.
    for x in (-0.306,):
        for s in (-1, 1):
            p = Vector((x, s * .040, -0.062))
            pcs.append(tube("molar", [p, p + Vector((0, 0, .006)), p + Vector((0, 0, .009))], [.0062, .0055, .002], 5,
                            lambda lv, pn, c, n: DENTE, cap0=False))
    return pcs

# ---------------------------------------------------------------- nadadeiras (raios nos mesmos aneis do corpo)
def _raios(rows, ks, j, altura, recuo, dentro):
    """Raizes no vertice j (0 = dorso, 7 = barriga) dos aneis ks, enterradas `dentro`; pontas a `altura(t)` acima
    (ou abaixo) e recuadas `recuo` para tras."""
    sgn = 1 if j == 0 else -1
    roots, tips = [], []
    for i, k in enumerate(ks):
        x, y, z = rows[k][j]
        t = i / (len(ks) - 1)
        roots.append((x, 0, z - sgn * dentro))
        tips.append((x + recuo, 0, z + sgn * altura(t)))
    return roots, tips

def build_dorsal(rows):
    # Dorsal longa e continua da nuca ate a cauda, de altura quase constante: nasce baixa no cangote, sobe logo,
    # corre reta e baixa um pouco no fim, quase emendando na caudal. Um raio em cada anel do corpo: as faixas do
    # flanco sobem e continuam na nadadeira.
    ks = list(range(CORPO_K0, len(rows) - 1))
    def altura(t):
        return .014 + .028 * min(1, t * 5) - .010 * max(0, t - .7) / .3
    roots, tips = _raios(rows, ks, 0, altura, .012, .006)
    C = 2 * len(ks) - 1
    def cor(lv, pn, c, n):
        sec, lado = setor(pn, C)
        if sec < 0:
            return AZUL_E
        if faixa(CORPO_K0 + sec) is not None:
            return FAIXA
        return AZUL_E
    return fan("dorsal", roots, tips, .009, .003, cor, rows=(0, 1), scallop=.95, mem=.8)

def build_anal(rows):
    # Anal da metade do corpo ate a cauda, mais baixa que a dorsal.
    ks = [k for k in range(CORPO_K0, len(rows) - 1) if rows[k][7][0] > -0.030]
    def altura(t):
        return .010 + .016 * min(1, t * 4) - .006 * max(0, t - .7) / .3
    roots, tips = _raios(rows, ks, 7, altura, .010, .005)
    C = 2 * len(ks) - 1
    def cor(lv, pn, c, n):
        return AZUL_E if lv >= 1 else AZUL
    return fan("anal", roots, tips, .008, .003, cor, rows=(0, 1), scallop=.95, mem=.8)

def build_caudal():
    # Cauda pequena e redonda (vassoura), sem forquilha.
    x0 = CORPO[-1][0] - .010
    roots = [(x0, 0, z) for z in (-.016, -.009, -.002, .005, .012, .019)]
    tips = []
    for a in (-64, -38, -13, 13, 38, 64):
        ar = math.radians(a)
        tips.append((x0 + .056 * math.cos(ar) + .010, 0, .002 + .046 * math.sin(ar)))
    def cor(lv, pn, c, n):
        sec, lado = setor(pn, 11)
        return AZUL_C if lv >= 1 else (FAIXA if sec % 2 else AZUL_E)
    return fan("caudal", roots, tips, .011, .003, cor, rows=(0, .6, 1), scallop=.92)

def build_peitoral(s):
    # Leque grande e redondo logo atras do operculo, baixo no flanco, encostado para tras.
    roots = [(-0.188, .074, z) for z in (-.062, -.051, -.040, -.029, -.018, -.007)]
    tips = []
    for a in (-72, -46, -20, 6, 32, 56):
        ar = math.radians(a)
        tips.append((-0.188 + .104 * math.cos(ar) + .012, .112, -.032 + .072 * math.sin(ar)))
    if s < 0:
        roots, tips = mirror(roots), mirror(tips)
    def cor(lv, pn, c, n):
        sec, lado = setor(pn, 11)
        if lv >= 1:
            return AZUL_C
        return AZUL if sec % 2 else AZUL_E
    sag = lambda t, u: (0, s * .010 * math.sin(math.pi * t), 0)
    return fan("peitoral", roots, tips, .012, .004, cor, rows=(0, .6, 1), scallop=.92, sag=sag)

# ---------------------------------------------------------------- montagem
def monta(drip=False):
    P.clear()
    corpo, rows = build_corpo()
    olhos = P.eye(corpo, x=-0.282, z=0.076, r=0.018, rim=OLHO_ARO, look=(0.35, 0.1))
    pcs = [corpo, *olhos, *build_boca(), build_dorsal(rows), build_anal(rows), build_caudal(),
           build_peitoral(1), build_peitoral(-1)]
    if drip:
        pcs += build_vovo(corpo)
    conta = {}
    for o in pcs:
        nm = o.name.split(".")[0]
        conta[nm] = conta.get(nm, 0) + ntris(o)
    print(f"[peixe_lobo{'_drip' if drip else ''}] tris por peca:", conta, "total", sum(conta.values()))
    return pcs

# ---------------------------------------------------------------- drip: o lobo disfarcado de vovo (Chapeuzinho)
# Touca de dormir branca e fofa com babado em volta da cara e laco rosa amarrado embaixo do queixo, e oculos de aro
# redondo dourado em volta dos olhos (ponte por cima do focinho, hastes enfiadas embaixo da touca). As presas
# continuam para fora: "vovo, que dentes grandes voce tem".
TOUCA, TOUCA_E, BABADO, FITA, FITA_E, ARO = "#ebc1de", "#dcdcdc", "#ffffff", "#f0509b", "#ab3986", "#f0bb50"

def superficie(x, a, folga=0.0):
    """Ponto da pele (mesma secao do corpo) para assentar a touca, a fita e os oculos."""
    return secao(x, a, folga)

def build_vovo(corpo):
    pcs = []
    # Touca: casca fofa da testa a nuca. A borda da frente desce inclinada para tras dos olhos (a cara fica livre).
    angs = [-88, -66, -44, -22, 0, 22, 44, 66, 88]
    def borda(a):
        return -0.318 + .086 * (abs(a) / 88) ** 1.4
    rows = []
    us = (0, .2, .45, .7, .9, 1.04, 1.12)
    for u in us:
        fora, dentro = [], []
        for a in angs:
            xf = borda(a)
            x = xf + (-0.160 - xf) * min(u, 1.0)
            puf = .010 + .034 * math.sin(math.pi * min(1, u * .9)) * (1 - (abs(a) / 105) ** 2)
            if u > 1.0:                                 # nuca franzida: a touca fecha num saquinho atras
                x += (u - 1.0) * .25
                puf = .022 - (u - 1.0) * 150 * .0012
            fora.append(superficie(x, a, puf + .004))
            dentro.append(superficie(x, a, .001 + (u > 1.0) * .010))
        rows.append(fora + dentro[::-1])
    def cor_touca(lv, pn, c, n):
        return TOUCA_E if lv == 0 else TOUCA
    pcs.append(loft("touca", rows, cor_touca, cap0=False))
    # Babado: fita franzida em zigue-zague contornando a borda da frente, saindo um pouco para fora.
    pts, rad = [], []
    for i in range(19):
        a = -88 + 176 * i / 18
        p = superficie(borda(a) - .006, a, .020 if i % 2 == 0 else .014)
        pts.append(p)
        rad.append((.013, .004) if i % 2 == 0 else (.007, .008))
    pcs.append(tube("babado", pts, rad, 4, lambda lv, pn, c, n: BABADO, up=(1, 0, 0)))
    # Fita rosa: desce das bordas da touca por tras das bochechas e se amarra num laco embaixo do queixo.
    no = Vector((-0.250, 0.0, -0.112))
    for s_ in (-1, 1):
        a0 = superficie(borda(88 * s_) + .006, 88 * s_, .010)
        m1 = superficie(-0.236, 120 * s_, .010)
        m2 = superficie(-0.244, 155 * s_, .010)
        pcs.append(tube("fita", [a0, m1, m2, no + Vector((0, s_ * .008, .002))], [(.006, .002)] * 4, 4,
                        lambda lv, pn, c, n: FITA, up=(1, 0, 0)))
        # Alcas do laco: argola achatada para cada lado.
        alca = [no + Vector((0, s_ * .006, 0)), no + Vector((-.018, s_ * .030, -.008)),
                no + Vector((-.006, s_ * .050, -.014)), no + Vector((.014, s_ * .036, -.008)),
                no + Vector((.004, s_ * .008, -.002))]
        pcs.append(tube("laco", alca, [(.010, .0025)] * 5, 4, lambda lv, pn, c, n: FITA, up=(0, 0, 1)))
        # Pontas soltas da fita.
        pcs.append(tube("laco", [no, no + Vector((.006, s_ * .010, -.016)), no + Vector((.014, s_ * .016, -.030))],
                        [(.006, .0018), (.0055, .0016), (.005, .0014)], 4, lambda lv, pn, c, n: FITA_E, up=(0, 1, 0)))
    pcs.append(tube("no", [no + Vector((-.006, 0, 0)), no + Vector((.006, 0, 0))], [.010, .010], 6,
                    lambda lv, pn, c, n: FITA_E))
    # Oculos de vovo: aro redondo dourado em volta de cada olho, ponte por cima do focinho, haste para tras.
    cor_aro = lambda lv, pn, c, n: ARO
    frentes = []
    for s_ in (-1, 1):
        ok, p, n, _ = corpo.ray_cast(Vector((-0.282, s_ * 2.0, 0.076)), Vector((0, -s_, 0)))
        assert ok
        n = n.normalized()
        tx = Vector((1, 0, 0))
        lado = (tx - n * tx.dot(n)).normalized()
        cima = n.cross(lado).normalized()
        if cima.z < 0:
            cima = -cima
        c0 = p + n * .012
        R = .030
        circ = [c0 + (lado * math.cos(t) + cima * math.sin(t)) * R
                for t in [2 * math.pi * i / 10 for i in range(11)]]
        pcs.append(tube("aro", circ, [.0028] * 11, 4, cor_aro, cap0=False, cap1=False))
        frentes.append(c0 - lado * R)
        tras = c0 + lado * R
        pcs.append(tube("haste", [tras, tras + Vector((.030, 0, .012)), superficie(-0.226, 62 * s_, .006)],
                        [.0022] * 3, 4, cor_aro))
    meio = superficie(-0.326, 0, .010)
    pcs.append(tube("ponte", [frentes[0], meio + Vector((0, -.018, -.004)), meio, meio + Vector((0, .018, -.004)), frentes[1]],
                    [.0024] * 5, 4, cor_aro))
    return pcs

if __name__ == "__main__":
    P.export(FID, monta(), base=BASE)
    P.export(FID + "_drip", monta(drip=True), base=BASE)
    P.sheet([FID])
