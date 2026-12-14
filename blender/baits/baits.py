"""Iscas do mod Arquipelago Perdido: 8 malhas estaticas + prancha build/previews/baits.png.

Espaco Blender: comprimento em Z (argola da linha em +Z, anzol em -Z), exportado com axis="mesh"
(Blender (x,y,z) -> malha (x,-y,z)). Cada isca respeita a caixa da isca base do jogo (ver BRIEF_baits.md).
"""
import math
import random
import sys
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from baitlib import (H, Part, bands, tube, cone, ring, lathe, blob, slab, hook, line_eye, export,  # noqa: E402
                     STEEL, IRON, INK, BRASS, GOLD, BRONZE, IVORY, BONE, ICE, FROST)
from mathutils import Vector  # noqa: E402


# ------------------------------------------------------------------ Standard Lure
def coral():
    """Galhinho de coral rosa/laranja com olhinho e garateia."""
    p = Part('coral_lure')
    c = ['#a83962', '#f0508c', '#f0508c', '#f05050', '#f05050']
    alt = ['#8f2f55', '#e04080', '#f05078', '#f0508c', '#e85a50']
    tube(p, [(0, 0, -.088), (0, .002, -.072), (0, -.003, -.040), (0, .002, -.005), (0, 0, .024)],
         [.007, .013, .016, .0185, .016], lambda k, j: (alt if j % 2 else c)[min(max(k, 0), 4)], 7)

    def branch(pts, rads, cols, sides=5):
        tube(p, pts, rads, bands(cols), sides)
    tipc = '#ffdcd0'
    # forquilha de cima: dois dedos de coral
    branch([(0, .003, .012), (0, .0155, .040), (0, .0165, .066), (0, .012, .087)], [.012, .0118, .0105, .0075],
           ['#f05050', '#f07b50', '#ffa37a'], 6)
    branch([(0, -.003, .010), (0, -.0165, .031), (0, -.0195, .054), (0, -.017, .071)], [.012, .011, .009, .0055],
           ['#f05050', '#f07b50', tipc], 6)
    branch([(0, .010, -.040), (0, .0215, -.032), (0, .0255, -.010)], [.008, .0072, .0042], ['#f0508c', '#f05050', tipc])
    branch([(0, -.010, -.060), (0, -.0215, -.056), (0, -.0255, -.036)], [.008, .0072, .0042], ['#a83962', '#f0508c', tipc])
    branch([(.008, 0, .012), (.017, .002, .027), (.0195, .002, .046)], [.008, .007, .004], ['#f05050', '#f07b50', tipc])
    branch([(-.008, 0, -.030), (-.018, -.002, -.020), (-.0205, -.002, -.002)], [.008, .007, .004],
           ['#f0508c', '#f05050', tipc])
    branch([(-.006, .004, .016), (-.014, .004, .030), (-.016, .003, .044)], [.007, .006, .0035], ['#f05050', '#f07b50', tipc])
    for s in (-1, 1):
        tube(p, [(s * .012, 0, -.010), (s * .0222, 0, -.010)], [.0098, .0092], '#ffffff', 6)
        tube(p, [(s * .0222, 0, -.010), (s * .0246, 0, -.010)], [.0052, .0046], INK, 6)
    tube(p, [(0, 0, -.095), (0, 0, -.085)], [.0075, .0085], BRASS, 6)
    tube(p, [(0, .012, .084), (0, .011, .092)], [.0072, .0058], BRASS, 6)
    line_eye(p, .090, y=.011, radius=.008)
    tube(p, [(0, 0, -.095), (0, 0, -.121)], [.0032, .0032], STEEL, 4)
    for i in range(3):
        hook(p, (0, 0, -.117), .029, .020, 90 + 120 * i, .0026)
    return [p]


