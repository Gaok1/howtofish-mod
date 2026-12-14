"""Maquina de Jackpot de peixe (cassino pirata) do mod Arquipelago Perdido.

Saida:  assets/models/prop_jackpot.htfm  (partes gabinete / lampadas / alavanca / bandeja + marcadores)
Previa: build/previews/prop_jackpot.png
Espaco Blender: origem no chao, no centro da base do gabinete; frente da maquina = +Y; 1 un = 1 m.
Rodar: blender --background --factory-startup --python blender/props/jackpot.py [-- --checks]
"""
import math
import random
import sys
from pathlib import Path

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))

import bpy  # noqa: E402
import bmesh  # noqa: E402
from mathutils import Vector as V, Matrix, Euler  # noqa: E402
import htflib as H  # noqa: E402

ROOT = HERE.parent.parent
OUT = ROOT / "assets" / "models" / "prop_jackpot.htfm"
PREVIEW = ROOT / "build" / "previews" / "prop_jackpot.png"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
# O brief pede alavanca em +X e bandeja em -X. Com a frente em +Y, quem olha a maquina de frente ve +X a sua
# ESQUERDA. MIRROR_X = True espelha tudo (pecas e marcadores) para a alavanca ficar a direita do jogador.
MIRROR_X = "--mirror" in ARGS

sin, cos, pi, tau = math.sin, math.cos, math.pi, math.tau

# ------------------------------------------------------------------ paleta (todas existem em palette.png)
WOOD, WOOD_LT, WOOD_DK = "#5e4237", "#794d28", "#432f28"
GOLD, GOLD_LT, GOLD_DK = "#f0bb50", "#f0d150", "#b37900"
RED, RED_LT, RED_DK = "#a83939", "#f05050", "#792828"
WIN_BACK, WIN_WALL = "#0e142b", "#141c3c"
SIGN = "#141c3c"
BULB, BULB_LT = "#ffee00", "#fff7a1"
STEEL, STEEL_LT, STEEL_DK, IRON = "#bababa", "#dcdcdc", "#888888", "#444444"
PLANK = ["#a86b39", "#bc9271", "#a87539", "#bc9971", "#a86b39"]
TRAY_WALL, TRAY_WALL_TOP = "#795328", "#a87539"
CREAM, INK = "#ffefca", "#3c2614"

USED = set()


def sh(side, top=None, bottom=None, front=None):
    """Cor por normal: topo / base / frente (+Y) / resto."""
    def fn(c, n):
        if n.z > .6:
            return top or side
        if n.z < -.6:
            return bottom or side
        if front and n.y > .6:
            return front
        return side
    return fn


wood = sh(WOOD, WOOD_LT, WOOD_DK)
gold = sh(GOLD, GOLD_LT, GOLD_DK)


# ------------------------------------------------------------------ parte = malha acumulada com cor por face
class Part:
    def __init__(self, name, mat="default", col="none"):
        self.name, self.mat, self.col = name, mat, col
        self.v, self.f, self.c = [], [], []
        self._seed = hash(name) % 1000

    def add(self, bm, color, jit=0.0):
        if jit:
            self._seed += 1
            rnd = random.Random(self._seed)
            for vt in bm.verts:
                vt.co += V((rnd.uniform(-jit, jit), rnd.uniform(-jit, jit), rnd.uniform(-jit, jit)))
        for vt in bm.verts:
            vt.co.z = max(vt.co.z, 0.0)       # nada abaixo do chao
        bm.normal_update()
        bm.verts.index_update()
        o = len(self.v)
        self.v.extend(tuple(vt.co) for vt in bm.verts)
        for fa in bm.faces:
            self.f.append(tuple(o + vt.index for vt in fa.verts))
            c = color if isinstance(color, str) else color(fa.calc_center_median(), fa.normal)
            USED.add(c)
            self.c.append(c)
        bm.free()

    def tris(self):
        return sum(len(f) - 2 for f in self.f)

    def build(self):
        me = bpy.data.meshes.new(self.name)
        if MIRROR_X:
            me.from_pydata([(-x, y, z) for x, y, z in self.v], [], [f[::-1] for f in self.f])
        else:
            me.from_pydata(self.v, [], self.f)
        me.update()
        o = H.new_obj(self.name, me, self.mat, self.col)
        cs = self.c
        H.paint(o, lambda p, n, f: cs[f.index])
        return o


