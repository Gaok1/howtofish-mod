"""Maré Invertida. blender --background --factory-startup --python blender/props/mare_dinamica.py"""
import math
import random
import sys
from math import cos, sin, pi, tau, sqrt
from pathlib import Path

import bpy
import bmesh
from mathutils import Vector, Matrix

ROOT = Path(__file__).resolve().parents[2]
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "blender"))
import htflib as h

NAVY, DEEP, BLUE, TEAL = "14243c", "1c3354", "006780", "00b2b2"
MINT, CYAN, ICE, WHITE = "50f0d8", "00edff", "a1fffc", "e3ffea"
GOLD, CORAL = "f0bb50", "f05a50"
Z = Vector((0, 0, 1))


def polar(a, r=1, z=0):
    return Vector((r*cos(a), r*sin(a), z))


def pairs(seq):
    return zip(seq, seq[1:] + seq[:1])


class Mesh:
    def __init__(self):
        self.ids = {}
        self.faces = []
        self.colors = []

    def face(self, color, *points):
        self.faces.append([self.ids.setdefault(tuple(p), len(self.ids)) for p in points])
        self.colors.append(color)

    def strip(self, rows, colors, loop=False):
        for i, (a, b) in enumerate(pairs(rows) if loop else zip(rows, rows[1:])):
            for j, color in enumerate(colors(i) if callable(colors) else colors):
                self.face(color, a[j], b[j], b[j+1], a[j+1])

    def ring(self, r, R, z, color, n=64):
        self.strip([[polar(tau*i/n, R, z), polar(tau*i/n, r, z)] for i in range(n)],
                   [color], True)

    def jewel(self, p, up, side, depth, color, glint):
        # Losango volumétrico com duas faces claras.
        rim = [p+side, p+depth, p-side, p-depth]
        if side.cross(depth).dot(up) < 0:
            rim.reverse()
        for i, (a, b) in enumerate(pairs(rim)):
            self.face(glint if i < 2 else color, p+up, a, b)
            self.face(color, p-up, b, a)

    def obj(self, name, material="glow", center=False):
        me = bpy.data.meshes.new(name)
        me.from_pydata(list(self.ids), [], self.faces)
        me.update()
        o = h.new_obj(name, me, mat=material)
        if center:
            pivot = sum((v.co for v in me.vertices), Vector()) / len(me.vertices)
            me.transform(Matrix.Translation(-pivot))
            o.location = pivot
        h.paint(o, lambda p, n, f: self.colors[f.index])
        return o


