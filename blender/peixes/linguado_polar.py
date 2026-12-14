"""Linguado-polar (Geleira do Norte). Base `Halibut` (se debate). Normal + drip (snowboard com fixacoes).
Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/linguado_polar.py
Saidas: assets/models/fish_linguado_polar.htfm, fish_linguado_polar_drip.htfm, build/previews/peixes/linguado_polar.png

Referencia de verdade (linguado-do-artico, Liopsetta glacialis, e o halibute para a cabeca):
1. Deitado de lado, lado dos olhos para cima; os DOIS olhos no lado de cima, saltados em torrinhas, o de cima
   colado na borda dorsal e um pouco atras do de baixo, com uma crista entre eles.
2. Boca pequena e torta na ponta da cabeca, puxada para o lado cego (-Y), cantinho virado para baixo (cara
   emburrada de linguado); a cabeca e rombuda e a borda dorsal sobe de repente acima do olho de cima.
3. Corpo oval-losango, mais largo no primeiro terco; costas abauladas ao longo da espinha, lado cego quase reto.
4. Borda do operculo em arco atras dos olhos, e a peitoral pequena em leque deitada logo atras dela.
5. Franja continua: a dorsal nasce acima do olho de cima e a anal atras da cabeca; as duas correm ate o
   pedunculo, mais altas no meio, com os raios inclinados para tras (bordo recortado).
6. Pedunculo curto e cauda arredondada em leque (a do Liopsetta), deitada no mesmo plano do corpo.
Cor: branco-neve com manchas cinza (inset nas faces do dorso, a cor segue a malha), franja gelo.
Peixe base: Halibut do jogo, 1,435 m, deitado com o lado dos olhos em +Z (o osso dobra entre x=-0,2 e 0,2).
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import kit_linbac as K
import bpy, bmesh, math, random
from mathutils import Vector, Matrix

FID, BASE = "linguado_polar", "Halibut"

SNOW, BLIND = "#ffffff", "#eeeeee"
ICE, ICE2 = "#c1dceb", "#dcdcdc"
GREY, GREY_D = "#acacac", "#888888"
LIP, MOUTH, INK = "#ebd2c1", "#434752", "#060814"
LID = "#616a76"
# drip: fixacoes de snowboard
PLATE, PLATE2, STRAP, STRAP2, METAL = "#282d43", "#18191e", "#ff4500", "#a83939", "#cccccc"

# ---------------------------------------------------------------- corpo
# x, borda dorsal (+Y), borda ventral (-Y), dorso (z), lado cego (z), recuo do meio do anel (opérculo em arco).
# A cabeca e torta: o focinho fica puxado para -Y (lado da boca) e a borda dorsal sobe de repente acima do olho
# de cima, onde a franja dorsal nasce.
BODY = [
    (-0.632, 0.000, -0.086, 0.012, -0.008, 0.000),   # ponta do focinho
    (-0.596, 0.068, -0.142, 0.032, -0.014, 0.000),
    (-0.540, 0.150, -0.192, 0.050, -0.019, 0.006),   # olho de baixo
    (-0.470, 0.206, -0.236, 0.060, -0.022, 0.020),   # olho de cima
    (-0.405, 0.246, -0.270, 0.064, -0.024, 0.036),   # borda do operculo (em arco)
    (-0.392, 0.252, -0.276, 0.057, -0.024, 0.036),   # degrau: a pele do corpo comeca mais baixa
    (-0.260, 0.290, -0.300, 0.060, -0.025, 0.008),
    (-0.110, 0.302, -0.306, 0.056, -0.024, 0.000),   # parte mais larga, no primeiro terco
    ( 0.150, 0.238, -0.240, 0.045, -0.020, 0.000),
    ( 0.400, 0.106, -0.105, 0.025, -0.012, 0.000),
    ( 0.505, 0.052, -0.052, 0.016, -0.009, 0.000),   # pedunculo
    ( 0.548, 0.057, -0.056, 0.013, -0.008, 0.000),   # base da cauda
]
TOP_U = [0.0, 0.13, 0.31, 0.50, 0.69, 0.87, 1.0]      # j = 0..6 por cima, da borda dorsal para a ventral
BOT_U = [0.72, 0.28]                                   # j = 7..8 por baixo, voltando (lado cego quase reto)
M = len(TOP_U) + len(BOT_U)
TOP_FACES = range(1, 7)                                # tag % 100 das faces do dorso

def ring(x, yD, yV, zT, zB, bend):
    pts = []
    for u in TOP_U:
        z = 0.002 if u in (0.0, 1.0) else zT * math.sin(math.pi * u) ** 0.6
        pts.append((x + bend * math.sin(math.pi * u), yD + (yV - yD) * u, z))
    for u in BOT_U:
        pts.append((x + bend * math.sin(math.pi * u), yD + (yV - yD) * u, zB * math.sin(math.pi * u) ** 0.8))
    return pts

def edge(x, side):
    return K.interp(BODY, x, 1 if side > 0 else 2)

# Manchas planejadas na malha: cada uma e o inset de 1 ou 2 faces do dorso (segmento, face), encolhido,
# girado e torto; as de 2 faces dao um borrao de 6 cantos. (faces, escala, tom, giro)
# Os cantos do inset vao para uma elipse (raios em metros) em volta do centro: borrao redondo de 6 cantos.
SPOTS = [([(5, 4), (6, 4)], (.050, .040), 0, 12), ([(7, 2), (7, 3)], (.058, .044), 1, -18),
         ([(8, 5), (8, 4)], (.048, .038), 0, 22), ([(3, 5), (3, 4)], (.026, .022), 0, 30),
         ([(6, 1), (6, 2)], (.030, .024), 1, -25), ([(8, 2), (8, 1)], (.034, .026), 0, 15)]

def build_body():
    def post(bm, rings, lay):
        faces = {f[lay]: f for f in bm.faces}
        rnd = random.Random(11)
        for fl, (rx, ry), tone, turn in SPOTS:
            fs = [faces[s * 100 + i] for s, i in fl]
            keep = [f[lay] for f in fs]
            res = bmesh.ops.inset_region(bm, faces=fs, thickness=0.002, depth=0.0, use_even_offset=True)
            for nf in res["faces"]:
                nf[lay] = keep[0]
            verts = {v for f in fs for v in f.verts}
            c = sum((v.co for v in verts), Vector()) / len(verts)
            nrm = sum((f.normal for f in fs), Vector()).normalized()
            ex = (Vector((1, 0, 0)) - nrm * nrm.x).normalized()
            ey = nrm.cross(ex)
            t0 = math.radians(turn)
            for v in verts:
                d = v.co - c
                a = math.atan2(d.dot(ey), d.dot(ex)) - t0
                k = rnd.uniform(0.88, 1.12)
                px, py = rx * k * math.cos(a), ry * k * math.sin(a)
                v.co = c + ex * (px * math.cos(t0) - py * math.sin(t0)) + ey * (px * math.sin(t0) + py * math.cos(t0)) \
                    + nrm * 0.0015
            for f in fs:
                f[lay] = 9000 + tone
    def color(c, n, tag):
        if tag >= 9000:
            return GREY_D if tag == 9001 else GREY
        if tag < 0:
            return SNOW
        return SNOW if tag % 100 in TOP_FACES else BLIND
    rows = [ring(*r) for r in BODY]
    return K.loft("corpo", rows, color, post=post, caps=(True, False))   # a ponta de tras some na cauda

# ---------------------------------------------------------------- franja (dorsal e anal) e cauda
def fringe(side, x0, x1, nrays, hmax, tpeak):
    """Raios em estacoes pares, membrana nas impares (bordo recortado); raios inclinados para tras."""
    n = 2 * nrays + 1
    base, tips, th = [], [], []
    for k in range(n):
        t = k / (n - 1)
        x = x0 + (x1 - x0) * t
        tt = 0.5 * t / tpeak if t < tpeak else 0.5 + 0.5 * (t - tpeak) / (1 - tpeak)
        h = 0.014 + hmax * math.sin(math.pi * tt) ** 0.75
        ray = k % 2 == 1
        if k in (0, n - 1):
            h *= 0.35
        elif not ray:
            h *= 0.80
        y = edge(x, side)
        base.append((x - 0.004, y - side * 0.016, 0.0))
        tips.append((x + 0.30 * h, y + side * h, -0.005 if ray else -0.002))
        th.append(0.011 if ray else 0.006)
    def color(c, nn, tag):
        k = tag // 100
        return ICE if (k % 2 == 0) else ICE2
    return K.ray_fin("dorsal" if side > 0 else "anal", base, tips, (0, 0, 1), th, color)

def tail():
    cx = 0.505
    base, tips, th = [], [], []
    n = 9
    for k in range(n):
        u = k / (n - 1)
        y = 0.050 - 0.100 * u
        a = math.radians(44 - 88 * u)
        ray = k % 2 == 0
        R = (0.285 if ray else 0.262) * (0.93 if k in (0, n - 1) else 1.0)
        base.append((0.528, y, 0.0))
        tips.append((cx + R * math.cos(a), R * math.sin(a) * 1.08, -0.004))
        th.append(0.013 if ray else 0.007)
    return K.ray_fin("cauda", base, tips, (0, 0, 1), th,
                     lambda c, nn, tag: ICE2 if (tag // 100) % 2 == 0 else ICE)

def pectoral(body):
    base, tips, th = [], [], []
    n = 5
    for k in range(n):
        u = k / (n - 1)
        y = 0.112 - 0.090 * u
        p, nn = K.surface(body, (-0.352, y, 1), (0, 0, -1))
        ray = k % 2 == 0
        L = (0.135 if ray else 0.112) * (1.0 - 0.25 * u)
        base.append(p - Vector((0, 0, 0.003)))
        tips.append(p + Vector((L, 0.055 * (0.5 - u) + 0.016, 0.020)))
        th.append(0.008 if ray else 0.005)
    return K.ray_fin("peitoral", base, tips, (0.0, 0.0, 1), th,
                     lambda c, nn, tag: ICE if (tag // 100) % 2 == 0 else ICE2)

# ---------------------------------------------------------------- olhos saltados e boca
def eyes(body):
    """Os dois no lado de cima: o de baixo no meio da cabeca, o de cima colado na borda dorsal e um pouco
    atras. Cada um sai numa torrinha e olha para cima e para o seu lado."""
    pieces = []
    for x, y, lean in [(-0.552, 0.032, (-0.30, -0.10, 1)), (-0.492, 0.138, (-0.10, 0.45, 1))]:
        p, n = K.surface(body, (x, y, 1), (0, 0, -1))
        d = Vector(lean).normalized()
        # palpebra quase branca (a cinza-escura de antes lia como porca de parafuso) e pupila maior
        pieces += K.eye_bulge(body, p + d * 0.3, -d, 0.027, segs=7, skin=SNOW, lid=ICE2, look=(0.25, 0.0), lid_w=1.07,
                              height=0.85,
                              pupil=0.66, up_hint=(1, 0, 0), along=(0, 1, 0) if y > 0 else (0, -1, 0))
    return pieces

def mouth():
    # Fenda torta na borda da cabeca, do focinho ate o canto embaixo do olho de baixo; o corte do anel e
    # inclinado 40 graus para a fenda aparecer vista de cima.
    path = [Vector((-0.643, -0.022, 0.007)), Vector((-0.632, -0.082, 0.009)), Vector((-0.596, -0.136, 0.012))]
    rows = []
    shape = [(0, 1), (1, 0.35), (1, -0.25), (0, -1), (-1, 0.0)]
    for k, p in enumerate(path):
        t = (path[min(k + 1, 2)] - path[max(k - 1, 0)]).normalized()
        out = t.cross(Vector((0, 0, 1))).normalized()
        if out.x > 0.2 or out.y > 0.2:
            out = -out
        up = Vector((0, 0, 1))
        a40 = math.radians(40)
        o2, u2 = out * math.cos(a40) + up * math.sin(a40), up * math.cos(a40) - out * math.sin(a40)
        w, h = [(0.012, 0.012), (0.014, 0.013), (0.008, 0.008)][k]
        rows.append([p + o2 * a * w + u2 * b * h for a, b in shape])
    return K.loft("boca", rows, lambda c, n, tag: MOUTH if tag % 100 == 2 and tag >= 0 else LIP)

# ---------------------------------------------------------------- montagem
def build():
    body = build_body()
    pieces = [body, fringe(+1, -0.545, 0.500, 7, 0.080, 0.42), fringe(-1, -0.385, 0.500, 6, 0.074, 0.40),
              tail(), pectoral(body), mouth()] + eyes(body)
    return pieces

# ---------------------------------------------------------------- drip: o linguado ja e a prancha
# Piada: linguado e chato como prancha, entao o drip parafusa duas fixacoes de snowboard nas costas dele
# (base com disco e parafusos, highback em pe, strap do tornozelo com catraca e strap do bico), em base
# "duck" (+-15 graus), prontas para a bota. As fixacoes ficam inteiras num osso so (x<-0,23 e x>0,23).
def binding(body, x, stance):
    """Uma fixacao no espaco local: eixo do pe ao longo de +Y' (bico para o lado dorsal), X' de lado."""
    p0, _ = K.surface(body, (x, 0.0, 1), (0, 0, -1))
    z0 = p0.z - 0.006
    pcs = []
    # base: placa com pontas arredondadas, cantos chanfrados
    def plate_ring(yy, w, t):
        return [(-w, yy, 0.0), (w, yy, 0.0), (w * 1.02, yy, t * 0.6), (w * 0.9, yy, t), (-w * 0.9, yy, t),
                (-w * 1.02, yy, t * 0.6)]
    rows = [plate_ring(yy, w, 0.014) for yy, w in [(-0.135, 0.030), (-0.118, 0.054), (0.112, 0.054),
                                                   (0.132, 0.034)]]
    pcs.append(K.loft("placa", rows, PLATE2))
    # disco de montagem (a marca da prancha: aluminio no meio da base)
    disc = [[(0.038 * math.cos(a), 0.038 * math.sin(a), zz) for a in P.angles(6)] for zz in (0.012, 0.019)]
    pcs.append(K.loft("disco", disc, lambda c, n, tag: METAL if tag == -2 else PLATE))
    # concha do calcanhar + highback: casca em U aberta para o bico, mais estreita em cima e inclinada para tras;
    # o forro de dentro e laranja (aparece de frente e de 3/4), o casco de fora escuro
    def shell(zz, r, t, lean):
        arc = [math.radians(a) for a in (0, 45, 90, 135, 180)]
        outer = [(r * math.cos(a), -0.060 - r * math.sin(a) * 0.85 - lean, zz) for a in arc]
        inner = [(px * (r - t) / r, py + t * 0.85, zz) for px, py, _ in reversed(outer)]
        return outer + inner
    # highback alto e deitado para tras: e a peca que faz a fixacao ler como fixacao de longe
    hb = [shell(0.004, 0.058, 0.011, 0.0), shell(0.070, 0.055, 0.011, 0.024), shell(0.150, 0.044, 0.010, 0.078),
          shell(0.168, 0.034, 0.009, 0.088)]
    def hb_color(c, n, tag):
        return STRAP if tag >= 0 and 6 <= tag % 100 <= 9 else PLATE
    pcs.append(K.loft("highback", hb, hb_color))
    # strap do tornozelo (arco acolchoado) com catraca, e strap do bico mais baixo
    def strap(yc, top, w, wid, th, name, col):
        pts = [(w * 1.02, yc - 0.010, 0.010), (w * 0.62, yc - 0.004, top * 0.92),
               (-w * 0.62, yc - 0.004, top * 0.92), (-w * 1.02, yc - 0.010, 0.010)]
        return K.loft(name, [[(px, py + b * wid, pz + a * th) for a, b in
                              [(1, 1), (1, -1), (-1, -1), (-1, 1)]] for px, py, pz in pts], col)
    pcs.append(strap(-0.010, 0.074, 0.058, 0.022, 0.007, "strap_tornozelo", STRAP))
    pcs.append(strap(0.092, 0.048, 0.056, 0.013, 0.006, "strap_bico", STRAP2))
    pcs.append(P.box("catraca", (0.050, -0.020, 0.046), (0.014, 0.028, 0.018), METAL, r=(0, -30, 0)))
    m = Matrix.Translation((x, 0.0, z0)) @ Matrix.Rotation(math.radians(stance), 4, 'Z')
    for o in pcs:
        o.data.transform(m)
    return pcs

def build_drip(pieces):
    body = pieces[0]
    return pieces + binding(body, -0.375, -15) + binding(body, 0.335, 15)

if __name__ == "__main__":
    P.clear()
    parts = build()
    print("[polar] tris por peca:", {o.name: K.tri_count([o]) for o in parts})
    P.export(FID, parts, base=BASE)
    P.clear()
    parts = build_drip(build())
    P.export(FID + "_drip", parts, base=BASE)
    P.sheet([FID])
    if os.environ.get("CLOSE"):
        K.closeup(FID, os.environ["CLOSE"])
