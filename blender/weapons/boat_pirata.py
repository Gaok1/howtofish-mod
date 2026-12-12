"""Kit Pirata do barco (visual do motor nivel 4) - mod Arquipelago Perdido.

Rodar: blender --background --factory-startup --python blender/weapons/boat_pirata.py
Espaco: X = comprimento (PROA = -X, popa/motor = +X), Y = largura, Z = para cima (espaco da malha Boat2,
exportado com axis="mesh"). O casco original (blender/ref/Boat2.json) e usado so como fantasma: o costado do kit
e gerado por raycast em volta dele. Nada do kit entra no interior (z 0.3-2.2) exceto o mastro (raio <= 0.15).
"""
import bpy, json, math, os, sys
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
BL = os.path.dirname(HERE)
ROOT = os.path.dirname(BL)
sys.path.insert(0, BL)
import htflib as H

OUT_MODEL = os.path.join(ROOT, "assets", "models", "boat_pirata.htfm")
PREV = os.path.join(ROOT, "build", "previews")
MAST_X = -0.5
Z = Vector((0, 0, 1))

# ---------------------------------------------------------------- cores (todas caem no pixel mais proximo da paleta)
PLANK_A, PLANK_A2 = '#5c3b22', '#523420'
PLANK_B, PLANK_B2 = '#6b4526', '#61401f'
WALE = '#2b1d14'
BOTTOM = '#33291f'
GOLD, GOLD_D = '#f0bb50', '#c9922e'
RED, RED2 = '#9a2f25', '#87281f'
CAP = '#b07a45'
INNER = '#7a5330'
DECK = '#8f6a3c'
MASTC, MASTC2 = '#8a5a30', '#7a4f2a'
IRON, IRON_D = '#374f5e', '#1d282f'
INK = '#111416'
ANCH = '#616f76'
ROPE = '#d6bf99'
IVORY, IVORY_D = '#ebdec1', '#dccbb0'
SAIL1, SAIL2 = '#f0e6cf', '#e4d7ba'
PATCHES = ['#b8956a', '#9aaab0', '#b5604a', '#c9b48c']
LAMP = '#ffd24a'
PANE = '#ffc23a'

