"""Truta-de-cristal (Geleira, rara). Base: Pike do jogo (se debate, 2 ossos). Uma truta talhada em gelo.
Drip: lustre de cristal (corrente de teto, haste dourada, bracos com velas acesas e pingentes de cristal).

Uso (da raiz do repo):
  blender --background --factory-startup --python-exit-code 1 --python blender/peixes/truta_cristal.py
Saidas: assets/models/fish_truta_cristal.htfm e fish_truta_cristal_drip.htfm, com as partes
  truta_cristal[_drip]        default: olhos, risco da boca, faixa de geada na borda das nadadeiras (+ metal do lustre)
  truta_cristal[_drip]_glass  glass:   casca facetada, mandibula, nadadeiras (+ pingentes do lustre)
  truta_cristal[_drip]_glow   glow:    espinha de luz, coracao e as pintas-inclusao (+ chamas das velas)
build/previews/peixes/truta_cristal.png (folha do kit, tudo opaco: a casca esconde o nucleo),
truta_cristal_vidro.png (EEVEE, casca translucida e glow aceso: o que se ve no jogo) e truta_cristal_dentro.png
(sem o vidro, so o que e opaco ou aceso).

Referencial: X = comprimento, cabeca em -X, Z para cima, Y largura. Mesmo trecho em X do Pike (-0.628..0.689):
Bone.001 (cauda) nasce em x ~ 0.014; o corpo da truta vai ate a base da cauda em ~0.47 como o pedunculo do lucio.

Referencia de verdade (truta: Salmo trutta / truta-arco-iris) — o que faz ler "truta" e nao "lucio":
  1. Cabeca curta e rombuda; boca terminal que vai ate atras do olho; olho alto e grande.
  2. Dorsal no MEIO do corpo (no lucio ela fica la atras), pelvica embaixo dela, adiposa entre a dorsal e a cauda.
  3. Corpo mais alto no meio, pedunculo grosso, cauda larga quase reta.
  4. Pintas na metade de cima do corpo, na dorsal e na cauda (aqui: inclusoes de luz em losango sob a casca).
E o que faz ler "cristal": casca de poucas facetas triangulares (aneis alternados girados meio passo, como gema
lapidada), nadadeiras de vidro vincado com geada branca na borda, um nucleo de luz (espinha + coracao) por dentro.
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import kit_geleira as K
import bpy, bmesh, json, math
from mathutils import Vector, Matrix

FID, BASE = "truta_cristal", "Pike"

GELO_TOPO, GELO_A, GELO_B, GELO_BAIXO = "#c1e8eb", "#a1e5ff", "#a1cfff", "#74b9c1"
GEADA, BOCA, IRIS = "#eeeeee", "#1c4954", "#1c3f54"
LUZ, LUZ_FORTE = "#a1f7ff", "#c0eaea"
# drip
OURO, OURO_ESC, VELA, CHAMA = "#f0bb50", "#cd8748", "#ffefca", "#fff7a1"

def lerp(a, b, t):
    return a + (b - a) * t

# ---------------------------------------------------------------- helpers proprios
def fan(name, roots, tips, normal, thick, color, pleat=0.003, notch=0.96, geada=0.0):
    """Nadadeira em leque de vidro vincado (raio/membrana alternados). geada>0: a faixa de fora (essa fracao do
    comprimento dos raios) sai como peca propria, branca e opaca: a borda congelada da nadadeira, que desenha o
    contorno mesmo com o vidro quase invisivel. Devolve (vidro, geada ou None)."""
    nrm = Vector(normal).normalized()
    cols = []
    for j in range(len(tips)):
        cols.append((Vector(roots[j]), Vector(tips[j]), 1))
        if j + 1 < len(tips):
            r = (Vector(roots[j]) + Vector(roots[j + 1])) / 2
            t = (Vector(tips[j]) + Vector(tips[j + 1])) / 2
            cols.append((r, r + (t - r) * notch, -1))
    us = [0.0, 1.0 - geada, 1.0] if geada else [0.0, 1.0]
    bms = [bmesh.new() for _ in range(len(us) - 1)]
    def vs(bm, k):
        top, bot = [], []
        for r, t, kind in cols:
            u = us[k]
            p = r.lerp(t, u) + nrm * pleat * kind * u
            h = thick * 0.5 * (1 - u) + 0.0008
            top.append(bm.verts.new(p + nrm * h)); bot.append(bm.verts.new(p - nrm * h))
        return top, bot
    for k, bm in enumerate(bms):
        (t0, b0), (t1, b1) = vs(bm, k), vs(bm, k + 1)
        last = k == len(bms) - 1
        for c in range(len(cols) - 1):
            bm.faces.new((t0[c], t0[c + 1], t1[c + 1], t1[c]))
            bm.faces.new((b1[c], b1[c + 1], b0[c + 1], b0[c]))
            if last:
                bm.faces.new((t1[c], t1[c + 1], b1[c + 1], b1[c]))
        for c in (0, len(cols) - 1):
            bm.faces.new((t0[c], t1[c], b1[c], b0[c]))
    vidro = P._finish(name, bms[0], color)
    return vidro, (P._finish(name + "_geada", bms[1], GEADA) if geada else None)

def losango(name, c, ax, ay, a, b, color, lift=0.0, n=None, simples=False):
    """Losango centrado em c, eixos ax/ay, semi-eixos a/b, virado para n. simples: so a face da frente."""
    c, ax, ay = Vector(c), Vector(ax).normalized(), Vector(ay).normalized()
    nn = Vector(n).normalized() if n is not None else ax.cross(ay).normalized()
    bm = bmesh.new()
    pts = [c + ax * a, c + ay * b, c - ax * a, c - ay * b]
    f = bm.faces.new([bm.verts.new(p + nn * lift) for p in pts])
    if f.normal.dot(nn) < 0:
        f.normal_flip()
    if not simples:
        bk = bm.faces.new([bm.verts.new(p + nn * (lift - 0.0012)) for p in pts])
        if bk.normal.dot(nn) > 0:
            bk.normal_flip()
    bm.normal_update()
    o = P.H.new_obj(name, P.H.mesh_from_bm(name, bm), "default", "none")   # sem recalc: a frente e escolhida
    P.H.set_color(o, color)
    return o

def gelo(c, n, f):
    """Tom de gelo por orientacao da faceta (de cima mais claro, de baixo mais fundo) e alternado por indice:
    o brilho de gema lapidada."""
    if n.z > 0.55:
        return GELO_TOPO
    if n.z < -0.45:
        return GELO_BAIXO
    return GELO_A if f.index % 2 == 0 else GELO_B

def facet_ring(x, top, bot, w, zw, rot):
    """Anel de 8 vertices (gema): crista em 0, quilha em 180; rot=1 gira meio passo."""
    out = []
    for i in range(8):
        a = math.radians(45 * i + 22.5 * rot)
        s, c = math.sin(a), math.cos(a)
        out.append((x, w * s, zw + c * ((top - zw) if c >= 0 else (zw - bot))))
    return out

def crystal(name, secs, color, tip0=None, tip1=None):
    """Casca lapidada: aneis de 8 alternadamente girados meio passo, ligados por triangulos (antiprisma).
    tip0/tip1: pontas (apice) na frente/atras; sem ponta a extremidade fecha com um octogono."""
    bm = bmesh.new()
    rings = [[bm.verts.new(p) for p in facet_ring(*s, rot=k % 2)] for k, s in enumerate(secs)]
    for k in range(len(rings) - 1):
        A, B = rings[k], rings[k + 1]
        for i in range(8):
            j = (i + 1) % 8
            if k % 2 == 0:                               # B girado: B[i] fica entre A[i] e A[i+1]
                bm.faces.new((A[i], A[j], B[i]))
                bm.faces.new((B[i], A[j], B[j]))
            else:                                        # A girado: A[i] fica entre B[i] e B[i+1]
                bm.faces.new((B[i], B[j], A[i]))
                bm.faces.new((A[i], B[j], A[j]))
    for ring, tip in ((rings[0], tip0), (rings[-1], tip1)):
        if tip is None:
            bm.faces.new(ring)
        else:
            t = bm.verts.new(tip)
            for i in range(8):
                bm.faces.new((ring[i], ring[(i + 1) % 8], t))
    return P._finish(name, bm, color)

def hit(obj, origin, direction):
    ok, p, n, _ = obj.ray_cast(Vector(origin), Vector(direction).normalized())
    assert ok, f"raio nao achou {obj.name} em {origin}"
    return p, n

def gem(name, a, b, r, color, sides=4):
    """Cristal alongado (bipiramide) de a ate b."""
    a, b = Vector(a), Vector(b)
    d = (b - a); L = d.length; d.normalize()
    up = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((0, 1, 0))
    u = d.cross(up).normalized(); v = u.cross(d).normalized()
    bm = bmesh.new()
    m = a + d * L * 0.5
    ring = [bm.verts.new(m + (u * math.cos(t) + v * math.sin(t)) * r)
            for t in [2 * math.pi * i / sides + math.pi / sides for i in range(sides)]]
    ta, tb = bm.verts.new(a), bm.verts.new(b)
    for i in range(sides):
        j = (i + 1) % sides
        bm.faces.new((ring[i], ring[j], tb)); bm.faces.new((ring[j], ring[i], ta))
    return P._finish(name, bm, color)

# ---------------------------------------------------------------- corpo
# x, topo, base, meia largura, z da largura maxima. Focinho rombudo, nuca subindo, o mais alto no meio (sob a
# dorsal), pedunculo grosso em 0.40..0.47 (onde o lucio tambem afina). Aneis nas quebras: olho, operculo,
# peitoral, dorsal, anal, pedunculo.
SECOES = [
    (-0.604, 0.034, -0.034, 0.032, -0.004),   # focinho rombudo (a ponta da casca e curta)
    (-0.540, 0.070, -0.074, 0.054, -0.004),   # olho
    (-0.452, 0.104, -0.100, 0.070, -0.004),   # operculo
    (-0.330, 0.128, -0.116, 0.078, -0.004),   # nuca / peitoral
    (-0.170, 0.142, -0.124, 0.080, -0.004),
    (-0.020, 0.140, -0.122, 0.078, -0.004),   # dorsal (o mais alto)
    ( 0.140, 0.116, -0.108, 0.068, -0.004),
    ( 0.290, 0.084, -0.080, 0.052, -0.002),   # adiposa / anal
    ( 0.410, 0.058, -0.056, 0.036, 0.000),    # pedunculo grosso
    ( 0.475, 0.056, -0.054, 0.028, 0.000),    # base da cauda
]

def secao(x):
    for a, b in zip(SECOES, SECOES[1:]):
        if a[0] <= x <= b[0]:
            t = (x - a[0]) / (b[0] - a[0])
            return [lerp(u, v, t) for u, v in zip(a, b)]
    raise ValueError(x)

def build_casca():
    return crystal("casca", SECOES, gelo, tip0=(-0.630, 0, -0.004))

def build_mandibula():
    """Mandibula de cristal por baixo do focinho, com o gancho leve da truta macho."""
    secs = [(-0.614, -0.026, -0.044, 0.012, -0.034), (-0.566, -0.040, -0.072, 0.034, -0.056),
            (-0.500, -0.056, -0.090, 0.046, -0.072)]
    return crystal("mandibula", secs, lambda c, n, f: GELO_BAIXO if n.z < 0 else GELO_A,
                   tip0=(-0.626, -0.034, 0.0))                  # um tico atras do focinho

def build_boca(casca):
    """Risco escuro da boca, do focinho ate o canto atras do olho (a boca da truta e comprida)."""
    out = []
    for s in (-1, 1):
        pts = [Vector((-0.621, 0, -0.024))]
        for x, z in ((-0.565, -0.036), (-0.490, -0.050)):
            p, n = hit(casca, (x, s * 0.5, z), (0, -s, 0))
            pts.append(p + n * 0.001)
        out.append(P.tube("boca", pts, [0.0040, 0.0050, 0.0035], 3, BOCA))
    return out

def build_nadadeiras():
    vidro, borda = [], []
    def add(pair):
        o, g = pair
        vidro.append(o)
        if g:
            borda.append(g)
    # dorsal no meio do corpo, alta na frente
    roots, tips = [], []
    for j in range(5):
        t = j / 4
        x = lerp(-0.130, 0.040, t)
        roots.append((x, 0, secao(x)[1] - 0.012))
        ln = lerp(0.135, 0.060, t ** 0.8)
        tips.append((x + ln * 0.42, 0, secao(x)[1] - 0.012 + ln * 0.90))
    add(fan("dorsal", roots, tips, (0, 1, 0), 0.012, GELO_A, geada=0.16))
    # adiposa
    s0, s1 = secao(0.250), secao(0.300)
    vidro.append(P.fin("adiposa", [(0.248, s0[1] - 0.008), (0.262, s0[1] + 0.022), (0.292, s1[1] + 0.034),
                                   (0.312, s1[1] + 0.020), (0.306, s1[1] - 0.008)], 0.010, GELO_A))
    # caudal larga, quase reta (leve recorte no meio)
    roots, tips = [], []
    for j in range(5):
        t = j / 4
        roots.append((0.462, 0, lerp(-0.044, 0.044, t)))
        u = abs(t - 0.5) * 2
        tips.append((0.640 + 0.050 * u, 0, lerp(-0.165, 0.165, t)))
    add(fan("caudal", roots, tips, (0, 1, 0), 0.014, GELO_A, notch=0.94, geada=0.12))
    # anal
    roots, tips = [], []
    for j in range(3):
        t = j / 2
        x = lerp(0.220, 0.300, t)
        roots.append((x, 0, secao(x)[2] + 0.010))
        ln = lerp(0.095, 0.050, t)
        tips.append((x + ln * 0.45, 0, secao(x)[2] + 0.010 - ln * 0.89))
    add(fan("anal", roots, tips, (0, 1, 0), 0.010, GELO_B, geada=0.18))
    # peitorais e pelvicas (pares)
    for s in (-1, 1):
        roots, tips = [], []
        for j in range(3):
            t = j / 2
            x = lerp(-0.420, -0.385, t)
            roots.append((x, s * secao(x)[3] * 0.75, -0.075 - 0.004 * t))
            ln = lerp(0.120, 0.085, t)
            a = math.radians(lerp(35, 62, t))
            tips.append((x + ln * math.sin(a), s * (secao(x)[3] * 0.75 + ln * 0.45), -0.075 - ln * math.cos(a) * 0.70))
        add(fan("peitoral", roots, tips, (0, s, -0.5), 0.010, GELO_B, geada=0.16))
        roots, tips = [], []
        for j in range(2):
            x = lerp(-0.060, -0.020, j)
            roots.append((x, s * 0.030, secao(x)[2] + 0.014))
            ln = lerp(0.085, 0.060, j)
            tips.append((x + ln * 0.78, s * (0.030 + ln * 0.30), secao(x)[2] + 0.014 - ln * 0.55))
        add(fan("pelvica", roots, tips, (0, s, 0.5), 0.009, GELO_B))
    return vidro, borda

def build_nucleo(casca, nadadeiras):
    """Luz por dentro (aparece pelo vidro): espinha de cristais enfileirados e um coracao de gema no peito, em
    ciano; logo abaixo da casca, as pintas de truta como inclusoes brancas em losango (na metade de cima do corpo,
    na dorsal e na cauda, como as pintas da truta-marrom)."""
    luz = []
    # A espinha corre no terco de cima (como num peixe de verdade), e nao no meio: no meio ela se juntava com a
    # linha lateral e virava um ziper aceso. A linha lateral saiu; ficam espinha, coracao e pintas.
    xs = [-0.430, -0.300, -0.180, -0.060, 0.060, 0.180, 0.300, 0.420]
    for k, (a, b) in enumerate(zip(xs, xs[1:])):
        sx = secao((a + b) / 2)
        z = sx[4] + (sx[1] - sx[4]) * 0.30
        luz.append(gem("vertebra", (a + 0.010, 0, z), (b - 0.010, 0, z), 0.019 if k < 5 else 0.014, LUZ))
    luz.append(gem("coracao", (-0.392, 0, -0.040), (-0.332, 0, -0.026), 0.022, LUZ, sides=6))
    # pintas: por lado e por intervalo entre aneis, a faceta de cima do flanco (e, em intervalos alternados, uma
    # mais baixa), com um losango aceso 3 mm por dentro da casca, deitado na faceta.
    me = casca.data
    nx = [sx[0] for sx in SECOES]
    bm = bmesh.new()
    n_pintas = 0
    for s in (-1, 1):
        for k in range(2, 8):
            tris = [pl for pl in me.polygons if len(pl.vertices) == 3 and nx[k] < pl.center.x < nx[k + 1]
                    and pl.center.y * s > 0.01 and -0.15 < pl.normal.z < 0.80]
            tris.sort(key=lambda pl: -pl.center.z)
            pick = [tris[0]] + ([tris[2]] if (k + (s > 0)) % 2 == 0 and len(tris) > 2 else [])
            for pl in pick:
                n = pl.normal.normalized()
                ax = (Vector((1, 0, 0)) - n * n.x).normalized()
                ay = n.cross(ax).normalized()
                c = pl.center - n * 0.003 + ax * 0.012 * ((k * 7 + (s > 0) * 3) % 3 - 1)
                q = [bm.verts.new(c + ax * 0.017), bm.verts.new(c + ay * 0.012),
                     bm.verts.new(c - ax * 0.017), bm.verts.new(c - ay * 0.012)]
                f = bm.faces.new(q)
                if f.normal.dot(n) < 0:
                    f.normal_flip()
                n_pintas += 1
    pintas = P.H.new_obj("pintas", P.H.mesh_from_bm("pintas", bm), "default", "none")   # normais ja para fora
    P.H.set_color(pintas, LUZ_FORTE)
    luz.append(pintas)
    # pintas nas nadadeiras (dorsal e cauda), dos dois lados da membrana
    for (x, z, r) in [(-0.080, secao(-0.080)[1] + 0.050, 0.010), (-0.020, secao(-0.020)[1] + 0.034, 0.009),
                      (0.555, 0.070, 0.012), (0.585, -0.020, 0.011), (0.545, -0.085, 0.010)]:
        for sy in (-1, 1):
            luz.append(losango("pinta_nad", (x, sy * 0.0060, z), (1, 0, 0), (0, 0, 1), r * 1.3, r, LUZ_FORTE,
                               n=(0, sy, 0), simples=True))
    print(f"[truta] pintas-inclusao: {n_pintas} no corpo + 5 nas nadadeiras")
    return luz

# ---------------------------------------------------------------- drip: lustre de cristal
CX = -0.230                                       # haste do lustre (ainda no osso da cabeca)

def build_lustre(casca):
    metal, vidro, chama = [], [], []
    p, n = hit(casca, (CX, 0, 1.0), (0, 0, -1))
    z0 = p.z - 0.010
    # haste torneada (balaustre): perfil com bojos
    prof = [(z0, 0.020), (z0 + 0.040, 0.016), (z0 + 0.075, 0.036), (z0 + 0.105, 0.040), (z0 + 0.130, 0.022),
            (z0 + 0.175, 0.012), (z0 + 0.215, 0.026), (z0 + 0.240, 0.012), (z0 + 0.300, 0.010)]
    metal.append(P.tube("haste", [(CX, 0, z) for z, r in prof], [r for z, r in prof], 6,
                        lambda c, nn, f: OURO if nn.z > -0.3 else OURO_ESC))
    # corrente ate o forro: elos alternando o plano, e a canopla do teto
    zc = z0 + 0.300
    for k in range(3):
        zz = zc + 0.030 + 0.050 * k
        pts = [(CX + 0.016 * math.sin(t), 0, zz + 0.026 * math.cos(t)) for t in [2 * math.pi * i / 4 for i in range(5)]]
        if k % 2:
            pts = [(CX, x - CX, z) for x, y, z in pts]
        metal.append(P.tube("elo", pts, [0.0045] * 5, 4, OURO_ESC))      # elo losango, plano alternado
    zt = zc + 0.180
    metal.append(P.tube("canopla", [(CX, 0, zt - 0.004), (CX, 0, zt + 0.020), (CX, 0, zt + 0.026)],
                        [0.016, 0.050, 0.050], 8, OURO))
    # bracos em S com prato de vela, vela, chama acesa e pingente de cristal pendurado
    zb = z0 + 0.105
    for k in range(4):
        a = math.radians(45 + 90 * k)
        d = Vector((math.cos(a) * 1.15, math.sin(a), 0))
        base = Vector((CX, 0, zb))
        pts = [base + d * 0.030, base + d * 0.090 + Vector((0, 0, -0.030)), base + d * 0.150 + Vector((0, 0, -0.008)),
               base + d * 0.180 + Vector((0, 0, 0.045))]
        metal.append(P.tube("braco", pts, [0.009, 0.008, 0.008, 0.008], 4, OURO))
        cup = pts[-1]
        metal.append(P.tube("prato", [cup + Vector((0, 0, -0.008)), cup + Vector((0, 0, 0.004)),
                                      cup + Vector((0, 0, 0.012))], [0.012, 0.034, 0.030], 6, OURO_ESC))
        metal.append(P.tube("vela", [cup + Vector((0, 0, 0.010)), cup + Vector((0, 0, 0.070))],
                            [0.012, 0.012], 5, VELA))
        chama.append(gem("chama", cup + Vector((0, 0, 0.072)), cup + Vector((0, 0, 0.110)), 0.010, CHAMA))
        vidro.append(gem("pingente", cup + Vector((0, 0, -0.010)), cup + Vector((0, 0, -0.088)), 0.020, GELO_TOPO,
                         sides=6))
        # gota menor pendurada na curva de baixo do braco (o lustre de cristal pinga cristal por todo lado)
        low = pts[1]
        vidro.append(gem("pingente", low + Vector((0, 0, -0.008)), low + Vector((0, 0, -0.060)), 0.014, GELO_TOPO,
                         sides=6))
    # (sem o pingente grande do centro: o pingente do lustre e o proprio peixe)
    return metal, vidro, chama

# ---------------------------------------------------------------- cena
def build(drip):
    P.clear()
    casca = build_casca()
    vidro_nad, geada = build_nadadeiras()
    glass = [casca, build_mandibula(), *vidro_nad]
    default = [*P.eye(casca, x=-0.512, z=0.040, r=0.021, iris=IRIS, look=(0.2, 0.1)), *build_boca(casca), *geada]
    glow = build_nucleo(casca, vidro_nad)
    if drip:
        metal, vidro, chama = build_lustre(casca)
        default += metal; glass += vidro; glow += chama
    conta = {}
    for o in default + glass + glow:
        k = o.name.split(".")[0]
        conta[k] = conta.get(k, 0) + sum(len(pl.vertices) - 2 for pl in o.data.polygons)
    print("[truta] tris por peca:", conta)
    return P.export(FID + ("_drip" if drip else ""), default, base=BASE, glow=glow, glass=glass)

def folha_dentro():
    """Mesma folha do kit, mas sem a casca de vidro: o que brilha por dentro (le de uma pasta temporaria)."""
    import tempfile
    tmp = tempfile.mkdtemp(prefix="truta_dentro_")
    for fn in ("fish_truta_cristal.htfm", "fish_truta_cristal_drip.htfm"):
        d = json.load(open(os.path.join(P.MODELS, fn), encoding="utf-8"))
        d["parts"] = [p for p in d["parts"] if p["material"] != "glass"]
        json.dump(d, open(os.path.join(tmp, fn), "w", encoding="utf-8"))
    models = P.MODELS
    P.MODELS = tmp
    try:
        P.sheet([FID], out=os.path.join(P.PREVIEWS, "truta_cristal_dentro.png"))
    finally:
        P.MODELS = models

build(False)
build(True)
for fn in ("fish_truta_cristal.htfm", "fish_truta_cristal_drip.htfm"):
    d = json.load(open(os.path.join(P.MODELS, fn), encoding="utf-8"))
    print("[truta]", fn, {p["name"]: len(p["t"]) // 3 for p in d["parts"]}, d["bounds"])
P.sheet([FID])
K.folha_vidro(FID)
folha_dentro()
