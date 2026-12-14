"""Acessório do Baleeiro: carregador de mola de 4 arpões com culatra aberta e ferrolho (melhoria da Oficina do Arpão).

Coordenadas de PROJETO (metros; +Y = frente/cano, +Z = cima, +X = direita), compartilhadas pela malha e pelas poses.
Ângulos em volta do cano medidos no plano XZ a partir de +X (0 = direita, 90 = cima, 180 = esquerda, 270 = baixo).

Mecânica (terceira passada):
- Com a melhoria, a metade da frente do cano (y >= CUT) da base fica escondida (grupo "cano", só no arpão comum) e
  entra o grupo "mag_cano": o mesmo cano de latão, mas com uma CULATRA ABERTA (janela de alimentação WIN, aberta
  de WIN_A[0] a WIN_A[1] graus, para o lado do carregador e para a câmera) e um rasgo estreito na boca (SLOT_A) por
  onde só a haste passa. As pontas das reservas ficam na frente da boca, numa gaiola de ferro, então o arpão sobe
  sem atravessar parede nenhuma.
- FERROLHO (osso novo "Ferrolho", filho de Gun): tampa de latão que corre por fora do cano, com punho de ferro e
  bola de latão na traseira, uma ponte que atravessa a janela e uma haste de aço por dentro do cano. Fechado, a tampa
  cobre a janela e a haste segura a pilha; destrava girando LOCK graus em volta do eixo do cano e recua THROW.
  Aberto, a mola sobe o arpão de cima para a culatra; ao fechar, a face da haste empurra o arpão THROW para a frente
  até o lugar dele na boca (e ele gira 45° no caminho, do ângulo do carregador para o de repouso).
- O carregador (caixote de ripas inclinado TILT graus para baixo-esquerda, lado da câmera) fica sob a metade da frente
  do cano; janela lateral com trinco (osso Trigger) para encher; corda com punho em T (MagRelease) sai do carretel.
"""
import math
import numpy as np
from animlib import K, T, Rpiv, pt, vec, inv, blend

# --- pontos do rig original
REEL = (0, -.042, -.070)            # centro do carretel (osso Mag)
PIVOT = (-.030, -.102, -.040)       # pivô da trava do carretel (osso MagRelease)
TRIGGER_PIV = (0, -.137, -.035)     # pivô do gatilho (osso Trigger)
ZB = .013                           # eixo do cano
TOGGLE = (-.054, -.050, -.118)      # centro do punho em T em repouso
CRANK = (-.058, -.062, -.086)       # punho de madeira da manivela do carretel (osso Mag), igual ao HANDLE do Reload da base
# --- cano (perfil IDÊNTICO ao de weapons_v2.arpao; usado para separar o trecho fechado da base)
BRASS_, IRON_, GOLD_, DARK_ = '#e8b84a', '#3c4c58', '#ffe08a', '#1e262c'
BARREL_PROF = [(0.060, 0.0200, BRASS_), (0.110, 0.0185, IRON_), (0.122, 0.0205, IRON_), (0.134, 0.0185, BRASS_), (0.300, 0.0165, IRON_),
               (0.312, 0.0190, IRON_), (0.324, 0.0165, BRASS_), (0.470, 0.0150, IRON_), (0.482, 0.0175, IRON_), (0.494, 0.0150, BRASS_),
               (0.575, 0.0150, BRASS_), (0.590, 0.0200, GOLD_), (0.606, 0.0220, GOLD_), (0.612, 0.0200, BRASS_), (0.612, 0.0125, DARK_),
               (0.560, 0.0125, DARK_)]
CUT = .324                          # daqui para a frente o cano da base vira o grupo "cano" (fechado)
# --- culatra aberta e ferrolho
WIN = (.355, .525)                  # janela de alimentação (y)
WIN_A = (90, 270)                   # setor ABERTO da janela (graus): a metade esquerda do cano
SLOT_A = (198, 270)                 # setor aberto do rasgo da boca (y WIN[1]..boca)
R_IN = .0125                        # raio da alma
THROW = .13                         # curso do ferrolho = recuo do arpão no assento
LOCK = 35.0                         # giro de destravar (positivo = o punho sobe)
COVER_Y, COVER_A = (.335, .525), (90, 198)   # tampa do ferrolho fechada
ROD_Y = (.355, .500)                # haste interna fechada (a face empurra o rabo do arpão, que fica em y .500)
KNOB_A, KNOB_R, KNOB_Y = 200.0, .046, .252   # punho do ferrolho (bola), fechado: na frente da mão do fuste
KNOB = (KNOB_R * math.cos(math.radians(KNOB_A)), KNOB_Y, ZB + KNOB_R * math.sin(math.radians(KNOB_A)))
KNOB_PALM, KNOB_FING, KNOB_NORM = (-.004, -.013, -.004), (.25, .25, .93), (.30, .90, .10)   # pegada da mão esquerda no punho
ARM_A = 195.0                       # haste de ferro que liga a tampa ao punho, por fora do cano
# --- carregador
TOP, STEP = -.056, .030             # eixo da reserva superior (round_1) e passo da pilha (desenho sob o cano)
SEAT = (0, -THROW, TOP - ZB)        # deslocamento reserva superior <- arpão da boca (Bolt)
Y0, Y1, YH = .352, .600, .760       # caixa: trás, frente; frente da gaiola das pontas
YR = .530                           # fim da ripa de cima do lado direito (o olhal da corda fica logo à frente)
XW, WALL = .031, .007               # meia largura externa e espessura das ripas
ZT, ZR, ZF = -.007, -.052, -.162    # topo das ripas (sob o cano), divisão das ripas, fundo do assoalho
FLOOR = ZF + .008                   # face de cima do assoalho
HINGE = (-.036, .568, -.010)        # pino do trinco (frente da janela lateral, na ripa de cima)
HOOK = (-.036, .568, -.146)         # gancho do trinco
PALM = (-.019, .480, TOP)           # pegada da reserva na mão esquerda
FINGERS = (.24, .30, -1)
NORMAL = (1, .06, .12)
TILT = 45.0                         # a caixa gira isto em torno do eixo do cano, para baixo-ESQUERDA (lado da câmera)
ABRE_PICO, FECHA_PICO = .186, .053   # clique dentro de arpao_ferrolho_abre/fecha.wav (s): o som começa antes do impacto
RUST, RUST_D, RUST_O = '#a85739', '#793e28', '#b34800'   # ferrugem: média, escura, laranja viva (pixels da paleta)


def _tilt_mat():
    return Rpiv("y", TILT, (0, 0, ZB))


def tilt_pt(p):
    """Ponto de projeto do carregador desenhado sob o cano -> posição inclinada."""
    return pt(_tilt_mat(), p)


