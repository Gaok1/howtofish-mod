"""Salvelino-artico (Geleira). Base: Salmon do jogo (se debate, 2 ossos). Macho em cor de desova.
Drip: bandeja de supermercado (isopor, almofada absorvente, filme plastico `glass` e etiqueta com codigo de barras).

Uso (da raiz do repo):
  blender --background --factory-startup --python-exit-code 1 --python blender/peixes/salvelino.py
Saidas: assets/models/fish_salvelino.htfm, fish_salvelino_drip.htfm (+ parte salvelino_drip_glass = filme),
build/previews/peixes/salvelino.png (folha do kit, tudo opaco: o filme esconde o peixe) e salvelino_vidro.png
(EEVEE, filme translucido como no jogo).

Referencial: X = comprimento, cabeca em -X, Z para cima, Y largura. Mesmo trecho em X do Salmon (-0.378..0.381):
o osso da cauda (Bone.001) nasce em x ~ -0.044, logo atras da cabeca fica o Bone.

Referencia de verdade (Salvelinus alpinus, macho na desova):
  1. Barriga laranja-avermelhada viva da garganta ate a anal; costas verde-oliva escuras; flanco de transicao.
  2. Pintas CLARAS (creme/rosadas), redondas, do tamanho do olho, mais nos flancos; nenhuma pinta preta
     (e o que separa o salvelino da truta e do salmao).
  3. Nadadeiras de baixo (peitoral, pelvica, anal) laranja com o bordo de ataque BRANCO seguido de um fio preto:
     a marca registrada dos Salvelinus.
  4. Boca terminal grande, o canto da boca passa da vertical do olho; macho com gancho na ponta da mandibula.
  5. Nadadeira adiposa; cauda quase reta (pouco bifurcada); pedunculo grosso; corpo cheio com nuca alta.
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import kit_geleira as K
import bpy, bmesh, json, math
from mathutils import Vector, Matrix

FID, BASE = "salvelino", "Salmon"

VERDE_ESC, VERDE, FLANCO = "#324836", "#4c5647", "#728576"
BOCHECHA, FRESTA_VERDE, FRESTA_LARANJA = "#617774", "#1d2f28", "#803400"
LARANJA, LARANJA_VIVO, LARANJA_CLARO = "#ff6700", "#ff7400", "#f09050"
PINTA, PINTA_ROSA = "#ffdba1", "#ffbea1"
BRANCO, TINTA, BOCA = "#ffffff", "#141822", "#5e3737"
# drip
ISOPOR, ISOPOR_SOMBRA, ALMOFADA = "#eeeeee", "#cccccc", "#ffffff"
FILME, ETIQUETA, PRECO, CODIGO = "#c1e3eb", "#ffffff", "#f05050", "#121212"

def lerp(a, b, t):
    return a + (b - a) * t

# ---------------------------------------------------------------- helpers proprios
COLS = []                                     # cor por indice (camada inteira 'cor' da bmesh)

def ci(c):
    if c not in COLS:
        COLS.append(c)
    return COLS.index(c)

def finish(name, bm):
    """Fecha a bmesh pintando pela camada inteira 'cor' (que sobrevive aos insets)."""
    lay = bm.faces.layers.int.get("cor")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    cols = [COLS[f[lay]] for f in bm.faces]
    o = P.H.new_obj(name, P.H.mesh_from_bm(name, bm), "default", "none")
    P.H.paint(o, lambda c, n, f: cols[f.index])
    return o

def fan(name, roots, tips, normal, thick, colfn, pleat=0.002, notch=0.92, rows_t=(0, 1.0)):
    """Nadadeira em leque (raio/membrana alternados, borda recortada e vincada). colfn(coluna, linha) -> cor,
    coluna 0 = entre o 1o raio (bordo de ataque) e a 1a membrana."""
    nrm = Vector(normal).normalized()
    cols = []
    for j in range(len(tips)):
        cols.append((Vector(roots[j]), Vector(tips[j]), 1))
        if j + 1 < len(tips):
            r = (Vector(roots[j]) + Vector(roots[j + 1])) / 2
            t = (Vector(tips[j]) + Vector(tips[j + 1])) / 2
            cols.append((r, r + (t - r) * notch, -1))
    bm = bmesh.new()
    lay = bm.faces.layers.int.new("cor")
    top, bot = [], []
    for r, t, kind in cols:
        ct, cb = [], []
        for u in rows_t:
            p = r.lerp(t, u) + nrm * pleat * kind * u
            h = max(thick * (1 - u) * 0.5, 0.0010)
            ct.append(bm.verts.new(p + nrm * h)); cb.append(bm.verts.new(p - nrm * h))
        top.append(ct); bot.append(cb)
    m = len(rows_t)
    def face(vs, c):
        f = bm.faces.new(vs); f[lay] = ci(c)
    for c in range(len(cols) - 1):
        for k in range(m - 1):
            face((top[c][k], top[c + 1][k], top[c + 1][k + 1], top[c][k + 1]), colfn(c, k))
            face((bot[c][k + 1], bot[c + 1][k + 1], bot[c + 1][k], bot[c][k]), colfn(c, k))
        face((top[c][m - 1], top[c + 1][m - 1], bot[c + 1][m - 1], bot[c][m - 1]), colfn(c, m - 2))
        # (sem face na raiz: ela fica enterrada no corpo)
    for c, cc in ((0, 0), (len(cols) - 1, len(cols) - 2)):
        for k in range(m - 1):
            face((top[c][k], top[c][k + 1], bot[c][k + 1], bot[c][k]), colfn(cc, k))
    return finish(name, bm)

def nadadeira_de_baixo(c, k):
    """Laranja com o bordo de ataque branco e o fio preto logo atras (traco do salvelino)."""
    return BRANCO if c == 0 else TINTA if c == 1 else LARANJA_VIVO

# ---------------------------------------------------------------- corpo
# 10 vertices por anel: 0 = crista dorsal, 180 = quilha da barriga. Cada faixa de cor (costas, flanco de cima,
# flanco do meio, flanco de baixo laranja, barriga) e um painel inteiro: as divisas caem nas arestas.
ANG = [0, 40, 74, 100, 132, 180, 228, 260, 286, 320]
NA = len(ANG)
# painel i = entre ANG[i-1] e ANG[i]
COSTAS, FL_CIMA, FL_MEIO, FL_BAIXO, BARRIGA = {0, 1}, {2, 9}, {3, 8}, {4, 7}, {5, 6}

def ring(x, top, bot, w, zw=0.0, p=2.2, curva=0.0):
    """curva: recuo do anel no meio do flanco (o operculo e um ')' e nao um corte reto): 0 na nuca,
    maximo no meio do flanco, avancando um pouco na garganta."""
    pts = []
    for a in ANG:
        t = math.radians(a)
        s, c = math.sin(t), math.cos(t)
        y = w * math.copysign(abs(s) ** (2 / p), s)
        z = zw + math.copysign(abs(c) ** (2 / p), c) * ((top - zw) if c >= 0 else (zw - bot))
        dx = curva * (abs(s) ** 1.5 - 0.45 * max(0.0, -c) ** 3)
        pts.append((x + dx, y, z))
    return pts

# x, topo, base, meia largura, z da parte mais larga. Nuca alta logo atras do operculo, corpo cheio ate a dorsal,
# pedunculo grosso. A frente da cabeca tem a base levantada: a mandibula e peca propria por baixo.
SECOES = [
    (-0.374, 0.018, -0.006, 0.016, 0.002),   # focinho rombudo
    (-0.354, 0.041, -0.014, 0.026, 0.004),    # testa redonda (perfil convexo, nao rampa reta)
    (-0.322, 0.058, -0.028, 0.033, 0.004),    # olho
    (-0.284, 0.071, -0.054, 0.040, 0.000),    # canto da boca
    (-0.246, 0.080, -0.074, 0.047, -0.004),   # borda do operculo
    (-0.236, 0.081, -0.077, 0.050, -0.006),   # degrau do operculo
    (-0.180, 0.091, -0.088, 0.055, -0.008),   # nuca alta
    (-0.100, 0.098, -0.094, 0.057, -0.008),
    (-0.020, 0.100, -0.095, 0.056, -0.008),   # o mais alto; a dorsal comeca aqui
    ( 0.070, 0.088, -0.088, 0.050, -0.006),
    ( 0.150, 0.066, -0.072, 0.040, -0.004),
    ( 0.215, 0.047, -0.053, 0.028, -0.003),   # adiposa
    ( 0.258, 0.037, -0.041, 0.021, -0.002),   # pedunculo grosso
    ( 0.288, 0.038, -0.042, 0.016, -0.002),   # base da cauda
]
OPERC = 4                                      # nivel do degrau do operculo
CURVA_OPERC = 0.016                            # o operculo recua 16 mm no meio do flanco

def secao(x):
    for a, b in zip(SECOES, SECOES[1:]):
        if a[0] <= x <= b[0]:
            t = (x - a[0]) / (b[0] - a[0])
            return [lerp(u, v, t) for u, v in zip(a, b)]
    raise ValueError(x)

# Pintas: (nivel, painel), escolhidas a mao. Mais no flanco de cima e no meio, poucas nas costas, duas rosadas no
# laranja. Os dois lados nao sao espelho um do outro. Paineis: 1/0 costas, 2/9 flanco de cima, 3/8 meio,
# 4/7 flanco de baixo (direito/esquerdo).
PINTAS = {(5, 2), (6, 3), (7, 2), (8, 3), (9, 2), (10, 3), (8, 1), (9, 4), (11, 2),
          (5, 8), (6, 9), (7, 8), (8, 9), (9, 8), (10, 9), (7, 0), (10, 7), (11, 8)}

def tem_pinta(lev, pan):
    return (lev, pan) in PINTAS

def _sorteio(a, b):
    """Numero 0..1 fixo por face (sem random: a folha nao muda entre rodadas)."""
    return (math.sin(a * 12.9898 + b * 78.233) * 43758.5453) % 1.0

def pinta(bm, lay, f, quad, col, cu, cv, r):
    """Troca a face por 8 triangulos + um losango de raio ~r centrado em (cu, cv) da face (bilinear):
    a pinta e geometria da propria pele, sem peca colada."""
    c0, c1, c2, c3 = quad
    P0, P1, P2, P3 = (v.co.copy() for v in quad)
    def bil(u, v):
        return P0 * (1 - u) * (1 - v) + P1 * u * (1 - v) + P2 * u * v + P3 * (1 - u) * v
    Lu = ((P1 - P0).length + (P2 - P3).length) / 2
    Lv = ((P3 - P0).length + (P2 - P1).length) / 2
    ru, rv = min(r / Lu, 0.40), min(r / Lv, 0.40)
    cu = min(max(cu, ru + 0.06), 1 - ru - 0.06); cv = min(max(cv, rv + 0.06), 1 - rv - 0.06)
    base = f[lay]
    dR, dT = bm.verts.new(bil(cu + ru, cv)), bm.verts.new(bil(cu, cv + rv))
    dL, dB = bm.verts.new(bil(cu - ru, cv)), bm.verts.new(bil(cu, cv - rv))
    bmesh.ops.delete(bm, geom=[f], context='FACES_ONLY')
    for vs in [(c0, c1, dB), (c1, c2, dR), (c2, c3, dT), (c3, c0, dL),
               (c0, dB, dL), (c1, dR, dB), (c2, dT, dR), (c3, dL, dT)]:
        bm.faces.new(vs)[lay] = base
    bm.faces.new((dB, dR, dT, dL))[lay] = ci(col)

def build_corpo():
    rows = [ring(*s, curva=CURVA_OPERC if k in (OPERC, OPERC + 1) else 0.0) for k, s in enumerate(SECOES)]
    bm = bmesh.new()
    lay = bm.faces.layers.int.new("cor")
    rings = [[bm.verts.new(p) for p in row] for row in rows]
    spots = []
    for lev, (lo, hi) in enumerate(zip(rings, rings[1:])):
        for i in range(NA):
            quad = (lo[i - 1], lo[i], hi[i], hi[i - 1])
            f = bm.faces.new(quad)
            if i in COSTAS:
                c = VERDE_ESC
            elif i in FL_CIMA:
                c = VERDE
            elif i in FL_MEIO:
                c = FLANCO
            elif i in FL_BAIXO:
                c = LARANJA
            else:
                c = LARANJA_VIVO
            if lev == OPERC and i in FL_CIMA | FL_MEIO:
                c = FRESTA_VERDE                       # fresta do operculo (fina, curva)
            elif lev == OPERC and i in FL_BAIXO:
                c = FRESTA_LARANJA
            elif lev < OPERC and i in FL_MEIO | FL_BAIXO:
                c = BOCHECHA                           # bochecha e operculo prateado-esverdeados: o laranja
            elif lev < OPERC and i in {5, 6}:          # comeca na garganta, atras da cabeca
                c = LARANJA_CLARO
            f[lay] = ci(c)
            if tem_pinta(lev, i):
                spots.append((f, quad, PINTA_ROSA if i in FL_BAIXO else PINTA, lev, i))
    for ring_vs in (rings[0], list(reversed(rings[-1]))):
        f = bm.faces.new(ring_vs); f[lay] = ci(VERDE_ESC)
    # Pintas do tamanho do olho, cada uma num ponto sorteado da sua face (quebra a grade).
    for f, quad, col, lev, i in spots:
        pinta(bm, lay, f, quad, col, 0.30 + 0.40 * _sorteio(lev, i), 0.20 + 0.60 * _sorteio(i, lev + 7),
              0.0090 + 0.0030 * _sorteio(lev + 3, i))
    return finish("corpo", bm)

def build_mandibula():
    """Mandibula propria, por baixo da cabeca: ponta com gancho (macho na desova), friso escuro da boca nos
    lados de cima e queixo laranja-claro."""
    rows = []
    # (x, centro z, meia largura, meia altura). A ponta passa 5 mm do focinho e sobe (o gancho); o queixo desce
    # ate 14 mm abaixo da cabeca e encosta na garganta em x=-0.284 (canto da boca, atras do olho).
    secs = [(-0.379, -0.006, 0.006, 0.006), (-0.360, -0.014, 0.016, 0.009), (-0.322, -0.030, 0.026, 0.012),
            (-0.284, -0.046, 0.030, 0.010), (-0.262, -0.056, 0.026, 0.008)]
    for x, z, w, h in secs:
        rows.append([(x, a * w, z + b * h) for a, b in
                     [(0, 1), (.84, .62), (1, .05), (.96, -.43), (0, -1), (-.96, -.43), (-1, .05), (-.84, .62)]])
    def cor(c, n, f):
        if f.index >= 8 * (len(secs) - 1):
            return LARANJA_CLARO
        pan = f.index % 8
        if pan in (0, 1):
            return BOCA                                 # dentro da boca: so o friso aparece sob o focinho
        if pan in (2, 7):
            return PINTA                                # labio claro
        if pan in (3, 6):
            return BOCHECHA
        return LARANJA_CLARO                            # queixo
    return P.section_mesh("mandibula", rows, cor)

def build_nadadeiras(bandeja=False):
    """bandeja=True (drip): a peitoral direita fica prensada contra a bandeja, sem furar o isopor."""
    out = []
    # As tres de baixo tem o 1o e o 2o raio juntos: a faixa branca e o fio preto ficam finos no bordo de ataque e o
    # resto da nadadeira e laranja (com raios iguais, branco + preto comiam metade da nadadeira).
    # peitorais: atras do operculo, baixas, abertas para o lado e caidas para tras
    for s in (-1, 1):
        roots, tips = [], []
        for t in (0.0, 0.15, 0.55, 1.0):
            x = lerp(-0.220, -0.192, t)
            sx = secao(x)
            roots.append((x, s * (sx[3] * 0.80), -0.050 - 0.004 * t))
            ln = lerp(0.094, 0.062, t)
            ang = math.radians(lerp(38, 72, t))
            y = s * (sx[3] * 0.80 + ln * 0.46)
            if bandeja and s > 0:
                y = min(y, BANDEJA_Y - 0.008)
            tips.append((x + ln * math.sin(ang), y, -0.050 - ln * math.cos(ang) * 0.75))
        out.append(fan("peitoral", roots, tips, (0, s, -0.45), 0.008, nadadeira_de_baixo))
    # pelvicas: embaixo da dorsal, um pouco abertas
    for s in (-1, 1):
        roots, tips = [], []
        for t in (0.0, 0.22, 1.0):
            x = lerp(0.008, 0.040, t)
            sx = secao(x)
            roots.append((x, s * 0.016, sx[2] + 0.010))
            ln = lerp(0.070, 0.044, t)
            tips.append((x + ln * 0.80, s * (0.016 + ln * 0.32), sx[2] + 0.010 - ln * 0.55))
        out.append(fan("pelvica", roots, tips, (0, s, 0.5), 0.007, nadadeira_de_baixo))
    # anal: bordo de ataque alto, borda de fora reta
    roots, tips = [], []
    for t in (0.0, 0.16, 0.55, 1.0):
        x = lerp(0.124, 0.186, t)
        sx = secao(x)
        roots.append((x, 0, sx[2] + 0.006))
        ln = lerp(0.066, 0.030, t)
        tips.append((x + ln * 0.55, 0, sx[2] + 0.006 - ln * 0.84))
    out.append(fan("anal", roots, tips, (0, 1, 0), 0.008, nadadeira_de_baixo))
    # dorsal: alta na frente, borda de tras levemente concava, verde-escura com a ponta mais clara
    roots, tips = [], []
    for j in range(4):
        t = j / 3
        x = lerp(-0.040, 0.060, t)
        sx = secao(x)
        roots.append((x, 0, sx[1] - 0.008))
        ln = lerp(0.080, 0.032, t ** 0.7)
        tips.append((x + ln * 0.46, 0, sx[1] - 0.008 + ln * 0.89))
    out.append(fan("dorsal", roots, tips, (0, 1, 0), 0.008,
                   lambda c, k: VERDE if c == 0 else VERDE_ESC, pleat=0.0015, notch=0.97))
    # adiposa: lobulo carnudo sem raios
    sx0, sx1 = secao(0.190), secao(0.226)
    out.append(P.fin("adiposa", [(0.186, sx0[1] - 0.006), (0.200, sx0[1] + 0.014), (0.226, sx1[1] + 0.021),
                                 (0.238, sx1[1] + 0.010), (0.232, sx1[1] - 0.006)], 0.008, VERDE_ESC))
    # caudal: quase reta, lobos de cima e de baixo um pouco mais longos
    roots, tips = [], []
    n = 5
    for j in range(n):
        t = j / (n - 1)
        roots.append((0.284, 0, lerp(-0.034, 0.030, t)))
        u = abs(t - 0.5) * 2
        tips.append((0.356 + 0.030 * u ** 1.5, 0, lerp(-0.080, 0.074, t)))
    out.append(fan("caudal", roots, tips, (0, 1, 0), 0.010,
                   lambda c, k: LARANJA if c == 0 else VERDE_ESC, notch=0.95))
    return out

# ---------------------------------------------------------------- drip: bandeja de supermercado
BANDEJA_Y = 0.062
def build_bandeja():
    """Bandeja de isopor encostada no flanco direito (+Y): fundo, almofada absorvente e borda inclinada."""
    out = []
    y0 = BANDEJA_Y                                      # fundo da bandeja, por tras do flanco direito
    X0, X1, Z0, Z1 = -0.430, 0.420, -0.150, 0.190
    out.append(P.box("fundo", ((X0 + X1) / 2, y0 + 0.006, (Z0 + Z1) / 2), (X1 - X0, 0.012, Z1 - Z0),
                     ISOPOR))
    # borda: 4 abas inclinadas para fora, subindo em -Y (na direcao do peixe)
    lip = 0.030; out_ = 0.022
    cs = [(X0, Z0), (X1, Z0), (X1, Z1), (X0, Z1)]
    for k in range(4):
        (ax, az), (bx, bz) = cs[k], cs[(k + 1) % 4]
        cx, cz = (X0 + X1) / 2, (Z0 + Z1) / 2
        def o(x, z):
            d = Vector((x - cx, 0, z - cz)); d.y = 0
            dx = math.copysign(out_, x - cx); dz = math.copysign(out_, z - cz)
            return Vector((x + dx, y0 - lip, z + dz))
        quad = [Vector((ax, y0, az)), Vector((bx, y0, bz)), o(bx, bz), o(ax, az)]
        bm = bmesh.new()
        v = [bm.verts.new(p) for p in quad]
        v2 = [bm.verts.new(p + Vector((0, 0.008, 0)) + (p - Vector((cx, p.y, cz))).normalized() * 0.006) for p in quad]
        bm.faces.new(v); bm.faces.new(list(reversed(v2)))
        for i in range(4):
            j = (i + 1) % 4
            bm.faces.new((v[i], v[j], v2[j], v2[i]))
        out.append(P._finish("aba", bm, lambda c, n, f: ISOPOR if n.y < 0.3 else ISOPOR_SOMBRA))
    # almofada absorvente (a "fraldinha" branca da bandeja), so embaixo do meio do peixe
    out.append(P.box("almofada", (-0.020, y0 - 0.004, -0.004), (0.520, 0.008, 0.150), ALMOFADA, bevel=0.003))
    return out

def build_filme(objs):
    """Filme plastico (glass) esticado por cima do flanco esquerdo, colado ao peixe e descendo ate a borda."""
    nx, nz = 11, 6
    X0, X1, Z0, Z1 = -0.445, 0.435, -0.165, 0.205
    yb = BANDEJA_Y - 0.030                              # altura da borda da bandeja
    bm = bmesh.new()
    grid = []
    for i in range(nx + 1):
        row = []
        for j in range(nz + 1):
            x = lerp(X0, X1, i / nx); z = lerp(Z0, Z1, j / nz)
            ys = [o.ray_cast(Vector((x, -1.0, z)), Vector((0, 1, 0))) for o in objs]
            ys = [h[1].y for h in ys if h[0]]
            y = (min(ys) - 0.010) if ys else yb
            if i in (0, nx) or j in (0, nz):
                y = yb + 0.004
            row.append(y)
        grid.append(row)
    # suaviza: o filme nao entra nas reentrancias (pedunculo, entre nadadeiras)
    for _ in range(2):
        g2 = [r[:] for r in grid]
        for i in range(1, nx):
            for j in range(1, nz):
                g2[i][j] = min(grid[i][j], (grid[i - 1][j] + grid[i + 1][j] + grid[i][j - 1] + grid[i][j + 1]) / 4)
        grid = g2
    vt = [[bm.verts.new((lerp(X0, X1, i / nx), grid[i][j], lerp(Z0, Z1, j / nz))) for j in range(nz + 1)]
          for i in range(nx + 1)]
    vb = [[bm.verts.new((lerp(X0, X1, i / nx), grid[i][j] + 0.003, lerp(Z0, Z1, j / nz))) for j in range(nz + 1)]
          for i in range(nx + 1)]
    for i in range(nx):
        for j in range(nz):
            bm.faces.new((vt[i][j], vt[i + 1][j], vt[i + 1][j + 1], vt[i][j + 1]))
            bm.faces.new((vb[i][j + 1], vb[i + 1][j + 1], vb[i + 1][j], vb[i][j]))
    return P._finish("filme", bm, FILME), grid, (X0, X1, Z0, Z1, nx, nz)

def build_etiqueta(grid, dims):
    """Etiqueta de balanca colada no filme, no flanco perto do rabo: faixa vermelha em cima, codigo de barras
    e duas linhas de "texto" (peso e preco). Cada tira e uma grade fina que acompanha o filme (uma face so
    atravessava o filme onde ele faz barriga sobre o peixe)."""
    X0, X1, Z0, Z1, nx, nz = dims
    def y_at(x, z):
        fi = (x - X0) / (X1 - X0) * nx; fj = (z - Z0) / (Z1 - Z0) * nz
        i, j = min(int(fi), nx - 1), min(int(fj), nz - 1)
        u, v = fi - i, fj - j
        return (grid[i][j] * (1 - u) * (1 - v) + grid[i + 1][j] * u * (1 - v) +
                grid[i][j + 1] * (1 - u) * v + grid[i + 1][j + 1] * u * v)
    out = []
    # Entre as linhas da grade do filme que caem sobre o corpo (z -0.042 e 0.020): ali o filme esta colado no
    # flanco; abaixo dele o filme desce para a bandeja e a etiqueta entortaria para tras da anal.
    xa, xb, za, zb = 0.035, 0.195, Z0 + 2 * (Z1 - Z0) / nz, Z0 + 3 * (Z1 - Z0) / nz
    def strip(x0, x1, z0, z1, col, lift, verso=False):
        mx = max(1, math.ceil((x1 - x0) / 0.022)); mz = max(1, math.ceil((z1 - z0) / 0.022))
        bm = bmesh.new()
        vs = [[bm.verts.new((lerp(x0, x1, i / mx), y_at(lerp(x0, x1, i / mx), lerp(z0, z1, j / mz)) - lift,
                             lerp(z0, z1, j / mz))) for j in range(mz + 1)] for i in range(mx + 1)]
        for i in range(mx):
            for j in range(mz):
                q = (vs[i][j], vs[i + 1][j], vs[i + 1][j + 1], vs[i][j + 1])
                bm.faces.new(tuple(reversed(q)) if verso else q)
        o = P._finish("etq", bm, col)
        return o
    out.append(strip(xa, xb, za, zb, ETIQUETA, 0.0024))
    out.append(strip(xa, xb, za, zb, ETIQUETA, 0.0012, verso=True))  # verso (visto de dentro do filme)
    out.append(strip(xa, xb, zb - 0.016, zb, PRECO, 0.0032))         # faixa vermelha do mercado
    bars = [0.006, 0.003, 0.004, 0.008, 0.003, 0.005, 0.003, 0.007, 0.004, 0.003, 0.006]
    x = xa + 0.012
    for k, w in enumerate(bars):
        if k % 2 == 0:
            out.append(strip(x, x + w, za + 0.008, za + 0.038, CODIGO, 0.0032))
        x += w + 0.002
    out.append(strip(xa + 0.088, xb - 0.012, za + 0.027, za + 0.036, CODIGO, 0.0032))   # "1,2 kg"
    out.append(strip(xa + 0.088, xb - 0.034, za + 0.008, za + 0.019, PRECO, 0.0032))   # "R$ 28,00"
    return out

# ---------------------------------------------------------------- cena
def build(drip):
    P.clear()
    COLS.clear()
    body = build_corpo()
    pieces = [body, build_mandibula(), *build_nadadeiras(bandeja=drip)]
    pieces += P.eye(body, x=-0.318, z=0.016, r=0.0155, look=(0.2, 0.0))
    if not drip:
        conta = {}
        for o in pieces:
            k = o.name.split(".")[0]
            conta[k] = conta.get(k, 0) + sum(len(pl.vertices) - 2 for pl in o.data.polygons)
        print("[salvelino] tris por peca:", conta)
        return P.export(FID, pieces, base=BASE)
    filme, grid, dims = build_filme(pieces)
    pieces += build_bandeja() + build_etiqueta(grid, dims)
    return P.export(FID + "_drip", pieces, base=BASE, glass=[filme])

build(False)
build(True)
for fn in ("fish_salvelino.htfm", "fish_salvelino_drip.htfm"):
    d = json.load(open(os.path.join(P.MODELS, fn), encoding="utf-8"))
    print("[salvelino]", fn, {p["name"]: len(p["t"]) // 3 for p in d["parts"]}, d["bounds"])
P.sheet([FID])
K.folha_vidro(FID)
