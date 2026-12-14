"""Temperos como desafio (1.2.4): os props das 3 coletas e os 3 ingredientes de mao.

Uso (da raiz do repo):
  blender --background --factory-startup --python-exit-code 1 --python blender/props/temperos.py [-- <id> ...] [--norender]
  ids: coral monte pimenteira pimenta sal glacial item_pimenta (sem ids: todos). A picareta mora em
  blender/weapons/picareta.py (rig do Knife, como o tridente).

Saidas (axis="world": Blender Z para cima, metros; a origem de cada prop e o ponto onde ele assenta):
  assets/models/prop_coral_brilhante.htfm   cabeca de coral-cerebro do fundo do Recife, com o cristal de sal
  assets/models/prop_monte_neve.htfm        monte de neve que o pinguim cisca na Geleira
  assets/models/prop_pimenteira.htfm        pimenteira no topo do mastro do naufragio (Cemiterio)
  assets/models/prop_pimenta.htfm           uma pimenta pendurada (o C# poe 3, nos marcadores da pimenteira)
  assets/models/item_sal_coral.htfm, item_cristal_glacial.htfm, item_pimenta.htfm   os ingredientes de mao
  build/previews/temperos/<modelo>.png (Workbench, tamanho real, com referencia do jogo) e <modelo>_brilho.png (EEVEE)

Referencias de verdade (o que faz cada coisa ser reconhecida) estao no topo de cada build_*.
Cores: so pixels de blender/palette.png. Nada de create_uvsphere (no Blender 5.1 a ordem das faces muda a cada
chamada): os primitivos daqui sao montados a mao, com ordem fixa, e todo sorteio usa random.Random(semente).
Sem faces coplanares: pecas que se tocam se cruzam em angulo, ou ficam a >= 2,5 mm (FOLGA) e giradas.
Checagem: build/besta-audit/coplanar.py --dist 2.5 assets/models/<modelo>.htfm tem de sair 0.
"""
import sys, os, math, random, json
sys.dont_write_bytecode = True
import bpy, bmesh
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(ROOT, "blender"))
sys.path.insert(0, os.path.join(ROOT, "blender", "weapons"))
import htflib as H
import weapons_v2 as WV
from weapons_v2 import Geo, loft, lathe, sweep

MODELS = os.path.join(ROOT, "assets", "models")
PREV = os.path.join(ROOT, "build", "previews", "temperos")
REF = os.path.join(ROOT, "blender", "ref")
FOLGA = 0.0025
V = Vector
tau, pi = math.tau, math.pi


# ================================================================== kit
def clamp(x, a, b):
    return max(a, min(b, x))


def lerp(a, b, t):
    return a + (b - a) * t


def angs(n, ph=0.0):
    return [ph + tau * i / n for i in range(n)]


def place(g, pos=(0, 0, 0), rot=(0, 0, 0), scale=None):
    """Gira (graus, XYZ) e move uma peca."""
    m = Matrix.Translation(V(pos)) @ Euler([math.radians(a) for a in rot], 'XYZ').to_matrix().to_4x4()
    if scale is not None:
        m = m @ Matrix.Diagonal((*scale, 1.0))
    return g.xf(m)


def frame_to(g, origin, x, y, z):
    """Leva a peca do referencial local (x, y, z) para os eixos dados (colunas) com origem em origin."""
    m = Matrix((list(x) + [0], list(y) + [0], list(z) + [0], [0, 0, 0, 1])).transposed()
    m.translation = V(origin)
    return g.xf(m)


def ico(r, col, seed=0, jit=0.0, scale=(1, 1, 1)):
    """Icosaedro com faces em ordem fixa; jit desloca cada vertice (fracao de r)."""
    t = (1 + 5 ** 0.5) / 2
    vs = [(-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t), (0, -1, -t), (0, 1, -t),
          (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1)]
    fs = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6),
          (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10),
          (8, 6, 7), (9, 8, 1)]
    rnd = random.Random(seed)
    pts = []
    for v in vs:
        p = V(v).normalized() * r * (1 + rnd.uniform(-jit, jit))
        pts.append(V((p.x * scale[0], p.y * scale[1], p.z * scale[2])))
    g = Geo(pts, list(fs))
    g.c = [col(i) if callable(col) else col for i in range(len(fs))]
    return g


class Shade:
    """Cor decidida no export pela normal final da face (depois do recalc): fn(normal, centro) -> '#hex'.
    Nao e "callable" de proposito: loft() trata funcao como cor por (faixa, lado)."""

    def __init__(self, fn):
        self.fn = fn

    def eval(self, n, c):
        return self.fn(n, c)


def by_normal(fn):
    return Shade(fn)


def cube(s, col, hopper=0):
    """Cubo de aresta s centrado na origem. hopper>0: degraus de cristal de sal (halita "em funil") no topo,
    cada degrau 0,16 s para dentro e 0,05 s para baixo (o piso de cada degrau fica bem abaixo da moldura)."""
    h = s / 2
    g = Geo()
    if not hopper:
        g.v = [V((x, y, z)) for z in (-h, h) for y in (-h, h) for x in (-h, h)]
        g.f = [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)]
        g.c = [col] * 6
        return g
    rings = [[(-h, -h, -h), (h, -h, -h), (h, h, -h), (-h, h, -h)], [(-h, -h, h), (h, -h, h), (h, h, h), (-h, h, h)]]
    a, z = h, h
    for k in range(hopper):
        a -= 0.16 * s
        rings.append([(-a, -a, z), (a, -a, z), (a, a, z), (-a, a, z)])
        z -= max(0.05 * s, 0.0035)                    # degrau nunca mais raso que 3,5 mm (folga de 2,5 mm)
        rings.append([(-a, -a, z), (a, -a, z), (a, a, z), (-a, a, z)])
    return loft(rings, col)


def spread_rots(rots, min_deg=9.0):
    """Giros (graus XYZ) de cubos que se encostam, ajustados para nenhuma face de um ficar paralela (< min_deg) a
    uma face de outro: as normais de um cubo sao +-colunas da matriz de giro; se bater, gira mais 7 graus em Z e X."""
    out, normals = [], []
    lim = math.cos(math.radians(min_deg))
    for rot in rots:
        r = list(rot)
        for _ in range(40):
            m = Euler([math.radians(a) for a in r], 'XYZ').to_matrix()
            ns = [m.col[i] * sg for i in range(3) for sg in (1, -1)]
            if all(abs(a.dot(b)) < lim for a in ns for b in normals):
                break
            r = [r[0] + 3.0, r[1], r[2] + 7.0]
        out.append(tuple(r))
        normals += [m.col[i].copy() for i in range(3)]
    return out


def hexcol(r, L, col, end="flat", segs=6, ph=0.0, taper=1.0):
    """Coluna hexagonal de gelo ao longo de +Z (base em 0). end: 'flat' (pinacoide, como o gelo de verdade),
    'cap' (ponta baixa) ou 'hollow' (topo afundado, coluna oca)."""
    ring = lambda z, rr: [(rr * math.cos(ph + tau * i / segs), rr * math.sin(ph + tau * i / segs), z) for i in range(segs)]
    rows = [ring(0, r), ring(L * 0.82, r * taper), ring(L, r * taper * 0.97)]
    if end == "cap":
        rows = [ring(0, r), ring(L * 0.78, r * taper), [(0, 0, L)] * segs]
    elif end == "hollow":
        rows = [ring(0, r), ring(L, r * taper), ring(L, r * taper * 0.62), ring(L - 0.30 * r, r * taper * 0.62)]
    g = Geo()
    g.add(loft(rows, col))
    return g


def to_obj(name, g, mat="default", col="none"):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(p) for p in g.v], [], [tuple(f) for f in g.f])
    me.update()
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(me); bm.free()
    o = H.new_obj(name, me, mat, col)
    cols = list(g.c)
    H.paint(o, lambda c, n, f: cols[f.index].eval(n, c) if isinstance(cols[f.index], Shade) else cols[f.index])
    return o


