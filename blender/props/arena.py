"""Pecas da arena portatil de tiro (Arquipelago Perdido / How to Fish).

Quatro modelos estaticos, cada um num .htfm proprio (o C# monta o ringue em volta do ponto escolhido):
  prop_arena_estaca.htfm     estaca de madeira com argola de ferro (marcador M_corda = centro da argola)
  prop_arena_tocha.htfm      poste com braseiro de ferro; a chama e uma parte separada (glow) para piscar
  prop_arena_placa.htfm      portal de entrada com painel escuro liso (marcador M_texto 1 cm a frente do painel)
  prop_arena_barricada.htfm  cobertura: 2 caixotes + barril de polvora com caveira + sacos de areia

Convencoes: 1 unidade = 1 m, origem = chao no centro da base, frente para +Y do Blender, pes descem ate
z -0.15 para aguentar terreno levemente inclinado. Previa: build/previews/prop_arena.png.

Rodar:  blender --background --factory-startup --python blender/props/arena.py [-- --closeups]
"""
import math
import random
import sys
from pathlib import Path

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
BLENDER = HERE.parent
sys.path.insert(0, str(BLENDER))

import bpy  # noqa: E402
from mathutils import Vector, Matrix, Euler  # noqa: E402
import htflib as H  # noqa: E402

ROOT = BLENDER.parent
MODELS = ROOT / "assets" / "models"
PREVIEW = ROOT / "build" / "previews" / "prop_arena.png"
QA = ROOT / "build" / "qa"

V = Vector
sin, cos, tau, rad = math.sin, math.cos, math.tau, math.radians

# ------------------------------------------------------------------ paleta (todas existem em palette.png)
W_DARK = "#5e4237"   # madeira de navio escura
W1 = "#794d28"
W2 = "#875e51"
W3 = "#a86b39"
W4 = "#a87539"
W5 = "#926c5a"
CUT = "#bc9271"      # madeira recem-lascada
CUT2 = "#ebcdc1"
IRON = "#444444"
IRON2 = "#565656"
IRON3 = "#323232"
SOOT = "#221414"
ROPE = "#bca371"
ROPE2 = "#bc9971"
BONE = "#ebdec1"
INK = "#2a2222"
PANEL = "#2a2222"
BRASS = "#cd8748"
RED = "#a83939"
RED2 = "#792828"

GROUND = "#ebd7c1"   # so na previa (areia)


# ------------------------------------------------------------------ mini biblioteca de malha
class Part:
    """Acumula vertices/faces/cores de UMA parte exportada (um objeto do Blender)."""

    def __init__(self, name, mat="default", col="box"):
        self.name, self.mat, self.col = name, mat, col
        self.v, self.f, self.c = [], [], []

    def add(self, verts, faces, cols):
        o = len(self.v)
        self.v.extend(V(p) for p in verts)
        for i, fc in enumerate(faces):
            self.f.append(tuple(o + j for j in fc))
            self.c.append(cols if isinstance(cols, str) else cols[i])

    @property
    def tris(self):
        return sum(len(f) - 2 for f in self.f)

    def build(self):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata([tuple(p) for p in self.v], [], self.f)
        me.update()
        o = H.new_obj(self.name, me, self.mat, self.col)
        cs = self.c
        H.paint(o, lambda p, n, f: cs[f.index])
        return o


def ring(c, r, n, ph=0.0, sx=1.0, sy=1.0):
    """Anel horizontal anti-horario (visto de cima)."""
    c = V(c)
    return [V((c.x + r * sx * cos(ph + tau * j / n), c.y + r * sy * sin(ph + tau * j / n), c.z)) for j in range(n)]


