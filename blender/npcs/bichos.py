"""NPCs bichos do Arquipelago Perdido: siri, pinguim, papagaio (compradores de peixe).
Uso: blender --background --factory-startup --python bichos.py [-- siri pinguim papagaio] [-- nodebug]
Saida: assets/models/npc_<id>.htfm e build/previews/qa_npcs_bichos.png.
Blender: frente = +Y, Z para cima, direita do boneco (ossos _R) = +X; T-pose igual ao Character do jogo.
"""
import bpy, math, os, sys
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import npclib_bichos as N
H = N.H
from npclib_bichos import lathe, tube, ell, ico, box, slab, feather, arc_shell, with_mirror, front, rot_about

def seg_index(c, segs):
    """Coluna da face num lathe (face k fica centrada no angulo k*360/segs; frente = 90 graus)."""
    return int(round(((math.atan2(c.y, c.x) + 2 * math.pi) % (2 * math.pi)) / (2 * math.pi / segs))) % segs

# =============================================================== SIRI
def siri():
    OR, OR2, OR3 = "#f0701c", "#d2551a", "#a83c14"
    CREAM, CREAM2 = "#f6dca8", "#e0b878"
    WHITE, GREY = "#f4f4f4", "#cfd3d6"
    DARK, BLUE = "#3a1c14", "#2f6fb0"
    objs = []
    # --- carapaca = "cabeca" larga (osso Head), com espinhos laterais
    def shell_col(c, n, f):
        if n.y > 0.25 and c.z < 1.24 and abs(c.x) < 0.30:
            return CREAM if c.z > 1.1 else CREAM2
        if n.z < -0.5:
            return CREAM2
        if n.z > 0.75:
            return OR2
        return OR
    shell = lathe("shell", [(1.00, .085, .075, .075), (1.045, .20, .125, .12), (1.11, .315, .155, .15), (1.195, .385, .165, .17),
                            (1.275, .355, .15, .16), (1.335, .245, .115, .125), (1.37, .11, .06, .07)], segs=16, color=shell_col, bone="Head")
    objs.append(shell)
    sp = []
    for (x, z, L, ang) in ((0.375, 1.205, 0.13, 10), (0.34, 1.285, 0.075, 38), (0.315, 1.12, 0.06, -25)):
        a = math.radians(ang)
        sp.append(tube("spine", [(x - 0.03, 0, z), (x + L * math.cos(a), 0, z + L * math.sin(a))], [(.045, .04), .004], segs=6, color=OR2, bone="Head"))
    # pintas escuras nas costas da carapaca
    for (x, y, z, r) in ((0.13, -0.148, 1.25, .04), (0.24, -0.118, 1.19, .03), (0.05, -0.165, 1.16, .028)):
        sp.append(ell("spot", (x, y, z), (r, .012, r * 0.8), segs=6, rings=4, color=OR3, bone="Head"))
    objs += with_mirror(sp)
    # --- olhos em pedunculo (giram em torno do osso Eye_*, que fica logo abaixo)
    ey = [tube("stalk", [(0.08, 0.085, 1.32), (0.083, 0.088, 1.43)], [.024, .018], segs=6, color=OR, bone="Eye_R"),
          ell("eyeball", (0.085, 0.095, 1.46), (.054, .05, .057), segs=10, rings=6, color=WHITE, bone="Eye_R"),
          ell("pupil", (0.085, 0.136, 1.462), (.027, .018, .031), segs=8, rings=4, color="#101010", bone="Eye_R")]
    objs += with_mirror(ey)
    # --- boca: placa de cima (MouthUpper) e mandibula (MouthLower, gira em X)
    objs.append(box("mouth_up", (0, 0.158, 1.19), (.13, .035, .03), color=OR3, bone="MouthUpper", bevel=0.008, rot=(-8, 0, 0)))
    objs.append(box("mouth_gap", (0, 0.152, 1.168), (.10, .02, .03), color=DARK, bone="MouthUpper"))
    objs.append(box("mouth_low", (0, 0.154, 1.142), (.11, .04, .036), color=OR2, bone="MouthLower", bevel=0.01, rot=(6, 0, 0)))
    for x in (-0.03, 0.03):
        objs.append(box("mand", (x, 0.172, 1.158), (.035, .02, .03), color=CREAM, bone="MouthLower", bevel=0.006))
    # bochechas
    objs += with_mirror([ell("cheek", (0.15, 0.135, 1.165), (.04, .015, .025), segs=8, rings=4, color="#ff8f6a", bone="Head")])
    # --- tronco estreito (os bracos descem rente a ele) + avental branco
    def torso_col(c, n, f):
        return CREAM if (front(c, 0, 62) and c.z > 0.5) else OR
    objs.append(lathe("torso", [(0.42, .085, .075, .075), (0.47, .135, .11, .11), (0.62, .15, .125, .12), (0.82, .145, .12, .115),
                                (0.96, .125, .105, .10), (1.03, .09, .08, .08)], segs=12, color=torso_col, bone="Body"))
    objs.append(arc_shell("apron_skirt", [(0.40, 8, 172, .185, .175), (0.50, 8, 172, .175, .16), (0.66, 10, 170, .168, .145),
                                          (0.775, 14, 166, .162, .138)], n=10, thick=0.014, color=WHITE, bone="Body"))
    objs.append(arc_shell("apron_bib", [(0.775, 52, 128, .162, .138), (0.90, 54, 126, .152, .128), (0.985, 58, 122, .135, .115)],
                          n=5, thick=0.014, color=WHITE, bone="Body"))
    objs.append(lathe("apron_band", [(0.755, .158, .132, .127), (0.765, .166, .142, .134), (0.80, .164, .14, .132), (0.81, .156, .13, .125)],
                      segs=12, color=GREY, bone="Body"))
    for s in (-1, 1):   # laco atras
        objs.append(box("bow", (s * 0.045, -0.145, 0.785), (.075, .03, .05), color=WHITE, bone="Body", bevel=0.008, rot=(0, s * 20, 0)))
        objs.append(box("bow_tail", (s * 0.03, -0.142, 0.70), (.028, .014, .13), color=WHITE, bone="Body", rot=(0, s * 12, 0)))
        objs.append(tube("strap", [(s * 0.085, 0.118, 0.975), (s * 0.075, 0.105, 1.03)], [(.014, .008), (.014, .008)], segs=4, color=GREY, bone="Body"))
    objs.append(box("pocket", (0.0, 0.165, 0.60), (.13, .02, .085), color=GREY, bone="Body", bevel=0.006, rot=(-4, 0, 0)))
    objs.append(feather("pocket_fish", (-0.02, 0.172, 0.615), (0.4, 0, 1), (0, 1, 0), 0.11, 0.05, 0.012, color=BLUE, bone="Body"))
    # --- bracos e garras enormes (direita; espelha)
    def claw_col(c, n, f):
        if abs(c.x) > 0.905:
            return DARK
        return CREAM if n.z < -0.45 else OR
    def finger_col(lo):
        def fn(c, n, f):
            if abs(c.x) > 0.90:
                return DARK
            inner = n.z < -0.35 if not lo else n.z > 0.35
            return CREAM if inner else (OR if not lo else OR2)
        return fn
    arm = [tube("arm_up", [(0.115, 0, 1.0), (0.24, 0, 1.0), (0.35, 0, 1.0)], [.04, .047, .04], segs=7, color=OR, bone="ArmUpper_R"),
           ico("elbow", (0.353, 0, 1.0), .05, color=OR2, bone="ArmUpper_R"),
           tube("arm_low", [(0.355, 0, 1.0), (0.47, 0, 1.005), (0.575, 0, 1.01)], [.04, .056, .05], segs=7, color=OR, bone="ArmLower_R"),
           ell("palm", (0.70, 0, 1.03), (.135, .078, .105), segs=10, rings=6, color=claw_col, bone="Hand_R"),
           tube("finger_up", [(0.74, 0, 1.075), (0.85, 0, 1.118), (0.93, 0, 1.105), (0.99, 0, 1.055)],
                [(.058, .05), (.05, .043), (.036, .03), (.006, .006)], segs=8, color=finger_col(False), bone="Hand_R"),
           tube("finger_lo", [(0.74, 0, 0.99), (0.84, 0, 0.952), (0.915, 0, 0.965), (0.965, 0, 1.012)],
                [(.05, .04), (.042, .032), (.03, .025), (.006, .006)], segs=8, color=finger_col(True), bone="Hand_R")]
    for x in (0.80, 0.86):  # dentes da pinca
        arm.append(box("claw_tooth", (x, 0, 1.062 - (x - 0.8) * 0.1), (.03, .035, .03), color=CREAM, bone="Hand_R", rot=(0, 45, 0)))
    objs += with_mirror(arm)
    # --- pernas (2 principais nos ossos de perna) + patinhas extras presas ao quadril
    leg = [tube("leg_up", [(0.07, 0, 0.49), (0.085, 0.005, 0.38), (0.09, 0, 0.265)], [.05, .055, .04], segs=7, color=OR, bone="LegUpper_R"),
           ico("knee", (0.09, 0, 0.26), .046, color=OR2, bone="LegUpper_R"),
           tube("leg_low", [(0.09, 0, 0.26), (0.095, 0, 0.15), (0.095, 0, 0.045)], [.036, .042, .03], segs=7, color=OR, bone="LegLower_R"),
           tube("foot", [(0.095, -0.045, 0.04), (0.097, 0.05, 0.036), (0.10, 0.13, 0.022), (0.103, 0.185, 0.006)],
                [(.038, .034), (.042, .034), (.028, .02), (.005, .004)], segs=7,
                color=lambda c, n, f: DARK if c.y > 0.13 else OR2, bone="Foot_R")]
    for i, (y, zz, s) in enumerate(((-0.02, 0.50, 1.0), (-0.075, 0.455, 0.85))):
        x0 = 0.11
        k = (x0 + 0.17 * s, y - 0.03, zz + 0.06 * s)
        leg.append(tube("legx_a", [(x0, y, zz), k], [.032 * s, .028 * s], segs=6, color=OR, bone="Body"))
        leg.append(ico("legx_k", k, .034 * s, color=OR2, bone="Body"))
        leg.append(tube("legx_b", [k, (k[0] + 0.07 * s, k[1] - 0.02, k[2] - 0.13 * s), (k[0] + 0.085 * s, k[1] - 0.03, k[2] - 0.25 * s)],
                        [.028 * s, .022 * s, .004], segs=6, color=lambda c, n, f, zc=k[2] - 0.17 * s: DARK if c.z < zc else OR, bone="Body"))
    objs += with_mirror(leg)
    return objs