class Model:
    """Partes (Geo + material + colisor) e marcadores de um modelo."""

    def __init__(self, name):
        self.name = name
        self.parts = {}
        self.marks = {}

    def put(self, part, g, mat="default", col="none"):
        assert len(g.c) == len(g.f) and all(g.c), (part, "face sem cor")
        key = part
        if key not in self.parts:
            self.parts[key] = [Geo(), mat, col]
        self.parts[key][0].add(g)
        return g

    def mark(self, name, pos, facing=None):
        """facing: direcao (Blender xy) para onde o marcador olha. Exportado como rotY do Unity:
        Quaternion.Euler(0, rotY, 0) * Vector3.forward aponta para facing."""
        rot = 0.0
        if facing is not None:
            rot = math.degrees(math.atan2(-facing[0], facing[1]))
        self.marks[name] = (V(pos), rot)

    def export(self):
        H.clear_scene()
        objs = [to_obj(nm, g, mat, col) for nm, (g, mat, col) in self.parts.items()]
        for nm, (p, rot) in self.marks.items():
            H.marker(nm, tuple(p), rot)
        path = os.path.join(MODELS, self.name + ".htfm")
        data = H.export_model(path, objects=objs, axis="world")
        tris = {p["name"]: len(p["t"]) // 3 for p in data["parts"]}
        b = data["bounds"]
        size = [round(b["max"][i] - b["min"][i], 3) for i in range(3)]
        print(f"[temperos] {self.name}: tris {tris} total {sum(tris.values())} | tamanho (unity xyz) {size} | "
              f"marcadores {sorted(data['markers'])}")
        return path


# ================================================================== paleta (pixels de blender/palette.png)
# Recife (coral-cerebro, sal rosa)
CER_A, CER_A2 = "#c3bb74", "#8a8552"         # cristas oliva-palha (como o CEREBRO do peixe-pedra-de-coral)
CER_B, CER_B2 = "#bcad71", "#887c51"
CER_C, CER_C2 = "#b7bc71", "#838851"
VALE, VALE_E = "#515e37", "#3b3b31"           # fundo dos vales e parte de baixo da borda viva
NEON = "#50b163"                               # fluorescencia verde dos vales (coral fluorescente de verdade)
ESQ, ESQ_E, ESQ_C = "#a59687", "#766a61", "#ebdec1"   # esqueleto morto da base
CORALINA, ALGA = "#a1839c", "#728576"
TOCA, TOCA_E = "#3b3131", "#1e1818"
SAL, SAL_M, SAL_E = "#ffa1c8", "#f0508c", "#a83962"     # halita rosa (saturada: no glow do jogo nao vira branco)
AREIA = "#ffefca"
# Geleira
NEVE, NEVE_M, NEVE_S, NEVE_E = "#ffffff", "#eeeeee", "#c1e3eb", "#8ca6aa"
GELO, GELO_M, GELO_E = "#a1ffff", "#50e5f0", "#50b6f0"
# Cemiterio
TRONCO, TRONCO_E, RAIZ = "#5e4337", "#47322b", "#876851"
CAULE, NO = "#45654c", "#54395e"               # caule verde-escuro com nos arroxeados (antocianina do C. chinense)
FOLHA, FOLHA_M, FOLHA_E, FOLHA_X = "#3a7f46", "#29795a", "#285831", "#728576"
FLOR = "#c8ffd9"
MUSGO = "#528880"
PIM, PIM_C, PIM_E = "#b30000", "#f05050", "#800000"     # bhut jolokia vermelha
BRASA_E, BRASA, BRASA_C = "#b33000", "#ff4500", "#ffab00"
CALICE, CALICE_E, PEDICELO = "#66ab40", "#3a7f46", "#497a2d"


# ================================================================== 1. CABECA DE CORAL BRILHANTE
class Surface:
    """Superficie de um objeto Blender (temporario) para tracar linhas em cima dela: projecao pelo centro,
    normal suave (diferencas finitas entre facetas) e linhas de fluxo igualmente espacadas (Jobard-Lefer)."""

    def __init__(self, obj, center, e=0.035):
        self.o = obj
        self.inv = obj.matrix_world.inverted()
        self.c = V(center)
        self.e = e

    def proj(self, p):
        d = (V(p) - self.c)
        if d.length < 1e-9:
            return None
        ok, q, n, _ = self.o.ray_cast(self.inv @ self.c, d.normalized())
        return V(q) if ok else None

    def drop(self, x, y):
        """Ponto da superficie embaixo de (x, y): raio de cima para baixo."""
        ok, q, n, _ = self.o.ray_cast(self.inv @ V((x, y, 5.0)), V((0, 0, -1)))
        return V(q) if ok else None

    def normal(self, p, e=None):
        e = e or self.e
        r = (p - self.c).normalized()
        t1 = r.cross(V((0, 0, 1)) if abs(r.z) < 0.9 else V((1, 0, 0))).normalized()
        t2 = r.cross(t1)
        a, b, c, d = (self.proj(p + t1 * e), self.proj(p - t1 * e), self.proj(p + t2 * e), self.proj(p - t2 * e))
        if None in (a, b, c, d):
            return r
        n = (a - b).cross(c - d).normalized()
        return n if n.dot(r) > 0 else -n


def fib_dirs(n):
    """n direcoes bem espalhadas (espiral de Fibonacci), em ordem fixa."""
    out = []
    ga = math.pi * (3 - 5 ** 0.5)
    for i in range(n):
        z = 1 - 2 * (i + 0.5) / n
        r = (1 - z * z) ** 0.5
        out.append(V((r * math.cos(ga * i), r * math.sin(ga * i), z)))
    return out


def streamlines(S, field, valid, dsep, step, seeds, obstacles=(), dobst=0.0, min_len=0.2, max_pts=90, fill=0,
                seed_tol=0.86, stop_tol=0.42):
    """Linhas de fluxo igualmente espacadas na superficie S. field(p, n) -> direcao tangente.
    obstacles: pontos que as linhas novas tem de evitar a dobst (ex.: cristas, quando se tracam os vales)."""
    cell = dsep
    grid = {}
    def key(p):
        return (int(math.floor(p.x / cell)), int(math.floor(p.y / cell)), int(math.floor(p.z / cell)))
    def near(p, dist, grid_, own=None, skip_from=None):
        kx, ky, kz = key(p)
        r = int(math.ceil(dist / cell))
        for i in range(kx - r, kx + r + 1):
            for j in range(ky - r, ky + r + 1):
                for k in range(kz - r, kz + r + 1):
                    for q, lid, idx in grid_.get((i, j, k), ()):
                        if own is not None and lid == own and skip_from is not None and abs(idx - skip_from) < 6:
                            continue
                        if (q - p).length < dist:
                            return True
        return False
    ogrid = {}
    for q in obstacles:
        ogrid.setdefault(key(q), []).append((q, -1, 0))
    lines = []
    def blocked(p, dist, own=None, at=None):
        return near(p, dist, grid, own, at) or (dobst > 0 and near(p, dobst, ogrid))
    def trace(seed):
        lid = len(lines)
        pts = [seed]
        for sgn in (1, -1):
            p = seed
            for _ in range(max_pts):
                n = S.normal(p)
                d = field(p, n) * sgn
                mid = S.proj(p + d * step * 0.5)
                if mid is None:
                    break
                d2 = field(mid, S.normal(mid)) * sgn
                q = S.proj(p + d2 * step)
                if q is None or not valid(q) or blocked(q, dsep * stop_tol):
                    break
                # perto da propria linha (laco fechando)
                if any((q - r).length < dsep * 0.5 for r in (pts[:-6] if sgn == 1 else pts[6:])):
                    break
                if sgn == 1:
                    pts.append(q)
                else:
                    pts.insert(0, q)
                p = q
        length = sum((a - b).length for a, b in zip(pts, pts[1:]))
        if length < min_len:
            return None
        for i, q in enumerate(pts):
            grid.setdefault(key(q), []).append((q, lid, i))
        lines.append(pts)
        return pts
    queue = []
    def run_queue():
      while queue:
        li = queue.pop(0)
        pts = lines[li]
        for i in range(0, len(pts)):
            p = pts[i]
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)])
            if t.length < 1e-9:
                continue
            n = S.normal(p)
            perp = n.cross(t.normalized()).normalized()
            for sg in (1, -1):
                s = S.proj(p + perp * dsep * sg)
                if s is None or not valid(s) or blocked(s, dsep * seed_tol):
                    continue
                if trace(s):
                    queue.append(len(lines) - 1)
    for s in seeds:
        s = S.proj(s)
        if s is not None and valid(s) and not blocked(s, dsep):
            if trace(s):
                queue.append(len(lines) - 1)
    run_queue()
    # buracos que sobraram (perto dos extremos do campo, onde as linhas fecham em laco): sementes espalhadas
    for d in fib_dirs(fill):
        s = S.proj(S.c + d)
        if s is None or not valid(s) or blocked(s, dsep * seed_tol):
            continue
        if trace(s):
            queue.append(len(lines) - 1)
            run_queue()
    return lines


def tent(path, S, w, h, d, cols, taper=2):
    """Prisma triangular SEM a face de baixo (fica enterrada): crista ou linha de vale assentada na superficie.
    As pontas afinam e afundam. cols(k, j): j = 0 lado esquerdo, 1 lado direito."""
    rows = []
    m = len(path)
    for i, p in enumerate(path):
        nn = S.normal(p)
        t = (path[min(i + 1, m - 1)] - path[max(i - 1, 0)]).normalized()
        a = nn.cross(t).normalized()
        e = min(i, m - 1 - i)
        f = 1.0 if e >= taper else (0.45 + 0.55 * e / taper)
        hh = h * f if e > 0 else -d * 0.3
        ww = w * f
        rows.append([p - nn * d - a * ww / 2, p + nn * hh, p - nn * d + a * ww / 2])
    g = Geo()
    idx = []
    for r in rows:
        s0 = len(g.v)
        g.v += [V(q) for q in r]
        idx.append((s0, s0 + 1, s0 + 2))
    for k in range(m - 1):
        (a0, b0, c0), (a1, b1, c1) = idx[k], idx[k + 1]
        g.f += [(a0, a1, b1, b0), (b0, b1, c1, c0)]
        g.c += [cols(k, 0), cols(k, 1)]
    # tampas das pontas (triangulos)
    g.f += [idx[0], tuple(reversed(idx[-1]))]
    g.c += [cols(0, 0), cols(m - 2, 0)]
    return g