def loft(P, rings, col, cap0=None, cap1=None, apex=None, apex_col=None):
    """Liga aneis (mesmo n, anti-horarios vistos do sentido do loft). col: cor ou col(k, j).
    cap0/cap1: cor da tampa do primeiro/ultimo anel (None = aberto). apex: fecha o ultimo anel em ponta."""
    n = len(rings[0])
    cf = col if callable(col) else (lambda k, j: col)
    verts = [p for r in rings for p in r]
    faces, cols = [], []
    for k in range(len(rings) - 1):
        for j in range(n):
            j2 = (j + 1) % n
            faces.append((k * n + j, k * n + j2, (k + 1) * n + j2, (k + 1) * n + j))
            cols.append(cf(k, j))
    last = (len(rings) - 1) * n
    if cap0:
        faces.append(tuple(reversed(range(n))))
        cols.append(cap0)
    if cap1:
        faces.append(tuple(range(last, last + n)))
        cols.append(cap1)
    if apex is not None:
        a = len(verts)
        verts.append(V(apex))
        af = apex_col if callable(apex_col) else (lambda j: apex_col)
        for j in range(n):
            faces.append((last + j, last + (j + 1) % n, a))
            cols.append(af(j))
    P.add(verts, faces, cols)


def basis(ax):
    ax = V(ax).normalized()
    u = ax.cross(V((0, 1, 0)) if abs(ax.y) < .9 else V((1, 0, 0))).normalized()
    return u, ax.cross(u)


def tube(P, a, b, r, col, r2=None, n=6, cap_a=None, cap_b=None, ph=0.0):
    """Cilindro/cone de a ate b. col: cor ou col(j). r2=0 fecha em ponta."""
    a, b = V(a), V(b)
    u, v = basis(b - a)
    r2 = r if r2 is None else r2
    ra = [a + (u * cos(ph + tau * i / n) + v * sin(ph + tau * i / n)) * r for i in range(n)]
    cf = (lambda k, j: col(j)) if callable(col) else col
    if r2 < 1e-6:
        loft(P, [ra], cf, cap0=cap_a, apex=b, apex_col=col)
    else:
        rb = [b + (u * cos(ph + tau * i / n) + v * sin(ph + tau * i / n)) * r2 for i in range(n)]
        loft(P, [ra, rb], cf, cap0=cap_a, cap1=cap_b)


CUBE_F = [((0, 2, 3, 1), "z-"), ((4, 5, 7, 6), "z+"), ((0, 1, 5, 4), "y-"),
          ((2, 6, 7, 3), "y+"), ((0, 4, 6, 2), "x-"), ((1, 3, 7, 5), "x+")]


def box(P, c, size, col, rot=(0, 0, 0), skip=()):
    """Caixa centrada em c. col: cor ou dict {'z+':..., 'y+':..., '*': padrao}. rot em graus (XYZ)."""
    M = Euler([rad(a) for a in rot]).to_matrix()
    h = [s / 2 for s in size]
    verts = [V(c) + M @ V(((1 if i & 1 else -1) * h[0], (1 if i & 2 else -1) * h[1], (1 if i & 4 else -1) * h[2]))
             for i in range(8)]
    faces, cols = [], []
    for f, key in CUBE_F:
        if key in skip:
            continue
        faces.append(f)
        cols.append(col if isinstance(col, str) else col.get(key, col.get("*")))
    P.add(verts, faces, cols)


def torus(P, c, axis, R, r, col, n=8, m=4, ph=0.0):
    c = V(c)
    ax = V(axis).normalized()
    u, v = basis(ax)
    verts = []
    for i in range(n):
        a = tau * i / n
        d = u * cos(a) + v * sin(a)
        for j in range(m):
            b = ph + tau * j / m
            verts.append(c + d * (R + r * cos(b)) + ax * (r * sin(b)))
    faces, cols = [], []
    for i in range(n):
        for j in range(m):
            i2, j2 = (i + 1) % n, (j + 1) % m
            faces.append((i * m + j, i2 * m + j, i2 * m + j2, i * m + j2))
            cols.append(col(i, j) if callable(col) else col)
    P.add(verts, faces, cols)


class Plane:
    """Plano de decoracao: (s, t, d) -> mundo. s = direita de quem olha de frente, t = cima, d = para fora."""

    def __init__(self, o, right, up):
        self.o, self.r, self.u = V(o), V(right).normalized(), V(up).normalized()
        self.n = self.r.cross(self.u).normalized()

    def __call__(self, s, t, d=0.0):
        return self.o + self.r * s + self.u * t + self.n * d


