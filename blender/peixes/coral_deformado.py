"""Peixe-coral Deformado (Recife, se debate). Base: Bass (2 ossos, 0,92 m).
Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/coral_deformado.py
Saidas: assets/models/fish_coral_deformado.htfm, fish_coral_deformado_drip.htfm,
        build/previews/peixes/coral_deformado.png

Um black-bass que o recife comecou a engolir. Ele continua lido como o Bass do jogo (mesmo trecho em X, mesmas cores
oliva/caqui das costas e da barriga), e o coral e a deformacao vao por cima. O que faz um black-bass parecer ele:
1. Bocao: mandibula de baixo propria passando da de cima e a comissura indo ate debaixo do olho.
2. Olho alto e para a frente; testa subindo reto do focinho ate a nuca.
3. Operculo marcado em degrau atras da cabeca; peitoral logo atras dele e pelvicas embaixo da peitoral.
4. Duas dorsais (espinhos na frente, mole atras), anal curta embaixo da mole, cauda larga com bifurcacao rasa.
5. Costas oliva escuras, barriga caqui e manchas escuras enfileiradas no meio do flanco, do operculo ao pedunculo.
O que e deformado (tem de ler de longe): corcova alta e encarocada onde o coral nasceu; um tufo grosso de coral-
-chifre-de-veado rosa brotando da corcova (com a crosta roxa e polipos na base); coral-dedo roxo na testa, em cima
do olho grande; um olho saltado enorme no lado esquerdo e um olhinho no direito; mandibula torta para a esquerda com
dois dentes para fora; calombos de coral rosa no flanco; lobo de cima da cauda rasgado.
Drip: castelinho de aquario nas costas no lugar do tufo de coral, com bandeirinha - o peixe virou enfeite de aquario.
"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import plib as P
import bpy, bmesh, math
from mathutils import Vector, Matrix

BASE = "Bass"
# Paleta do jogo: as tres cores do Bass do jogo + as do coral
DORSO, VENTRE, FIN, MANCHA = "#58501d", "#c3bb74", "#615c3b", "#2b280e"
ROSA, PONTA, ROXO, ROXO_D, BOCA_P = "#f050bf", "#ffa1eb", "#8650f0", "#6039a8", "#29143c"
BOCA, DENTE = "#792828", "#ffffff"
PEDRA, PEDRA_D, JANELA, TELHA, BANDEIRA = "#cccccc", "#9a9a9a", "#222222", "#d9c1eb", "#ff1000"

# ---------------------------------------------------------------- corpo
# 10 vertices por anel, angulo a partir do dorso (0) ate a barriga (180); positivo = lado esquerdo (-Y).
# Faces (a face i liga os vertices i-1 e i): 0,1 dorso; 2,9 alto do flanco; 3,8 meio do flanco (faixa escura);
# 4..7 barriga. A divisao dorso/barriga cai na aresta de 100 graus, entao a cor segue a malha.
ANG = [0, 34, 74, 100, 140, 180, -140, -100, -74, -34]
M = len(ANG)
# x, topo, fundo, meia largura, z do centro
PROFILE = [
    (-.452, .018, -.016, .020, .000),   # 0  ponta do focinho (em cima da mandibula)
    (-.428, .046, -.032, .036, .004),   # 1
    (-.392, .072, -.058, .049, .004),   # 2
    (-.345, .096, -.086, .059, .002),   # 3  olho
    (-.296, .114, -.106, .066, .000),   # 4  preoperculo
    (-.270, .124, -.114, .070, -.002),  # 5  borda do operculo (anel mais largo)
    (-.256, .127, -.114, .064, -.002),  # 6  degrau do operculo
    (-.205, .166, -.124, .071, -.004),  # 7  corcova sobe
    (-.150, .194, -.130, .075, -.006),  # 8  alto da corcova (base do coral)
    (-.085, .174, -.132, .074, -.008),  # 9
    (-.010, .142, -.126, .068, -.008),  # 10
    (.070, .108, -.104, .057, -.006),   # 11
    (.150, .074, -.072, .042, -.004),   # 12
    (.225, .048, -.046, .027, 0.0),     # 13
    (.282, .040, -.040, .019, 0.0),     # 14 pedunculo
    (.306, .045, -.045, .012, 0.0),     # 15 raiz da cauda
]
OPERC = 5


def spine_y(x):
    """Coluna levemente torta em S, vista de cima."""
    return .008 * math.sin((x + .44) / .75 * 2 * math.pi) * min(1.0, (x + .46) / .2)


# carocos no contorno: (anel, vertice, metros para fora). Vertices: 0 dorso, 1-4 esquerda (de cima para baixo),
# 5 barriga, 6-9 direita (de baixo para cima). Os do dorso e da barriga quebram a silhueta.
LUMPS = [(7, 0, .010), (8, 1, .020), (9, 0, .024), (8, 9, .014), (10, 1, .012), (9, 6, .012),
         (10, 5, .020), (11, 5, .010), (3, 1, .016), (4, 0, .010), (11, 2, .012), (12, 8, .008), (2, 1, .010)]


def ring_point(x, top, bot, w, zc, a_deg):
    a = math.radians(a_deg)
    c, s = math.cos(a), math.sin(a)
    h = (top - zc) if c >= 0 else (zc - bot)
    shape = abs(s) ** (0.92 if c >= 0 else 0.72)      # dorso afilado, barriga cheia
    return Vector((x, -math.copysign(w * shape, s) + spine_y(x), zc + h * c))


def build_corpo():
    rows = []
    for k, (x, top, bot, w, zc) in enumerate(PROFILE):
        row = [ring_point(x, top, bot, w, zc, a) for a in ANG]
        if k == OPERC:                                  # operculo curvo: a borda recua no meio da altura
            for j in (2, 3, 4, 6, 7, 8):
                row[j].x += .012
        rows.append(row)
    for r, j, amt in LUMPS:
        x, top, bot, w, zc = PROFILE[r]
        p = rows[r][j]
        out = Vector((0, p.y - spine_y(x), p.z - zc)).normalized()
        rows[r][j] = p + out * amt
    # manchas escuras do black-bass no meio do flanco (faces 3 e 8): tres por lado, separadas por pele oliva
    # (nunca alternando claro/escuro nas duas direcoes, senao vira xadrez); a do meio sobe uma fileira
    blots = {(b, i) for b in (6, 7, 9, 10, 12) for i in (3, 8)} | {(9, 2), (10, 9)}
    # crosta roxa so na raiz do coral, no alto da corcova (as faces ali tem ~6 cm: mais que isso vira bloco)
    crust = {(7, 0), (7, 1), (8, 0), (8, 1)}

    def color(c, n, f):
        nb = (len(PROFILE) - 1) * M
        if f.index >= nb:
            return VENTRE
        band, i = divmod(f.index, M)
        if (band, i) in crust:
            return ROXO_D
        if (band, i) in blots:
            return MANCHA
        if i in (0, 1, 2, 9):
            return DORSO
        if i in (3, 8):                                 # cabeca: o meio do flanco e a bochecha
            return DORSO
        return VENTRE
    return P.section_mesh("corpo", [[tuple(p) for p in r] for r in rows], color)


def surf(body, x, z, side):
    """Ponto e normal da pele por ray cast lateral (side -1 esquerda/-Y, 1 direita)."""
    hit, p, n, _ = body.ray_cast(Vector((x, side * 2.0, z)), Vector((0, -side, 0)))
    assert hit, (x, z, side)
    return p, n.normalized()


def surf_top(body, x, y=0.0):
    hit, p, n, _ = body.ray_cast(Vector((x, y, 2.0)), Vector((0, 0, -1)))
    assert hit, (x, y)
    return p, n.normalized()


# ---------------------------------------------------------------- nadadeiras com raios
def fin_rays(name, rays, normal, t_ray, t_mem, color, notch=.25, tip_thin=.35):
    """Nadadeira plissada: raios grossos e membrana fina entre eles (o sombreamento chapado desenha os raios), e a
    borda recortada entre os raios (notch = fracao que a membrana recua). rays: [(base, ponta)] em 3D; normal: lado
    da espessura. A base fica enterrada no corpo (sem tampa)."""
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
    for i in range(len(mbp)):                         # borda recortada
        bm.faces.new((tp[i], mtp[i], mtn[i], tn[i]))
        bm.faces.new((mtp[i], tp[i + 1], tn[i + 1], mtn[i]))
    bm.faces.new((bp[0], tp[0], tn[0], bn[0]))        # bordo de ataque
    bm.faces.new((tp[-1], bp[-1], bn[-1], tn[-1]))    # bordo de fuga
    return P._finish(name, bm, color)


def fan(base0, base1, tips):
    """Raios com a base espalhada de base0 a base1 e as pontas dadas."""
    n = len(tips)
    return [(Vector(base0).lerp(Vector(base1), i / (n - 1)), Vector(t)) for i, t in enumerate(tips)]


def build_nadadeiras():
    out = []
    sy = spine_y
    # cauda larga de bass, bifurcacao rasa; o lobo de cima rasgado (um raio curto no meio do lobo)
    tips = [(.462, .142), (.400, .078), (.412, .004), (.440, -.070), (.462, -.136)]
    rays = fan((.290, sy(.29), .036), (.290, sy(.29), -.036), [(x, sy(.30), z) for x, z in tips])
    out.append(fin_rays("caudal", rays, (0, 1, 0), .0065, .0030, FIN, notch=.14))
    # dorsal mole, arredondada, depois do entalhe
    tips = [(.000, .200), (.055, .198), (.110, .160), (.150, .100)]
    rays = fan((-.020, sy(-.02), .130), (.150, sy(.15), .060), [(x, sy(x), z) for x, z in tips])
    out.append(fin_rays("dorsal", rays, (0, 1, 0), .0055, .0025, FIN, notch=.18))
    # o que sobrou da dorsal de espinhos, saindo de tras da crosta: tres espinhos com pouca membrana
    tips = [(-.092, .246), (-.064, .228), (-.036, .192)]
    rays = fan((-.100, sy(-.1), .160), (-.035, sy(-.035), .136), [(x, sy(x), z) for x, z in tips])
    out.append(fin_rays("espinhos", rays, (0, 1, 0), .0050, .0020, FIN, notch=.45, tip_thin=.2))
    # anal curta
    tips = [(.070, -.168), (.118, -.156), (.160, -.098)]
    rays = fan((.050, sy(.05), -.098), (.165, sy(.165), -.060), [(x, sy(x), z) for x, z in tips])
    out.append(fin_rays("anal", rays, (0, 1, 0), .0050, .0022, FIN, notch=.2))
    # peitorais logo atras do operculo, deitadas para tras
    for s in (-1, 1):
        y0 = s * .060
        base0, base1 = (-.252, y0 + sy(-.25), .002), (-.244, y0 + sy(-.24), -.044)
        tips = [(-.160, s * .090, -.004), (-.176, s * .090, -.064)]
        rays = fan(base0, base1, [(x, y + sy(x), z) for x, y, z in tips])
        out.append(fin_rays("peitoral", rays, (.15, s * -1, .25), .0045, .0020, FIN, notch=.25))
    # pelvicas embaixo da peitoral, para tras e para baixo
    for s in (-1, 1):
        base0, base1 = (-.232, s * .030 + sy(-.232), -.118), (-.200, s * .026 + sy(-.2), -.126)
        tips = [(-.180, s * .044, -.186), (-.150, s * .044, -.168)]
        rays = fan(base0, base1, [(x, y + sy(x), z) for x, y, z in tips])
        out.append(fin_rays("pelvica", rays, (0, s, -.25), .0045, .0020, FIN, notch=.2))
    return out


# ---------------------------------------------------------------- boca
def build_boca():
    """Mandibula de baixo propria (passa da de cima: bocao de bass), torta para a esquerda, com o vermelho da boca
    por dentro e dois dentes tortos para fora (base enterrada no labio)."""
    rows = []
    # x, y do centro (torta), z do labio, z do queixo, meia largura
    jaw = [(-.478, -.016, -.014, -.030, .012), (-.462, -.014, -.012, -.050, .028), (-.424, -.008, -.018, -.070, .041),
           (-.376, -.003, -.026, -.087, .051), (-.326, 0.0, -.036, -.100, .056)]
    ang = [0, 60, 120, 180, -120, -60]
    for x, yc, zt, zb, w in jaw:
        zc = (zt + zb) / 2
        h = (zt - zb) / 2
        rows.append([(x, yc - w * math.sin(math.radians(a)) * (0.85 if abs(a) < 90 else 1.0),
                      zc + h * math.cos(math.radians(a))) for a in ang])

    def col(c, n, f):
        if f.index >= 24:
            return VENTRE
        band, i = divmod(f.index, 6)
        if i in (0, 1):                     # topo da mandibula: o vermelho de dentro da boca
            return BOCA
        return VENTRE
    out = [P.section_mesh("mandibula", rows, col)]
    for p0, p1 in (((-.458, -.034, -.020), (-.463, -.040, .006)), ((-.432, -.046, -.024), (-.434, -.052, -.002))):
        out.append(P.tube("dente", [p0, p1], [.0060, .0012], 3, DENTE))
    return out


# ---------------------------------------------------------------- olhos
def eye_side(body, x, z, r, side, bulge=1.0, look=(0.0, 0.0), lid=None):
    """Olho do pinguim assentado no flanco por ray cast lateral, com palpebra-anel inchada em volta.
    bulge > 1 saltado. side: -1 lado esquerdo (-Y), 1 direito."""
    p, n = surf(body, x, z, side)
    tx = Vector((1, 0, 0))
    fwd = (tx - n * tx.dot(n)).normalized()
    up = n.cross(fwd).normalized()
    if up.z < 0:
        up = -up

    def point(a, b, d):
        return p + fwd * a + up * b + n * d
    ox, oy = look[0] * r * .35, look[1] * r * .35
    spec = [(r, -r * .20), (r * .98, r * .30 * bulge), (r * .55, r * .50 * bulge)]
    rings = [[point(rr * math.cos(a) + (ox if k == 2 else 0), rr * math.sin(a) + (oy if k == 2 else 0), d)
              for a in P.angles(8)] for k, (rr, d) in enumerate(spec)]
    out = [P.section_mesh("olho", rings, lambda c, nn, f: "#060814" if f.index == 17 else "#ffffff")]
    bm = bmesh.new()
    hx, hy = ox - r * .26, oy + r * .08
    bm.faces.new([bm.verts.new(point(hx + a, hy + b, r * .54 * bulge)) for a, b in
                  [(0, 0), (r * .26, 0), (r * .26, r * .26), (0, r * .26)]])
    out.append(P._finish("reflexo", bm, "#ffffff"))
    if lid:
        rings = [[point(rr * math.cos(a), rr * math.sin(a), d) for a in P.angles(8)]
                 for rr, d in [(r * 1.45, -r * .25), (r * 1.08, r * .34)]]
        out.append(P.section_mesh("palpebra", rings, lid))
    return out


# ---------------------------------------------------------------- coral
def branch(name, pts, r0, r1, col, tip=PONTA, segs=5):
    """Galho de coral grosso: tubo afinando com a ponta clara de crescimento (a ultima faixa e a tampa)."""
    n = len(pts)
    radii = [r0 + (r1 - r0) * i / (n - 1) for i in range(n)]
    last = (n - 2) * segs

    def c(cc, nn, f):
        if f.index == (n - 1) * segs + 1 or last <= f.index < last + segs:
            return tip
        return col
    return P.tube(name, pts, radii, segs, c)


def nub(name, p, n, r, h, col=ROSA, tip=PONTA, segs=5):
    """Calombo de coral: domo baixo e rombo saindo da pele (base enterrada), lado rosa e o alto claro, como a
    ponta de crescimento dos galhos. (A versao com a boca escura de polipo parecia porca de parafuso.)"""
    n = Vector(n).normalized()
    pts = [p - n * .005, p + n * h * .55, p + n * h]

    def c(cc, nn, f):
        return tip if f.index == 2 * segs + 1 or f.index >= segs and f.index < 2 * segs and nn.dot(n) > .6 else col
    return P.tube(name, pts, [r, r * .92, r * .52], segs, c)


def build_coral_costas(body):
    """Tufo de coral-chifre-de-veado rosa na corcova: troncos grossos que bifurcam, pontas claras. Na base, a crosta
    roxa abraca a corcova e tem polipos em taca."""
    out = []
    x0 = -.150
    root, rn = surf_top(body, x0, spine_y(x0))
    stems = [  # (direcao do tronco, comprimento, galhos [(fracao, direcao, comprimento)])
        (Vector((-.55, -.30, 1)), .125, [(.65, Vector((-1, -.30, .45)), .070), (1.0, Vector((-.40, -.15, 1)), .066)]),
        (Vector((.05, .10, 1)), .165, [(.55, Vector((.55, .70, .80)), .070), (1.0, Vector((-.10, -.25, 1)), .072)]),
        (Vector((.60, -.35, .85)), .120, [(.75, Vector((.75, .20, .80)), .064)]),
    ]
    for d, L, kids in stems:
        d = d.normalized()
        pts = [root - d * .015, root + d * L * .5 + Vector((0, 0, .010)), root + d * L]
        out.append(branch("coral", pts, .0220, .0150, ROSA, tip=ROSA))
        for frac, kd, kl in kids:
            s0 = root + d * L * frac
            kd = kd.normalized()
            kp = [s0 - kd * .008, s0 + kd * kl]
            out.append(branch("coral", kp, .0150, .0100, ROSA))
    return out


def build_coral_testa(body):
    """Coral-dedo roxo na testa, em cima do olho grande: dedos curtos e grossos, pontas claras."""
    out = []
    base, n = surf(body, -.330, .080, -1)
    base = base + Vector((0, .010, 0))
    for d, L, r in ((Vector((-.60, -.45, 1)), .072, .0175), (Vector((.45, -.20, 1)), .086, .0185)):
        d = d.normalized()
        out.append(branch("coral_testa", [base - d * .012, base + d * L * .6, base + d * L], r, r * .85, ROXO))
    return out


def build_calombos(body):
    """Calombos de coral no flanco, escorrendo da corcova (lado esquerdo, o do olho grande, e um no direito)."""
    out = []
    # uma colonia no flanco esquerdo, escorrendo da corcova (duas tacas de tamanhos diferentes), e uma no direito
    for x, z, s, r, h in ((-.120, .100, -1, .024, .024), (-.058, .066, -1, .017, .017), (-.090, .070, 1, .020, .020)):
        p, n = surf(body, x, z, s)
        out.append(nub("calombo", p, n, r, h))
    return out


# ---------------------------------------------------------------- drip: castelinho de aquario
def build_castelo(body):
    out = []
    x0 = -.150
    root, rn = surf_top(body, x0, spine_y(x0))
    z0 = root.z - .004
    yc = spine_y(x0)
    # base de pedra encaixada na corcova
    out.append(P.tube("base_castelo", [(x0 - .065, yc, z0 - .010), (x0, yc, z0 + .014), (x0 + .060, yc, z0 - .012)],
                      [(.040, .016), (.046, .022), (.036, .014)], 6, PEDRA_D, up=(0, 0, 1)))
    # torre do meio (quadrada) com ameias
    out.append(P.box("torre", (x0, yc, z0 + .075), (.060, .052, .100), PEDRA))
    for k in range(8):
        a = math.radians(45 * k)
        cx, cy = math.cos(a), math.sin(a)
        if abs(cx) > .3 and abs(cy) > .3:            # cantos
            px, py = .025 * math.copysign(1, cx), .021 * math.copysign(1, cy)
        elif abs(cx) > .3:
            px, py = .025 * math.copysign(1, cx), 0.0
        else:
            px, py = 0.0, .021 * math.copysign(1, cy)
        out.append(P.box("ameia", (x0 + px, yc + py, z0 + .131), (.013, .013, .014), PEDRA))

    def arch(cx, cz, w, h, face_y):
        """Porta/janela em arco: placa escura fina rente a parede (com espessura, para ver dos dois lados)."""
        pts = [(-w / 2, 0), (-w / 2, h * .62), (-w * .3, h * .9), (0, h), (w * .3, h * .9), (w / 2, h * .62), (w / 2, 0)]
        o = P.fin("arco", [(cx + a, cz + b) for a, b in pts], .002, JANELA)
        o.data.transform(Matrix.Translation((0, face_y, 0)))
        return o
    out.append(arch(x0, z0 + .030, .024, .036, yc - .0262))
    out.append(arch(x0 - .010, z0 + .085, .010, .016, yc - .0262))
    out.append(arch(x0 + .012, z0 + .085, .010, .016, yc - .0262))
    out.append(arch(x0, z0 + .085, .012, .018, yc + .0262))
    # duas torres redondas com telhado conico
    for dx, hgt, rr in ((-.050, .135, .019), (.048, .112, .017)):
        cx = x0 + dx
        out.append(P.tube("torre_redonda", [(cx, yc, z0 - .002), (cx, yc, z0 + hgt)], [rr, rr * .96], 6, PEDRA))
        out.append(P.tube("telhado", [(cx, yc, z0 + hgt - .004), (cx, yc, z0 + hgt + .052)], [rr * 1.35, .0015], 6,
                          TELHA))
        out.append(arch(cx, z0 + hgt * .62, .008, .015, yc - rr * .97))
    # bandeirinha na torre mais alta
    cx = x0 - .050
    top = z0 + .135 + .052
    out.append(P.tube("mastro", [(cx, yc, top - .006), (cx, yc, top + .040)], [.0018, .0015], 4, PEDRA_D))
    flag = P.fin("bandeira", [(cx, top + .038), (cx + .034, top + .030), (cx, top + .021)], .002, BANDEIRA)
    flag.data.transform(Matrix.Translation((0, yc, 0)))
    out.append(flag)
    return out


# ---------------------------------------------------------------- montagem
def build(drip=False):
    P.clear()
    body = build_corpo()
    pieces = [body] + build_nadadeiras() + build_boca()
    lid = lambda c, n, f: DORSO if f.index < 8 or n.z > .3 else VENTRE
    pieces += eye_side(body, -.362, .040, .030, -1, bulge=1.5, look=(.3, .2), lid=lid)     # olho saltado
    pieces += eye_side(body, -.372, .048, .012, 1, bulge=1.0, look=(.4, 0))                 # olhinho
    pieces += build_coral_testa(body) + build_calombos(body)
    pieces += build_castelo(body) if drip else build_coral_costas(body)
    return pieces


def tri_report(tag, pieces):
    tot = {}
    for o in pieces:
        k = o.name.split(".")[0]
        tot[k] = tot.get(k, 0) + sum(len(p.vertices) - 2 for p in o.data.polygons)
    print(f"[coral] {tag} tris por peca:", sorted(tot.items(), key=lambda kv: -kv[1]), "total", sum(tot.values()))


if __name__ == "__main__":
    pc = build()
    tri_report("normal", pc)
    P.export("coral_deformado", pc, base=BASE)
    pc = build(drip=True)
    tri_report("drip", pc)
    P.export("coral_deformado_drip", pc, base=BASE)
    P.sheet(["coral_deformado"])