# ---------------------------------------------------------------- construtor de malha
class B:
    """Acumula faces com cor. Solidos fechados (begin/end) sao orientados automaticamente para fora;
    faces soltas usam out(pts, cor, direcao)."""

    def __init__(self, name, mat="default", col="none"):
        self.name, self.mat, self.col = name, mat, col
        self.verts, self.faces, self.cols = [], [], []
        self._start = 0

    def raw(self, pts, color):
        s = len(self.verts)
        self.verts.extend([tuple(p) for p in pts])
        self.faces.append(tuple(range(s, s + len(pts))))
        self.cols.append(color)

    def out(self, pts, color, d):
        pts = [Vector(p) for p in pts]
        n = Vector((0, 0, 0))
        for a, b in zip(pts, pts[1:] + pts[:1]):
            n += a.cross(b)
        if n.dot(Vector(d)) < 0:
            pts.reverse()
        self.raw(pts, color)

    def both(self, pts, color):
        self.raw(pts, color)
        self.raw(list(reversed(pts)), color)

    def begin(self):
        self._start = len(self.faces)

    def end(self):
        fs = list(range(self._start, len(self.faces)))
        key = lambda i: tuple(round(c, 5) for c in self.verts[i])
        emap, fkeys = {}, {}
        for fi in fs:
            ks = [key(i) for i in self.faces[fi]]
            fkeys[fi] = ks
            for a, b in zip(ks, ks[1:] + ks[:1]):
                emap.setdefault(frozenset((a, b)), []).append((fi, a, b))
        flip, seen = {}, set()
        for seed in fs:
            if seed in seen:
                continue
            comp, stack = [seed], [seed]
            flip[seed] = False
            seen.add(seed)
            while stack:
                fi = stack.pop()
                ks = fkeys[fi]
                for a, b in zip(ks, ks[1:] + ks[:1]):
                    for fj, a2, b2 in emap[frozenset((a, b))]:
                        if fj == fi or fj in seen:
                            continue
                        flip[fj] = flip[fi] if (a2, b2) == (b, a) else (not flip[fi])
                        seen.add(fj); comp.append(fj); stack.append(fj)
            vol = 0.0
            for fi in comp:
                p = [Vector(self.verts[i]) for i in self.faces[fi]]
                if flip[fi]:
                    p.reverse()
                for k in range(1, len(p) - 1):
                    vol += p[0].dot(p[k].cross(p[k + 1]))
            for fi in comp:
                if flip[fi] != (vol < 0):
                    self.faces[fi] = tuple(reversed(self.faces[fi]))

    # ---- primitivas
    def loft(self, rows, color, caps=True, capcol=None, closed=False):
        cf = color if callable(color) else (lambda k, j: color)
        n = len(rows[0])
        self.begin()
        nr = len(rows)
        for k in range(nr if closed else nr - 1):
            r0, r1 = rows[k], rows[(k + 1) % nr]
            for j in range(n):
                q = [r0[j], r0[(j + 1) % n], r1[(j + 1) % n], r1[j]]
                self.raw(q, cf(k, j))
        if caps and not closed:
            self.raw(list(rows[0]), capcol or cf(0, 0))
            self.raw(list(rows[-1]), capcol or cf(nr - 2, 0))
        self.end()

    def tube(self, pts, radii, color, sides=6, phase=0.0, caps=True, capcol=None, guide=None):
        pts = [Vector(p) for p in pts]
        n = len(pts)
        first = (pts[1] - pts[0]).normalized()
        g = Vector(guide) if guide else (Vector((1, 0, 0)) if abs(first.x) < .85 else Vector((0, 0, 1)))
        rows = []
        for i, (p, r) in enumerate(zip(pts, radii)):
            t = pts[min(i + 1, n - 1)] - pts[max(0, i - 1)]
            t = t.normalized() if t.length > 1e-9 else first
            u = (g - t * g.dot(t)).normalized()
            v = t.cross(u)
            rx, ry = r if isinstance(r, tuple) else (r, r)
            rows.append([p + rx * math.cos(a) * u + ry * math.sin(a) * v
                         for a in [phase + math.tau * j / sides for j in range(sides)]])
            g = u
        cf = color if callable(color) else (lambda k: color)
        self.loft(rows, lambda k, j: cf(k), caps=caps, capcol=capcol)

    def box(self, c, size, color, R=None):
        c = Vector(c)
        R = R or Matrix.Identity(3)
        hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
        P = lambda a, b, d: c + R @ Vector((a * hx, b * hy, d * hz))
        rows = [[P(-1, -1, d), P(1, -1, d), P(1, 1, d), P(-1, 1, d)] for d in (-1, 1)]
        self.loft(rows, color)

    def sphere(self, c, rad, color, seg=8, rings=5):
        c = Vector(c)
        cf = color if callable(color) else (lambda p: color)
        P = lambda i, j: c + Vector((rad[0] * math.sin(math.pi * i / rings) * math.cos(math.tau * j / seg),
                                     rad[1] * math.sin(math.pi * i / rings) * math.sin(math.tau * j / seg),
                                     rad[2] * math.cos(math.pi * i / rings)))
        self.begin()
        for i in range(rings):
            for j in range(seg):
                if i == 0:
                    q = [P(0, 0), P(1, j), P(1, j + 1)]
                elif i == rings - 1:
                    q = [P(i, j), P(rings, 0), P(i, j + 1)]
                else:
                    q = [P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1)]
                ctr = sum(q, Vector()) / len(q)
                self.raw(q, cf(ctr))
        self.end()

    def build(self):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata(self.verts, [], self.faces)
        me.update()
        o = H.new_obj(self.name, me, self.mat, self.col)
        cols = self.cols
        H.paint(o, lambda c, n, f: cols[f.index])
        return o


def lerp_tab(tab, x):
    if x <= tab[0][0]:
        return tab[0][1]
    for (x0, y0), (x1, y1) in zip(tab, tab[1:]):
        if x <= x1:
            return y0 + (y1 - y0) * (x - x0) / (x1 - x0)
    return tab[-1][1]