def area2(pts):
    return sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))


def slab(P, F, pts, d0, d1, side, front, back=None, chamfer=0.0, bevel=None):
    """Extruda o poligono 2D pts (plano F) de d0 a d1. chamfer: chanfro na face da frente."""
    pts = list(pts)
    if area2(pts) < 0:
        pts.reverse()
    rings = [[F(s, t, d0) for s, t in pts]]
    if chamfer > 0:
        cs = sum(p[0] for p in pts) / len(pts)
        ct = sum(p[1] for p in pts) / len(pts)
        rings.append([F(s, t, d1 - chamfer) for s, t in pts])
        inner = []
        for s, t in pts:
            dx, dy = s - cs, t - ct
            k = max(0.0, 1 - chamfer / (math.hypot(dx, dy) or 1))
            inner.append((cs + dx * k, ct + dy * k))
        rings.append([F(s, t, d1) for s, t in inner])
        col = (lambda k, j: side if k == 0 else (bevel or side))
    else:
        rings.append([F(s, t, d1) for s, t in pts])
        col = side
    loft(P, rings, col, cap0=back, cap1=front)


def decal(P, F, pts, d, col):
    pts = list(pts)
    if area2(pts) < 0:
        pts.reverse()
    P.add([F(s, t, d) for s, t in pts], [tuple(range(len(pts)))], [col])


def tri2(P, F, a, b, c, col, double=True):
    """Triangulo no plano F (frente +n); double = tambem o verso, com vertices proprios."""
    pts = [a, b, c]
    if area2(pts) < 0:
        pts.reverse()
    P.add([F(s, t) for s, t in pts], [(0, 1, 2)], [col])
    if double:
        P.add([F(s, t) for s, t in pts], [(2, 1, 0)], [col])


# ------------------------------------------------------------------ 1. estaca
CORDA = V((.01, .183, .95))     # centro da argola (a corda passa aqui, no lado de dentro do ringue)


def estaca():
    P = Part("estaca", "default", "box")
    rnd = random.Random(5)
    n = 6   # vertice em +-X, face plana virada para +Y (onde vai a argola)
    rings = [ring((0, 0, -.15), .105, n), ring((.004, -.002, .62), .108, n), ring((.012, -.006, 1.06), .1, n)]
    tip = []
    for j, (dr, dz) in enumerate(((.012, .05), (-.02, -.06), (.004, .02), (-.012, -.035), (.016, .07), (-.006, -.02))):
        a = tau * j / n         # ponta lascada a machado: lascas de tamanhos bem diferentes
        rr = .056 + dr
        tip.append(V((.016 + rr * cos(a), -.008 + rr * sin(a), 1.15 + dz)))
    rings.append(tip)

    def col(k, j):
        if k == 2:
            return (CUT, W3, CUT2, W3, CUT, W4)[j]
        return W1 if j % 2 else W2
    loft(P, rings, col, apex=(.034, -.02, 1.30), apex_col=lambda j: (CUT2, CUT, W4, CUT, CUT2, CUT)[j])
    # duas farpas que sobraram da machadada
    for j, h in ((2, .13), (5, .09)):
        b = rings[2][j]
        out = V((b.x - .012, b.y + .006, 0)).normalized()
        base = [b + out * .004 + V((cos(a), sin(a), 0)) * .022 for a in (rad(30 + 120 * i) for i in range(3))]
        loft(P, [base], CUT, apex=b + out * .02 + V((0, 0, h)), apex_col=lambda q: (CUT2, CUT, W3)[q])
    # chapa do olhal + argola de ferro (eixo em X: a corda corre ao longo do ringue)
    box(P, (.01, .088, CORDA.z), (.075, .035, .085), IRON3, skip=("y-",))
    torus(P, CORDA, (1, 0, 0), .072, .017, lambda i, j: IRON2 if j == 0 else (IRON if i % 2 else IRON3), n=10, m=3,
          ph=-tau / 6)    # secao triangular com uma face virada para fora
    return [P], [("corda", CORDA, 0.0)]