# =============================================================== PINGUIM
def pinguim():
    NAVY, NAVY2 = "#1c2a44", "#2c4266"
    WHITE, YEL = "#f4f4f4", "#ffd95a"
    ORG, ORG2 = "#ff9a1c", "#e0701a"
    RED, CRM = "#d42a2a", "#f6efe0"
    BROWN, BROWN2, GOLD = "#8a5a32", "#6b4226", "#f2c230"
    objs = []
    def body_col(c, n, f):
        k = seg_index(c, 14)
        if 0.13 < c.z < 1.0 and (2 <= k <= 5 or (c.z < 0.8 and k in (1, 6))):
            return YEL if c.z > 0.9 else WHITE
        return NAVY2 if (n.z > 0.6) else NAVY
    objs.append(lathe("body", [(0.085, .10, .10, .09), (0.13, .19, .19, .17), (0.25, .25, .255, .22), (0.41, .275, .285, .235),
                               (0.58, .262, .275, .225), (0.74, .222, .235, .195), (0.88, .178, .185, .16), (1.0, .145, .145, .135),
                               (1.08, .125, .12, .115)], segs=14, color=body_col, bone="Body"))
    objs.append(tube("tail", [(0, -0.19, 0.23), (0, -0.30, 0.16), (0, -0.36, 0.14)], [(.08, .045), (.05, .025), (.006, .005)], segs=6, color=NAVY, bone="Body"))
    # cabeca
    def head_col(c, n, f):
        if front(c, 0, 58) and 1.13 < c.z < 1.325:
            return WHITE
        return NAVY2 if n.z > 0.7 else NAVY
    objs.append(lathe("head", [(1.05, .105, .095, .10), (1.115, .15, .12, .14), (1.20, .168, .132, .152), (1.28, .162, .128, .15),
                               (1.35, .125, .10, .115), (1.39, .06, .05, .055)], segs=14, color=head_col, bone="Head"))
    ey = [ell("eye", (0.062, 0.108, 1.281), (.03, .028, .034), segs=8, rings=5, color="#101010", bone="Eye_R"),
          box("glint", (0.07, 0.132, 1.295), (.012, .008, .012), color=WHITE, bone="Eye_R"),
          ell("cheek", (0.108, 0.098, 1.215), (.03, .012, .02), segs=8, rings=4, color="#ff9c9c", bone="Head")]
    objs += with_mirror(ey)
    # bico em duas partes
    objs.append(tube("beak_up", [(0, 0.10, 1.238), (0, 0.175, 1.234), (0, 0.255, 1.216)], [(.058, .028), (.042, .023), (.006, .005)], segs=8,
                     color=lambda c, n, f: ORG2 if c.y > 0.215 else ORG, bone="MouthUpper"))
    objs.append(tube("beak_low", [(0, 0.10, 1.200), (0, 0.165, 1.198), (0, 0.222, 1.204)], [(.05, .02), (.036, .015), (.005, .004)], segs=8,
                     color=ORG2, bone="MouthLower"))
    # cachecol listrado
    S = 14
    stripes = lambda c, n, f: RED if seg_index(c, S) % 2 == 0 else CRM
    objs.append(lathe("scarf", [(0.985, .165, .16, .15), (1.01, .198, .19, .178), (1.075, .198, .19, .178), (1.105, .16, .15, .145)],
                      segs=S, color=stripes, bone="Body"))
    band = lambda c, n, f: RED if int((1.06 - c.z) / 0.055) % 2 == 0 else CRM
    objs.append(tube("scarf_knot", [(0.10, 0.165, 1.075), (0.125, 0.205, 1.03)], [(.05, .03), (.055, .035)], segs=6, color=RED, bone="Body"))
    objs.append(tube("scarf_end", [(0.125, 0.20, 1.06), (0.14, 0.235, 1.005), (0.15, 0.262, 0.95), (0.155, 0.283, 0.895), (0.158, 0.298, 0.84),
                                   (0.16, 0.308, 0.785)], [(.05, .016)] * 5 + [(.056, .016)], segs=4, color=band, bone="Body"))
    for dx in (-0.036, 0.0, 0.036):
        objs.append(box("fringe", (0.16 + dx, 0.31, 0.765), (.02, .014, .05), color=CRM, bone="Body"))
    # nadadeiras (mistura suave nos ossos do braco); finas em Z: de pe, o lado de cima vira o lado de fora
    fl = tube("flipper", [(0.115, 0, 1.01), (0.21, 0, 1.025), (0.353, 0, 1.03), (0.49, 0, 1.025), (0.60, 0, 1.015), (0.66, 0, 1.008)],
              [(.055, .04), (.092, .045), (.10, .04), (.09, .032), (.06, .024), (.012, .008)], segs=8,
              color=lambda c, n, f: WHITE if n.z < -0.3 else NAVY, bone="arm_R")
    rot_about(fl, (0.10, 0, 1.0), 'Y', -15)   # levemente erguida: com o braco abaixado ela abre para fora do corpo gordo
    objs += with_mirror([fl])
    # bolsa de comerciante a tiracolo
    objs.append(arc_shell("strap", [(z, 45 + (0.98 - z) * 150, 62 + (0.98 - z) * 150, rx + .012, ry + .012) for z, rx, ry in
                                    ((0.98, .153, .152), (0.88, .182, .188), (0.74, .226, .238), (0.58, .265, .278), (0.46, .276, .286))],
                          n=1, thick=0.012, color=BROWN2, bone="Body"))
    objs.append(box("bag", (-0.262, 0.105, 0.43), (.07, .17, .15), color=BROWN, bone="Body", bevel=0.015, rot=(0, 0, -22)))
    objs.append(box("bag_flap", (-0.292, 0.117, 0.475), (.02, .18, .075), color=BROWN2, bone="Body", bevel=0.006, rot=(0, 0, -22)))
    objs.append(ico("bag_coin", (-0.303, 0.122, 0.445), .02, color=GOLD, bone="Body"))
    # pernas curtas e pes laranja
    leg = [tube("leg", [(0.10, 0.01, 0.20), (0.105, 0.015, 0.04)], [.058, .05], segs=7, color=ORG2, bone="LegLower_R")]
    foot = [tube("foot", [(0, -0.06, 0.03), (0, 0.04, 0.038), (0, 0.13, 0.03), (0, 0.175, 0.016)],
                 [(.05, .03), (.075, .038), (.09, .028), (.075, .014)], segs=8, color=ORG, bone="Foot_R")]
    for dx in (-0.055, 0.0, 0.055):
        foot.append(tube("toe", [(dx, 0.15, 0.02), (dx * 1.35, 0.235, 0.008)], [(.03, .016), (.006, .004)], segs=5, color=ORG2, bone="Foot_R"))
    for o in foot:
        N.xform(o, Matrix.Translation((0.105, 0.0, 0)) @ Matrix.Rotation(math.radians(-14), 4, 'Z'))
    objs += with_mirror(leg + foot)
    return objs