def ourico():
    """Ourico-do-mar roxo de espinhos curtos preso num arame."""
    p = Part('ourico_lure')
    cz = -.010
    rad = (.0172, .0215, .046)
    rows = blob(p, (0, 0, cz), rad, lambda k, j: ('#7a30c0', '#5a2090')[(j + k) % 2], seg=8, rings=6,
                phase=math.pi / 8)
    for i, row in enumerate(rows):
        for j, v in enumerate(row):
            n = Vector(((v.x) / rad[0] ** 2, (v.y) / rad[1] ** 2, (v.z - cz) / rad[2] ** 2)).normalized()
            n = (n + Vector((0, 0, .25 * (1 if v.z > cz else -1)))).normalized()
            ln = .0088 if 0 < i < 5 else .007
            cone(p, v - n * .003, v + n * ln, .0046, '#c79bff', 3, tipcolor='#e6ccff')
    # gaiola de arame: dois meridianos + espiral em cima
    wire = '#f07b50'
    ring(p, (0, 0, cz), (rad[0] + .0022, 0, 0), (0, 0, rad[2] + .002), .0019, wire, 10, 3)
    ring(p, (0, 0, cz), (0, rad[1] + .0022, 0), (0, 0, rad[2] + .002), .0019, wire, 10, 3)
    tube(p, [(0, 0, cz + rad[2] - .002), (0, 0, .090)], [.0028, .0028], STEEL, 5)
    coil = [(math.cos(i * math.tau / 6) * .0052, math.sin(i * math.tau / 6) * .0052, .042 + .028 * i / 18)
            for i in range(19)]
    tube(p, coil, [.0019] * 19, wire, 3)
    line_eye(p, .088, radius=.008)
    lathe(p, [(-.057, .004), (-.061, .0085), (-.068, .0085), (-.072, .004)], BRASS, 6)
    tube(p, [(0, 0, cz - rad[2] + .002), (0, 0, -.096)], [.0028, .0028], STEEL, 5)
    hook(p, (0, 0, -.094), .052, .024, 90, .003, sides=5)
    return [p]


def trovao():
    """Agua-viva azul eletrica, tentaculos em zigue-zague e nucleo glow amarelo."""
    p, g = Part('trovao_jelly'), Part('trovao_core', 'glow')
    blue = ['#a1d8ff', '#50a0ff', '#2a6be8', '#3a80f0', '#50e5f0', '#1d4fb0', '#1d4fb0']
    blue2 = ['#a1d8ff', '#62b0ff', '#3a80f0', '#2a6be8', '#a1fffc', '#1d4fb0', '#1d4fb0']
    lathe(p, [(.100, .007), (.094, .017), (.079, .0235), (.057, .0258), (.041, .0245), (.034, .0265), (.039, .013)],
          lambda k, j: (blue2 if j % 2 else blue)[min(max(k, 0), 6)], 8, sx=.93, sy=1.12, phase=math.pi / 8)
    line_eye(p, .099, radius=.0075)
    yel, yel2 = '#ffe850', '#fff6a1'
    lathe(g, [(.040, .006), (.030, .013), (.016, .014), (.004, .0095), (-.003, .004)],
          lambda k, j: yel2 if (j + k) % 2 else yel, 6)
    tube(g, [(0, 0, .002), (0, .0075, -.014), (0, -.0065, -.032), (0, .0085, -.060), (0, -.0055, -.078),
             (0, .003, -.112)], [(.0045, .006), (.005, .0075), (.0045, .0065), (.004, .006), (.0035, .005), .0006],
         lambda k, j: yel2 if j % 2 else yel, 4)
    for q in range(4):
        a = math.radians(45 + 90 * q)
        rd = Vector((math.cos(a) * .92, math.sin(a) * 1.1, 0))
        tg = Vector((-math.sin(a), math.cos(a), 0))
        pts, rads = [], []
        for k in range(7):
            z = .037 - k * .030
            side = 0 if k == 0 else (.0058 if k % 2 else -.0058) * (1 if q % 2 else -1)
            out = .0185 + (.002 if k % 2 else -.003)
            pts.append(rd * out + tg * side + Vector((0, 0, z)))
            rads.append(.0048 - k * .0006)
        rads[-1] = .0007
        tube(p, pts, rads, lambda k, j: ('#50e5f0', '#50a0ff')[k % 2] if k < 5 else '#a1fffc', 4)
    return [p, g]