def build_coral(fix=None):
    """Cabeca de coral-cerebro (Diploria labyrinthiformis) no fundo do Recife, com o cristal de sal rosa no topo.
    O que faz reconhecer:
    1. Domo baixo, mais largo que alto, levemente torto e lobado (nao e meia esfera nem cogumelo).
    2. Cristas e vales sinuosos cobrindo o domo inteiro, quase paralelos em cada trecho mas virando o tempo todo,
       com cristas que acabam e vales que se juntam (o "labirinto"). Aqui: linhas de fluxo igualmente espacadas
       de um campo suave na superficie, como as impressoes digitais.
    3. Borda viva com uma aba curta: o tecido vivo termina rente a areia e faz sombra sobre o esqueleto morto
       (cinza, com alga coralina lilas).
    4. Fluorescencia: coral de verdade brilha verde sob luz azul; aqui o fundo dos vales acende (parte _glow).
    5. Tocas de moreia no pe do domo (moreia mora em fenda de cabeca de coral): dali saem as guardias.
    6. Sal: halita forma cubos e cresce "em funil" (degraus afundados no topo do cubo); halita rosa existe
       (arqueias halofilas nas salinas).
    Partes: prop_coral_brilhante (coral, colisor mesh), prop_coral_brilhante_glow (vales fluorescentes; esconder
    = coral "apagado"), prop_coral_brilhante_cristal (sal, glow, colisor box; esconder quando quebra).
    Marcadores: cristal (centro do sal: alvo do golpe e onde nascem os 3 itens), toca_1 e toca_2 (boca das
    tocas; rotY olha para fora, de onde saem as moreias)."""
    M = Model("prop_coral_brilhante")
    A, B = 0.80, 0.72
    N = 22
    lobe = lambda th: 1 + 0.05 * math.sin(3 * th + 0.4) + 0.03 * math.sin(5 * th + 1.3)

    def ring(z, s, ph=0.0, jit=0.0, seed=0):
        rnd = random.Random(seed)
        out = []
        for th in angs(N, ph):
            k = s * lobe(th) * (1 + rnd.uniform(-jit, jit))
            out.append((A * k * math.cos(th), B * k * math.sin(th), z))
        return out

    # ---- domo vivo (fundo dos vales; as cristas vao por cima)
    live = [(0.10, 0.86), (0.17, 0.96), (0.29, 1.0), (0.45, 0.955), (0.61, 0.83), (0.74, 0.63), (0.835, 0.41),
            (0.885, 0.21), (0.90, 0.07)]
    dome = loft([ring(z, s) for z, s in live], lambda k, j: VALE_E if k <= 0 else NEON)
    # aba e domo se emendam no anel z 0,17 SEM tampas ali (as duas tampas ficariam coincidentes; o jogo desenha
    # props dos dois lados, entao ate face escondida pode piscar)
    lip = loft([ring(z, s) for z, s in live[:2]], lambda k, j: VALE_E, cap=False)
    lip.f.append(tuple(reversed(range(N)))); lip.c.append(VALE_E)              # tampa de baixo (sob a aba)
    glow = loft([ring(z, s) for z, s in live[1:]], lambda k, j: NEON, cap=False)
    nr = len(live) - 1
    glow.f.append(tuple(range((nr - 1) * N, nr * N))); glow.c.append(NEON)    # tampa do topo
    # tocas: cada uma ocupa o lugar de UM quadrado da 1a faixa do domo (z 0,17..0,29), que sai da malha; o labio
    # da toca cobre a borda do buraco. Colunas perto de -62 e 148 graus.
    hole_cols = [int(round((math.radians(a) % tau) / (tau / N) - 0.5)) % N for a in (-62, 148)]
    hole_quads = []
    for j in hole_cols:
        fi = j                                      # faixa 0 (sem tampa de baixo), lado j
        hole_quads.append([V(glow.v[i]) for i in glow.f[fi]])
    keep = [i for i in range(len(glow.f)) if i not in hole_cols]
    glow.f = [glow.f[i] for i in keep]; glow.c = [glow.c[i] for i in keep]
    # ---- esqueleto morto: faixa estreita entre a aba e a areia (enterrado 10 cm)
    dead = [(-0.10, 0.90, 0.0), (-0.02, 0.91, 0.06), (0.06, 0.865, 0.05), (0.13, 0.80, 0.0)]
    def dead_col(k, j):
        if k == 0:
            return CORALINA if j % 7 == 3 else (ESQ_E if j % 3 == 1 else ESQ)
        return ESQ_E
    M.put("prop_coral_brilhante", loft([ring(z, s, 0.14, jit, 11 + i) for i, (z, s, jit) in enumerate(dead)], dead_col), col="mesh")
    M.put("prop_coral_brilhante", lip, col="mesh")
    M.put("prop_coral_brilhante_glow", glow, mat="glow")

    H.clear_scene()
    tmp = to_obj("tmp_domo", dome.copy())
    S = Surface(tmp, (0, 0, 0.30))
    TOP = S.proj(V((0, 0, 2)))
    CRATER = 0.25

    # tocas: no pe do domo, entre as cristas
    holes = [S.proj(sum(q, V()) / len(q)) for q in hole_quads]

    def valid(p):
        if p.z < 0.15:
            return False
        if ((p.x - TOP.x) ** 2 + (p.y - TOP.y) ** 2) ** 0.5 < CRATER:
            return False
        for h in holes:
            nn = S.normal(h)
            nh = V((nn.x, nn.y, 0)).normalized()
            u = V((0, 0, 1)).cross(nh).normalized()
            d = p - h
            if (d.dot(u) / 0.25) ** 2 + (d.z / 0.15) ** 2 < 1:
                return False
        return True

    # campo: a direcao geral gira devagar em volta do domo, mais 3 ondas que fazem os meandros
    waves = [(V((2.1, -6.3, 1.7)), 0.4, 0.10), (V((-5.8, 2.4, 3.9)), 2.2, 0.085), (V((3.3, 4.6, -6.1)), 4.1, 0.07),
             (V((8.9, 5.2, 3.1)), 1.3, 0.045)]
    def field(p, n):
        g = V((0.50, 0.26, 0.12))
        for k, ph, a in waves:
            g += k * (a * math.cos(k.dot(p) + ph))
        t = n.cross(g)
        if t.length < 1e-6:
            t = n.cross(V((1, 0, 0)))
        return t.normalized()

    DSEP, STEP = 0.132, 0.11
    seeds = [V((0.1, -0.2, 0.5)), V((-0.4, 0.3, 0.4)), V((0.5, 0.4, 0.3)), V((-0.3, -0.5, 0.3))]
    ridges = streamlines(S, field, valid, DSEP, STEP, seeds, min_len=0.09, fill=500, seed_tol=0.66, stop_tol=0.40)
    hues = [(CER_A, CER_A2), (CER_B, CER_B2), (CER_C, CER_C2)]
    fix = fix or {}
    M.ridges = ridges
    for k, l in enumerate(ridges):
        c1, c2 = hues[(k * 7) % 3]
        # alturas diferentes de crista para crista: onde duas cristas se encostam, os lados nao ficam paralelos
        hk = (0.046, 0.056, 0.066)[k % 3] * fix.get(k, 1.0)
        M.put("prop_coral_brilhante", tent(l, S, 0.158 * (1 + 0.6 * (1 - fix.get(k, 1.0))), hk, 0.022, lambda kk, j, c1=c1, c2=c2: c1 if j == 0 else c2), col="mesh")
    print(f"[temperos] coral: {len(ridges)} cristas ({sum(len(l) for l in ridges)} pts)")

    # ---- cratera do sal: aro de coral quebrado em volta
    for i, th in enumerate(angs(7, 0.2)):
        rr = CRATER * random.Random(40 + i).uniform(0.95, 1.1)
        pp = S.proj(V((TOP.x + rr * math.cos(th), TOP.y + rr * math.sin(th), 0.85)))
        if pp is None:
            continue
        nn = S.normal(pp)
        lump = ico(0.05, hues[i % 3][0], seed=60 + i, jit=0.22, scale=(1.3, 0.85, 0.6))
        frame_to(lump, pp + nn * 0.004, *(_basis(nn, V((math.cos(th), math.sin(th), 0)))))
        M.put("prop_coral_brilhante", lump, col="mesh")

    # ---- cristal de sal: cubos de halita brotando da cratera, girados (nenhuma face paralela a outra)
    sal = Geo()
    shade_sal = by_normal(lambda n, c: SAL if n.z > 0.6 else (SAL_M if n.z > -0.25 else SAL_E))
    cubes = [  # (x, y, aresta, giro XYZ, degraus): drusa de cubos intercrescidos, o maior meio de lado
        (0.02, 0.0, 0.24, (19, -13, 23), 2),
        (-0.17, 0.08, 0.19, (-33, 14, 58), 2),
        (0.16, 0.13, 0.17, (27, 35, -17), 1),
        (0.13, -0.17, 0.16, (-24, -38, 9), 1),
        (-0.12, -0.16, 0.14, (43, 7, 77), 1),
        (-0.03, 0.21, 0.12, (-14, 47, 36), 0),
        (0.25, -0.01, 0.10, (31, -52, 63), 0),
        (-0.26, -0.03, 0.09, (-47, -21, 14), 0),
        (0.07, 0.25, 0.08, (52, -14, 31), 0),
        (0.23, 0.18, 0.07, (-36, 61, -8), 0),
        (-0.09, -0.27, 0.075, (17, 44, -51), 0),
        (0.19, -0.22, 0.065, (63, 22, 40), 0),
        (-0.22, 0.21, 0.07, (-58, 31, -27), 0),
    ]
    top = 0.0
    rots = spread_rots([c[3] for c in cubes])
    for i, ((x, y, s, _, hop), rot) in enumerate(zip(cubes, rots)):
        pp = S.drop(x * 0.85, y * 0.85)
        c = cube(s, shade_sal, hop)
        place(c, pp + V((0, 0, s * 0.24)), rot)
        top = max(top, max(v.z for v in c.v))
        sal.add(c)
    M.put("prop_coral_brilhante_cristal", sal, mat="glow", col="box")
    M.mark("cristal", (0.0, 0.0, 0.5 * (TOP.z + top)))

    # ---- tocas de moreia: boca oval com labio, funil escuro para dentro do coral
    for idx, hp in enumerate(holes):
        nrm = S.normal(hp)
        nh = V((nrm.x, nrm.y, 0)).normalized()
        u = V((0, 0, 1)).cross(nh).normalized()
        w = nh.cross(u).normalized()
        hw, hh = 0.17, 0.088
        rj = random.Random(90 + idx)
        jit = [1 + rj.uniform(-0.10, 0.14) for _ in range(10)]
        def ell(sc, depth, up=0.0):
            return [hp + u * (hw * sc * jit[i] * math.cos(a)) + w * (hh * sc * jit[i] * math.sin(a) * (0.86 if math.sin(a) < 0 else 1.0) + up)
                    + nh * depth for i, a in enumerate(angs(10, 0.1))]
        rows = [ell(1.40, -0.035), ell(1.08, 0.02, 0.006), ell(0.86, 0.004), ell(0.70, -0.12), [hp - nh * 0.24] * 10]
        M.put("prop_coral_brilhante", loft(rows, lambda kk, j: [CER_B2, CER_B if j % 3 else CER_A, TOCA_E, TOCA_E][min(kk, 3)], cap=False), col="mesh")
        M.mark(f"toca_{idx + 1}", hp + nh * 0.06, facing=(nh.x, nh.y))

    # ---- cascalho de coral morto na areia
    for i, (th, rr, s) in enumerate([(0.5, 0.95, 0.10), (1.9, 0.98, 0.075), (3.4, 0.93, 0.09), (4.6, 1.0, 0.065),
                                     (5.5, 0.94, 0.08)]):
        p = V((A * rr * math.cos(th), B * rr * math.sin(th), -0.015))
        g = ico(s, by_normal(lambda n, c: ESQ_C if n.z > 0.5 else ESQ), seed=80 + i, jit=0.25, scale=(1.3, 1.0, 0.55))
        place(g, p, (0, 0, math.degrees(th) * 1.7))
        M.put("prop_coral_brilhante", g, col="mesh")

    bpy.data.objects.remove(tmp, do_unlink=True)
    return M