# ------------------------------------------------------------------ 2. tocha
FLAME_BODY = [(-.15, 0), (.15, 0), (.17, .16), (.1, .3), (-.02, .36), (-.13, .28), (-.17, .14)]
FLAME_BODY_COLS = ["#fff7a1", "#ffcd00", "#ffab00", "#ffcd00", "#ffab00", "#ffab00", "#ffcd00"]
FLAME_TONGUES = [(2, (.19, .44), "#ff7400"), (3, (.03, .66), "#ff8a00"), (4, (-.16, .48), "#ff6700")]


def tocha():
    P = Part("poste", "default", "box")
    G = Part("chama", "glow", "none")
    n = 6
    wood = lambda k, j: W1 if j % 2 else W2
    loft(P, [ring((0, 0, -.15), .08, n), ring((.01, .004, 1.1), .072, n), ring((0, 0, 2.16), .062, n)], wood)
    # pega de corda enrolada
    tube(P, (.006, .002, .9), (.008, .003, 1.24), .086, lambda j: ROPE if j % 2 else ROPE2, n=6, cap_a=ROPE2, cap_b=ROPE)
    # tripe de escoras (pisa em terreno torto)
    for a in (90, 210, 330):
        a = rad(a)
        tube(P, (.03 * cos(a), .03 * sin(a), .62), (.42 * cos(a), .42 * sin(a), -.15), .043,
             lambda j: W3 if j % 2 else W1, n=4)
    # suportes do braseiro
    for a in (30, 150, 270):
        a = rad(a)
        tube(P, (.05 * cos(a), .05 * sin(a), 1.86), (.15 * cos(a), .15 * sin(a), 2.17), .017, IRON3, n=4)
    # braseiro (cesto de ferro): fundo, bojo, borda grossa e parede interna escura
    m, ph = 8, tau / 16
    bowl = [ring((0, 0, 2.10), .09, m, ph), ring((0, 0, 2.20), .19, m, ph), ring((0, 0, 2.38), .235, m, ph),
            ring((0, 0, 2.38), .195, m, ph), ring((0, 0, 2.31), .175, m, ph)]

    def bcol(k, j):
        if k < 2:
            return IRON3 if j % 2 else IRON
        return IRON2 if k == 2 else SOOT
    loft(P, bowl, bcol, cap0=IRON3)
    for a in (45, 135, 225, 315):      # garras na borda
        a = rad(a)
        tube(P, (.215 * cos(a), .215 * sin(a), 2.34), (.285 * cos(a), .285 * sin(a), 2.56), .028, IRON, r2=0, n=4)
    # brasas + chama (2-3 laminas cruzadas, dupla face)
    G.add(ring((0, 0, 2.315), .172, 8, ph), [tuple(range(8))], ["#ff4500"])
    for k, ang in enumerate((0, 60, 120)):
        a = rad(ang)
        F = Plane((0, 0, 2.30), (cos(a), sin(a), 0), (0, 0, 1))
        sy = 1.0 + .08 * k
        flip = -1 if k == 1 else 1
        body = [(s * flip, t * sy) for s, t in FLAME_BODY]
        c = (sum(p[0] for p in body) / len(body), sum(p[1] for p in body) / len(body))
        for i in range(len(body)):
            tri2(G, F, c, body[i], body[(i + 1) % len(body)], FLAME_BODY_COLS[i])
        for i, tip, colr in FLAME_TONGUES:
            tri2(G, F, body[i], (tip[0] * flip, tip[1] * sy), body[(i + 1) % len(body)], colr)
    return [P, G], []


# ------------------------------------------------------------------ 3. placa (portal de entrada)
PX = 1.98                      # eixo dos postes
TEXTO = V((0, .10, 2.6))       # centro da face do painel (y .09) + 1 cm
# garrucha: cano longo (u -.08..44, eixo v .012), coronha curta e curvada para baixo com castao de latao
PISTOL_STOCK = [(.32, -.03), (.32, 0), (-.06, .022), (-.12, .03), (-.17, 0), (-.22, -.08), (-.27, -.15),
                (-.27, -.21), (-.21, -.23), (-.16, -.17), (-.1, -.08), (-.05, -.04)]
