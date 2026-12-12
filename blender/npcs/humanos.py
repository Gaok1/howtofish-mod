"""NPCs humanos do Arquipelago Perdido: pescadora, velho_gelo, capitao_caveira.
Uso: blender --background --factory-startup --python blender/npcs/humanos.py [-- so_previa]
Saida: assets/models/npc_<id>.htfm + build/previews/qa_npcs_humanos.png
Frente do boneco = +Y no Blender (malha do jogo: -Y). Esqueleto = Character do jogo (18 ossos, T-pose).
"""
import bpy, math, os, sys
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import npclib_humanos as N
from npclib_humanos import (H, ring_z, ring_x, ring_y, zig, xform, jit, surf_y, loft, tube_z, tube_x, tube_y,
                            box, ball, cyl, eye, lip, side, PIVOT)

WHITE, BLACK = "#eeeeee", "#000000"


def prof(spec, z):
    """Interpola (rx, ry, cy) de um spec de tube_z na altura z."""
    for a, b in zip(spec, spec[1:]):
        if a[0] <= z <= b[0]:
            t = (z - a[0]) / (b[0] - a[0]) if b[0] > a[0] else 0.0
            g = lambda i: (a[i] if len(a) > i else 0.0) * (1 - t) + (b[i] if len(b) > i else 0.0) * t
            return g(1), g(2), g(3)
    e = spec[0] if z < spec[0][0] else spec[-1]
    return e[1], e[2], (e[3] if len(e) > 3 else 0.0)


def front_y(spec, z, seg):
    """y da face chata da frente de um tube_z(flat_front) na altura z."""
    rx, ry, cy = prof(spec, z)
    return cy + ry * math.cos(math.pi / seg)


# cabeca humana (mesmo tamanho da do jogo: olhos e boca ficam nos ossos)
HEAD = [(1.095, .044, .044, .006), (1.135, .064, .068, .014), (1.17, .082, .082, .014), (1.22, .090, .086, .012),
        (1.28, .092, .088, .010), (1.33, .086, .084, .006), (1.36, .060, .060, .004), (1.373, .028, .028, .004)]


def head_y(x, z):
    rx, ry, cy = prof(HEAD, z)
    return surf_y(x, rx, ry, cy)


def human_head(skin, P, nose=None, nose_size=1.0):
    P.append(tube_z("head", HEAD, color=skin, bone="Head"))
    k = nose_size
    y0 = head_y(0, 1.255)
    P.append(loft("nose", [[Vector((-.013 * k, y0 - .012, 1.243)), Vector((.013 * k, y0 - .012, 1.243)), Vector((0, y0 - .012, 1.283))],
                           [Vector((-.011 * k, y0 + .016 * k, 1.240)), Vector((.011 * k, y0 + .016 * k, 1.240)), Vector((0, y0 + .008 * k, 1.262))]],
                  color=nose or skin, bone="Head"))


def hand(P, s, color, x0=.49, k=1.0):
    P.append(tube_x("hand" + side(s), s, [(x0 - .01, .030 * k, .028 * k), (x0 + .035, .041 * k, .027 * k), (x0 + .085, .039 * k, .024 * k),
                                         (x0 + .12, .022 * k, .015 * k)], color=color))
    P.append(ball("thumb" + side(s), .017 * k, (s * (x0 + .045), .044 * k, .997), color, scale=(1.3, 1.0, .8)))