def invocation():
    rng = random.Random(781)
    beam, rays, seal, sparks = [Mesh() for _ in range(4)]
    base = [polar(i*tau/16) for i in range(16)]
    top = [p*.25 + 22*Z for p in base]
    beam.strip(list(zip(base, top)), lambda i: [[CYAN, "50e5f0", MINT, ICE][i % 4]], True)
    beam.face(ICE, *top)
    beam.face(WHITE, *reversed(base))
    for j in range(3):
        rows = []
        for i in range(73):
            t = i/72
            a = j*tau/3 + tau*(2*t + .65*t*t)
            r = 1 - .75*t
            lift = (.07 + .28*(1-t)) * (.8+.2*sin(3*a))
            rows.append([polar(a+d, r+off*lift, 22*t) for d, off in
                         [(.32, .6), (.15, 1), (-.29, .62)]])
        beam.strip(rows, [ICE, "ffffff"])
    for i in range(14):
        a = tau*(i+rng.uniform(-.24, .24))/14
        angle = rng.uniform(.26, .74) + .44*(i % 2)
        d = polar(a, cos(angle), sin(angle))*rng.uniform(3.1, 4.95)
        start = polar(a, .68, rng.uniform(1.04, 1.38))
        side = polar(a+pi/2, rng.uniform(.09, .2))
        blade = side.cross(d).normalized()*rng.uniform(.19, .39)
        middle = start + d*rng.uniform(.26, .47)
        for k, (u, v) in enumerate(pairs([side, blade, -side, -blade])):
            rays.face([WHITE, ICE, MINT, CYAN][k], start, middle+u, middle+v)
            rays.face([ICE, "ffffff", CYAN, MINT][k], start+d, middle+v, middle+u)
    for r, R, col in [(1.09, 1.18, WHITE), (1.72, 1.79, MINT), (1.88, 1.93, WHITE),
                      (2.68, 2.76, CYAN), (3.1, 3.2, WHITE)]:
        seal.ring(r, R, .03, col)
    for i in range(64):
        a = i*tau/64
        out, side = polar(a), polar(a+pi/2)
        if i % 8 == 0:
            # A agulha bicolor e a gota em negativo alternam com as divisões menores.
            p = out*2.62 + Z*.036
            tip, tail = p+out*.54, p-out*(1.41 if i % 16 == 0 else .92)
            seal.face(ICE, tail, p-side*.14, tip)
            seal.face(GOLD if i % 16 == 0 else MINT, tip, p+side*.14, tail)
            b = a+pi/8
            x, y = polar(b-pi/2), polar(b)
            drop = [(0, .33), (-.18, .045), (-.185, -.1), (-.13, -.2),
                    (0, -.25), (.13, -.2), (.185, -.1), (.18, .045)]
            mid = y*2.29+Z*.03
            seal.strip([[mid+(x*u+y*v)*k for k in (1, .53)] for u, v in drop], [WHITE], True)
            seal.face(MINT, mid-x*.048, mid-y*.08, mid+x*.048, mid+y*.09)
        else:
            p = out*3.02 + Z*.03
            w = .048 if i % 2 else .065
            seal.face(WHITE if i % 2 else MINT, p-side*w, p+side*w, p-out*(w*3))
    for i in range(70):
        a = i*2.39996
        l = rng.uniform(.025, .075)
        p = polar(a, rng.uniform(1.15, 2.44), .09+9.8*rng.random()**1.3)
        sparks.jewel(p, Z*l, polar(a, .54*l), polar(a+pi/2, .54*l),
                     rng.choice([MINT, ICE, CYAN, WHITE, GOLD, CORAL]), WHITE)
    return [beam.obj("01_Coluna"), rays.obj("02_Raios"), seal.obj("03_Selo"),
            sparks.obj("04_Fagulhas")]


def shock():
    rng = random.Random(104)
    band, foam = Mesh(), Mesh()
    rows = []
    for i in range(64):
        a = tau*i/64
        height = .77 + .14*cos(8*a) + .09*cos(17*a)
        rows.append([polar(a, r, z) for r, z in
                     [(1, 0), (1, height), (.98, height), (.98, 0), (1, 0)]])
    band.strip(rows, lambda i: [TEAL if i % 5 else MINT, WHITE, CYAN, BLUE], True)
    for i in range(56):
        a = tau*(i+rng.random()*.55)/56
        w = rng.uniform(.018, .051)
        p, q = polar(a-w), polar(a+w)
        tip = polar(a+w*.74, rng.uniform(1.015, 1.065), rng.uniform(.16, .60))
        lip = polar(a, 1.039, .07)
        foam.face(WHITE, p, lip, tip)
        foam.face(ICE, lip, q, tip)
        foam.face(MINT, p, q, lip)
        if i % 4 == 0:
            foam.jewel(polar(a+.03, 1.069, rng.uniform(.25, .52)), Z*.072,
                       polar(a, .012), polar(a+pi/2, .017), ICE, WHITE)
    return [band.obj("01_Anel"), foam.obj("02_Espuma", "default")]