PISTOL_HAMMER = [(-.13, .02), (-.09, .02), (-.08, .075), (-.11, .095), (-.14, .065)]
PISTOL_BUTT = [(-.27, -.21), (-.21, -.23), (-.2, -.195), (-.26, -.175)]
SKULL = [(.21, -.04), (.235, .07), (.21, .17), (.13, .245), (0, .27), (-.13, .245), (-.21, .17), (-.235, .07),
         (-.21, -.04), (-.15, -.1), (-.135, -.2), (-.07, -.255), (.07, -.255), (.135, -.2), (.15, -.1)]
EYE = [(-.155, .02), (-.1, -.025), (-.04, .005), (-.035, .07), (-.11, .09), (-.165, .07)]


def pistol(P, F, cs, ct, ang, mirror, d0, sc=.85):
    """Garrucha de pederneira deitada no plano F, cano para ang graus; o meio do cano cai em (cs, ct)."""
    ca, sa = cos(rad(ang)), sin(rad(ang))

    def X(u, v):
        u, v = (u - .18) * sc, v * sc
        s, t = u * ca - v * sa, u * sa + v * ca
        return (cs + (-s if mirror else s), ct + t)
    slab(P, F, [X(*p) for p in PISTOL_STOCK], d0, d0 + .05, W3, CUT)
    slab(P, F, [X(*p) for p in PISTOL_HAMMER], d0 + .01, d0 + .07, IRON, IRON2)
    decal(P, F, [X(*p) for p in PISTOL_BUTT], d0 + .054, BRASS)
    a, b = X(-.08, .012), X(.44, .012)
    tube(P, F(a[0], a[1], d0 + .045), F(b[0], b[1], d0 + .045), .034 * sc, lambda j: "#acacac" if j % 2 else "#888888",
         n=6, cap_b=SOOT)


def plaque(P, F, rx, ry, col):
    """Medalhao escuro (octogono) atras dos enfeites, para destacar de longe."""
    slab(P, F, [(rx * cos(tau * (i + .5) / 8), ry * sin(tau * (i + .5) / 8)) for i in range(8)], -.01, .015, W_DARK, col)


