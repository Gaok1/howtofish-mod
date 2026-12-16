"""Kar 98 da Coruja (Geleira), v4:  as proporcoes e as pecas que identificam a arma, para o lugar da Besta Baleeira.
Uso: python kar98.py [pasta de saida]   (modulo bpy)
So reaproveita da Sniperrifle do jogo os ossos (Gun, Bolt, Mag, MagRelease, Trigger) e onde as maos encostam:
direita no punho (y -0.215, z -0.085), esquerda no fuste (y 0.14, z -0.05). +Y cano, +Z cima, +X direita.
Grupo "scope": a luneta antiga, parte separada (aparece com a mira instalada).
"""
import sys, os, math, random
sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.dirname(HERE)]
import weapons_v2 as V
from weapons_v2 import loft, lathe, sweep, slab, box, ball, disc, Geo

W1, W2, W3, W4, W5 = '#8a5030', '#6e4426', '#5a3218', '#4a2c1a', '#301c10'   # nogueira: claro -> escuro
BLK, BLK2, BLU, STL, POL = '#14181c', '#1e262c', '#343e46', '#6c7c88', '#c4d4dc'
BR, BR_L, BR_D = '#c8923a', '#ffe08a', '#7a5428'
BONE, BONE_D = '#f4e2c8', '#c4b49c'
LEA, LEA_D, THR = '#7a5428', '#4a2c1a', '#e6d2a8'
FUR, FUR2, FUR3 = '#eefcff', '#c4d4dc', '#a9bcc8'
COP, RED, GLASS = '#b0603c', '#b03c34', '#5fb8e0'
ZB, ZS = 0.013, 0.076   # eixo do cano e da luneta
N = 12


def sec(y, top, bot, w, e=2.6, xo=0.0):
    """Secao de 12 lados (superelipse): e=2 redonda, maior = mais quadrada."""
    c, h = (top + bot) / 2, (top - bot) / 2
    out = []
    for i in range(N):
        a = math.tau * (i + .5) / N
        ca, sa = math.cos(a), math.sin(a)
        out.append((xo + w * math.copysign(abs(ca) ** (2 / e), ca), y, c + h * math.copysign(abs(sa) ** (2 / e), sa)))
    return out


def smooth(keys, n):
    """Interpola as secoes com curva suave (Catmull-Rom)."""
    out = []
    for i in range(len(keys) - 1):
        p = [keys[max(0, i - 1)], keys[i], keys[i + 1], keys[min(len(keys) - 1, i + 2)]]
        for s in range(n):
            t = s / n
            out.append(tuple(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3) for a, b, c, d in zip(*p)))
    return out + [tuple(keys[-1])]


# proporcoes da arma de verdade (1,11 m): pente reto que desce, meio punho de pistola, madeira quase ate a boca do cano
KEYS = [(-0.452, -0.024, -0.156, 0.0205), (-0.400, -0.021, -0.146, 0.0226), (-0.345, -0.017, -0.124, 0.0228), (-0.308, -0.015, -0.105, 0.0212), (-0.278, -0.025, -0.095, 0.0192),
        (-0.246, -0.025, -0.099, 0.0186), (-0.214, -0.017, -0.083, 0.0188), (-0.182, -0.006, -0.063, 0.0202), (-0.150, 0.003, -0.051, 0.0224), (-0.060, 0.005, -0.048, 0.0230),
        (0.040, 0.005, -0.048, 0.0230), (0.130, 0.006, -0.045, 0.0222), (0.300, 0.007, -0.036, 0.0202), (0.470, 0.008, -0.027, 0.0184), (0.606, 0.009, -0.021, 0.0170)]
BODY = smooth(KEYS, 3)


def at(y):
    for a, b in zip(BODY, BODY[1:]):
        if a[0] <= y <= b[0]:
            t = (y - a[0]) / (b[0] - a[0])
            return [a[i] + (b[i] - a[i]) * t for i in (1, 2, 3)]
    return BODY[0][1:] if y < 0 else BODY[-1][1:]