def flood():
    rng = random.Random(28)
    water, foam = Mesh(), Mesh()
    waves, rim = [], []
    colors = ["007783", BLUE, "007783", "0090b4", "00a6b8",
              "0090b4", "00a6b8", TEAL, "00a6b8", TEAL]
    for i in range(48):
        a = i*tau/48
        waves.append([polar(a, (10-j)*.1, (.003 if j % 2 else -.003) + .0015*sin(a*5+j))
                      for j in range(10)])
        rim.append([polar(a, 1, .006), polar(a, .98+.009*sin(12*a), .01),
                    polar(a, rng.uniform(.95, .976), .006)])
    water.strip(waves, colors[:9][::-1], True)
    for p, q in pairs(waves):
        water.face(colors[0], p[-1], q[-1], Vector())
    foam.strip(rim, lambda i: [WHITE, MINT if i % 4 else ICE], True)
    for i in range(20):
        a, r = 2.4*i, rng.uniform(.33, .87)
        w = rng.uniform(.05, .14)
        rows = []
        for k in range(5):
            t = (k-2)/2
            b = a + t*w/r
            d = .002 + rng.uniform(.008, .021)*(1-t*t)
            rows.append([polar(b, r+d, .007), polar(b, r-d, .007)])
        foam.strip(rows, [ICE if i % 3 else MINT])
        foam.face(WHITE, polar(b+.028, r, .007), polar(b+.055, r+.008, .007),
                  polar(b+.087, r, .007), polar(b+.055, r-.008, .007))
    return [water.obj("01_Agua", "glass"), foam.obj("02_Espuma")]


def bubbles():
    rng = random.Random(437)
    glass, shine = Mesh(), Mesh()
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1)
    centers = []
    for i in range(50):
        r = rng.uniform(.106, .18) if i < 20 else rng.uniform(.03, .099)
        while True:
            z = -1 + 2*rng.random()**1.6
            p = polar(rng.random()*tau, sqrt((1-z*z)*rng.random()), z)*(2.49-r)
            if all((p-q).length > r+s for q, s in centers):
                break
        centers.append((p, r))
        for f in bm.faces:
            glass.face(ICE if f.normal.z > .45 else MINT if f.normal.z > -.4 else "50b6f0",
                       *(p+r*v.co for v in f.verts))
        if r >= .1:
            axis = Vector((-.39, -.73, .56)).normalized()
            shine.jewel(p+axis*(r*.91), Z*(r*.206), polar(.23, r*.17),
                        polar(.23+pi/2, r*.17), WHITE, "ffffff")
    bm.free()
    return [glass.obj("01_Bolhas", "glass"), shine.obj("02_Brilhos")]