# ---------------------------------------------------------------- casco original (fantasma + raycast)
H.clear_scene()
_ref = json.load(open(os.path.join(BL, "ref", "Boat2.json"), encoding="utf-8"))
_v, _t, _uv = _ref["v"], _ref["t"], _ref["uv"]
_n = len(_v) // 3
_gv = [Vector((_v[3 * i], -_v[3 * i + 1], _v[3 * i + 2])) for i in range(_n)]
_gf = [(_t[i], _t[i + 2], _t[i + 1]) for i in range(0, len(_t), 3)]
_bvh = BVHTree.FromPolygons(_gv, _gf)
_hc = {}

def hull(x, z):
    """Meia largura externa do casco original em (x, z)."""
    x = min(max(x, -4.08), 3.9)
    k = (round(x, 3), round(z, 3))
    if k not in _hc:
        h = _bvh.ray_cast(Vector((x, 5.0, z)), Vector((0, -1, 0)))
        _hc[k] = max(h[0].y, 0.0) if h[0] else 0.0
    return _hc[k]

def HT(x):
    """Meia largura externa na borda (z ~1.0-1.1)."""
    return max(hull(x, 1.0), hull(x, 1.05))

def interior_hw(x, z=1.1):
    """Meia largura da zona proibida: abaixo da borda, tudo que esta por dentro da face EXTERNA do casco original
    (o casco afunila na proa); acima da borda, a projecao da face interna da borda."""
    return hull(x, max(z, 0.1)) - 0.005 if z < 1.0 else HT(x) - 0.12

OFF = [(-0.1, 0.05), (0.5, 0.10), (1.1, 0.16), (2.1, 0.10)]

def S(x, z):
    """Meia largura externa do costado do kit."""
    bow = min(1.0, max(0.4, (x + 4.35) / 0.9))
    return hull(x, min(max(z, 0.1), 1.02)) + lerp_tab(OFF, z) * bow

TOP = [(-4.2, 1.66), (-2.5, 1.5), (-2.3, 1.2), (2.1, 1.2), (2.3, 1.65), (3.2, 1.65), (3.4, 1.98), (4.2, 2.0)]
top = lambda x: lerp_tab(TOP, x)

def frame(x, z, s):
    """Ponto no costado + base local (tangente ao longo do barco, normal para fora, cima)."""
    p = Vector((x, s * S(x, z), z))
    t = (Vector((x + .06, s * S(x + .06, z), z)) - Vector((x - .06, s * S(x - .06, z), z))).normalized()
    n = (Z.cross(t) * s).normalized()
    return p, t, n, Matrix((t, n, Z)).transposed()

# ---------------------------------------------------------------- pecas
hullb = B("hull_kit")
castle = B("stern_castle")
fig = B("figurehead")
mast = B("mast")
rig = B("rigging")
can = B("cannons")
sail = B("sail", "windy")
flag = B("flag", "windy")
lamps = B("lanterns", "glow")
wins = B("windows", "glow")

def rope(a, b, r=.02, col=ROPE):
    rig.tube([a, b], [r, r], col, sides=4)

# ---- costado de galeao
XS = [-4.14, -3.9, -3.6, -3.2, -2.8, -2.5, -2.3, -1.8, -1.3, -0.8, -0.3, 0.2, 0.7, 1.2, 1.7, 2.1, 2.3, 2.75, 3.2, 3.4,
      3.78, 4.14]
PROT = [0, 0, .035, 0, .045, 0, .05]

def zlev(x):
    t = top(x)
    return [-0.08, 0.22, 0.45, 0.58, 0.9, 1.08, t - 0.08, t]

def rowcol(r, i):
    alt = (i + r) % 2
    return [BOTTOM, PLANK_A if alt else PLANK_A2, WALE, PLANK_B if alt else PLANK_B2, GOLD,
            RED if alt else RED2, CAP][r]

def yin(x):
    return max(HT(x) - 0.07, 0.015)