def wood(k, j):
    """Nogueira oleada e gasta: quina de cima clara, barriga escura, veios compridos."""
    if k < 0: return W4
    if j in (7, 8, 9, 10): return W5 if j in (8, 9) else W4
    if j in (2, 3): return W1
    return W3 if (k // 7 + j) % 3 == 0 else W2


def band(y0, y1, grow, col, top=None, e=2.6):
    rows = []
    for y, g in ((y0, grow * .3), (y0 + .0018, grow), (y1 - .0018, grow), (y1, grow * .3)):
        t, b, w = at(y)
        rows.append(sec(y, (t if top is None else top) + g, b - g, w + g, e))
    return loft(rows, col)


def tube(y0, y1, ro, ri, col, segs=12, cz=0.0):
    """Anel oco (protetor da massa de mira)."""
    prof = [(y0, ri), (y0, ro), (y1, ro), (y1, ri), (y0, ri)]
    rows = [[(r * math.cos(math.tau * (j + .5) / segs), y, cz + r * math.sin(math.tau * (j + .5) / segs)) for j in range(segs)] for y, r in prof]
    return loft(rows, lambda k, j: BLK if k == 3 else col, cap=False)


def cartridge(L=.056, r=.0060, segs=6):
    return lathe([(0, r, BR_D), (.0025, r, BR_D), (.0035, r * .82, BR), (.0060, r, BR_L), (L * .62, r * .95, BR), (L * .70, r * .66, BR), (L * .74, r * .66, COP), (L * .88, r * .46, COP), (L, 0)], segs)


SNOW, SNOW2, SNOW3, BAR, AMB, AMB2 = '#eefcff', '#c4d4dc', '#a9bcc8', '#553818', '#ffd35a', '#e8902a'
ICE1, ICE2, ICE3 = '#bff0ff', '#8fdcf5', '#5fb8e0'


def owl_face(s, t=.0026):
    """Cara da coruja-das-neves: disco branco, olhos ambar, bico escuro. Plano YZ, 1 unidade = s."""
    k = 1 / s
    g = slab([(-.40, .52), (-.22, .50), (0, .56), (.22, .50), (.40, .52), (.50, .18), (.46, -.16), (.26, -.44), (0, -.56), (-.26, -.44), (-.46, -.16), (-.50, .18)], t * k, t * k * .25, SNOW3)
    for e in (-1, 1):
        g.add(slab([(e * .03, .34), (e * .22, .42), (e * .41, .28), (e * .42, -.02), (e * .28, -.28), (e * .06, -.40)], (t + .0010) * k, 0, SNOW))
        g.add(disc(.150, (t + .0018) * k, BLK, 10).mv(0, e * .215, .07))
        g.add(disc(.118, (t + .0026) * k, AMB, 10).mv(0, e * .215, .07))
        g.add(disc(.056, (t + .0034) * k, BLK, 8).mv(0, e * .215, .07))
        g.add(slab([(e * .06, .20), (e * .10, .28), (e * .40, .34), (e * .38, .25)], (t + .0032) * k, 0, SNOW3))          # sobrancelha: cara de brava
    g.add(slab([(-.065, .02), (.065, .02), (.030, -.20), (0, -.27), (-.030, -.20)], (t + .0036) * k, 0, BLK2))
    for y, z in ((-.12, .43), (.12, .43), (0, .36)):
        g.add(slab([(y - .035, z), (y, z + .05), (y + .035, z), (y, z - .05)], (t + .0012) * k, 0, BAR))
    return g.sc(s, s, s)


def quill(L, w, t, bars=3, col=SNOW, tip=SNOW2):
    """Pena deitada no plano YZ, ponta para +Y, com a haste e as faixas escuras da coruja-das-neves."""
    g = slab([(0, -.10 * w), (.10 * L, -.42 * w), (.45 * L, -.52 * w), (.80 * L, -.36 * w), (L, 0), (.82 * L, .30 * w), (.45 * L, .44 * w), (.10 * L, .36 * w), (0, .10 * w)], t, 0, col)
    for i in range(bars):
        y = L * (.34 + .20 * i)
        g.add(slab([(y, -.42 * w), (y + .065 * L, -.40 * w), (y + .085 * L, .33 * w), (y + .020 * L, .35 * w)], t * 1.35, 0, BAR))
    g.add(slab([(-.10 * L, -.035 * w), (.92 * L, -.015 * w), (.92 * L, .015 * w), (-.10 * L, .035 * w)], t * 1.8, 0, tip))
    return g


def flying_owl():
    """Coruja de asas abertas (embutida na madeira, dos dois lados). Centro na origem, envergadura ~0,15."""
    g = Geo()
    for e in (-1, 1):
        for i in range(6):                                                  # primarias em leque
            q = quill(.058 - .0052 * abs(i - 1.2), .0125, .0020, 1, SNOW if i % 2 else SNOW2)
            q.rot('X', 24 - i * 14).mv(0, .0140 + .0035 * (5 - i) * .6, .0060 - i * .0016)
            g.add(q if e > 0 else q.sc(sy=-1.0))
        arm = slab([(.006, .0020), (.020, .0120), (.040, .0150), (.052, .0110), (.040, .0070), (.022, .0020), (.010, -.0060)], .0032, .0006, SNOW3)
        g.add(arm if e > 0 else arm.sc(sy=-1.0))
    for i in (-1, 0, 1):
        g.add(quill(.0200, .0090, .0022, 1, SNOW2).rot('X', -90 + i * 20).mv(0, i * .0030, -.0090))
    g.add(slab([(-.0085, .0080), (.0085, .0080), (.0090, -.0030), (.0050, -.0130), (-.0050, -.0130), (-.0090, -.0030)], .0034, .0008, SNOW))
    for y, z in ((-.004, -.004), (.004, -.004), (0, -.008)):
        g.add(slab([(y - .0016, z), (y, z + .0014), (y + .0016, z), (y, z - .0014)], .0044, 0, BAR))
    return g.add(owl_face(.0215, .0040).mv(0, 0, .0085))


def kar98():
    w = V.Weapon("kar98", "Sniperrifle", V.SNIPER_B, V.M_SNIPER, "Kar 98")
    G = "Gun"
    DK = '#343e46'
    # ================================================================ madeira: peca unica ate a frente + guarda-mao
    w.put(loft([sec(*s) for s in BODY], wood), G)
    hg = smooth([(0.172, 0.0310, 0.004, 0.0150), (0.182, 0.0385, 0.004, 0.0186), (0.300, 0.0365, 0.004, 0.0180), (0.470, 0.0335, 0.004, 0.0168), (0.606, 0.0315, 0.004, 0.0158)], 3)
    w.put(loft([sec(*c, 2.2) for c in hg], lambda k, j: W1 if j in (2, 3) else (W3 if (k // 4 + j) % 3 == 0 else W2)), G)
    for s in (1, -1):                                                       # emenda do guarda-mao e canal dos dedos
        w.put(box(.0012, .4250, .0016, 0, W5).rot('X', -.35).mv(s * .0183, 0.392, .0075), G)
        w.put(slab([(0.070, -0.0135), (0.077, -0.0085), (0.228, -0.0075), (0.235, -0.0120), (0.228, -0.0165), (0.077, -0.0185)], .0024, 0, W5).mv(s * .0218), G)
    # rebaixo da madeira onde a bola do ferrolho encosta
    w.put(lathe([(-.0012, .0185, W5), (.0012, .0185)], 12, sx=.80).rot('Z', -90).mv(.0218, -0.170, -0.0210), G)
    # uso: lascas, marcas na coronha, rachadura com grampos
    for y, z, a, L in ((-0.300, -0.060, -24, .020), (0.330, -0.016, 4, .036), (-0.020, -0.030, -6, .024), (0.262, -0.026, 10, .018)):
        for s in (1, -1):
            w.put(box(.0014, L, .0017, 0, W5).rot('X', a * s).mv(s * (at(y)[2] - .0002), y + (.014 if s < 0 else 0), z), G)
    for i in range(6):
        w.put(box(.0014, .0020, .0140 if i != 5 else .0230, 0, W5).rot('X', 8 if i != 5 else 62).mv(-.0226, -0.424 + (i if i != 5 else 2.1) * .0062, -0.1230), G)
    crack = [(-0.335, -0.094), (-0.318, -0.086), (-0.306, -0.089), (-0.290, -0.078)]
    for a, b in zip(crack, crack[1:]):
        L = math.hypot(b[0] - a[0], b[1] - a[1])
        w.put(box(.0014, L * 1.08, .0018, 0, BLK).rot('X', math.degrees(math.atan2(b[1] - a[1], b[0] - a[0]))).mv(at((a[0] + b[0]) / 2)[2] - .0004, (a[0] + b[0]) / 2, (a[1] + b[1]) / 2), G)
    for y, z in ((-0.326, -0.090), (-0.300, -0.084)):
        w.put(box(.0030, .0042, .0160, .0006, STL).rot('X', 20).mv(at(y)[2] - .0004, y, z), G)
    # soleira de aco em copo, que abraca a ponta da coronha
    cup = []
    for y, g in ((-0.4610, -.0030), (-0.4600, .0014), (-0.4560, .0026), (-0.4400, .0022), (-0.4388, .0002)):
        t, b, hw = at(max(y, -.452))
        cup.append(sec(y, t + g, b - g, hw + g, 2.8))
    w.put(loft(cup, lambda k, j: STL if j in (1, 2, 3, 4) else BLU), G)
    for z in (-0.050, -0.128):
        w.put(disc(.0040, .0026, BLK2, 8).rot('Z', 90).mv(0, -0.4612, z), G)
    # disco de desmontagem do percussor: anel de aco com furo
    for s in (1, -1):
        w.put(disc(.0105, .0030, STL, 12, .0008).mv(s * .0226, -0.372, -0.078), G)
        w.put(disc(.0048, .0038, BLK, 8).mv(s * .0226, -0.372, -0.078), G)
    # ================================================================ braçadeiras: as duas da frente, parafusos, mola e dente da baioneta
    w.put(band(0.478, 0.496, .0022, BLU, top=0.0335), G)
    w.put(band(0.484, 0.490, .0032, STL, top=0.0335), G)
    H1 = [(0.576, .0020), (0.578, .0028), (0.612, .0028), (0.614, .0010)]
    w.put(loft([sec(y, .0318 + g, at(min(y, .606))[1] - g, at(min(y, .606))[2] + g, 2.5) for y, g in H1], lambda k, j: STL if j in (1, 2, 3, 4) else BLU), G)
    w.put(loft([sec(0.556, .0200, -.0060, .0192, 3.4), sec(0.580, .0200, -.0060, .0200, 3.4)], BLU), G)                                # perna do H
    w.put(loft([sec(0.611, .0305, -.0215, .0172), sec(0.620, .0262, -.0180, .0150)], BLU), G)
    for x in (1, -1):
        w.put(disc(.0036, .0030, POL, 8).mv(x * .0206, 0.594, -0.0060), G)
        w.put(box(.0012, .0058, .0010, 0, BLK).mv(x * .0222, 0.594, -0.0060), G)
    w.put(slab([(0.500, -0.0060), (0.500, -0.0015), (0.552, -0.0015), (0.556, -0.0040), (0.552, -0.0060)], .0022, .0005, STL).mv(.0188), G)      # mola da braçadeira
    w.put(slab([(0.606, -0.0210), (0.606, -0.0060), (0.664, -0.0060), (0.668, -0.0100), (0.664, -0.0165), (0.640, -0.0210)], .0110, .0020, BLU), G)
    w.put(lathe([(0.660, .0030, STL), (0.684, .0030, POL), (0.685, .0046, POL), (0.694, .0046, STL), (0.696, .0036)], 8, cz=-0.0115), G)
    # ================================================================ cano
    w.put(lathe([(0.055, .0172, BLU), (0.088, .0160, BLU), (0.094, .0146, BLK2), (0.180, .0138)], 12, cz=ZB), G)
    w.put(lathe([(0.606, .0094, BLU), (0.640, .0092, BLU), (0.706, .0090, STL), (0.710, .0090, POL), (0.7135, .0074, STL), (0.7135, .0046, BLK), (0.680, .0046, BLK)], 12, cz=ZB), G)
    # alca tangente: rampa curva, lamina e cursor com botoes
    ramp = smooth([(0.092, .0295), (0.112, .0385), (0.140, .0400), (0.170, .0345)], 3)
    w.put(slab([(0.092, .0230)] + ramp + [(0.170, .0230)], .0165, .0016, BLU), G)
    w.put(slab([(0.093, .0335), (0.0935, .0375), (0.168, .0440), (0.1695, .0405)], .0108, .0008, STL), G)
    w.put(slab([(0.0915, .0345), (0.0905, .0460), (0.0945, .0460), (0.0965, .0350)], .0150, .0006, BLK2), G)
    w.put(box(.0032, .0050, .0046, 0, STL).mv(0, 0.0926, .0450), G)
    w.put(box(.0180, .0100, .0078, .0016, BLU).mv(0, 0.1240, .0388), G)
    for s in (1, -1):
        w.put(disc(.0038, .0050, STL, 8).mv(s * .0110, 0.1240, .0388), G)
        for i in range(4):
            w.put(box(.0020, .0012, .0012, 0, BLK).mv(s * .0030, 0.1350 + i * .0075, .0424 + i * .00065), G)
    # massa de mira dentro do anel protetor
    w.put(lathe([(0.668, .0118, BLU), (0.670, .0126, BLU), (0.698, .0126, BLU), (0.700, .0112)], 12, cz=ZB), G)
    w.put(box(.0110, .0280, .0070, .0012, BLU).mv(0, 0.684, ZB + .0140), G)
    w.put(slab([(0.679, ZB + .016), (0.6835, ZB + .0300), (0.6855, ZB + .0300), (0.689, ZB + .016)], .0022, 0, POL), G)
    w.put(tube(0.671, 0.697, .0122, .0100, STL, 14, ZB + .0268), G)
    # ================================================================ caixa da culatra (aco redondo, aberta em cima)
    arc = lambda r, a0, a1, n: [(r * math.cos(math.radians(a0 + (a1 - a0) * i / n)), r * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]
    cr = arc(.0182, 158, 368, 9) + arc(.0132, 368, 158, 7)
    w.put(loft([[(x, y, ZB + z) for x, z in cr] for y in (-0.150, 0.004)], lambda k, j: STL if j in (0, 8, 9, 17) else BLU), G)
    w.put(lathe([(-0.004, .0185, STL), (-0.001, .0205, BLU), (0.050, .0205, BLU), (0.056, .0186)], 14, cz=ZB), G)
    w.put(lathe([(0.004, .02085, STL), (0.0065, .02085)], 14, cz=ZB), G)
    for i in range(4):                                                       # numero de serie batido no anel
        w.put(box(.0012, .0030 if i % 2 else .0012, .0046, 0, POL).mv(-.0204, 0.016 + i * .0062, ZB + .0010), G)
    br = arc(.0192, -8, 188, 10) + arc(.0130, 188, -8, 8)
    w.put(loft([[(x, y, ZB + z) for x, z in br] for y in (-0.178, -0.138)], lambda k, j: STL if j in (3, 4, 5, 6) else BLU), G)
    for s in (1, -1):                                                        # guias do clipe de municao
        w.put(slab([(-0.146, ZB + .0160), (-0.146, ZB + .0285), (-0.137, ZB + .0285), (-0.134, ZB + .0160)], .0042, .0008, STL).mv(s * .0098), G)
    w.put(box(.0030, .0360, .0120, .0010, BLU).mv(-.0202, -0.160, ZB + .0030), G)          # retem do ferrolho
    w.put(disc(.0026, .0050, POL, 6).mv(-.0210, -0.147, ZB + .0030), G)
    w.put(slab([(-0.206, -0.0150), (-0.206, -0.0030), (-0.188, ZB - .0020), (-0.172, ZB - .0020), (-0.172, -0.0170)], .0150, .0020, BLU), G)  # rabicho
    # ================================================================ guarda-mato e tampa do carregador, rentes
    w.put(sweep([(0, -0.206, -0.0800), (0, -0.196, -0.0880), (0, -0.180, -0.0925), (0, -0.156, -0.0930), (0, -0.132, -0.0890), (0, -0.116, -0.0780), (0, -0.1095, -0.0640), (0, -0.1080, -0.0480)],
                [.0038] * 8, 6, BLU).sc(sx=2.3), G)
    w.put(sweep([(0, -0.1420, -0.046), (0, -0.1425, -0.058), (0, -0.1385, -0.069), (0, -0.1310, -0.077)], [.0040, .0038, .0034, .0024], 6, STL).sc(sx=1.5), "Trigger")
    w.put(slab([(0.018, -0.0440), (0.018, -0.0515), (0.026, -0.0525), (0.046, -0.0505), (0.050, -0.0440)], .0200, .0020, BLU), G)
    w.put(disc(.0050, .0022, STL, 8).rot('Y', 90).mv(0, 0.036, -0.0522), G)
    # ================================================================ FERROLHO (osso Bolt)
    zb, B = ZB + .0012, "Bolt"
    jewel = [(-0.152 + i * .0118, .0122, POL if i % 2 else STL) for i in range(13)] + [(0.002, .0122)]                      # aco "perolado", em faixas
    w.put(lathe(jewel, 14, cz=zb), B)
    w.put(lathe([(0.002, .0104, STL), (0.006, .0104)], 12, cz=zb), B)
    w.put(box(.0046, .0900, .0030, .0006, POL).rot('Y', 35).mv(-.0070, -0.086, zb + .0105), B)                              # nervura guia
    # extrator de garra, comprido, com a cinta
    w.put(slab([(-0.134, -.0040), (-0.128, -.0054), (-0.020, -.0054), (0.004, -.0044), (0.006, 0), (0.004, .0044), (-0.020, .0054), (-0.128, .0054), (-0.134, .0040)], .0032, .0010, DK).rot('Y', -24).mv(.0118, 0, zb + .0052), B)
    w.put(lathe([(-0.078, .0136, BLU), (-0.0765, .0142, STL), (-0.066, .0142, STL), (-0.0645, .0136)], 14, cz=zb), B)
    for y in (-0.112, -0.099):
        w.put(disc(.0022, .0030, BLK, 6).rot('Y', -90).mv(-.0030, y, zb + .0118), B)                                        # furos de alivio de gas
    # raiz da alavanca, haste torneada que sai e desce rente a madeira, e a bola
    w.put(lathe([(-0.180, .0128, STL), (-0.178, .0140, POL), (-0.154, .0140, POL), (-0.152, .0124)], 14, cz=zb), B)
    w.put(box(.0130, .0190, .0150, .0030, POL).mv(.0150, -0.1660, zb + .0010), B)
    arm = smooth([(.0160, -0.1660, zb + .0010), (.0290, -0.1665, zb - .0004), (.0375, -0.1675, zb - .0085), (.0405, -0.1690, zb - .0235)], 3)
    w.put(sweep(arm, [.0070, .0064, .0058, .0055, .0052, .0050, .0049, .0048, .0048, .0050][:len(arm)], 8, POL), B)
    ballp = [(math.cos(math.pi * i / 8) * -.0132, max(0.0, math.sin(math.pi * i / 8) * .0132)) for i in range(9)]
    w.put(lathe([(y, r, POL if i < 4 else STL) for i, (y, r) in enumerate(ballp)], 12).rot('X', -90).mv(.0410, -0.1694, zb - .0350), B)
    # luva com o escudo de gas, que e bem caracteristico, trava de asa e percussor
    w.put(lathe([(-0.206, .0105, BLU), (-0.202, .0118, BLU), (-0.190, .0122, STL), (-0.1885, .0178, STL), (-0.1840, .0182, POL), (-0.1810, .0150)], 14, cz=zb), B)
    w.put(box(.0105, .0200, .0150, .0020, BLU).mv(0, -0.1980, zb + .0100), B)
    wing = [(-0.0020, 0), (-0.0070, .0060), (-0.0086, .0130), (-0.0060, .0190), (0, .0212), (.0060, .0190), (.0086, .0130), (.0070, .0060), (.0020, 0)]
    w.put(slab(wing, .0040, .0010, STL).rot('Z', 90).mv(0, -0.2000, zb + .0150), B)
    for i in range(3):
        w.put(box(.0130, .0050, .0011, 0, BLK2).mv(0, -0.2000, zb + .0250 + i * .0034), B)
    w.put(lathe([(-0.2330, .0046, POL), (-0.2320, .0066, STL), (-0.2240, .0070, STL), (-0.2230, .0088, BLU), (-0.2060, .0092, BLU), (-0.2050, .0070)], 10, cz=zb), B)
    for i in range(3):
        w.put(lathe([(-0.2205 + i * .0046, .0096, STL), (-0.2185 + i * .0046, .0096)], 10, cz=zb), B)
    # ================================================================ carregador interno (osso Mag): tampa e clipe com 5 cartuchos
    w.put(slab([(-0.1050, -0.0440), (-0.1050, -0.0505), (-0.0960, -0.0545), (0.0060, -0.0540), (0.0160, -0.0505), (0.0160, -0.0440)], .0245, .0030, BLU), "Mag")
    w.put(box(.0130, .0800, .0016, .0005, STL).mv(0, -0.0450, -0.0542), "Mag")
    w.put(box(.0120, .0036, .0330, .0008, STL).mv(0, -0.0850, -0.0270), "Mag")
    for i in range(5):
        w.put(cartridge(.078, .0044, 6).mv(.0018 * (-1 if i % 2 else 1), -0.0830, -0.0405 + i * .0074), "Mag")
    w.put(disc(.0036, .0040, POL, 8).rot('Y', 90).mv(0, -0.1000, -0.0530), "MagRelease")
    # ================================================================ bandoleira na lateral esquerda, do jeito dela
    for s in (1, -1):                                                        # rasgo na coronha por onde a correia passa
        w.put(slab([(-0.3480, -0.0440), (-0.3430, -0.0400), (-0.3380, -0.0440), (-0.3380, -0.0820), (-0.3430, -0.0860), (-0.3480, -0.0820)], .0022, 0, BLK).mv(s * .0224), G)
    w.put(box(.0060, .0150, .0230, .0015, BLU).mv(-.0222, 0.487, -0.0060), G)                                               # argola da braçadeira
    pts = smooth([(-.0248, 0.487, -0.0060), (-.0262, 0.440, -0.0210), (-.0272, 0.300, -0.0440), (-.0290, 0.120, -0.0600), (-.0300, -0.060, -0.0680), (-.0286, -0.210, -0.0690), (-.0262, -0.300, -0.0655), (-.0232, -0.343, -0.0630)], 2)
    rows = []
    for i, p in enumerate(pts):
        a, b = pts[max(0, i - 1)], pts[min(len(pts) - 1, i + 1)]
        L = math.hypot(b[1] - a[1], b[2] - a[2])
        ny, nz = -(b[2] - a[2]) / L, (b[1] - a[1]) / L
        rows.append([(p[0] + sx * .0012, p[1] + q * ny * .0115, p[2] + q * nz * .0115) for sx, q in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    w.put(loft(rows, lambda k, j: LEA_D if j in (0, 1, 2) else LEA), G)
    for y, z, c in ((-0.095, -0.0682, 'b'), (-0.062, -0.0680, 'l'), (0.395, -0.0300, 'l')):
        if c == 'b':
            for dy in (-.0115, .0115):
                w.put(box(.0032, .0030, .0290, .0006, STL).mv(-.0312, y + dy, z), G)
            for dz in (-.0130, .0130):
                w.put(box(.0032, .0260, .0030, .0006, STL).mv(-.0312, y, z + dz), G)
            w.put(box(.0030, .0190, .0026, 0, POL).mv(-.0320, y, z), G)
        else:
            w.put(box(.0052, .0090, .0262, .0010, LEA_D).rot('X', 9 if y > .2 else 0).mv(-.0302 if y < .2 else -.0270, y, z), G)
    # ================================================================ LUNETA (grupo separado): tubo fino de aco em torre alta
    S = "scope"
    w.put(lathe([(-0.176, .0145, BLK), (-0.176, .0168, BLU), (-0.168, .0172, BLK2), (-0.140, .0168, BLK2), (-0.128, .0125, BLU), (-0.066, .0125, BLK2), (-0.063, .0150, BLU), (-0.046, .0150, BLU),
                 (-0.043, .0125, BLK2), (0.056, .0125, BLK2), (0.070, .0172, BLU), (0.112, .0180, BLK2), (0.116, .0184, STL), (0.122, .0184, STL), (0.122, .0158, BLK)], 14, cz=ZS), G, group=S)
    for y in (-0.1762, 0.1222):
        w.put(lathe([(y - .0005, .0150, GLASS), (y + .0005, .0150)], 14, cz=ZS), G, group=S)
    w.put(lathe([(0, .0090, BLU), (.0080, .0090, STL), (.0095, .0105, BLU), (.0150, .0105, STL), (.0162, .0070)], 12).rot('X', 90).mv(0, -0.0545, ZS + .0125), G, group=S)
    for y in (-0.112, 0.026):
        w.put(lathe([(y - .0090, .0140, BLU), (y - .0075, .0156, STL), (y + .0075, .0156, STL), (y + .0090, .0140)], 14, cz=ZS), G, group=S)
    w.put(slab([(0.012, ZB + .0180), (0.012, ZS - .0140), (0.040, ZS - .0140), (0.040, ZB + .0180)], .0150, .0025, BLU), G, group=S)
    w.put(slab([(-0.165, ZB + .0170), (-0.160, ZB + .0300), (-0.126, ZS - .0140), (-0.100, ZS - .0140), (-0.100, ZS - .0230), (-0.142, ZB + .0240), (-0.146, ZB + .0170)], .0110, .0020, BLU).mv(-.0100), G, group=S)
    for y, z in ((0.020, ZS - .026), (0.032, ZS - .026)):
        w.put(disc(.0030, .0165, STL, 8).mv(0, y, z), G, group=S)
    # ================================================================ TEMA: coruja-das-neves
    for s in (1, -1):
        w.put(flying_owl().sc(1, .84, .76).mv(s * .0226, -0.046, -0.0205), G)                                  # asas abertas sob a acao
        w.put(owl_face(.0440).mv(s * .0222, -0.4110, -0.0760), G)                              # rosto na coronha
        for i in range(6):                                                                     # asa entalhada ao longo do fuste
            y = 0.262 + i * .0330
            hw = at(y + .015)[2]
            w.put(quill(.0440 - i * .0012, .0150 - i * .0007, .0020, 2, SNOW if i % 2 == 0 else SNOW2).rot('X', -5).mv(s * (hw - .0004), y, -0.0135 + i * .0011), G)
    # bola do ferrolho: olho de coruja virado para fora
    eye = (.0410, -0.1694, ZB + .0012 - .0350)
    for rr, dx, c in ((.0096, .0098, BLK), (.0086, .0108, AMB2), (.0072, .0114, AMB), (.0036, .0120, BLK)):
        w.put(disc(rr, .0040, c, 14).mv(eye[0] + dx, eye[1], eye[2]), "Bolt")
    w.put(disc(.0011, .0042, SNOW, 6).mv(eye[0] + .0124, eye[1] + .0018, eye[2] + .0022), "Bolt")
    # panos brancos de inverno, enrolados no fuste e na luneta
    rnd = random.Random(11)
    for y0, n in ((0.500, 3),):
        for i in range(n):
            y = y0 + i * .0150
            b = at(y)
            tilt = .0045 if i % 2 else -.0035
            rows = []
            for yy, g in ((y, .0012), (y + .0015, .0030 + .0006 * (i % 2)), (y + .0155, .0028), (y + .0170, .0010)):
                rows.append([(px, py + tilt * (pz / .03) + .0012 * math.sin(q * 2.1 + i), pz) for q, (px, py, pz) in enumerate(sec(yy, .0335 + g, b[1] - g, b[2] + g, 2.3))])
            w.put(loft(rows, lambda k, j, i=i: (SNOW, SNOW2)[(j + i) % 2] if k == 1 else SNOW3), G)
    w.put(slab([(0, 0), (.0100, .0020), (.0120, -.0300), (.0060, -.0250), (.0010, -.0340)], .0016, 0, SNOW2).rot('X', 10).mv(-.0205, 0.512, -0.0180), G)     # ponta solta
    for y in (-0.032, -0.018, 0.044):
        w.put(lathe([(y, .0128, SNOW3), (y + .0012, .0142, SNOW), (y + .0110, .0140, SNOW2), (y + .0122, .0128)], 12, cz=ZS), G, group="scope")
    # penacho: tres penas, contas e uma garra, presos na braçadeira de tras
    bx, by, bz = .0215, 0.487, -0.0180
    w.put(sweep([(.0190, by, -0.0060), (bx, by, -0.0100), (bx + .0010, by, bz - .0060)], [.0016, .0016, .0014], 5, LEA_D), G)
    for z, c, rd in ((bz - .0020, ICE3, .0042), (bz - .0085, SNOW, .0034), (bz - .0140, AMB2, .0038)):
        w.put(ball(rd, c).mv(bx + .0010, by, z), G)
    for L, lean, dy, dx in ((.092, -8, -.004, .0000), (.078, 12, .006, .0026), (.062, -26, -.010, .0032)):
        q = quill(L, .0200, .0017, 3).rot('X', -90 + lean)
        w.put(q.mv(bx + .0010 + dx, by + dy, bz - .0190), G)
    claw = [(0, 0, 0), (0, .0030, -.0090), (0, .0090, -.0170), (0, .0180, -.0215)]
    w.put(sweep(claw, [.0040, .0038, .0026, 0], 7, [BLK2, BLK2, STL]).mv(bx + .0030, by + .0150, bz - .0110), G)
    w.put(sweep([(bx + .0010, by, bz - .0040), (bx + .0030, by + .0090, bz - .0060), (bx + .0030, by + .0150, bz - .0110)], [.0012] * 3, 4, LEA_D), G)
    # geada: cristais nascendo na braçadeira da frente e no cano
    for i, (y, a, L, rd) in enumerate(((0.616, 205, .020, .0040), (0.622, 238, .027, .0046), (0.618, 268, .022, .0042), (0.624, 300, .026, .0044), (0.616, 332, .018, .0038), (0.640, 222, .015, .0030), (0.646, 318, .014, .0030))):
        rr = .0125 if y < .63 else .0080
        ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a))
        w.put(V.shard(L, rd, (ICE1, ICE2)[i % 2], 5, i, ICE2).aim((ca * .45, .85, sa * .45)).mv(ca * rr, y - .004, ZB - .004 + sa * rr), G, "glow" if i in (1, 3) else "default")
    for y, g in ((0.632, .0006), (0.652, .0005)):
        w.put(lathe([(y, .0094, ICE1), (y + .0010, .0094 + g, SNOW), (y + .0060, .0094 + g, ICE1), (y + .0070, .0093)], 12, cz=ZB), G)
    w.mark("muzzle", (0, 0.7135, ZB))
    w.mark("grip", (0, -0.218, -0.078))
    w.mark("left_hand", (0, 0.140, -0.048))
    return w


if __name__ == "__main__":
    if len(sys.argv) > 1:
        V.OUT_MODELS = sys.argv[1]
    w = kar98()
    V.export_weapon(w, V.build_objects(w))