# ------------------------------------------------------------------ Professional Lure
def congelada():
    """Camarao preso num cubo de gelo azul-claro facetado."""
    p = Part('congelada_ice')
    yc, zc = -.010, .012
    f3 = lambda u, v, d: (d, yc + u, zc + v)
    block = [(-.058, -.050), (-.040, -.074), (.035, -.076), (.060, -.052), (.062, .045), (.040, .074), (-.035, .076),
             (-.060, .050)]
    icec = ['#a1e5ff', '#84d4f7', '#b8ecff']

    def shade(k, j):
        if k in (-1, 3):
            return '#c4f0ff'
        if k == 1:
            return ('#7cc8f0', '#8fd6f8')[j % 2]
        return icec[(j + k) % 3]
    slab(p, block, [(-.0232, .80), (-.014, 1), (.014, 1), (.0232, .80)], f3, shade)
    # camarao: corpo em C atravessa o bloco e aparece nas duas faces largas
    path = [(.022, .035), (.005, .048), (-.018, .042), (-.032, .022), (-.035, -.003), (-.026, -.026), (-.008, -.038),
            (.011, -.036)]
    rv = [.013, .0165, .0175, .0165, .0145, .0125, .0105, .0075]
    tube(p, [(0, yc + u, zc + v) for u, v in path], [(.0276, r) for r in rv],
         lambda k, j: ('#f07b50', '#ffa37a')[k % 2] if 0 <= k < 7 else '#f07b50', 8, phase=math.pi / 8)
    flat = [(-.0256, 1), (.0256, 1)]
    dark = '#e0553a'
    slab(p, [(.014, .047), (.030, .046), (.052, .033), (.034, .030), (.031, .019), (.015, .021)], flat, f3, dark)
    for ant in ([(.033, .041), (.036, .039), (.045, .058), (.042, .060)],
                [(.040, .037), (.041, .034), (.056, .044), (.055, .047)]):
        slab(p, ant, flat, f3, dark)
    slab(p, [(.008, -.029), (.030, -.020), (.035, -.033), (.025, -.047), (.009, -.043)], flat, f3, '#ffa37a')
    for leg in ([(-.002, .034), (.005, .035), (.004, .018)], [(-.012, .028), (-.006, .031), (-.004, .014)],
                [(-.020, .017), (-.015, .021), (-.010, .006)], [(-.023, .002), (-.018, .007), (-.011, -.005)]):
        slab(p, leg, flat, f3, dark)
    slab(p, [(.027, .034), (.031, .0315), (.035, .034), (.033, .0385), (.029, .0385)], [(-.0268, 1), (.0268, 1)], f3, INK)
    # lascas de gelo
    for base, tip, r in [((0, yc - .052, zc + .058), (0, yc - .074, zc + .084), .012),
                         ((.004, yc - .040, zc + .068), (.006, yc - .046, zc + .096), .009),
                         ((0, yc + .054, zc - .050), (0, yc + .078, zc - .070), .011),
                         ((-.004, yc + .058, zc + .030), (-.004, yc + .080, zc + .040), .008)]:
        cone(p, base, tip, r, FROST, 5, tipcolor='#c4f0ff')
    line_eye(p, zc + .073, y=yc + .004, radius=.009, wire=.0027)
    tube(p, [(0, yc, zc - .070), (0, yc, zc - .084)], [.0032, .0032], STEEL, 5)
    hook(p, (0, yc, zc - .080), .082, .032, 90, .0033, sides=5)
    return [p]