# =============================================================== PAPAGAIO FANTASMA
def papagaio():
    B1, B2, B3, B4 = "#a1e5ff", "#c1e8eb", "#50b6f0", "#3980a8"   # corpo, barriga, asa, ponta
    B5 = "#50d2f0"
    BEAK, BEAK2 = "#eeeeee", "#71a1bc"
    HAT, HAT2 = "#142d3c", "#285a79"
    GLOW, GLOW2 = "#4fefec", "#a1ffff"
    LEG = "#71adbc"
    objs = []
    def body_col(c, n, f):
        if front(c, 0, 58) and 0.5 < c.z < 1.0:
            return "#ffffff" if c.z > 0.88 else B2
        return B3 if (c.z < 0.5) else B1
    objs.append(lathe("body", [(0.385, .05, .05, .05, -.02), (0.44, .135, .125, .13, -.01), (0.58, .19, .18, .165), (0.74, .195, .185, .155),
                               (0.90, .16, .15, .13), (1.02, .115, .105, .10), (1.09, .09, .085, .085)], segs=12, color=body_col, bone="Body"))
    # rabo de penas longas
    for i, (dx, L, col) in enumerate(((0.0, 0.52, B3), (-0.06, 0.42, B4), (0.06, 0.42, B4))):
        objs.append(feather("tail", (dx * 0.5, -0.12, 0.56 + 0.012 * i), (dx * 1.6, -0.52, -1), (0, -1, 0.5), L, 0.095, 0.018, color=col, bone="Body",
                            tip=(GLOW2 if i == 0 else B5)))
    # cabeca
    def head_col(c, n, f):
        if front(c, 0, 62) and 1.19 < c.z < 1.34:
            return "#ffffff"
        return B5 if n.z > 0.75 else B1
    objs.append(lathe("head", [(1.055, .09, .085, .085), (1.115, .14, .118, .13), (1.20, .16, .13, .15), (1.29, .152, .125, .145),
                               (1.36, .112, .095, .11), (1.40, .055, .045, .055)], segs=12, color=head_col, bone="Head"))
    ey = [ell("eye", (0.072, 0.102, 1.281), (.036, .032, .04), segs=8, rings=5, color=GLOW, bone="Eye_R", mat="glow"),
          ell("pupil", (0.078, 0.129, 1.283), (.016, .01, .02), segs=6, rings=4, color="#142d3c", bone="Eye_R")]
    objs += with_mirror(ey)
    # bico curvo em duas partes
    objs.append(tube("beak_up", [(0, 0.085, 1.252), (0, 0.165, 1.256), (0, 0.222, 1.228), (0, 0.243, 1.18), (0, 0.232, 1.135)],
                     [(.062, .05), (.052, .046), (.04, .038), (.024, .026), (.004, .004)], segs=8,
                     color=lambda c, n, f: BEAK2 if c.z < 1.185 else BEAK, bone="MouthUpper", up=(0, 0, 1)))
    objs.append(tube("beak_low", [(0, 0.085, 1.19), (0, 0.15, 1.178), (0, 0.192, 1.172)], [(.048, .028), (.038, .022), (.008, .006)], segs=8,
                     color=BEAK2, bone="MouthLower"))
    # crista atras do chapeu
    for i, (dx, ang, L) in enumerate(((0.0, 38, 0.17), (-0.045, 52, 0.13), (0.045, 52, 0.13))):
        a = math.radians(ang)
        objs.append(feather("crest", (dx, -0.07, 1.34), (dx * 1.5, -math.sin(a), math.cos(a)), (0, -math.cos(a), -math.sin(a)), L, 0.06, 0.016,
                            color=B3, bone="Head", tip=B4))
    # chapeuzinho pirata (bicorne) levemente torto
    hat = [lathe("hat_crown", [(1.375, .12, .07, .07), (1.43, .115, .062, .062), (1.47, .085, .045, .045)], segs=10, color=HAT, bone="Head"),
           lathe("hat_band", [(1.376, .13, .10, .10), (1.392, .13, .10, .10)], segs=10, color=GLOW2, bone="Head")]
    prof = [(-.225, 1.41), (-.15, 1.372), (0, 1.36), (.15, 1.372), (.225, 1.41), (.13, 1.485), (0, 1.515), (-.13, 1.485)]
    for s in (1, -1):
        k = 1.0 if s > 0 else 0.9
        fl = slab("hat_flap", [(x * k, s * 0.05, 1.36 + (z - 1.36) * k) for x, z in prof], (0, s * 0.024, 0),
                  color=lambda c, n, f: HAT2 if n.z > 0.3 else HAT, bone="Head")
        rot_about(fl, (0, s * 0.06, 1.37), "X", s * 7)
        hat.append(fl)
    hat += [ico("skull", (0, 0.082, 1.44), .03, color=GLOW2, bone="Head", mat="glow"),
            box("skull_jaw", (0, 0.088, 1.412), (.03, .018, .022), color=GLOW2, bone="Head", mat="glow")]
    for s in (-1, 1):
        b = box("bone", (0, 0.079, 1.432), (.105, .012, .014), color="#eeeeee", bone="Head")
        rot_about(b, (0, 0.079, 1.432), 'Y', s * 32)
        hat.append(b)
    for o in hat:
        rot_about(o, (0, 0, 1.38), 'Y', 7)
        rot_about(o, (0, 0, 1.38), 'X', -5)
    objs += hat
    # asas: braco + penas chatas no plano XY (para tras). De pe com o braco abaixado viram asa fechada ao lado do corpo.
    wing = [tube("wing_arm", [(0.10, 0.0, 1.0), (0.23, 0.005, 1.012), (0.36, 0.01, 1.016), (0.52, 0.01, 1.012), (0.62, 0.0, 1.006)],
                 [(.05, .045), (.06, .045), (.055, .04), (.045, .032), (.02, .016)], segs=7, color=B1, bone="arm_R")]
    nf = 8
    for i in range(nf):
        t = i / (nf - 1)
        x = 0.15 + 0.44 * t
        phi = math.radians(28 + 58 * t ** 1.3)
        L = 0.23 + 0.10 * math.sin(t * 2.4)
        col = B3 if i % 2 == 0 else B5
        wing.append(feather("wfeather", (x, 0.02, 1.012 + 0.004 * (i % 3)), (math.sin(phi), -math.cos(phi), -0.03), (0, 0, 1), L, 0.088, 0.016,
                            color=col, bone="arm_R", tip=(GLOW if i == nf - 1 else B4)))
    for i in range(5):   # coberteiras claras por cima
        t = i / 4
        x = 0.17 + 0.36 * t
        phi = math.radians(30 + 45 * t)
        wing.append(feather("wcovert", (x, 0.03, 1.034), (math.sin(phi), -math.cos(phi), 0), (0, 0, 1), 0.125, 0.085, 0.014, color=B1, bone="arm_R"))
    for o in wing:
        rot_about(o, (0.10, 0, 1.0), 'Y', -10)   # levemente erguida: abaixada, a asa abre para fora do corpo
    objs += with_mirror(wing)
    # perninhas finas
    leg = [tube("thigh", [(0.07, 0, 0.48), (0.075, 0, 0.38), (0.076, 0, 0.29)], [.062, .058, .028], segs=7, color=B3, bone="LegUpper_R"),
           tube("shin", [(0.076, 0, 0.30), (0.078, 0, 0.03)], [.019, .017], segs=6, color=LEG, bone="LegLower_R"),
           ico("ankle", (0.078, 0, 0.028), .026, color=LEG, bone="Foot_R")]
    for (dx, dy) in ((-0.055, 0.10), (0.0, 0.125), (0.055, 0.10), (0.0, -0.075)):
        leg.append(tube("toe", [(0.078, 0, 0.024), (0.078 + dx, dy, 0.012), (0.078 + dx * 1.25, dy * 1.25, 0.004)], [.016, .013, .003], segs=5,
                        color=lambda c, n, f: BEAK2 if (c.x - 0.078) ** 2 + c.y ** 2 > 0.011 else LEG, bone="Foot_R"))
    objs += with_mirror(leg)
    # fogos-fatuos (glow) flutuando
    for (p, r) in (((-0.30, 0.06, 0.60), .032), ((0.31, -0.10, 0.80), .026), ((-0.20, -0.20, 0.36), .02)):
        objs.append(ico("wisp", p, r, color=GLOW, bone="Body", mat="glow"))
    return objs

