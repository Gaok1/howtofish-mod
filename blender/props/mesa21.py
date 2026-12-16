"""Mesa de 21 do pirata (1.2.90), no casino das tres ilhas do mod.
Uso: python mesa21.py   -> assets/models/prop_mesa21.htfm (axis="world")
Blender: o jogador fica em +Y, o pirata em -Y, Z para cima, origem no chao (as pernas descem 0,25 m para chao torto).
Partes: mesa (colisor caixa), mostra_jogo (cartas, fichas, baralho: contornadas ao olhar), luz (vela, brilho).
"""
import sys
sys.dont_write_bytecode = True
import bpy, bmesh, math, os
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE)); sys.path.insert(0, HERE)
import htflib as H
from mochila import box, cyl, join, finish

OUT = os.path.join(os.path.dirname(os.path.dirname(HERE)), "assets", "models", "prop_mesa21.htfm")
WOOD, WOOD_D, WOOD_L, IRON, IRON_L = "#8a5a12", "#5a3a10", "#9a6a30", "#323232", "#4a4a52"
FELT, FELT_D, GOLD, GOLD_D = "#1f6a6c", "#174f52", "#f0bb50", "#a88439"
RED, NAVY, CREAM, BONE, BLACK, ROPE = "#a83939", "#2c3f6b", "#f4e2c8", "#ebe3c1", "#222222", "#d8c08a"
TOP = 0.86                       # altura do feltro
A, B, Y0 = 1.02, 0.92, -0.46     # meia elipse: raio em x, em y, e a borda reta do pirata


def dee(k=1.0, n=22, inset=0.0):
    """Contorno em D: reto em -Y (pirata), curvo em +Y (jogadores)."""
    a, b = A * k - inset, B * k - inset
    p = [Vector((a * math.cos(math.pi * i / n), Y0 + inset + b * math.sin(math.pi * i / n), 0)) for i in range(n + 1)]
    return p


def slab(name, pts, z0, z1, color, pts2=None):
    bm = bmesh.new()
    lo = [bm.verts.new((p.x, p.y, z0)) for p in pts]
    hi = [bm.verts.new((p.x, p.y, z1)) for p in (pts2 or pts)]
    n = len(pts)
    bm.faces.new(list(reversed(lo))); bm.faces.new(hi)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((lo[i], lo[j], hi[j], hi[i]))
    return finish(name, bm, color)


def band(name, r0, r1, a0, a1, z, color, n=18, c=(0, Y0)):
    """Faixa chata em arco de elipse sobre o feltro."""
    bm = bmesh.new()
    v = []
    for i in range(n + 1):
        t = math.radians(a0 + (a1 - a0) * i / n)
        v.append([bm.verts.new((c[0] + r[0] * math.cos(t), c[1] + r[1] * math.sin(t), z)) for r in (r0, r1)])
    for i in range(n):
        bm.faces.new((v[i][0], v[i][1], v[i + 1][1], v[i + 1][0]))
    return finish(name, bm, color)


def barrel(x, y):
    p = []
    prof = [(-.25, .205), (.02, .215), (.20, .262), (.40, .280), (.60, .262), (.78, .215)]
    seg = 14
    bm = bmesh.new()
    rings = [[bm.verts.new((x + r * math.cos(2 * math.pi * i / seg), y + r * math.sin(2 * math.pi * i / seg), z)) for i in range(seg)] for z, r in prof]
    for a, b in zip(rings, rings[1:]):
        for i in range(seg):
            bm.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i]))
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    def stave(c, n, f):
        k = int(round(math.atan2(c.y - y, c.x - x) / (2 * math.pi / seg) - .5)) % 3
        return (WOOD, WOOD_L, WOOD_D)[k]
    p.append(finish("barril", bm, stave))
    for z, r in ((.07, .238), (.24, .281), (.56, .281), (.72, .240)):
        p.append(cyl("aro", (x, y, z - .022), (x, y, z + .022), r, IRON_L if z in (.24, .56) else IRON, seg))
    return p


DIG = {"2": ["111", "001", "111", "100", "111"], "1": ["110", "010", "010", "010", "111"]}


def digits(text, M, s, color, depth=.012, name="num"):
    """Numero em blocos no plano XZ local (frente +Y)."""
    out = []
    w = len(text) * 4 - 1
    for k, ch in enumerate(text):
        for r, row in enumerate(DIG[ch]):
            c = 0
            while c < 3:
                if row[c] == "1":
                    e = c
                    while e + 1 < 3 and row[e + 1] == "1":
                        e += 1
                    cx = (k * 4 + (c + e) / 2 + .5) - w / 2
                    o = box(name, (-cx * s, 0, (2 - r) * s), ((e - c + 1) * s, depth, s), color, 0)
                    o.data.transform(M)
                    out.append(o)
                    c = e
                c += 1
    return out