# ------------------------------------------------------------------ primitivas (devolvem bmesh em coordenadas do mundo)
def _sel_edges(bm, which):
    out = []
    for e in bm.edges:
        a, b = e.verts[0].co, e.verts[1].co
        d = (b - a).normalized()
        if which == "all":
            out.append(e)
        elif which == "vert" and abs(d.z) > .9:
            out.append(e)
        elif which == "top" and a.z > 0 and b.z > 0:
            out.append(e)
        elif which == "front" and a.y > 0 and b.y > 0:
            out.append(e)
        elif which == "topfront" and ((a.z > 0 and b.z > 0) or (a.y > 0 and b.y > 0)):
            out.append(e)
    return out


def box(c, s, bevel=0.0, edges="all", rot=None):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for vt in bm.verts:
        vt.co = V((vt.co.x * s[0], vt.co.y * s[1], vt.co.z * s[2]))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=_sel_edges(bm, edges), offset=bevel, segments=1, affect='EDGES', profile=.5)
    M = Matrix.Translation(V(c))
    if rot:
        M = M @ Euler([math.radians(a) for a in rot]).to_matrix().to_4x4()
    bm.transform(M)
    return bm


def span(x0, x1, y0, y1, z0, z1, **kw):
    return box(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), (x1 - x0, y1 - y0, z1 - z0), **kw)


def cyl(a, b, r1, r2=None, n=8, caps=True, phase=None):
    a, b = V(a), V(b)
    d = b - a
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=n, radius1=r1,
                          radius2=r1 if r2 is None else r2, depth=d.length)
    q = V((0, 0, 1)).rotation_difference(d.normalized())
    M = Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4() @ Matrix.Rotation(pi / n if phase is None else phase, 4, 'Z')
    bm.transform(M)
    return bm


def sphere(c, r, seg=8, rings=6, rotz=None):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=1.0)
    rx, ry, rz = (r, r, r) if isinstance(r, (int, float)) else r
    M = Matrix.Translation(V(c)) @ Matrix.Diagonal((rx, ry, rz, 1)) @ Matrix.Rotation(pi / seg if rotz is None else rotz, 4, 'Z')
    bm.transform(M)
    return bm


def bulb(c, r, axis=(0, 1, 0), n=6):
    """Lampadinha: domo de 6 lados (sem base), deitado na superficie ao longo de 'axis'."""
    ax = V(axis).normalized()
    u = ax.cross(V((0, 0, 1)) if abs(ax.z) < .9 else V((1, 0, 0))).normalized()
    w = ax.cross(u)
    c = V(c)
    bm = bmesh.new()
    ring = lambda rr, h: [bm.verts.new(c + ax * h + (u * cos(tau * i / n + pi / 2) + w * sin(tau * i / n + pi / 2)) * rr)
                          for i in range(n)]
    r0, r1 = ring(r * .8, -r * .2), ring(r, r * .45)
    tip = bm.verts.new(c + ax * r * 1.25)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
        bm.faces.new((r1[i], r1[j], tip))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    # domo aberto: garante normais para fora (do centro da base)
    for fa in bm.faces:
        if (fa.calc_center_median() - (c - ax * r)).dot(fa.normal) < 0:
            fa.normal_flip()
    return bm