# ====================================================================== 1. PESCADORA
def pescadora():
    P = []
    A = P.append
    SK, SK2 = "#cd8748", "#a0602e"
    BLUE, WH = "#3968a8", "#eeeeee"
    SH, SH2 = "#a84039", "#792d28"       # bermuda coral escuro
    CORAL, TURQ = "#f05a50", "#39ab98"
    HAIR, HAIR2 = "#3c1e14", "#54321c"
    STRAW, STRAW2, STRAW3 = "#f0d150", "#bca371", "#ffe8a1"

    # ---- tronco: bermuda + regata listrada + ombros de pele
    z0, z1, nb = .656, .985, 7
    T = [(.42, .085, .075, .005), (.46, .112, .090, .005), (.54, .122, .099, .005), (.64, .108, .090, .008), (.655, .104, .088, .008),
         (z0, .115, .098, .010)]
    cols = [SH, SH, SH, SH, WH]
    wa, ch = (.104, .088), (.118, .096)
    for i in range(1, nb + 1):
        t = i / nb
        z = z0 + (z1 - z0) * t
        k = min(1.0, t / .75)
        T.append((z, wa[0] + (ch[0] - wa[0]) * k + .004, wa[1] + (ch[1] - wa[1]) * k + .004, .010))
        cols.append(BLUE if i % 2 == 1 else WH)
    T += [(z1 + .001, .114, .090, .010), (1.03, .100, .078, .008), (1.06, .070, .060, .006), (1.085, .046, .046, .006), (1.13, .042, .042, .006)]
    cols += [WH, SK, SK, SK, SK]
    A(tube_z("torso", T, seg=10, colors=cols, cap_colors=[SH2, SK]))
    # alcas da regata
    for s in (-1, 1):
        x = s * .066
        pts = []
        zs = [.975, 1.0, 1.02, 1.04, 1.055]
        for z in zs:
            rx, ry, cy = prof(T, z)
            pts.append((surf_y(x, rx, ry, cy), z))
        pts.append((.008, 1.068))
        for z in reversed(zs):
            rx, ry, cy = prof(T, z)
            pts.append((2 * cy - surf_y(x, rx, ry, cy), z))
        rings = []
        for i, (y, z) in enumerate(pts):
            a = pts[max(0, i - 1)]; b = pts[min(len(pts) - 1, i + 1)]
            tg = Vector((0, b[0] - a[0], b[1] - a[1])).normalized()
            nr = Vector((0, -tg.z, tg.y))
            if nr.dot(Vector((0, y - .008, z - .99))) < 0:
                nr = -nr
            c = Vector((x, y, z))
            hw = Vector((.017, 0, 0))
            rings.append([c - hw - nr * .006, c + hw - nr * .006, c + hw + nr * .009, c - hw + nr * .009])
        A(loft("strap" + side(s), rings, color=BLUE))

    # ---- pernas, bermuda, pes, sandalias
    for s in (-1, 1):
        A(tube_z("leg" + side(s), [(.03, .036, .040), (.13, .047, .050), (.25, .042, .046), (.275, .045, .048), (.44, .056, .058), (.50, .05, .05)],
                 cx=s * .06, seg=8, color=SK))
        A(tube_z("short" + side(s), [(.295, .069, .071), (.315, .069, .071), (.47, .066, .070)], cx=s * .063, seg=8,
                 colors=[SH2, SH], cap_colors=[SH2, SH]))
        A(tube_y("foot" + side(s), [(-.055, .034, .026, .042), (-.01, .044, .038, .052), (.07, .046, .030, .046), (.14, .044, .022, .038),
                                   (.182, .030, .013, .030)], cx=s * .06, color=SK))
        A(tube_y("sole" + side(s), [(-.068, .040, .009, .009), (-.03, .050, .009, .009), (.15, .052, .009, .009), (.196, .036, .009, .009)],
                 cx=s * .06, sq=.6, color=HAIR2))
        A(tube_y("sandal" + side(s), [(.085, .054, .034, .040), (.112, .054, .030, .036)], cx=s * .06, color=CORAL, caps=(False, False)))
        A(tube_z("anklet" + side(s), [(.062, .041, .045, .0), (.078, .041, .045, .0)], cx=s * .06, seg=8, color=CORAL, caps=(False, False)))
        # bracos e maos
        A(tube_x("arm" + side(s), s, [(.085, .045, .048), (.13, .050, .050), (.24, .044, .045), (.353, .040, .041), (.49, .034, .034)], color=SK))
        hand(P, s, SK)
    # pulseiras (antebraco direito) e uma tornozeleira
    A(tube_x("brac1", 1, [(.438, .0425, .0425), (.452, .0425, .0425)], color=CORAL, bone="ArmLower_R", caps=(True, True)))
    A(tube_x("brac2", 1, [(.458, .0415, .0415), (.470, .0415, .0415)], color=TURQ, bone="ArmLower_R"))
    A(tube_x("brac3", -1, [(.452, .0415, .0415), (.466, .0415, .0415)], color=WH, bone="ArmLower_L"))

    # ---- colar de conchas
    nbead = 9
    for i in range(nbead):
        a = math.radians(-76 + 152 * i / (nbead - 1))
        z = 1.078 - .050 * math.cos(a) ** 1.5
        rx, ry, cy = prof(T, z)
        r = 1.0
        p = (rx * math.sin(a) * r + 0, cy + (ry + .004) * math.cos(a), z)
        mid = i == nbead // 2
        if not mid:
            A(ball(f"bead{i}", .0145, p, "#ffefca" if i % 2 == 0 else "#ebc1c1", bone="Body", scale=(1, .8, 1)))
        else:  # concha grande no meio
            sh = loft("shell", [[Vector((.022 * math.sin(t), 0, .026 * math.cos(t) + .004)) for t in [math.radians(x) for x in (-70, -35, 0, 35, 70)]] + [Vector((0, 0, -.016))],
                                [Vector((.012 * math.sin(t), .012, .014 * math.cos(t))) for t in [math.radians(x) for x in (-70, -35, 0, 35, 70)]] + [Vector((0, .006, -.012))]],
                      color=CORAL, bone="Body")
            sh.location = (p[0], p[1] + .002, p[2] - .012)
            A(sh)

    # ---- cabeca
    human_head(SK, P)
    P += eye(-1) + eye(1)
    for s in (-1, 1):  # cilios e sobrancelhas
        e = PIVOT["Eye_" + side(s)]
        A(box("lash" + side(s), (.022, .006, .006), (e[0] + s * .031, e[1] + .012, e[2] + .024), HAIR, bone="Eye_" + side(s), rot=(0, -s * 35, 0)))
        A(box("brow" + side(s), (.040, .008, .007), (s * .043, head_y(.043, 1.325) + .002, 1.327), HAIR, bone="Head", rot=(0, s * 8, 0)))
        A(ball("blush" + side(s), .015, (s * .064, head_y(.064, 1.238) - .002, 1.238), "#f07b50", bone="Head", scale=(1, .35, .8)))
    my = lambda x: head_y(x, 1.222)
    A(box("mouth_in", (.056, .012, .020), (0, my(0) - .004, 1.221), "#3c1414", bone="Head"))
    A(lip("lipU", 1.2285, .034, .008, "MouthUpper", "#a83939", my, dy=.004))
    A(box("teeth", (.040, .008, .007), (0, my(0) + .001, 1.2235), "#ffffff", bone="MouthUpper"))
    A(lip("lipL", 1.2135, .031, .011, "MouthLower", "#a83939", my, dy=.003))

    # cabelo: touca atras/lados + franja + rabo de cavalo baixo
    A(tube_z("hair", [(1.14, .078, .060, -.036), (1.19, .099, .080, -.028), (1.26, .103, .088, -.022), (1.32, .100, .092, -.014),
                      (1.36, .080, .078, -.006), (1.385, .04, .04, 0)], color=HAIR, bone="Head", colors=[HAIR, HAIR2, HAIR, HAIR, HAIR]))
    for s in (-1, 1):
        A(loft("lock" + side(s), [ring_z(z, rx_, ry_, s * .090 - s * dx, .030 + dy, 6) for z, rx_, ry_, dx, dy in
                                  [(1.205, .010, .016, .0, -.004), (1.25, .018, .030, .0, .0), (1.31, .020, .040, .004, .004), (1.345, .016, .040, .012, .010)]],
               color=HAIR2, bone="Head"))
    A(loft("fringe", [ring_y(.058, .060, .020, 0, 1.345, 8), ring_y(.086, .052, .016, .008, 1.338, 8), ring_y(.100, .030, .010, .018, 1.330, 8)],
           color=HAIR, bone="Head"))
    tail = [(1.24, .030, .028, -.105), (1.20, .040, .036, -.118), (1.13, .036, .032, -.128), (1.05, .028, .026, -.130), (.98, .016, .016, -.126)]
    A(loft("tail", [ring_z(z, a, b, .0, cy, 8) for z, a, b, cy in tail], colors=[HAIR, HAIR2, HAIR, HAIR2], bone="Head"))
    A(tube_z("tie", [(1.228, .033, .031, -.105), (1.248, .033, .031, -.102)], seg=8, color=CORAL, bone="Head"))

    # ---- chapeu de palha largo com fita coral (osso Head)
    M = Matrix.Translation((0, -.012, 1.345)) @ Matrix.Rotation(math.radians(11), 4, 'X')
    seg = 12
    crown = [ring_z(z, r, r * 1.02, 0, 0, seg) for z, r in [(-.004, .108), (.024, .107), (.027, .103), (.075, .094), (.098, .070), (.106, .030)]]
    A(loft("hat_crown", xform(crown, M), colors=[CORAL, CORAL, STRAW, STRAW3, STRAW3], bone="Head"))
    def brim_ring(r, z, droop):
        out = []
        for i, p in enumerate(ring_z(z, r, r * 1.04, 0, 0, seg)):
            a = math.atan2(p.y, p.x)
            out.append(Vector((p.x, p.y, p.z + droop * (.6 + .4 * math.sin(2 * a + .6)) + (.006 if i % 2 else -.004) * (r / .25))))
        return out
    brim = [brim_ring(.095, -.006, 0), brim_ring(.175, -.008, -.010), brim_ring(.250, -.012, -.030), brim_ring(.256, -.004, -.030),
            brim_ring(.175, .006, -.010), brim_ring(.100, .008, 0)]
    A(loft("hat_brim", xform(brim, M), colors=[STRAW2, STRAW2, "#aa9339", STRAW, STRAW3], caps=(False, False), bone="Head"))
    # estrela-do-mar na fita
    star = []
    for r1, r2, y in [(.034, .015, 0.0), (.012, .006, .011)]:
        star.append([Vector((math.sin(math.radians(36 * i)) * (r1 if i % 2 == 0 else r2), y, math.cos(math.radians(36 * i)) * (r1 if i % 2 == 0 else r2))) for i in range(10)])
    MS = M @ Matrix.Translation((.058, .092, .022)) @ Matrix.Rotation(math.radians(-32), 4, 'Z') @ Matrix.Rotation(math.radians(15), 4, 'Y')
    A(loft("star", xform(star, MS), color="#ffa8a1", colors=["#f09050"], cap_colors=["#f09050", "#ffcba1"], bone="Head"))
    return [o for o in P if o is not None]


