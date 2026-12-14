"""Bacalhau-do-Artico (Geleira do Norte). Base `Cod` (se debate). Normal + drip (gorro de la com pompom).
Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/bacalhau_artico.py
Saidas: assets/models/fish_bacalhau_artico.htfm, fish_bacalhau_artico_drip.htfm, build/previews/peixes/bacalhau_artico.png

Referencia de verdade (bacalhau-polar, Boreogadus saida):
1. Esguio: bem mais baixo que o bacalhau do Atlantico (altura ~1/6 do comprimento), afinando num pedunculo fino.
2. Cabeca grande e olho grande; o queixo (maxila de baixo) passa um pouco da de cima; barbilhao curtinho no queixo.
3. Tres dorsais e duas anais separadas por vaos (marca da familia); a 1a dorsal e a mais alta, triangular.
4. Cauda bem concava, quase bifurcada; pelvicas na garganta (jugulares), com o 1o raio em filamento.
5. Linha lateral clara correndo pelo flanco (faixa estreita de faces, planejada no anel).
6. Dorso cinza-azulado escuro, flanco prateado, barriga branca. Ilha gelada: as nadadeiras tem a borda branca
   de geada (anel do meio da nadadeira separa a membrana da borda) e cristais/pingentes de gelo nas pontas.
Peixe base: Cod do jogo, 0,77 m, cabeca em -X; o osso dobra entre x=-0,2 e 0,15 (mesmo trecho aqui).
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import kit_linbac as K
import bpy, bmesh, math, random
from mathutils import Vector, Matrix

FID, BASE = "bacalhau_artico", "Cod"

BACK, UPPER, SILVER, SILVER2, BELLY, LATERAL = "#374f5e", "#517287", "#879ba5", "#8794a5", "#ffffff", "#c1d4eb"
FIN, FIN2, FROST, ICE = "#88a0a6", "#8ca6aa", "#ffffff", "#c1e8eb"
MOUTH, LIP, INK = "#283443", "#dcdcdc", "#060814"
# drip: gorro
WOOL, WOOL2, CUFF, POM = "#a83939", "#792828", "#eeeeee", "#ffffff"

# ---------------------------------------------------------------- corpo
# x, centro (z), meia altura em cima, meia altura embaixo, meia largura, recuo do meio do anel (operculo em arco),
# angulo da linha lateral (graus a partir do dorso)
BODY = [
    (-0.371, -0.010, 0.011, 0.008, 0.009, 0.000, 80),   # ponta da maxila de cima
    (-0.352, -0.006, 0.024, 0.016, 0.019, 0.000, 80),
    (-0.322, -0.002, 0.037, 0.030, 0.028, 0.004, 80),   # frente do olho
    (-0.290, 0.001, 0.047, 0.043, 0.035, 0.008, 80),    # olho
    (-0.250, 0.002, 0.055, 0.054, 0.040, 0.020, 80),    # borda do operculo
    (-0.238, 0.002, 0.052, 0.052, 0.038, 0.020, 80),    # degrau: o corpo comeca mais estreito
    (-0.170, 0.004, 0.063, 0.062, 0.044, 0.006, 82),    # nuca
    (-0.080, 0.004, 0.066, 0.065, 0.045, 0.000, 85),    # parte mais alta
    ( 0.070, 0.003, 0.053, 0.052, 0.037, 0.000, 89),
    ( 0.190, 0.001, 0.030, 0.029, 0.020, 0.000, 90),
    ( 0.240, 0.000, 0.017, 0.017, 0.010, 0.000, 90),    # pedunculo fino
    ( 0.262, 0.000, 0.019, 0.019, 0.008, 0.000, 90),    # base da cauda
]
# angulos (a partir do dorso) de um lado; o outro e espelho. A faixa [LL, LL+11] e a linha lateral.
def ring(x, zc, ht, hb, w, bend, ll):
    side = [30, 62, ll, ll + 11, 116]
    angs = [0] + side + [180] + [360 - a for a in reversed(side)]
    pts = []
    for a in angs:
        t = math.radians(a)
        s, c = math.sin(t), math.cos(t)
        h = ht if c > 0 else hb
        y = -w * math.copysign(abs(s) ** 0.85, s) * (1.0 + 0.10 * c)
        pts.append((x + bend * abs(s), y, zc + h * c))
    return pts

M = 12
OPERC = 5                                                 # segmentos antes deste sao a cabeca
def skin(tag):
    if tag < 0:
        return BACK if tag == -1 else SILVER
    s, i = divmod(tag, 100)
    k = i if 1 <= i <= 6 else (13 - i if i >= 7 else 1)   # faixa espelhada: 1 = dorso ... 6 = barriga
    if k == 4 and s < OPERC:                              # a linha lateral nasce atras do operculo
        return SILVER
    return [None, BACK, UPPER, SILVER, LATERAL, SILVER, BELLY][k]

def build_body():
    rows = [ring(*r) for r in BODY]
    return K.loft("corpo", rows, lambda c, n, tag: skin(tag), caps=(True, False))

# ---------------------------------------------------------------- boca, queixo e barbilhao
def jaw():
    """Maxila de baixo: calha que passa um pouco da de cima e encaixa embaixo da cabeca. A borda de cima e
    escura (a fenda da boca aparece de perfil), o resto na cor da garganta."""
    rows = []
    # o ultimo anel some dentro da garganta: a maxila nasce do corpo em vez de terminar num degrau reto
    for x, z, w, d in [(-0.381, -0.017, 0.006, 0.007), (-0.354, -0.021, 0.017, 0.012),
                       (-0.318, -0.027, 0.024, 0.011), (-0.282, -0.027, 0.020, 0.006)]:
        rows.append([(x, -w, z + d * 0.35), (x, -w * 1.08, z - d * 0.2), (x, -w * 0.55, z - d),
                     (x, w * 0.55, z - d), (x, w * 1.08, z - d * 0.2), (x, w, z + d * 0.35)])
    def color(c, n, tag):
        if tag < 0:
            return SILVER2 if tag == -2 else LIP
        i = tag % 100
        return MOUTH if i in (0, 1, 5) else (BELLY if i == 3 else LIP)
    return K.loft("queixo", rows, color)

def barbel():
    return P.tube("barbilhao", [(-0.366, 0, -0.030), (-0.364, 0, -0.040), (-0.356, 0, -0.047)],
                  [0.0036, 0.0026, 0.0012], 3, SILVER2)

# ---------------------------------------------------------------- nadadeiras com geada
def fin_y(name, pts, height, rays, sweep, side_z=1, mid=0.74, thick=0.008, z_of=None, ridge=0.12):
    """Nadadeira no plano XZ (dorsal/anal): base de x0 a x1 enterrada no corpo, raios em estacoes impares.
    height(t): altura do raio em t (0..1). side_z: +1 dorsal (para cima), -1 anal (para baixo).
    Membrana azulada perto do corpo e borda branca de geada (anel do meio)."""
    x0, x1 = pts
    n = 2 * rays + 1
    base, tips, th = [], [], []
    for k in range(n):
        t = k / (n - 1)
        x = x0 + (x1 - x0) * t
        zb = z_of(x)
        h = height(t) * (1.0 if k % 2 == 1 or k in (0, n - 1) else 0.86)
        base.append((x, 0.0, zb - side_z * 0.006))
        tips.append((x + sweep * h, 0.0, zb + side_z * h))
        th.append(thick if k % 2 == 1 else thick * 0.6)
    def color(c, nn, tag):
        if tag < 0:
            return FIN
        i = tag % 100
        return FROST if i in (2, 3) else (FIN if (tag // 100) % 2 == 0 else FIN2)
    return K.ray_fin(name, base, tips, (0, 1, 0), th, color, mid=mid, ridge=ridge)

def top_z(x):
    for a, b in zip(BODY, BODY[1:]):
        if a[0] <= x <= b[0]:
            u = (x - a[0]) / (b[0] - a[0])
            return K.lerp(a[1] + a[2], b[1] + b[2], u)
    return BODY[-1][1] + BODY[-1][2]

def bot_z(x):
    for a, b in zip(BODY, BODY[1:]):
        if a[0] <= x <= b[0]:
            u = (x - a[0]) / (b[0] - a[0])
            return K.lerp(a[1] - a[3], b[1] - b[3], u)
    return BODY[-1][1] - BODY[-1][3]

def tri_h(hmax, peak, tip_round=0.0):
    """Altura em t: sobe ate o pico e desce (triangulo de bordo de ataque reto)."""
    def h(t):
        v = t / peak if t < peak else 1 - (t - peak) / (1 - peak) * 0.85
        return 0.006 + hmax * max(v, 0.0) ** 0.8
    return h

def dorsals():
    # a 1a dorsal e a mais alta e a mais pontuda (triangulo de bordo de ataque reto), as outras sao baixas e longas
    return [fin_y("d1", (-0.152, -0.066), tri_h(0.088, 0.32), 4, 0.22, z_of=top_z),
            fin_y("d2", (-0.030, 0.098), tri_h(0.046, 0.30), 3, 0.25, z_of=top_z),
            fin_y("d3", (0.122, 0.212), tri_h(0.036, 0.35), 3, 0.25, z_of=top_z)]

def anals():
    return [fin_y("a1", (-0.040, 0.098), tri_h(0.040, 0.30), 3, 0.30, side_z=-1, z_of=bot_z),
            fin_y("a2", (0.122, 0.212), tri_h(0.034, 0.35), 3, 0.25, side_z=-1, z_of=bot_z)]

def caudal():
    """Cauda bem concava: dois lobos pontudos e a forquilha funda no meio; borda branca de geada."""
    base, tips, th = [], [], []
    n = 11
    for k in range(n):
        u = k / (n - 1)
        zb = 0.019 - 0.038 * u
        a = math.radians(42 - 84 * u)
        fork = abs(u - 0.5) * 2              # 0 no meio, 1 nas pontas
        R = 0.072 + 0.068 * fork ** 1.4
        if k % 2 == 0 and 0 < k < n - 1:
            R *= 0.93
        base.append((0.250, 0.0, zb))
        tips.append((0.252 + R * math.cos(a) * (0.9 + 0.3 * fork), 0.0, zb * 0.5 + R * math.sin(a) * 1.05))
        th.append(0.009 if k % 2 == 1 else 0.006)
    def color(c, nn, tag):
        i = tag % 100
        return FROST if i in (2, 3) else (FIN if (tag // 100) % 2 == 0 else FIN2)
    return K.ray_fin("cauda", base, tips, (0, 1, 0), th, color, mid=0.74, ridge=0.12)

def pectorals():
    """Peitoral logo atras do operculo, na meia altura, deitada para tras e um pouco para fora."""
    out = []
    for s in (-1, 1):
        base, tips, th = [], [], []
        n = 7
        for k in range(n):
            u = k / (n - 1)
            z = 0.016 - 0.030 * u
            L = 0.050 + 0.030 * math.sin(math.pi * (0.25 + 0.6 * (1 - u))) * (1.0 if k % 2 == 1 else 0.94)
            base.append((-0.232, s * 0.030, z))
            tips.append((-0.232 + L, s * (0.030 + L * 0.42), z - 0.012 - L * 0.15))
            th.append(0.007 if k % 2 == 1 else 0.004)
        nrm = Vector((0.42 * s, -1.0, 0.0)).normalized()     # plano que contem a base (Z) e o raio
        out.append(K.ray_fin("peitoral", base, tips, nrm, th,
                             lambda c, nn, tag: FIN if (tag // 100) % 2 == 0 else FIN2))
    return out

def pelvics():
    """Pelvicas jugulares na garganta, com o primeiro raio comprido (filamento)."""
    out = []
    for s in (-1, 1):
        base, tips, th = [], [], []
        for k, (L, dz) in enumerate([(0.060, -0.030), (0.040, -0.020), (0.032, -0.014)]):
            base.append((-0.236 + k * 0.006, s * 0.014, -0.046))
            tips.append((-0.236 + k * 0.006 + L * 0.8, s * (0.020 + k * 0.004), -0.046 + dz - L * 0.25))
            th.append(0.005)
        out.append(K.ray_fin("pelvica", base, tips, (0, 1, 0), th, FIN))
    return out

# ---------------------------------------------------------------- cristais de geada
def shard(name, p, d, L, r, color):
    """Cristal de gelo facetado (bipiramide de 3 lados), a base enterrada na ponta da nadadeira."""
    p, d = Vector(p), Vector(d).normalized()
    u = d.orthogonal().normalized()
    v = d.cross(u)
    bm = bmesh.new()
    a = bm.verts.new(p - d * L * 0.15)
    ringv = [bm.verts.new(p + d * L * 0.30 + (u * math.cos(t) + v * math.sin(t)) * r) for t in
             (0.3, 2.4, 4.5)]
    tip = bm.verts.new(p + d * L)
    for i in range(3):
        bm.faces.new((a, ringv[(i + 1) % 3], ringv[i]))
        bm.faces.new((ringv[i], ringv[(i + 1) % 3], tip))
    return K.finish(name, bm, color)

def frost_crystals():
    """Pingentes de gelo pendurados nas anais e cristais na ponta da 1a dorsal e dos lobos da cauda."""
    c = []
    for x in (0.020, 0.150):                                   # pingentes embaixo das anais
        z = bot_z(x) - (0.036 if x < 0.1 else 0.030)
        c.append(shard("pingente", (x + 0.010, 0, z), (0.15, 0, -1), 0.030, 0.0055, ICE))
    c.append(shard("cristal", (-0.118, 0, top_z(-0.118) + 0.080), (0.30, 0, 1), 0.028, 0.006, FROST))
    c.append(shard("cristal", (0.368, 0, 0.101), (0.8, 0, 0.6), 0.024, 0.005, FROST))    # pontas dos lobos
    c.append(shard("cristal", (0.368, 0, -0.101), (0.8, 0, -0.6), 0.024, 0.005, FROST))
    return c

# ---------------------------------------------------------------- montagem
def build():
    body = build_body()
    pieces = [body, jaw(), barbel()] + dorsals() + anals() + [caudal()] + pectorals() + pelvics()
    pieces += P.eye(body, x=-0.296, z=0.012, r=0.021, look=(0.3, 0.1))
    pieces += frost_crystals()
    return pieces

# ---------------------------------------------------------------- drip: gorro de la com pompom
# Piada: o bacalhau da Geleira passa frio. Gorro de tricô vermelho com barra branca dobrada (canelado = cor
# alternada por face) e listra branca, caido para tras com folga ("slouchy"), e um pompom felpudo em cima.
# O aro passa logo acima do olho na frente e desce na nuca; fica todo em x <= -0,20 (osso da cabeca).
def beanie():
    c = Vector((-0.276, 0.0, 0.030))
    tilt = math.radians(-11)                        # frente mais alta que a nuca
    ex = Vector((math.cos(tilt), 0, -math.sin(tilt)))
    ez = Vector((math.sin(tilt), 0, math.cos(tilt)))
    ey = Vector((0, 1, 0))
    A, B = 0.074, 0.050                             # semi-eixos do aro (comprimento, largura)
    spec = [(1.00, 0.000, 0.000), (1.07, 0.024, 0.000), (0.95, 0.027, 0.002),   # barra dobrada
            (0.92, 0.050, 0.006), (0.76, 0.076, 0.014), (0.46, 0.094, 0.024)]   # copa, caindo para tras
    segs = 12
    rows = [[c + ex * (A * k * math.cos(t) + back) + ey * (B * k * math.sin(t)) + ez * h
             for t in K.angles_(segs)] for k, h, back in spec]
    def color(cc, n, tag):
        if tag == -2:
            return WOOL
        s_, i = divmod(tag, 100)
        rib = i % 2 == 0
        if s_ <= 1:
            return CUFF if rib else "#dcdcdc"
        if s_ == 3:
            return CUFF
        return WOOL if rib else WOOL2
    hat = K.loft("gorro", rows, color, caps=(False, True))
    top = c + ex * spec[-1][2] + ez * (spec[-1][1] + 0.010)
    # pompom: bola de la encaroçada (icosfera com os vertices empurrados ao acaso: tufos, nao joia)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.025)
    rnd = random.Random(4)
    for k, v in enumerate(bm.verts):
        v.co *= rnd.uniform(0.86, 1.16)
        v.co += top + ez * 0.014
    pom = K.finish("pompom", bm, lambda cc, n, tag: POM if n.z > -0.2 else "#eeeeee")
    return [hat, pom]

def build_drip(pieces):
    return pieces + beanie()

if __name__ == "__main__":
    P.clear()
    parts = build()
    print("[artico] tris por peca:", {o.name: K.tri_count([o]) for o in parts})
    P.export(FID, parts, base=BASE)
    P.clear()
    P.export(FID + "_drip", build_drip(build()), base=BASE)
    P.sheet([FID])
    if os.environ.get("CLOSE"):
        K.closeup(FID, os.environ["CLOSE"], views=((0, 0), (90, 0), (15, 35), (0, 180)))
