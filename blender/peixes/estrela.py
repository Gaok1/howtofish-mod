"""Estrela-do-mar Giratoria (Recife, assinatura). Base: SeaUrchin (rigida, MeshFilter, sem ossos).
Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/estrela.py
Saidas: assets/models/fish_estrela.htfm, fish_estrela_drip.htfm, build/previews/peixes/estrela.png

Deitada no plano XY, centrada na origem, dorso em +Z (o C# gira a estrela inteira no eixo vertical, como shuriken).
Um braco aponta para +Y. Sem cara (o dono achou a carinha brava feia em 14/12; o rosto saiu).

O que faz uma estrela-do-mar parecer estrela-do-mar (estudo de estrela-almofada / Protoreaster):
1. Disco central pequeno e abaulado de onde saem 5 bracos iguais a 72 graus; o vale entre os bracos e redondo, nao
   um V; braco largo na raiz, afinando ate uma ponta romba.
2. Secao do braco em almofada: base chata, dorso alto e redondo (a crista corre pelo meio do braco); as pontas vivas
   ficam um pouco arrebitadas.
3. Placas do esqueleto: uma fileira de nodulos na crista (carinais) e as placas da borda (marginais) em cor de
   contraste - sao as "pintas". Aqui cada placa e uma face da malha.
4. Embaixo: base clara, sulco ambulacral no meio de cada braco com duas fileiras de pes ambulacrais (pezinhos com
   ventosa), boca no centro.
5. No disco: um pentagono de nodulos na base das cristas, um nodulo no centro e o madreporito (plaquinha clara
   fora do centro, entre dois bracos) - o disco e o "rosto" de uma estrela de verdade.

Drip: shuriken de verdade. A estrela vai montada numa lamina de aco de 5 pontas (fio chanfrado, pontas afiadas
passando 6 cm das pontas dos bracos) com um cubo de aco no centro. Girando no ataque, a silhueta vira estrela ninja.
"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import plib as P
import bpy, bmesh, math
from mathutils import Vector, Matrix

# Paleta do jogo (blender/palette.png)
CORAL, KNOB, MARG = "#ff6700", "#b30c00", "#ffd2a1"
PEACH, CREAM, GROOVE = "#ffbea1", "#ffd2a1", "#f09050"
SUCKER, MOUTH, MADRE = "#875e51", "#3c1414", "#ffe8a1"
STEEL, STEEL_L, STEEL_D, HOLE = "#bababa", "#eeeeee", "#787878", "#222222"

NA = 5
ARM0 = 90.0                      # braco-cabeca para +Y
R_TIP = .165                     # centro -> ponta do braco
RV = .066                        # raio do vale entre bracos (bracos grossos na raiz, disco largo)
Z_RIM = .014                     # altura da borda acima da base
D_ROUND = .034                   # distancia da borda em que o dorso chega ao alto (arredondamento)
# altura do dorso (acima da base) pelo raio: disco alto, ponta mais baixa
TOP_H = [(0, .078), (.03, .075), (.06, .066), (.10, .051), (.14, .037), (.17, .029)]
# meio braco (s ao longo, w de lado; w<0 = lado horario): vale, borda 1, borda 2, ombro da ponta, ponta
_c, _s = math.cos(math.radians(36)), math.sin(math.radians(36))
HALF = [(RV * _c, -RV * _s), (.082, -.0450), (.116, -.0340), (.150, -.0200), (R_TIP, 0.0),
        (.150, .0200), (.116, .0340), (.082, .0450)]
NC = len(HALF)                   # colunas por braco
N = NA * NC                      # vertices por anel
TIP = 4                          # coluna da crista/ponta dentro do braco
# aneis do centro de cima ate o centro de baixo: (tipo, fracao do contorno)
ROWS = [("top", .12), ("top", .34), ("top", .56), ("top", .76), ("top", .91),
        ("rim", 1.0), ("bot", .80), ("mouth", .25)]


def arm_dir(k):
    a = math.radians(ARM0 + 72 * k)
    return Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))


def outline():
    pts = []
    for k in range(NA):
        u, v = arm_dir(k)
        for s, w in HALF:
            pts.append(u * s + v * w)
    return pts


OUTLINE = outline()


def interp(tab, x):
    if x <= tab[0][0]:
        return tab[0][1]
    for (a, fa), (b, fb) in zip(tab, tab[1:]):
        if x <= b:
            return fa + (fb - fa) * (x - a) / (b - a)
    return tab[-1][1]


def dist_outline(p):
    best = 9.0
    for i in range(N):
        a, b = OUTLINE[i], OUTLINE[(i + 1) % N]
        ab = b - a
        t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
        best = min(best, (a + ab * t - p).length)
    return best


def curl(r):
    """Pontas arrebitadas: sobe em cima e embaixo, cresce para a ponta."""
    return 2.6 * max(0.0, r - .075) ** 2


def top_z(p):
    r = p.length
    u = min(1.0, dist_outline(p) / D_ROUND)
    return Z_RIM + (interp(TOP_H, r) - Z_RIM) * math.sqrt(1 - (1 - u) ** 2) + curl(r)


def build_corpo():
    rows = []
    for kind, t in ROWS:
        row = []
        for i, o in enumerate(OUTLINE):
            p = o * t
            col = i % NC
            if kind == "top":
                z = top_z(p)
            elif kind == "rim":
                z = Z_RIM + curl(p.length)
            elif kind == "edge":
                z = .003 + curl(p.length)
            elif kind == "bot":
                # sulco ambulacral: a crista de baixo sobe e forma o canal dos pezinhos
                z = {TIP: .0045, TIP - 1: .0015, TIP + 1: .0015}.get(col, 0.0) + curl(p.length)
            else:
                z = .004
            row.append((p.x, p.y, z))
        rows.append(row)
    bands = len(ROWS) - 1

    def color(c, n, f):
        if f.index >= bands * N:          # tampas: alto do disco e boca
            return CORAL if f.index == bands * N else MOUTH
        b, i = divmod(f.index, N)
        col = i % NC                      # face i liga as colunas i-1 e i
        if b <= 3:                        # dorso
            return CORAL
        if b == 4:                        # placas marginais, alternadas
            return MARG if col in (2, 3, 6, 7) else CORAL
        if b == 5:                        # parede de baixo da borda
            return PEACH
        if col in (TIP, TIP + 1):         # sulco ambulacral
            return GROOVE
        return PEACH

    return P.section_mesh("corpo", rows, color)


def build_nodulos(body):
    """Nodulos carinais: fileira de piramides baixas de 5 lados na crista de cada braco, afundadas no dorso e
    alinhadas a normal (pintas com volume, rombas como as da estrela-almofada; diminuem para a ponta)."""
    out = []
    spots = [(Vector((0, 0, 0)), .0130, .0068, Vector((0, 1, 0)))]          # nodulo central do disco
    for k in range(NA):
        u, v = arm_dir(k)
        for s, rk, hk in ((.034, .0115, .0060), (.066, .0122, .0062), (.097, .0108, .0055),
                          (.126, .0092, .0046), (.150, .0072, .0036)):
            spots.append((u * s, rk, hk, u))
    for q, rk, hk, u in spots:
            p, n = surface_point(body, q.x, q.y)
            t1 = (u - n * u.dot(n)).normalized()
            t2 = n.cross(t1)
            bm = bmesh.new()
            ring = [bm.verts.new(p - n * .002 + t1 * rk * math.cos(a) + t2 * rk * math.sin(a)) for a in P.angles(5)]
            apex = bm.verts.new(p + n * hk)
            for i in range(5):
                bm.faces.new((ring[i - 1], ring[i], apex))
            out.append(P._finish("nodulo", bm, KNOB))
    return out


def build_madreporito(body):
    """Plaquinha clara e achatada no disco, entre o braco de +Y e o seguinte."""
    a = math.radians(ARM0 + 36)
    q = Vector((math.cos(a), math.sin(a), 0)) * .040
    p, n = surface_point(body, q.x, q.y)
    return P.tube("madreporito", [p - n * .002, p + n * .0028], [(.0085, .0085), (.0072, .0072)], 6,
                  lambda c, nn, f: MADRE, up=(1, 0, 0))


def build_pes():
    """Duas fileiras de pes ambulacrais no sulco, curtinhos, com ventosa escura na ponta."""
    feet = []
    for k in range(NA):
        u, v = arm_dir(k)
        for s in (.060, .098):
            for side in (-1, 1):
                base = u * s + v * side * .0085
                lift = curl(s)
                pts = [(base.x, base.y, .004 + lift), (base.x, base.y, -.0010 + lift)]
                feet.append(P.tube("pe", pts, [.0050, .0060], 4,
                                   lambda c, n, f: SUCKER if f.index == 5 else CREAM))
    return feet


def surface_point(body, x, y):
    hit, p, n, _ = body.ray_cast(Vector((x, y, 1.0)), Vector((0, 0, -1)))
    assert hit, (x, y)
    return p, n.normalized()


def build_shuriken(body):
    """Lamina de aco de 5 pontas na cintura da estrela: chanfro de cima claro, fio afiado, chanfro de baixo escuro.
    As pontas passam 6 cm das pontas dos bracos; o aco aparece em volta dos bracos e nos vales."""
    zc = .0125                             # rente ao alto da borda: a tampa de baixo fica dentro do corpo
    blade = []
    for k in range(NA):
        u, v = arm_dir(k)
        a = math.radians(ARM0 + 72 * k - 36)
        blade.append(Vector((math.cos(a), math.sin(a), 0)) * .096)          # vale: o aco aparece entre os bracos
        blade.append(u * .124 - v * .047)
        blade.append(u * .224)                                               # ponta afiada
        blade.append(u * .124 + v * .047)
    rows = [[(p.x * .78, p.y * .78, zc + .0042) for p in blade],
            [(p.x, p.y, zc) for p in blade],
            [(p.x * .78, p.y * .78, zc - .0042) for p in blade]]
    nb = len(blade)

    def col(c, n, f):
        if f.index < nb:
            return STEEL_L if f.index % 4 in (2, 3) else STEEL       # facetas das pontas brilham
        return STEEL_D
    plate = P.section_mesh("lamina", rows, col)
    # cubo de aco no alto do disco, com furo escuro (o furo do shuriken)
    p, n = surface_point(body, 0, 0)
    hub_rows = []
    for rr, dz in ((.030, -.004), (.029, .0045), (.021, .0075), (.012, .0060)):
        hub_rows.append([(rr * math.cos(a), rr * math.sin(a), p.z + dz) for a in P.angles(8)])
    hub = P.section_mesh("cubo", hub_rows, lambda c, nn, f: HOLE if f.index == 25 else
                         (STEEL_L if 8 <= f.index < 16 else STEEL))
    return [plate, hub]


def bbox(objs):
    pts = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
    return (Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))),
            Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts))))


def center(objs, dz=None):
    """So centra em Z: em XY o centro do disco ja e a origem (eixo do giro). Centrar pela caixa deslocaria o
    eixo, porque a estrela de 5 bracos nao e simetrica em Y. O drip usa o mesmo dz do normal."""
    if dz is None:
        lo, hi = bbox(objs)
        dz = -(lo.z + hi.z) / 2
    off = Matrix.Translation((0, 0, dz))
    for o in objs:
        o.data.transform(off)
    return dz


def build(drip=False):
    P.clear()
    body = build_corpo()
    pieces = [body] + build_nodulos(body) + [build_madreporito(body)] + build_pes()
    if drip:
        pieces += build_shuriken(body)
    return pieces


if __name__ == "__main__":
    pieces = build()
    lo, hi = bbox(pieces)
    dz = center(pieces)
    size = hi - lo
    L = round(size.x, 4)                   # mesmo comprimento nos dois, para o C# escalar igual
    print(f"[estrela] tamanho {size.x:.3f} x {size.y:.3f} x {size.z:.3f}")
    P.export("estrela", pieces, base="SeaUrchin", length=L)
    pieces = build(drip=True)
    center(pieces, dz)
    P.export("estrela_drip", pieces, base="SeaUrchin", length=L)
    P.sheet(["estrela"])
