"""Peixe-Fantasma (Cemiterio de Navios), base Gar (AttackingFish, morde). Normal + drip (fantasma de lencol).
Uso (da raiz do repo):
    blender --background --factory-startup --python-exit-code 1 --python blender/peixes/peixe_fantasma.py
Saidas: assets/models/fish_peixe_fantasma.htfm, fish_peixe_fantasma_drip.htfm, build/previews/peixes/peixe_fantasma.png

Referencia: peixe-agulha-de-focinho-longo (Lepisosteus osseus), o "gar". O que o distingue:
1. Focinho longuissimo e fino, as duas mandibulas do mesmo tamanho, cheias de dentes-agulha; a de cima termina
   numa bolotinha carnuda.
2. Corpo cilindrico, quase da mesma altura do opérculo ao pedunculo; cabeca de topo chato, olho pequeno na
   base do focinho.
3. Dorsal e anal la atras, uma em frente a outra, coladas na cauda; peitorais baixas logo atras da cabeca e
   pelvicas no meio do corpo.
4. Cauda arredondada, com a coluna subindo para o lobo de cima.
O que faz ele ler como FANTASMA de peixe, e nao peixe verde:
- Carne de vidro verde-palido (parte _glass) e, por dentro, a espinha de peixe de desenho acesa (parte _glow):
  coluna de vertebras, seis pares de costelas curvas abracando a barriga, espinhos neurais para cima e hemais na
  cauda. O mesmo verde aceso contorna o perfil: crista do focinho a dorsal, quilha da barriga, arco do opérculo.
- Olhos ocos: oval preta grande em pe, com uma pupila acesa pequena.
- Cauda: o leque redondo do gar com a borda de tras desfiada em quatro linguas (barra de fantasma de desenho),
  um raio aceso em cada lingua parando antes da ponta; o pedunculo embranquece, como se o corpo virasse fumaca.
  Dorsal e anal com a borda de tras rasgada e dois raios acesos cada (com o vidro quase invisivel no jogo, sao
  os raios que desenham as nadadeiras).
- Dentes-agulha acesos na boca entreaberta (ele morde).
Previa: P.sheet desenha o vidro opaco, entao o esqueleto nao aparece em peixe_fantasma.png. A leitura de verdade
esta em build/previews/peixes/peixe_fantasma_vidro.png e _vidro_noite.png (Cycles, vidro a 30%, glow aceso).
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import bpy, bmesh, math
from mathutils import Vector, Matrix

FID = "peixe_fantasma"
BASE = "Gar"

# ---------------------------------------------------------------- cores (paleta do jogo)
VIDRO = "#c8ffd9"       # carne de fantasma, verde-palido
VIDRO_CLARO = "#e3ffea" # barriga, quase branca
LUZ = "#72fb8d"         # esqueleto e contorno acesos
LUZ_CLARA = "#e3ffea"   # pupila e dentes
ORBITA = "#000000"
BOCA = "#0a1e17"

# ---------------------------------------------------------------- secoes do corpo
# Oito lados bastam: o vidro deixa ver o que importa (o esqueleto aceso); o orcamento vai para os ossos.
MEIA = [0, 45, 90, 135, 180]
VOLTA = MEIA + [360 - a for a in reversed(MEIA[1:-1])]
NV = len(VOLTA)

# x, z de baixo, z de cima, meia largura, z da largura maxima
PERFIL = [
    (-.438, -.027, -.020, .0040, -.0235),   # ponta do focinho
    (-.426, -.029, -.016, .0070, -.0225),   # bolotinha carnuda
    (-.352, -.027, -.010, .0085, -.0190),
    (-.312, -.028, -.002, .0140, -.0160),   # base do focinho
    (-.285, -.034, .007, .0215, -.0140),    # olho
    (-.250, -.040, .016, .0290, -.0120),
    (-.195, -.046, .028, .0370, -.0090),    # opérculo
    (-.110, -.047, .042, .0420, -.0030),
    (.000, -.046, .047, .0430, .0000),
    (.110, -.045, .046, .0410, .0000),
    (.200, -.040, .042, .0330, .0010),      # comeco da dorsal e da anal
    (.262, -.029, .031, .0220, .0010),
    (.305, -.019, .021, .0130, .0010),      # fim do pedunculo: dali saem os fiapos
]
OLHO = (-.272, -.012, .0172)

def perfil(x):
    if x <= PERFIL[0][0]:
        return PERFIL[0][1:5]
    for a, b in zip(PERFIL, PERFIL[1:]):
        if a[0] <= x <= b[0]:
            t = (x - a[0]) / (b[0] - a[0])
            return tuple(a[i] + (b[i] - a[i]) * t for i in (1, 2, 3, 4))
    return PERFIL[-1][1:5]

def anel(x, zb, zt, w, zw):
    pts = []
    for a in VOLTA:
        r = math.radians(a)
        c, s = math.cos(r), math.sin(r)
        z = zw + ((zt - zw) if c >= 0 else (zw - zb)) * c
        # topo da cabeca chato: a metade de cima e mais cheia
        y = w * math.copysign(abs(s) ** (.8 if c >= 0 else 1.0), s)
        pts.append((x, y, z))
    return pts

def build_corpo():
    rows = [anel(*p) for p in PERFIL]
    nb = (len(PERFIL) - 1) * NV
    def pinta(c, n, f):
        if f.index >= nb:
            return VIDRO
        painel = f.index % NV
        a0, a1 = VOLTA[painel - 1], VOLTA[painel] or 360
        lado = (a0 + a1) / 2
        lado = lado if lado <= 180 else 360 - lado
        # Sem contrassombreamento de peixe vivo (dorso escuro, barriga clara): so a barriga um pouco mais branca,
        # e o pedunculo inteiro embranquece, como se o corpo se desfizesse em fumaca antes da cauda.
        if f.index // NV >= len(PERFIL) - 3:
            return VIDRO_CLARO
        return VIDRO_CLARO if lado > 125 else VIDRO
    return P.section_mesh("corpo", rows, pinta)

# ---------------------------------------------------------------- boca
FUNDO_BOCA = -.268      # onde a boca fecha, atras do olho

def gape(x):
    """z do labio de cima e a fresta ate o de baixo (aberta na frente, fechada no fundo)."""
    zb = perfil(x)[0]
    t = min(1, max(0, (FUNDO_BOCA - x) / (FUNDO_BOCA + .428)))
    return zb, .0100 * t

def build_mandibula():
    rows = []
    for x, w, h in [(-.428, .0030, .003), (-.405, .0050, .006), (-.350, .0078, .008), (-.300, .0125, .010),
                    (-.262, .0150, .008)]:
        zg, ab = gape(x)
        zl = zg - ab
        rows.append([(x, -w, zl), (x, -w * .95, zl - h * .6), (x, 0, zl - h), (x, w * .95, zl - h * .6),
                     (x, w, zl), (x, 0, zl - .0015)])
    return P.section_mesh("mandibula", rows, lambda c, n, f: VIDRO_CLARO if n.z < .3 else VIDRO)

def build_miolo_boca():
    """Fresta escura entre as mandibulas, para nao se ver o fundo atraves da boca."""
    xs = [-.424, -.370, -.272]
    cima = [(x, gape(x)[0] + .002) for x in xs]
    baixo = [(x, gape(x)[0] - gape(x)[1] - .002) for x in reversed(xs)]
    return P.fin("miolo", cima + baixo, .006, BOCA)

def dente(base, ponta, lado):
    """Dente-agulha: tetraedro fino, base no labio e ponta para a outra mandibula."""
    b = Vector(base)
    bm = bmesh.new()
    vs = [bm.verts.new(b + Vector((-.0016, 0, 0))), bm.verts.new(b + Vector((.0016, 0, 0))),
          bm.verts.new(b + Vector((0, -lado * .0016, 0))), bm.verts.new(Vector(ponta))]
    for f in ((0, 1, 2), (0, 1, 3), (1, 2, 3), (2, 0, 3)):
        bm.faces.new([vs[i] for i in f])
    return P._finish("dente", bm, LUZ_CLARA)

def build_dentes():
    out = []
    for s in (-1, 1):
        for i, x in enumerate((-.406, -.376, -.346)):
            zg, ab = gape(x)
            w = perfil(x)[2] * .85
            out.append(dente((x, s * w, zg + .0015), (x + .002, s * w, zg - ab - .0012), s))
            x2 = x + .012
            zg2, ab2 = gape(x2)
            wl = perfil(x2)[2] * .8
            out.append(dente((x2, s * wl, zg2 - ab2 - .0015), (x2 + .002, s * wl, zg2 + .0012), s))
    return out

# ---------------------------------------------------------------- olhos ocos
def no_corpo(corpo, x, z, s):
    hit, p, n, _ = corpo.ray_cast(Vector((x, s * 2.0, z)), Vector((0, -s, 0)))
    assert hit, f"nao achou o corpo em x={x} z={z}"
    n = n.normalized()
    tx = Vector((1, 0, 0))
    lado = (tx - n * tx.dot(n)).normalized()
    cima = n.cross(lado).normalized()
    if cima.z < 0:
        cima = -cima
    return p, lado, cima, n

def oval_na_pele(alvo, x, z, s, r, alto, cor, eleva=.0012, n_lados=8, nome="oval"):
    """Placa oval assentada na pele de `alvo`: cada vertice e projetado na superficie por ray cast (acompanha a
    curva da cabeca), a borda enterrada e o miolo um pouco acima. Preto em cima de vidro claro le como buraco."""
    p, lado, cima, n = no_corpo(alvo, x, z, s)
    def na_pele(a, b, d):
        # cada vertice cai na pele pelo raio de fora e sobe pela normal DO PONTO atingido (na testa curva do
        # lencol a normal do centro deixava a borda do furo enterrada)
        q = p + lado * a + cima * b
        hit, h, hn, _ = alvo.ray_cast(q + n * .05, -n)
        return (h + hn.normalized() * d) if hit else (q + n * d)
    bm = bmesh.new()
    borda = [bm.verts.new(na_pele(r * math.cos(t), r * alto * math.sin(t), -.0010)) for t in P.angles(n_lados)]
    meio = [bm.verts.new(na_pele(r * .8 * math.cos(t), r * .8 * alto * math.sin(t), eleva)) for t in P.angles(n_lados)]
    for i in range(n_lados):
        j = (i + 1) % n_lados
        bm.faces.new((borda[i], borda[j], meio[j], meio[i]))
    bm.faces.new(meio)
    return P._finish(nome, bm, cor), (p, lado, cima, n)

def pupila(base, r, cor=LUZ_CLARA):
    p, lado, cima, n = base
    bm = bmesh.new()
    roda = [bm.verts.new(p + (lado * math.cos(t) + cima * math.sin(t)) * r + n * .0008) for t in P.angles(6)]
    topo = bm.verts.new(p + n * .0034)
    for i in range(6):
        bm.faces.new((roda[i], roda[(i + 1) % 6], topo))
    return P._finish("pupila", bm, cor)

def build_olhos(corpo):
    """Olho oco: oval preta em pe, grande, assentada na pele; uma pupila acesa pequena, puxada para a frente e
    para cima (olha para a presa)."""
    orbitas, pupilas = [], []
    x, z, r = OLHO
    for s in (-1, 1):
        o, (p, lado, cima, n) = oval_na_pele(corpo, x, z, s, r, 1.18, ORBITA, nome="orbita")
        orbitas.append(o)
        pupilas.append(pupila((p - lado * r * .22 + cima * r * .20 + n * .0012, lado, cima, n), r * .30))
    return orbitas, pupilas

# ---------------------------------------------------------------- nadadeiras rasgadas e cauda de fiapos
def build_nadadeiras():
    """Vidro das nadadeiras (dorsal, anal, peitorais, pelvicas) e os raios acesos de dorsal e anal: com o vidro
    quase invisivel no jogo, sao os raios que desenham as nadadeiras."""
    out, raios = [], []
    # Dorsal e anal do gar: la atras, uma em frente a outra, arredondadas; a borda de tras rasgada.
    zt = lambda x: perfil(x)[1]
    zb = lambda x: perfil(x)[0]
    forma = [(.198, -.006), (.211, .020), (.229, .038), (.249, .044), (.266, .034), (.262, .022), (.284, .015),
             (.293, .002), (.291, -.006)]
    out.append(P.fin("dorsal", [(x, zt(x) + dz) for x, dz in forma], .004, VIDRO))
    out.append(P.fin("anal", [(x - .008, zb(x - .008) - dz * .9) for x, dz in forma], .004, VIDRO))
    for x0, x1, h in ((.212, .232, .034), (.238, .258, .038)):
        raios.append(cano("raio_d", [(x0, 0, zt(x0) - .004), (x1, 0, zt(x1) + h)], [.0017, .0009]))
        raios.append(cano("raio_a", [(x0 - .008, 0, zb(x0 - .008) + .004), (x1 - .008, 0, zb(x1 - .008) - h * .9)],
                          [.0017, .0009]))
    for s in (-1, 1):
        # Peitoral: baixa, logo atras da cabeca, abrindo para fora e para tras, ponta rasgada.
        pe = P.fin("peitoral", [(0, 0), (.050, -.004), (.040, .006), (.058, .016), (.004, .012)], .003, VIDRO, axis="z")
        pe.data.transform(Matrix.Translation((-.170, s * .030, -.040)) @ Matrix.Rotation(math.radians(-25 * s), 4, 'X')
                          @ Matrix.Rotation(math.radians(-25 * s), 4, 'Z') @ Matrix.Diagonal((1, s, 1, 1)))
        out.append(pe)
        # Pelvica: no meio do corpo, embaixo.
        pv = P.fin("pelvica", [(0, 0), (.046, -.002), (.036, .008), (.004, .010)], .003, VIDRO, axis="z")
        pv.data.transform(Matrix.Translation((.060, s * .018, -.046)) @ Matrix.Rotation(math.radians(-40 * s), 4, 'X')
                          @ Matrix.Rotation(math.radians(-15 * s), 4, 'Z') @ Matrix.Diagonal((1, s, 1, 1)))
        out.append(pv)
    return out, raios

# Cauda: o leque arredondado do gar (a borda de cima sobe mais, onde a coluna entra), com a borda de tras
# desfiada em quatro linguas, como a barra de um fantasma de desenho; a do meio e a mais comprida. Um raio aceso
# chega a cada lingua de cima a baixo.
CAUDA = [(.288, .020), (.318, .042), (.352, .062), (.388, .074), (.420, .076), (.402, .048), (.448, .044),
         (.420, .018), (.470, .004), (.428, -.016), (.454, -.040), (.414, -.042), (.384, -.054), (.346, -.048),
         (.314, -.032), (.288, -.017)]
PONTAS = [(.414, .068), (.440, .038), (.460, .004), (.444, -.034)]

def build_cauda():
    return P.fin("caudal", CAUDA, .005, VIDRO_CLARO)

def cano(name, pts, radii, segs=3, color=None):
    """Tubo aberto (sem tampas): as pontas ficam enterradas na coluna ou no vidro, tampa seria triangulo a toa."""
    pts = [Vector(p) for p in pts]
    bm = bmesh.new()
    rs = []
    for i, p in enumerate(pts):
        t = (pts[1] - pts[0]) if i == 0 else (pts[-1] - pts[-2]) if i == len(pts) - 1 else (pts[i + 1] - pts[i - 1])
        t.normalize()
        upv = Vector((0, 0, 1)) if abs(t.z) < .95 else Vector((0, 1, 0))
        u = t.cross(upv).normalized()
        v = u.cross(t).normalized()
        rs.append([bm.verts.new(p + (u * math.cos(a) + v * math.sin(a)) * radii[i]) for a in P.angles(segs)])
    for a, b in zip(rs, rs[1:]):
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((a[i], a[j], b[j], b[i]))
    return P._finish(name, bm, color or LUZ)

# ---------------------------------------------------------------- esqueleto e contorno acesos
def pele(corpo, x, theta, folga):
    """Ponto na pele no angulo theta em volta do eixo (0 = dorso), afastado `folga` (negativo = enterrado)."""
    zb, zt, w, zw = perfil(x)
    d = Vector((0, math.sin(theta), math.cos(theta)))
    hit, p, n, _ = corpo.ray_cast(Vector((x, 0, zw)) + d * .3, -d)
    assert hit, f"nao achou a pele em x={x}"
    return p + n.normalized() * folga

def build_esqueleto(corpo):
    """Espinha de peixe de desenho, acesa por dentro do vidro: coluna de vertebras, costelas curvas abracando a
    barriga, espinhos neurais para cima e hemais para baixo na cauda. E o que diz "fantasma de peixe" de longe."""
    out = []
    # Coluna: vertebras (gordas) e juntas (finas) alternadas, da nuca ao pedunculo, subindo para o lobo de cima.
    xs = [-.235 + i * .054 for i in range(10)]
    # Os raios param antes da ponta das linguas: com a ponta solta, a lingua le como fiapo de fumaca, e nao dedo.
    ponta = lambda q, k=.74: (.300 + (q[0] - .300) * k, 0, .006 + (q[1] - .006) * k)
    pts = [(x, 0, .003) for x in xs] + [(.300, 0, .008), (.345, 0, .028), ponta(PONTAS[0], .86)]
    raios = [.0058 if i % 2 else .0034 for i in range(len(xs))] + [.0030, .0022, .0010]
    out.append(P.tube("coluna", pts, raios, 3, LUZ))
    # Raios das duas linguas de baixo, saindo da coluna no pedunculo.
    for q in PONTAS[1:]:
        out.append(cano("raio", [(.300, 0, .006), ponta(q)], [.0018, .0008]))
    for x in (-.160, -.114, -.068, -.022, .024, .070):
        zb, zt, w, zw = perfil(x)
        for s in (-1, 1):
            # Costela: sai da coluna, abre ate a parede do corpo e desce rente a ela, para tras, ate a barriga.
            out.append(cano("costela", [(x, s * .004, .000), (x + .010, s * w * .80, zw - (zw - zb) * .25),
                                        (x + .026, s * w * .50, zb + (zw - zb) * .22)], [.0022, .0018, .0010]))
    for x in (-.150, -.090, -.030, .030, .090, .150):
        # Espinho neural: da coluna para cima e para tras, ate debaixo do dorso.
        out.append(cano("neural", [(x, 0, .006), (x + .024, 0, perfil(x + .024)[1] - .010)], [.0018, .0008]))
    for x in (.140, .205):
        # Espinho hemal, so na cauda (depois da barriga).
        out.append(cano("hemal", [(x, 0, -.001), (x + .022, 0, perfil(x + .022)[0] + .009)], [.0018, .0008]))
    # Contorno: crista acesa da ponta do focinho ate a dorsal, meio enterrada na pele, e a quilha da barriga.
    crista = [pele(corpo, x, 0, .0005) for x in (-.434, -.360, -.290, -.200, -.050, .196)]
    out.append(P.tube("crista", crista, [.0024] + [.0034] * (len(crista) - 1), 3, LUZ))
    quilha = [pele(corpo, x, math.pi, .0005) for x in (-.255, -.120, .010, .120, .186)]
    out.append(P.tube("quilha", quilha, [.0034] * len(quilha), 3, LUZ))
    # Arco do opérculo nos dois lados: da nuca para tras e de volta para a garganta (le como o cranio).
    for s in (-1, 1):
        arco = [pele(corpo, x, s * math.radians(a), -.0004) for x, a in ((-.214, 35), (-.184, 92), (-.206, 150))]
        out.append(P.tube("operculo", arco, [.0030] * 3, 3, LUZ))
    return out

# ---------------------------------------------------------------- montagem
def montar(drip=False):
    P.clear()
    corpo = build_corpo()
    orbitas, pupilas = build_olhos(corpo)
    nadadeiras, raios = build_nadadeiras()
    glow = [*build_esqueleto(corpo), *raios, *build_dentes(), *pupilas]
    vidro = [corpo, build_mandibula(), *nadadeiras, build_cauda()]
    pecas = [*orbitas, build_miolo_boca()]
    if drip:
        pecas_d, glow_d = build_lencol(corpo)
        pecas += pecas_d
        glow += glow_d
    return pecas, glow, vidro

# ---------------------------------------------------------------- drip: fantasma de lencol
# A piada: um fantasma de verdade fantasiado de fantasma de desenho. Lencol branco jogado por cima da cabeca e da
# metade da frente, com cupula alta, barra em quatro bicos pendurada abaixo da barriga e dobra saindo em cada bico;
# dois furos pretos grandes na testa com o brilho dos olhos dele espiando, o focinho de agulha furando a frente do
# pano, e por tras a espinha acesa e a cauda desfiada saindo de baixo do lencol.
LENCOL = "#ffffff"
LENCOL_DENTRO = "#cccccc"
FUROS = "#000000"
# x dos aneis do lencol: o primeiro aperta em volta do focinho, o ultimo cai solto no meio do corpo, antes das
# costelas de tras (o pedunculo aceso, a dorsal e a cauda de fumaca ficam de fora).
X_LENCOL = [-.318, -.306, -.290, -.268, -.242, -.214, -.184, -.154, -.124, -.094, -.064, -.034, -.004, .026]
ARCO = [35, 65]                                 # graus dos dois pontos entre o lado e o alto da cupula

def arco_lencol(x, k):
    """Secao do lencol (11 pontos: barra esquerda, lado, cupula, alto, e o espelho) e o centro dela.
    Fantasma de desenho: cupula alta e redonda por cima da cabeca, lados caindo retos e abrindo um pouco, barra
    pendurada bem abaixo da barriga em quatro bicos (um a cada tres aneis), com a dobra do pano saindo em cada bico."""
    zb, zt, w, zw = perfil(x)
    if k == 0:
        # boca do furo: anel justo em volta das duas mandibulas
        zc, hh, ww = -.022, .026, .019
        half = [(ww * math.cos(math.radians(a)), zc + hh * math.sin(math.radians(a))) for a in (-80, -40, 0, 30, 60, 90)]
    else:
        f = min(1, k / 3)                       # o capuz enche nos primeiros aneis (a "testa" do fantasma)
        cupula = .046 * math.exp(-((x + .200) / .120) ** 2)
        alto = zt + .010 + (.006 + cupula) * f
        ws = w + .012 + .012 * f
        bico = k >= 4 and (k - 1) % 3 == 0
        dobra = .005 if bico else -.001
        barra = zb - .010 - .022 * f - (.022 if bico else 0)
        zm = zw + .004
        half = [(ws + .010 * f + dobra * 1.6, barra), (ws * 1.03 + dobra, zb - .004), (ws + dobra * .5, zm)]
        half += [(ws * math.cos(math.radians(a)) ** .6, zm + (alto - zm) * math.sin(math.radians(a))) for a in ARCO]
        half.append((0, alto))
    full = [(-y, z) for y, z in half] + [(y, z) for y, z in reversed(half[:-1])]
    zc = -.022 if k == 0 else (zb + zt) / 2
    # Ponta de tras: o pano escorre. O alto vai mais para tras e cai sobre o dorso, a barra recua; de perfil a borda
    # vira uma diagonal de capa, e nao um corte reto de manga.
    atras = k - (len(X_LENCOL) - 3)
    if atras > 0:
        z0, z1 = min(q[1] for q in full), max(q[1] for q in full)
        a = [(z - z0) / (z1 - z0) for _, z in full]
        return [(x + .022 * atras * t ** 1.5 - .008 * atras * (1 - t), y * (1 - .06 * atras * t),
                 z - .008 * atras * t ** 2) for (y, z), t in zip(full, a)], zc
    return [(x, y, z) for y, z in full], zc

def build_lencol(corpo):
    """Casca de duas camadas (por fora branca, por dentro cinza), aberta embaixo e atras."""
    E = .0025
    fora, dentro = [], []
    for k, x in enumerate(X_LENCOL):
        arco, zc = arco_lencol(x, k)
        fora.append(arco)
        lin = []
        for (xx, y, z) in arco:
            d = Vector((0, -y, zc - z))
            lin.append((xx, y + d.normalized().y * E, z + d.normalized().z * E) if d.length > 1e-6 else (xx, y, z))
        dentro.append(lin)
    bm = bmesh.new()
    F = [[bm.verts.new(p) for p in r] for r in fora]
    D = [[bm.verts.new(p) for p in r] for r in dentro]
    cores = {}
    n = len(F[0])
    for i in range(len(F) - 1):
        for j in range(n - 1):
            cores[bm.faces.new((F[i][j], F[i][j + 1], F[i + 1][j + 1], F[i + 1][j]))] = LENCOL
            cores[bm.faces.new((D[i][j], D[i + 1][j], D[i + 1][j + 1], D[i][j + 1]))] = LENCOL_DENTRO
        for j in (0, n - 1):                    # barra
            cores[bm.faces.new((F[i][j], F[i + 1][j], D[i + 1][j], D[i][j]))] = LENCOL
    for i in (0, len(F) - 1):                   # bainha da frente (furo do focinho) e de tras
        for j in range(n - 1):
            cores[bm.faces.new((F[i][j], D[i][j], D[i][j + 1], F[i][j + 1]))] = LENCOL
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    cor_por_indice = [cores[f] for f in bm.faces]
    me = bpy.data.meshes.new("lencol")
    bm.to_mesh(me)
    bm.free()
    o = P.H.new_obj("lencol", me, "default", "none")
    P.H.paint(o, lambda c, nn, f: cor_por_indice[f.index])
    bpy.context.view_layer.update()
    # Dois furos pretos na altura dos olhos, com o brilho dos olhos dele espiando de dentro.
    pecas, brilhos = [o], []
    x, z, r = OLHO
    for s in (-1, 1):
        # Furos grandes e em pe, na testa do lencol um pouco a frente dos olhos dele (de 3/4 viram a "cara" do
        # fantasma); o brilho da pupila dele aparece no fundo de cada furo.
        furo, base = oval_na_pele(o, x - .008, z + .024, s, r * 1.70, 1.38, FUROS, eleva=.0032, nome="furo")
        pecas.append(furo)
        p, lado, cima, nn = base
        brilhos.append(pupila((p - lado * r * .45 + cima * r * .30 + nn * .0030, lado, cima, nn), r * .24))
    return pecas, brilhos

if __name__ == "__main__":
    for drip in (False, True):
        pecas, glow, vidro = montar(drip)
        P.export(FID + ("_drip" if drip else ""), pecas, base=BASE, glow=glow, glass=vidro)
    P.sheet([FID])