for s in (1, -1):
    for i in range(len(XS) - 1):
        xa, xb = XS[i], XS[i + 1]
        za, zb = zlev(xa), zlev(xb)
        P = lambda x, z, p: Vector((x, s * (S(x, z) + p), z))
        for r in range(7):
            p = PROT[r]
            hullb.out([P(xa, za[r], p), P(xb, zb[r], p), P(xb, zb[r + 1], p), P(xa, za[r + 1], p)], rowcol(r, i), (0, s, 0))
            if r < 6 and PROT[r] != PROT[r + 1]:
                up = PROT[r] > PROT[r + 1]
                hullb.out([P(xa, za[r + 1], PROT[r]), P(xb, zb[r + 1], PROT[r]), P(xb, zb[r + 1], PROT[r + 1]),
                           P(xa, za[r + 1], PROT[r + 1])], rowcol(r if up else r + 1, i), (0, 0, 1 if up else -1))
        # tampa da borda + face interna da amurada
        ta, tb = za[7], zb[7]
        ia, ib = Vector((xa, s * yin(xa), ta)), Vector((xb, s * yin(xb), tb))
        hullb.out([P(xa, ta, PROT[6]), P(xb, tb, PROT[6]), ib, ia], CAP, (0, 0, 1))
        hullb.out([ia, ib, Vector((xb, s * yin(xb), 1.09)), Vector((xa, s * yin(xa), 1.09))],
                  INNER if i % 2 else DECK, (0, -s, 0))

# ---- roda de proa (talhamar) + gurupes
hullb.tube([(-4.02, 0, -0.1), (-4.2, 0, 0.55), (-4.3, 0, 1.15), (-4.36, 0, 1.72)],
           [(.11, .10), (.11, .11), (.12, .12), (.13, .13)], lambda k: WALE if k < 2 else PLANK_A, sides=4,
           phase=math.pi / 4, capcol=GOLD)
hullb.box((-4.36, 0, 1.75), (.24, .24, .07), GOLD)
BS0, BS1 = Vector((-4.08, 0, 1.6)), Vector((-5.75, 0, 2.38))
mast.tube([BS0, BS0.lerp(BS1, .5), BS1], [.095, .08, .05], lambda k: MASTC if k else MASTC2, sides=7, capcol=GOLD)
mast.tube([BS0.lerp(BS1, .30), BS0.lerp(BS1, .34)], [.105, .105], IRON, sides=7)
mast.tube([BS0.lerp(BS1, .97), BS0.lerp(BS1, 1.02)], [.07, .07], GOLD, sides=7)

# ---- carranca: caveira com bandana + ossos cruzados
SC = Vector((-4.82, 0, 1.2))
fig.tube([(-4.3, 0, 0.98), (-4.5, 0, 1.08), (-4.66, 0, 1.2)], [(.1, .13), (.1, .12), (.09, .1)], GOLD_D, sides=6)
for s in (1, -1):
    a, b = Vector((-4.5, -s * .5, .76)), Vector((-4.5, s * .5, 1.68))
    fig.tube([a, b], [.05, .05], IVORY_D, sides=6)
    for e, d in ((a, a - b), (b, b - a)):
        d = d.normalized()
        side = Vector((0, -d.z, d.y))
        for q in (1, -1):
            fig.sphere(e + d * .03 + side * q * .055, (.07, .07, .07), IVORY, seg=6, rings=3)
