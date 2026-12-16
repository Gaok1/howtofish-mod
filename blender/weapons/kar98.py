"""Kar 98 do Cacador (Geleira), v2: desenho proprio, para o lugar da Besta Baleeira.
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
ZB, ZS = 0.016, 0.074   # eixo do cano e da luneta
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


# coronha longa de caca: pescoco fino, punho de pistola marcado, barriga no meio e fuste que afina
KEYS = [(-0.452, 0.012, -0.142, 0.0200), (-0.400, 0.016, -0.134, 0.0235), (-0.335, 0.010, -0.112, 0.0230), (-0.288, -0.008, -0.094, 0.0190),
        (-0.252, -0.022, -0.126, 0.0180), (-0.222, -0.020, -0.116, 0.0185), (-0.190, -0.006, -0.070, 0.0200), (-0.150, 0.006, -0.050, 0.0245),
        (-0.060, 0.008, -0.054, 0.0265), (0.040, 0.008, -0.052, 0.0255), (0.140, 0.010, -0.050, 0.0240), (0.250, 0.012, -0.036, 0.0205), (0.372, 0.013, -0.018, 0.0170)]
BODY = smooth(KEYS, 3)


def at(y):
    for a, b in zip(BODY, BODY[1:]):
        if a[0] <= y <= b[0]:
            t = (y - a[0]) / (b[0] - a[0])
            return [a[i] + (b[i] - a[i]) * t for i in (1, 2, 3)]
    return BODY[-1][1:]


def wood(k, j):
    """Verniz gasto: claro em cima, quase preto embaixo, com os veios correndo ao longo da arma."""
    if k < 0: return W4
    if j in (7, 8, 9, 10): return W5 if j in (8, 9) else W4
    if j in (2, 3): return W1 if k % 11 not in (4, 5, 6) else W2
    return W3 if (k // 6 + j) % 3 == 0 else W2


def helix(y0, y1, r, col_a, col_b, lobes=5, turns=.9, steps=14, cz=0.0):
    """Corpo do ferrolho com canais em espiral."""
    rows = []
    m = lobes * 2
    for i in range(steps + 1):
        t = i / steps
        ph = t * turns * math.tau
        rows.append([(math.cos(ph + math.tau * j / m) * r * (1.0 if j % 2 else .74), y0 + (y1 - y0) * t, cz + math.sin(ph + math.tau * j / m) * r * (1.0 if j % 2 else .74)) for j in range(m)])
    return loft(rows, lambda k, j: col_a if j % 2 else col_b)


def band(y0, y1, grow, col, top=None):
    rows = []
    for y in (y0, y0 + .002, y1 - .002, y1):
        t, b, w = at(y)
        g = grow if y0 < y < y1 else grow * .35
        rows.append(sec(y, (t if top is None else top) + g, b - g, w + g))
    return loft(rows, col)


def owl(s):
    """Cara de coruja em latao, embutida na madeira (plano YZ)."""
    g = slab([(-.5, .52), (-.30, .40), (0, .46), (.30, .40), (.5, .52), (.46, .05), (.30, -.34), (0, -.56), (-.30, -.34), (-.46, .05)], .0030 / s, .0008 / s, BR)
    for e in (-1, 1):
        g.add(disc(.185, .0044 / s, BLK, 8).mv(0, e * .21, .10))
        g.add(disc(.105, .0054 / s, BR_L, 6).mv(0, e * .21, .10))
    g.add(slab([(-.07, -.02), (.07, -.02), (0, -.26)], .0056 / s, 0, BONE))
    return g.sc(s, s, s)


def cartridge(L=.056, r=.0060, segs=6):
    return lathe([(0, r, BR_D), (.0025, r, BR_D), (.0035, r * .82, BR), (.0060, r, BR_L), (L * .62, r * .95, BR), (L * .70, r * .66, BR), (L * .74, r * .66, COP), (L * .88, r * .46, COP), (L, 0)], segs)


def kar98():
    w = V.Weapon("kar98", "Sniperrifle", V.SNIPER_B, V.M_SNIPER, "Kar 98 do Cacador")
    G = "Gun"
    # ================================================================ madeira
    w.put(loft([sec(*s) for s in BODY], wood), G)
    # apoio do rosto: gota saliente em cima da coronha
    cheek = smooth([(-0.438, 0.010, -0.030, 0.0130), (-0.418, 0.021, -0.046, 0.0238), (-0.385, 0.026, -0.052, 0.0258), (-0.345, 0.022, -0.046, 0.0256), (-0.315, 0.010, -0.032, 0.0225), (-0.298, -0.002, -0.022, 0.0140)], 2)
    w.put(loft([sec(*c, 3.2) for c in cheek], lambda k, j: W1 if j in (1, 2, 3, 4) else W2), G)
    # canal dos dedos no fuste e xadrez no punho
    for s in (1, -1):
        w.put(slab([(0.066, -0.016), (0.074, -0.010), (0.196, -0.008), (0.204, -0.013), (0.196, -0.020), (0.074, -0.023)], .0030, 0, W5).mv(s * .0236), G)
        for i in range(5):
            for d in (28, -28):
                w.put(box(.0014, .0300, .0014, 0, W5).rot('X', d).mv(s * .0187, -0.250 + i * .0090, -0.066 + (i % 2) * .002), G)
    # guarda-mao: meia-cana com tres sulcos
    hg = smooth([(0.176, 0.036, 0.006, 0.0165), (0.200, 0.043, 0.006, 0.0200), (0.290, 0.039, 0.006, 0.0185), (0.372, 0.034, 0.006, 0.0160)], 2)
    w.put(loft([sec(*c, 2.3) for c in hg], lambda k, j: W1 if j in (2, 3) else W2), G)
    for y in (0.212, 0.224, 0.236):
        w.put(lathe([(y, .0208, W5), (y + .0045, .0208)], 12, cz=0.0222, sz=1.0, sx=.965), G)
    # ponteira de chifre: a ponta da madeira termina em osso claro
    w.put(loft([sec(0.366, 0.0365, -0.0205, 0.0188), sec(0.372, 0.0375, -0.0210, 0.0192), sec(0.398, 0.0345, -0.0130, 0.0172), sec(0.410, 0.0300, -0.0040, 0.0140)], lambda k, j: BONE_D if j in (7, 8, 9, 10) or k == 0 else BONE), G)
    w.put(band(0.356, 0.367, .0030, BR, top=0.0345), G)
    # soleira curva de latao com calcanhar
    heel = []
    for y0, g in ((0.0, .0010), (-.0030, .0034), (-.0085, .0034), (-.0120, .0005)):
        row = []
        for x, y, z in sec(-0.449, 0.014 + g, -0.144 - g, 0.0205 + g, 3.0):
            u = (z + .065) / .079                       # -1 embaixo, +1 em cima: a chapa curva para dentro no meio
            row.append((x, y + y0 - .0075 * u * u + .0040, z))
        heel.append(row)
    w.put(loft(heel, lambda k, j: BR_L if k == 1 else BR), G)
    for z in (-0.020, -0.112):
        w.put(disc(.0040, .0050, BR_D, 6).rot('Z', 90).mv(0, -0.4590, z), G)
    # coruja embutida dos dois lados + rachadura remendada com grampos de ferro
    for s in (1, -1):
        w.put(owl(.052).mv(s * .0232, -0.372, -0.066), G)
        crack = [(0.018, -0.020), (0.034, -0.026), (0.046, -0.022), (0.060, -0.032)]
        for a, b in zip(crack, crack[1:]):
            L = math.hypot(b[0] - a[0], b[1] - a[1])
            w.put(box(.0016, L * 1.08, .0018, 0, BLK).rot('X', math.degrees(math.atan2(b[1] - a[1], b[0] - a[0]))).mv(s * .0256, (a[0] + b[0]) / 2, (a[1] + b[1]) / 2), G)
    for y, z in ((0.026, -0.023), (0.052, -0.027)):
        w.put(box(.0036, .0055, .0200, .0008, STL).rot('X', 12).mv(.0262, y, z), G)
    # ================================================================ acao: berco preto aberto em cima, ferrolho a vista
    cradle = [[(x * 1.0, y, ZB + z) for x, z in ((-.0215, .0110), (-.0215, -.0060), (-.0130, -.0180), (.0130, -.0180), (.0215, -.0060), (.0215, .0030), (.0160, .0030), (.0130, -.0075), (-.0130, -.0075), (-.0160, .0110))] for y in (-0.168, 0.004)]
    w.put(loft(cradle, lambda k, j: BLU if j in (0, 9) else BLK2), G)
    # anel da frente, octogonal e grosso, com cinta de latao; ponte de tras
    w.put(lathe([(-0.004, .0215, BLU), (0.000, .0250, BLU), (0.046, .0250, BLK2), (0.050, .0265, BR), (0.058, .0265, BR), (0.062, .0225, BLK2)], 8, cz=ZB), G)
    w.put(loft([[(x, y, ZB + z) for x, z in ((-.0225, -.004), (-.0225, .0120), (-.0120, .0225), (.0120, .0225), (.0225, .0120), (.0225, .0040), (.0150, .0040), (.0118, .0135), (-.0118, .0135), (-.0150, -.004))] for y in (-0.172, -0.138)], lambda k, j: BLU if j in (1, 2, 3) else BLK2), G)
    for x in (-.0085, .0085):
        w.put(box(.0035, .0090, .0100, .001, STL).mv(x, -0.1345, ZB + .0220), G)
    # placa gravada do lado esquerdo
    w.put(slab([(-0.130, 0.010), (-0.122, 0.022), (-0.016, 0.022), (-0.008, 0.010), (-0.016, 0.002), (-0.122, 0.002)], .0030, .0008, BR).mv(-.0222), G)
    for i in range(5):
        w.put(box(.0014, .0100, .0016, 0, BR_D).rot('X', 45 if i % 2 else -45).mv(-.0240, -0.104 + i * .0180, .0120), G)
    # ================================================================ cano: raiz oitavada, degraus, boca com coroa
    w.put(lathe([(0.060, .0200, BLK2), (0.120, .0188, BLU), (0.180, .0176)], 8, cz=ZB), G)
    w.put(lathe([(0.372, .0122, BLK2), (0.430, .0118, BLK2), (0.434, .0142, BR), (0.444, .0142, BR), (0.448, .0112, BLU), (0.560, .0104, BLK2), (0.636, .0100, BLU), (0.640, .0128, BLK2),
                 (0.676, .0135, BLU), (0.682, .0152, BR), (0.694, .0152, BR_L), (0.698, .0125, BR_D), (0.698, .0058, BLK), (0.650, .0058, BLK)], 10, cz=ZB), G)
    # alca de mira em folha, levantada, com entalhe em V
    w.put(slab([(0.084, .034), (0.084, .040), (0.104, .043), (0.146, .040), (0.150, .032)], .0190, .002, BLU), G)
    for s in (-1, 1):
        w.put(slab([(0.092, .040), (0.092, .0530), (0.0965, .0530), (0.0980, .040)], .0056, .0008, STL).mv(s * .0062), G)
    w.put(box(.0180, .0046, .0050, 0, STL).mv(0, 0.0948, .0430), G)
    # massa de mira: conta de osso entre duas orelhas
    w.put(box(.0130, .0300, .0060, .0015, BLU).mv(0, 0.655, ZB + .0155), G)
    w.put(slab([(0.646, ZB + .017), (0.652, ZB + .032), (0.657, ZB + .032), (0.664, ZB + .017)], .0026, 0, BLU), G)
    w.put(ball(.0036, BONE).mv(0, 0.6545, ZB + .0335), G)
    for s in (-1, 1):
        w.put(slab([(0.643, ZB + .015), (0.647, ZB + .036), (0.655, ZB + .040), (0.663, ZB + .036), (0.667, ZB + .015)], .0024, 0, BLK2).rot('Y', s * 10, (0, 0, ZB + .015)).mv(s * .0075), G)
    # ================================================================ guarda-mato com voluta e gatilho
    w.put(sweep([(0, -0.206, -0.088), (0, -0.197, -0.0985), (0, -0.182, -0.1030), (0, -0.160, -0.1035), (0, -0.136, -0.1010), (0, -0.116, -0.0940), (0, -0.104, -0.0800), (0, -0.0985, -0.0500)],
                [.0040] * 8, 5, BR).sc(sx=2.1), G)
    w.put(sweep([(0, -0.188, -0.1030), (0, -0.1960, -0.1100), (0, -0.2050, -0.1120)], [.0036, .0030, .0016], 5, BR).sc(sx=2.0), G)      # esporao
    w.put(sweep([(0, -0.1375, -0.044), (0, -0.1380, -0.058), (0, -0.1335, -0.070), (0, -0.1270, -0.078)], [.0040, .0038, .0034, .0026], 5, POL).sc(sx=1.5), "Trigger")
    # ================================================================ FERROLHO (osso Bolt)
    zb = ZB + .0045
    w.put(helix(-0.150, -0.012, .0136, POL, STL, cz=zb), "Bolt")                                             # corpo com canais em espiral
    w.put(lathe([(-0.013, .0136, POL), (-0.002, .0136, STL), (0.000, .0110)], 10, cz=zb), "Bolt")
    w.put(lathe([(-0.178, .0130, STL), (-0.174, .0158, POL), (-0.152, .0158, POL), (-0.148, .0136)], 10, cz=zb), "Bolt")   # colar da alavanca
    # peca de armar: pescoco, molas a vista e um anel grande para puxar com o dedo
    w.put(lathe([(-0.214, .0075, BLU), (-0.176, .0075)], 8, cz=zb), "Bolt")
    for i in range(4):
        w.put(lathe([(-0.209 + i * .0082, .0090, BR), (-0.2065 + i * .0082, .0112, BR_L), (-0.204 + i * .0082, .0090)], 8, cz=zb), "Bolt")
    w.put(lathe([(-0.226, .0110, BLU), (-0.222, .0140, STL), (-0.214, .0140, BLU), (-0.211, .0100)], 8, cz=zb), "Bolt")
    rr = [(0, -0.2365 + .0125 * math.cos(math.tau * i / 10), zb + .0125 * math.sin(math.tau * i / 10)) for i in range(10)]
    ring = []
    for i in range(11):
        p = rr[i % 10]
        ring.append(p)
    w.put(sweep(ring, [.0030] * 11, 5, POL), "Bolt")
    # alavanca: sai grossa, abre para fora, dobra para tras e termina numa bola de osso com gola de latao
    arm = [(.0100, -0.163, zb + .0020), (.0260, -0.164, zb + .0060), (.0400, -0.169, zb + .0020), (.0500, -0.178, zb - .0130), (.0560, -0.188, zb - .0310)]
    w.put(sweep(arm, [.0086, .0074, .0064, .0058, .0056], 7, [STL, POL, POL, POL, STL]), "Bolt")
    d = (.0060, -.0100, -.0180)
    w.put(lathe([(-.0040, .0070, BR), (-.0010, .0094, BR_L), (.0030, .0094, BR), (.0055, .0070)], 8).aim(d).mv(.0568, -0.1894, zb - .0335), "Bolt")
    w.put(lathe([(0, .0080, BONE_D), (.0050, .0138, BONE), (.0130, .0165, BONE), (.0215, .0140, BONE), (.0275, .0075, BR), (.0285, .0060, BR), (.0295, 0)], 9).aim(d).mv(.0584, -0.1920, zb - .0385), "Bolt")
    # extrator comprido, de garra, do lado direito
    w.put(slab([(-0.140, -.0022), (-0.140, .0022), (-0.020, .0030), (-0.006, .0046), (-0.004, -.0010), (-0.020, -.0030)], .0040, .0008, BR).mv(.0146, 0, zb + .0020), "Bolt")
    # ================================================================ carregador de barriga (osso Mag): 5 tiros
    belly = [(-0.100, -0.046), (-0.100, -0.062), (-0.086, -0.079), (-0.030, -0.084), (0.006, -0.074), (0.016, -0.058), (0.016, -0.046)]
    w.put(slab(belly, .0330, .0050, BLU), "Mag")
    w.put(slab([(-0.088, -0.0785), (-0.086, -0.0835), (-0.030, -0.0885), (0.006, -0.0785), (0.008, -0.0735), (-0.030, -0.0830)], .0240, .0015, BR), "Mag")
    for s in (-1, 1):
        w.put(slab([(-0.084, -0.054), (-0.078, -0.069), (-0.032, -0.074), (0.000, -0.066), (0.004, -0.054)], .0020, 0, BLK2).mv(s * .0168), "Mag")
        for y in (-0.070, -0.042, -0.014):
            w.put(disc(.0030, .0030, STL, 6).mv(s * .0178, y, -0.0625), "Mag")
    for i in range(3):
        w.put(cartridge(.076, .0046, 5).mv(.0020 * (-1 if i % 2 else 1), -0.082, -0.0400 + i * .0088), "Mag")
    w.put(box(.0100, .0070, .0150, .002, STL).mv(0, 0.0215, -0.0560), "MagRelease")
    # ================================================================ pele branca amarrada no fuste, com penas
    rnd = random.Random(5)
    M = 26
    rag = [[rnd.uniform(.002, .006) if q % 2 else rnd.uniform(.010, .017) for q in range(M)] for _ in range(2)]      # borda irregular
    lump = [[rnd.uniform(-.0012, .0016) for _ in range(M)] for _ in range(9)]
    rows = []
    prof = ((0.270, .0006, -1), (0.272, .0052, -.75), (0.279, .0088, -.2), (0.2835, .0058, 0), (0.294, .0108, 0), (0.3045, .0058, 0), (0.309, .0088, .2), (0.316, .0052, .75), (0.318, .0006, 1))
    for r, (y, g, e) in enumerate(prof):
        t, b, hw = at(min(max(y, .255), .335))
        c, h = (.0385 + b) / 2, (.0385 - b) / 2
        row = []
        for q in range(M):
            a = math.tau * q / M
            gg = g + (lump[r][q] + (.0011 if (q + r) % 2 else -.0007) if abs(e) < 1 else 0)
            row.append(((hw + gg) * math.cos(a), y + e * rag[0 if e < 0 else 1][q], c + (h + gg) * math.sin(a)))
        rows.append(row)
    w.put(loft(rows, lambda k, j: FUR3 if k in (0, 7) and j % 2 else (FUR, FUR, FUR2)[(k * 2 + j) % 3]), G)
    for y in (0.283, 0.305):
        t, b, hw = at(y)
        w.put(loft([sec(yy, .0385 + .0078, b - .0078, hw + .0078, 2.0) for yy in (y - .0026, y + .0026)], LEA_D), G)
    for dy, L, lean, x in ((0.0, .088, 9, .0240), (.013, .066, -10, .0262)):
        k = L / .074
        f = [(0, .002), (.0075 * k, -.012 * k), (.0100 * k, -.032 * k), (.0078 * k, -.054 * k), (0, -.074 * k), (-.0070 * k, -.054 * k), (-.0088 * k, -.032 * k), (-.0065 * k, -.012 * k)]
        g = slab(f, .0020, 0, FUR)
        g.add(slab([(-.0010, .006), (.0010, .006), (.0004, -.070 * k), (-.0004, -.070 * k)], .0032, 0, BR_D))
        for z in (-.026, -.041, -.056):
            g.add(box(.0026, .0150 * k, .0042, 0, BR_D).mv(0, 0, z * k))
        w.put(g.rot('X', lean).mv(x, 0.290 + dy, -0.034), G)
    w.put(ball(.0052, RED).mv(.0250, 0.296, -0.0330), G)
    # ================================================================ bandoleira por baixo, com quatro cartuchos
    for y, z in ((0.344, -0.0250), (-0.398, -0.1370)):
        w.put(sweep([(-.0090, y, z), (-.0090, y, z - .014), (.0090, y, z - .014), (.0090, y, z)], [.0022] * 4, 4, STL), G)
    pts = smooth([(0.344, -0.037), (0.250, -0.080), (0.120, -0.116), (-0.020, -0.140), (-0.160, -0.156), (-0.290, -0.160), (-0.398, -0.149)], 2)
    rows = []
    for i, (y, z) in enumerate(pts):
        a, b = pts[max(0, i - 1)], pts[min(len(pts) - 1, i + 1)]
        L = math.hypot(b[0] - a[0], b[1] - a[1])
        ny, nz = -(b[1] - a[1]) / L * .0016, (b[0] - a[0]) / L * .0016
        rows.append([(sx * .0115, y + q * ny, z + q * nz) for sx, q in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    w.put(loft(rows, lambda k, j: LEA if j in (0, 2) else LEA_D), G)
    for i in range(4):
        y = -0.010 - i * .0190
        z = -0.1385 - i * .0028
        w.put(box(.0260, .0150, .0150, .003, LEA_D).mv(0, y, z - .0040), G)
        w.put(cartridge(.048, .0056, 5).rot('Z', -90).mv(-.0240, y, z - .0060), G)
    # ================================================================ LUNETA antiga (grupo separado)
    S = "scope"
    w.put(lathe([(-0.232, .0170, BLK), (-0.232, .0205, BR), (-0.222, .0205, BLK2), (-0.190, .0195, BLK2), (-0.172, .0132, BLU), (-0.104, .0132, BLK2), (-0.100, .0150, BR), (-0.094, .0150, BR),
                 (-0.090, .0132, BLU), (0.030, .0132, BLK2), (0.052, .0200, BLK2), (0.096, .0212, BR), (0.106, .0212, BR), (0.106, .0172, BLK)], 10, cz=ZS), G, group=S)
    for y in (-0.2325, 0.1065):
        w.put(lathe([(y - .0006, .0165, GLASS), (y + .0006, .0165)], 10, cz=ZS), G, group=S)
    w.put(lathe([(0, .0090, BLU), (.0100, .0090, BR), (.0120, .0104, BR), (.0180, .0104, BR_L), (.0190, .0060)], 8).rot('X', 90).mv(0, -0.060, ZS + .0110), G, group=S)
    w.put(lathe([(0, .0080, BLU), (.0090, .0080, BR), (.0150, .0092, BR), (.0160, .0050)], 8).rot('Z', 90).mv(-.0110, -0.060, ZS), G, group=S)
    for y in (-0.152, 0.024):
        w.put(lathe([(y - .0075, .0150, STL), (y - .0060, .0168, STL), (y + .0060, .0168, STL), (y + .0075, .0150)], 10, cz=ZS), G, group=S)
        w.put(slab([(y - .0060, .036), (y - .0090, .046), (y - .0055, .060), (y + .0055, .060), (y + .0090, .046), (y + .0060, .036)], .0130, .002, BLU), G, group=S)
        w.put(disc(.0042, .0200, BR, 6).mv(0, y, .0480), G, group=S)
    w.mark("muzzle", (0, 0.698, ZB))
    w.mark("grip", (0, -0.222, -0.080))
    w.mark("left_hand", (0, 0.140, -0.052))
    return w


if __name__ == "__main__":
    if len(sys.argv) > 1:
        V.OUT_MODELS = sys.argv[1]
    w = kar98()
    V.export_weapon(w, V.build_objects(w))