def tilt_dir(d):
    return _tilt_mat()[:3, :3] @ np.asarray(d, float)


SEAT_T, HINGE_T, HOOK_T, PALM_T = tilt_dir(SEAT), tilt_pt(HINGE), tilt_pt(HOOK), tilt_pt(PALM)
FINGERS_T, NORMAL_T = tilt_dir(FINGERS), tilt_dir(NORMAL)
WINDOW_N = tilt_dir((-1, 0, 0))     # normal da janela lateral do carregador (gun), para orientar as poses de câmera
RISE = tilt_dir((0, 0, ZB - TOP))   # reserva de cima -> linha do cano (dentro da culatra aberta)
CHAMBER = np.array([0, -THROW, 0])  # Bolt na culatra, antes de o ferrolho empurrar
SPRING_COLS = ['#a9bcc8', '#6c7c88', RUST, '#a9bcc8', '#6c7c88', RUST_D, '#a9bcc8', '#6c7c88', RUST, '#a9bcc8', '#6c7c88',
               '#a9bcc8', RUST_D, '#6c7c88', '#a9bcc8']


def ferrolho_mat(slide=0.0, lock=0.0):
    """Movimento do ferrolho (projeto): slide 0 fechado .. 1 recuado THROW; lock 0 travado .. 1 destravado."""
    return T(0, -THROW * slide, 0) @ Rpiv("y", LOCK * lock, (0, 0, ZB))


def bolt_mat(offset, roll):
    """Arpão da boca (osso Bolt): deslocado 'offset' e girado 'roll' graus em volta do eixo do cano."""
    return T(offset) @ Rpiv("y", roll, (0, 0, ZB))


def _w():
    import weapons_v2 as w
    return w


# ------------------------------------------------------------------ helpers de modelagem
def tint(g, fn):
    """Recolore faces pelo centro: fn(centro, cor) -> cor."""
    from mathutils import Vector
    for i, f in enumerate(g.f):
        c = sum((g.v[j] for j in f), Vector()) / len(f)
        g.c[i] = fn(c, g.c[i])
    return g


def strip(loop, y0, y1, col):
    """Cinta chapada que contorna o perfil fechado 'loop' [(x,z)] entre y0 e y1 (1 quad por trecho)."""
    return _w().loft([[(x, y0, z) for x, z in loop], [(x, y1, z) for x, z in loop]], col, cap=False)


def clamp_loop(r, top=ZT):
    """Perfil de uma cinta que abraça a caixa por baixo e pelos lados e passa por cima do cano (e da tampa do
    ferrolho, que corre por baixo dela)."""
    e = XW + .003                    # 3 mm fora das ripas e do assoalho (a 1,5 mm piscava)
    pts = [(-e, ZF - .003), (e, ZF - .003), (e, top)]
    pts += [(r * math.cos(math.radians(a)), ZB + r * math.sin(math.radians(a))) for a in range(-30, 211, 30)]
    pts.append((-e, top))
    return pts


def helix(z0, z1, turns, yc, rx, ry, wire, cols, ppt=6):
    """Mola espiral de eixo vertical (seção triangular), elíptica no plano XY."""
    n = int(round(turns * ppt))
    pts = [(rx * math.cos(math.tau * turns * i / n), yc + ry * math.sin(math.tau * turns * i / n), z0 + (z1 - z0) * i / n)
           for i in range(n + 1)]
    return _w().sweep(pts, [wire] * len(pts), 3, cols, ph=.5)


GAP = .0025     # anti z-fighting: nenhuma face da melhoria fica paralela e sobreposta a outra a menos disto


def drip(p, d, n, w, L, col):
    """Escorrido de ferrugem: cunha (tetraedro, 4 tris) EMBUTIDA na superfície, sem face paralela colada nela:
    a borda de cima sai GAP para fora e a ponta entra .002 na peça, então a face da frente corta a superfície em ângulo
    (> 6°) e não pisca. p = topo (centro, na superfície), d = direção do escorrido, n = normal da superfície,
    w = largura no topo, L = comprimento."""
    from mathutils import Vector
    p, d, n = Vector(p), Vector(d).normalized(), Vector(n).normalized()
    s = d.cross(n)
    a, b, c = p - s * w / 2 + n * GAP, p + s * w / 2 + n * GAP, p + d * L - n * .002
    back = p + d * L * .3 - n * .004
    return _w().Geo([a, b, c, back], [(0, 1, 2), (0, 2, 3), (1, 3, 2), (0, 3, 1)], [col] * 4)


def rivet(r, h, col, n, at):
    """Rebite: pirâmide de 4 lados (6 tris) apontando na normal n, base em 'at'."""
    return _w().lathe([(0, r, col), (h, 0)], 4, cap=True).aim(n).mv(*at)


def shell(prof, phis, r_in, in_col, edge_col, start_col=None, end_col=None):
    """Casca de tubo em volta do eixo do cano só no setor 'phis' (graus, crescentes): sólido FECHADO (superfície de
    fora pelo perfil [(y, raio[, cor])], alma lisa de raio r_in numa faixa só, faces de corte planas nas bordas e
    tampas nas pontas)."""
    from mathutils import Vector
    m = _w()
    n, rows = len(phis), len(prof)
    P = lambda r, a, y: Vector((r * math.cos(math.radians(a)), y, ZB + r * math.sin(math.radians(a))))
    v = [P(p[1], a, p[0]) for p in prof for a in phis] + [P(r_in, a, y) for y in (prof[0][0], prof[-1][0]) for a in phis]
    O = lambda k, j: k * n + j
    I = lambda k, j: rows * n + (0 if k == 0 else n) + j
    cols, last = [], None
    for p in prof:
        last = p[2] if len(p) > 2 else last
        cols.append(last)
    f, c = [], []
    for k in range(rows - 1):
        for j in range(n - 1):
            f.append((O(k, j), O(k, j + 1), O(k + 1, j + 1), O(k + 1, j))); c.append(cols[k])
    for j in range(n - 1):
        f += [(I(0, j), I(1, j), I(1, j + 1), I(0, j + 1)),
              (O(0, j), I(0, j), I(0, j + 1), O(0, j + 1)), (O(rows - 1, j), O(rows - 1, j + 1), I(1, j + 1), I(1, j))]
        c += [in_col, start_col or edge_col, end_col or edge_col]
    for j in (0, n - 1):                       # bordas do setor: um polígono plano (contém o eixo) da ponta à ponta
        f.append(tuple(O(k, j) for k in range(rows)) + (I(1, j), I(0, j))); c.append(edge_col)
    return m.Geo(v, f, c)