def _basis(n, hint):
    """Eixos (x, y, z) com z = n e x o mais perto possivel de hint."""
    z = V(n).normalized()
    x = (V(hint) - z * V(hint).dot(z))
    if x.length < 1e-6:
        x = z.cross(V((0, 1, 0)))
    x.normalize()
    y = z.cross(x)
    return x, y, z



# ================================================================== 2. MONTE DE NEVE BRILHANDO
def ice_columns(specs, shade):
    """Drusa de colunas hexagonais de gelo. specs: (base xyz, direcao, raio, comprimento, ponta, fase)."""
    g = Geo()
    for base, d, r, L, end, ph in specs:
        c = hexcol(r, L, shade, end=end, ph=ph)
        z = V(d).normalized()
        x, y, z = _basis(z, V((1, 0.3, 0)))
        frame_to(c, base, x, y, z)
        g.add(c)
    return g


SHADE_GELO = by_normal(lambda n, c: GELO if n.z > 0.55 else (GELO_M if n.z > -0.3 else GELO_E))
SHADE_NEVE = by_normal(lambda n, c: NEVE if n.z > 0.72 else (NEVE_M if n.z > 0.35 else (NEVE_S if n.z > -0.15 else NEVE_E)))


def build_monte():
    """Monte de neve que o pinguim domesticado cisca na Geleira; o Cristal Glacial esta embaixo.
    O que faz reconhecer:
    1. Neve fofa amontoada: lombadas macias e arredondadas (nada de aresta de pedra), mais largo que alto,
       com um lado em rampa (a neve jogada) e o outro mais em pe.
    2. Neve recem-revirada: torroes soltos rolados em volta e um leque de neve jogada para tras do lado da rampa
       (pinguim cisca para tras com os pes, como galinha).
    3. Os riscos do pinguim: tres sulcos paralelos (tres dedos) descendo o flanco da frente, com a neve empurrada
       em cordoes dos dois lados; no fundo de cada sulco vaza a luz azul do cristal (parte _glow).
    4. O cristal: gelo de verdade cresce em prisma hexagonal de topo chato; as pontas furam a neve no alto.
    Partes: prop_monte_neve (neve, colisor box), prop_monte_neve_glow (pontas do cristal e veios dos sulcos).
    Marcadores: cristal (alvo dos golpes de picareta e onde nascem os 3 itens)."""
    M = Model("prop_monte_neve")
    N = 18
    RX, RY = 0.62, 0.52
    def lump(th):
        return 1 + 0.07 * math.sin(2 * th + 0.7) + 0.05 * math.sin(3 * th + 2.1) + 0.03 * math.sin(5 * th + 0.3)
    # perfil macio (mais aneis onde curva); o lado +X desce em rampa comprida (neve jogada)
    prof = [(-0.06, 1.03), (0.0, 1.0), (0.06, 0.95), (0.13, 0.86), (0.21, 0.73), (0.29, 0.57), (0.35, 0.40),
            (0.39, 0.23), (0.405, 0.08)]
    rows = []
    for i, (z, s_) in enumerate(prof):
        row = []
        for th in angs(N, 0.17 * i):
            ramp = 1 + 0.30 * max(0.0, math.cos(th)) ** 2 * (1 - z / 0.41)
            k = s_ * lump(th + 0.12 * i) * ramp
            zz = z * (1 - 0.10 * max(0.0, math.cos(th)) ** 2)
            row.append((RX * k * math.cos(th), RY * k * math.sin(th), zz))
        rows.append(row)
    mound = loft(rows, lambda k, j: SHADE_NEVE)
    M.put("prop_monte_neve", mound, col="box")
    H.clear_scene()
    tmp = to_obj("tmp_monte", mound.copy())
    S = Surface(tmp, (0, 0, 0.02))

    # ---- riscos do pinguim: 3 sulcos paralelos descendo o flanco da frente (-Y), do alto ate perto do chao
    TH = math.radians(-100)
    fwd = V((math.cos(TH), math.sin(TH), 0))
    side = V((-fwd.y, fwd.x, 0))
    for f in (-1, 0, 1):
        pts = []
        for t in range(7):
            a = 0.12 + 0.065 * t
            q = S.proj(fwd * a + side * (f * 0.095 * (1 + 0.10 * t)) + V((0, 0, 0.30 - 0.04 * t)))
            if q is not None and q.z > 0.05:
                pts.append(q)
        M.put("prop_monte_neve_glow", tent(pts, S, 0.034, 0.006, 0.012, lambda k, j: GELO_M, taper=1), mat="glow")
        for sg, hgt in ((1, 0.040), (-1, 0.030)):
            cord = []
            for i, p in enumerate(pts):
                nn = S.normal(p)
                t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
                a = nn.cross(t).normalized()
                cord.append(S.proj(p + a * sg * 0.034) or p)
            M.put("prop_monte_neve", tent(cord, S, 0.044, hgt * (1 + 0.05 * f), 0.012, lambda k, j: SHADE_NEVE, taper=2), col="box")
    # ---- leque de neve jogada (lado da rampa, +X) e torroes soltos em volta
    clods = [(0.12, 1.40, 0.095), (-0.28, 1.34, 0.07), (0.42, 1.30, 0.065), (0.02, 1.62, 0.055), (2.6, 1.04, 0.06),
             (3.9, 1.03, 0.07)]
    for i, (th, rr, r) in enumerate(clods):
        p = V((RX * rr * math.cos(th), RY * rr * math.sin(th), r * 0.12))
        g = ico(r, SHADE_NEVE, seed=200 + i, jit=0.06, scale=(1.35, 1.1, 0.62))
        place(g, p, (0, 0, i * 37))
        M.put("prop_monte_neve", g, col="box")
    # ---- o cristal furando a neve no alto do monte
    top = S.proj(V((-0.04, 0.05, 1.0)))
    specs = [
        (top + V((0.00, 0.00, -0.12)), (0.10, 0.06, 1.0), 0.062, 0.33, "flat", 0.0),
        (top + V((-0.09, 0.06, -0.11)), (-0.55, 0.30, 0.78), 0.044, 0.24, "flat", 0.3),
        (top + V((0.09, 0.07, -0.11)), (0.50, 0.45, 0.74), 0.038, 0.21, "hollow", 0.6),
        (top + V((-0.02, 0.12, -0.10)), (-0.10, 0.70, 0.70), 0.030, 0.16, "flat", 0.2),
        (top + V((-0.11, -0.04, -0.09)), (-0.62, -0.30, 0.73), 0.026, 0.13, "cap", 0.8),
    ]
    M.put("prop_monte_neve_glow", ice_columns(specs, SHADE_GELO), mat="glow")
    M.mark("cristal", top + V((0, 0, 0.08)))
    bpy.data.objects.remove(tmp, do_unlink=True)
    return M


# ================================================================== 3. PIMENTA AMALDICOADA
def pepper_geo(seed=0, curl=1.0):
    """Uma pimenta pendurada, no referencial do pe do pedicelo (origem, onde prende no galho); a vagem desce em -Z.
    Devolve (corpo, brasa): a ponta da cauda e a parte glow."""
    rnd = random.Random(seed)
    body, ember = Geo(), Geo()
    # pedicelo: sai do galho, faz um cotovelo e cai; anel de estrangulamento antes do calice (traco do C. chinense)
    ped = [(0, 0, 0.004), (0.006, 0, -0.016), (0.010, 0, -0.034), (0.009, 0, -0.046)]
    body.add(sweep(ped, [0.0058, 0.0060, 0.0066, 0.0070], 5, PEDICELO, ph=0.3))
    cz = -0.046
    # calice: comeca 5 mm DENTRO do pedicelo (as tampas nao se encostam) e abre para baixo em taca sobre o ombro
    cup = lathe([(-0.005, 0.0062, PEDICELO), (0.003, 0.0052, CALICE_E), (0.006, 0.0090, CALICE), (0.010, 0.0185, CALICE),
                 (0.0135, 0.0238, CALICE), (0.0185, 0.0232, CALICE_E), (0.0205, 0.0)], 7, ph=0.2).rot('X', -90).mv(0.009, 0, cz)
    body.add(cup)
    # 7 dentes de sepala descendo sobre o ombro
    for i, th in enumerate(angs(7, 0.2 + tau / 14)):
        d = V((math.cos(th), math.sin(th), 0))
        base = V((0.009, 0, cz - 0.016)) + d * 0.0225
        body.add(sweep([base, base + d * 0.004 + V((0, 0, -0.010))], [0.0042, 0.0], 3, CALICE_E, ph=th))
    # vagem: secoes com amassados (pele enrugada da bhut jolokia) e ombro lobado; a cauda curva e afina em ponta
    N = 8
    spine = []
    L = [(-0.058, 0.0190, 0.10, 0.00), (-0.068, 0.0222, 0.12, 0.10), (-0.084, 0.0228, 0.14, 0.25),
         (-0.102, 0.0206, 0.16, 0.40), (-0.121, 0.0172, 0.15, 0.55), (-0.138, 0.0132, 0.12, 0.70),
         (-0.153, 0.0092, 0.08, 0.84), (-0.165, 0.0055, 0.04, 0.94), (-0.174, 0.0, 0.0, 1.0)]
    rows, dent = [], []
    for k, (z, r, amp, t) in enumerate(L):
        x = 0.009 + curl * (0.030 * t ** 2.2)
        z -= 0.005                                         # o ombro entra na taca do calice com folga
        ph = rnd.uniform(0, tau)
        row, drow = [], []
        for i, th in enumerate(angs(N, 0.2 * k)):
            m = amp * math.sin(3 * th + ph) + 0.6 * amp * math.sin(5 * th + 2 * ph)
            if k <= 1:
                m += 0.10 * math.cos(4 * th)                 # ombros (4 lobos)
            rr = r * (1 + m)
            row.append(V((x + rr * math.cos(th), rr * math.sin(th), z)))
            drow.append(m)
        rows.append(row)
        dent.append(drow)
    # o eixo da cauda inclina com a curva: gira cada anel em torno do proprio centro
    for k in range(1, len(rows)):
        c0 = sum(rows[k - 1], V()) / N
        c1 = sum(rows[k], V()) / N
        d = (c1 - c0).normalized()
        q = V((0, 0, -1)).rotation_difference(d)
        rows[k] = [c1 + q @ (p - c1) for p in rows[k]]
    cut = 5
    def col(k, j):
        if k < 0:
            return PIM_E
        m = dent[min(k, len(dent) - 1)][j]
        return PIM_E if m < -0.06 else (PIM_C if m > 0.09 else PIM)
    body.add(loft(rows[:cut + 1], col, cap=False))     # sem tampa em cima: a boca fica dentro do calice (solido fechado)
    ember.add(loft(rows[cut:], lambda k, j: (BRASA_E, BRASA, BRASA_C)[min(max(k, 0), 2)], cap=False))
    return body, ember