fig.sphere(SC, (.27, .255, .25), lambda p: RED if p.z > SC.z + .075 else IVORY, seg=10, rings=6)
jaw = [[SC + Vector((dx * .11 - .12, dy * w, dz)) for dx, dy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
       for dz, w in ((-.36, .11), (-.17, .16))]
fig.loft(jaw, IVORY_D)
for s in (1, -1):
    fig.box(SC + Vector((-.215, s * .105, -.03)), (.1, .125, .12), INK)
    fig.box(SC + Vector((.02, s * .27, .13)), (.1, .08, .1), RED)          # no da bandana
fig.box(SC + Vector((-.255, 0, -.135)), (.05, .06, .075), INK)
for y in (-.075, -.025, .025, .075):
    fig.box(SC + Vector((-.225, y, -.275)), (.03, .018, .1), INK)
fig.box(SC + Vector((.06, -.3, .02)), (.07, .05, .16), RED2)               # ponta da bandana

# ---- espelho de popa (dois paineis ladeando o motor) + arco + janelas
XE = 4.14
ZP = [-0.08, 0.45, 0.58, 0.9, 1.08, 2.0]
PCOL = [PLANK_A, WALE, PLANK_B, GOLD, RED]
YI = 0.44
xaft = lambda z: 4.25 + 0.07 * max(z, 0)
for s in (1, -1):
    rows = []
    for z in ZP:
        yo = s * (S(XE, z) + 0.01)
        rows.append([Vector((4.075, s * YI, z)), Vector((xaft(z), s * YI, z)), Vector((xaft(z), yo, z)),
                     Vector((4.075, yo, z))])
    castle.loft(rows, lambda k, j: PCOL[k] if j != 3 else (INNER if k == 4 else PCOL[k]))
    # mao francesa do arco
    g = [[Vector((x, s * YI, 2.0)), Vector((x, s * (YI - .3), 2.0)), Vector((x, s * YI, 1.66))] for x in (4.1, 4.38)]
    castle.loft(g, RED2)
    for yc in (0.63, 0.99):
        zc = 1.5
        xw = xaft(zc)
        castle.box((xw + .005, s * yc, zc), (.05, .30, .44), GOLD)
        wins.box((xw + .02, s * yc, zc), (.05, .21, .35), PANE)
        castle.box((xw + .035, s * yc, zc), (.03, .03, .35), GOLD_D)
        castle.box((xw + .035, s * yc, zc + .03), (.03, .21, .03), GOLD_D)
YA = S(XE, 2.0) + 0.07
castle.box((4.255, 0, 2.14), (.37, 2 * YA, .28), RED)
castle.box((4.255, 0, 2.31), (.45, 2 * YA + .08, .07), GOLD)
castle.box((4.255, 0, 1.985), (.41, 2 * YA + .04, .05), GOLD_D)
castle.tube([(4.43, 0, 2.14), (4.48, 0, 2.14)], [.13, .13], GOLD, sides=8, phase=math.pi / 8)
castle.tube([(4.47, 0, 2.14), (4.5, 0, 2.14)], [.075, .075], WALE, sides=8, phase=math.pi / 8)

# janelinhas laterais do castelo de popa
for s in (1, -1):
    for x, z, hh in ((2.62, 1.36, .24), (3.02, 1.36, .24), (3.74, 1.52, .32)):
        p, t, n, R = frame(x, z, s)
        hullb.box(p + n * .005, (.27, .05, hh + .08), GOLD, R)
        wins.box(p + n * .02, (.19, .05, hh), PANE, R)
        hullb.box(p + n * .035, (.03, .03, hh), GOLD_D, R)

# ---- lanternas
def lantern(base, frameb, hang=False):
    """base = ponto de apoio (embaixo) ou de onde pende (hang)."""
    b = Vector(base)
    if hang:
        frameb.tube([b, b - Z * .14], [.012, .012], IRON_D, sides=4)
        b = b - Z * .50
    else:
        frameb.tube([b, b + Z * .2], [(.045, .045)] * 2, PLANK_A, sides=4, phase=math.pi / 4)
        b = b + Z * .2
    frameb.tube([b, b + Z * .04], [.105, .105], IRON_D, sides=6)
    lamps.tube([b + Z * .04, b + Z * .15, b + Z * .27], [.075, .1, .085], LAMP, sides=6)
    frameb.tube([b + Z * .27, b + Z * .30, b + Z * .38], [.125, .1, .03], IRON_D, sides=6)
    return b + Z * .16

L_L = lantern((4.255, YA - .12, 2.345), castle)
L_R = lantern((4.255, -(YA - .12), 2.345), castle)
L_B = lantern(BS0.lerp(BS1, .86) - Z * .06, mast, hang=True)

# ---- portinholas e canhoes
CAN_X, PORT_Z = 1.3, 0.74
muzzles = {}
for s in (1, -1):
    for x in (-1.75, 2.85):                       # portinholas fechadas
        p, t, n, R = frame(x, PORT_Z, s)
        hullb.box(p + n * .005, (.34, .04, .30), WALE, R)
        hullb.box(p + n * .02, (.27, .04, .23), RED, R)
        hullb.box(p + n * .035 + Z * .0, (.05, .03, .05), GOLD, R)
    p, t, n, R = frame(CAN_X, PORT_Z, s)          # portinhola aberta com canhao
    hullb.box(p + n * .005, (.40, .05, .32), WALE, R)
    hullb.box(p + n * .015, (.31, .05, .24), INK, R)
    hinge = p + Z * .17 + n * .03
    d = (n * math.cos(math.radians(25)) + Z * math.sin(math.radians(25))).normalized()
    hullb.box(hinge + d * .14, (.33, .27, .035), RED, Matrix((t, d, t.cross(d))).transposed())
    c0 = p - Z * .01
    can.tube([c0 + n * .0, c0 + n * .2, c0 + n * .2, c0 + n * .27, c0 + n * .27, c0 + n * .345, c0 + n * .345],
             [.1, .09, .105, .105, .085, .1, .1], lambda k: IRON if k in (0, 3) else IRON_D, sides=8, capcol=IRON_D)
    can.out([c0 + n * .347 + t * (.06 * math.cos(a)) + Z * (.06 * math.sin(a)) for a in
             [math.tau * j / 8 for j in range(8)]], INK, n)
    muzzles[s] = c0 + n * .35

# ---- ancoras penduradas na amura
for s in (1, -1):
    p, t, n, R = frame(-2.95, 0.78, s)
    c = p + n * .07
    hullb.box(c + Z * .08, (.07, .07, .52), ANCH, R)
    hullb.box(c + Z * .30, (.30, .05, .05), PLANK_A, R)
    hullb.tube([c + Z * .34 - n * .03, c + Z * .34 + n * .03], [.07, .07], IRON, sides=6)
    for q in (1, -1):
        a0 = c - Z * .17
        hullb.tube([a0, a0 + t * q * .17 + Z * .1, a0 + t * q * .2 + Z * .2], [(.04, .035), (.04, .035), (.07, .035)],
                   ANCH, sides=4, guide=n)
    rope(c + Z * .36, Vector((p.x, s * (S(p.x, 1.4) + .06), top(p.x) - .02)), .018)

# ---- mastro, verga, cesto da gavea
MT = 6.42
mast.tube([(MAST_X, 0, 0.0), (MAST_X, 0, 0.27)], [.2, .17], IRON, sides=8)
mast.tube([(MAST_X, 0, 0.0), (MAST_X, 0, 2.3), (MAST_X, 0, 4.6), (MAST_X, 0, MT)], [.135, .125, .105, .07],
          lambda k: (MASTC, MASTC2, MASTC)[k], sides=8, capcol=GOLD)
for z in (2.32, 4.5):
    mast.tube([(MAST_X, 0, z), (MAST_X, 0, z + .09)], [.15, .15], IRON, sides=8)
mast.sphere((MAST_X, 0, MT + .07), (.1, .1, .1), GOLD, seg=6, rings=4)
YARD_X, YARD_Z = MAST_X - .19, 4.80
mast.tube([(YARD_X, -1.93, YARD_Z), (YARD_X, -.7, YARD_Z), (YARD_X, .7, YARD_Z), (YARD_X, 1.93, YARD_Z)],
          [.045, .07, .07, .045], MASTC2, sides=6, capcol=GOLD_D)
mast.box((MAST_X - .1, 0, YARD_Z), (.2, .16, .12), IRON)
NZ = 5.08
ring = lambda r, z: [Vector((MAST_X + r * math.cos(a), r * math.sin(a), z)) for a in
                     [math.tau * (j + .5) / 8 for j in range(8)]]
mast.loft([ring(.34, NZ), ring(.46, NZ + .36), ring(.40, NZ + .36), ring(.29, NZ + .06)],
          lambda k, j: (PLANK_B if j % 2 else PLANK_A, GOLD, INNER, DECK)[k], closed=True)
mast.loft([ring(.33, NZ - .03), ring(.33, NZ + .07)], DECK)

# ---- vela quadrada remendada (windy, dupla face)
SZT, SZB, SHW = 4.70, 2.40, 1.72
NC, NR = 8, 6
def sail_pt(c, r):
    u = -1 + 2 * c / NC
    v = r / NR
    hw = SHW - .08 * v
    zb = SZB + .16 * (1 - u * u)
    depth = .40 * (1 - u * u) * math.sin(math.pi * v * .62) + .03
    return Vector((YARD_X - .03 - depth, u * hw, SZT + (zb - SZT) * v))
PATCH = {(1, 1): 0, (2, 1): 0, (5, 3): 1, (6, 4): 2, (2, 4): 3, (4, 0): 3, (6, 1): 0, (0, 3): 1, (3, 5): 2}
for c in range(NC):
    for r in range(NR):
        col = SAIL1 if c % 2 else SAIL2
        if (c, r) in PATCH:
            col = PATCHES[PATCH[(c, r)]]
        sail.both([sail_pt(c, r), sail_pt(c + 1, r), sail_pt(c + 1, r + 1), sail_pt(c, r + 1)], col)

# ---- bandeira pirata (windy, dupla face, caveira em pixels)
FLAG = ["W.........W",
        ".W.WWWWW.W.",
        "..WWWWWWW..",
        "..WBBWBBW..",
        "..WWWBWWW..",
        "...WWWWW...",
        ".W.WBWBW.W.",
        "W.........W"]
FZ, FC = 6.28, .1
def flag_pt(i, j):
    u = i / 11
    return Vector((MAST_X + .09 + i * FC, .1 * math.sin(u * math.tau * 1.15) * min(1, u * 2.5),
                   FZ - j * .085 - .1 * u * u))
for j, line in enumerate(FLAG):
    for i, ch in enumerate(line):
        col = IVORY if ch == 'W' else '#1a1a1a'
        flag.both([flag_pt(i, j), flag_pt(i + 1, j), flag_pt(i + 1, j + 1), flag_pt(i, j + 1)], col)

# ---- cordame: enxarcias com enfrechates, estais, escotas
for s in (1, -1):
    p, t, n, R = frame(0.15, 1.13, s)
    hullb.box(p + n * .10, (1.1, .22, .05), WALE, R)             # mesa das enxarcias
    feet, tops = [], []
    for k, x in enumerate((-0.28, 0.15, 0.58)):
        p, t, n, R = frame(x, 1.13, s)
        f = p + n * .15 + Z * .03
        hullb.box(f + Z * .04, (.08, .08, .1), IRON_D, R)
        feet.append(f + Z * .08)
        tops.append(Vector((MAST_X + .06 + .07 * k, s * .30, NZ + .02)))
        rope(feet[-1], tops[-1])
    for q in (.14, .28, .42, .56, .70):
        for k in (0, 1):
            rope(feet[k].lerp(tops[k], q), feet[k + 1].lerp(tops[k + 1], q), .013)
    # escota: canto de baixo da vela -> borda
    p, t, n, R = frame(1.0, 1.2, s)
    rope(sail_pt(NC if s > 0 else 0, NR), p + n * .0 + Z * .02, .015)
    rope(Vector((YARD_X, s * 1.9, YARD_Z)), Vector((MAST_X, s * .05, MT - .55)), .013)   # amantilho
rope(Vector((MAST_X, 0, 5.56)), BS1 + Vector((.04, 0, .03)))               # estai de proa
rope(Vector((MAST_X, 0, 5.56)), Vector((4.2, 0, 2.34)))                    # estai de popa

# ---------------------------------------------------------------- objetos, marcadores, exportacao
builders = [hullb, castle, fig, mast, rig, can, sail, flag, lamps, wins]
objs = [b.build() for b in builders]
H.marker("cannon_l", muzzles[1], 90)
H.marker("cannon_r", muzzles[-1], -90)
H.marker("lantern_l", L_L)
H.marker("lantern_r", L_R)
H.marker("lantern_bow", L_B)
H.marker("mast_top", (MAST_X, 0, MT))
H.marker("flag", flag_pt(0, 4))
H.marker("sail", (YARD_X - .3, 0, (SZT + SZB) / 2))
H.marker("figurehead", SC, 180)
H.marker("crows_nest", (MAST_X, 0, NZ + .07))
bpy.context.view_layer.update()
data = H.export_model(OUT_MODEL, objects=objs, axis="mesh")

# ---------------------------------------------------------------- verificacoes
def check():
    bad_in, bad_y = [], []
    ymax = 0.0
    for b in builders:
        for f in b.faces:
            pts = [Vector(b.verts[i]) for i in f]
            ctr = sum(pts, Vector()) / len(pts)
            samples = pts + [ctr] + [(a + c) / 2 for a, c in zip(pts, pts[1:] + pts[:1])] + [(p + ctr) / 2 for p in pts]
            for p in samples:
                ymax = max(ymax, abs(p.y))
                if abs(p.y) > 2.0:
                    bad_y.append((b.name, tuple(round(c, 2) for c in p)))
                if -3.9 < p.x < 4.0 and 0.3 < p.z < 2.2 and abs(p.y) < interior_hw(p.x, p.z) - 1e-4:
                    if math.hypot(p.x - MAST_X, p.y) <= 0.1501:
                        continue
                    bad_in.append((b.name, tuple(round(c, 2) for c in p)))
    print(f"[check] |y| max = {ymax:.3f} (limite 2.0); fora do limite: {len(bad_y)}")
    print(f"[check] pontos no interior (z 0.3-2.2, fora o mastro): {len(bad_in)}")
    for x in bad_in[:25] + bad_y[:10]:
        print("   ", x)
    return not bad_in and not bad_y
ok = check()

print("=" * 60)
tot = 0
for p in data["parts"]:
    nt = len(p["t"]) // 3
    tot += nt
    print(f"  {p['name']:14s} mat={p['material']:8s} col={p['collider']:5s} tris={nt}")
print(f"  TOTAL tris={tot}  bounds={data['bounds']}")
print("  marcadores:", ", ".join(f"{k}{tuple(v['pos'])}" for k, v in data["markers"].items()))
print("  interior livre:", "SIM" if ok else "NAO")

# ---------------------------------------------------------------- previas (fantasma do casco original + kit)
if "--noprev" not in sys.argv:
    gme = bpy.data.meshes.new("_ghost")
    gme.from_pydata(_gv, [], _gf)
    uvl = gme.uv_layers.new(name="UVMap")
    for poly in gme.polygons:
        for li in poly.loop_indices:
            vi = gme.loops[li].vertex_index
            uvl.data[li].uv = (_uv[2 * vi], _uv[2 * vi + 1])
    ghost = bpy.data.objects.new("_ghost_Boat2", gme)
    bpy.context.scene.collection.objects.link(ghost)
    sc = bpy.context.scene
    sc.world = bpy.data.worlds.new("_sky")
    sc.world.color = (0.50, 0.72, 0.90)
    sc.display.shading.background_type = 'WORLD'
    # mar proprio (pintado com um pixel da paleta, senao render_preview estica a paleta inteira nele)
    wm = bpy.data.meshes.new("_preview_water")
    wm.from_pydata([(-400, -400, 0), (400, -400, 0), (400, 400, 0), (-400, 400, 0)], [], [(0, 1, 2, 3)])
    wo = bpy.data.objects.new("_preview_water", wm)
    sc.collection.objects.link(wo)
    extra = [a for a in sys.argv if a.startswith("--tmp=")]
    WZ = 0.22
    wo.location = (0, 0, WZ)
    H.set_color(wo, '#6fcdf0')
    H.render_preview(os.path.join(PREV, "boat_pirata.png"), target=(-0.6, 0, 3.0), dist=18.5, elev=9, azim=224,
                     size=(1600, 1000), lens=50, water_z=WZ)
    H.render_preview(os.path.join(PREV, "boat_pirata_top.png"), target=(0.1, 0, 1.0), dist=19, elev=89, azim=-90,
                     size=(1600, 800), lens=50, water_z=WZ)
    if extra:
        d = extra[0][6:]
        H.render_preview(os.path.join(d, "stern.png"), target=(0.5, 0, 2.6), dist=18, elev=16, azim=-35,
                         size=(1400, 900), lens=50, water_z=WZ)
        H.render_preview(os.path.join(d, "bow.png"), target=(-4.4, 0, 1.4), dist=6.5, elev=12, azim=205,
                         size=(1200, 800), lens=50, water_z=WZ)
        H.render_preview(os.path.join(d, "inside.png"), target=(1.5, 0, 1.2), dist=9, elev=40, azim=160,
                         size=(1200, 800), lens=40, water_z=WZ)
