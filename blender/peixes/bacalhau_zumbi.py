"""Bacalhau-Zumbi (Cemiterio de Navios). Base `Cod` (se debate). Normal + drip (Frankenstein).
Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/bacalhau_zumbi.py
Saidas: assets/models/fish_bacalhau_zumbi.htfm, fish_bacalhau_zumbi_drip.htfm, build/previews/peixes/bacalhau_zumbi.png

Referencia: bacalhau-do-atlantico (Gadus morhua) morto-vivo. Do bicho de verdade ficam:
1. Corpo pesado e fundo, cabeca grande com a maxila de cima passando a de baixo, barbilhao grande no queixo.
2. Tres dorsais e duas anais (a familia), cauda quadrada (truncada), linha lateral clara.
Do zumbi (o oposto do bacalhau-do-artico, que e esguio e limpo):
3. Corcunda: a nuca sobe e o corpo cai para o rabo; maxila de baixo caida (boca escancarada, ceu da boca escuro).
4. Costelas a mostra SO no lado esquerdo (-Y): o couro some num rombo de borda rasgada em estrela torta (carne
   vermelha na borda), a cavidade escura afunda e a espinha atravessa o MEIO do rombo, com costelas curvas
   penduradas para baixo (inclinadas para tras, ponta solta, uma quebrada) e espinhos curtos para cima. Espinha
   de peixe de desenho animado, nao grade de janela (as barras retas liam como grade; abas triangulares na
   borda e espinha no alto liam como boca com dentes).
5. Olhos leitosos (sem pupila, branco-esverdeado), com a palpebra vermelha de doente.
6. Verde-podre com borroes de podridao (inset torto nas faces, a cor segue a malha); nadadeiras quase inteiras
   com dois ou tres rasgos fundos; cauda mordida num canto.
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import kit_linbac as K
import bpy, bmesh, math, random
from mathutils import Vector, Matrix

FID, BASE = "bacalhau_zumbi", "Cod"

GREEN, GREEN_D, ROT, ROT2, BELLY, LATERAL = "#768852", "#515e37", "#3b4328", "#5b5e37", "#a0b9a5", "#99ac8f"
FLESH, FLESH_D, CAVITY, BONE, BONE_D = "#a85739", "#793e28", "#1e1918", "#ebdec1", "#bca371"
FIN, FIN2, MILK, MILK2, LID = "#5b5e37", "#838851", "#e3ffea", "#c5efe0", "#a85739"
# drip: Frankenstein
HAIR, HAIR2, BOLT, BOLT2, THREAD = "#1b1e19", "#18191e", "#cccccc", "#666666", "#1e1918"

# ---------------------------------------------------------------- corpo corcunda
# x, centro z, meia altura em cima, embaixo, meia largura, recuo (operculo), angulo da linha lateral
BODY = [
    (-0.362, 0.006, 0.012, 0.009, 0.012, 0.000, 70),    # focinho (a maxila de cima passa a de baixo)
    (-0.336, 0.010, 0.031, 0.020, 0.025, 0.000, 70),
    (-0.300, 0.012, 0.049, 0.034, 0.035, 0.004, 72),    # olho
    (-0.255, 0.014, 0.065, 0.052, 0.043, 0.010, 72),
    (-0.215, 0.014, 0.075, 0.068, 0.048, 0.022, 74),    # borda do operculo
    (-0.203, 0.014, 0.071, 0.067, 0.046, 0.022, 74),    # degrau
    (-0.140, 0.018, 0.088, 0.080, 0.052, 0.000, 76),    # corcunda
    (-0.060, 0.014, 0.088, 0.085, 0.053, 0.000, 80),    # rombo das costelas entre este anel...
    ( 0.030, 0.008, 0.074, 0.080, 0.050, 0.000, 84),    # ...e este (e um dente para tras ate o proximo)
    ( 0.110, 0.004, 0.056, 0.060, 0.039, 0.000, 88),
    ( 0.185, 0.002, 0.038, 0.040, 0.026, 0.000, 90),
    ( 0.240, 0.000, 0.026, 0.027, 0.014, 0.000, 90),    # pedunculo
    ( 0.262, 0.000, 0.028, 0.029, 0.010, 0.000, 90),    # base da cauda
]
SIDE_ANG = lambda ll: [30, 58, ll, ll + 10, 118]

def ring(x, zc, ht, hb, w, bend, ll):
    side = SIDE_ANG(ll)
    angs = [0] + side + [180] + [360 - a for a in reversed(side)]
    pts = []
    for a in angs:
        t = math.radians(a)
        s, c = math.sin(t), math.cos(t)
        h = ht if c > 0 else hb
        y = -w * math.copysign(abs(s) ** 0.85, s) * (1.0 + 0.10 * c)
        pts.append((x + bend * abs(s), y, zc + h * c))
    return pts

def surf(x, a, push=0.0):
    """Ponto do lado -Y na pele (sem o recuo do operculo) no angulo a (graus a partir do dorso) e a normal."""
    zc, ht, hb, w = (K.interp(BODY, x, c) for c in (1, 2, 3, 4))
    t = math.radians(a)
    s, c = math.sin(t), math.cos(t)
    h = ht if c > 0 else hb
    p = Vector((x, -w * abs(s) ** 0.85 * (1.0 + 0.10 * c), zc + h * c))
    n = Vector((0, (p.y) / (w * w), (p.z - zc) / (h * h))).normalized()
    return p + n * push, n

# Faces do lado -Y: 1 = dorso ... 6 = barriga; do lado +Y: 7 = barriga ... 11, 0 = dorso (4 e 9: linha lateral).
# Rombo: segmentos 6 e 7 (anel -0,14 a 0,03) do flanco de cima ao de baixo, e um dente para tras no segmento 8.
HOLE = [(s, i) for s in (6, 7) for i in (2, 3, 4, 5)] + [(8, 3), (8, 4)]
# Borroes de podridao: (faces vizinhas, raios, tom, giro). Nada de face inteira pintada (virava xadrez).
BLOTCH = [([(3, 10), (3, 11)], (.026, .016), 0, 18), ([(8, 10), (8, 11)], (.036, .020), 1, -12),
          ([(10, 8), (10, 7)], (.026, .014), 0, 8), ([(9, 2), (9, 3)], (.030, .018), 1, -20),
          ([(7, 9), (7, 10)], (.034, .022), 2, 30)]          # mordida em carne viva no lado limpo (+Y)
MOUTH_ROOF = {(0, 6), (0, 7), (1, 6), (1, 7), (0, 5), (0, 8)}

def skin(tag):
    if tag >= 9100:
        return [ROT, ROT2, FLESH_D][tag - 9100]
    if tag >= 9000:
        return CAVITY if tag == 9001 else (FLESH if tag % 2 == 0 else FLESH_D)
    if tag < 0:
        return GREEN_D
    s, i = divmod(tag, 100)
    if (s, i) in MOUTH_ROOF:
        return CAVITY
    k = i if 1 <= i <= 6 else (13 - i if i >= 7 else 1)
    return [None, GREEN_D, GREEN, GREEN, LATERAL, GREEN, BELLY][k]

def build_body():
    def post(bm, rings, lay):
        faces = {f[lay]: f for f in bm.faces}
        hole = [faces[s * 100 + i] for s, i in HOLE]
        spots = [([faces[s * 100 + i] for s, i in fl], r, tone, turn) for fl, r, tone, turn in BLOTCH]
        rnd = random.Random(21)
        for fs, (rx, ry), tone, turn in spots:
            K.blotch(bm, lay, fs, rx, ry, turn, 9100 + tone, rnd)
        res = bmesh.ops.inset_region(bm, faces=hole, thickness=0.009, depth=0.0, use_even_offset=True)
        rnd = random.Random(13)
        for k, f in enumerate(res["faces"]):
            f[lay] = 9002 + (k % 2)                       # borda de carne rasgada, dois tons
        rim = list({v for f in res["faces"] for v in f.verts} - {v for f in hole for v in f.verts})
        inner = {v for f in hole for v in f.verts}
        # couro rasgado: os cantos da borda, em volta do centro do rombo, vao alternando para fora (ponta de
        # rasgo) e para dentro (aba caida); a borda reta da malha vira um contorno em estrela torta
        c = sum((v.co for v in rim), Vector()) / len(rim)
        rim.sort(key=lambda v: math.atan2(v.co.z - c.z, v.co.x - c.x))
        for k, v in enumerate(rim):
            d = Vector((v.co.x - c.x, 0, (v.co.z - c.z) * 1.6)).normalized()
            v.co += d * ((0.017 if k % 2 == 0 else -0.009) * rnd.uniform(0.7, 1.2))
        for v in inner:                                   # cavidade afunda para o meio do corpo
            v.co += Vector((rnd.uniform(-0.005, 0.005), 0, rnd.uniform(-0.004, 0.004)))
            v.co.y = v.co.y * 0.30 + 0.004
        for f in hole:
            f[lay] = 9001
    rows = [ring(*r) for r in BODY]
    return K.loft("corpo", rows, lambda c, n, tag: skin(tag), caps=(True, False), post=post)

# ---------------------------------------------------------------- espinha e costelas
SPINE = [(-0.152, 0.042), (-0.070, 0.044), (0.010, 0.038), (0.092, 0.028)]

def spine_z(x):
    return K.interp(SPINE, x, 1)

def ribs():
    """Espinha de peixe de desenho atravessando o MEIO do rombo: costelas penduradas para baixo, curvas, abrindo
    para fora junto do couro que sumiu e inclinadas para tras, de ponta solta (a terceira quebrada), e espinhos
    curtos para cima (os neurais). Com a espinha no alto e so costela para baixo, lia como dente de boca."""
    pcs = []
    pcs.append(P.tube("espinha", [(x, -0.024, z) for x, z in SPINE], [0.0080, 0.0088, 0.0080, 0.0055], 4, BONE_D))
    for x, L in [(-0.118, 1.00), (-0.082, 0.95), (-0.046, 0.42), (-0.010, 0.85), (0.020, 0.58)]:
        zs = spine_z(x)
        zc, hb, w = (K.interp(BODY, x, c) for c in (1, 3, 4))
        tip_z = zs + (zc - hb * 0.32 - zs) * L
        pts = [(x, -0.024, zs - 0.004), (x + 0.008, -w * 0.84, (zs + tip_z) / 2 + 0.002),
               (x + 0.018 * L + 0.008, -w * 0.74, tip_z)]
        pcs.append(P.tube("costela", pts, [0.0060, 0.0052, 0.0034], 3, BONE, up=(1, 0, 0)))
    for x, L in [(-0.124, 0.032), (-0.088, 0.036), (-0.052, 0.034), (-0.016, 0.028)]:
        zs = spine_z(x)
        w = K.interp(BODY, x, 4)
        pcs.append(P.tube("neural", [(x, -0.026, zs + 0.004), (x + 0.014, -w * 0.70, zs + L)], [0.0048, 0.0022],
                          3, BONE, up=(1, 0, 0)))
    return pcs

# ---------------------------------------------------------------- boca escancarada e barbilhao
JAW_PIVOT = Vector((-0.292, 0.0, -0.018))
JAW_DROP = 28                                             # graus

def jaw():
    """Maxila de baixo caida: calha com miolo escuro, girada no canto da boca (embaixo do olho)."""
    rows = []
    for x, z, w, d in [(-0.352, -0.010, 0.010, 0.008), (-0.330, -0.014, 0.020, 0.012),
                       (-0.296, -0.022, 0.028, 0.012)]:
        rows.append([(x, -w, z + d * 0.35), (x, -w * 1.08, z - d * 0.2), (x, -w * 0.55, z - d),
                     (x, w * 0.55, z - d), (x, w * 1.08, z - d * 0.2), (x, w, z + d * 0.35)])
    def color(c, n, tag):
        if tag < 0:
            return GREEN_D
        i = tag % 100
        return CAVITY if i == 0 else (GREEN_D if i in (1, 5) else BELLY)
    pcs = [K.loft("queixo", rows, color)]
    # dois dentes tortos na borda da maxila (cunha enterrada, nao palito)
    for x, y, lean in [(-0.342, -0.012, -0.3), (-0.326, 0.016, 0.25)]:
        pcs.append(shard("dente", (x, y, -0.008), (0.1, lean, 1), 0.016, 0.0035, BONE))
    pcs.append(P.tube("barbilhao", [(-0.346, 0.0, -0.018), (-0.338, 0.0, -0.040), (-0.318, 0.0, -0.054)],
                      [0.0045, 0.0032, 0.0012], 3, BELLY))
    m = Matrix.Translation(JAW_PIVOT) @ Matrix.Rotation(math.radians(JAW_DROP), 4, 'Y') \
        @ Matrix.Translation(-JAW_PIVOT)
    for o in pcs:
        o.data.transform(m)
    return pcs

def shard(name, p, d, L, r, color):
    p, d = Vector(p), Vector(d).normalized()
    u = d.orthogonal().normalized()
    v = d.cross(u)
    bm = bmesh.new()
    a = bm.verts.new(p - d * L * 0.25)
    ringv = [bm.verts.new(p + d * L * 0.25 + (u * math.cos(t) + v * math.sin(t)) * r) for t in (0.3, 2.4, 4.5)]
    tip = bm.verts.new(p + d * L)
    for i in range(3):
        bm.faces.new((a, ringv[(i + 1) % 3], ringv[i]))
        bm.faces.new((ringv[i], ringv[(i + 1) % 3], tip))
    return K.finish(name, bm, color)

# ---------------------------------------------------------------- nadadeiras rasgadas
def top_z(x):
    return K.interp(BODY, x, 1) + K.interp(BODY, x, 2)

def bot_z(x):
    return K.interp(BODY, x, 1) - K.interp(BODY, x, 3)

def ragged(name, x0, x1, rays, hmax, peak, side_z, sweep, seed, rip=()):
    """Nadadeira quase inteira (membrana alta entre os raios) com rasgos fundos onde `rip` manda: ali a membrana
    desce ate perto da base e o raio seguinte fica torto e mais curto."""
    rnd = random.Random(seed)
    n = 2 * rays + 1
    base, tips, th = [], [], []
    for k in range(n):
        t = k / (n - 1)
        x = x0 + (x1 - x0) * t
        v = t / peak if t < peak else 1 - (t - peak) / (1 - peak) * 0.8
        h = 0.006 + hmax * max(v, 0) ** 0.8
        lean = 0.0
        if k % 2 == 1:
            h *= rnd.uniform(0.94, 1.04)
            if k - 1 in rip:
                h *= 0.72
                lean = 0.18
        else:
            h *= 0.16 if k in rip else 0.95
        zb = top_z(x) if side_z > 0 else bot_z(x)
        base.append((x, 0.0, zb - side_z * 0.007))
        tips.append((x + (sweep + lean) * h, 0.0, zb + side_z * h))
        th.append(0.008 if k % 2 == 1 else 0.005)
    return K.ray_fin(name, base, tips, (0, 1, 0), th,
                     lambda c, nn, tag: FIN if (tag // 100) % 2 == 0 else FIN2)

def fins():
    out = [ragged("d1", -0.165, -0.065, 4, 0.070, 0.35, 1, 0.25, 1, rip=(6,)),
           ragged("d2", -0.040, 0.090, 4, 0.052, 0.30, 1, 0.22, 2, rip=(6,)),
           ragged("d3", 0.112, 0.205, 3, 0.042, 0.35, 1, 0.22, 3, rip=(2,)),
           ragged("a1", -0.020, 0.090, 4, 0.046, 0.30, -1, 0.25, 4, rip=(4,)),
           ragged("a2", 0.112, 0.205, 3, 0.040, 0.35, -1, 0.22, 5)]
    # cauda quadrada (truncada) com um canto mordido
    base, tips, th = [], [], []
    n = 11
    for k in range(n):
        u = k / (n - 1)
        zb = 0.026 - 0.052 * u
        R = [0.118, 0.122, 0.112, 0.118, 0.110, 0.116, 0.108, 0.070, 0.058, 0.072, 0.098][k]
        tips.append((0.252 + R, 0.0, zb * 0.4 + (0.078 - 0.156 * u)))
        base.append((0.250, 0.0, zb))
        th.append(0.009 if k % 2 == 1 else 0.006)
    out.append(K.ray_fin("cauda", base, tips, (0, 1, 0), th,
                         lambda c, nn, tag: FIN if (tag // 100) % 2 == 0 else FIN2))
    for s in (-1, 1):                                     # peitorais murchas, caidas
        base, tips, th = [], [], []
        for k in range(5):
            u = k / 4
            z = 0.012 - 0.030 * u
            L = (0.074 - 0.020 * u) * (1.0 if k % 2 == 1 else 0.88) * (0.72 if (s < 0 and k == 2) else 1.0)
            base.append((-0.196, s * 0.040, z))
            tips.append((-0.196 + L * 0.9, s * (0.042 + L * 0.30), z - 0.020 - L * 0.40))
            th.append(0.006 if k % 2 == 1 else 0.004)
        out.append(K.ray_fin("peitoral", base, tips, Vector((0.30 * s, -1.0, 0.0)).normalized(), th,
                             lambda c, nn, tag: FIN2 if (tag // 100) % 2 == 0 else FIN))
    for s in (-1, 1):                                     # pelvicas jugulares
        base, tips, th = [], [], []
        for k, (L, dz) in enumerate([(0.056, -0.030), (0.040, -0.020), (0.030, -0.012)]):
            base.append((-0.200 + k * 0.006, s * 0.016, -0.050))
            tips.append((-0.200 + k * 0.006 + L * 0.7, s * (0.022 + k * 0.004), -0.050 + dz - L * 0.3))
            th.append(0.005)
        out.append(K.ray_fin("pelvica", base, tips, (0, 1, 0), th, FIN))
    return out

# ---------------------------------------------------------------- montagem
def build():
    body = build_body()
    pieces = [body] + ribs() + jaw() + fins()
    pieces += P.eye(body, x=-0.298, z=0.024, r=0.019, iris=MILK2, white=MILK, rim=LID, look=(0.0, -0.2))
    return pieces

# ---------------------------------------------------------------- drip: Frankenstein
# Piada: o bacalhau-zumbi ja e verde e costurado de pedacos; o drip assume o monstro do Frankenstein. A cabeca
# foi costurada no corpo: cicatriz em volta do "pescoco" (logo atras do operculo) com pontos em X de linha preta,
# dois parafusos saindo dos lados do pescoco e o cabelo preto de topo chato com franja em dentes na testa.
# Tudo em x <= -0,19 (osso da cabeca), menos a ponta de tras da costura.
NECK_X = -0.209

def hair():
    """Bloco de cabelo de topo chato: secoes em x, base enterrada na cabeca (angulo 70 graus de cada lado),
    lados quase retos e topo plano um pouco inclinado (mais alto na nuca). A frente e uma testa reta e a franja
    sai dela em tres dentes."""
    rows = []
    zs = []
    # (x, topo, angulo da linha do cabelo): na frente a linha sobe para ficar logo acima do olho (sobrancelha
    # pesada do monstro), atras desce pelo lado da cabeca; topo plano subindo devagar para a nuca
    for x, ztop, ang in [(-0.318, 0.082, 30), (-0.302, 0.086, 36), (-0.262, 0.094, 58), (-0.226, 0.100, 66),
                         (-0.198, 0.104, 70)]:
        zc, ht, w = (K.interp(BODY, x, c) for c in (1, 2, 4))
        a = math.radians(ang)
        yb = w * math.sin(a) ** 0.85 * (1.0 + 0.10 * math.cos(a)) * 0.94
        zb = zc + ht * math.cos(a) - 0.002
        wh = yb * 1.10 + 0.006
        zm = zb + (ztop - zb) * 0.35
        rows.append([(x, -yb, zb), (x, -wh, zm), (x, -wh * 0.90, ztop), (x, wh * 0.90, ztop), (x, wh, zm),
                     (x, yb, zb)])
        zs.append((x, zb, ztop, wh))
    def color(c, n, tag):
        if tag < 0:
            return HAIR
        return HAIR2 if tag % 100 == 3 else HAIR          # topo um tom diferente: o corte chato aparece
    pcs = [K.loft("cabelo", rows, color, skip=(0,))]
    # franja: quatro dentes saindo da testa para a frente e para baixo, deitados sobre o focinho
    x0, zb0, zt0, wh0 = zs[0]
    head_top = K.interp(BODY, x0, 1) + K.interp(BODY, x0, 2)
    for yc, wd, ln in [(-0.021, 0.013, 0.020), (-0.007, 0.014, 0.027), (0.007, 0.014, 0.024), (0.021, 0.013, 0.018)]:
        top_y = (yc - wd / 2, yc + wd / 2)
        zt = (head_top + zt0) / 2
        tip_x = x0 - ln
        tip_z = K.interp(BODY, tip_x, 1) + K.interp(BODY, tip_x, 2) + 0.002
        bm = bmesh.new()
        f0 = [bm.verts.new((x0 + 0.002, top_y[0], zt + 0.006)), bm.verts.new((x0 + 0.002, top_y[1], zt + 0.006)),
              bm.verts.new((tip_x, yc, tip_z + 0.003))]
        f1 = [bm.verts.new((x0 + 0.002, top_y[0], head_top - 0.004)),
              bm.verts.new((x0 + 0.002, top_y[1], head_top - 0.004)), bm.verts.new((tip_x + 0.004, yc, tip_z - 0.001))]
        bm.faces.new(list(reversed(f0)))
        bm.faces.new(f1)
        for i, j in ((1, 2), (2, 0)):
            bm.faces.new((f0[i], f1[i], f1[j], f0[j]))
        pcs.append(K.finish("franja", bm, HAIR))
    # costeletas: dentes descendo dos lados do cabelo atras do olho (o bloco deixa de ler como chapeu)
    def ang_at(x):
        return K.interp([(-0.318, 30), (-0.302, 36), (-0.262, 58), (-0.226, 66), (-0.198, 70)], x, 1)
    for s in (-1, 1):
        for x, wd, da in [(-0.262, 0.020, 20), (-0.238, 0.018, 15), (-0.214, 0.016, 18)]:
            a = ang_at(x)
            A, nA = surf(x - wd / 2, a - 4, 0.0)
            B, nB = surf(x + wd / 2, a - 4, 0.0)
            T, nT = surf(x + wd * 0.15, a + da, 0.0)
            bm = bmesh.new()
            vs = []
            for v, n in ((A, nA), (B, nB), (T, nT)):
                if s > 0:
                    v, n = Vector((v.x, -v.y, v.z)), Vector((n.x, -n.y, n.z))
                vs.append((v, n))
            top = [bm.verts.new(v + n * 0.005) for v, n in vs]
            bot = [bm.verts.new(v - n * 0.002) for v, n in vs]
            bm.faces.new(top)
            bm.faces.new(list(reversed(bot)))
            for i, j in ((1, 2), (2, 0)):
                bm.faces.new((top[i], bot[i], bot[j], top[j]))
            pcs.append(K.finish("costeleta", bm, HAIR))
    return pcs

def bolts(body):
    """Parafusos do pescoco: haste enterrada, cabeca sextavada e um chanfro em cima."""
    pcs = []
    for s in (-1, 1):
        p, n = K.surface(body, (-0.168, s * 1.0, 0.022), (0, -s, 0))
        n = (n * 0.7 + Vector((0, s, 0)) * 0.3).normalized()
        u = n.orthogonal().normalized()
        v = n.cross(u)
        rows = []
        for d, r in [(-0.006, 0.0080), (0.018, 0.0080), (0.018, 0.0150), (0.034, 0.0150), (0.039, 0.0110)]:
            rows.append([p + n * d + (u * math.cos(t) + v * math.sin(t)) * r for t in K.angles_(6)])
        pcs.append(K.loft("parafuso", rows, lambda c, nn, tag: BOLT2 if 0 <= tag < 200 else BOLT,
                          caps=(False, True)))
    return pcs

def neck_seam(body):
    """Cicatriz em volta do pescoco: fita escura assentada na pele e pontos em X atravessando."""
    pcs = []
    angs = [0, 30, 60, 90, 120, 150, 180, 210, 240, 270, 300, 330]
    zc, ht, hb = (K.interp(BODY, NECK_X, c) for c in (1, 2, 3))
    def hit(a):
        # segue o degrau atras do operculo, que e em arco (recuado 2,2 cm no meio do flanco)
        t = math.radians(a)
        d = Vector((0, -math.sin(t), math.cos(t)))
        start = Vector((NECK_X + 0.022 * abs(math.sin(t)), 0, zc)) + d * 0.5
        p, n = K.surface(body, start, -d)
        return p, n
    bm = bmesh.new()
    loops = []
    for a in angs:
        p, n = hit(a)
        loops.append((bm.verts.new(p + n * 0.0025 + Vector((-0.0045, 0, 0))),
                      bm.verts.new(p + n * 0.0025 + Vector((0.0045, 0, 0)))))
    for k in range(len(loops)):
        a0, b0 = loops[k]
        a1, b1 = loops[(k + 1) % len(loops)]
        f = bm.faces.new((a0, b0, b1, a1))
        f.normal_update()
        c = f.calc_center_median()
        if f.normal.dot(Vector((0, c.y, c.z - zc))) < 0:
            f.normal_flip()
    pcs.append(K.finish("cicatriz", bm, THREAD, recalc=False))
    for a in (15, 75, 135, 225, 285, 345):
        p, n = hit(a)
        pcs.append(K.stitch("ponto", p + n * 0.002, n, Vector((1, 0, 0)), 0.032, 0.007, 0.007, THREAD))
    return pcs

def build_drip(pieces):
    body = pieces[0]
    return pieces + hair() + bolts(body) + neck_seam(body)

if __name__ == "__main__":
    P.clear()
    parts = build()
    print("[zumbi] tris por peca:", {o.name: K.tri_count([o]) for o in parts})
    P.export(FID, parts, base=BASE)
    P.clear()
    parts = build_drip(build())
    print("[zumbi] drip tris:", K.tri_count(parts))
    P.export(FID + "_drip", parts, base=BASE)
    P.sheet([FID])
    if os.environ.get("CLOSE"):
        K.closeup(FID, os.environ["CLOSE"], views=((0, 0), (90, 0), (15, 35), (0, 180)))
