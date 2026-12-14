"""Linguado-Remendado (Cemiterio de Navios). Base `Halibut` (se debate). Normal + drip (mastro com bandeira pirata).
Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/linguado_remendado.py
Saidas: assets/models/fish_linguado_remendado.htfm, fish_linguado_remendado_drip.htfm,
        build/previews/peixes/linguado_remendado.png

Referencia: um linguado (halibute) feito de retalhos, como boneco de pano velho achado num navio afundado.
Tracos de linguado que ficam: deitado de lado, os dois olhos no lado de cima (perto da borda dorsal), boca torta
na ponta, franja dorsal/anal em volta, pedunculo curto. Tracos de pano que mandam na leitura:
1. Corpo-almofada: as costuras afundam e os paineis entre elas estufam (de perfil ele e gordo e ondulado, o
   oposto do linguado-polar, que e uma lamina). Contorno de cima com "cinturas" onde passam as costuras.
2. Cabeca de estopa clara (cara de boneco de pano) costurada num corpo marrom (o pano do linguado original) com
   poucos retalhos de cor (ferrugem, azul-marinho, ocre) em blocos de faces; as bordas caem em arestas, nada de
   cor cortando face. Antes era colcha inteira de 6 cores em grade: lia como xadrez, nao como remendo.
3. Pontos de costura em X em relevo, linha creme, atravessando as costuras; remendo quadrado costurado por cima.
4. Olho de botao preto com linha em X; o outro olho coberto por um tapa-olho com tira atravessando a cabeca.
5. Franja de feltro rasgada (raios de tamanho desigual, dois rasgos) e cauda rasgada em V.
6. Boca costurada: fenda escura com pontos atravessados.
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import kit_linbac as K
import bpy, bmesh, math, random
from mathutils import Vector, Matrix

FID, BASE = "linguado_remendado", "Halibut"

BROWN, BURLAP, RUST, NAVY, OCHRE, MOSS = "#543a1c", "#887c51", "#793e28", "#37485e", "#a88439", "#515e37"
FELT, FELT2, THREAD, BLACK, MOUTH = "#3c2914", "#5e4a37", "#ebd7c1", "#1b1e19", "#1e1918"
WOOD, WOOD2, ROPE, FLAG, BONE = "#794928", "#54361c", "#bca371", "#18191e", "#ebdec1"

# ---------------------------------------------------------------- corpo-almofada
# x, borda dorsal, borda ventral, dorso, lado cego, costura? (anel de costura afunda e aperta o contorno)
BODY = [
    (-0.630, 0.030, -0.062, 0.016, -0.010, 0),   # focinho
    (-0.598, 0.122, -0.152, 0.042, -0.018, 0),
    (-0.540, 0.215, -0.240, 0.064, -0.024, 0),   # olhos
    (-0.470, 0.282, -0.302, 0.074, -0.028, 0),
    (-0.400, 0.312, -0.326, 0.074, -0.028, 1),   # costura cabeca/corpo
    (-0.300, 0.362, -0.374, 0.083, -0.031, 0),
    (-0.160, 0.388, -0.392, 0.088, -0.032, 0),   # estofado
    (-0.030, 0.378, -0.380, 0.082, -0.031, 0),
    ( 0.090, 0.330, -0.334, 0.070, -0.027, 1),   # costura do meio
    ( 0.210, 0.296, -0.298, 0.070, -0.026, 0),
    ( 0.360, 0.180, -0.182, 0.050, -0.020, 0),
    ( 0.470, 0.074, -0.074, 0.026, -0.012, 1),   # costura do pedunculo
    ( 0.548, 0.066, -0.066, 0.016, -0.009, 0),   # base da cauda
]
TOP_U = [0.0, 0.12, 0.28, 0.50, 0.72, 0.88, 1.0]      # j=3 (u=0,5) e a costura do meio
BOT_U = [0.72, 0.28]
SEAM_ROWS = [i for i, r in enumerate(BODY) if r[5]]

def ring(x, yD, yV, zT, zB, seam):
    if seam:                               # a costura aperta o contorno: "cintura" de almofada
        yD, yV = yD * 0.95, yV * 0.95
    pts = []
    for j, u in enumerate(TOP_U):
        if u in (0.0, 1.0):
            z = 0.004
        else:
            z = zT * math.sin(math.pi * u) ** 0.45
            if seam:
                z *= 0.80
            if j == 3:
                z *= 0.86
        pts.append((x, yD + (yV - yD) * u, z))
    for u in BOT_U:
        pts.append((x, yD + (yV - yD) * u, zB * math.sin(math.pi * u) ** 0.7))
    return pts

def edge(x, side):
    return K.interp(BODY, x, 1 if side > 0 else 2)

# Mapa da colcha: uma letra por face do dorso (linha = face i de 1 a 6, da borda dorsal para a ventral;
# coluna = segmento s de 0 a 11, da cabeca para o rabo). Retalhos retangulares de tamanhos diferentes, sempre
# fechando em arestas da malha; as costuras fundas (aneis 4, 8, 11 e a linha do meio) cortam a colcha.
QUILT = [
    # s: 0123 4567 890 1      (cabeca de estopa clara: o tapa-olho preto e a tira aparecem nela)
    "UUUU BRRB BBB B",   # i=1
    "UUUU BRRB BNN B",   # i=2
    "UUUU BBBB BNN B",   # i=3
    "UUUU BBBB BBB B",   # i=4
    "UUUU BBBO OBB B",   # i=5
    "UUUU BBBO OBB B",   # i=6   (o ocre no meio de baixo: a frente fica marrom, separando a cara de estopa)
]
QUILT = [row.replace(" ", "") for row in QUILT]
FABRIC = {"B": BROWN, "R": RUST, "O": OCHRE, "N": NAVY, "U": BURLAP, "G": MOSS}

def panel(tag):
    if tag < 0:
        return BURLAP
    s, i = divmod(tag, 100)
    if i not in range(1, 7) or s >= len(QUILT[0]):
        return BROWN                       # lado cego: o pano original
    return FABRIC[QUILT[i - 1][s]]

def build_body():
    rows = [ring(*r) for r in BODY]
    return K.loft("corpo", rows, lambda c, n, tag: panel(tag), caps=(True, False))

# ---------------------------------------------------------------- costuras e remendo
def seam_stitches(body):
    """Pontos em X atravessando as costuras: na linha do meio, nos aneis de costura e em fronteiras de retalho."""
    pcs = []
    pts = []
    for x, u in ((-0.165, 0.28), (0.030, 0.72), (0.30, 0.50)):         # bordas dos retalhos e linha do meio
        y = edge(x, 1) + (edge(x, -1) - edge(x, 1)) * u
        pts.append(((x, y), (1, 0, 0)))
    for r, us in ((4, (0.24, 0.74)),):                                 # costura cabeca/corpo
        x, yD, yV = BODY[r][:3]
        for u in us:
            pts.append(((x, (yD + (yV - yD) * u) * 0.95), (0, 1, 0)))
    for (x, y), t in pts:
        p, n = K.surface(body, (x, y, 1), (0, 0, -1))
        pcs.append(K.stitch("ponto", p, n, Vector(t), 0.068, 0.015, 0.010, THREAD))
    return pcs

def sewn_patch(body, c=(0.225, 0.150), w=0.150, h=0.120, turn=14, color=MOSS, stitch=True):
    """Remendo quadrado costurado por cima (com bainha), torto em relacao a malha: e o que quebra a grade dos
    retalhos chapados. Um ponto em X num canto."""
    c, turn = Vector((c[0], c[1], 0)), math.radians(turn)
    rot = Matrix.Rotation(turn, 3, 'Z')
    grid = []
    for b in (-1, 0, 1):
        row = []
        for a in (-1, 0, 1):
            q = c + rot @ Vector((a * w / 2, b * h / 2, 0))
            p, n = K.surface(body, (q.x, q.y, 1), (0, 0, -1))
            row.append((p, n))
        grid.append(row)
    bm = bmesh.new()
    top = [[bm.verts.new(p + n * 0.006) for p, n in row] for row in grid]
    for b in range(2):
        for a in range(2):
            bm.faces.new((top[b][a], top[b][a + 1], top[b + 1][a + 1], top[b + 1][a]))
    ring_ = [top[0][0], top[0][1], top[0][2], top[1][2], top[2][2], top[2][1], top[2][0], top[1][0]]
    low = [bm.verts.new(v.co - Vector((0, 0, 0.012))) for v in ring_[::2]]
    for k in range(4):                     # bainha: um lado por quina (o meio do lado so existe em cima)
        bm.faces.new((ring_[2 * k], ring_[2 * k + 1], ring_[(2 * k + 2) % 8], low[(k + 1) % 4], low[k]))
    pcs = [K.finish("remendo", bm, color)]
    for a, b in ((1, 1),) if stitch else ():
        q = c + rot @ Vector((a * w * 0.38, b * h * 0.36, 0))
        p, n = K.surface(body, (q.x, q.y, 1), (0, 0, -1))
        pcs.append(K.stitch("ponto", p + n * 0.006, n, rot @ Vector((1, 0, 0)), 0.040, 0.011, 0.007, THREAD))
    return pcs

# ---------------------------------------------------------------- franja de feltro rasgada e cauda rasgada
def fringe(side, x0, x1, nrays, hmax, tpeak, tears, seed):
    rnd = random.Random(seed)
    n = 2 * nrays + 1
    base, tips, th = [], [], []
    for k in range(n):
        t = k / (n - 1)
        x = x0 + (x1 - x0) * t
        tt = 0.5 * t / tpeak if t < tpeak else 0.5 + 0.5 * (t - tpeak) / (1 - tpeak)
        h = 0.016 + hmax * math.sin(math.pi * tt) ** 0.7
        ray = k % 2 == 1
        if k in (0, n - 1):
            h *= 0.35
        elif not ray:
            h *= 0.55 if k in tears else 0.86
        else:
            h *= rnd.uniform(0.80, 1.12)
        y = edge(x, side)
        base.append((x - 0.004, y - side * 0.018, 0.0))
        tips.append((x + 0.18 * h, y + side * h, -0.004 if ray else -0.001))
        th.append(0.013 if ray else 0.008)
    return K.ray_fin("dorsal" if side > 0 else "anal", base, tips, (0, 0, 1), th,
                     lambda c, nn, tag: FELT if (tag // 100) % 2 == 0 else FELT2)

def tail():
    """Cauda de pano (o marrom do linguado original) com um rasgo em V no meio, costurado de volta com dois
    pontos atravessando o rasgo, e a ponta de baixo comida."""
    cx = 0.500
    base, tips, th = [], [], []
    n = 9
    for k in range(n):
        u = k / (n - 1)
        y = 0.058 - 0.116 * u
        a = math.radians(40 - 80 * u)
        R = [0.262, 0.292, 0.272, 0.250, 0.150, 0.250, 0.268, 0.236, 0.180][k]
        base.append((0.530, y, 0.0))
        tips.append((cx + R * math.cos(a), R * math.sin(a) * 1.15, -0.004))
        th.append(0.014 if k % 2 == 0 else 0.009)
    fin = K.ray_fin("cauda", base, tips, (0, 0, 1), th,
                    lambda c, nn, tag: FELT2 if (tag // 100) % 2 == 0 else BROWN)
    pcs = [fin]
    # dois pontos atravessando o rasgo: cada um vai de um lobo ao outro (antes ficavam soltos no vao)
    # (linha fina de lobo a lobo, meio frouxa; o losango do ponto em X ali lia como dente)
    for xx, half in ((0.668, 0.026), (0.702, 0.040)):
        pcs.append(P.tube("ponto_cauda", [(xx, half, 0.002), (xx, -half, 0.002)], [0.0042, 0.0042], 3, THREAD))
    return pcs

# ---------------------------------------------------------------- olho de botao, tapa-olho, boca costurada
LOW_EYE, HIGH_EYE = (-0.552, 0.028), (-0.488, 0.150)

def button_eye(body):
    """Botao de quatro furos (creme, borda alta e miolo fundo) pregado com linha escura em X."""
    p, n = K.surface(body, (LOW_EYE[0], LOW_EYE[1], 1), (0, 0, -1))
    n = (n + Vector((-0.2, -0.2, 0))).normalized()
    ex = (Vector((1, 0, 0)) - n * n.x).normalized()
    ey = n.cross(ex)
    r = 0.034
    def ringp(rr, d):
        return [p + ex * rr * math.cos(a) + ey * rr * math.sin(a) + n * d for a in P.angles(7)]
    rows = [ringp(r * 0.95, -0.006), ringp(r, 0.012), ringp(r * 0.72, 0.008)]
    pcs = [K.loft("botao", rows, lambda c, nn, tag: BONE if tag != -2 else "#bcad71", caps=(False, True))]
    pcs.append(K.stitch("linha", p + n * 0.008, n, ex, 0.034, 0.008, 0.006, BLACK))
    return pcs

def eye_patch(body):
    """Tapa-olho de pirata: escudo preto (largo em cima, bico embaixo), abaulado, e a tira larga atravessando a
    cabeca do canto da frente ate a borda dorsal."""
    p, n = K.surface(body, (HIGH_EYE[0], HIGH_EYE[1], 1), (0, 0, -1))
    ex = (Vector((1, 0, 0)) - n * n.x).normalized()
    ey = n.cross(ex)
    shield = [(0.036, 0.032), (0.046, -0.004), (0.0, -0.048), (-0.046, -0.004), (-0.036, 0.032), (0.0, 0.040)]
    turn = math.radians(-35)
    def ringp(k, d):
        out = []
        for a, b in shield:
            a, b = a * math.cos(turn) - b * math.sin(turn), a * math.sin(turn) + b * math.cos(turn)
            out.append(p + ex * a * k + ey * b * k + n * d)
        return out
    rows = [ringp(1.0, -0.004), ringp(0.96, 0.012), ringp(0.62, 0.020)]
    pcs = [K.loft("tapa_olho", rows, BLACK, caps=(False, True))]
    # a tira passa pelo meio do tapa-olho: do canto da frente da cabeca ate a borda dorsal, atras
    c = Vector((HIGH_EYE[0], HIGH_EYE[1], 0))
    a, b = Vector((-0.590, 0.062, 0)), Vector((-0.418, 0.278, 0))
    path = [a.lerp(c, k / 3) for k in range(3)] + [c.lerp(b, k / 3) for k in range(4)]
    bm = bmesh.new()
    rowsv = []
    for k, q in enumerate(path):
        pp, nn = K.surface(body, (q.x, q.y, 1), (0, 0, -1))
        d = (q - c).length
        lift = 0.022 if d < 0.045 else 0.009
        t = (path[min(k + 1, len(path) - 1)] - path[max(k - 1, 0)]).normalized()
        side = t.cross(nn).normalized()
        rowsv.append((bm.verts.new(pp + nn * lift + side * 0.016), bm.verts.new(pp + nn * lift - side * 0.016)))
    for (l0, r0), (l1, r1) in zip(rowsv, rowsv[1:]):
        f = bm.faces.new((l0, r0, r1, l1))
        if f.normal.z < 0:
            f.normal_flip()
    pcs.append(K.finish("tira", bm, BLACK, recalc=False))
    return pcs

def mouth(body):
    path = [Vector((-0.642, -0.012, 0.008)), Vector((-0.630, -0.072, 0.010)), Vector((-0.598, -0.128, 0.014))]
    rows = []
    shape = [(0, 1), (1, 0.35), (1, -0.25), (0, -1), (-1, 0.0)]
    a40 = math.radians(40)
    for k, p in enumerate(path):
        t = (path[min(k + 1, 2)] - path[max(k - 1, 0)]).normalized()
        out = t.cross(Vector((0, 0, 1))).normalized()
        if out.x > 0.2 or out.y > 0.2:
            out = -out
        up = Vector((0, 0, 1))
        o2, u2 = out * math.cos(a40) + up * math.sin(a40), up * math.cos(a40) - out * math.sin(a40)
        w, h = [(0.010, 0.010), (0.012, 0.011), (0.007, 0.007)][k]
        rows.append([p + o2 * a * w + u2 * b * h for a, b in shape])
    pcs = [K.loft("boca", rows, lambda c, n, tag: MOUTH if tag % 100 == 2 and tag >= 0 else BURLAP)]
    for k, u in enumerate((0.3, 0.72)):
        q = K.bez(path[0], path[1], path[2], u)
        t = (K.bez(path[0], path[1], path[2], u + 0.05) - q).normalized()
        nn = (t.cross(Vector((0, 0, 1))) * -1 + Vector((0, 0, 1.2))).normalized()
        pcs.append(K.stitch("ponto_boca", q + nn * 0.006, nn, nn.cross(t), 0.034, 0.009, 0.006, THREAD,
                            cross=False))
    return pcs

# ---------------------------------------------------------------- montagem
def build():
    body = build_body()
    pieces = [body, fringe(+1, -0.548, 0.470, 5, 0.074, 0.40, tears=(4, 8), seed=3),
              fringe(-1, -0.380, 0.470, 5, 0.066, 0.42, tears=(6,), seed=5)] + tail()
    pieces += seam_stitches(body) + sewn_patch(body) + sewn_patch(body, (-0.215, -0.205), 0.125, 0.100, -22, NAVY,
                                                                    stitch=False)
    pieces += button_eye(body) + eye_patch(body) + mouth(body)
    return pieces

# ---------------------------------------------------------------- drip: navio pirata
# Piada: o linguado remendado vira jangada de pirata. Mastro pregado nas costas (com colar de madeira e um
# ponto de costura segurando), cesto da gavea, bandeira preta de caveira e ossos tremulando para tras e estais
# de corda descendo ate o focinho, a cauda e as duas bordas. O mastro fica em x=-0,30 (osso da cabeca inteiro).
MAST_X = -0.300

def mast(body):
    p, n = K.surface(body, (MAST_X, -0.005, 1), (0, 0, -1))
    z0, top = p.z - 0.010, 0.660
    pcs = [K.loft("mastro", [[(MAST_X + r * math.cos(a), r * math.sin(a), z) for a in P.angles(6)]
                             for z, r in [(z0, 0.019), (0.40, 0.016), (top, 0.012)]], WOOD)]
    pcs.append(K.loft("colar", [[(MAST_X + r * math.cos(a), r * math.sin(a), z) for a in P.angles(6)]
                                for z, r in [(z0, 0.036), (p.z + 0.014, 0.034), (p.z + 0.020, 0.024)]], WOOD2))
    # cesto da gavea: barrilzinho aberto em cima, aduelas por cor alternada
    nest = [[(MAST_X + r * math.cos(a), r * math.sin(a), z) for a in P.angles(8)]
            for z, r in [(0.395, 0.040), (0.418, 0.056), (0.448, 0.060), (0.452, 0.052), (0.428, 0.050)]]
    pcs.append(K.loft("gavea", nest, lambda c, nn, tag: WOOD2 if tag < 0 or (tag % 2 == 0) else WOOD,
                      caps=(True, False)))
    return pcs, top

def flag(top):
    """Bandeira com espessura, ondulando (y = onda ao longo de x), e a caveira com ossos dos dois lados."""
    x0, L, z1, z2 = MAST_X + 0.012, 0.330, top - 0.205, top - 0.010
    def wave(x):
        u = (x - x0) / L
        return 0.030 * math.sin(u * math.pi * 1.6) * u
    def droop(x):
        u = (x - x0) / L
        return -0.022 * u * u
    th = 0.004
    rows = []
    for k in range(6):
        x = x0 + L * k / 5
        y, dz = wave(x), droop(x)
        rows.append([(x, y + th, z2 + dz), (x, y + th, z1 + dz * 0.4), (x, y - th, z1 + dz * 0.4),
                     (x, y - th, z2 + dz)])
    pcs = [K.loft("bandeira", rows, FLAG)]
    # caveira (cranio + queixo), olhos e ossos cruzados, como decalque que segue a onda
    xc, zc = x0 + L * 0.47, (z1 + z2) / 2 + 0.006
    skull = [(-0.040, 0.012), (-0.032, 0.040), (0.000, 0.052), (0.032, 0.040), (0.040, 0.012), (0.026, -0.010),
             (0.020, -0.034), (-0.020, -0.034), (-0.026, -0.010)]
    eyes = [[(-0.026, 0.000), (-0.006, 0.000), (-0.008, 0.020), (-0.024, 0.020)],
            [(0.006, 0.000), (0.026, 0.000), (0.024, 0.020), (0.008, 0.020)]]
    bones = [[(-0.074, -0.074), (-0.063, -0.084), (0.074, 0.002), (0.063, 0.012)],
             [(0.063, -0.084), (0.074, -0.074), (-0.063, 0.012), (-0.074, 0.002)]]
    for side in (1, -1):
        for poly, off, col in [(skull, 0.0070, BONE)] + [(e, 0.0085, FLAG) for e in eyes] + \
                              [(bn, 0.0045, BONE) for bn in bones]:
            bm = bmesh.new()
            vs = []
            for a, b in poly:
                x = xc + a
                vs.append(bm.verts.new((x, wave(x) + side * (th + off), zc + b + droop(x) * 0.7)))
            f = bm.faces.new(vs)
            f.normal_update()
            if f.normal.y * side < 0:
                f.normal_flip()
            pcs.append(K.finish("caveira", bm, col, recalc=False))
    return pcs

def rigging(body, top):
    """Estais de corda: do topo do mastro ao focinho, a base da cauda e as duas bordas."""
    pcs = []
    a = Vector((MAST_X, 0.0, top - 0.012))
    for q in [(-0.605, -0.010), (0.470, 0.0), (MAST_X + 0.02, 0.33), (MAST_X + 0.02, -0.345)]:
        p, n = K.surface(body, (q[0], q[1], 1), (0, 0, -1))
        b = p + n * 0.004
        pcs.append(P.tube("estai", [a, b], [0.0045, 0.0045], 3, ROPE))
    return pcs

def build_drip(pieces):
    body = pieces[0]
    m, top = mast(body)
    return pieces + m + flag(top) + rigging(body, top)

if __name__ == "__main__":
    P.clear()
    parts = build()
    print("[remendado] tris por peca:", {o.name: K.tri_count([o]) for o in parts})
    P.export(FID, parts, base=BASE)
    P.clear()
    P.export(FID + "_drip", build_drip(build()), base=BASE)
    P.sheet([FID])
    if os.environ.get("CLOSE"):
        K.closeup(FID, os.environ["CLOSE"])