# ====================================================================== 2. VELHO DO GELO
def velho_gelo():
    P = []
    A = P.append
    SK = "#fdc587"
    COAT, COAT2, COAT3 = "#a86639", "#794928", "#bc8f71"
    FUR, FUR2 = "#ebe3c1", "#ebd4c1"
    BW, BW2, BW3 = "#eeeeee", "#dcdcdc", "#cccccc"
    HATC, HATC2 = "#5e4237", "#432f28"
    MIT, MIT2 = "#a83939", "#792828"
    PANT = "#434a52"
    BOOT, BOOT2 = "#54321c", "#2b190e"
    seg = 12

    T = [(.345, .150, .125, .008), (.42, .152, .128, .008), (.60, .155, .134, .012), (.78, .152, .128, .010), (.94, .146, .116, .008),
         (1.02, .128, .100, .006), (1.065, .085, .072, .004)]

    def coat_paint(c, n, b):
        if b < 0:
            return COAT2
        if abs(c.x) < .02 and n.y > .7:
            return COAT2
        if n.z > .45:
            return COAT3
        return COAT
    A(tube_z("coat", T, seg=seg, paint=coat_paint))
    # alamares (botoes de madeira/osso) e cinto
    for z in (.50, .74, .90):
        y = front_y(T, z, seg)
        A(cyl("toggle", .012, .058, (0, y + .008, z), FUR, bone="Body", rot=(0, 90, 0), seg=6))
        A(box("toggle_l", (.085, .006, .008), (0, y + .002, z), BOOT2, bone="Body"))
    bz = [(.605, .640)]
    rx, ry, cy = prof(T, .62)
    A(tube_z("belt", [(.600, rx + .006, ry + .006, cy), (.645, rx + .006, ry + .006, cy)], seg=seg, color=BOOT2, caps=(False, False)))
    A(box("buckle", (.050, .012, .058), (0, front_y(T, .62, seg) + .010, .622), "#f0bb50", bone="Body"))
    A(box("pouch", (.060, .040, .075), (-.118, .078, .575), BOOT, bone="Body", rot=(0, 0, 40)))
    A(box("pouch_f", (.064, .042, .028), (-.118, .078, .604), COAT2, bone="Body", rot=(0, 0, 40)))
    # barra e gola de pele
    A(loft("hem", [ring_z(.318, .152, .128, 0, .008, seg), zig(ring_z(.352, .176, .150, 0, .008, seg), .05), ring_z(.392, .158, .133, 0, .008, seg)],
           colors=[FUR2, FUR], cap_colors=[FUR2, FUR]))
    A(loft("collar", [ring_z(1.02, .110, .096, 0, .004, seg), zig(ring_z(1.075, .142, .124, 0, .008, seg), .06), zig(ring_z(1.118, .112, .100, 0, .004, seg), .05, 1),
                      ring_z(1.125, .07, .065, 0, .0, seg)], colors=[FUR2, FUR, FUR], cap_colors=[FUR2, FUR2], bone="Body"))

    for s in (-1, 1):
        # mangas, punho de pele, luvas (mitenes)
        A(tube_x("sleeve" + side(s), s, [(.085, .070, .076), (.16, .076, .080), (.25, .070, .071), (.353, .064, .064), (.455, .060, .060)],
                 colors=[COAT, COAT, COAT, COAT], cap_colors=[COAT2, COAT2]))
        b = "ArmLower_" + side(s)
        A(loft("cuff" + side(s), [ring_x(s * .425, .064, .064), zig(ring_x(s * .462, .080, .080), .06), ring_x(s * .500, .066, .066)],
               colors=[FUR, FUR2], cap_colors=[FUR, FUR2], bone=b))
        A(tube_x("mit" + side(s), s, [(.49, .044, .042), (.53, .056, .046), (.59, .054, .042), (.632, .030, .024)], colors=[MIT, MIT, MIT2]))
        A(ball("mit_th" + side(s), .023, (s * .540, .058, .996), MIT, scale=(1.2, 1.0, .8)))
        # calcas e botas
        A(tube_z("pant" + side(s), [(.22, .060, .062), (.30, .064, .066), (.40, .066, .068)], cx=s * .066, seg=8, color=PANT))
        A(tube_z("boot" + side(s), [(.045, .058, .062, .004), (.14, .060, .064, .0), (.225, .062, .066, .0)], cx=s * .066, seg=8, color=BOOT))
        A(tube_y("bootf" + side(s), [(-.072, .046, .036, .040), (-.02, .062, .054, .056), (.08, .064, .050, .052), (.16, .060, .038, .040),
                                    (.208, .038, .022, .026)], cx=s * .066,
                 paint=lambda c, n, b_: BOOT2 if n.z < -.5 or c.z < .016 else BOOT))
        A(loft("bootfur" + side(s), [ring_z(.200, .066, .070, s * .066, 0, 8), zig(ring_z(.235, .084, .088, s * .066, 0, 8), .06),
                                     ring_z(.272, .068, .072, s * .066, 0, 8)], colors=[FUR2, FUR], cap_colors=[FUR2, FUR], bone="LegLower_" + side(s)))

    # ---- cabeca
    human_head(SK, P, nose="#f07b50", nose_size=1.35)
    P += eye(-1) + eye(1)
    for s in (-1, 1):
        A(ball("cheek" + side(s), .021, (s * .060, head_y(.060, 1.236) - .004, 1.236), "#f05a50", bone="Head", scale=(1, .45, .85)))
        A(ball("brow" + side(s), .020, (s * .045, head_y(.045, 1.312) + .016, 1.314), BW, bone="Head", scale=(1.45, .7, .55), rot=(0, s * 14, 0)))
        # bigode (MouthUpper)
        y0 = head_y(0, 1.225) + .012
        A(tube_x("stache" + side(s), s, [(-.004, .012, .011, y0, 1.234), (.022, .021, .018, y0 + .002, 1.229), (.048, .019, .017, y0 - .008, 1.216),
                                        (.072, .008, .008, y0 - .024, 1.198)], seg=6, colors=[BW, BW, BW2], bone="MouthUpper"))
    my = lambda x: head_y(x, 1.21)
    A(box("mouth_in", (.046, .012, .020), (0, my(0) - .001, 1.214), "#3c1414", bone="Head"))
    A(lip("lipL", 1.2085, .020, .004, "MouthLower", "#bc7171", my, dy=.006, hz=.006))
    # barbona
    B = [(1.198, .098, .072, .036), (1.16, .114, .088, .040), (1.08, .116, .092, .052), (.99, .096, .078, .066), (.91, .062, .052, .080),
         (.850, .020, .018, .092)]
    rings = []
    for i, (z, a, b, cy) in enumerate(B):
        r = ring_z(z, a, b, 0, cy, 10)
        rings.append(zig(r, .075, i) if 0 < i < len(B) - 1 else r)
    A(loft("beard", rings, colors=[BW, BW2, BW, BW2, BW3], cap_colors=[BW2, BW3], bone="Head"))

    # ---- gorro de pele com protetor de orelha
    A(tube_z("hat", [(1.315, .106, .104, -.004), (1.37, .110, .108, -.006), (1.415, .098, .098, -.008), (1.445, .062, .064, -.008),
                     (1.455, .025, .025, -.008)], seg=10, colors=[HATC, HATC, HATC2, HATC2], bone="Head"))
    A(loft("hatfur", [ring_z(1.298, .110, .108, 0, -.004, 10), zig(ring_z(1.33, .124, .122, 0, -.004, 10), .045), ring_z(1.368, .113, .111, 0, -.006, 10)],
           colors=[FUR2, FUR], caps=(True, False), cap_colors=[FUR2, FUR], bone="Head"))
    A(loft("hatflap", [ring_y(.088, .082, .034, 0, 1.362, 8, sq=.75), zig(ring_y(.118, .086, .040, 0, 1.366, 8, sq=.75), .05),
                       ring_y(.130, .060, .024, 0, 1.368, 8, sq=.75)], colors=[FUR2, FUR], cap_colors=[FUR2, FUR], bone="Head"))
    A(tube_z("hatback", [(1.13, .088, .066, -.042), (1.17, .105, .086, -.032), (1.25, .109, .094, -.022), (1.325, .109, .098, -.012)],
             seg=10, colors=[HATC2, HATC, HATC], cap_colors=[FUR, HATC], bone="Head"))
    for s in (-1, 1):
        A(loft("ear" + side(s), [ring_z(1.085, .012, .026, s * .104, -.004, 8), ring_z(1.125, .026, .052, s * .108, -.004, 8),
                                 ring_z(1.24, .028, .060, s * .110, -.004, 8), ring_z(1.325, .024, .058, s * .108, -.004, 8)],
               colors=[FUR, HATC, HATC], cap_colors=[FUR, HATC], bone="Head"))
        A(loft("earfur" + side(s), [ring_z(1.118, .030, .058, s * .109, -.004, 8), zig(ring_z(1.135, .034, .064, s * .110, -.004, 8), .05),
                                    ring_z(1.152, .030, .058, s * .109, -.004, 8)], color=FUR, caps=(False, False), bone="Head"))
    return P