def sector(a0, a1, step=36.0):
    """Ângulos de a0 a a1 (graus, crescentes) na grade de 36° do cano (fase 18°), com as pontas exatas."""
    out = [a0]
    a = 18.0 + 36.0 * math.ceil((a0 - 18.0) / 36.0 + 1e-9)
    while a < a1 - 1e-6:
        if a > a0 + 1e-6:
            out.append(a)
        a += step
    return out + [a1]


def round_mesh():
    """Reserva: a silhueta do arpão da boca deslocada para o assento (haste quadrada com pé, anel de latão, farpa)."""
    from mathutils import Vector
    m = _w()
    y0 = .5 + SEAT[1]
    g = m.lathe([(y0, .0055, m.STEEL), (y0 + .272, .0055)], 4, cap=True)
    g.add(m.lathe([(y0 + .140, .0085, m.BRASS), (y0 + .150, .0085)], 4, cap=False))
    yb = .752 + SEAT[1]
    verts = [Vector(p) for p in [(0, yb + .12, 0), (0, yb, .022), (0, yb, -.022), (-.006, yb + .03, 0), (.006, yb + .03, 0)]]
    g.add(m.Geo(verts, [(0, 1, 3), (2, 0, 3), (1, 0, 4), (0, 2, 4)], [m.LSTEEL, m.STEEL, m.LSTEEL, m.STEEL]))
    return g.mv(z=TOP)


# ------------------------------------------------------------------ malha
def open_barrel():
    """Grupo mag_cano (osso Gun): o trecho do cano a partir de CUT, com a culatra aberta e o rasgo da boca."""
    m = _w()
    g = m.Geo()
    tube = m.lathe([(CUT, .0165, m.BRASS), (WIN[0], .0165)], 10, cz=ZB)
    g.add(tint(tube, lambda p, col: m.DARK if p.y > WIN[0] - .0005 else col))          # parede do fundo da janela
    closed = sector(WIN_A[1] - 360, WIN_A[0])                                           # setor fechado da janela
    g.add(shell([(WIN[0], .0165, m.BRASS), (.470, .0165, m.IRON), (.482, .0175, m.IRON), (.494, .0150, m.BRASS), (WIN[1], .0150)],
                closed, R_IN, m.DARK, m.DBRONZE, m.DARK, m.DARK))
    closed = sector(SLOT_A[1] - 360, SLOT_A[0])
    g.add(shell([(WIN[1], .0150, m.BRASS), (.575, .0150, m.BRASS), (.590, .0200, m.GOLD), (.606, .0220, m.GOLD), (.612, .0200)],
                closed, R_IN, m.DARK, m.DBRONZE, m.DARK, m.BRASS))
    return g


def ferrolho_mesh():
    """Grupo mag_ferrolho (osso Ferrolho), fechado: tampa de latão por fora, punho com bola, ponte e haste por dentro."""
    m = _w()
    g = m.Geo()
    y0, y1 = COVER_Y
    cover = shell([(y0, .0225, m.IRON), (y0 + .012, .0225, m.STEEL), (y1 - .012, .0225, m.IRON), (y1, .0225)],
                  sector(*COVER_A), .0195, m.DARK, m.IRON, m.IRON, m.IRON)
    g.add(tint(cover, lambda p, col: RUST if (col == m.STEEL and p.y > y1 - .06 and p.z < ZB + .004) else col))   # ferrugem embaixo, na frente
    a = math.radians(168)                                                                   # escorrido descendo pela curva da tampa
    g.add(drip((.0225 * math.cos(a), y1 - .045, ZB + .0225 * math.sin(a)), (-.1, 0, -.99), (math.cos(a), 0, math.sin(a)), .006, .010, RUST_D))
    for y in (y0 + .040, y1 - .040):                                                    # rebites da tampa
        g.add(rivet(.0026, .0022, m.GOLD, (-math.cos(math.radians(36)), 0, math.sin(math.radians(36))),
                    (.0226 * math.cos(math.radians(144)), y, ZB + .0226 * math.sin(math.radians(144)))))
    # haste de ferro: corre por fora do cano, da traseira da tampa até o punho (bola de latão) na frente da mão do fuste
    def polar(r, a, y):
        return (r * math.cos(math.radians(a)), y, ZB + r * math.sin(math.radians(a)))
    arm = m.box(.003, y0 + .008 - (KNOB_Y + .004), .008, 0, m.IRON).rot('Y', -ARM_A)
    g.add(arm.mv(*polar(.0228, ARM_A, (y0 + .008 + KNOB_Y + .004) / 2)))
    g.add(m.sweep([polar(.0215, ARM_A + 2, KNOB_Y + .002), polar(.033, KNOB_A - 1, KNOB_Y + .001),
                   polar(KNOB_R - .006, KNOB_A, KNOB_Y)], [.0040, .0038, .0034], 4, m.IRON))
    ball = m.lathe([(-.0095, 0.0, m.GOLD), (-.0055, .0080, m.GOLD), (.0015, .0098, m.BRASS), (.0075, .0070, m.BRASS), (.0100, 0.0)], 6)
    g.add(ball.aim(np.array(polar(1, KNOB_A, 0)) - np.array([0, 0, ZB])).mv(*KNOB))
    # ponte (atravessa a janela, a 170°) e haste de aço por dentro do cano; a face da haste empurra o rabo do arpão
    a = math.radians(170)
    bridge = m.box(.0125, .010, .006, 0, m.STEEL).rot('Y', -170).mv(.0150 * math.cos(a), ROD_Y[1] - .008, ZB + .0150 * math.sin(a))   # 3 mm atrás da face da haste
    g.add(bridge)
    g.add(m.lathe([(ROD_Y[0], .0105, m.STEEL), (ROD_Y[1], .0105, m.LSTEEL)], 6, cz=ZB))
    return g