def build_pimenta(item=False):
    """Pimenta Amaldicoada = bhut jolokia (a "pimenta-fantasma"), que combina com o Cemiterio.
    O que faz reconhecer:
    1. Vagem comprida e enrugada, cheia de amassados, ombros largos em 4 lobos logo abaixo do calice.
    2. Cauda que afina numa ponta curva, de escorpiao.
    3. Calice em taca e o anel de estrangulamento entre calice e pedicelo (traco do Capsicum chinense).
    4. Pendura do galho: pedicelo com cotovelo.
    5. Amaldicoada e "pimenta de estouro": a ponta da cauda e uma brasa acesa (parte _glow), o mesmo fogo dos
       estouros de chama que ela da na grelha.
    prop_pimenta: origem no pe do pedicelo (vai no marcador pimenta_N da pimenteira); colisor box (E para colher).
    item_pimenta: a mesma pimenta deitada (vagem ao longo de +X), origem no centro."""
    name = "item_pimenta" if item else "prop_pimenta"
    M = Model(name)
    body, ember = pepper_geo(seed=7)
    if item:
        # deitada: a vagem (que descia em -Z) passa a apontar para +X, o calice para cima e de lado
        for g in (body, ember):
            g.rot('Y', -90).rot('X', 12)
        allv = body.v + ember.v
        c = V(((min(p.x for p in allv) + max(p.x for p in allv)) / 2, (min(p.y for p in allv) + max(p.y for p in allv)) / 2,
               (min(p.z for p in allv) + max(p.z for p in allv)) / 2))
        for g in (body, ember):
            g.mv(-c.x, -c.y, -c.z)
    M.put(name, body, col="box")
    M.put(name + "_glow", ember, mat="glow")
    return M


# ================================================================== 4. PIMENTEIRA NO MASTRO
MAST_R = 0.18          # raio do topo do mastro do Santa Bruma (blender/islands/cemiterio.py: rod(..., .35, end=.18))


def leaf(L, w, col, droop=0.35, fold=0.30, curl=0.0):
    """Folha ovada de pimenteira (ponta aguda), dobrada na nervura e caida na ponta. Base na origem, ao longo de +X,
    face de cima para +Z. 10 triangulos; superficie simples (o jogo desenha dos dois lados)."""
    mid = [0.0, 0.30, 0.62, 1.0]
    side = [(0.28, 1.0), (0.62, 0.80)]
    def z(t, off):
        return -droop * L * t * t - fold * w * off
    m = [V((L * t, 0, z(t, 0))) for t in mid]
    pts = []
    for sg in (1, -1):
        pts.append([V((L * t, sg * w * 0.5 * k + sg * curl * L * t * t, z(t, k))) for t, k in side])
    g = Geo()
    g.v = m + pts[0] + pts[1]                     # 0..3 nervura, 4,5 esquerda, 6,7 direita
    g.f = [(0, 4, 1), (1, 4, 5), (1, 5, 2), (2, 5, 3),
           (0, 1, 6), (1, 2, 7), (1, 7, 6), (2, 3, 7)]
    c2 = col[1] if isinstance(col, tuple) else col
    c1 = col[0] if isinstance(col, tuple) else col
    g.c = [c1] * 4 + [c2] * 4
    return g


def flower(r, col):
    """Flor de pimenteira pendurada: 5 petalas em estrela (branco-esverdeado), viradas para baixo."""
    g = Geo()
    c = V((0, 0, 0))
    g.v.append(V((0, 0, -0.25 * r)))
    for i, th in enumerate(angs(10, 0.0)):
        rr = r if i % 2 == 0 else 0.38 * r
        g.v.append(V((rr * math.cos(th), rr * math.sin(th), -0.45 * r if i % 2 == 0 else -0.10 * r)))
    g.f = [(0, 1 + i, 1 + (i + 1) % 10) for i in range(10)]
    g.c = [col] * 10
    return g