def placa():
    P = Part("placa", "default", "box")
    L = Part("luzes", "glow", "none")
    rnd = random.Random(9)
    for sx in (-1, 1):
        x = sx * PX
        lean = sx * .012
        rings = [ring((x, 0, -.15), .185, 6), ring((x + lean * .5, .004, 1.6), .172, 6), ring((x + lean, 0, 3.04), .162, 6)]
        loft(P, rings, lambda k, j: W1 if j % 2 else W_DARK, apex=(x + lean + sx * .02, .01, 3.2),
             apex_col=lambda j: CUT if j % 2 else W3)
        for z in (2.3, 2.9):            # abracadeiras de ferro prendendo a tabua no poste
            box(P, (sx * 1.95, 0, z), (.47, .35, .08), {"*": IRON3, "z+": IRON})
        for sy in (-1, 1):              # escoras no pe
            tube(P, (x, sy * .06, .85), (x + sx * .03, sy * .62, -.15), .05, lambda j: W3 if j % 2 else W1, n=4)
        # lanterna pendurada num braco de ferro, na frente do poste
        lx, ly = x, .42
        tube(P, (x, .1, 2.0), (x, .45, 2.0), .022, IRON3, n=4)
        tube(P, (lx, ly, 2.0), (lx, ly, 1.9), .012, IRON3, n=4)
        tube(P, (lx, ly, 1.82), (lx, ly, 1.93), .105, IRON, r2=0, n=6, cap_a=IRON3)
        tube(P, (lx, ly, 1.55), (lx, ly, 1.6), .1, IRON3, n=6, cap_a=IRON3, cap_b=IRON3)
        for a in (90, 210, 330):
            a = rad(a)
            bx, by = lx + .083 * cos(a), ly + .083 * sin(a)
            tube(P, (bx, by, 1.6), (bx, by, 1.82), .011, IRON3, n=3)
        tube(L, (lx, ly, 1.6), (lx, ly, 1.82), .068, lambda j: "#ffab00" if j % 2 else "#ffcd00", r2=.078, n=6,
             cap_b="#fff7a1")
    # tabua larga: 3 pranchas de navio + frisos
    zs = [(2.1, 2.435), (2.435, 2.77), (2.77, 3.1)]
    for i, (z0, z1) in enumerate(zs):
        box(P, (rnd.uniform(-.03, .03), rnd.uniform(0, .006), (z0 + z1) / 2),
            (3.72 + rnd.uniform(-.04, 0), .12, z1 - z0 - .004), {"*": (W3, W2, W4)[i], "z+": CUT},
            rot=(0, rnd.uniform(-.5, .5), 0))
    for z in (2.13, 3.065):
        box(P, (0, 0, z), (3.7, .15, .075), W_DARK)
    # painel central escuro e liso (o codigo escreve por cima) + moldura
    box(P, (0, .075, 2.6), (1.96, .03, .72), PANEL, skip=("y-",))
    for zz in (2.99, 2.21):
        box(P, (0, .0825, zz), (2.1, .045, .06), BRASS, skip=("y-",))
    for sx in (-1, 1):
        box(P, (sx * 1.015, .0825, 2.6), (.07, .045, .72), BRASS, skip=("y-",))
    # pistolas cruzadas numa ponta (esquerda de quem chega = +X), caveira de madeira na outra
    F = Plane((1.38, .06, 2.6), (-1, 0, 0), (0, 0, 1))
    plaque(P, F, .34, .37, "#3b3131")
    pistol(P, F, 0, .10, 42, False, .015)
    pistol(P, F, 0, .10, 42, True, .06)
    F = Plane((-1.38, .06, 2.6), (-1, 0, 0), (0, 0, 1))
    plaque(P, F, .34, .37, "#3b3131")
    F = Plane((-1.38, .075, 2.61), (-1, 0, 0), (0, 0, 1))
    slab(P, F, SKULL, 0, .1, W3, BONE, chamfer=.03, bevel=CUT)
    d = .104
    decal(P, F, EYE, d, INK)
    decal(P, F, [(-s, t) for s, t in EYE], d, INK)
    decal(P, F, [(0, -.02), (-.035, -.085), (.035, -.085)], d, INK)
    decal(P, F, [(-.1, -.165), (.1, -.165), (.1, -.145), (-.1, -.145)], d, INK)
    for s in (-.05, 0, .05):
        decal(P, F, [(s - .007, -.215), (s + .007, -.215), (s + .007, -.125), (s - .007, -.125)], d, INK)
    return [P, L], [("texto", TEXTO, 0.0)]


# ------------------------------------------------------------------ 4. barricada
def crate(P, cx, cy, z0, w, d, h, yaw, body, top, band, diag):
    R = Matrix.Rotation(rad(yaw), 3, "Z")
    c = V((cx, cy, z0 + h / 2))
    box(P, c, (w, d, h), {"*": body, "z+": top}, rot=(0, 0, yaw), skip=("z-",))
    lo, hi = max(z0, 0) + .055, z0 + h - .055
    for zz in (lo, hi):
        box(P, (cx, cy, zz), (w + .03, d + .03, .09), band, rot=(0, 0, yaw), skip=("z-",) if zz == lo else ())
    for side in (1, -1):                # tabua diagonal na frente e atras
        F = Plane(c + R @ V((0, side * d / 2, 0)), R @ V((-side, 0, 0)), (0, 0, 1))
        W = w / 2 - .02
        t0, t1 = lo + .05 - c.z, hi - .05 - c.z
        b, bt = .12, .12 * (t1 - t0) / (2 * W)
        slab(P, F, [(-W, t0), (-W + b, t0), (W, t1 - bt), (W, t1), (W - b, t1), (-W, t0 + bt)], 0, .025, band, diag)