def skull(M, k, color, dark):
    p = [box("cr", (0, 0, .020 * k), (.092 * k, .020, .070 * k), color, .012 * k), box("mx", (0, 0, -.030 * k), (.056 * k, .018, .034 * k), color, .005 * k)]
    for s in (-1, 1):
        p.append(box("olho", (s * .022 * k, .006, .014 * k), (.022 * k, .014, .022 * k), dark, 0))
        p.append(box("osso", (0, -.006, -.010 * k), (.200 * k, .010, .018 * k), color, .003, rot=(0, s * 32, 0)))
        p.append(box("dente", (s * .009 * k, .006, -.036 * k), (.004 * k, .012, .020 * k), dark, 0))
    p.append(box("nariz", (0, .006, -.006 * k), (.010 * k, .014, .012 * k), dark, 0))
    for o in p:
        o.data.transform(M)
    return p


def card(x, y, rot, face=True, z=None, red=False, pips=1):
    """Carta deitada no feltro: creme com desenho simples, ou o verso vermelho com losango dourado."""
    z = TOP + .004 if z is None else z
    M = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(rot), 4, 'Z')
    p = [box("carta", (0, 0, 0), (.088, .126, .005), CREAM if face else GOLD, 0)]
    if face:
        ink = RED if red else BLACK
        for i in range(pips):
            off = (i - (pips - 1) / 2) * .042
            p.append(box("naipe", (0, off, .0032), (.026, .026, .0016), ink, 0, rot=(0, 0, 45)))
        for s in (-1, 1):
            p.append(box("canto", (s * .032, s * .050, .0032), (.010, .014, .0016), ink, 0))
    else:
        p += [box("verso", (0, 0, .0030), (.076, .114, .002), RED, 0), box("los", (0, 0, .0044), (.034, .034, .0016), GOLD, 0, rot=(0, 0, 45))]
    for o in p:
        o.data.transform(M)
    return p


def chips(x, y, n, color, z=None, r=.030):
    z = TOP if z is None else z
    p = []
    for i in range(n):
        j = .0022 * math.sin(i * 2.4 + x * 9)
        p.append(cyl("ficha", (x + j, y - j, z + i * .0115), (x + j, y - j, z + i * .0115 + .0100), r, color if i % 2 == 0 else CREAM, 10))
    return p


def mesa():
    p = []
    for x in (-.56, .56):
        p += barrel(x, -.06)
    # viga e painel da frente com a bandeira
    p.append(box("viga", (0, -.06, .775), (1.50, .16, .07), WOOD_D, .010))
    for i in range(5):
        p.append(box("tabua", (-.272 + .136 * i, .170, .445), (.128, .034, .60), (WOOD_L, WOOD, WOOD_L, WOOD, WOOD_L)[i], .006))
    for z in (.20, .69):
        p.append(box("trava", (0, .192, z), (.72, .020, .050), WOOD_D, .005))
    p.append(box("bandeira", (0, .196, .445), (.44, .014, .36), BLACK, .004))
    p += skull(Matrix.Translation((0, .210, .500)), 1.25, BONE, BLACK)
    p += digits("21", Matrix.Translation((0, .206, .335)), .020, GOLD)
    # tampo
    p.append(slab("saia", dee(.965), .795, .835, WOOD_D))
    p.append(slab("tampo", dee(1.0), .835, TOP + .018, WOOD))
    # borda de corda grossa na curva
    e = dee(1.0, 30)
    for i in range(30):
        p.append(cyl("corda", (*(e[i].xy), TOP + .016), (*(e[i + 1].xy), TOP + .016), .026, ROPE if i % 2 else "#bc9f6a", 7))
    p.append(box("borda_r", (0, Y0 + .015, TOP + .010), (2.04, .050, .045), WOOD_L, .010))
    for x in (-A + .01, A - .01):
        p.append(cyl("no", (x, Y0 + .012, TOP - .020), (x, Y0 + .012, TOP + .050), .040, GOLD_D, 10))
    return p


def feltro():
    p = [slab("feltro", dee(1.0, 26, .055), TOP + .010, TOP + .0195, lambda c, n, f: FELT if n.z > .5 else FELT_D)]
    z = TOP + .0205
    p.append(band("arco1", (.60, .50), (.618, .516), 12, 168, z, GOLD))
    p.append(band("arco2", (.40, .30), (.412, .310), 12, 168, z, GOLD))
    for a in (38, 90, 142):
        t = math.radians(a)
        c = (.80 * math.cos(t), Y0 + .70 * math.sin(t))
        p.append(band("aposta", (.066, .066), (.078, .078), 0, 360, z, GOLD, 16, c))
    # "21" deitado entre os arcos, lido por quem joga
    M = Matrix.Translation((0, Y0 + .405, z)) @ Matrix.Rotation(math.radians(90), 4, 'X') @ Matrix.Rotation(math.pi, 4, 'Z') @ Matrix.Scale(-1, 4, (1, 0, 0))
    d = digits("21", Matrix.Translation((0, Y0 + .405, z)) @ Matrix.Rotation(math.radians(90), 4, 'X'), .020, GOLD, .002)
    p += d
    return p