def build_pimenteira(fix=None):
    """Pimenteira (Capsicum chinense) que brota no topo do mastro do naufragio, so na nevoa verde.
    O que faz reconhecer:
    1. Ramificacao dicotomica: cada no do caule se divide em dois (traco do genero Capsicum), em planos alternados.
    2. Caule verde-escuro anguloso com os nos arroxeados e inchados (antocianina do C. chinense); base lenhosa.
    3. Folhas grandes, ovadas e de ponta aguda, dobradas na nervura, saindo dos nos.
    4. Flores pequenas branco-esverdeadas e as vagens penduradas nos nos, viradas para baixo.
    5. Amaldicoada e agarrada no mastro: raizes nodosas abracam o topo do mastro e descem pela madeira, sobre um
       tufo de musgo; as flores acendem verde-fantasma (parte _glow), como a nevoa do Cemiterio.
    Origem: centro do topo do mastro (raio do mastro ali: 0,18 m). Partes: prop_pimenteira (colisor none),
    prop_pimenteira_glow (flores). Marcadores pimenta_1..3: pe do pedicelo de cada pimenta (prop_pimenta vai ali;
    rotY gira o prop_pimenta para a vagem cair para fora da moita)."""
    fix = fix or {}
    M = Model("prop_pimenteira")
    rnd = random.Random(21)
    # ---- tufo de musgo e terra no topo do mastro (passa um pouco da borda e esconde a juncao)
    N = 12
    rows = []
    for i, (z, s) in enumerate([(-0.035, 1.02), (0.005, 1.10), (0.040, 0.92), (0.062, 0.55), (0.070, 0.15)]):
        rr = random.Random(30 + i)
        rows.append([(MAST_R * s * (1 + rr.uniform(-0.06, 0.06)) * math.cos(th), MAST_R * s * (1 + rr.uniform(-0.06, 0.06)) * math.sin(th),
                      z + rr.uniform(-0.006, 0.006)) for th in angs(N, 0.13 * i)])
    M.put("prop_pimenteira", loft(rows, lambda k, j: (TRONCO_E if k <= 0 else (MUSGO if (k + j) % 3 else FOLHA_E))))
    # ---- raizes: saem do tufo, passam por cima da borda e descem agarradas no mastro
    for i, th in enumerate(angs(7, 0.35)):
        tw = rnd.uniform(-0.5, 0.5)
        L = rnd.uniform(0.22, 0.42)
        rr = MAST_R + 0.024
        d = V((math.cos(th), math.sin(th), 0))
        pts = [d * 0.10 + V((0, 0, 0.055)), d * (MAST_R + 0.016) + V((0, 0, 0.040)), d * (rr + 0.008) + V((0, 0, -0.025))]
        for k in range(1, 5):
            a = th + tw * 0.16 * k + 0.10 * math.sin(2.7 * k + i)        # serpenteia na madeira
            pts.append(V((math.cos(a), math.sin(a), 0)) * (rr - 0.002 * k) + V((0, 0, -0.025 - L * k / 4)))
        M.put("prop_pimenteira", sweep(pts, [0.030, 0.027, 0.023, 0.020, 0.016, 0.011, 0.0], 5,
                                       [RAIZ, TRONCO, RAIZ, TRONCO_E, RAIZ, TRONCO], ph=i))
        if i % 2 == 0:      # raiz secundaria
            b0 = pts[3]
            a = th + 0.35 * (1 if i % 4 else -1)
            q = [b0, V((math.cos(a), math.sin(a), 0)) * (rr - 0.004) + V((0, 0, b0.z - 0.08)),
                 V((math.cos(a + 0.12), math.sin(a + 0.12), 0)) * (rr - 0.006) + V((0, 0, b0.z - 0.15))]
            M.put("prop_pimenteira", sweep(q, [0.012, 0.009, 0.0], 4, RAIZ, ph=0.5 + i))
    # ---- caule dicotomico
    nodes = []          # (pos, nivel, direcao)
    def branch(p0, d, L, r, lvl, plane, ph=0.0):
        d = d.normalized()
        bend = plane.cross(d).normalized() * 0.08 * L
        p1 = p0 + d * L * 0.5 + bend
        p2 = p0 + d * L
        cols = [TRONCO, TRONCO_E] if lvl == 0 else [NO, CAULE]
        # os dois filhos nascem do mesmo no: comecam finos e girados um em relacao ao outro (sem faces paralelas)
        M.put("prop_pimenteira", sweep([p0, p1, p2], [r * (0.75 if lvl else 1.0), r * 0.92, r * 0.82], 5, cols, ph=ph))
        # no inchado arroxeado
        if lvl == 0:
            M.put("prop_pimenteira", place(ico(r * 1.25, TRONCO_E, seed=300, jit=0.12), p2, (0, 0, 17)))
        nodes.append((p2, lvl, d))
        if lvl >= 3:
            return
        if lvl == 0:
            # o tronco abre em tres hastes (o C. chinense costuma ter 2 ou 3), copa redonda vista de cima
            for k, az in enumerate((0.3, 2.4, 4.4)):
                nd = (d * 1.0 + V((math.cos(az), math.sin(az), 0)) * 0.50).normalized()
                npl = V((-math.sin(az), math.cos(az), 0))
                branch(p2, nd, L * rnd.uniform(1.05, 1.2), r * 0.66, 1, npl, ph=0.21 * k)
            return
        ang = math.radians(rnd.uniform(34, 46))
        for sg in (1, -1):
            q = Matrix.Rotation(sg * ang, 3, plane)
            nd = (q @ d)
            nd = (nd + V((0, 0, 0.30 if lvl < 2 else 0.05))).normalized()
            npl = d.cross(plane).normalized()          # o proximo plano gira 90 graus
            branch(p2, nd, (L if lvl == 0 else L * rnd.uniform(0.76, 0.86)) * (1.15 if lvl == 0 else 1.0), r * 0.72, lvl + 1, npl,
                   ph=0.4 * lvl + (0.63 if sg > 0 else 0.0))
    branch(V((0.0, 0.0, 0.04)), V((0.05, -0.03, 1.0)), 0.20, 0.036, 0, V((1, 0.2, 0)).normalized())
    # ---- marcadores das pimentas: tres nos da periferia, em lados e alturas diferentes, com o vao livre embaixo
    outer = [n for n in nodes if n[1] >= 2]
    def az(p):
        return math.atan2(p.y, p.x)
    picks = []
    for target in (math.radians(-70), math.radians(50), math.radians(170)):
        best = min([n for n in outer if n not in picks],
                   key=lambda n: (abs(math.remainder(az(n[0]) - target, tau)) - 2.2 * V((n[0].x, n[0].y, 0)).length))
        picks.append(best)
    peppers = []
    for i, (p, lvl, d) in enumerate(picks):
        out = V((p.x, p.y, 0)).normalized()
        M.mark(f"pimenta_{i + 1}", p, facing=(-out.y, out.x))
        peppers.append((p, out))
    def free(q):
        for p, out in peppers:
            c = p + out * 0.02
            if (V((q.x - c.x, q.y - c.y, 0)).length < 0.075) and (p.z - 0.22 < q.z < p.z + 0.03):
                return False
        return True
    # ---- folhas: 2 a 3 por no (menos no tronco), para fora e caidas
    leaves = []
    li = 0
    spots = []
    for p, lvl, d in nodes:
        if lvl == 0:
            continue
        spots.append((p, lvl, d, 3))
        if lvl >= 2:
            spots.append((p - d * 0.07, lvl, d, 2))      # folhas no meio do galho
    for p, lvl, d, n in spots:
        for k in range(n):
            a0 = rnd.uniform(0, tau)
            spin = a0 + k * tau / n + fix.get(li, 0.0)
            out = V((math.cos(spin), math.sin(spin), 0))
            dirv = (out + d * 0.6 + V((0, 0, -0.05))).normalized()
            L = rnd.uniform(0.13, 0.18) * (0.85 if lvl == 3 else 1.0)
            w = L * rnd.uniform(0.48, 0.56)
            c = rnd.random()
            col = (FOLHA, FOLHA_M) if c < 0.45 else ((FOLHA_M, FOLHA_E) if c < 0.85 else (FOLHA_X, FOLHA))
            g = leaf(L, w, col, droop=rnd.uniform(0.25, 0.45), fold=rnd.uniform(0.22, 0.38), curl=rnd.uniform(-0.08, 0.08))
            tilt = rnd.uniform(-25, 10) + fix.get(li, 0.0) * 40
            x = dirv
            y = V((0, 0, 1)).cross(x).normalized()
            z = x.cross(y).normalized()
            m = Matrix.Rotation(math.radians(tilt), 4, 'X')
            g.xf(m)
            frame_to(g, p + dirv * 0.006, x, y, z)
            tip = p + dirv * L
            ok = all(free(q) for q in (p + dirv * L * 0.5, tip))
            if ok:
                M.put("prop_pimenteira", g)
                leaves.append((li, sum(g.v, V()) / len(g.v)))
            li += 1
    M.leaves = leaves
    # ---- flores: nos de nivel 3 que nao tem pimenta
    fl = Geo()
    for i, (p, lvl, d) in enumerate([n for n in nodes if n[1] == 3 and n not in picks][:6]):
        fl.add(sweep([p, p + V((0.008, 0, -0.030))], [0.0040, 0.0034], 4, PEDICELO))
        fl.add(place(flower(0.030, FLOR), p + V((0.008, 0, -0.033)), (rnd.uniform(-15, 15), rnd.uniform(-15, 15), i * 31)))
    M.put("prop_pimenteira_glow", fl, mat="glow")
    return M


def build_pimenteira_checked():
    fix = {}
    for it in range(8):
        M = build_pimenteira(fix)
        path = M.export()
        pairs = coplanar_pairs(path)
        print(f"[temperos] pimenteira rodada {it}: {len(pairs)} pares coplanares", [(tuple(round(c, 3) for c in a), tuple(round(c, 3) for c in b)) for a, b in pairs[:4]])
        if not pairs:
            return M
        for a, b in pairs:
            for c in (a, b):
                d, li = min(((c - q).length, li) for li, q in M.leaves)
                if d < 0.10:
                    fix[li] = fix.get(li, 0.0) + 0.5
    raise RuntimeError("pimenteira: pares coplanares nao sumiram")


# ================================================================== 5. ITENS DE MAO (sal e cristal glacial)
def center_model(M):
    """Leva a origem para o centro da caixa do modelo (item de mao)."""
    allv = [p for g, _, _ in M.parts.values() for p in g.v]
    c = V(((min(p.x for p in allv) + max(p.x for p in allv)) / 2, (min(p.y for p in allv) + max(p.y for p in allv)) / 2,
           (min(p.z for p in allv) + max(p.z for p in allv)) / 2))
    for g, _, _ in M.parts.values():
        g.mv(-c.x, -c.y, -c.z)
    for k, (p, rot) in list(M.marks.items()):
        M.marks[k] = (p - c, rot)
    return M


def build_item_sal():
    """Cristal de Sal de Coral (item): a drusa de halita rosa arrancada da cabeca de coral, ainda presa num caco
    do coral-cerebro (cristas oliva por cima, fratura cinza do esqueleto por baixo). Mesmos tracos do sal do prop:
    cubos intercrescidos, o maior com os degraus "em funil" no topo. Partes: item_sal_coral (caco, colisor box),
    item_sal_coral_glow (sal). Origem no centro."""
    M = Model("item_sal_coral")
    N = 9
    rnd = random.Random(51)
    def ring(z, r, jit):
        return [(r * (1 + rnd.uniform(-jit, jit)) * math.cos(th) * 1.15, r * (1 + rnd.uniform(-jit, jit)) * math.sin(th), z + rnd.uniform(-0.004, 0.004))
                for th in angs(N, 0.3)]
    rows = [ring(-0.030, 0.040, 0.22), ring(-0.016, 0.060, 0.14), ring(0.004, 0.066, 0.08), ring(0.020, 0.058, 0.05),
            ring(0.030, 0.036, 0.03), ring(0.034, 0.012, 0.0)]
    def ccol(k, j):
        if k <= 0:
            return ESQ_E if k < 0 else (ESQ if j % 2 else ESQ_E)      # fratura de baixo
        if k == 1:
            return ESQ if j % 3 else CORALINA
        return VALE
    chunk = loft(rows, ccol)
    M.put("item_sal_coral", chunk, col="box")
    H.clear_scene()
    tmp = to_obj("tmp_caco", chunk.copy())
    S = Surface(tmp, (0, 0, -0.01), e=0.008)
    # duas cristas do cerebro no topo do caco, curvas e paralelas
    for i, off in enumerate((-0.044, -0.008, 0.030)):
        pts = [S.drop(x, off + 0.008 * math.sin(x * 60 + i)) for x in (-0.066, -0.050, -0.034, -0.018, -0.002, 0.014)]
        pts = [p for p in pts if p is not None and p.z > 0.0]
        M.put("item_sal_coral", tent(pts, S, 0.034, 0.011 + 0.003 * i, 0.006, lambda k, j, i=i: [(CER_B, CER_B2), (CER_A, CER_A2), (CER_C, CER_C2)][i][j], taper=1), col="box")
    sal = Geo()
    shade_sal = by_normal(lambda n, c: SAL if n.z > 0.6 else (SAL_M if n.z > -0.25 else SAL_E))
    # drusa encostada no lado +X do caco (o lado -X mostra as cristas do coral)
    cubes = [(0.030, 0.004, 0.056, (24, -18, 27), 2), (0.010, 0.032, 0.044, (-33, 16, 61), 1),
             (0.054, 0.030, 0.038, (28, 37, -19), 1), (0.044, -0.030, 0.040, (-26, -41, 11), 0),
             (0.008, -0.026, 0.032, (46, 9, 74), 0), (0.062, -0.004, 0.030, (-52, 27, 38), 0),
             (-0.012, 0.006, 0.026, (17, 58, -33), 0)]
    rots = spread_rots([c[3] for c in cubes])
    for (x, y, s_, _, hop), rot in zip(cubes, rots):
        pp = S.drop(x, y)
        sal.add(place(cube(s_, shade_sal, hop), pp + V((0, 0, s_ * 0.22)), rot))
    M.put("item_sal_coral_glow", sal, mat="glow")
    bpy.data.objects.remove(tmp, do_unlink=True)
    return center_model(M)


