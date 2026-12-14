"""Dragao-marinho-folhado (Recife, raro). Base: Seahorse do jogo = malha Horse (2 ossos, 2,52 m no espaco da malha).
Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/dragao_folhado.py
Saidas: assets/models/fish_dragao_folhado.htfm, fish_dragao_folhado_drip.htfm,
        build/previews/peixes/dragao_folhado.png

O "cavalo-marinho" do jogo e um cavalo de verdade (a malha Horse; o drip dele e uma vaca). O dragao ocupa o mesmo
trecho em X do cavalo, no tamanho da malha (focinho em -1,10 onde fica o focinho do cavalo, cauda ate +1,38), para os
pesos cairem certo. Medido no Horse.json: x < 0,15 e so do osso Bone (cabeca, pescoco, tronco), x > 0,30 so do
Bone.001 (garupa e pernas de tras); a dobra fica em x ~0,2. Aqui o tronco termina em x 0,20 e a cauda comeca ali,
entao o dragao dobra entre o tronco e a cauda, como um peixe.

O que faz um dragao-marinho-folhado (Phycodurus eques) parecer ele mesmo:
1. Focinho tubular comprido e fino (um sexto do corpo), boquinha na ponta com um labio um pouco mais grosso;
   cabeca pequena, olho pequeno logo atras do focinho, crista ossea curta na nuca.
2. Corpo em S: pescoco fino e arqueado, tronco alto e estreito com quilha na barriga e crista no dorso (secao de 8
   lados com quinas), cauda longa afinando e caindo para baixo (nao enrola como a do cavalo-marinho).
3. As abas: hastes que saem das quinas do corpo e abrem em folhas grandes e chatas, lobadas como alga (lobo e
   recorte alternados, nervura no meio). Ficam no plano do corpo (aparecem de perfil), maiores no tronco, um par
   sobre os olhos, uma no focinho e uma no queixo, e menores ao longo da cauda. A silhueta e metade folha.
4. Tronco amarelo-ocre com barrinhas finas claras atravessando os flancos; dorso mais escuro.
5. Dorsal transparente baixa na base da cauda; peitorais pequeninas atras da cabeca.

Drip: danca do dragao de ano-novo chines. O corpo vira o pano vermelho da fantasia (barriga e barras douradas), as
folhas viram labaredas vermelhas e douradas, a cabeca ganha chifres dourados, sobrancelhas e barba brancas, bigodes
compridos e pompom; por baixo, as tres varas de madeira dos dancarinos (que devolvem as "pernas" ao cavalo do jogo).
"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import plib as P
import bpy, bmesh, math
from mathutils import Vector, Matrix

BASE = "Horse"
# Paleta do jogo
CORPO, CORPO_D, CORPO_E, BARRA, BOCA = "#f0bb50", "#cd8748", "#a86639", "#ffefca", "#3c1414"
FOLHA, FOLHA_D, HASTE = "#a2aa39", "#84ab39", "#a88439"
NAD = "#fff7a1"
# drip
VERM, VERM_D, OURO, OURO_D, BRANCO, MADEIRA = "#ff1000", "#b30c00", "#ffcd00", "#b49000", "#ffffff", "#875e51"

# ---------------------------------------------------------------- corpo: aneis medidos ao longo do S
# (x, z do centro, meia largura, altura do centro ao dorso, do centro a barriga)
C = [
    (-1.104, .300, .010, .010, .010),   # 0  ponta do focinho (boca)
    (-1.090, .303, .019, .019, .020),   # 1  labio
    (-1.055, .310, .014, .015, .016),   # 2  tubo do focinho
    (-0.900, .344, .019, .020, .023),   # 3
    (-0.825, .366, .026, .030, .034),   # 4  base do focinho
    (-0.775, .390, .042, .056, .050),   # 5  testa
    (-0.715, .418, .052, .076, .060),   # 6  olho
    (-0.650, .432, .050, .082, .052),   # 7  crista da nuca
    (-0.595, .412, .040, .058, .044),   # 8  nuca -> pescoco
    (-0.530, .360, .034, .044, .046),   # 9  pescoco
    (-0.455, .300, .042, .054, .068),   # 10 fim do pescoco
    (-0.370, .258, .060, .080, .112),   # 11 tronco
    (-0.250, .230, .074, .094, .150),   # 12
    (-0.120, .214, .080, .100, .166),   # 13 mais fundo
    (0.010, .200, .078, .096, .158),    # 14
    (0.120, .184, .070, .086, .132),    # 15
    (0.215, .160, .060, .072, .100),    # 16 fim do tronco (dobra do osso)
    (0.340, .116, .050, .058, .072),    # 17 cauda
    (0.490, .056, .042, .049, .056),    # 18
    (0.650, -.014, .035, .041, .045),   # 19
    (0.810, -.090, .029, .034, .036),   # 20
    (0.960, -.172, .023, .027, .028),   # 21
    (1.100, -.258, .017, .020, .021),   # 22
    (1.220, -.348, .012, .014, .015),   # 23
    (1.315, -.438, .007, .008, .009),   # 24
    (1.375, -.512, .003, .003, .003),   # 25 ponta
]
# parametros dos aneis (indice fracionario = interpolado). As barras claras sao as faixas estreitas que comecam
# num anel inteiro do tronco e vao ate o anel .2 seguinte.
S_RINGS = [0, 1, 2, 4, 5, 6, 7, 8, 9, 10, 11, 11.8, 12, 12.8, 13, 13.8, 14, 14.8, 15, 16, 17, 18, 19, 21, 23, 25]
BARS = {11.8, 12.8, 13.8, 14.8}          # a faixa que comeca nesses aneis e barra clara
# 8 vertices: 0 crista do dorso, 1/7 quina de cima, 2/6 flanco, 3/5 quina de baixo, 4 quilha
ANG = [0, 46, 92, 138, 180, -138, -92, -46]
QUINA = [1.08, 1.04, .94, 1.04, 1.10, 1.04, .94, 1.04]
M = len(ANG)


def _cr(p0, p1, p2, p3, t):
    return 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3)


def ctrl(s):
    """Valores do anel no parametro s (Catmull-Rom entre os aneis medidos)."""
    i = min(int(s), len(C) - 2)
    t = s - i
    rows = [C[max(0, i - 1)], C[i], C[i + 1], C[min(len(C) - 1, i + 2)]]
    return tuple(_cr(*(r[k] for r in rows), t) for k in range(5))


def frame(s):
    """Centro, tangente, dorso (perpendicular no plano XZ) e lado esquerdo (-Y) no parametro s."""
    x, z, w, hu, hd = ctrl(s)
    a = ctrl(max(0.0, s - .25))
    b = ctrl(min(len(C) - 1.0, s + .25))
    t = Vector((b[0] - a[0], 0, b[1] - a[1])).normalized()
    d = Vector((-t.z, 0, t.x))
    if d.z < 0:
        d = -d
    return Vector((x, 0, z)), t, d, Vector((0, -1, 0)), (w, hu, hd)


def skin(s, a_deg, extra=0.0, quina=1.0):
    """Ponto na pele no parametro s e angulo a (0 dorso, 180 barriga, +90 lado esquerdo) e a normal para fora."""
    c, t, d, side, (w, hu, hd) = frame(s)
    ar = math.radians(a_deg)
    h = hu if math.cos(ar) >= 0 else hd
    p = c + d * h * math.cos(ar) * quina + side * w * math.sin(ar) * quina
    nrm = (d * math.cos(ar) / max(h, 1e-4) + side * math.sin(ar) / max(w, 1e-4)).normalized()
    return p + nrm * extra, nrm, t


def build_corpo(drip=False):
    rows = []
    for s in S_RINGS:
        sharp = 4 < s < 24                     # focinho e ponta da cauda redondos, o resto com quinas
        rows.append([tuple(skin(s, a, quina=(q if sharp else 1.0))[0]) for a, q in zip(ANG, QUINA)])
    bands = len(S_RINGS) - 1
    if drip:
        top, side, belly, bar, snout, mouth = VERM_D, VERM, OURO, OURO, VERM, BOCA
    else:
        top, side, belly, bar, snout, mouth = CORPO_D, CORPO, CORPO, BARRA, CORPO, BOCA

    def color(c, n, f):
        if f.index == bands * M:               # tampa da ponta do focinho: a boquinha
            return mouth
        if f.index > bands * M:
            return top
        band, i = divmod(f.index, M)           # face i liga os vertices i-1 e i
        s0 = S_RINGS[band]
        if s0 in BARS and i in (2, 3, 6, 7):   # barra clara so nos flancos
            return bar
        if s0 < 1:                             # labio
            return CORPO_E if not drip else OURO
        if i in (0, 1):                        # dorso mais escuro (faces 0 e 1 ficam em volta da crista)
            return top
        if i in (4, 5) and 10 <= s0 < 17:      # quilha da barriga do tronco
            return belly if drip else CORPO_D
        if s0 < 4 and i in (4, 5):             # risca clara embaixo do focinho
            return bar
        return snout if s0 < 4 else side
    return P.section_mesh("corpo", rows, color)


# ---------------------------------------------------------------- folhas
# contorno normalizado: (t ao longo, meia largura esquerda, meia largura direita, desvio em t esq, desvio em t dir)
# lobos e recortes alternados entre os lados, como as abas de alga do bicho de verdade
FRONDE = [(0, 0, 0, 0, 0), (.16, .34, .40, .02, 0), (.40, .92, .64, .03, -.02), (.64, .64, .96, -.02, .03),
          (.88, .50, .44, .01, 0), (1.0, 0, 0, 0, 0)]
LINGUA = [(0, 0, 0, 0, 0), (.22, .42, .40, 0, .02), (.58, 1.0, .90, .02, 0), (.88, .55, .60, 0, .02), (1.0, 0, 0, 0, 0)]
CHAMA = [(0, 0, 0, 0, 0), (.22, .55, .40, .10, .05), (.45, 1.0, .45, .14, .02), (.62, .35, .80, -.04, .12),
         (.80, .55, .30, .14, .06), (1.0, 0, 0, 0, 0)]


def leaf(base, along, up, L, W, shape, thick=.010, cup=.18, cols=(FOLHA, FOLHA_D, None), bend=0.0):
    """Folha chata com espessura so na nervura: duas faces (cima/baixo) dividem a borda fina, a nervura fica alta
    em cima e baixa embaixo, as bordas sobem um pouco (cup) e o chapado desenha a nervura. Malha fechada.
    along: base -> ponta; up: normal do plano da folha. cols: (cima, baixo, ponta ou None).
    bend: a folha curva no proprio plano (fracao de L na ponta), como alga na correnteza."""
    a = Vector(along).normalized()
    u = Vector(up)
    u = (u - a * u.dot(a)).normalized()
    sd = a.cross(u)
    base = Vector(base)
    bm = bmesh.new()
    mt, mb, el, er = [], [], [], []
    for t, wl, wr, dl, dr in shape:
        off = sd * L * bend * t * t
        c = base + a * L * t + off
        if wl == 0 and wr == 0:
            v = bm.verts.new(c)
            mt.append(v); mb.append(v); el.append(v); er.append(v)
            continue
        th = thick * (1 - .7 * t)
        mt.append(bm.verts.new(c + u * th))
        mb.append(bm.verts.new(c - u * th))
        el.append(bm.verts.new(base + off + a * L * (t + dl) - sd * W * wl + u * W * wl * cup))
        er.append(bm.verts.new(base + off + a * L * (t + dr) + sd * W * wr + u * W * wr * cup))
    n = len(shape)

    def quad(q):
        out = []
        for v in q:
            if v not in out:
                out.append(v)
        if len(out) >= 3:
            bm.faces.new(out)
    for mid in (mt, mb):
        for e in (el, er):
            for i in range(n - 1):
                quad((mid[i], mid[i + 1], e[i + 1], e[i]))
    nb = n - 1
    top, bot, tip = cols

    def col(c, nn, f):
        if tip and f.index % nb == nb - 1:
            return tip
        return top if f.index < 2 * nb else bot
    return P._finish("folha", bm, col)


def stalk(p0, p1, r0=.012, r1=.007, col=HASTE):
    return P.tube("haste", [p0, p1], [r0, r1], 3, col)


# aba: (s, angulo na pele, haste, inclinacao para a cauda, [(abertura, comprimento, meia largura, forma, giro, abre)])
# abertura gira a folha no plano do corpo; abre tira a folha desse plano para o lado (+ = esquerda), para o tufo ter
# volume visto de cima; giro torce a folha no proprio eixo.
ABAS = [
    (3.3, 0, .000, .70, [(0, .120, .030, LINGUA, 0, 0)]),                                        # focinho
    (6.3, 10, .020, -.35, [(-20, .250, .060, FRONDE, 10, 20), (24, .180, .046, LINGUA, -10, -22)]),  # sobre o olho
    (5.5, 180, .010, .85, [(0, .150, .038, LINGUA, 8, 0)]),                                      # queixo
    (8.7, 0, .030, -.55, [(-16, .300, .070, FRONDE, -10, -18), (24, .250, .062, FRONDE, 12, 22)]),  # nuca
    (12.0, 0, .045, -.30, [(-32, .400, .092, FRONDE, 12, 16), (0, .440, .098, FRONDE, -8, -20),
                           (32, .320, .078, FRONDE, 10, 6)]),                                    # dorso do tronco
    (14.6, 0, .045, -.40, [(-18, .350, .084, FRONDE, -10, -18), (24, .290, .072, FRONDE, 10, 22)]),
    (12.6, 180, .045, .40, [(26, .400, .092, FRONDE, -10, 18), (-14, .330, .080, FRONDE, 10, -20)]),  # barriga
    (16.0, 180, .035, .50, [(14, .300, .074, FRONDE, -10, -16)]),
    (17.8, 0, .030, -.45, [(-12, .290, .070, FRONDE, 10, 16)]),                                  # cauda
    (19.6, 180, .000, .50, [(10, .220, .056, LINGUA, 10, -14)]),                              # sem haste: a
    (20.8, 0, .000, -.45, [(-8, .190, .050, LINGUA, -10, 12)]),                               # folha sai da pele
    (22.4, 180, .000, .55, [(6, .150, .040, LINGUA, -8, 10)]),
]


def appendage(s, a_deg, stalk_len, tilt, leaves, cols, shape_over=None, stalk_col=HASTE):
    p, nrm, t = skin(s, a_deg, -.012)
    dirv = (nrm + t * tilt).normalized()
    tipp = p + dirv * stalk_len
    out = [stalk(p, tipp + dirv * .01, r0=.016, r1=.010, col=stalk_col)] if stalk_len > 0 else []
    plane = dirv.cross(t).normalized()             # normal do plano do corpo na haste (~Y)
    for ang, L, W, shape, roll, yaw in leaves:
        d = Matrix.Rotation(math.radians(ang), 3, plane) @ dirv
        up = Matrix.Rotation(math.radians(roll), 3, d) @ plane
        ry = Matrix.Rotation(math.radians(yaw), 3, t)
        d, up = ry @ d, ry @ up
        # curva para longe da cabeca: as folhas parecem penteadas pela correnteza
        bend = .14 if (d.cross(up)).x > 0 else -.14
        out.append(leaf(tipp - d * .015, d, up, L, W, shape_over or shape, cols=cols, bend=bend))
    return out


def build_abas(drip=False):
    out = []
    cols = (OURO, VERM, VERM_D) if drip else (FOLHA, FOLHA_D, None)
    for s, a, sl, tilt, lv in ABAS:
        out += appendage(s, a, sl, tilt, lv, cols, shape_over=CHAMA if drip else None,
                         stalk_col=OURO_D if drip else HASTE)
    return out


# ---------------------------------------------------------------- nadadeiras
def fin_rays(name, rays, normal, t_ray, t_mem, color, notch=.25, tip_thin=.35):
    """Nadadeira plissada (raios grossos, membrana fina, borda recortada)."""
    nrm = Vector(normal).normalized()
    bm = bmesh.new()
    B = [Vector(b) for b, t in rays]
    T = [Vector(t) for b, t in rays]
    Mb = [(B[i] + B[i + 1]) / 2 for i in range(len(B) - 1)]
    Mt = [((T[i] + T[i + 1]) / 2).lerp((B[i] + B[i + 1]) / 2, notch) for i in range(len(B) - 1)]

    def v(p, d):
        return bm.verts.new(p + nrm * d)
    sides = {}
    for sg in (1, -1):
        sides[sg] = ([v(p, sg * t_ray) for p in B], [v(p, sg * t_ray * tip_thin) for p in T],
                     [v(p, sg * t_mem) for p in Mb], [v(p, sg * t_mem * tip_thin) for p in Mt])
    for sg in (1, -1):
        b, t, mb, mt = sides[sg]
        for i in range(len(mb)):
            f1 = (b[i], mb[i], mt[i], t[i])
            f2 = (mb[i], b[i + 1], t[i + 1], mt[i])
            bm.faces.new(f1 if sg > 0 else tuple(reversed(f1)))
            bm.faces.new(f2 if sg > 0 else tuple(reversed(f2)))
    bp, tp, mbp, mtp = sides[1]
    bn, tn, mbn, mtn = sides[-1]
    for i in range(len(mbp)):
        bm.faces.new((tp[i], mtp[i], mtn[i], tn[i]))
        bm.faces.new((mtp[i], tp[i + 1], tn[i + 1], mtn[i]))
    bm.faces.new((bp[0], tp[0], tn[0], bn[0]))
    bm.faces.new((tp[-1], bp[-1], bn[-1], tn[-1]))
    return P._finish(name, bm, color)


def build_nadadeiras(col=NAD):
    out = []
    # dorsal baixa na base da cauda (s 16,4 a 18): raios inclinados para tras
    rays = []
    for s, hgt in ((16.3, .050), (16.8, .066), (17.3, .064), (17.8, .044)):
        p, n, t = skin(s, 0, -.010)
        rays.append((p, p + n * hgt + t * .030))
    out.append(fin_rays("dorsal", rays, (0, 1, 0), .006, .0025, col, notch=.22))
    # peitorais pequeninas atras da cabeca, no pescoco
    for sg in (-1, 1):
        p, nrm, t = skin(9.3, 90 * sg, -.006)
        up = Vector((0, 0, 1))
        rays = [(p + t * (-.010 + .020 * i) + up * (.010 - .020 * i),
                 p + nrm * .050 + t * (.030 + .010 * i) + up * (.026 - .036 * i)) for i in range(2)]
        out.append(fin_rays("peitoral", rays, t.cross(nrm), .004, .0018, col, notch=.25))
    return out


# ---------------------------------------------------------------- drip: danca do dragao
def build_fantasia():
    out = []
    # chifres dourados de galho, saindo da crista atras dos olhos e indo para tras
    for sg in (-1, 1):
        p, nrm, t = skin(7.0, -32 * sg, -.012)
        mid = p + Vector((.070, -sg * .045, .120))
        tip = mid + Vector((.120, -sg * .020, .060))
        out.append(P.tube("chifre", [p, mid, tip], [.022, .015, .004], 5, OURO))
        k = p + (mid - p) * .85
        out.append(P.tube("chifre", [k, k + Vector((-.020, -sg * .020, .080))], [.011, .003], 4, OURO))
    # sobrancelhas brancas peludas, grossas e levantadas (a cara brava da fantasia)
    for sg in (-1, 1):
        p, nrm, t = skin(6.0, -60 * sg, -.004)
        out.append(P.tube("sobrancelha", [p + Vector((-.040, 0, -.010)), p + Vector((.010, -sg * .018, .026)),
                                          p + Vector((.075, -sg * .030, .060))],
                          [(.024, .016), (.028, .020), (.005, .005)], 5, BRANCO, up=(0, 0, 1)))
    # barba branca de pelo embaixo da cabeca: tres tufos grossos caindo para tras
    for k, (s, L, dy) in enumerate(((5.3, .150, 0), (6.2, .190, .025), (7.2, .150, -.025))):
        p, nrm, t = skin(s, 180, -.012)
        q = p + Vector((.070, dy, -L))
        out.append(P.tube("barba", [p, p + Vector((.012, dy * .5, -L * .5)), q], [(.034, .022), (.026, .018), (.004, .004)],
                          5, BRANCO if k != 1 else OURO, up=(1, 0, 0)))
    # bigodes compridos e grossos saindo do labio, ondulando para tras (vermelho com ponta dourada)
    for sg in (-1, 1):
        p, nrm, t = skin(1.5, -90 * sg, -.003)
        pts = [p, p + Vector((.05, -sg * .07, .04)), p + Vector((.15, -sg * .11, -.02)), p + Vector((.26, -sg * .13, .04)),
               p + Vector((.37, -sg * .15, -.03))]
        out.append(P.tube("bigode", pts, [.012, .013, .011, .008, .002], 4,
                          lambda c, n, f: OURO if f.index >= 8 else VERM))
    # juba de pelo branco e dourado na nuca e no pescoco (tufos achatados caindo para tras)
    for i, (s, a, L) in enumerate(((7.6, 0, .19), (7.6, 55, .15), (7.6, -55, .15), (8.6, 30, .17), (8.6, -30, .17),
                                   (9.6, 0, .16), (9.6, 60, .13), (9.6, -60, .13))):
        p, nrm, t = skin(s, a, -.008)
        d = (nrm * .70 + t * 1.0).normalized()
        q = p + d * L
        out.append(P.tube("juba", [p, p + d * L * .5 + Vector((0, 0, .014)), q],
                          [(.032, .009), (.026, .008), (.004, .002)], 4, OURO if i % 3 == 1 else BRANCO,
                          up=tuple(nrm)))
    # pompom dourado na testa
    p, nrm, t = skin(5.2, 0, .010)
    out.append(P.tube("pompom", [p - nrm * .02, p + nrm * .032, p + nrm * .084], [.012, .042, .006], 6, OURO))
    # varas dos dancarinos: madeira com anel dourado na emenda com o pano
    for s in (11.6, 15.0, 19.0):
        p, nrm, t = skin(s, 180, -.015)
        foot = Vector((p.x, 0, p.z - .44))
        out.append(P.tube("vara", [p, foot], [.016, .014], 6, MADEIRA))
        out.append(P.tube("anel", [p + Vector((0, 0, -.020)), p + Vector((0, 0, -.050))], [.024, .024], 6, OURO))
    return out


# ---------------------------------------------------------------- montagem
def build(drip=False):
    P.clear()
    body = build_corpo(drip)
    pieces = [body] + build_nadadeiras(VERM if drip else NAD)
    pieces += P.eye(body, -.722, .432, .024, rim="#f0a750", look=(.3, .1))
    pieces += build_abas(drip)
    if drip:
        pieces += build_fantasia()
    return pieces


def tri_report(tag, pieces):
    tot = {}
    for o in pieces:
        k = o.name.split(".")[0]
        tot[k] = tot.get(k, 0) + sum(len(p.vertices) - 2 for p in o.data.polygons)
    print(f"[dragao] {tag} tris por peca:", sorted(tot.items(), key=lambda kv: -kv[1]), "total", sum(tot.values()))


if __name__ == "__main__":
    pc = build()
    tri_report("normal", pc)
    P.export("dragao_folhado", pc, base=BASE)
    pc = build(drip=True)
    tri_report("drip", pc)
    P.export("dragao_folhado_drip", pc, base=BASE)
    P.sheet(["dragao_folhado"])