def krill():
    """Bolota de krill rosa congelado com cristais de gelo."""
    p = Part('krill_ball')
    c = Vector((0, -.010, .000))
    rad = (.031, .062, .068)
    rnd = random.Random(7)
    pinks = ['#ffa1a1', '#ffa1a1', '#e58c94', '#ffa1c4', '#ffb8a1']
    blob(p, c, rad, lambda k, j: rnd.choice(pinks), seg=9, rings=6, noise=.07, seed=3)

    def surf(lat, lon):
        la, lo = math.radians(lat), math.radians(lon)
        d = Vector((math.cos(la) * math.cos(lo), math.cos(la) * math.sin(lo), math.sin(la)))
        pt = c + Vector((d.x * rad[0], d.y * rad[1], d.z * rad[2]))
        n = Vector((d.x / rad[0], d.y / rad[1], d.z / rad[2])).normalized()
        return pt, n
    # krill: virgulas alaranjadas com olhinho preto
    for i, (lat, lon, spin) in enumerate([(35, 20, 30), (-10, -35, 100), (-42, 30, -20), (10, 75, 60), (48, -70, 140), (-35, 180, 50),
                                          (-30, 110, 10), (-45, -140, 120),
                                          (15, -110, 0)]):
        pt, n = surf(lat, lon)
        ref = Vector((0, 0, 1)) if abs(n.z) < .9 else Vector((1, 0, 0))
        t0 = n.cross(ref).normalized()
        t1 = n.cross(t0)
        t = t0 * math.cos(math.radians(spin)) + t1 * math.sin(math.radians(spin))
        col = ('#f05050', '#f07b50', '#e0553a')[i % 3]
        tube(p, [pt - n * .001 - t * .017, pt + n * .007 - t * .006, pt + n * .008 + t * .006, pt + n * .001 + t * .016],
             [.0062, .0075, .0062, .0025], bands([col, col, '#ffa37a']), 4)
        w = n.cross(t)
        for s in (-1, 1):
            cone(p, pt + n * .006 - t * .013 + w * s * .0035, pt + n * .0095 - t * .014 + w * s * .0078, .0028, INK, 3)
    # cristais de gelo
    for lat, lon, ln, w in [(62, 90, .036, .012), (38, -80, .034, .011), (-25, 96, .026, .010), (-52, -100, .030, .011)]:
        pt, n = surf(lat, lon)
        tube(p, [pt - n * .012, pt + n * ln * .55, pt + n * ln], [w, w * .85, .0006],
             lambda k, j: (FROST if k >= 1 else (ICE, '#84d4f7')[j % 2]), 5)
    line_eye(p, c.z + rad[2] - .004, y=c.y, radius=.009, wire=.0027)
    tube(p, [(0, c.y, c.z - rad[2] + .004), (0, c.y, c.z - rad[2] - .008)], [.0032, .0032], STEEL, 5)
    hook(p, (0, c.y, c.z - rad[2] - .004), .075, .030, 90, .0033, sides=5)
    return [p]


# ------------------------------------------------------------------ Scientific Lure
def fantasma():
    """Peixinho-isca verde-agua com o esqueleto aparente e olhos glow verdes."""
    p, g = Part('fantasma_fish'), Part('fantasma_eyes', 'glow')
    yc = .004
    sec = [(.112, .004, .0035), (.098, .013, .010), (.070, .0185, .0135), (.030, .0195, .014), (-.020, .016, .012),
           (-.060, .010, .008), (-.090, .005, .004)]
    ph = math.pi / 8
    rows = [[(rx * math.cos(a), yc + ry * math.sin(a), z) for a in [ph + math.tau * j / 8 for j in range(8)]]
            for z, ry, rx in sec]

    def skin(k, j):
        if k in (-1, 0):
            return '#d8fff0'
        back, side, belly = '#50d0b0', '#84ecd4', '#c8fff0'
        if k == 1:
            back, side = '#84ecd4', '#b4f8e6'
        return {0: side, 1: back, 2: side, 3: ('#74e0c8' if k % 2 else side), 4: belly, 5: belly, 6: belly,
                7: ('#74e0c8' if k % 2 else side)}[j] if j not in (3, 7) else ('#9cf2de', '#84ecd4')[k % 2]
    p.loft(rows, skin)

    def radii(z):
        for (z0, ry0, rx0), (z1, ry1, rx1) in zip(sec, sec[1:]):
            if z1 <= z <= z0:
                t = (z0 - z) / (z0 - z1)
                return ry0 + (ry1 - ry0) * t, rx0 + (rx1 - rx0) * t
        return sec[-1][1], sec[-1][2]

    def on(z, ang, s, lift=1.0):
        ry, rx = radii(z)
        a = math.radians(ang)
        # corpo octogonal: face lateral plana em x = rx*cos(22.5)
        x = min(rx * math.cos(a), rx * math.cos(ph)) * lift + .0012
        return (s * x, yc + ry * math.sin(a) * lift, z)
    bone = '#ffffff'
    for s in (-1, 1):
        tube(p, [on(z, 6, s) for z in (.058, .030, -.020, -.060, -.088)], [.0024, .0024, .0022, .0018, .0012], bone, 4)
        for z in (.050, .031, .012, -.007, -.026, -.045, -.062):
            ry, rx = radii(z)
            k = .9 if z > -.03 else .75
            tube(p, [on(z, 6, s), on(z - .010, -52 * k, s, 1.02)], [.0021, .0012], bone, 3)
            tube(p, [on(z, 6, s), on(z - .009, 50 * k, s, 1.02)], [.0021, .0012], bone, 3)
        # cranio: orbita escura + olho glow
        tube(p, [(s * .006, yc + .003, .084), (s * .0138, yc + .003, .084)], [.0082, .0078], '#1d4f4a', 6)
        tube(g, [(s * .0138, yc + .003, .084), (s * .0168, yc + .003, .084)], [.0056, .0046], '#50ff7b', 6)
    fx = lambda u, v, d: (d, yc + u, v)
    fin = '#50d0b0'
    slab(p, [(.004, -.084), (.021, -.134), (.006, -.118), (0, -.112), (-.006, -.118), (-.021, -.134), (-.004, -.084)],
         [(-.0028, 1), (.0028, 1)], fx, fin)
    for sgn in (-1, 1):  # raios brancos na cauda
        slab(p, [(sgn * .003, -.092), (sgn * .0165, -.128), (sgn * .0135, -.127)], [(-.0036, 1), (.0036, 1)], fx, bone)
    slab(p, [(.015, .042), (.0235, .014), (.012, -.014)], [(-.0025, 1), (.0025, 1)], fx, fin)
    slab(p, [(-.015, .022), (-.0215, -.002), (-.011, -.012)], [(-.0025, 1), (.0025, 1)], fx, fin)
    line_eye(p, .109, y=yc, radius=.0075, wire=.0022)
    return [p, g]