def build_item_glacial():
    """Cristal Glacial (item): drusa de colunas hexagonais de gelo de topo chato (como o gelo cresce de verdade),
    uma delas oca, saindo de um torrao de neve compactada (veio do monte que o pinguim ciscou).
    Partes: item_cristal_glacial (neve, colisor box), item_cristal_glacial_glow (gelo). Origem no centro."""
    M = Model("item_cristal_glacial")
    N = 9
    rnd = random.Random(61)
    def ring(z, r, jit):
        return [(r * (1 + rnd.uniform(-jit, jit)) * math.cos(th), r * (1 + rnd.uniform(-jit, jit)) * math.sin(th) * 0.9, z)
                for th in angs(N, 0.2)]
    rows = [ring(-0.018, 0.040, 0.15), ring(-0.004, 0.056, 0.10), ring(0.012, 0.054, 0.08), ring(0.024, 0.036, 0.05),
            ring(0.030, 0.012, 0.0)]
    snow = loft(rows, lambda k, j: SHADE_NEVE)
    M.put("item_cristal_glacial", snow, col="box")
    specs = [
        (V((0.004, 0.000, 0.000)), (0.06, -0.04, 1.0), 0.020, 0.115, "flat", 0.0),
        (V((-0.020, 0.012, 0.004)), (-0.55, 0.28, 0.79), 0.015, 0.085, "hollow", 0.3),
        (V((0.020, 0.014, 0.004)), (0.48, 0.42, 0.77), 0.014, 0.078, "flat", 0.6),
        (V((0.012, -0.020, 0.002)), (0.30, -0.62, 0.72), 0.012, 0.064, "flat", 0.2),
        (V((-0.016, -0.016, 0.004)), (-0.42, -0.50, 0.75), 0.010, 0.050, "cap", 0.8),
        (V((-0.002, 0.024, 0.004)), (-0.05, 0.62, 0.78), 0.009, 0.046, "flat", 0.45),
    ]
    M.put("item_cristal_glacial_glow", ice_columns(specs, SHADE_GELO), mat="glow")
    return center_model(M)


# ================================================================== checagem de faces coplanares
_cp = None


def coplanar_mod():
    global _cp
    if _cp is None:
        import importlib.util
        spec = importlib.util.spec_from_file_location("coplanar_audit", os.path.join(ROOT, "build", "besta-audit", "coplanar.py"))
        _cp = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(_cp)
        _cp.DIST = FOLGA
    return _cp


def coplanar_pairs(path):
    """Pares de MESMO sentido (criterios classico e local, folga de 2,5 mm), como em build/besta-audit/coplanar.py.
    Devolve [(centro_tri_a, centro_tri_b)] no referencial Blender do modelo."""
    cp = coplanar_mod()
    T, own = cp.load(path)
    _, same, _ = cp.find(T)
    _, same_l, _ = cp.find(T, local=True)
    keys = {r[:2] for r in same} | {r[:2] for r in same_l}
    return [(V(T[i].mean(0)), V(T[k].mean(0))) for i, k in sorted(keys)]


def build_coral_checked():
    """Coral: as cristas sao geradas; onde duas se encostam com lados paralelos (par coplanar), a crista culpada
    abaixa e alarga um pouco (angulo diferente) e o modelo e refeito, ate a checagem sair 0."""
    fix = {}
    for it in range(8):
        M = build_coral(fix)
        path = M.export()
        pairs = coplanar_pairs(path)
        print(f"[temperos] coral rodada {it}: {len(pairs)} pares coplanares")
        if not pairs:
            return M
        for a, b in pairs:
            for c in (a, b):
                best = min(((min((c - q).length for q in l), k) for k, l in enumerate(M.ridges)))
                if best[0] < 0.12:
                    fix[best[1]] = fix.get(best[1], 1.0) * 0.8
    raise RuntimeError("coral: pares coplanares nao sumiram")


# ================================================================== previas
def load_htfm(path, mat, glowmat=None):
    d = json.load(open(path, encoding="utf-8"))
    objs = []
    for p in d["parts"]:
        v, t, uv = p["v"], p["t"], p["uv"]
        n = len(v) // 3
        me = bpy.data.meshes.new(p["name"])
        if d.get("axis") == "mesh":
            verts = [(v[3 * i], -v[3 * i + 1], v[3 * i + 2]) for i in range(n)]
        else:
            verts = [(v[3 * i], v[3 * i + 2], v[3 * i + 1]) for i in range(n)]
        me.from_pydata(verts, [], [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)])
        uvl = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li in poly.loop_indices:
                vi = me.loops[li].vertex_index
                uvl.data[li].uv = (uv[2 * vi], uv[2 * vi + 1])
        me.materials.append(glowmat if (glowmat and p["material"] == "glow") else mat)
        o = bpy.data.objects.new(p["name"], me)
        bpy.context.scene.collection.objects.link(o)
        objs.append(o)
    return objs, d


def load_ref(name, mat):
    d = json.load(open(os.path.join(REF, name + ".json"), encoding="utf-8"))
    v, t = d["v"], d["t"]
    n = len(v) // 3
    me = bpy.data.meshes.new(name)
    me.from_pydata([(v[3 * i], -v[3 * i + 1], v[3 * i + 2]) for i in range(n)], [],
                   [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)])
    uvl = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        for li in poly.loop_indices:
            vi = me.loops[li].vertex_index
            uvl.data[li].uv = (d["uv"][2 * vi], d["uv"][2 * vi + 1])
    me.materials.append(mat)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return [o]


def group(objs, loc, rx=0.0, rz=0.0, ry=0.0):
    root = bpy.data.objects.new("grp", None)
    bpy.context.scene.collection.objects.link(root)
    for o in objs:
        o.parent = root
    root.location = loc
    root.rotation_mode = 'ZYX'
    root.rotation_euler = (math.radians(rx), math.radians(ry), math.radians(rz))
    return root


def glow_material():
    m = bpy.data.materials.get("HTF_Glow")
    if m:
        return m
    m = bpy.data.materials.new("HTF_Glow"); m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = bpy.data.images.load(H.PALETTE_PATH, check_existing=True)
    tex.interpolation = 'Closest'
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
    bsdf.inputs["Emission Strength"].default_value = 2.5
    bsdf.inputs["Roughness"].default_value = 0.4
    return m


def bbox(objs):
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ V(c) for o in objs for c in o.bound_box]
    return (V((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))),
            V((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts))))


def ortho_render(out, objs_all, px_per_m=700, max_px=2400, bg=(0.62, 0.68, 0.72), margin=0.25, elev=0.0):
    sc = bpy.context.scene
    lo, hi = bbox(objs_all)
    W, Hh = hi.x - lo.x, hi.z - lo.z
    mx = margin * min(max(W, Hh) * 0.25, W * 0.25)
    mz = margin * min(max(W, Hh) * 0.25, Hh * 0.5)
    lo -= V((mx, 0, mz)); hi += V((mx, 0, mz))
    W, Hh = hi.x - lo.x, hi.z - lo.z
    cd = bpy.data.cameras.new("cam"); cd.type = 'ORTHO'
    cam = bpy.data.objects.new("cam", cd); sc.collection.objects.link(cam)
    cam.location = ((lo.x + hi.x) / 2, -40, (lo.z + hi.z) / 2)
    cam.rotation_euler = (math.radians(90), 0, 0)
    cd.ortho_scale = max(W, Hh)
    cd.clip_end = 200
    sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_shadows = False; sh.show_cavity = True
    sh.cavity_type = 'WORLD'; sh.background_type = 'VIEWPORT'; sh.background_color = bg
    sc.display.render_aa = '8'
    sc.world = sc.world or bpy.data.worlds.new("w")
    sc.world.use_nodes = False
    sc.world.color = bg
    scale = min(px_per_m, max_px / max(W, Hh))
    sc.render.resolution_x, sc.render.resolution_y = int(W * scale), int(Hh * scale)
    sc.render.resolution_percentage = 100
    sc.view_settings.view_transform = 'Standard'
    sc.render.film_transparent = False
    os.makedirs(os.path.dirname(out), exist_ok=True)
    sc.render.filepath = out
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)
    print(f"[temperos] previa: {out}")
    return out


VIEWS = [(0, 0), (18, -35), (18, 145), (90, 0)]       # (inclinacao, giro): frente, 3/4, 3/4 de tras, de cima


def sheet(name, ref=None, ref_rz=180, views=VIEWS, extra=None, px=700, scale_ref_first=True, gap=None):
    """Folha de um modelo, lida do .htfm GRAVADO: [referencia do jogo] + vistas, em tamanho real."""
    H.clear_scene()
    mat = H.palette_material()
    path = os.path.join(MODELS, name + ".htfm")
    objs0, d = load_htfm(path, mat)
    lo, hi = bbox(objs0)
    size = max(hi.x - lo.x, hi.y - lo.y, hi.z - lo.z)
    for o in objs0:
        bpy.data.objects.remove(o, do_unlink=True)
    gap = gap or size * 0.25
    x = 0.0
    every = []
    if ref:
        names = ref if isinstance(ref, (list, tuple)) else [ref]
        robjs = []
        for r in names:
            robjs += load_htfm(os.path.join(MODELS, r[5:] + ".htfm"), mat)[0] if r.startswith("htfm:") else load_ref(r, mat)
        rg = group(robjs, (0, 0, 0), 0, ref_rz)
        rlo, rhi = bbox(robjs)
        rg.location.x -= rlo.x
        rg.location.z -= rlo.z
        x = rhi.x - rlo.x + gap
        every += robjs
    for rx, rz in views:
        objs, _ = load_htfm(path, mat)
        if extra:
            objs += extra(mat)
        g = group(objs, (0, 0, 0), rx, rz)
        lo, hi = bbox(objs)
        g.location.x += x - lo.x
        g.location.z -= lo.z if rx < 60 else (lo.z + hi.z) / 2 - size * 0.5
        x += hi.x - lo.x + gap
        every += objs
    return ortho_render(os.path.join(PREV, name + ".png"), every, px_per_m=px)