def jogo():
    z = TOP + .0225
    p = []
    # cartas do pirata (uma virada) e tres maos na curva
    p += card(-.060, Y0 + .150, 3, True, z, red=True, pips=2) + card(.045, Y0 + .150, -4, False, z)
    for a, r1, hand in ((38, -58, ((True, 2), (False, 1))), (90, 0, ((False, 1), (True, 2))), (142, 58, ((False, 1), (True, 2)))):
        t = math.radians(a)
        cx, cy = .50 * math.cos(t) * 1.04, Y0 + .60 * math.sin(t) * .98
        for k, (red, pips) in enumerate(hand):
            if a == 90:
                continue
            off = (k - .35) * .060
            p += card(cx + off * math.cos(math.radians(r1)), cy + off * math.sin(math.radians(r1)) + .006 * k, r1 + (k * 8 - 4), True, z + .006 * k, red, pips)
        n, col = ((7, RED), (4, NAVY), (5, GOLD_D))[int((a - 38) / 52)]
        p += chips(.80 * math.cos(t), Y0 + .70 * math.sin(t), n, col, z)
    # bandeja de fichas e dobroes do pirata
    p.append(box("bandeja", (-.50, Y0 + .115, z + .008), (.34, .100, .020), WOOD_D, .005))
    for i, (col, n) in enumerate(((RED, 9), (NAVY, 11), (GOLD_D, 8), (BLACK, 10))):
        p += chips(-.620 + i * .080, Y0 + .115, n, col, z + .018)
    for i, (x, y) in enumerate(((-.83, -.24), (-.79, -.19), (-.85, -.17), (-.81, -.22), (-.76, -.25))):
        p.append(cyl("dobrao", (x, y, z + .010 * (i == 3)), (x, y, z + .008 + .010 * (i == 3)), .027, GOLD, 10))
    # caixa do baralho
    p.append(box("sapata", (.44, Y0 + .135, z + .034), (.130, .190, .068), BLACK, .010))
    p.append(box("sapata_t", (.44, Y0 + .150, z + .070), (.104, .140, .008), GOLD_D, .002))
    p += card(.44, Y0 + .245, 0, False, z + .012)
    # faca cravada numa carta
    p += card(.80, -.20, 24, True, z, False, 1)
    tip, up = Vector((.80, -.20, TOP)), Vector((.22, -.10, 1)).normalized()
    p.append(cyl("lamina", tip, tip + up * .15, .004, "#bcc4c8", 4, .016))
    p.append(cyl("guarda", tip + up * .148, tip + up * .160, .030, GOLD, 8))
    p.append(cyl("cabo", tip + up * .160, tip + up * .245, .013, "#54321c", 7, .016))
    p.append(cyl("pomo", tip + up * .243, tip + up * .262, .019, GOLD, 8))
    # garrafa de rum
    gx, gy = .72, Y0 + .115
    p += [cyl("garrafa", (gx, gy, z), (gx, gy, z + .135), .042, "#2c4a35", 9), cyl("ombro", (gx, gy, z + .135), (gx, gy, z + .175), .042, "#2c4a35", 9, .015),
          cyl("gargalo", (gx, gy, z + .175), (gx, gy, z + .225), .015, "#2c4a35", 8), cyl("rolha", (gx, gy, z + .225), (gx, gy, z + .243), .012, "#bc8f71", 7),
          cyl("rotulo", (gx, gy, z + .045), (gx, gy, z + .100), .0430, CREAM, 9)]
    # castical de caveira
    sx, sy = -.235, Y0 + .125
    p += [box("cv", (sx, sy, z + .042), (.074, .078, .062), BONE, .016), box("cv_m", (sx, sy + .006, z + .010), (.050, .060, .022), BONE, .005)]
    for s in (-1, 1):
        p.append(box("cv_o", (sx + s * .018, sy + .038, z + .042), (.020, .010, .020), BLACK, 0))
    p.append(cyl("vela", (sx, sy, z + .070), (sx, sy, z + .135), .016, CREAM, 8, .014))
    return p


def luz():
    sx, sy = -.235, Y0 + .125
    z = TOP + .0225 + .135
    return [cyl("chama", (sx, sy, z + .004), (sx, sy, z + .020), .006, "#ffab00", 6, .011, "glow"), cyl("chama2", (sx, sy, z + .020), (sx, sy, z + .052), .011, "#ffffa1", 6, .001, "glow")]


def build():
    H.clear_scene()
    objs = [join(mesa() + feltro(), "mesa", "default", "box"), join(jogo(), "mostra_jogo"), join(luz(), "luz", "glow")]
    H.export_model(OUT, objects=objs, axis="world")
    print("[mesa21]", {o.name: len(o.data.polygons) for o in objs})
    return objs


if __name__ == "__main__":
    build()