def moeda():
    """Dobrao pirata grosso com caveira, furado no anzol, borda glow verde."""
    p, g = Part('moeda_coin'), Part('moeda_glow', 'glow')
    cy, cz, R = .004, .030, .050
    n = 14
    circ = lambda x, r: [(x, cy + r * math.cos(a), cz + r * math.sin(a)) for a in [math.tau * (j + .5) / n for j in range(n)]]
    field, rim, edge = '#f0a750', '#f0d150', BRONZE
    p.loft([circ(-.0125, R - .005), circ(-.0092, R), circ(.0092, R), circ(.0125, R - .005)],
           lambda k, j: field if k in (-1, 3) else (edge if k == 1 else (rim, GOLD)[j % 2]))
    g.loft([circ(-.0062, R - .001), circ(-.004, R + .0022), circ(.004, R + .0022), circ(.0062, R - .001)],
           lambda k, j: ('#7bffa1', '#a1ffc0')[j % 2], caps=False)
    S, lift = .030, .0065
    for s in (-1, 1):
        def emboss(contour, color, h0, h1):
            slab(p, contour, [(.0124 + h0, 1), (.0125 + h1, 1)],
                 lambda u, v, d: (s * d, cy + u * S, cz + lift + v * S), color, caps='end' if s > 0 else 'end')
        for m in (-1, 1):  # ossos cruzados
            a, b = Vector((-.95 * m, -.50)), Vector((.90 * m, -1.02))
            d = (b - a).normalized()
            w = Vector((-d.y, d.x)) * .085
            emboss([tuple(q) for q in (a + w, b + w, b + d * .12, b - w, a - w, a - d * .12)], GOLD, 0, .0016 + .0004 * m)
        emboss([(-.30, -.59), (.30, -.59), (.34, -.38), (.56, -.29), (.69, .04), (.59, .39), (.34, .56), (-.26, .59),
                (-.56, .43), (-.68, .14), (-.60, -.23), (-.36, -.37)], '#fff6c8', 0, .0030)
        dark = '#4a3210'
        for m in (-1, 1):
            emboss([(m * u, v) for u, v in [(.09, .08), (.40, .19), (.44, -.02), (.33, -.16), (.14, -.12)]], dark,
                   .0028, .0036)
        emboss([(-.09, -.28), (0, -.12), (.09, -.28)], dark, .0028, .0036)
        for hz in (.0375, -.0375):  # furos
            slab(p, [(.0058 * math.cos(t), hz - lift + .0058 * math.sin(t)) for t in [math.tau * i / 6 for i in range(6)]],
                 [(.0124, 1), (.0131, 1)], lambda u, v, d: (s * d, cy + u, cz + lift + v), INK, caps='end')
    ring(p, (0, cy, cz + .0465), (.0185, 0, 0), (0, 0, .0105), .0026, STEEL, 8, 4)
    ring(p, (0, cy, cz - .0465), (.0185, 0, 0), (0, 0, .0105), .0026, STEEL, 8, 4)
    hook(p, (0, cy, cz - .054), .094, .036, 90, .0036, sides=5)
    return [p, g]


