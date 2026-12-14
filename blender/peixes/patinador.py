"""Peixe-Patinador (assinatura da Geleira). Base: o Dripper do jogo (RunningFish), malha rigida `DripFish`
(MeshFilter) com os tenis `ShoeL`/`ShoeR` como pecas separadas, filhas do mesmo no `DripFish`.
O Patinador troca o tenis por patins de hoquei e, solto no gelo, desliza como disco de volta para a agua.

Uso (da raiz do repo):
  blender --background --factory-startup --python-exit-code 1 --python blender/peixes/patinador.py
Saidas: assets/models/fish_patinador.htfm e fish_patinador_drip.htfm (partes: patinador | patinador_drip,
patim_e, patim_d), build/previews/peixes/patinador.png (folha do kit) e patinador_montado.png (Dripper de tenis
ao lado do Patinador de patins, montados como no prefab).

Referencial: X = comprimento, cabeca em -X, Z para cima, Y largura (esquerda do peixe = -Y, lado do ShoeL).
O corpo e os sapatos do Dripper estao no MESMO espaco de malha (os nos ShoeL/ShoeR so tem a mesma rotacao de -90 em
X do no DripFish), com o pivo de cada sapato na origem. Os patins sao modelados nesse espaco, no lugar dos tenis.

Referencia de verdade (escorpiao-do-mar / cabot do Artico, Myoxocephalus scorpius, achatado como disco):
  1. Cabeca larga e chata, quase tao larga quanto longa; vista de cima e um disco com rabo.
  2. Olhos no alto da cabeca, perto um do outro, olhando para cima e para os lados.
  3. Boca enorme de canto a canto, labios grossos, cantos caidos (cara de poucos amigos).
  4. Espinhos do preoperculo na bochecha, apontados para tras; borda do operculo marcada.
  5. Peitorais gigantes em leque, com raios e faixas escuras; duas dorsais (a da frente espinhosa).
  6. Barriga chata e lisa (bicho de fundo): aqui vira a "sola de disco de hoquei", branca e sem emenda.
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import bpy, bmesh, json, math
from mathutils import Vector, Matrix

FID, BASE = "patinador", "DripFish"

# Paleta (conferida na folha): azul-gelo nas costas, selas azul-marinho, barriga branca de disco.
GELO, GELO_CLARO, GELO_PALIDO = "#71adbc", "#a1e5ff", "#c1e8eb"
NEVE, BRANCO = "#eeeeee", "#ffffff"
SELA, MARINHO, TINTA = "#3980a8", "#1c3f54", "#141822"
LABIO, BOCA = "#c1e3eb", "#1d252f"
# Patins: bota preta-azulada, gola acolchoada azul-gelo, suporte branco, lamina de aco.
BOTA, BOTA_LUZ, SOLA = "#1d282f", "#37485e", "#0d1118"
SUPORTE, ACO, ACO_ESC = "#eeeeee", "#bababa", "#888888"
CADARCO = "#ffffff"

# ---------------------------------------------------------------- helpers proprios
def lerp(a, b, t):
    return a + (b - a) * t

def sweep(name, path, profile, color, up=Vector((0, 0, 1)), scale=None):
    """Perfil 2D (a = para fora, b = para cima) varrido ao longo de path. 'Para fora' = lado esquerdo da
    tangente olhando de cima (path no sentido anti-horario visto de cima => fora da curva)."""
    rows = []
    n = len(path)
    for i, p in enumerate(path):
        p = Vector(p)
        t = (Vector(path[min(i + 1, n - 1)]) - Vector(path[max(i - 1, 0)])).normalized()
        out = t.cross(up).normalized()
        k = scale[i] if scale else 1.0
        rows.append([p + out * a * k + up * b * k for a, b in profile])
    return P.section_mesh(name, rows, color)

def fan(name, roots, tips, normal, thick, rows_t, row_cols, pleat=0.0, notch=0.85, tip_cols=None):
    """Nadadeira em leque com raios: colunas raio/membrana alternadas (a membrana recua, `notch`, e afunda,
    `pleat`, como leque de papel), espessura na base afinando na borda, faixas de cor por linha (rows_t).
    roots/tips: um ponto por raio. normal: lado de cima da nadadeira (para o vinco e a espessura)."""
    nrm = Vector(normal).normalized()
    cols = []
    for j in range(len(tips)):
        cols.append((Vector(roots[j]), Vector(tips[j]), 1))
        if j + 1 < len(tips):
            r = (Vector(roots[j]) + Vector(roots[j + 1])) / 2
            t = (Vector(tips[j]) + Vector(tips[j + 1])) / 2
            cols.append((r, r + (t - r) * notch, -1))
    bm = bmesh.new()
    top, bot = [], []
    for r, t, kind in cols:
        ct, cb = [], []
        for u in rows_t:
            p = r.lerp(t, u)
            h = max(thick * (1 - u) * 0.5, 0.0012)
            off = nrm * pleat * kind * u
            ct.append(bm.verts.new(p + off + nrm * h))
            cb.append(bm.verts.new(p + off - nrm * h))
        top.append(ct); bot.append(cb)
    m = len(rows_t)
    colors = []
    for c in range(len(cols) - 1):
        for k in range(m - 1):
            bm.faces.new((top[c][k], top[c + 1][k], top[c + 1][k + 1], top[c][k + 1])); colors.append(row_cols[k])
            bm.faces.new((bot[c][k + 1], bot[c + 1][k + 1], bot[c + 1][k], bot[c][k])); colors.append(row_cols[k])
        # borda de fora e raiz
        bm.faces.new((top[c][m - 1], top[c + 1][m - 1], bot[c + 1][m - 1], bot[c][m - 1]))
        colors.append((tip_cols or row_cols)[-1])
        bm.faces.new((bot[c][0], bot[c + 1][0], top[c + 1][0], top[c][0])); colors.append(row_cols[0])
    for c in (0, len(cols) - 1):
        for k in range(m - 1):
            bm.faces.new((top[c][k], top[c][k + 1], bot[c][k + 1], bot[c][k])); colors.append(row_cols[k])
    return P._finish(name, bm, lambda c, n, f: colors[f.index])     # poligonos saem na ordem de criacao

def plate(name, outline, thick, color, y0=0.0):
    """Chapa no plano XZ (contorno (x, z)) centrada em y0."""
    o = P.fin(name, outline, thick, color, axis="y")
    o.data.transform(Matrix.Translation((0, y0, 0)))
    return o

def hit(obj, origin, direction):
    ok, p, n, _ = obj.ray_cast(Vector(origin), Vector(direction).normalized())
    assert ok, f"raio nao achou {obj.name} de {origin} para {direction}"
    return p, n

# ---------------------------------------------------------------- corpo
# Anel de 11 vertices: crista dorsal em 0 graus, barriga = UMA face larga entre 152 e 208 (a "sola" lisa).
ANG = [0, 30, 62, 92, 122, 152, 208, 238, 268, 298, 330]
NA = len(ANG)

def ring(x, zc, top, bot, w, ptop=2.3, pbot=4.2, w_dorso=None, curva=0.0):
    """Secao: metade de cima superelipse quase oval, de baixo bem chata (barriga de disco).
    w_dorso: largura que vale no dorso e na sola; `w` so vale no meio do flanco (o degrau do operculo e lateral:
    nas costas a cabeca emenda lisa no corpo). curva: recuo do anel no meio do flanco (borda do operculo em ')')."""
    pts = []
    for a in ANG:
        t = math.radians(a)
        s, c = math.sin(t), math.cos(t)
        p = ptop if c >= 0 else pbot
        ww = w if w_dorso is None else w_dorso + (w - w_dorso) * abs(s) ** 4
        y = ww * math.copysign(abs(s) ** (2 / p), s)
        z = zc + math.copysign(abs(c) ** (2 / p), c) * (top if c >= 0 else bot)
        pts.append((x + curva * abs(s) ** 1.5, y, z))
    return pts

# x, centro z, altura acima, altura abaixo, meia largura. Testa baixa e reta; cabeca mais larga atras dos olhos;
# degrau do operculo em -0.16/-0.148; corpo afina rapido ate o pedunculo fino.
SECOES = [
    (-0.408, -0.040, 0.020, 0.032, 0.092),   # frente achatada (a boca cobre)
    (-0.386, -0.032, 0.048, 0.058, 0.146),   # testa baixa: sobe em rampa ate os olhos
    (-0.340, -0.024, 0.084, 0.074, 0.182),
    (-0.282, -0.020, 0.104, 0.080, 0.200),   # olhos
    (-0.222, -0.020, 0.110, 0.082, 0.206),   # bochecha (espinhos)
    (-0.162, -0.020, 0.110, 0.082, 0.198),   # borda do operculo
    (-0.148, -0.020, 0.108, 0.081, 0.180),   # degrau (so no flanco: ver OPERC_DORSO)
    (-0.070, -0.018, 0.098, 0.078, 0.156),
    ( 0.020, -0.016, 0.086, 0.072, 0.120),
    ( 0.115, -0.013, 0.068, 0.060, 0.082),
    ( 0.205, -0.010, 0.050, 0.046, 0.050),
    ( 0.282, -0.008, 0.036, 0.034, 0.028),
    ( 0.318, -0.008, 0.035, 0.033, 0.021),   # pedunculo
]
SELAS = {7, 9}       # niveis (entre aneis) com sela escura nas costas: sob a 1a dorsal e no fim da 2a
OPERCULO = 5         # nivel do degrau do operculo (fresta escura nos flancos)
CURVA_OPERC = 0.022  # a borda do operculo recua 22 mm no meio do flanco: ')' e nao corte reto
OPERC_DORSO = 0.193  # largura do anel do degrau no dorso e na sola (no flanco ele cai para 0.180)

def body_z(x, which):
    """Altura da crista (which=+1) ou da barriga (-1) em x, interpolando a tabela."""
    for a, b in zip(SECOES, SECOES[1:]):
        if a[0] <= x <= b[0]:
            t = (x - a[0]) / (b[0] - a[0])
            za = a[1] + (a[2] if which > 0 else -a[3] * 0.93)
            zb = b[1] + (b[2] if which > 0 else -b[3] * 0.93)
            return lerp(za, zb, t)
    raise ValueError(x)

def body_w(x):
    for a, b in zip(SECOES, SECOES[1:]):
        if a[0] <= x <= b[0]:
            return lerp(a[4], b[4], (x - a[0]) / (b[0] - a[0]))
    raise ValueError(x)

def build_corpo():
    rows = []
    for k, sec in enumerate(SECOES):
        extra = {}
        if k in (OPERCULO, OPERCULO + 1):
            extra["curva"] = CURVA_OPERC
        if k == OPERCULO + 1:
            extra["w_dorso"] = OPERC_DORSO
        rows.append(ring(*sec, **extra))
    nlev = len(rows) - 1

    def pele(c, n, f):
        if f.index >= nlev * NA:                      # tampas: frente (sob a boca) e pedunculo
            return GELO
        lev, pan = divmod(f.index, NA)
        if pan == 6:
            return BRANCO                             # a sola de disco: uma face so, lisa
        if pan in (5, 7):
            return NEVE
        if lev == OPERCULO and pan in (3, 4, 8, 9):
            return MARINHO                            # fresta do operculo
        if pan in (4, 8):
            return GELO_PALIDO
        sela = lev in SELAS
        if pan in (3, 9):                             # flanco de cima: a sela desce ate aqui
            return SELA if sela else GELO_CLARO
        return SELA if sela else GELO
    return P.section_mesh("corpo", rows, pele)

def build_boca(body):
    """Labios grossos de canto a canto, na frente achatada; friso escuro da boca entre os dois labios."""
    zm = -0.040
    path, sc = [], []
    for k in range(9):
        phi = math.radians(-78 + 156 * k / 8)          # -Y (canto esquerdo) -> frente -> +Y
        d = Vector((-math.cos(phi), math.sin(phi), 0))
        z = zm - 0.016 * abs(math.sin(phi)) ** 3        # cantos caidos
        p, _ = hit(body, (-0.30, 0, z), d)
        path.append(p)
        sc.append(0.55 + 0.45 * math.cos(phi) ** 0.7)
    path.reverse()                                       # anti-horario visto de cima: 'fora' = para a frente
    prof = [(-0.010, 0.024), (0.010, 0.020), (0.014, 0.006), (0.000, 0.000),
            (0.020, -0.008), (0.016, -0.024), (-0.010, -0.030)]
    def cor(c, n, f):
        pan = f.index % len(prof) if f.index < (len(path) - 1) * len(prof) else 0
        return BOCA if pan in (3, 4) else LABIO
    return sweep("boca", path, prof, cor, scale=sc)

def build_espinhos(body):
    """Dois espinhos do preoperculo por lado, nascendo da bochecha e apontando para tras e para fora."""
    out = []
    for s in (-1, 1):
        for z0, ln, up in ((-0.012, 1.15, 0.022),):
            p, n = hit(body, (-0.205, s * 0.5, z0), (0, -s, 0))
            base = p - n * 0.014
            tip = p + Vector((0.070 * ln, s * 0.046 * ln, up))
            mid = base.lerp(tip, 0.40) + n * 0.006
            out.append(P.tube("espinho", [base, mid, tip], [(0.022, 0.016), (0.013, 0.010), (0.002, 0.002)], 4,
                              lambda c, nn, f: MARINHO if (c - tip).length < 0.03 else SELA))
    return out

def raios_peitoral(s):
    """Raizes e pontas dos 5 raios da peitoral (o 1o e o bordo de ataque: a 'mao' que segura o taco no drip)."""
    roots, tips = [], []
    n = 5
    for j in range(n):
        t = j / (n - 1)
        x = lerp(-0.134, -0.072, t)                     # logo atras da borda curva do operculo
        roots.append((x, s * (body_w(x) - 0.014), -0.040 + 0.006 * t))
        ang = math.radians(lerp(-22, 72, t))            # do bordo de ataque (para a frente-fora) ao de tras
        r = 0.172 - 0.020 * t
        lat = r * math.cos(ang)
        tips.append((x + r * math.sin(ang) + 0.01, s * (body_w(x) + lat * 0.86), -0.040 - lat * 0.50))
    return roots, tips

def build_peitoral(s):
    """Leque enorme, raiz na parte baixa do flanco atras do operculo, aberto para o lado e um pouco caido
    (bracos abertos de patinador). Faixas escuras atravessando os raios, como no cabot."""
    roots, tips = raios_peitoral(s)
    # plano inclinado ~30 graus para baixo: o leque aparece de perfil, como bracos abertos de patinador
    return fan("peitoral", roots, tips, (0, s * 0.50, 0.87), 0.016, [0, .62, 1.0],
               [GELO_PALIDO, SELA], pleat=0.006, notch=0.90)

def build_dorsais():
    out = []
    # 1a dorsal: espinhosa, curta, recorte fundo entre os espinhos.
    xs = [-0.100, -0.062, -0.024, 0.010]
    hs = [0.056, 0.066, 0.056, 0.036]
    roots = [(x, 0, body_z(x, 1) - 0.010) for x in xs]
    tips = [(x + 0.028, 0, body_z(x, 1) + h) for x, h in zip(xs, hs)]
    out.append(fan("dorsal1", roots, tips, (0, 1, 0), 0.012, [0, 1.0], [GELO_CLARO], tip_cols=[SELA],
                   pleat=0.003, notch=0.62))
    # 2a dorsal: mole, comprida, borda quase lisa.
    xs = [0.040 + 0.050 * k for k in range(5)]
    hs = [0.040, 0.046, 0.044, 0.038, 0.026]
    roots = [(x, 0, body_z(x, 1) - 0.008) for x in xs]
    tips = [(x + 0.024, 0, body_z(x, 1) + h) for x, h in zip(xs, hs)]
    out.append(fan("dorsal2", roots, tips, (0, 1, 0), 0.010, [0, 1.0], [GELO_CLARO], tip_cols=[SELA],
                   pleat=0.002, notch=0.92))
    # anal: atras da barriga lisa, oposta a 2a dorsal.
    xs = [0.085 + 0.048 * k for k in range(4)]
    hs = [0.032, 0.036, 0.032, 0.022]
    roots = [(x, 0, body_z(x, -1) + 0.008) for x in xs]
    tips = [(x + 0.026, 0, body_z(x, -1) - h) for x, h in zip(xs, hs)]
    out.append(fan("anal", roots, tips, (0, 1, 0), 0.010, [0, 1.0], [GELO_PALIDO], tip_cols=[GELO_CLARO],
                   pleat=0.002, notch=0.92))
    return out

def build_caudal():
    """Cauda arredondada em leque (o cabot nao tem cauda bifurcada), com duas faixas."""
    roots, tips = [], []
    n = 5
    for j in range(n):
        t = j / (n - 1)
        z = lerp(-0.030, 0.030, t)
        roots.append((0.300, 0, z - 0.008))
        a = math.radians(lerp(-52, 52, t))
        r = 0.165 - 0.018 * abs(t - 0.5) * 2
        tips.append((0.300 + r * math.cos(a), 0, -0.008 + r * math.sin(a) * 0.82))
    return fan("caudal", roots, tips, (0, 1, 0), 0.014, [0, .62, 1.0],
               [GELO_CLARO, SELA], pleat=0.003, notch=0.93)

# ---------------------------------------------------------------- patins (espaco dos sapatos do Dripper)
def frame_sapato():
    """Eixo da sola e calcanhar do ShoeL (lidos da ref), no referencial de modelagem."""
    d = P.ref("ShoeL"); v = d["v"]
    pts = [(v[3 * i], -v[3 * i + 1], v[3 * i + 2]) for i in range(len(v) // 3)]
    sole = [p for p in pts if p[2] < -0.39]
    mx = sum(p[0] for p in sole) / len(sole); my = sum(p[1] for p in sole) / len(sole)
    sxx = sum((p[0] - mx) ** 2 for p in sole); syy = sum((p[1] - my) ** 2 for p in sole)
    sxy = sum((p[0] - mx) * (p[1] - my) for p in sole)
    th = 0.5 * math.atan2(2 * sxy, sxx - syy)            # eixo principal
    ax = Vector((math.cos(th), math.sin(th)))
    if ax.x > 0:
        ax = -ax                                         # aponta para o bico (-X)
    pr = [(p[0] - mx) * ax.x + (p[1] - my) * ax.y for p in sole]
    heel = Vector((mx, my)) + ax * min(pr)
    zmin = min(p[2] for p in pts)
    return heel, ax, zmin

# Bota em fatias horizontais (como a palma do pinguim), do solado a gola. Local: calcanhar em x=0, bico em -X.
# (z, x de tras, x da frente, meia largura, x da parte mais larga). A frente das fatias recua subindo: e o peito do
# pe; atras, o calcanhar recolhe no tendao e abre de novo na gola.
BOTA_FATIAS = [
    (-0.334,  0.004, -0.518, 0.068, -0.300),   # solado
    (-0.312,  0.014, -0.534, 0.078, -0.300),   # vira
    (-0.270,  0.012, -0.524, 0.079, -0.292),   # biqueira
    (-0.232,  0.006, -0.458, 0.078, -0.250),
    (-0.190, -0.004, -0.362, 0.076, -0.190),   # peito do pe
    (-0.145, -0.012, -0.266, 0.072, -0.136),   # tornozelo (tendao recolhido)
    (-0.098, -0.004, -0.208, 0.070, -0.106),
    (-0.062,  0.012, -0.182, 0.067, -0.086),   # gola
]
BOTA_ANG = [0, 40, 80, 110, 140, 162, 180, 198, 220, 250, 280, 320]   # 0 = calcanhar, 180 = bico

def build_patim(s):
    heel, ax, zmin = frame_sapato()
    pieces = []
    rows = []
    for z, xb, xf, hw, xw in BOTA_FATIAS:
        row = []
        for a in BOTA_ANG:
            t = math.radians(a)
            c, sn = math.cos(t), math.sin(t)
            r = (xb - xw) if c >= 0 else (xw - xf)
            row.append((xw + r * math.copysign(abs(c) ** 0.8, c), hw * math.copysign(abs(sn) ** 0.7, sn), z))
        rows.append(row)
    nb = len(BOTA_ANG)
    def couro(c, n, f):
        if f.index >= (len(rows) - 1) * nb:
            return BOTA_LUZ                               # forro da gola / solado
        lev, pan = divmod(f.index, nb)
        if lev == 0:
            return SOLA
        if lev == len(rows) - 2:
            return GELO_CLARO                             # gola acolchoada
        if pan in (6, 7) and 2 <= lev <= 5:
            return CADARCO if lev % 2 == 0 else BOTA_LUZ  # cadarco em escada no peito do pe
        if lev == 1 and 4 <= pan <= 9:
            return TINTA                                  # biqueira dura
        if 2 <= lev <= 5 and pan in (0, 1, 2, 3, 10, 11):
            return BOTA_LUZ                               # cano/calcanhar em azul-ardosia, frente escura
        return BOTA
    pieces.append(P.section_mesh("bota", rows, couro))
    # Lingua alta de hoquei, saindo do peito do pe e tombando para a frente.
    pieces.append(P.tube("lingua", [(-0.236, 0, -0.160), (-0.212, 0, -0.070), (-0.232, 0, -0.030)],
                         [(0.050, 0.010), (0.052, 0.010), (0.044, 0.008)], 4,
                         lambda c, n, f: GELO_CLARO if n.x < -0.3 or n.z > 0.5 else BOTA_LUZ, up=(1, 0, 0)))
    # Protetor do tendao: aba atras do cano, curvada para tras.
    pieces.append(P.tube("tendao", [(0.002, 0, -0.110), (0.020, 0, -0.056), (0.046, 0, -0.026)],
                         [(0.034, 0.010), (0.030, 0.009), (0.022, 0.007)], 4, BOTA, up=(1, 0, 0)))
    # Suporte (plastico branco): dois pilares e o trilho, com a janela vazada entre eles.
    pieces.append(plate("pilar_frente", [(-0.505, -0.336), (-0.360, -0.336), (-0.392, -0.380), (-0.488, -0.380)],
                        0.030, SUPORTE))
    pieces.append(plate("pilar_tras", [(-0.150, -0.336), (-0.004, -0.336), (-0.012, -0.380), (-0.120, -0.380)],
                        0.030, SUPORTE))
    pieces.append(plate("trilho", [(-0.530, -0.372), (0.012, -0.372), (0.020, -0.384), (0.006, -0.394),
                                   (-0.528, -0.394), (-0.542, -0.384)], 0.024, SUPORTE))
    # Lamina: base com balanco (rocker), bico subindo na frente, aco fino.
    blade = [(0.038, -0.394), (0.030, -0.408), (0.004, -0.418), (-0.150, zmin), (-0.380, zmin),
             (-0.560, -0.417), (-0.612, -0.404), (-0.628, -0.390), (-0.618, -0.380), (-0.560, -0.388)]
    pieces.append(plate("lamina", blade, 0.009, lambda c, n, f: ACO_ESC if c.z < zmin + 0.004 and abs(n.z) > .5 else ACO))
    patim = P.join("patim_d" if s > 0 else "patim_e", pieces)
    # Do local (calcanhar na origem, bico em -X) para o lugar do tenis, aberto em V como o Dripper.
    ang = math.atan2(-ax.y, -ax.x) * (1 if s < 0 else -1)
    hy = heel.y if s < 0 else -heel.y
    M = Matrix.Translation((heel.x, hy, 0)) @ Matrix.Rotation(ang, 4, 'Z')
    patim.data.transform(M)
    patim.data.update()
    return patim

# ---------------------------------------------------------------- drip: jogador de hoquei
def build_capacete(body):
    """Capacete de hoquei sentado atras dos olhos (que ficam no alto da cabeca) e uma grade de goleiro que sai
    da aba da frente, passa por cima dos olhos e desce na frente da boca ate o queixo."""
    out = []
    cas = []
    for x, w, top, lo in [(-0.270, 0.200, 0.124, 0.042), (-0.250, 0.214, 0.142, 0.012),
                          (-0.200, 0.221, 0.156, -0.020), (-0.150, 0.215, 0.152, -0.020),
                          (-0.110, 0.197, 0.134, 0.000), (-0.084, 0.160, 0.110, 0.030),
                          (-0.074, 0.112, 0.092, 0.050)]:
        row = []
        for a in (-100, -76, -50, -24, 0, 24, 50, 76, 100):
            t = math.radians(a)
            z = lo + (top - lo) * math.cos(t) ** 0.8 if abs(a) < 90 else lo
            row.append((x, w * math.sin(t), z))
        inner = [(x, y * 0.92, max(z - 0.016, lo)) for x, y, z in reversed(row)]
        cas.append(row + inner)
    nc = 18
    def casco(c, n, f):
        lev, pan = divmod(f.index, nc) if f.index < 6 * nc else (0, 9)
        if pan >= 9 or pan == 0:
            return TINTA                                  # forro (lado de dentro, bordas e tampas)
        if pan in (4, 5):
            return BRANCO if lev not in (2, 3) else TINTA # faixa branca no alto, com o respiro
        if lev in (0, 5):
            return BRANCO                                 # abas da frente e de tras
        return MARINHO
    out.append(P.section_mesh("casco", cas, casco))
    # Grade: barras do alto da aba ate o queixo, por cima dos olhos e na frente da boca.
    for k in range(5):
        y = -0.12 + 0.06 * k
        out.append(P.tube("grade", [(-0.266, y * 1.10, 0.124), (-0.372, y * 1.05, 0.088), (-0.446, y, 0.004),
                                    (-0.440, y * 0.98, -0.074)], [0.0045] * 4, 3, ACO))
    for z, sx in ((0.040, -0.430), (-0.004, -0.446), (-0.050, -0.444)):
        pts = []
        for k in range(7):
            phi = math.radians(-90 + 180 * k / 6)
            pts.append((sx + 0.165 * (1 - math.cos(phi)), 0.200 * math.sin(phi), z))
        out.append(P.tube("grade", pts, [0.0045] * 7, 3, ACO))
    # Presilhas do queixo.
    for s in (-1, 1):
        out.append(P.tube("presilha", [(-0.226, s * 0.214, -0.012), (-0.300, s * 0.200, -0.058),
                                       (-0.400, s * 0.150, -0.068)], [0.007, 0.007, 0.007], 4, TINTA))
    return out

def build_taco():
    """Taco de hoquei passando pela ponta da peitoral direita (a 'mao'), lamina no gelo a frente e por fora."""
    out = []
    b = Vector((-0.500, 0.380, -0.392))                  # calcanhar do taco, no gelo
    mao = Vector(raios_peitoral(1)[1][0])                # ponta do bordo de ataque da peitoral direita
    a = b + (mao - b) * 1.75                             # o cabo passa pela 'mao' e sobra um palmo, com fita
    out.append(P.tube("cabo", [a, a.lerp(b, 0.12), b], [(0.016, 0.012)] * 3, 4,
                      lambda c, n, f: TINTA if (c - a).length < 0.09 else "#a8753a"))
    blade = [b + Vector((0.010, 0.002, 0.004)), b + Vector((-0.150, -0.040, -0.010)),
             b + Vector((-0.172, -0.046, 0.006))]
    out.append(P.tube("lamina_taco", blade, [(0.010, 0.036), (0.010, 0.036), (0.010, 0.028)], 4,
                      lambda c, n, f: BRANCO if abs(n.z) < 0.6 and (c - b).length > 0.04 else TINTA, up=(0, 0, 1)))
    return out

# ---------------------------------------------------------------- cena
def build(drip):
    P.clear()
    body = build_corpo()
    pieces = [body, build_boca(body), *build_espinhos(body),
              build_peitoral(-1), build_peitoral(1), *build_dorsais(), build_caudal()]
    pieces += P.eye(body, x=-0.288, z=0.050, r=0.024, look=(0.3, 0.2))
    if drip:
        pieces += build_capacete(body) + build_taco()
    patins = {"patim_e": [build_patim(-1)], "patim_d": [build_patim(1)]}
    return P.export(FID + ("_drip" if drip else ""), pieces, base=BASE, parts=patins)

def folha_montada():
    """Dripper do jogo montado (corpo + tenis) ao lado do Patinador e do drip, mesmas vistas."""
    P.clear()
    mat = P.H.palette_material()
    linhas = [["DripFish", "ShoeL", "ShoeR"], [os.path.join(P.MODELS, "fish_patinador.htfm")],
              [os.path.join(P.MODELS, "fish_patinador_drip.htfm")]]
    views = [(0, 0), (14, 36), (90, 0), (4, 90), (16, 150)]
    L, gap, z = 1.0, 0.25, 0.0
    for linha in linhas:
        for col, (rx, rz) in enumerate(views):
            objs = []
            for src in linha:
                objs += P._load_htfm(src, mat, mat)[0] if src.endswith(".htfm") else P._load_ref(src, mat)
            P._group(objs, (col * (L + gap), 0, z), rx, rz)
        z -= 0.75
    P.bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in bpy.context.scene.objects if o.type == 'MESH' for c in o.bound_box]
    x0, x1 = min(p.x for p in pts) - .1, max(p.x for p in pts) + .1
    z0, z1 = min(p.z for p in pts) - .1, max(p.z for p in pts) + .1
    sc = bpy.context.scene
    cd = bpy.data.cameras.new("cam"); cd.type = 'ORTHO'
    cam = bpy.data.objects.new("cam", cd); sc.collection.objects.link(cam)
    cam.location = ((x0 + x1) / 2, -30, (z0 + z1) / 2); cam.rotation_euler = (math.radians(90), 0, 0)
    cd.ortho_scale = max(x1 - x0, z1 - z0); sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_shadows = False; sh.show_cavity = True
    sh.cavity_type = 'WORLD'; sh.background_type = 'VIEWPORT'; sh.background_color = (0.62, 0.68, 0.72)
    k = 2400 / max(x1 - x0, z1 - z0)
    sc.render.resolution_x, sc.render.resolution_y = int((x1 - x0) * k), int((z1 - z0) * k)
    sc.view_settings.view_transform = 'Standard'
    sc.render.filepath = os.path.join(P.PREVIEWS, "patinador_montado.png")
    bpy.ops.render.render(write_still=True)

build(False)
build(True)
for fn in ("fish_patinador.htfm", "fish_patinador_drip.htfm"):
    d = json.load(open(os.path.join(P.MODELS, fn), encoding="utf-8"))
    print("[patinador]", fn, {p["name"]: len(p["t"]) // 3 for p in d["parts"]}, d["bounds"])
P.sheet([FID])
folha_montada()