def extra_model(w):
    import json, os
    from mathutils import Matrix
    m = _w()
    import anims_v2_clips as c

    def put(g, group, bone="Gun", tilt=True):
        w.put(g.rot('Y', TILT, (0, 0, ZB)) if tilt else g, bone, group=group)

    w.bones = [*w.bones, "l_IK", "Ferrolho"]
    w.bind_alias = {"Ferrolho": "Gun"}          # osso novo, filho de Gun com transform local identidade
    put(open_barrel(), "mag_cano", tilt=False)
    put(ferrolho_mesh(), "mag_ferrolho", "Ferrolho", tilt=False)

    YC, YL = (Y0 + Y1) / 2, Y1 - Y0
    box = m.Geo()
    # assoalho de nogueira (escuro por dentro)
    floor = m.box(2 * XW, YL, .008, 0, m.WALNUT).mv(0, YC, (ZF + FLOOR) / 2)
    box.add(tint(floor, lambda p, col: m.DARK if p.z > FLOOR - .001 else col))
    # lado direito: três ripas com frestas (a de cima acaba antes do olhal da corda, sob a boca)
    for y0, y1, z0, z1 in ((Y0, Y1, -.086, FLOOR), (Y0, Y1, ZR, -.082), (Y0, YR, ZT, ZR + .004)):
        yc = (y0 + y1) / 2
        slat = m.box(WALL, y1 - y0, z0 - z1, 0, m.WOOD).mv(XW - WALL / 2, yc, (z0 + z1) / 2)
        box.add(tint(slat, lambda p, col, yc=yc, hl=(y1 - y0) / 2: m.DARK if p.x < XW - WALL + .001 else (m.WALNUT if abs(p.y - yc) > hl - .001 else col)))
    # lado esquerdo: só a ripa de cima; a janela vai dela até o assoalho
    rail = m.box(WALL, YL, .024, 0, m.WOOD).mv(-(XW - WALL / 2), YC, ZT - .012)
    box.add(tint(rail, lambda p, col: m.WALNUT if (abs(p.y - YC) > YL / 2 - .001 or p.z < ZT - .023) else col))
    # traseira: chapa de latão embaixo escondendo a base da mola
    # (a chapa fica GAP atrás da caixa, GAP para dentro dos lados e GAP acima do fundo: nenhuma face coplanar com o
    # assoalho e as ripas)
    plate = m.box(2 * (XW - GAP), WALL, .038 - GAP, 0, m.BRASS).mv(0, Y0 - GAP + WALL / 2, ZF + GAP + (.038 - GAP) / 2)
    box.add(tint(plate, lambda p, col: m.DBRONZE if p.y > Y0 - GAP + WALL - .001 else col))
    for x, L in ((-.019, .022), (.011, .014)):                     # escorridos dos rebites pela chapa
        box.add(drip((x, Y0 - GAP, ZF + .036), (0, 0, -1), (0, -1, 0), .006, L, RUST))
    # guarda das pontas: gaiola de ferro na frente da boca (assoalho, duas longarinas afiladas em cima, dois montantes
    # na frente e uma barra baixa), com ferrugem nas arestas de cima e escorrendo pelos montantes
    # (montantes de 10x9 mm; assoalho, longarinas e barra entram GAP para dentro deles: nenhuma face coplanar)
    fl_y0, fl_y1 = Y1 - .004, YH - 2 * GAP
    box.add(tint(m.box(2 * (XW - GAP), fl_y1 - fl_y0, .008, 0, m.IRON).mv(0, (fl_y0 + fl_y1) / 2, -.146),
                 lambda p, col: RUST_D if p.z > -.143 else col))
    for s in (-1, 1):
        rail2 = m.slab([(Y1 - .004, -.036), (YH - GAP, -.058), (YH - GAP, -.070), (Y1 - .004, -.050)], .005, 0, m.STEEL, x=s * (XW - .005))
        box.add(tint(rail2, lambda p, col: RUST if p.z > -.047 - .14 * (p.y - Y1) else col))
        post = m.box(.010, .009, .090, 0, m.IRON).mv(s * (XW - .005), YH - .0045, -.102)
        box.add(tint(post, lambda p, col: RUST_D if p.z > -.060 else col))
        box.add(drip((s * XW, YH - .0045, -.070), (0, 0, -1), (s, 0, 0), .006, .035, RUST_O))
    bar = m.box(2 * (XW - .0035), .004, .020, 0, m.IRON).mv(0, YH - .0045, -.132)
    box.add(tint(bar, lambda p, col: RUST if p.y < YH - .0055 else col))
    box.add(drip((-(XW - GAP), Y1 + .012, -.044), (0, 0, -1), (-1, 0, 0), .006, .030, RUST))         # na longarina
    # cintas de latão: abraçam a caixa e passam por cima do cano e da tampa do ferrolho (que corre por baixo delas)
    for y0, y1, rusty in ((Y0 + .004, Y0 + .019, {0, 12, 13}), (WIN[1] + .004, WIN[1] + .019, {1, 2, 11})):
        box.add(strip(clamp_loop(.0255), y0, y1, lambda k, j, rr=rusty: (RUST if j in rr else m.BRASS)))
        for z, col in zip((-.064, -.106, -.150), (m.GOLD, RUST_O, m.GOLD)):
            box.add(rivet(.0035, .003, col, (-1, 0, 0), (-XW - .003, (y0 + y1) / 2, z)))
            if col == RUST_O:
                box.add(drip((-XW - .003, (y0 + y1) / 2, z - .004), (0, 0, -1), (-1, 0, 0), .005, .030, RUST_D))
        box.add(rivet(.0035, .003, m.GOLD, (1, 0, 0), (XW + .003, (y0 + y1) / 2, -.095)))
    put(box, "mag_box")

    # trinco (osso Trigger): barra de latão pendurada num pino na frente da janela lateral, gancho enferrujado embaixo
    gate = m.box(.006, .009, HINGE[2] - HOOK[2] + .006, 0, m.BRASS).mv(HINGE[0], HINGE[1], (HINGE[2] + HOOK[2]) / 2 + .003)
    gate = tint(gate, lambda p, col: RUST_D if p.z < HOOK[2] + .030 else col)
    gate.add(m.lathe([(-.006, .0045, m.IRON), (.006, .0045)], 5, cap=True, ph=math.radians(9)).rot('Z', -90).mv(*HINGE))   # pino: facetas a 9°+ da barra e da ripa
    gate.add(m.box(.010, .004, .006, 0, m.IRON).mv(HINGE[0] - .004, HINGE[1], HOOK[2] - .0005))   # gancho: mais fino e mais baixo que a barra
    put(gate, "mag_gate", "Trigger")
    box2 = m.Geo().add(drip((-XW, HINGE[1], HINGE[2] - .006), (0, 0, -1), (-1, 0, 0), .007, .016, RUST))   # o pino mancha a ripa
    box2.add(tint(m.box(.004, .014, .010, 0, m.IRON).mv(-XW - .002, HINGE[1], HOOK[2] - .004),
                  lambda p, col: RUST if p.x < -XW - .0035 else col))                           # olhal onde o gancho prende
    put(box2, "mag_box")

    # reservas e seguidor (prato de latão + mola) para 0..3 reservas
    for n in range(1, 4):
        put(round_mesh().mv(z=-(n - 1) * STEP), f"mag_round_{n}")
    yc = (WIN[0] + .01 + Y1 - .01) / 2
    for n in range(4):
        z_top = TOP - (n - 1) * STEP - .009
        plate = m.box(.044, Y1 - WIN[0] - .03, .005, 0, m.BRASS).mv(0, yc, z_top - .0025)
        f = tint(plate, lambda p, col, zt=z_top: RUST if (p.z > zt - .001 and p.y > yc + .08) else (m.DBRONZE if p.z < zt - .004 else col))
        f.add(helix(FLOOR + .0032, z_top - .005 - .0032, 2.5, yc, .015, .045, .0032, SPRING_COLS, ppt=6))
        put(f, f"mag_follower_{n}")

    # corda de armar: sai do cubo do carretel, passa pelo olhal da trava (Gun) e termina no punho em T (MagRelease)
    hub = (-.023, REEL[1], REEL[2])

    def line(a, b, r=.0042):
        d = np.asarray(b, float) - np.asarray(a, float)
        return m.lathe([(0, r, m.ROPE1), (float(np.linalg.norm(d)), r)], 4, cap=False).aim(d).mv(*a)
    put(line(hub, PIVOT), "mag_pull", tilt=False)
    pull = m.Geo().add(line(PIVOT, TOGGLE))
    knob = m.lathe([(-.031, .0075, m.BRASS), (-.024, .0075, RUST), (-.019, .0095, m.WOOD_L), (.019, .0095, m.BRASS),
                    (.024, .0075, m.BRASS), (.031, .0075)], 5, cap=True)
    pull.add(knob.rot('Z', -90).mv(*TOGGLE))
    put(pull, "mag_pull", "MagRelease", tilt=False)

    # l_IK já existe na Sniper: a mesma reserva assentada na palma em coordenadas de bind, para viajar na mão
    # durante as recargas enquanto o Bolt continua na boca.
    ref = json.load(open(os.path.join(m.ROOT, "blender", "ref", w.base + ".json")))
    bp = np.array(ref["bindposes"][ref["bones"].index("l_IK")]).reshape(4, 4)
    ctx = c.Ctx(w.id, w.base, "arqarpao", w.title, w.bones[:5], gun_bindpose=ref["bindposes"][ref["bones"].index("Gun")])
    e = ctx.env()
    e.lhand(e.hand(PALM_T, FINGERS_T, NORMAL_T))
    to_bind = np.diag([1., -1., 1., 1.]) @ inv(e.P.world("l_IK") @ bp) @ ctx.PH
    put(round_mesh().rot('Y', TILT, (0, 0, ZB)).xf(Matrix(to_bind)), "mag_in_hand", "l_IK", tilt=False)