def whirlpool():
    rng = random.Random(912)
    water, crest = Mesh(), Mesh()
    for j in range(3):
        body, edge = [], []
        for i in range(61):
            t = i/60
            a = j*tau/3 + 1.5*tau*t
            ripple = sin(4*a+j) + .55*sin(9*a-j)
            w = (.087-.065*t) * (1+.16*ripple)
            z = (1-.022*(1+.16*ripple))*t + sin(pi*t)*(.024*ripple+.008*sin(17*a))
            r = .947+.022*sin(3*a+j)+.012*cos(7*a)
            body.append([polar(a, r+u*w, z+v*w) for u, v in
                         [(.12, 0), (-.06, .22), (-.15, .58), (-.09, .76)]])
            edge.append([body[-1][-1], polar(a, r+.07*w, z+w), polar(a, r+.18*w, z+.84*w)])
            if 0 < i < 59 and i % 3 == j:
                length = rng.uniform(.009, .037)
                crest.jewel(polar(a+rng.uniform(-.1, .1), min(.98, r+rng.uniform(-.06, .05)),
                                  min(.972, z+w+rng.uniform(.018, .086))),
                            polar(a+pi/2, length, length*.7), Z*length*.54,
                            polar(a, .48*length), MINT if i % 2 else ICE, WHITE)
            if i > 0 and i % 2:
                p, q = edge[-2][1], edge[-1][1]
                tip = p.lerp(q, rng.uniform(.68, 1.23))+Z*w*rng.uniform(.15, .82)
                tip.z = min(.999, tip.z)
                crest.face(WHITE, p, q, tip)
        water.strip(body, lambda i: [DEEP, BLUE, TEAL if (i//3+j) % 4 else "0090b4"])
        crest.strip(edge, lambda i: [MINT, WHITE if i % 6 else ICE])
    return [water.obj("01_Espiral", "default"), crest.obj("02_Crista")]


# Diagrama de Voronoi em projeção azimutal equidistante. As duas células
# de uma aresta consultam a mesma polilinha, inclusive junto à saia.
CUT = math.acos(-.3)


def cells(rng):
    sites = [(0, 0)]
    for count, radius, shift in [(6, .29, .35), (10, .575, .15), (15, .885, .27)]:
        for i in range(count):
            a = tau*(i+shift+rng.uniform(-.19, .19))/count
            r = radius+rng.uniform(-.068, .068)
            sites.append((r*cos(a), r*sin(a)))
    for x, y in sites:
        poly = [(cos(tau*i/60), sin(tau*i/60)) for i in range(60)]
        for u, v in sites:
            if (u, v) == (x, y):
                continue
            # Recorta no semiplano mais próximo da semente (x,y).
            def side(p):
                return (p[0]-(u+x)/2)*(u-x) + (p[1]-(v+y)/2)*(v-y)

            clipped = []
            for p, q in pairs(poly):
                d, e = side(p), side(q)
                if d <= 0:
                    clipped.append(p)
                if (d <= 0) != (e <= 0):
                    clipped.append(tuple(a+(b-a)*d/(d-e) for a, b in zip(p, q)))
            poly = clipped
        yield [tuple(round(c, 8) for c in p) for p in poly]


def project(p):
    # Inclui também os pontos de corte entre vértices do polígono de 60 lados.
    radius = math.hypot(*p)
    theta = CUT if radius > .998 else CUT*radius
    return polar(math.atan2(p[1], p[0]), sin(theta), cos(theta))


def arc(p, q):
    a, b = project(p), project(q)
    n = math.ceil((b-a).length/.225)
    return [a.lerp(b, i/n).normalized() for i in range(n+1)]


def quantize(p):
    return Vector(tuple(round(v, 5) for v in p))


def inside(p):
    if p.z < -.29999:
        return Vector((p.x, p.y, 0)).normalized()*sqrt(.988**2-.09) - Z*.3
    return p*.988


def vein(mesh, path, widths, color):
    # Um filete de cada lado da casca, com folga para a inclinação das facetas.
    for back in (False, True):
        rows = []
        for i, (p, w) in enumerate(zip(path, widths)):
            d = path[min(i+1, len(path)-1)] - path[max(i-1, 0)]
            delta = p.cross(d).normalized()*w
            c = inside(p)*.997 if back else p*1.003
            if c.z-abs(delta.z) < -.3:
                c.z = -.3
                delta.z = 0
            rows.append([c-delta, c+delta] if not back else [c+delta, c-delta])
        mesh.strip(rows, [color])


def fork(mesh, a, b, c):
    # Relâmpago contido num triângulo da casca. Interpolar no plano
    # da face mantém a fissura colada a ela, mesmo na escala do convés.
    def point(t, s):
        return a.lerp(b, s).lerp(c, t)
    path = [point(0, .44), point(.27, .76), point(.4, .37),
            point(.59, .61), point(.92, .09)]
    vein(mesh, path, [.004, .003, .003, .0017, .00025], ICE)
    vein(mesh, [path[2], point(.46, .15), point(.66, .04)], [.0025, .0016, .0003], CYAN)


def barrier(cutaway=False):
    rng = random.Random(528)
    panels, seams = [], {}
    lines, edge = Mesh(), Mesh()
    polygons = list(cells(rng))
    for index, poly in enumerate(polygons, 1):
        c = project(tuple(sum(t)/len(poly) for t in zip(*poly)))
        if cutaway and (index == 1 or c.y < -.025):
            continue
        rim = []
        for p, q in pairs(poly):
            key = tuple(sorted([p, q]))
            if key not in seams:
                seams[key] = arc(*key)
            path = seams[key] if p < q else seams[key][::-1]
            rim.extend(path[:-1])
        m = Mesh()
        ink = ["000916", "000d20", "0e1a2b"][(index*7+index//3) % 3]
        # Acrescenta uma fileira intermediária nas células mais largas.
        rings = [rim]
        if max((p-c).length for p in rim) > .426:
            rings.append([p.lerp(c, .5).normalized() for p in rim])
        for back in (False, True):
            def shell(p):
                return quantize(inside(p) if back else p)

            for outer, inner in zip(rings, rings[1:]):
                strip = [[shell(p), shell(q)] for p, q in zip(outer, inner)]
                m.strip(strip[::-1] if back else strip, [ink], True)
            cap = [shell(p) for p in rings[-1]]
            for a, b in pairs(cap[::-1] if back else cap):
                m.face(ink, a, b, shell(c))
        for a, b in pairs(rim):
            m.face(BLUE, quantize(a), quantize(inside(a)), quantize(inside(b)), quantize(b))
        if index % 3 == 2 or index in (1, 7, 12, 19):
            a, b = max(pairs(rings[-1]), key=lambda ab: (ab[1]-ab[0]).length)
            fork(lines, a, b, c)
        panels.append(m.obj(f"Painel_{index:02d}", "default", center=True))

    for path in seams.values():
        if not all(p.z < -.29999 for p in path):
            w = rng.uniform(.0023, .0045)
            vein(lines, path, [w]*len(path), rng.choice([MINT, CYAN, "50e5f0"]))
    for i in range(64):
        a, b = tau*i/64, tau*(i+1)/64
        if cutaway and sin((a+b)*.5) < 0:
            continue
        edge.strip([[polar(t, 1.016), polar(t, 1.006, .023),
                     polar(t, .956, .023), polar(t, .947)] for t in (a, b)], [MINT, WHITE, CYAN])
        for r in (1.009, .952):
            edge.face(ICE if i % 3 else MINT, polar(a, r, .017), polar(b, r, .017),
                      polar(b+.016, r, rng.uniform(.033, .102)))
    return panels+[lines.obj("Veios"), edge.obj("Borda")]


def export(name, objects, limit):
    path = ROOT / "assets" / "models" / f"fx_mare_{name}.htfm"
    count = sum(len(f.vertices)-2 for o in objects for f in o.data.polygons)
    print(name, count, flush=True)
    assert count <= limit, (name, count, limit)
    # A biblioteca aplica matrix_world à malha. Preserva também os pivôs
    # dos cacos em coordenadas Unity, sem alterar partes ou marcadores.
    pivots = {o.name: [round(v, 6) for v in o.location.xzy] for o in objects
              if o.name.startswith("Painel_")}
    data = h.export_model(str(path), objects=objects, axis="world",
                          extra={"pivots": pivots} if pivots else None)
    print(data["bounds"], [(p["name"], len(p["t"])//3) for p in data["parts"]])


# Somente para as prévias. As cenas de teste são montadas depois da exportação.
def place(objects, radius, height, offset=(0, 0, 0)):
    scale = Vector((radius, radius, height))
    for o in objects:
        o.location = o.location*scale + Vector(offset)
        o.scale = scale


def palm(p, scale, angle):
    rng = random.Random(angle)
    trunk, leaves = Mesh(), Mesh()
    def axis(t):
        return p + scale*polar(angle, 1.18*t*t, 4.45*t)
    for j in range(8):
        rows = []
        for i in range(7):
            rows.append([axis(t/8)+polar(i*tau/7, scale*r*(1-.05*j))
                         for t, r in ((j, .31), (j+.9, .39), (j+1, .29))])
        trunk.strip(rows, ["a0602e" if j % 2 else "a86b39", "fdc587"], True)
    trunk.obj("_dbg_tronco", "default")
    for j in range(11):
        a = angle+2.4*j
        length = rng.uniform(2.05, 2.75) if j < 7 else rng.uniform(1.35, 1.96)
        rise = .05 if j < 7 else .81
        rows = []
        for t, w, z in [(0, .08, 0), (.34, .44, .6), (.68, .5, .58), (1, .025, -.27)]:
            mid = axis(1) + polar(a, length*t, z+rise*t)*scale
            d = scale*polar(a+pi/2, w)
            rows.append([mid-d, mid+Z*(w*.55*scale), mid+d])
        leaves.strip(rows, ["00826c", "3baa7e"] if j < 7 else ["50b163", "94c17b"])
    leaves.obj("_dbg_folhas", "default")
    for i in range(3):
        h.prim("ico", "_dbg_coco", loc=axis(.98)+polar(angle+2.1*i, .32*scale),
               radius=.28*scale, color=CORAL if i == 1 else "f09950")


def crate(x, y, z, yaw):
    rot = Matrix.Rotation(yaw, 3, "Z")
    def box(p, size, color):
        h.prim("cube", "_dbg_caixa", size, Vector((x, y, z))+rot@Vector(p),
               rot=(0, 0, math.degrees(yaw)), color=color)
    box((0, 0, 0), (1.28, 1.28, 1.28), "a0602e")
    for s in (-.61, .61):
        for t in (-.61, .61):
            box((s, t, 0), (.15, .15, 1.36), "cd8748")
            box((s, 0, t), (.15, 1.36, .15), "fdc587")
            box((0, s, t), (1.36, .15, .15), "fdc587")
        box((s*.58, 0, 0), (.13, 1.32, 1.32), NAVY)


def ocean(z):
    rng = random.Random(98)
    sea = Mesh()
    rows = []
    for i in range(64):
        a = i*tau/64
        rows.append([polar(a, r, z) for r in (240, 36, 25, 20, 17, 1)])
    sea.strip(rows, (["1c4954", "1c3f54", DEEP, NAVY, "003859"] if z < -1 else
                     ["0e1a2b", NAVY, "001c2d", "002840", "003859"]), True)
    sea.face(BLUE, *(row[-1] for row in rows))
    for i in range(580):
        p = polar(i*2.4, rng.uniform(14, 45), z+.016)
        d = Vector((rng.uniform(.12, 1.18), rng.uniform(-.13, .13), 0))
        w = Vector((0, rng.uniform(.024, .13), 0))
        sea.face(rng.choice(["004759", DEEP, "003859", "1c4954"]),
                 p-d, p-w, p+d, p+w)
    sea.obj("_dbg_mar", "default")


def island():
    ocean(-.58)
    rng = random.Random(476)
    sand = Mesh()
    shore = []
    for i in range(48):
        a = i*tau/48
        r = 14.93+.45*sin(5*a)+rng.uniform(-.26, .29)
        shore.append([polar(a, r+.76, -.68), polar(a, r+.35, -.2),
                      polar(a, r, .01), polar(a, r-.55, .018)])
    sand.strip(shore, ["bc9271", "fdc587", "ffdba1"], True)
    sand.face("ffdba1", *(row[-1] for row in shore))
    sand.obj("_dbg_areia", "default")
    for x, y, size, a in [(-9.35, -4, .93, 2.34), (-7, 5, 1.21, 3.2), (5, 7, 1, 1.14),
                           (8.68, .28, 1.1, 2.18), (6.52, -8.23, .78, -1.43)]:
        palm(Vector((x, y, 0)), size, a)
    for p in [(-5, -9, .72, .4), (-6.62, -9, .72, -.2), (-5, -9, 2.08, .2),
              (9, -3, .72, .7), (9.94, -4.66, .72, .36), (-9, 1, 1, .48)]:
        crate(*p)
    place(barrier(cutaway=True), 14, 14)
    place(invocation(), 1, 1, (0, 0, .4))
    place(shock(), 16, 1)
    place(flood(), 13, 1, (0, 0, .4))
    place(bubbles(), 1, 1, (-7.37, -5.73, 3.15))


def deck():
    import json
    ocean(-1.8)
    # O disco usa o tabuado e a rosa dos ventos originais em escala reduzida.
    ref = json.loads((ROOT / "assets/models/mare_conves.htfm").read_text())
    for part in ref["parts"][:4]:
        v, t, uv = part["v"], part["t"], part["uv"]
        me = bpy.data.meshes.new("_dbg_disco")
        me.from_pydata([(x, z, y) for x, y, z in zip(v[::3], v[1::3], v[2::3])],
                       [], [(x, z, y) for x, y, z in zip(t[::3], t[1::3], t[2::3])])
        layer = me.uv_layers.new()
        for loop in me.loops:
            i = 2*loop.vertex_index
            layer.data[loop.index].uv = uv[i:i+2]
        o = h.new_obj("_dbg_disco", me, part["material"])
        o.scale = (.36, .36, .64)
    place(whirlpool(), 12, 12)
    pieces = {"Painel_04": ((-12.95, 7, 12.32), (-.06, -.31, -.46)),
              "Painel_03": ((-.4, 11, 13.62), (-.42, .23, -.3)),
              "Painel_09": ((13.68, 7, 12.42), (-.17, .16, .21))}
    for o in barrier():
        if o.name not in pieces:
            bpy.data.objects.remove(o, do_unlink=True)
        else:
            o.location, o.rotation_euler = pieces[o.name]
            o.scale = (11, 11, 11)


def lighting():
    world = bpy.context.scene.world
    world.node_tree.nodes.get("Background").inputs[0].default_value = (.23, .38, .63, 1)
    for direction, energy, color in [((.6, -.45, .22), 2.35, (1, .87, .73)),
                                     ((-.94, .52, -.4), 1.68, (.47, .87, 1))]:
        lamp = bpy.data.lights.new("_dbg_sol", "SUN")
        lamp.energy, lamp.color, lamp.angle = energy, color, .16
        obj = bpy.data.objects.new("_dbg_sol", lamp)
        bpy.context.scene.collection.objects.link(obj)
        obj.rotation_euler = direction


def preview_material(kind, strength):
    mat = h.palette_material().copy()
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex = next(n for n in nt.nodes if n.type == "TEX_IMAGE")
    bsdf.inputs["Specular IOR Level"].default_value = .12
    if kind == "glow":
        nt.links.new(tex.outputs[0], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = strength
    if kind == "glass":
        bsdf.inputs["Alpha"].default_value = strength
        bsdf.inputs["Roughness"].default_value = .21
    return mat


def cpu_preview(scene):
    # O Workbench requer um contexto OpenGL indisponível neste host.
    # Mantém câmera e UVs de render_preview e simula glow e glass no Cycles.
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.cycles.max_bounces = 3
    scene.cycles.use_denoising = True
    scene.cycles.use_adaptive_sampling = True
    scene.view_settings.view_transform = "Khronos PBR Neutral"
    materials = {}
    for obj in scene.objects:
        if obj.type != "MESH":
            continue
        kind = obj.get("htf_mat")
        strength = {"01_Bolhas": .49, "01_Agua": .85, "01_Coluna": 1.42,
                    "01_Anel": .6, "02_Espuma": .88, "02_Crista": 1.24}.get(obj.name, 2.4)
        key = kind, strength
        if key not in materials:
            materials[key] = preview_material(*key)
        obj.data.materials[0] = materials[key]


def render(suffix, target, dist, elev, size):
    lighting()
    scene = bpy.context.scene
    nodes = bpy.data.node_groups.new("_dbg_brilho", "CompositorNodeTree")
    scene.compositing_node_group = nodes
    nodes.interface.new_socket(name="Image", in_out="OUTPUT", socket_type="NodeSocketColor")
    glare = nodes.nodes.new("CompositorNodeGlare")
    glare.inputs["Type"].default_value = "Fog Glow"
    glare.inputs["Threshold"].default_value = 1.28
    glare.inputs["Strength"].default_value = .75
    glare.inputs["Size"].default_value = .56
    nodes.links.new(nodes.nodes.new("CompositorNodeRLayers").outputs[0], glare.inputs[0])
    nodes.links.new(glare.outputs[0], nodes.nodes.new("NodeGroupOutput").inputs[0])
    path = ROOT / "build" / "previews" / f"mare_dinamica{suffix}.png"
    bpy.app.handlers.render_init.append(cpu_preview)
    try:
        h.render_preview(str(path), target=target, dist=dist, elev=elev, azim=-90,
                         lens=52, size=size, water=False)
    finally:
        bpy.app.handlers.render_init.remove(cpu_preview)


def previews():
    h.clear_scene()
    island()
    render("", (0, 0, 6.3), 65, 28, (1600, 1280))
    h.clear_scene()
    deck()
    render("_b", (0, 0, 6.2), 57, 27, (1600, 1136))


if __name__ == "__main__":
    for key, maker, limit in [("invocacao", invocation, 2500), ("choque", shock, 800),
                              ("barreira", barrier, 4000), ("cheia", flood, 1500),
                              ("bolhas", bubbles, 1200), ("redemoinho", whirlpool, 2500)]:
        h.clear_scene()
        export(key, maker(), limit)
    previews()