# ====================================================================== 3. CAPITAO CAVEIRA
def capitao_caveira():
    P = []
    A = P.append
    BONE, BONE2, BONE3 = "#ebe3c1", "#ebd4c1", "#aca88c"
    RED, RED2, RED3 = "#a83939", "#792828", "#bc7171"
    GOLD, GOLD2 = "#f0bb50", "#a88439"
    BLK, BLK2, BLK3 = "#222222", "#121212", "#323232"
    DARK = "#1e1818"
    PANT = "#3b3131"
    seg = 12

    T = [(.345, .140, .116, .006), (.47, .128, .104, .006), (.62, .113, .093, .008), (.80, .119, .096, .010), (.95, .123, .096, .008),
         (1.02, .119, .088, .006), (1.055, .085, .070, .004)]

    def coat_paint(c, n, b):
        if b < 0:
            return DARK
        if abs(c.x) < .02 and n.y > .7 and c.z > .64:
            return DARK                         # casaca aberta no peito: da para ver as costelas
        if c.z < .40:
            return RED2
        if n.z > .45:
            return RED3
        return RED
    rings = [ring_z(z, a, b, 0, cy, seg) for z, a, b, cy in T]
    rings[0] = [Vector((p.x, p.y, p.z + (.034 if i % 2 else 0) + (.02 if abs(p.x) < .04 and p.y > 0 else 0))) for i, p in enumerate(rings[0])]
    A(loft("coat", rings, paint=coat_paint, caps=(False, True)))
    A(tube_z("lining", [(.398, .128, .105, .006), (.400, .128, .105, .006)], seg=seg, color=DARK))
    # costelas e esterno (rigidos no Body)
    for i, z in enumerate((.74, .80, .86, .92)):
        A(box(f"rib{i}", (.052, .008, .020), (0, front_y(T, z, seg) + .001, z), BONE, bone="Body"))
    A(box("sternum", (.014, .010, .26), (0, front_y(T, .84, seg) + .002, .845), BONE2, bone="Body"))
    # debrum dourado da abertura, botoes, cinto, dragonas
    for s in (-1, 1):
        zs = [.66, .74, .82, .90, .98, 1.03]
        rg = []
        for z in zs:
            rx, ry, cy = prof(T, z)
            x = s * rx * math.sin(math.pi / seg)
            y = cy + ry * math.cos(math.pi / seg)
            rg.append([Vector((x - .008, y + .007, z)), Vector((x + .008, y + .007, z)), Vector((x + .008, y - .004, z)), Vector((x - .008, y - .004, z))])
        A(loft("trim" + side(s), rg, color=GOLD, bone="Body"))
        for z in (.70, .79, .88, .97):
            rx, ry, cy = prof(T, z)
            A(ball("btn" + side(s), .0135, (s * rx * .50, cy + ry * .845 + .003, z), GOLD, bone="Body", scale=(1, .6, 1)))
        A(ball("epau" + side(s), .050, (s * .128, .004, 1.050), GOLD, bone="Body", scale=(1.15, 1.0, .38)))
        A(loft("epauf" + side(s), [zig(ring_z(1.012, .058, .052, s * .136, .004, 8), .10), ring_z(1.05, .052, .046, s * .130, .004, 8)],
               color=GOLD2, caps=(False, False), bone="Body"))
    rx, ry, cy = prof(T, .62)
    A(tube_z("belt", [(.598, rx + .007, ry + .007, cy), (.646, rx + .007, ry + .007, cy)], seg=seg, color=BLK2, caps=(False, False)))
    A(box("buckle", (.062, .012, .062), (0, front_y(T, .62, seg) + .011, .622), GOLD, bone="Body"))
    A(box("buckle_in", (.034, .013, .034), (0, front_y(T, .62, seg) + .013, .622), BLK2, bone="Body"))
    # gola alta
    A(loft("collar", [ring_z(1.03, .098, .084, 0, .0, seg), ring_z(1.092, .110, .096, 0, -.006, seg), ring_z(1.092, .096, .082, 0, -.006, seg),
                      ring_z(1.04, .075, .066, 0, .0, seg)], colors=[RED2, GOLD, DARK], caps=(False, False), bone="Body"))
    # pescoco de osso (vertebras)
    A(tube_z("neck", [(1.03, .020, .020, -.006), (1.068, .020, .020, -.005), (1.072, .031, .031, -.005), (1.094, .031, .031, -.004),
                      (1.098, .020, .020, -.004), (1.128, .020, .020, -.002), (1.132, .031, .031, -.002), (1.154, .031, .031, 0),
                      (1.158, .020, .020, 0), (1.21, .020, .020, 0)], seg=8, color=BONE, colors=[BONE3, BONE3, BONE, BONE3, BONE3, BONE3, BONE, BONE3, BONE3]))

    for s in (-1, 1):
        A(tube_x("sleeve" + side(s), s, [(.085, .058, .062), (.15, .063, .065), (.25, .056, .057), (.353, .052, .052), (.44, .050, .050)], color=RED,
                 cap_colors=[RED2, RED2]))
        b = "ArmLower_" + side(s)
        A(tube_x("cuff" + side(s), s, [(.405, .058, .058), (.420, .074, .074), (.492, .079, .079), (.506, .080, .080), (.506, .050, .050)],
                 colors=[RED2, RED2, GOLD, DARK], cap_colors=[RED2, DARK], bone=b))
        A(ball("cuffbtn" + side(s), .012, (s * .455, .074, 1.02), GOLD, bone=b, scale=(1, .6, 1)))
        # mao de osso: palma + 4 dedos + polegar
        A(tube_x("wrist" + side(s), s, [(.47, .018, .018), (.525, .018, .018)], seg=6, color=BONE3))
        A(tube_x("palm" + side(s), s, [(.515, .026, .020), (.535, .036, .022), (.572, .036, .020), (.580, .030, .015)], color=BONE))
        for i, y in enumerate((-.027, -.009, .009, .027)):
            A(box(f"fing{i}" + side(s), (.052 - abs(i - 1.5) * .006, .0125, .0125), (s * (.598 - abs(i - 1.5) * .003), y, .998), BONE, rot=(0, 0, s * (i - 1.5) * 5)))
        A(box("thumbb" + side(s), (.040, .013, .013), (s * .552, .048, .996), BONE, rot=(0, 0, s * 50)))
        # calcas e botas de cano dobrado
        A(tube_z("pant" + side(s), [(.24, .052, .054), (.32, .056, .058), (.42, .058, .060)], cx=s * .062, seg=8, color=PANT))
        A(tube_z("boot" + side(s), [(.04, .050, .054, .004), (.14, .053, .056, 0), (.235, .057, .060, 0)], cx=s * .062, seg=8, color=BLK))
        A(tube_z("bootcuff" + side(s), [(.205, .060, .063), (.222, .076, .079), (.282, .082, .085), (.288, .060, .062)], cx=s * .062, seg=8,
                 colors=[BLK3, BLK3, BLK2], cap_colors=[BLK3, BLK2], bone="LegLower_" + side(s)))
        A(tube_y("bootf" + side(s), [(-.066, .042, .032, .036), (-.02, .056, .048, .050), (.08, .058, .044, .046), (.155, .054, .034, .036),
                                    (.200, .036, .020, .024)], cx=s * .062,
                 paint=lambda c, n, b_: BLK2 if n.z < -.5 or c.z < .015 else BLK))
        A(box("bootbk" + side(s), (.046, .014, .036), (s * .062, .118, .068), GOLD, bone="Foot_" + side(s), rot=(62, 0, 0)))

    # ---- caveira
    SK = [(1.203, .058, .060, .030), (1.232, .070, .074, .022), (1.256, .092, .088, .012), (1.30, .101, .098, .004), (1.35, .097, .097, .0),
          (1.385, .068, .072, -.002), (1.400, .030, .032, -.002)]
    def skull_paint(c, n, b):
        if b == -1:
            return BLK2
        return BONE2 if c.z < 1.245 else BONE
    A(tube_z("skull", SK, seg=10, paint=skull_paint, bone="Head"))
    def sky(x, z):
        rx, ry, cy = prof(SK, z)
        return surf_y(x, rx, ry, cy)
    ez = 1.281
    for s in (-1, 1):
        A(ball("socket" + side(s), .035, (s * .041, sky(.041, ez) - .006, ez - .002), BLK2, bone="Head", kind="sphere", segments=8, rings=4,
               rot=(90, 0, 0), scale=(1.0, 1.05, .42)))
    # luzinha verde no olho vazio (osso Eye_L: pisca junto) e tapa-olho no outro
    gy = sky(.041, ez) + .004
    A(ball("glow", .0135, (-.041, gy, ez - .002), "#62ff0d", bone="Eye_L", mat="glow", kind="sphere", segments=6, rings=4, rot=(90, 0, 0)))
    A(cyl("patch", .039, .014, (.041, sky(.041, ez) + .006, ez - .002), BLK2, bone="Head", rot=(90, 0, 0), seg=8, scale=(1, 1.08, 1)))
    MS = Matrix.Translation((0, 0, 1.302)) @ Matrix.Rotation(math.radians(20), 4, 'Y') @ Matrix.Translation((0, 0, -1.302))
    A(loft("strap", xform([ring_z(1.294, .105, .102, 0, .004, 10), ring_z(1.310, .105, .102, 0, .004, 10)], MS), color=BLK2, caps=(False, False), bone="Head"))
    # buraco do nariz
    ny = sky(0, 1.245)
    A(loft("nosehole", [[Vector((-.015, ny - .012, 1.228)), Vector((.015, ny - .012, 1.228)), Vector((0, ny - .012, 1.262))],
                        [Vector((-.013, ny + .003, 1.230)), Vector((.013, ny + .003, 1.230)), Vector((0, ny + .003, 1.258))]], color=BLK2, bone="Head"))
    # dentes de cima (MouthUpper), fundo escuro (Head), mandibula + dentes de baixo (MouthLower)
    A(tube_z("mouth_in", [(1.135, .034, .034, .030), (1.205, .050, .052, .030)], seg=8, color=BLK2, bone="Head"))
    for i in range(6):
        x = -.035 + .014 * i
        y = surf_y(x, .058, .060, .030)
        A(box(f"toothU{i}", (.0118, .012, .021), (x, y - .003, 1.2015), "#ffffff", bone="MouthUpper", rot=(0, 0, -math.degrees(math.atan2(x, .06)) * .8)))
    J = [(1.122, .038, .040, .040), (1.142, .056, .056, .034), (1.183, .065, .065, .030)]
    A(tube_z("jaw", J, seg=10, colors=[BONE3, BONE2], cap_colors=[BONE3, BLK2], bone="MouthLower"))
    for i in range(5):
        x = -.028 + .014 * i
        y = surf_y(x, .065, .065, .030)
        A(box(f"toothL{i}", (.0118, .011, .016), (x, y - .006, 1.186), "#ffffff", bone="MouthLower", rot=(0, 0, -math.degrees(math.atan2(x, .06)) * .8)))

    # ---- tricornio preto com debrum e caveirinha dourados (osso Head)
    M = Matrix.Translation((0, -.004, 1.368)) @ Matrix.Rotation(math.radians(5), 4, 'X')
    A(loft("hat_crown", xform([ring_z(z, r, r * 1.02, 0, 0, seg) for z, r in [(-.012, .104), (.010, .105), (.012, .101), (.062, .092), (.088, .060), (.094, .02)]], M),
           colors=[GOLD, GOLD, BLK, BLK3, BLK3], caps=(False, True), bone="Head"))
    def brim(kr, dz, inner=False):
        out = []
        for i in range(seg):
            a = math.radians(90 + 360 * i / seg)
            c = (1 + math.cos(3 * (a - math.radians(30)))) / 2
            if inner:
                r, z = .098, dz
            else:
                r = (.158 + .092 * c) * kr
                z = (.092 - .084 * c) * (1.0 if kr >= .99 else .78) + dz
            out.append(Vector((r * math.cos(a), r * 1.0 * math.sin(a), z)))
        return out
    A(loft("hat_brim", xform([brim(1, -.006, True), brim(.80, -.008), brim(1.0, -.006), brim(1.012, .008), brim(.86, .010), brim(.70, .012), brim(1, .010, True)], M),
           colors=[BLK2, BLK2, GOLD, GOLD, BLK, BLK], caps=(False, False), bone="Head"))
    # caveirinha dourada com ossos cruzados na aba da frente
    ME = M @ Matrix.Translation((0, .146, .060)) @ Matrix.Rotation(math.radians(-28), 4, 'X')
    def emb(o):
        o.matrix_world = ME @ o.matrix_basis
        return o
    A(emb(ball("emb", .024, (0, .004, .012), GOLD, bone="Head", scale=(1, .5, 1))))
    A(emb(box("emb_jaw", (.024, .012, .016), (0, .004, -.012), GOLD, bone="Head")))
    for s in (-1, 1):
        A(emb(box("emb_eye" + side(s), (.009, .008, .009), (s * .009, .013, .013), BLK2, bone="Head")))
        A(emb(box("emb_x" + side(s), (.078, .007, .011), (0, -.002, .002), GOLD2, bone="Head", rot=(0, s * 38, 0))))
    return P


