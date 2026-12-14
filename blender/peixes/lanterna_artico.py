"""Peixe-lanterna-artico (Geleira), base Piranha (AttackingFish, morde). Normal + drip (pisca-pisca de Natal).
Uso (da raiz do repo):
    blender --background --factory-startup --python-exit-code 1 --python blender/peixes/lanterna_artico.py
Saidas: assets/models/fish_lanterna_artico.htfm, fish_lanterna_artico_drip.htfm, build/previews/peixes/lanterna_artico.png

Referencia: peixe-lanterna-glacial (Benthosema glaciale), o mictofideo do Atlantico Norte e do Artico.
O que o distingue (e o que foi modelado):
1. Olho enorme de peixe de profundidade, um terco da cabeca, quase encostado no perfil de cima; pupila preta
   grande com iris prateada fina.
2. Focinho curto e rombudo; boca terminal enorme e obliqua, a maxila passa para tras do olho.
3. Fotoforos em FILEIRAS, nao espalhados: PO (garganta ate a pelvica), VO (pelvica ate a anal), AO ao longo da
   anal e do pedunculo, SAO subindo em diagonal no flanco, um par no opérculo e Prc na base da cauda.
4. Nadadeira adiposa (aba carnuda sem raios entre a dorsal e a cauda), traco da ordem dos mictofideos.
5. Dorsal no meio do corpo, anal comprida comecando sob o fim da dorsal, pedunculo fino e cauda bifurcada.
6. Corpo comprimido, dorso quase preto azulado, faixa ardosia no flanco de baixo (onde correm as fileiras), e a
   bochecha e o opérculo prateados (os mictofideos tem a face espelhada); a borda do opérculo marca a nuca.
Tamanho: o da Piranha (0,60 m). O corpo e bem mais baixo e estreito que o dela, entao ja le como peixe pequeno;
mudar o comprimento mudaria o esqueleto e a caixa de colisao sem ganho.
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import bpy, bmesh, math
from mathutils import Vector, Matrix

FID = "lanterna_artico"
BASE = "Piranha"

# ---------------------------------------------------------------- cores (paleta do jogo)
DORSO = "#0e142b"      # azul quase preto
FLANCO = "#14243c"     # azul profundo
FLANCO_BAIXO = "#283943"  # ardosia prateada: faixa onde correm as fileiras de fotoforos
VENTRE = "#14243c"     # quilha da barriga, volta a escurecer
PRATA = "#516787"      # bochecha e opérculo prateados (os mictofideos tem a face espelhada)
GUELRA = "#0a0a1e"     # sombra da borda do opérculo
MAXILA = "#516787"     # osso da maxila, prata azulado
BOCA = "#541c1c"       # interior da boca
DENTE = "#eeeeee"
NADAD = "#0e1a2b"      # nadadeiras azul-escuras
ADIPOSA = "#14243c"     # carnuda, da cor do flanco
CIANO = "#00fdfa"      # luz dos fotoforos (parte glow)
IRIS = "#c1dceb"       # iris prateada fria
ARO = "#0e142b"

# ---------------------------------------------------------------- secoes do corpo
# Anel de 16 vertices; angulo medido de cima (0) para baixo (180), lado +Y primeiro.
MEIA = [0, 24, 48, 70, 90, 110, 132, 156, 180]
VOLTA = MEIA + [360 - a for a in reversed(MEIA[1:-1])]
NV = len(VOLTA)

# x, z de baixo, z de cima, meia largura, z da largura maxima, expoente da metade de cima, da de baixo, palato
# A cabeca na frente da articulacao da mandibula (x > -0.208) termina embaixo na linha da boca: o vertice de
# baixo sobe (palato) e os de 156 graus viram o labio de cima.
PERFIL = [
    (-.297, -.010, .002, .007, -.006, 1.0, .55, .000),
    (-.288, -.013, .020, .017, -.002, .85, .55, .004),
    (-.272, -.019, .036, .025, .004, .80, .55, .006),
    (-.252, -.027, .047, .031, .008, .75, .55, .007),
    (-.230, -.036, .055, .035, .008, .75, .55, .007),
    (-.208, -.045, .060, .037, .006, .78, .60, .004),
    (-.188, -.057, .063, .038, .002, .80, .80, .000),
    (-.162, -.061, .066, .040, .000, .80, .85, .000),   # borda do opérculo
    (-.154, -.059, .065, .036, .000, .80, .85, .000),   # recolhido atras do opérculo
    (-.120, -.064, .068, .038, .000, .80, .85, .000),
    (-.075, -.066, .068, .036, .000, .82, .85, .000),   # origem da dorsal
    (-.025, -.064, .064, .033, .000, .85, .85, .000),
    (.030, -.057, .054, .029, .000, .88, .85, .000),    # origem da anal
    (.135, -.031, .032, .018, .000, .95, .95, .000),
    (.170, -.023, .025, .013, .001, 1.0, 1.0, .000),    # pedunculo
    (.214, -.025, .027, .008, .001, 1.0, 1.0, .000),    # base da cauda
]
ARTIC = -.205            # articulacao da mandibula (fim da maxila, atras do olho)
FRENTE = -.298           # ponta do focinho

def perfil(x):
    """Interpola (z_baixo, z_cima, meia_largura) no perfil."""
    if x <= PERFIL[0][0]:
        return PERFIL[0][1:4]
    for a, b in zip(PERFIL, PERFIL[1:]):
        if a[0] <= x <= b[0]:
            t = (x - a[0]) / (b[0] - a[0])
            return tuple(a[i] + (b[i] - a[i]) * t for i in (1, 2, 3))
    return PERFIL[-1][1:4]

OPERCULO = (7, 8)       # aneis da aba do opérculo: a borda curva para tras no meio do flanco
BOCHECHA = (3, 4, 5, 6)  # niveis entre o olho e a borda do opérculo

def anel(x, zb, zt, w, zw, pt, pb, pal, curva=0.0):
    pts = []
    for a in VOLTA:
        r = math.radians(a)
        c, s = math.cos(r), math.sin(r)
        if c >= 0:
            z = zw + (zt - zw) * c
            y = w * math.copysign(abs(s) ** pt, s)
        else:
            z = zw + (zw - zb) * c
            y = w * math.copysign(abs(s) ** pb, s)
        if a == 180:
            z += pal + (zw - zb) * (1 - abs(math.cos(math.radians(156)))) * (1 if pal else 0)
        # opérculo: no meio do flanco a borda fica para tras, na nuca e na garganta vem para a frente
        pts.append((x - curva * (1 - s * s), y, z))
    return pts

def gape(x):
    """z da linha da boca (labio de cima) e abertura ate o labio de baixo."""
    t = min(1, max(0, (x - FRENTE) / (ARTIC - FRENTE)))
    return -.009 - .037 * t, .015 * (1 - t)

def build_corpo():
    rows = [anel(*p, curva=.028 if i in OPERCULO else 0) for i, p in enumerate(PERFIL)]
    nb = (len(PERFIL) - 1) * NV
    boca_niveis = [i for i, p in enumerate(PERFIL[:-1]) if p[0] < ARTIC]
    def pinta(c, n, f):
        if f.index >= nb:
            return DORSO if f.index == nb else NADAD
        nivel, painel = divmod(f.index, NV)
        a0, a1 = VOLTA[painel - 1], VOLTA[painel]
        if a1 == 0:
            a1 = 360
        meio = (a0 + a1) / 2
        lado = meio if meio <= 180 else 360 - meio      # 0 em cima, 180 embaixo
        if nivel in boca_niveis:
            if lado > 156:
                return BOCA
            if lado > 132:
                return MAXILA
        if lado < 70:
            return DORSO
        if nivel in BOCHECHA and lado < 132:
            return PRATA                                # bochecha prateada, entre o olho e o opérculo
        if lado < 110:
            return FLANCO
        if lado < 156:
            return FLANCO_BAIXO                         # faixa das fileiras de fotoforos
        return VENTRE
    return P.section_mesh("corpo", rows, pinta)

def build_mandibula():
    """Mandibula de baixo, peca propria: labio, quilha e o assoalho escuro da boca."""
    rows = []
    for x, w, h in [(-.298, .006, .004), (-.288, .012, .008), (-.270, .017, .011), (-.248, .021, .013),
                    (-.225, .024, .014), (-.200, .026, .013), (-.184, .022, .009)]:
        zg, ab = gape(x)
        zl = zg - ab
        rows.append([(x, -w, zl), (x, -w * 1.02, zl - h * .45), (x, -w * .72, zl - h * .9), (x, 0, zl - h),
                     (x, w * .72, zl - h * .9), (x, w * 1.02, zl - h * .45), (x, w, zl), (x, 0, zl - .004)])
    def pinta(c, n, f):
        if f.index < 6 * 8 and f.index % 8 in (0, 7):
            return BOCA
        if f.index < 6 * 8 and f.index % 8 in (1, 6):
            return MAXILA
        return FLANCO_BAIXO
    return P.section_mesh("mandibula", rows, pinta)

def build_boca():
    """Miolo escuro da boca aberta, recuado entre os labios (visto de lado e de frente)."""
    rows = []
    for x in (-.294, -.255, -.207):
        zg, ab = gape(x)
        zc = zg - ab / 2
        hh = ab / 2 + .004
        w = perfil(x)[2] * .5
        rows.append([(x, w * math.sin(a), zc + hh * math.cos(a)) for a in P.angles(6)])
    return P.section_mesh("boca", rows, BOCA)

def dente(base, direcao, r, h, cor=DENTE):
    """Dente piramidal de base triangular, metade enterrado no labio."""
    d = Vector(direcao).normalized()
    u = d.cross(Vector((1, 0, 0)) if abs(d.x) < .9 else Vector((0, 1, 0))).normalized()
    v = d.cross(u)
    b = Vector(base) - d * h * .3
    bm = bmesh.new()
    vs = [bm.verts.new(b + (u * math.cos(a) + v * math.sin(a)) * r) for a in (0, 2.094, 4.189)]
    tip = bm.verts.new(Vector(base) + d * h)
    bm.faces.new(vs)
    for i in range(3):
        bm.faces.new((vs[i], vs[(i + 1) % 3], tip))
    return P._finish("dente", bm, cor)

def build_dentes():
    out = []
    for s in (-1, 1):
        for x, k in [(-.290, 1.0), (-.279, .9), (-.267, .75)]:
            zg, ab = gape(x)
            wl = perfil(x)[2] * .55
            out.append(dente((x, s * wl, zg + .001), (0, -s * .25, -1), .0024 * k, ab * .42))
            out.append(dente((x + .005, s * wl * .9, zg - ab - .001), (0, -s * .25, 1), .0022 * k, ab * .38))
    return out

def fin_raios(name, bases, tips, nrm, t_raio, t_memb, recorte, cor):
    """Nadadeira com raios: colunas alternadas raio (grosso) / membrana (fina, borda recuada = recorte).
    bases e tips: um ponto 3D por raio; a base fica enterrada no corpo. nrm: direcao da espessura."""
    B = [Vector(p) for p in bases]
    T = [Vector(p) for p in tips]
    cols = []
    for i in range(len(B)):
        cols.append((B[i], T[i], t_raio))
        if i < len(B) - 1:
            b = (B[i] + B[i + 1]) / 2
            t = ((T[i] + T[i + 1]) / 2).lerp(b, recorte)
            cols.append((b, t, t_memb))
    n = Vector(nrm).normalized()
    bm = bmesh.new()
    bp = [bm.verts.new(b + n * th) for b, t, th in cols]
    bn = [bm.verts.new(b - n * th) for b, t, th in cols]
    tp = [bm.verts.new(t + n * th * .3) for b, t, th in cols]
    tn = [bm.verts.new(t - n * th * .3) for b, t, th in cols]
    for i in range(len(cols) - 1):
        bm.faces.new((bp[i], bp[i + 1], tp[i + 1], tp[i]))
        bm.faces.new((bn[i + 1], bn[i], tn[i], tn[i + 1]))
        bm.faces.new((tp[i], tp[i + 1], tn[i + 1], tn[i]))
    bm.faces.new((bp[0], tp[0], tn[0], bn[0]))
    bm.faces.new((bp[-1], bn[-1], tn[-1], tp[-1]))
    return P._finish(name, bm, cor)

def build_nadadeiras():
    out = []
    Y = (0, 1, 0)
    # Dorsal: meio do corpo, raios inclinados para tras, mais alta na frente e arredondada.
    xs = [-.074, -.057, -.040, -.023, -.006, .011]
    alt = [.042, .052, .052, .046, .036, .024]
    bases = [(x, 0, perfil(x)[1] - .005) for x in xs]
    tips = [(x + .016 + .003 * i, 0, perfil(x)[1] + a) for i, (x, a) in enumerate(zip(xs, alt))]
    out.append(fin_raios("dorsal", bases, tips, Y, .0026, .0012, .09, NADAD))
    # Adiposa: aba carnuda sem raios, gorda na base.
    xa = [.118, .130, .143, .155, .162]
    za = [perfil(x)[1] for x in xa]
    contorno = [(xa[0], za[0] - .004), (xa[0] + .006, za[0] + .008), (xa[1] + .006, za[1] + .016),
                (xa[2] + .006, za[2] + .019), (xa[3] + .004, za[3] + .015), (xa[4] + .003, za[4] + .004),
                (xa[4], za[4] - .004)]
    out.append(P.fin("adiposa", contorno, .006, ADIPOSA))
    # Anal: comprida, comeca sob o fim da dorsal; raios para tras.
    xs = [.004, .028, .052, .076, .100, .124]
    alt = [.030, .032, .028, .023, .018, .012]
    bases = [(x, 0, perfil(x)[0] + .005) for x in xs]
    tips = [(x + .014, 0, perfil(x)[0] - a) for x, a in zip(xs, alt)]
    out.append(fin_raios("anal", bases, tips, Y, .0022, .0010, .08, NADAD))
    # Caudal bifurcada: raios em leque a partir do pedunculo, lobos longos e garfo fundo.
    bz = [-.019, -.012, -.006, .000, .006, .012, .019]
    tips = [(.299, -.074), (.290, -.054), (.266, -.026), (.252, .001), (.266, .028), (.290, .056), (.299, .076)]
    bases = [(.204, 0, z) for z in bz]
    out.append(fin_raios("caudal", bases, [(x, 0, z) for x, z in tips], Y, .0030, .0013, .08, NADAD))
    for s in (-1, 1):
        # Peitoral: leque de quatro raios logo atras da borda do opérculo, acima da fileira PO, abrindo para
        # tras e para fora (afastada da pele, pega luz diferente do corpo e le como nadadeira, nao como tabua).
        zb, zt, w = perfil(-.148)
        bases = [(-.149 + .001 * i, s * (w - .005), z) for i, z in enumerate((-.033, -.026, -.019, -.012))]
        tips = [(-.110, s * (w + .015), -.044), (-.099, s * (w + .020), -.035), (-.097, s * (w + .021), -.024),
                (-.107, s * (w + .017), -.013)]
        nrm = (Vector(bases[-1]) - Vector(bases[0])).cross(Vector(tips[1]) - Vector(bases[1]))
        out.append(fin_raios("peitoral", bases, tips, nrm, .0018, .0009, .12, NADAD))
        # Pelvica: abdominal, na quilha sob a dorsal; leque de quatro raios abrindo para tras, para baixo e para
        # fora (de perfil le como um leque pequeno, e nao como um espinho).
        zb, zt, w = perfil(-.088)
        bases = [(-.096 + .007 * i, s * (.012 - .002 * i), zb + .007) for i in range(4)]
        tips = [(-.060, s * .030, zb - .026), (-.049, s * .030, zb - .027), (-.040, s * .026, zb - .022),
                (-.036, s * .019, zb - .012)]
        nrm = (Vector(bases[-1]) - Vector(bases[0])).cross(Vector(tips[1]) - Vector(bases[1]))
        out.append(fin_raios("pelvica", bases, tips, nrm, .0018, .0009, .14, NADAD))
    return out

# ---------------------------------------------------------------- fotoforos
# (x, graus abaixo da horizontal, raio). Raio cast de fora para dentro, a partir do eixo do corpo.
# Duas fileiras e uma diagonal: a ventral continua (PO ate a pelvica, VO ate a anal, AO pela anal e pelo
# pedunculo, Prc na cauda), a do flanco alto espacada e a SAO ligando as duas. No bicho a fileira alta tem so
# PLO, VLO, SAO3 e Pol; completei com mais tres pontos no mesmo passo para ler como fileira no tamanho do jogo.
FOTOFOROS = (
    [(-.198, 30, .0058), (-.186, 50, .0058)]                                     # Op (opérculo), um sobre o outro
    + [(x, 58, .0062) for x in (-.166, -.146, -.126, -.106)]                     # PO, ate a pelvica
    + [(x, 56, .0060) for x in (-.070, -.048, -.026, -.004)]                     # VO
    + [(x, 54, .0058) for x in (.020, .042, .064, .086, .108, .128)]             # AOa, pela anal
    + [(x, 50, .0052) for x in (.150, .168, .186)]                               # AOp, pedunculo
    + [(.203, 40, .0048)]                                                        # Prc
    + [(x, 16, .0055) for x in (-.128, -.088, -.048, -.008, .054, .096, .137)]   # flanco alto: PLO, VLO, SAO3, Pol
    + [(.026, 42, .0056), (.040, 28, .0056)]                                     # SAO1-2, diagonal ate SAO3
)

def foto(corpo, x, phi, r, s, cor=CIANO):
    zb, zt, w = perfil(x)
    zc = (zb + zt) / 2
    d = Vector((0, s * math.cos(math.radians(phi)), -math.sin(math.radians(phi))))
    origem = Vector((x, 0, zc)) + d * .3
    hit, p, n, _ = corpo.ray_cast(origem, -d)
    assert hit, f"fotoforo nao achou o corpo em x={x}"
    n = n.normalized()
    tx = Vector((1, 0, 0))
    lado = (tx - n * tx.dot(n)).normalized()
    cima = n.cross(lado).normalized()
    bm = bmesh.new()
    roda = [bm.verts.new(p + (lado * math.cos(a) + cima * math.sin(a)) * r - n * r * .25) for a in P.angles(6)]
    topo = bm.verts.new(p + n * r * .55)
    for i in range(6):
        bm.faces.new((roda[i], roda[(i + 1) % 6], topo))
    return P._finish("fotoforo", bm, cor)

def build_fotoforos(corpo):
    return [foto(corpo, x, phi, r * 1.2, s) for s in (-1, 1) for x, phi, r in FOTOFOROS]

# ---------------------------------------------------------------- olho de profundidade
def olho(corpo, x, z, r, lados=10, pupila=.74):
    """Como o P.eye (aro do pinguim assentado por ray cast), mas redondo (10 lados) e com a pupila enorme de
    peixe de profundidade: sobra so um anel fino de iris prateada."""
    out = []
    for s in (-1, 1):
        hit, p, n, _ = corpo.ray_cast(Vector((x, s * 2.0, z)), Vector((0, -s, 0)))
        assert hit, "olho nao achou o corpo"
        n = n.normalized()
        tx = Vector((1, 0, 0))
        lado = (tx - n * tx.dot(n)).normalized()
        cima = n.cross(lado).normalized()
        if cima.z < 0:
            cima = -cima
        def pt(a, b, d):
            return p + lado * a + cima * b + n * d
        ox = -.12 * r                                   # pupila um pouco para a frente: olha a presa
        # A pupila e uma cupula baixa (anel pequeno no alto), e nao uma tampa chapada: de perfil a tampa plana
        # pegava o brilho da luz de frente e o olho virava um disco cinza de peixe cego.
        def cupula(rho):
            return r * (.22 + .12 * min(1, max(0, (r * pupila - rho) / (r * (pupila - .22)))))
        rings = [[pt(rr * math.cos(a) + (ox if k >= 2 else 0), rr * math.sin(a), dd) for a in P.angles(lados)]
                 for k, (rr, dd) in enumerate([(r, -r * .17), (r * .95, r * .16), (r * pupila, r * .22),
                                               (r * .22, r * .34)])]
        out.append(P.section_mesh("olho", rings, lambda c, nn, f: ARO if f.index < lados else
                                  (IRIS if f.index < 2 * lados else ("#000000" if f.index != 3 * lados else ARO))))
        bm = bmesh.new()
        hx, hy = ox - r * .34, r * .14
        bm.faces.new([bm.verts.new(pt(hx + a, hy + b, cupula(math.hypot(hx + a - ox, hy + b)) + r * .02)) for a, b in
                      [(0, 0), (r * .26, 0), (r * .26, r * .26), (0, r * .26)]])
        out.append(P._finish("reflexo", bm, "#ffffff"))
    return out

# ---------------------------------------------------------------- montagem
def montar(drip=False):
    P.clear()
    corpo = build_corpo()
    olhos = olho(corpo, x=-.246, z=.015, r=.0285)
    pecas = [corpo, build_mandibula(), build_boca(), *build_dentes(), *build_nadadeiras(), *olhos]
    glow = build_fotoforos(corpo)
    extra = {}
    if drip:
        pecas_d, glow_d = build_pisca(corpo)
        pecas += pecas_d
        glow += glow_d
    return pecas, glow

# ---------------------------------------------------------------- drip: pisca-pisca de Natal enrolado
# A piada: o peixe-lanterna se enroscou num pisca-pisca e as lampadas acendem mesmo com o plugue solto
# pendurado no rabo, porque luz ele ja tem de sobra. Fio verde em espiral justa de 2,5 voltas no corpo, lampadas
# C9 facetadas (parte glow, cinco cores alternadas) saindo de soquetes, e a ponta do fio com o plugue desligado.
FIO = "#138027"         # verde de fio de pisca-pisca, claro o bastante para ler no dorso azul-escuro
SOQUETE = "#0c2001"
PINO = "#cccccc"
LAMPADAS = ["#ff1000", "#25ff4f", "#ffcd00", "#00a2ff", "#ff6700"]
R_FIO = .0036

def ponto_corpo(corpo, x, theta, folga):
    """Ponto na pele do corpo no angulo theta em volta do eixo (0 = dorso, +90 = lado +Y), afastado `folga`."""
    zb, zt, w = perfil(x)
    zc = (zb + zt) / 2
    d = Vector((0, math.sin(theta), math.cos(theta)))
    hit, p, n, _ = corpo.ray_cast(Vector((x, 0, zc)) + d * .3, -d)
    assert hit, f"fio nao achou o corpo em x={x}"
    return p + n.normalized() * folga, n.normalized()

def build_pisca(corpo):
    pecas, glow = [], []
    # Espiral de 2,5 voltas do fim do opérculo ao pedunculo; o passo aperta um pouco no meio (enroscado).
    x0, x1, voltas, theta0 = -.140, .172, 2.5, math.radians(-30)
    N = 34
    caminho, normais = [], []
    for i in range(N + 1):
        t = i / N
        x = x0 + (x1 - x0) * (t + .05 * math.sin(t * math.pi * 2))
        th = theta0 + voltas * 2 * math.pi * t
        p, n = ponto_corpo(corpo, x, th, R_FIO * .8)
        caminho.append(p)
        normais.append(n)
    # Ponta solta: sai do pedunculo, passa por baixo da cauda e cai com o plugue.
    fim = caminho[-1]
    rabo = [fim + Vector((.022, 0, -.012)), Vector((.236, fim.y * .6, -.050)), Vector((.262, fim.y * .4, -.082)),
            Vector((.276, fim.y * .3, -.101))]
    pecas.append(P.tube("fio", caminho + rabo, [R_FIO] * (len(caminho) + len(rabo)), 4, FIO, up=(1, 0, 0)))
    # Comeco do fio: tampa do soquete fêmea encostada atras do opérculo.
    p, n = caminho[0], normais[0]
    pecas.append(P.tube("tampa", [p - (caminho[1] - p).normalized() * .002, p - (caminho[1] - p).normalized() * .012],
                        [.0042, .0036], 5, SOQUETE))
    # Lampadas a cada ~6 cm de fio, apontando para fora da pele: C9 de 5 faces (base gorda, ponta fina).
    comp = [0.0]
    for a, b in zip(caminho, caminho[1:]):
        comp.append(comp[-1] + (b - a).length)
    alvo, conta = .030, {-1: 0, 1: 2}             # cores contadas por lado: cada flanco mostra as cinco
    for i in range(1, len(caminho) - 1):
        if comp[i] >= alvo:
            alvo += .056
            p, n = caminho[i], normais[i]
            base = p + n * R_FIO * .5
            pecas.append(P.tube("soquete", [base - n * .002, base + n * .009], [.0058, .0055], 4, SOQUETE))
            lado = 1 if n.y >= 0 else -1
            pts = [base + n * h for h in (.0080, .0195, .0370)]
            glow.append(P.tube("lampada", pts, [.0056, .0108, .0042], 5, LAMPADAS[conta[lado] % len(LAMPADAS)]))
            conta[lado] += 1
    # Plugue macho: corpo achatado com friso e dois pinos de metal apontando para baixo.
    ponta = rabo[-1]
    pecas.append(P.box("plugue", ponta + Vector((0, 0, -.012)), (.020, .011, .022), SOQUETE, bevel=.0018))
    pecas.append(P.box("friso", ponta + Vector((0, 0, -.004)), (.022, .013, .004), FIO))
    for dx in (-.0055, .0055):
        pecas.append(P.box("pino", ponta + Vector((dx, 0, -.029)), (.0034, .0012, .014), PINO))
    return pecas, glow

if __name__ == "__main__":
    for drip in (False, True):
        pecas, glow = montar(drip)
        fid = FID + ("_drip" if drip else "")
        P.export(fid, pecas, base=BASE, glow=glow)
    P.sheet([FID])