def frame(outer, inner, y0, y1, ch):
    """Moldura retangular (plano XZ) com chanfro na frente (+Y). outer/inner = (x0, x1, z0, z1)."""
    def rect(r, y, d):
        x0, x1, z0, z1 = r
        return [(x0 + d, y, z0 + d), (x1 - d, y, z0 + d), (x1 - d, y, z1 - d), (x0 + d, y, z1 - d)]
    rings = [rect(outer, y0, 0), rect(outer, y1 - ch, 0), rect(outer, y1, ch),
             rect(inner, y1, -ch), rect(inner, y1 - ch, 0), rect(inner, y0, 0)]
    bm = bmesh.new()
    vs = [[bm.verts.new(p) for p in r] for r in rings]
    for k in range(6):
        A, B = vs[k], vs[(k + 1) % 6]
        for i in range(4):
            j = (i + 1) % 4
            bm.faces.new((A[i], A[j], B[j], B[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def extrude_x(prof, x0, x1):
    """Perfil (y, z) fechado e convexo extrudado em X."""
    bm = bmesh.new()
    A = [bm.verts.new((x0, y, z)) for y, z in prof]
    B = [bm.verts.new((x1, y, z)) for y, z in prof]
    n = len(prof)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((A[i], A[j], B[j], B[i]))
    bm.faces.new(A)
    bm.faces.new(B)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def flat(pts, toward):
    bm = bmesh.new()
    f = bm.faces.new([bm.verts.new(p) for p in pts])
    bm.normal_update()
    if f.normal.dot(V(toward)) < 0:
        f.normal_flip()
    return bm


def arch(yc, half, z0, rise, k=6):
    return [(yc + half * cos(pi * i / k), z0 + rise * sin(pi * i / k)) for i in range(k + 1)]


# ------------------------------------------------------------------ medidas principais (Blender)
Y_FACE = .32                   # face frontal do corpo do meio (onde a janela e recortada)
WIN = (-.40, .40, 1.05, 1.50)  # abertura da janela (x0, x1, z0, z1)
Y_BACK = Y_FACE - .08          # fundo da janela (recuo de 8 cm)
ROLO_Z = (WIN[2] + WIN[3]) / 2
ROLO_Y = Y_FACE - .10
SIGN_P = (-.41, .41, 1.70, 2.05)
Y_SIGN = .39                   # face do painel do letreiro
Y_BET = .334                   # face da faixa da aposta
PIVOT = V((.585, .03, 1.14))   # centro da dobradica da alavanca
LEVER_X, LEVER_TILT = .73, math.radians(15)
TRAY = (-2.78, -.78, -.65, .75)  # tampo util (x0, x1, y0, y1)
TRAY_Z = .45


def build_gabinete():
    G = Part("gabinete", "default", "box")
    # pes grossos com anel dourado
    for sx in (-1, 1):
        for sy in (-1, 1):
            x, y = sx * .42, sy * .285 + .01
            G.add(cyl((x, y, 0), (x, y, .12), .078, .1, n=8), sh(WOOD_DK, WOOD), jit=.004)
            G.add(cyl((x, y, .095), (x, y, .135), .108, n=8, caps=False), gold, jit=.003)
    # rodape + friso
    G.add(span(-.54, .54, -.38, .40, .11, .27, bevel=.025), wood)
    G.add(span(-.556, .556, -.392, .414, .245, .29), gold)
    # corpo de baixo
    G.add(span(-.49, .49, -.36, .34, .27, .83), wood)
    # painel vermelho da frente (placa dourada atras = moldura)
    G.add(span(-.39, .39, .33, .352, .33, .79), gold)
    G.add(span(-.355, .355, .33, .364, .365, .755), sh(RED, RED, RED_DK))
    # dobrao no meio do painel
    G.add(cyl((0, .36, .615), (0, .392, .615), .105, n=8), sh(GOLD, GOLD_LT, GOLD_DK, front=GOLD))
    G.add(cyl((0, .39, .615), (0, .4, .615), .068, n=8), GOLD_LT)
    # bandeja de pagamento (boca escura)
    G.add(span(-.2, .2, .33, .47, .385, .465, bevel=.015, edges="topfront"),
          lambda c, n: WIN_BACK if n.z > .9 and abs(c.x) < .18 and c.y < .455 else gold(c, n))
    # paineis vermelhos das laterais + cantos dourados (corpo de baixo)
    for sx in (-1, 1):
        G.add(span(*sorted((sx * .485, sx * .503)), -.29, .27, .33, .79), gold)
        G.add(span(*sorted((sx * .485, sx * .514)), -.255, .235, .365, .755), sh(RED, RED, RED_DK))
        for y in (.34, -.36):
            G.add(span(sx * .49 - .032, sx * .49 + .032, y - .032, y + .032, .27, .83), gold, jit=.003)
    # paineis das costas (a maquina tambem fica bonita vista de tras)
    for (x, z0b, z1b, yb) in ((.39, .33, .79, -.36), (.40, .96, 1.58, -.35), (.44, 1.71, 2.05, -.36)):
        G.add(span(-x, x, yb - .012, yb + .01, z0b, z1b), gold)
        G.add(span(-x + .035, x - .035, yb - .024, yb + .01, z0b + .03, z1b - .03), sh(RED, RED, RED_DK))
    # prateleira (console) com beirada dourada
    G.add(span(-.53, .53, -.37, .47, .83, .895, bevel=.02), wood)
    G.add(span(-.536, .536, .455, .492, .822, .885), gold)

    # corpo do meio com a janela funda
    z0, z1 = .895, 1.64
    win_wall = lambda side: (lambda c, n: WIN_WALL if side(n) else wood(c, n))
    G.add(span(-.5, .5, -.35, Y_FACE, z0, WIN[2]), win_wall(lambda n: n.z > .6))
    G.add(span(-.5, .5, -.35, Y_FACE, WIN[3], z1), win_wall(lambda n: n.z < -.6))
    G.add(span(WIN[1], .5, -.35, Y_FACE, WIN[2], WIN[3]), win_wall(lambda n: n.x < -.6))
    G.add(span(-.5, WIN[0], -.35, Y_FACE, WIN[2], WIN[3]), win_wall(lambda n: n.x > .6))
    G.add(span(WIN[0], WIN[1], -.35, Y_BACK, WIN[2], WIN[3]), lambda c, n: WIN_BACK if n.y > .6 else WOOD_DK)
    # moldura dourada da janela
    G.add(frame((-.455, .455, 1.0, 1.555), WIN, .30, Y_FACE + .04, .014), gold)
    # faixa da aposta
    G.add(span(-.318, .318, .31, .326, .898, 1.0), gold)
    G.add(span(-.298, .298, .31, Y_BET, .905, .995), SIGN)
    for sx in (-1, 1):
        G.add(span(*sorted((sx * .495, sx * .512)), -.265, .245, .96, 1.58), gold)
        G.add(span(*sorted((sx * .495, sx * .522)), -.235, .215, .99, 1.55), sh(RED, RED, RED_DK))
        for y in (Y_FACE, -.35):
            G.add(span(sx * .5 - .03, sx * .5 + .03, y - .03, y + .03, z0, z1), gold, jit=.003)

    # caixa do letreiro (avanca sobre a janela)
    G.add(span(-.54, .54, -.36, .38, 1.64, 2.12, bevel=.03), wood)
    G.add(span(-.553, .553, -.373, .393, 1.628, 1.676), gold)
    G.add(span(-.553, .553, -.373, .393, 2.088, 2.132), gold)
    G.add(span(SIGN_P[0], SIGN_P[1], .37, Y_SIGN, SIGN_P[2], SIGN_P[3]), SIGN)
    G.add(frame((-.48, .48, 1.646, 2.104), SIGN_P, .37, .42, .015), gold)
    for sx in (-1, 1):
        G.add(span(*sorted((sx * .535, sx * .552)), -.28, .3, 1.71, 2.05), gold)
        G.add(span(*sorted((sx * .535, sx * .562)), -.25, .27, 1.74, 2.02), sh(RED, RED, RED_DK))
        for y in (.38, -.36):
            G.add(span(sx * .54 - .03, sx * .54 + .03, y - .03, y + .03, 1.676, 2.088), gold, jit=.003)

    # tampa de bau (arco) com 2 cintas douradas e fecho
    prof = arch(.01, .385, 2.125, .13)
    G.add(extrude_x(prof, -.55, .55),
          lambda c, n: (WOOD_DK if abs(n.x) > .6 or n.z < -.6 else (WOOD_LT if int((c.y + 1) * 9) % 2 else WOOD)))
    for x in (-.31, .31):
        G.add(extrude_x(arch(.01, .398, 2.118, .143), x - .035, x + .035), gold)
    G.add(span(-.055, .055, .385, .41, 2.11, 2.2, bevel=.012), gold)

    # caveira dourada com ossos cruzados
    S = V((0, .13, 2.345))
    for sgn in (-1, 1):
        a, b = S + V((-.17, -.05, -.12 * sgn)), S + V((.17, -.05, .12 * sgn))
        G.add(cyl(a, b, .022, n=6), sh(GOLD_LT, GOLD_LT, GOLD))
        d = (b - a).normalized()
        perp = V((-d.z, 0, d.x))
        for e in (a, b):
            for s2 in (-1, 1):
                k = e + perp * s2 * .022 - d * .01 * (1 if e is b else -1)
                G.add(cyl(k - V((0, .025, 0)), k + V((0, .025, 0)), .026, n=6), sh(GOLD_LT, GOLD_LT, GOLD), jit=.002)
    G.add(sphere(S, (.088, .078, .082), seg=8, rings=6), sh(GOLD_LT, GOLD_LT, GOLD))
    G.add(span(-.052, .052, S.y - .02, S.y + .062, S.z - .1, S.z - .045, bevel=.012), sh(GOLD_LT, GOLD_LT, GOLD))
    for sx in (-1, 1):
        G.add(cyl(S + V((sx * .035, .045, .0)), S + V((sx * .035, .079, .0)), .025, n=6), INK)
    G.add(cyl(S + V((0, .05, -.035)), S + V((0, .078, -.035)), .012, n=3, phase=pi / 2), INK)
    for i in range(3):
        x = -.03 + .03 * i
        G.add(flat([(x - .006, S.y + .063, S.z - .093), (x + .006, S.y + .063, S.z - .093),
                     (x + .006, S.y + .063, S.z - .058), (x - .006, S.y + .063, S.z - .058)], (0, 1, 0)), INK)
    return G


def build_lampadas():
    L = Part("lampadas", "glow", "none")
    col = sh(BULB, BULB_LT, BULB, front=BULB)
    pts = []
    for x in (-.445, -.222, 0, .222, .445):      # letreiro: linha de cima e de baixo
        pts += [(x, 2.077), (x, 1.673)]
    for z in (1.808, 1.942):                     # letreiro: lados
        pts += [(-.445, z), (.445, z)]
    for x, z in pts:
        L.add(bulb((x, .42, z), .031), lambda c, n: BULB_LT if n.y > .8 else BULB, jit=.002)
    for x in (-.4275, .4275):                    # moldura da janela
        for z in (1.0275, 1.275, 1.5275):
            L.add(bulb((x, Y_FACE + .04, z), .026), lambda c, n: BULB_LT if n.y > .8 else BULB, jit=.002)
    return L


def build_alavanca():
    A = Part("alavanca", "default", "none")
    p = PIVOT
    A.add(span(p.x - .07, p.x + .07, p.y - .09, p.y + .09, p.z - .09, p.z + .09, bevel=.02), sh(IRON, "#666666", IRON))
    A.add(cyl((p.x + .07, p.y, p.z), (.70, p.y, p.z), .08, n=8), gold)
    A.add(cyl((.69, p.y, p.z), (.775, p.y, p.z), .058, n=8), sh(STEEL_DK, STEEL, STEEL_DK))
    d = V((0, sin(LEVER_TILT), cos(LEVER_TILT)))
    base = V((LEVER_X, p.y, p.z))
    A.add(cyl(base - d * .03, base + d * .52, .044, .04, n=8), sh(STEEL, STEEL_LT, STEEL_DK))
    A.add(cyl(base + d * .42, base + d * .5, .058, .05, n=8), gold)
    A.add(sphere(base + d * .6, .122, seg=8, rings=6), lambda cc, n: RED_LT if n.z > -.25 else RED)
    return A


def build_bandeja():
    B = Part("bandeja", "default", "mesh")
    x0, x1, y0, y1 = TRAY
    t = .07                                       # espessura da mureta
    X0, X1, Y0, Y1 = x0 - t, x1 + t, y0 - t, y1 + t
    xc = (x0 + x1) / 2
    # pes grossos
    for x in (X0 + .14, xc, X1 - .14):
        for y in (Y0 + .13, Y1 - .13):
            B.add(cyl((x, y, 0), (x, y, .125), .085, .108, n=8), sh(WOOD_DK, WOOD), jit=.004)
    # bau embaixo: duas tabuas largas + cantos dourados
    bx0, bx1, by0, by1 = X0 + .08, X1 - .08, Y0 + .08, Y1 - .1
    B.add(span(bx0, bx1, by0, by1, .1, .245), sh(WOOD, WOOD_LT, WOOD_DK))
    B.add(span(bx0 - .006, bx1 + .006, by0 - .006, by1 + .006, .245, .37), sh(WOOD_LT, WOOD_LT, WOOD_DK))
    B.add(span(bx0 - .014, bx1 + .014, by0 - .014, by1 + .014, .325, .365), gold)
    for x in (bx0, bx1):
        for y in (by0, by1):
            B.add(span(x - .035, x + .035, y - .035, y + .035, .1, .37), gold, jit=.003)
    # tampo de tabuas (superficie util em z 0.45)
    n = 5
    for i in range(n):
        ya, yb = y0 + (y1 - y0) * i / n, y0 + (y1 - y0) * (i + 1) / n
        B.add(span(x0 - .01, x1 + .01, ya, yb, .37, TRAY_Z), sh(PLANK[i], PLANK[i], WOOD_DK))
    # mureta de 8 cm
    hz = TRAY_Z + .08
    wall = sh(TRAY_WALL, TRAY_WALL_TOP, WOOD_DK)
    B.add(span(X0, X1, y1, Y1, .35, hz), wall, jit=.003)
    B.add(span(X0, X1, Y0, y0, .35, hz), wall, jit=.003)
    B.add(span(X0, x0, y0, y1, .35, hz), wall, jit=.003)
    B.add(span(x1, X1, y0, y1, .35, hz), wall, jit=.003)
    for x in (X0, X1):
        for y in (Y0, Y1):
            B.add(span(x - .05, x + .05, y - .05, y + .05, .34, hz + .025, bevel=.015, edges="top"), gold, jit=.003)
    # mostrador de balanca (relogio de latao) na frente
    dz, dr, yf = .27, .15, Y1
    B.add(span(xc - .12, xc + .12, by1, yf, .12, .35), sh(WOOD_DK, WOOD, WOOD_DK))
    B.add(cyl((xc, yf - .01, dz), (xc, yf + .045, dz), dr, n=10), sh(GOLD, GOLD_LT, GOLD_DK, front=GOLD))
    B.add(cyl((xc, yf + .04, dz), (xc, yf + .05, dz), dr * .8, n=10), CREAM)
    B.add(cyl((xc, yf + .015, dz + dr - .01), (xc, yf + .015, dz + dr + .04), .026, n=6), gold)
    B.add(cyl((xc, yf + .015, dz + dr + .04), (xc, yf + .015, dz + dr + .055), .036, n=6), gold)
    for k in range(9):                            # marcas da escala (arco de cima)
        a = math.radians(200 - 220 * k / 8)
        cx, cz = xc + cos(a) * dr * .62, dz + sin(a) * dr * .62
        ux, uz = cos(a), sin(a)
        ln, wd = (.03 if k % 4 == 0 else .018), .0075
        p = lambda r, s: (cx + ux * r - uz * s, yf + .053, cz + uz * r + ux * s)
        B.add(flat([p(0, -wd), p(ln, -wd), p(ln, wd), p(0, wd)], (0, 1, 0)), INK if k < 8 else RED)
    a = math.radians(55)                          # ponteiro
    ux, uz = cos(a), sin(a)
    B.add(flat([(xc - uz * .012, yf + .057, dz + ux * .012), (xc + ux * dr * .7, yf + .057, dz + uz * dr * .7),
                (xc + uz * .012, yf + .057, dz - ux * .012), (xc - ux * .03, yf + .057, dz - uz * .03)], (0, 1, 0)), RED)
    B.add(cyl((xc, yf + .045, dz), (xc, yf + .066, dz), .016, n=6), gold)
    return B


def place_markers():
    def mk(name, p, rot=0.0):
        x, y, z = p
        H.marker(name, (-x if MIRROR_X else x, y, z), rot)
    # sem espelho: rolo_1 em -X (como o brief). Espelhado: rolo_1 em +X = esquerda de quem olha a maquina.
    for i, x in enumerate((-.27, 0, .27)):
        H.marker(f"rolo_{i + 1}", (-x if MIRROR_X else x, ROLO_Y, ROLO_Z), 0)
    mk("letreiro", (0, Y_SIGN + .01, (SIGN_P[2] + SIGN_P[3]) / 2))
    mk("aposta", (0, Y_BET + .01, .95))
    mk("alavanca", tuple(PIVOT))
    mk("bandeja", ((TRAY[0] + TRAY[1]) / 2, (TRAY[2] + TRAY[3]) / 2, TRAY_Z))
    mk("jogador", (.65, PIVOT.y + .9, 0), 180)


def debug_props():
    objs = []
    gd = sh(GOLD, GOLD_LT, GOLD_DK)
    for i, x in enumerate((-.27, 0, .27)):
        P = Part(f"_dbg_rolo_{i + 1}")
        P.add(cyl((x - .11, ROLO_Y, ROLO_Z), (x + .11, ROLO_Y, ROLO_Z), .15, n=10), lambda c, n: GOLD_LT if n.y > .3 else gd(c, n))
        objs.append(P.build())
    F = Part("_dbg_peixe")
    xc, yc = (TRAY[0] + TRAY[1]) / 2, (TRAY[2] + TRAY[3]) / 2
    yaw = math.radians(-24)
    M = Matrix.Translation((xc + .05, yc, TRAY_Z)) @ Matrix.Rotation(yaw, 4, 'Z')
    body = [box((0, 0, .21), (1.6, .42, .4), bevel=.08), cyl((.8, 0, .2), (1.25, 0, .17), .2, .06, n=6),
            cyl((-.8, 0, .2), (-1.05, 0, .2), .2, .07, n=6), box((-1.12, 0, .26), (.16, .06, .5), rot=(0, 25, 0)),
            box((.05, 0, .48), (.36, .05, .3), rot=(0, 30, 0))]
    for bm in body:
        bm.transform(M)
        F.add(bm, sh("#5094f0", "#71a1bc", "#ebebeb"))
    objs.append(F.build())
    return objs


def nearest_hex(c):
    rgb = H.hexrgb(c)
    best = min(H.palette(), key=lambda p: sum((p[2][i] - rgb[i]) ** 2 for i in range(3)))
    return "#%02x%02x%02x" % tuple(round(v * 255) for v in best[2])


def main():
    H.clear_scene()
    parts = [build_gabinete(), build_lampadas()]
    parts += [build_alavanca(), build_bandeja()]
    objs = [p.build() for p in parts]
    place_markers()
    for c in sorted(USED):
        m = nearest_hex(c)
        if m != c.lower():
            print(f"[jackpot] COR TROCADA {c} -> {m}")
    data = H.export_model(str(OUT), objects=objs)
    for p in data["parts"]:
        print(f"[jackpot] parte {p['name']:9s} {len(p['t']) // 3:5d} tri  mat={p['material']} col={p['collider']}")
    print(f"[jackpot] total {sum(len(p['t']) // 3 for p in data['parts'])} tri; bounds {data['bounds']}")
    for k, m in data["markers"].items():
        print(f"[jackpot] M_{k:9s} pos={m['pos']} rotY={m['rotY']}")
    debug_props()
    bpy.context.view_layer.update()
    H.render_preview(str(PREVIEW), (-.85, .1, 1.12), 5.0, 18, 64, size=(1400, 900), lens=35, water=False)
    if "--checks" in ARGS:
        d = ROOT / "build" / "previews"
        H.render_preview(str(d / "_jackpot_chk_a.png"), (0, .2, 1.35), 3.2, 8, 90, size=(1000, 1000), lens=35, water=False)
        H.render_preview(str(d / "_jackpot_chk_b.png"), (-1.2, .2, .8), 5.0, 22, 120, size=(1200, 800), lens=35, water=False)
        H.render_preview(str(d / "_jackpot_chk_c.png"), (.3, .1, 1.3), 3.6, 12, 20, size=(1000, 1000), lens=35, water=False)
        H.render_preview(str(d / "_jackpot_chk_d.png"), (-.8, 0, 1.0), 5.0, 20, -120, size=(1200, 800), lens=35, water=False)


main()