# =============================================================== principal
BUILDERS = {"siri": siri, "pinguim": pinguim, "papagaio": papagaio}

def sheets(ids, debug=True):
    prev = os.path.join(N.ROOT, "build", "previews")
    R = lambda ax, d: Matrix.Rotation(math.radians(d), 4, ax)
    down = {"ArmUpper_R": R('Y', 72), "ArmUpper_L": R('Y', -72), "ArmLower_R": R('Y', 12), "ArmLower_L": R('Y', -12),
            "MouthLower": R('X', -20), "Eye_L": R('Z', 30), "Eye_R": R('Z', 30), "Head": R('X', 8)}
    wave = {"ArmUpper_R": R('Y', 72), "ArmUpper_L": R('Y', 50), "ArmLower_L": R('Y', 70), "MouthLower": R('X', -20)}
    paths = {i: os.path.join(N.ROOT, "assets", "models", f"npc_{i}.htfm") for i in ids}
    views = [180, 140, 90]
    # ---- folha final: colunas = boneco do jogo + bichos; linhas = frente, 3/4, perfil
    H.clear_scene()
    cols = [("ref", 1.5)] + [(i, {"siri": 2.25}.get(i, 1.6)) for i in ids]
    rowh = 1.72
    x = 0.0
    for name, w in cols:
        objs = N.load_ref("Character") if name == "ref" else N.load_htfm(paths[name])
        for r, ang in enumerate(views):
            N.place(objs, x + w / 2, -r * rowh, ang)
        x += w
    N.render_ortho(os.path.join(prev, "qa_npcs_bichos.png"), (x / 2, -rowh + 0.72), x, 3 * rowh, px_per_m=300)
    if not debug:
        return
    # ---- conferencia (so para o modelador): T-pose x bracos abaixados x aceno, por bicho
    for i in ids:
        H.clear_scene()
        w = 2.3 if i == "siri" else 1.7
        for r, pose in enumerate((None, down, wave)):
            objs = N.load_htfm(paths[i], pose)
            for c, ang in enumerate((180, 140, 90, 0)):
                N.place(objs, c * w + w / 2, -r * rowh, ang)
        N.render_ortho(f"D:/tools/tmp/bichos/dbg_{i}.png", (2 * w, -rowh + 0.72), 4 * w, 3 * rowh, px_per_m=300 if i != "siri" else 220)

if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    debug = "nodebug" not in args
    ids = [a for a in args if a in BUILDERS] or list(BUILDERS)
    summary = {}
    for i in ids:
        H.clear_scene()
        path, tris = N.finalize(i, BUILDERS[i]())
        summary[i] = tris
    sheets(list(BUILDERS), debug)
    print("[npc] RESUMO triangulos:", summary)