def sandbag(P, c, L, W, Hh, yaw, roll=0.0, rnd=None, tone=0):
    """Saco de areia gordo deitado ao longo de x local: secao oitavada achatada (travesseiro), pontas menores."""
    M = Euler((rad(roll), 0, rad(yaw))).to_matrix()
    k8 = 1 / cos(tau / 16)
    sec = [(W / 2 * k8 * cos(tau * (j + .5) / 8), Hh / 2 * k8 * sin(tau * (j + .5) / 8)) for j in range(8)]
    rings = []
    for x, k in ((-L / 2, .72), (0, 1.0), (L / 2, .72)):
        rr = []
        for y, z in sec:
            p = V((x, y * k, z * k - (1 - k) * Hh * .45))
            if rnd:
                p += V((rnd.uniform(-.01, .01), rnd.uniform(-.01, .01), rnd.uniform(-.004, .012) * (z > 0)))
            rr.append(V(c) + M @ p)
        rings.append(rr)
    # lado j: 0 chanfro sup +y, 1 topo, 2 chanfro sup -y, 3 lado -y, 4 chanfro inf, 5 base, 6 chanfro inf, 7 lado +y
    top = ("#bca371", "#bc9971", "#bca371")[tone % 3]
    upper = ("#bc9971", "#bca371", "#bc9971")[tone % 3]
    side = {0: upper, 1: top, 2: upper, 3: "#bc9971", 4: "#877451", 5: "#5e5137", 6: "#877451", 7: "#bc9971"}
    loft(P, rings, lambda k, j: side[j], cap0="#876d51", cap1="#876d51")


def barricada():
    P = Part("barricada", "default", "box")
    rnd = random.Random(21)
    # 2 caixotes empilhados (lado esquerdo de quem olha de tras... = -X)
    crate(P, -.52, 0, -.13, .86, .84, .82, 4, W4, CUT, W1, W2)
    crate(P, -.5, -.03, .69, .66, .64, .6, -11, W3, CUT, W_DARK, W1)
    # barril de polvora vermelho com caveira (face plana virada para +Y)
    bx, by = .27, .04
    m, ph = 8, tau / 16
    prof = [(-.12, .27), (.42, .335), (.95, .27)]
    loft(P, [ring((bx, by, z), r, m, ph) for z, r in prof], lambda k, j: RED if j % 2 else RED2, cap1=W3)

    def r_at(z):
        (z0, r0), (z1, r1) = (prof[0], prof[1]) if z <= prof[1][0] else (prof[1], prof[2])
        return r0 + (r1 - r0) * (z - z0) / (z1 - z0)
    for z0, z1 in ((.02, .09), (.26, .33), (.81, .88)):
        loft(P, [ring((bx, by, z0), r_at(z0) + .012, m, ph), ring((bx, by, z1), r_at(z1) + .012, m, ph)], IRON3)
    tube(P, (bx + .1, by - .06, .94), (bx + .15, by - .09, 1.07), .014, ROPE, n=4, cap_b=SOOT)   # pavio
    a1, a2 = .335 * cos(tau / 16), .27 * cos(tau / 16)
    zc = .6
    F = Plane((bx, by + a1 + (a2 - a1) * (zc - .42) / .53, zc), (-1, 0, 0), (0, a2 - a1, .53))
    decal(P, F, [(s * .44, t * .44 - .005) for s, t in SKULL], .01, BONE)
    for sg in (1, -1):
        decal(P, F, [(sg * s * .44, t * .44 - .005) for s, t in EYE], .014, INK)
    decal(P, F, [(0, -.015), (-.016, -.042), (.016, -.042)], .014, INK)
    # sacos de areia
    # sacos de areia: parede de 2 fileiras + 1 por cima, encostada no barril
    for (x, y, z, yaw, roll), tone in zip(((.79, .2, .005, 3, 0), (.8, -.18, .005, -4, 0), (.77, .15, .195, -6, -3),
                                           (.78, -.14, .195, 5, 3), (.75, .01, .38, 9, 0)), (0, 1, 2, 0, 1)):
        sandbag(P, (x, y, z), .52, .36, .22, yaw, roll, rnd=rnd, tone=tone)
    return [P], []


# ------------------------------------------------------------------ exportacao + previa
def clear_markers():
    for o in list(bpy.data.objects):
        if o.type == "EMPTY" and o.name.startswith("M_"):
            bpy.data.objects.remove(o, do_unlink=True)