def glow_shot(name, rz=-35, rx=16, extra=None, size=(1400, 1000), bg=(0.02, 0.06, 0.10), lens=None, out=None):
    """EEVEE com emissao, fundo escuro: como o brilho le no fundo do mar / na nevoa / a noite."""
    H.clear_scene()
    mat = H.palette_material()
    gm = glow_material()
    objs, d = load_htfm(os.path.join(MODELS, name + ".htfm"), mat, gm)
    if extra:
        objs += extra(mat, gm)
    group(objs, (0, 0, 0), rx, rz)
    lo, hi = bbox(objs)
    sc = bpy.context.scene
    try:
        sc.render.engine = 'BLENDER_EEVEE_NEXT'
    except TypeError:
        sc.render.engine = 'BLENDER_EEVEE'
    sc.eevee.taa_render_samples = 48
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.resolution_percentage = 100
    sc.view_settings.view_transform = 'Standard'
    w = sc.world or bpy.data.worlds.new("w"); sc.world = w
    w.use_nodes = True
    bgn = w.node_tree.nodes.get("Background")
    bgn.inputs[0].default_value = (*bg, 1.0); bgn.inputs[1].default_value = 1.0
    sun = bpy.data.lights.new("sun", 'SUN'); sun.energy = 0.6; sun.color = (0.6, 0.75, 1.0)
    so = bpy.data.objects.new("sun", sun); sc.collection.objects.link(so)
    so.rotation_euler = (math.radians(40), math.radians(-20), math.radians(30))
    c = (lo + hi) / 2
    W, Hh = hi.x - lo.x, hi.z - lo.z
    cd = bpy.data.cameras.new("cam"); cd.type = 'ORTHO'
    cam = bpy.data.objects.new("cam", cd); sc.collection.objects.link(cam)
    cam.location = (c.x, -40, c.z)
    cam.rotation_euler = (math.radians(90), 0, 0)
    cd.ortho_scale = max(W, Hh * size[0] / size[1]) * 1.12
    cd.clip_end = 200
    sc.camera = cam
    out = out or os.path.join(PREV, name + "_brilho.png")
    sc.render.filepath = out
    bpy.ops.render.render(write_still=True)
    print(f"[temperos] previa: {out}")
    return out


def pimenteira_extra(mat, glowmat=None):
    """So para a previa: as 3 pimentas nos marcadores e um toco do mastro (nao exportados)."""
    d = json.load(open(os.path.join(MODELS, "prop_pimenteira.htfm"), encoding="utf-8"))
    out = []
    for i in (1, 2, 3):
        m = d["markers"][f"pimenta_{i}"]
        objs, _ = load_htfm(os.path.join(MODELS, "prop_pimenta.htfm"), mat, glowmat)
        px, pz, py = m["pos"]
        for o in objs:
            o.data.transform(Matrix.Translation((px, py, pz)) @ Matrix.Rotation(math.radians(-m["rotY"]), 4, 'Z'))
        out += objs
    g = lathe([(-0.9, MAST_R * 1.02, "#794d28"), (-0.45, MAST_R * 1.01, "#875e51"), (-0.002, MAST_R, "#794d28")], 8, cap=True)
    g.rot('X', 90)
    me = bpy.data.meshes.new("mastro")
    me.from_pydata([tuple(p) for p in g.v], [], [tuple(f) for f in g.f])
    o = bpy.data.objects.new("mastro", me)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(mat)
    uvl = me.uv_layers.new(name="UVMap")
    u, v = H.uv_for("#794d28")
    for l in me.loops:
        uvl.data[l.index].uv = (u, v)
    out.append(o)
    return out


def sheet_all():
    """Folha geral: (a) os props em tamanho real ao lado do boneco do jogo e do pinguim; (b) os itens de mao, a pimenta
    e a picareta em tamanho real ao lado de um peixe-palhaco e do tridente. As duas tiras viram uma imagem so (PIL)."""
    mat = H.palette_material()
    outs = []
    rows = [
        ("a", [("ref", ["Character", "CharacterHead"], 180, 0), ("m", "prop_coral_brilhante", -30, 12),
               ("m", "critter_pinguim", 200, 0), ("m", "prop_monte_neve", -30, 12),
               ("p", "prop_pimenteira", -30, 8)], 0.35),
        ("b", [("ref", ["Clownfish"], 0, 0), ("m", "item_sal_coral", -30, 15), ("m", "item_cristal_glacial", -30, 15),
               ("m", "item_pimenta", -30, 15), ("m", "prop_pimenta", -30, 8), ("m", "weapon_picareta", 70, 0),
               ("m", "weapon_tridente", 70, 0)], 0.10),
    ]
    for tag, items, gap in rows:
        H.clear_scene()
        mat = H.palette_material()
        x, every = 0.0, []
        for kind, src, rz, rx in items:
            if kind == "ref":
                objs = []
                for r in src:
                    objs += load_ref(r, mat)
            else:
                objs, _ = load_htfm(os.path.join(MODELS, src + ".htfm"), mat)
                if kind == "p":
                    objs += pimenteira_extra(mat)
            g = group(objs, (0, 0, 0), rx, rz)
            lo, hi = bbox(objs)
            g.location.x += x - lo.x
            g.location.z -= lo.z
            x += hi.x - lo.x + gap
            every += objs
        outs.append(ortho_render(os.path.join(PREV, f"_todos_{tag}.png"), every, px_per_m=(520 if tag == "a" else 2200), max_px=3000))
    py = os.environ.get("HTF_SHEET_PY")
    out = os.path.join(PREV, "temperos_todos.png")
    if py:
        code = (
            "import sys\nfrom PIL import Image, ImageDraw, ImageFont\n"
            "a, b, out = sys.argv[1:4]\nA, B = Image.open(a), Image.open(b)\n"
            "W = max(A.width, B.width)\n"
            "import subprocess\n"
            "def f(sz):\n    for name in ('DejaVu Sans:bold', 'sans'):\n        try:\n            p = subprocess.run(['fc-match', '-f', '%{file}', name], capture_output=True, text=True).stdout\n"
            "            return ImageFont.truetype(p, sz)\n        except Exception:\n            pass\n    return ImageFont.load_default()\n"
            "H_ = 70 + A.height * W // A.width + 60 + B.height * W // B.width\n"
            "im = Image.new('RGB', (W, H_), (158, 173, 184))\nd = ImageDraw.Draw(im)\n"
            "d.text((20, 18), 'Temperos 1.2.4: coletas em tamanho real (boneco do jogo, pinguim): coral, monte de neve, pimenteira no mastro', fill=(20, 26, 30), font=f(30))\n"
            "A2 = A.resize((W, A.height * W // A.width)); im.paste(A2, (0, 70))\ny = 70 + A2.height\n"
            "d.text((20, y + 14), 'Itens de m\u00e3o e picareta em tamanho real (peixe-palha\u00e7o do jogo, tridente do mod): sal, cristal glacial, pimenta, pimenta do p\u00e9, picareta', fill=(20, 26, 30), font=f(30))\n"
            "B2 = B.resize((W, B.height * W // B.width)); im.paste(B2, (0, y + 60))\nim.save(out)\n")
        import subprocess
        subprocess.run([py, "-c", code, outs[0], outs[1], out], check=True)
        for o in outs:
            os.remove(o)
        print(f"[temperos] folha geral: {out}")
    return out


# ================================================================== main
BUILDERS = {"coral": build_coral_checked, "monte": build_monte, "pimenta": build_pimenta,
            "item_pimenta": lambda: build_pimenta(item=True), "pimenteira": lambda: build_pimenteira_checked(),
            "sal": build_item_sal, "glacial": build_item_glacial}
ORDER = ["coral", "monte", "pimenta", "item_pimenta", "pimenteira", "sal", "glacial"]


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ids = [a for a in args if a in BUILDERS] or ORDER
    bad = []
    for i in ids:
        M = BUILDERS[i]()
        path = M.export()
        pairs = coplanar_pairs(path)
        print(f"[temperos] {M.name}: coplanar (2,5 mm) = {len(pairs)} pares")
        for a, b in pairs[:12]:
            print(f"    par em ({a.x:+.3f}, {a.y:+.3f}, {a.z:+.3f}) x ({b.x:+.3f}, {b.y:+.3f}, {b.z:+.3f})")
        if pairs:
            bad.append(M.name)
        if "--norender" not in args:
            PREVIEW[i]()
    if set(ids) == set(ORDER) and "--norender" not in args:
        sheet_all()
    assert not bad, f"pares coplanares em {bad}"


PREVIEW = {
    "coral": lambda: (sheet("prop_coral_brilhante", ref=["Character", "CharacterHead"]), glow_shot("prop_coral_brilhante")),
    "pimenta": lambda: (sheet("prop_pimenta", ref=["Clownfish"], ref_rz=0, px=2600), glow_shot("prop_pimenta", bg=(0.06, 0.12, 0.09))),
    "item_pimenta": lambda: sheet("item_pimenta", ref=["Clownfish"], ref_rz=0, px=2600),
    "pimenteira": lambda: (sheet("prop_pimenteira", ref=["Character", "CharacterHead"], extra=pimenteira_extra),
                           glow_shot("prop_pimenteira", extra=pimenteira_extra, bg=(0.10, 0.20, 0.13))),
    "sal": lambda: (sheet("item_sal_coral", ref=["Clownfish"], ref_rz=0, px=2600), glow_shot("item_sal_coral")),
    "glacial": lambda: (sheet("item_cristal_glacial", ref=["Clownfish"], ref_rz=0, px=2600), glow_shot("item_cristal_glacial", bg=(0.05, 0.07, 0.12))),
    "monte": lambda: (sheet("prop_monte_neve", ref=["htfm:critter_pinguim"], ref_rz=200), glow_shot("prop_monte_neve", bg=(0.05, 0.07, 0.12))),
}

if __name__ == "__main__":
    main()