def split_closed_barrel(path):
    """Depois do export: tira da parte 'weapon_arpao' os triângulos do cano a partir de CUT (iguais, byte a byte) e
    grava-os na parte 'weapon_arpao_cano' (o cano fechado do arpão comum; escondido com a melhoria)."""
    import json
    m = _w()
    with open(path, encoding="utf-8") as fh:
        d = json.load(fh)
    base = d["parts"][0]
    assert base["name"] == "weapon_arpao", base["name"]
    lat = m.lathe(BARREL_PROF, 10, cz=ZB)
    k0 = [p[0] for p in BARREL_PROF].index(CUT)
    f32 = lambda x: float(np.float32(x))
    key = lambda x, y, z: (round(f32(x), 5), round(-f32(y), 5), round(f32(z), 5))
    faces = lat.f[1 + 10 * k0:]                     # faixas a partir de CUT + tampa da alma (loft: tampa, faixas, tampa)
    owner = {}
    for fi, fc in enumerate(faces):
        for i in fc:
            owner.setdefault(key(*lat.v[i]), set()).add(fi)
    V, t = base["v"], base["t"]
    vk = lambda i: (round(V[3 * i], 5), round(V[3 * i + 1], 5), round(V[3 * i + 2], 5))
    take = []
    for k in range(len(t) // 3):
        ks = [vk(t[3 * k + j]) for j in range(3)]
        take.append(all(x in owner for x in ks) and bool(set.intersection(*(owner[x] for x in ks))))
    expected = 20 * (len(BARREL_PROF) - 1 - k0) + (10 - 2)
    assert sum(take) == expected, (sum(take), expected)

    def subset(flags, name):
        out = {"name": name, "material": base["material"], "collider": base["collider"], "v": [], "n": [], "uv": [], "t": [], "bw": []}
        remap = {}
        for k, keep in enumerate(flags):
            if not keep:
                continue
            for j in range(3):
                i = t[3 * k + j]
                if i not in remap:
                    remap[i] = len(remap)
                    out["v"] += V[3 * i:3 * i + 3]; out["n"] += base["n"][3 * i:3 * i + 3]
                    out["uv"] += base["uv"][2 * i:2 * i + 2]; out["bw"] += base["bw"][8 * i:8 * i + 8]
                out["t"].append(remap[i])
        return out
    d["parts"][0:1] = [subset([not x for x in take], "weapon_arpao"), subset(take, "weapon_arpao_cano")]
    with open(path, "w", encoding="utf-8") as fh:
        json.dump(d, fh, separators=(",", ":"))
    print(f"[arpao] cano fechado separado: {sum(take)} tris em weapon_arpao_cano, {len(take) - sum(take)} ficam em weapon_arpao")


# ------------------------------------------------------------------ rig: osso novo do ferrolho
def add_ferrolho_bone(c):
    """Acrescenta 'Ferrolho' (filho de Gun, local identidade) ao rig em memória, para assar e renderizar os clipes.
    No jogo o C# cria o mesmo transform. Os clipes antigos não ganham chave dele."""
    rig = c.rig
    if "Ferrolho" in rig.first:
        return
    i = rig.first["Gun"]
    rig.tr.insert(i + 1, {"name": "Ferrolho", "parent": "Gun", "lp": [0.0, 0.0, 0.0], "lr": [0.0, 0.0, 0.0, 1.0], "ls": [1.0, 1.0, 1.0]})
    rig.n = len(rig.tr)
    rig.parent = [-1] * rig.n
    stack = []
    for k, tr in enumerate(rig.tr):
        p = tr.get("parent") or ""
        while stack and rig.tr[stack[-1]]["name"] != p:
            stack.pop()
        rig.parent[k] = stack[-1] if stack else -1
        stack.append(k)
    rig.first, rig.count = {}, {}
    for k, tr in enumerate(rig.tr):
        rig.first.setdefault(tr["name"], k)
        rig.count[tr["name"]] = rig.count.get(tr["name"], 0) + 1
    c.B = rig.clip_pose("Idle", 0.0)
    c.bones.insert(c.bones.index("Trigger") + 1, "Ferrolho")
    for cl in c.clips.values():                        # clipes da base: sem chave do osso novo (ficam byte a byte iguais)
        cl["skip"] = dict(cl.get("skip", {}), Ferrolho=("lp", "lr"))


# ------------------------------------------------------------------ clipes
def clips(c, idle, pivot):
    from anims_v2_clips import gun_xf, seq, track

    add_ferrolho_bone(c)

    def sound(t, name, vol):
        return {"t": t, "name": "arpao_" + name, "vol": vol}

    def event(t, name):
        return {"t": t, "name": name}

    rest = lambda e: e.idle_hand()
    gate_axis = HINGE_T - np.asarray(TRIGGER_PIV)     # passa pelo pivô do gatilho: o gatilho só gira no lugar

    def facing_top(d, lean=0.0, normal=WINDOW_N):
        """Vetor 'topo' (coords da câmera) que, com o cano em d, vira 'normal' (gun) o máximo para a câmera.
        lean > 0 tomba o topo ainda mais para a câmera."""
        from animlib import R as _R
        y = np.asarray(d, float); y /= np.linalg.norm(y)
        z0 = np.array([0, 1., 0]) - y * y[1]; z0 /= np.linalg.norm(z0)
        best = None
        for deg in range(-80, 81, 2):
            z = _R(y, deg)[:3, :3] @ z0
            x = -np.cross(y, z)                              # mesmo sinal que cam_pose (det(PH) < 0)
            n = normal[0] * x + normal[2] * z
            if best is None or -n[2] > best[0]:
                best = (-n[2], deg)
        return _R(y, best[1] + lean)[:3, :3] @ z0

    def crank(e, turns, snap=0.0):
        """Carretel girado 'turns' voltas pela manivela (osso Mag) e a mão esquerda NO punho dela, em qualquer ângulo
        (mesma pegada do Reload da base). 'snap' = graus do estalo da trava (MagRelease, com o punho em T)."""
        e.part("MagRelease", Rpiv("x", snap, PIVOT))
        R = Rpiv("x", 360 * turns, REEL)
        e.part("Mag", R)
        return e.hand(pt(R, CRANK) + [-.010, 0, 0], (.2, .5, -1), (1, 0, .1))

    def crank_turns(t, c0, c1, n):
        """n voltas inteiras de c0 a c1: arranca e freia num quadro, o resto em velocidade constante."""
        q = 1 / 30
        return n * float(K(t, [(c0, 0), (c0 + q, .5 * q / (c1 - c0 - q), "i"), (c1 - q, 1 - .5 * q / (c1 - c0 - q), "l"), (c1, 1, "o")]))

    def ferro(e, slide, lock):
        M = ferrolho_mat(float(slide), float(lock))
        e.part("Ferrolho", M)
        return M

    def on_knob(e, M):
        """Mão esquerda na bola do ferrolho: palma por trás e por baixo, dedos fechando por cima."""
        return e.hand(pt(M, KNOB) + vec(M, KNOB_PALM), vec(M, KNOB_FING), vec(M, KNOB_NORM))

    def harpoon(e, t, feed, chamber, push):
        """Curva do Bolt nos clipes com ferrolho: some até 'feed', aparece no assento (girado como as reservas), a mola
        o sobe até a culatra em 'chamber'; de push[0] a push[1] a face da haste o empurra até a boca (gira 45° -> 0)."""
        if t < feed - 1e-6:
            e.hide("Bolt")
            return
        if t < chamber:
            rise = float(K(t, [(feed, 0), (chamber, 1, "o")]))
            e.part("Bolt", bolt_mat(SEAT_T + (CHAMBER - SEAT_T) * rise, TILT))
            return
        s = float(K(t, [(push[0], 1), (push[1], 0, "i")]))
        e.part("Bolt", bolt_mat(CHAMBER * s, TILT * s))

    # ------------------------------------------------------------ Fire: tiro -> destrava e puxa o ferrolho (clique)
    # -> a mola sobe o próximo arpão para a culatra aberta -> empurra e trava (clique) -> puxa a corda (arma).
    D_FIRE = (-.86, .24, .44)
    draw_pose = c.cam_pose((.07, -.17, .26), D_FIRE, facing_top(D_FIRE, -6), TOGGLE)
    # pose do ferrolho: cano atravessado na tela, o topo e o lado de cima-esquerdo (tampa/janela) para a câmera; a mão
    # no punho fica à direita e abaixo do cano e não tapa a culatra
    D_BOLT, A_BOLT, CAM_BOLT = (-.93, .12, .35), 128.0, (-.07, .02, .32)
    N_BOLT = np.array([math.cos(math.radians(A_BOLT)), 0, math.sin(math.radians(A_BOLT))])
    bolt_pose = c.cam_pose(CAM_BOLT, D_BOLT, facing_top(D_BOLT, 0, normal=N_BOLT), (0, (WIN[0] + WIN[1]) / 2, ZB))
    f = lambda n: round(n / 30, 4)            # tempos na grade de 30 qps: o Bolt (curva) e a reserva (C#) trocam no mesmo quadro
    F_LOCK = [(f(7), 0), (f(9), 1, "o"), (f(22), 1), (f(24), 0, "i")]          # destrava .23-.30, trava .73-.80 (clique)
    F_SLIDE = [(f(9), 0), (f(13), 1, "i"), (f(18), 1), (f(22), 0, "i")]        # recua .30-.43 (clique), empurra .60-.73
    F_FEED, F_CHAMBER, F_PUSH = f(13), f(16), (f(18), f(22))
    F_PULL0, F_ARMED = f(28), f(33)          # corda (som) e estalo da trava
    F_CRANK = (f(27), F_ARMED)               # a mão gira a manivela uma volta inteira: 0,90 -> 1,10

    def fire(t):
        recoil = K(t, [(0, [0] * 6), (.067, [.004, -.070, .014, 10, -2, -5], "o"),
                       (.20, [0, -.030, .008, 6, 0, -9]), (f(13), [0, -.020, .006, 5, 0, -11]), (f(14), [0, -.028, .007, 6, 0, -12], "o"),
                       (f(18), [0, -.018, .008, 5, 0, -12]), (f(22), [0, -.012, .010, 4, 0, -11]), (f(24), [0, -.004, .010, 3, 0, -10], "o"),
                       (F_PULL0, [0, -.014, .010, 5, -1, -13]), (F_ARMED, [0, -.026, .012, 7, -2, -16]), (F_ARMED + .033, [0, -.020, .010, 6, -2, -14], "o"),
                       (1.25, [0, -.008, .004, 3, 0, -7]), (1.45, [0] * 6)])
        hold = seq(t, [(0, idle), (.06, idle), (.26, bolt_pose), (f(23), bolt_pose), (f(27), draw_pose), (1.18, draw_pose), (1.45, idle)])
        e = c.env(hold @ gun_xf(recoil, pivot))
        M = ferro(e, K(t, F_SLIDE), K(t, F_LOCK))
        snap = -12 * float(K(t, [(F_ARMED - .033, 0), (F_ARMED, 1, "i"), (F_ARMED + .1, 0, "o")]))
        handle = crank(e, crank_turns(t, *F_CRANK, 1), snap)
        knob = on_knob(e, M)
        e.lhand(track(t, [(0, rest), (.08, rest), (f(7), lambda e: knob), (f(24), lambda e: knob), (F_CRANK[0], lambda e: handle),
                          (F_CRANK[1], lambda e: handle), (1.45, rest)], e))
        e.fingers(float(K(t, [(0, 1), (.13, .30), (f(7), 1.10), (f(24), 1.10), (f(26), .35), (F_CRANK[0], 1.12), (F_CRANK[1], 1.12),
                              (F_ARMED + .10, .40), (1.45, 1)])))
        harpoon(e, t, F_FEED, F_CHAMBER, F_PUSH)
        return e.P

    profile = {"label": "Perfil alto • lado da janela", "eye": (-1.5, -.07, 1.0), "tgt": (0, .26, -.036), "gun": True, "ortho": .74}
    views = [profile, c.views[1]]
    c.clip("Fire", 1.45, fire, views=views, per_row=4,
           shots=[0, f(7), f(9), F_FEED, f(15), F_CHAMBER, F_PUSH[0], f(20), F_PUSH[1], f(24), F_CRANK[0], f(29), f(31), F_ARMED, 1.25, 1.45],
           sounds=[sound(0, "tiro2", 1), sound(round(F_FEED - ABRE_PICO, 4), "ferrolho_abre", .9), sound(F_CHAMBER, "recarga_a", .40),
                   sound(round(f(24) - FECHA_PICO, 4), "ferrolho_fecha", .9), sound(F_PULL0, "corda", .62), sound(f(30), "manivela", .38), sound(F_ARMED, "recarga_b", .85)],
           events=[event(F_FEED, "feed"), event(F_CHAMBER, "chamber"), event(F_ARMED, "armed")],
           desc="Destrava e puxa o ferrolho (clique), a mola sobe o arpão para a culatra aberta, empurra e trava (clique), gira a manivela.")

    # ------------------------------------------------------------ recargas
    # A arma vira a janela lateral do carregador para a câmera. Na vazia: abre o ferrolho, abre o trinco, o primeiro
    # arpão entra no carregador e a mola já o sobe para a culatra aberta; mais três enchem o carregador; fecha o trinco,
    # empurra e trava o ferrolho (leva o arpão à boca) e puxa a corda. Na parcial o ferrolho fica fechado.
    # Longe da cara (ajuste do dono): caixa ~0,6 m à frente e abaixo do olho, cano atravessado (pouco para dentro da tela),
    # como o Reload do arpão comum; a janela lateral continua virada para a câmera.
    # (antes: caixa a 0,38 m, centro da tela, cano (−0,84, 0,30, 0,45) — a arma vinha para a cara, 30 cm do olho)
    D_LOAD, CAM_LOAD = (-.88, .32, .22), (-.08, -.10, .52)
    presentation = c.cam_pose(CAM_LOAD, D_LOAD, facing_top(D_LOAD, -4), tilt_pt((0, .48, TOP)))
    grip = c.grip_off(PALM_T, FINGERS_T, NORMAL_T)
    pocket = T(-.24, -.20, -.25) @ Rpiv("z", 12, PALM_T)
    above = T(tilt_dir((-.11, -.03, .004))) @ Rpiv("z", 7, PALM_T)      # 11 cm para fora da janela lateral

    # tempos da recarga vazia (o ferrolho abre no começo e fecha no fim)
    R_OPEN = dict(knob=.22, lock=(.24, .30), slide=(.30, .42), gate=.60, opened=.74)
    R_CLOSE = dict(close=3.40, knob=3.56, slide=(3.58, 3.70), lock=(3.70, 3.76), pull0=3.92, armed=4.06)

    def reload(empty):
        if empty:
            length, opened, close, armed, pull0 = 4.70, R_OPEN["opened"], R_CLOSE["close"], R_CLOSE["armed"], R_CLOSE["pull0"]
            inserts = [(.86, 1.34), (1.56, 2.02), (2.14, 2.60), (2.72, 3.18)]
            (l0, l1), (s0, s1) = R_OPEN["lock"], R_OPEN["slide"]
            (s2, s3), (l2, l3) = R_CLOSE["slide"], R_CLOSE["lock"]
            lock = [(l0, 0), (l1, 1, "o"), (l2, 1), (l3, 0, "i")]
            slide = [(s0, 0), (s1, 1, "i"), (s2, 1), (s3, 0, "i")]
            feed, chamber = f(42), f(45)
        else:
            length, opened, close, armed = 3.20, .32, 2.40, 2.87
            pull0 = close + .10
            inserts = [(.50, .93), (1.10, 1.53), (1.70, 2.13)]
            lock, slide = [(0, 0)], [(0, 0)]
        beats = [event(opened - .02, "open")]
        sounds = [sound(opened - .02, "recarga_a", .58)]
        if empty:
            sounds += [sound(round(s1 - ABRE_PICO, 4), "ferrolho_abre", .85), sound(round(l3 - FECHA_PICO, 4), "ferrolho_fecha", .9)]
        for i, (take, seat) in enumerate(inserts):
            beats += [event(take, "take"), event(seat, "mag_add")]
            sounds.append(sound(seat, "recarga_a", round(.56 + .07 * min(i, 2), 2)))
            if empty and i == 0:
                beats += [event(feed, "feed"), event(chamber, "chamber")]
                sounds.append(sound(chamber, "recarga_a", .40))
        beats += [event(close, "close"), event(armed, "armed")]
        sounds += [sound(close, "recarga_b", .66), sound(pull0, "corda", .65), sound(round(pull0 + .08, 2), "manivela", .4),
                   sound(armed, "recarga_b", .85)]
        beats.sort(key=lambda b: b["t"])
        sounds.sort(key=lambda s: s["t"])

        def pose(t):
            e = c.env(seq(t, [(0, idle), (.42, presentation), (close, presentation),
                              (armed, blend(presentation, idle, .52)), (length, idle)]))
            M = ferro(e, K(t, slide), K(t, lock))
            opening = float(K(t, [(opened - .14, 0), (opened, 1), (close - .12, 1), (close, 0)]))
            latch = Rpiv(gate_axis, 78 * opening, HINGE_T)
            e.part("Trigger", latch)
            c0 = (l3 + .12) if empty else (close + .08)            # a mão chega na manivela e gira até o estalo (armed)
            snap = -12 * float(K(t, [(armed - .033, 0), (armed, 1, "i"), (armed + .1, 0, "o")]))
            handle = crank(e, crank_turns(t, c0, armed, 1 if empty else 2), snap)
            knob = on_knob(e, M)
            control = lambda e: handle
            on_k = lambda e: knob
            gate = lambda e: e.hand(pt(latch, tilt_pt((HOOK[0], HOOK[1], HOOK[2] + .040))) + tilt_dir((-.012, -.004, 0)),
                                    tilt_dir((.1, .95, -.3)), tilt_dir((1, 0, .2)))
            if empty:
                key = [(0, rest), (R_OPEN["knob"], on_k), (s1 + .02, on_k), (opened - .14, gate), (opened, gate)]
                fingers = [(0, 1), (.12, .30), (R_OPEN["knob"], 1.10), (s1 + .02, 1.10), (s1 + .10, .32), (opened - .14, 1.05)]
            else:
                key = [(0, rest), (opened - .15, gate), (opened, gate)]
                fingers = [(0, 1), (.13, .32), (.25, 1.05)]

            def carried(offset):
                return lambda e: e.gf(offset) @ grip
            for i, (take, seat) in enumerate(inserts):
                key += [(take, carried(pocket)), (seat - .17, carried(above)), (seat, carried(T()), "o"), (seat + .045, carried(T()))]
                fingers += [(take - .07, .32), (take, 1.15), (seat, 1.15), (seat + .07, .35)]
            key += [(close - .12, gate), (close, gate)]
            fingers += [(close, 1.06)]
            if empty:
                key += [(R_CLOSE["knob"], on_k), (l3 + .02, on_k)]
                fingers += [(close + .06, .35), (R_CLOSE["knob"], 1.10), (l3 + .02, 1.10), (l3 + .08, .35)]
            key += [(c0, control), (armed, control), (length, rest)]
            fingers += [(c0, 1.10), (armed, 1.12), (armed + .15, .32), (length, 1)]
            e.lhand(track(t, key, e))
            e.fingers(float(K(t, fingers)))
            if empty:
                harpoon(e, t, feed, chamber, (s2, s3))
            return e.P

        name = "ReloadLastMag" if empty else "ReloadMag"
        shots = [0, .30, .42, .74, 1.10, 1.34, 1.40, 1.50, 2.02, 2.60, 3.18, 3.40, 3.64, 3.76, 4.06, 4.70] if empty else [
            0, .30, .72, .93, 1.35, 1.53, 1.94, 2.13, 2.4, 2.8, 2.87, 3.2]
        c.clip(name, length, pose, events=beats, sounds=sounds, shots=shots, views=views, per_row=4,
               desc=("Abre o ferrolho e o trinco; o 1º arpão entra e a mola o sobe para a culatra; mais três no carregador; "
                     "fecha o trinco, empurra e trava o ferrolho, gira a manivela." if empty else
                     "A boca fica carregada (ferrolho fechado) enquanto a mão completa as reservas pela janela lateral."))
    reload(True)
    reload(False)

    # ------------------------------------------------------------ inspeção
    # longe da cara também (antes: caixa a 0,34–0,36 m, 27 cm do olho no ponto mais perto)
    D_EX, D_TL = (-.92, .22, .18), (-.90, .16, .26)
    CAM_EX, CAM_TL = (-.07, -.09, .49), (-.05, -.07, .47)
    exhibit = c.cam_pose(CAM_EX, D_EX, facing_top(D_EX, -4), tilt_pt((0, .48, -.08)))
    tilt = c.cam_pose(CAM_TL, D_TL, facing_top(D_TL, 14), tilt_pt((0, .48, -.08)))

    def inspect(t):
        e = c.env(seq(t, [(0, idle), (.62, exhibit), (1.2, exhibit), (1.75, tilt), (2.15, tilt), (2.8, idle)]))
        ferro(e, 0, 0)
        # a palma apoia o fuste por baixo, pelo lado DIREITO, para não tapar a janela
        cradle = lambda e: e.hand((.022, .105, -.072), (.20, .55, .81), (-.80, 0, .60))
        e.lhand(track(t, [(0, rest), (.60, cradle), (2.18, cradle), (2.8, rest)], e))
        e.fingers(float(K(t, [(0, 1), (.22, .62), (.60, .9), (2.18, .9), (2.8, 1)])))
        return e.P

    c.clip("InspectMag", 2.8, inspect, events=[], skip={"Bolt": ("ls",)}, sounds=[sound(.58, "corda", .18)],
           shots=[0, .32, .62, 1.2, 1.50, 1.75, 2.15, 2.8], views=views, per_row=4,
           desc="A mão sustenta o fuste e vira a janela para mostrar as reservas e a mola.")
    c.preview += ["ReloadLastMag", "ReloadMag", "InspectMag"]


def visible_groups(events=(), t=0, reserve=3):
    """Simula apenas a visibilidade que o C# controla; a deformação vem dos ossos."""
    carrying = feeding = False
    for beat in events:
        if beat["t"] > t + .00001:
            break
        name = beat["name"]
        if name == "take":
            carrying = True
        elif name == "mag_add":
            reserve = min(3, reserve + 1)
            carrying = False
        elif name == "feed":
            feeding = True
        elif name == "chamber":
            carrying = False
            if feeding:
                reserve -= 1
                feeding = False
    groups = {"mag_cano", "mag_ferrolho", "mag_box", "mag_gate", "mag_pull", f"mag_follower_{reserve}"}
    groups.update(f"mag_round_{i}" for i in range(2 if feeding else 1, reserve + 1))
    if carrying:
        groups.add("mag_in_hand")
    return groups


def export_workshop_prop(weapon):
    import os
    import htflib
    m = _w()

    groups = {"mag_box", "mag_gate", "mag_follower_3", "mag_round_1", "mag_round_2", "mag_round_3"}
    prop = m.Weapon("carregador_arpao", weapon.base, ["Gun"], m.M_SNIPER, "Carregador da Oficina")
    body = m.Geo()
    for (_, _, group), geo in weapon.items.items():
        if group in groups:
            body.add(geo)
    body.rot('Y', -TILT, (0, 0, ZB))      # na bancada o caixote fica em pé
    # Sem o cano, as cintas que passam por cima dele ficariam no ar: corta tudo acima do topo das ripas.
    keep = [i for i, f in enumerate(body.f) if max(body.v[j].z for j in f) <= ZT + .004]   # o trinco (topo a ZT+3 mm) fica inteiro
    used = sorted({j for i in keep for j in body.f[i]})
    remap = {j: k for k, j in enumerate(used)}
    body = m.Geo([body.v[j] for j in used], [tuple(remap[j] for j in body.f[i]) for i in keep], [body.c[i] for i in keep])
    low = min(p.z for p in body.v)
    prop.put(body.mv(y=-(Y0 + YH) / 2, z=-low), "Gun")
    objs = m.build_objects(prop)
    objs[0].name = "carregador_arpao"
    htflib.export_model(os.path.join(m.OUT_MODELS, "prop_carregador_arpao.htfm"), objects=objs)