# ====================================================================== main
NPCS = [("pescadora", pescadora), ("velho_gelo", velho_gelo), ("capitao_caveira", capitao_caveira)]


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    paths = []
    ok_all = True
    for nid, fn in NPCS:
        path = os.path.join(N.ROOT, "assets", "models", f"npc_{nid}.htfm")
        if "so_previa" not in args:
            H.clear_scene()
            objs = fn()
            N.export_npc(nid, objs)
        ok, nt = N.validate(path)
        ok_all = ok_all and ok
        paths.append(path)
    refs = [os.path.join(N.BLENDER_DIR, "ref", "Character.json")]
    labels = ["boneco do jogo", "pescadora", "velho_gelo", "capitao_caveira"]
    N.sheet(os.path.join(N.ROOT, "build", "previews", "qa_npcs_humanos.png"), paths, refs, labels=labels)
    tmp = r"D:\tools\tmp\npch"
    if os.path.isdir(tmp):  # conferencia extra (nao vai para o projeto): pose de teste dos pesos + closes
        N.sheet(os.path.join(tmp, "pose.png"), paths, refs, pose=N.test_pose(), angles=(0, -50))
        for nm, ang in (("h_front", 0), ("h_34", -40), ("h_side", -90), ("h_back", 150)):
            N.sheet(os.path.join(tmp, nm + ".png"), paths, refs, angles=(ang,), cell=(.62, .62), zc=1.29, px=520)
        N.sheet(os.path.join(tmp, "body_f.png"), paths, refs, angles=(-25,), cell=(1.3, 1.15), zc=.56, px=520)
        N.sheet(os.path.join(tmp, "body_b.png"), paths, refs, angles=(155,), cell=(1.3, 1.15), zc=.56, px=520)
    print("[npc] validacao de pesos:", "OK" if ok_all else "FALHOU")


main()