# ------------------------------------------------------------------ CrabCarcass
def carcaca():
    """Pedaco de costela de baleia: carne espectral, gordura, couro e ossos brancos."""
    p = Part('carcaca_ribs')
    x0 = -.017
    f3 = lambda u, v, d: (x0 + u, d, v)
    meat = [(-.092, .045), (-.100, .000), (-.090, -.045), (-.050, -.062), (.000, -.055), (.050, -.064), (.086, -.040),
            (.094, .005), (.084, .048), (.000, .056)]

    def red(k, j):
        if k == -1:
            return '#18505c'
        if k == 0:
            return ('#30888b', '#1f5464')[j % 2]
        return ('#142c42', '#15364b')[j % 2]
    slab(p, meat, [(-.025, .90), (-.014, 1), (.010, 1)], f3, red)

    def fat(k, j):
        if k in (-1, 0):
            return ('#ffe0c8', '#ffd0b4')[j % 2] if k == 0 else '#ffe0c8'
        return ('#374f5e', '#2c4252')[j % 2] if k == 1 else '#2c4252'
    slab(p, meat, [(.010, 1.07), (.023, 1.07), (.032, .95)], f3, fat)
    # espinha com vertebras
    tube(p, [(x0 - .108, .000, .062), (x0 - .05, -.002, .068), (x0, -.003, .070), (x0 + .05, -.002, .068),
             (x0 + .108, .000, .062)], [.011, .013, .013, .013, .011], lambda k, j: (BONE, IVORY)[j % 2], 6)
    for xr in (-.075, -.026, .024, .072):
        x = x0 + xr
        tube(p, [(x - .009, -.002, .068), (x + .009, -.002, .068)], [.0185, .0185], lambda k, j: (BONE, IVORY)[j % 2], 6)
        tube(p, [(x, .000, .080), (x, .004, .094)], [.007, .004], IVORY, 4)
        f = 1 + .0
        pts = [(x, -.004, .060), (x0 + xr * 1.03, -.026, .040), (x0 + xr * 1.06, -.038, .004),
               (x0 + xr * 1.09, -.036, -.044), (x0 + xr * 1.11, -.024, -.080), (x0 + xr * 1.12, -.014, -.099)]
        tube(p, pts, [.010, .0112, .0112, .010, .008, .0042],
             lambda k, j: (BONE, IVORY, BONE, '#ffffff', IVORY, BONE)[j % 6], 6)
    alma = Part('alma', 'glow')
    # nacos de carne presos entre as costelas (da volume)
    for xr, z in ((-.050, -.010), (0.0, .012), (.049, -.014)):
        blob(alma, (x0 + xr * 1.05, -.024, z), (.017, .010, .030), lambda k, j: ('#42f4d6', '#a1ffff')[(j + k) % 2],
             seg=6, rings=3, noise=.08, seed=int(xr * 1000) + 60)
    return [p, alma]


CATALOG = [
    (coral, 'Isca de Coral', 'Standard Lure', 0),
    (ourico, 'Ouriço-Isca', 'Standard Lure', 0),
    (trovao, 'Isca Trovão', 'Standard Boss Lure', 0),
    (congelada, 'Isca Congelada', 'Professional Lure', 0),
    (krill, 'Bola de Krill', 'Professional Lure', 0),
    (fantasma, 'Isca Fantasma', 'Scientific Lure', 0),
    (moeda, 'Dobrão Amaldiçoado', 'Scientific Lure', 0),
    (carcaca, 'Carcaça Assombrada', 'CrabCarcass', 90),
]

if __name__ == '__main__':
    from baitlib import baits_sheet
    H.clear_scene()
    entries, report = [], []
    for make, title, base, turn in CATALOG:
        parts = make()
        meshes, data = export('bait_' + make.__name__, parts)
        count = sum(len(q['t']) // 3 for q in data['parts'])
        lo, hi = data['bounds']['min'], data['bounds']['max']
        cen = [round((a + b) / 2, 3) for a, b in zip(lo, hi)]
        half = [round((b - a) / 2, 3) for a, b in zip(lo, hi)]
        report.append(f'[bait] {make.__name__:10s} tris={count:4d} centro={cen} meia={half}')
        if not 150 <= count <= 700:
            print('[bait] FORA DO ORCAMENTO', make.__name__, count)
        entries.append((title, f'{base}  ·  {count} tri  ·  {2 * half[2]:.2f} m'.replace('.', ','), meshes, turn))
    print('\n'.join(report))
    if '--no-preview' not in sys.argv:
        baits_sheet(entries)