def export(fname, make):
    clear_markers()
    parts, markers = make()
    for name, pos, rot in markers:
        H.marker(name, tuple(pos), rot)
    objs = [p.build() for p in parts]
    bpy.context.view_layer.update()
    data = H.export_model(str(MODELS / fname), objects=objs)
    for p in data["parts"]:
        print(f"[arena] {fname:28s} parte {p['name']:10s} {len(p['t']) // 3:4d} tris  mat={p['material']} col={p['collider']}")
    b = data["bounds"]
    print(f"[arena] {fname:28s} bounds min={b['min']} max={b['max']}")
    for k, mk in data["markers"].items():
        print(f"[arena] {fname:28s} marcador {k}: pos={mk['pos']} rotY={mk['rotY']}")
    clear_markers()
    return objs


def scene_look():
    sc = bpy.context.scene
    if sc.world is None:
        sc.world = bpy.data.worlds.new("w")
    sc.world.color = (0.42, 0.6, 0.76)
    sh = sc.display.shading
    sh.studio_light = "paint.sl"          # mesma luz das previas das ilhas
    sh.show_specular_highlight = False
    sh.show_backface_culling = True       # o jogo descarta o verso: confere o sentido das faces
    sc.display.light_direction = (0.577, 0.577, 0.577)


def preview(pieces, closeups=False):
    off = {"estaca": (5.3, 1.4, 0), "tocha": (3.8, .7, 0), "placa": (0, 0, 0), "barricada": (-4.1, .8, 0)}
    for key, objs in pieces.items():
        for o in objs:
            o.location = off[key]
    # arco de 6 estacas do ringue (raio 16 m, a cada 3 m) ligadas por corda
    est = pieces["estaca"][0]
    C, R = V((0, 9.2, 0)), 16.0
    cords = []
    for k in range(6):
        a = (k - 2.5) * 3.0 / R
        p = C + V((R * sin(a), -R * cos(a), 0))
        d = (C - p).normalized()
        phi = math.atan2(-d.x, d.y)
        o = est.copy()
        o.name = f"_dbg_estaca_{k}"
        bpy.context.scene.collection.objects.link(o)
        o.location, o.rotation_euler = p, (0, 0, phi)
        cords.append(p + Matrix.Rotation(phi, 3, "Z") @ CORDA)
    D = Part("_dbg_cordas", "default", "none")
    for a, b in zip(cords, cords[1:]):
        pts = [a.lerp(b, t) - V((0, 0, .5 * t * (1 - t))) for t in (0, .25, .5, .75, 1)]
        for p, q in zip(pts, pts[1:]):
            tube(D, p, q, .022, ROPE, n=4)
    D.build()
    G = Part("_dbg_chao", "default", "none")
    G.add(ring((0, -2, 0), 30, 32), [tuple(range(32))], [GROUND])
    G.build()
    scene_look()
    bpy.context.view_layer.update()
    H.render_preview(str(PREVIEW), (0, -1.9, 1.0), 13.0, 24, 80, size=(1600, 1000), lens=32, water=False)
    if closeups:
        QA.mkdir(parents=True, exist_ok=True)
        for key, dist, z, az in (("estaca", 3.2, .8, 62), ("tocha", 4.6, 1.5, 62), ("placa", 7.5, 1.9, 70),
                                 ("barricada", 4.6, .7, 62)):
            t = V(off[key]) + V((0, 0, z))
            H.render_preview(str(QA / f"arena_{key}.png"), tuple(t), dist, 18, az, size=(1100, 800), lens=35, water=False)
            H.render_preview(str(QA / f"arena_{key}_back.png"), tuple(t), dist, 22, az + 180, size=(1100, 800), lens=35,
                             water=False)


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    H.clear_scene()
    pieces = {
        "estaca": export("prop_arena_estaca.htfm", estaca),
        "tocha": export("prop_arena_tocha.htfm", tocha),
        "placa": export("prop_arena_placa.htfm", placa),
        "barricada": export("prop_arena_barricada.htfm", barricada),
    }
    if "--no-preview" not in argv:
        preview(pieces, closeups="--closeups" in argv)
