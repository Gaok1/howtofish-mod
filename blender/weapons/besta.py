"""Besta Baleeira (Whaler's Crossbow) - arma nova do Arquipelago Perdido, clone do ARCO do jogo (item "Bow", id 86).
Modelo skinado nos ossos do Arco + virote (peixe-espada congelado) + projetil proj_besta.htfm.

Uso (Blender headless, na raiz do repo):
  blender --background --factory-startup --python-exit-code 1 --python blender/weapons/besta.py -- [models] [anims] [render] [props] [gif] [clip=<Nome>]
Sem passos: faz tudo. "models" exporta assets/models/weapon_besta.htfm (+ previas do modelo), "props" exporta
assets/models/proj_besta.htfm, "anims" grava assets/anims/besta.anim.json (blender/weapons/besta_anims.py),
"render" monta as tiras build/previews/anim_besta_<clipe>.png, "gif" o ciclo carga -> tiro -> recarga.
Tiras/GIF usam o python de HTF_SHEET_PY (numpy + pillow).

Referencial de projeto (igual as outras armas v2): metros, +Y = frente (virote), +Z = cima, +X = direita,
origem = punho da mao direita. Matriz projeto -> malha do Arco: M_BOW (igual a da escopeta: (x,y,z) -> (-y, x, z)).

Ossos do Arco usados (nomes do jogo; o C# mapeia pelos nomes do renderer "Bow"):
  Bow       corpo inteiro (coronha, trilho, arco/prod, estribo, cintas, penas-trofeu, carcaca do sarilho, gatilho, noz)
  Arrow     VIROTE = peixe-espada congelado (parte separada weapon_besta_virote; some no tiro)
  String    centro da corda (serving + gancho) - translada para tras na carga; as metades da corda, a corda do
            sarilho e as pontas dos bracos do arco sao vertices com peso MISTURADO Bow/String (esticam/flexionam)
  BowUpper  SARILHO (tambor + manivela), gira em torno do eixo X do projeto em AXLE
  BowLower  PENDURICALHO: peixinho congelado numa cordinha sob o fuste (balanca)
"""
import bpy, bmesh, json, math, os, sys, random, subprocess
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(ROOT, "blender"))
import htflib as H
import weapons_v2 as WV
from weapons_v2 import Geo, lathe, sweep, slab, box, gem, ball, disc, loft, shard, wrap
from weapons_v2 import BRASS, GOLD, BRONZE, DBRONZE, IRON, STEEL, LSTEEL, DARK, INK, WOOD, WOOD_L, WALNUT, DWALNUT, ROPE1, ROPE2, ICE, ICE2, ICE3, FROST, GLOW_C, GLOW_B

OUT_MODELS = os.path.join(ROOT, "assets", "models")
PREV = os.path.join(ROOT, "build", "previews")
TMP = os.path.join(PREV, "av2")
VENV_PY = os.environ.get("HTF_SHEET_PY", "python3")

# projeto -> malha do Arco (coords Blender da malha): x -> +Y, y -> -X, z -> +Z  (det +1)
M_BOW = Matrix(((0, -1, 0, 0), (1, 0, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)))
BOW_B = ["Bow", "Arrow", "String", "BowUpper", "BowLower"]

IVORY, IVORY2, IVORY3 = '#efe6cf', '#d9ceb2', '#c4b49c'
FEATHER, FEATHER2, BAR, BAR2 = '#f6f6f2', '#dcdcd6', '#4a4a52', '#2e2e36'
NAVY, BLUE, SILVER, BELLY = '#1f4468', '#2f6a9c', '#a4c0d4', '#e4f0f6'
FISH_GREY = '#7f93a8'

# ------------------------------------------------------------------ medidas compartilhadas com besta_anims.py
ZR = 0.072          # topo do trilho
ZB = 0.100          # eixo do virote
ZS = 0.082          # altura da corda / do arco
DECAL = 0.0025      # z-fighting: folga minima entre faces paralelas viradas para o mesmo lado (placas, tampas, pontas).
                    # Abaixo de ~2 mm o buffer de profundidade do jogo nao separa as duas e elas piscam com a camera
                    # (conferido por build/besta-audit/coplanar.py)
K = {
    "ZB": ZB, "ZR": ZR, "ZS": ZS,
    "string_rest": (0.0, 0.250, ZS),      # centro da corda em repouso (desarmada)
    "stroke": 0.280,                      # curso da corda ate a noz (armada: y = -0.030)
    "prod_y": 0.400, "tip": (0.310, 0.335, ZS),
    "axle": (0.0, -0.172, 0.070),         # eixo do sarilho (gira em X)
    "drum_r": 0.020, "crank_r": 0.056,
    "knob": (-0.070, -0.228, 0.070),      # centro do punho da manivela no angulo 0 (braco apontando para tras)
    "knob_len": 0.040,
    "pendant": (-0.027, 0.305, 0.022),    # pivo do penduricalho (lado esquerdo do fuste)
    "grip": (0.0, -0.035, -0.035),        # centro do punho (mao direita)
    "left_hand": (0.0, 0.175, 0.012),     # apoio da mao esquerda sob o fuste
    "trigger": (0.0, 0.045, 0.000),
    "bolt_len": 0.550,                    # nock -> ponta do bico
    "nut": (0.0, -0.045, 0.074),
}


# ------------------------------------------------------------------ casa do virote: osso Arrow do Arco na pose Idle do jogo
_bow_frame = None


def bow_frame():
    """(AH, FP): origem do osso Arrow e do FirePoint do jogo em coordenadas de PROJETO (pose Idle do Arco).
    O virote e modelado ao longo do eixo do osso com a ponta no FirePoint: assim o projetil do jogo nasce no bico."""
    global _bow_frame
    if _bow_frame is None:
        import animlib as A
        rig = A.Rig(os.path.join(ROOT, "blender", "ref", "rigs", "rig_arqbesta.json"))
        ref = json.load(open(os.path.join(ROOT, "blender", "ref", "Bow.json"), encoding="utf-8"))
        B = rig.clip_pose("Idle", 0.0)
        bp = np.array(ref["bindposes"][ref["bones"].index("Bow")], float).reshape(4, 4)
        PH = B.world("Bow") @ bp @ np.diag([1.0, -1.0, 1.0, 1.0]) @ np.array(M_BOW)
        iPH = np.linalg.inv(PH)
        AH = A.pt(iPH, B.world("Arrow")[:3, 3]); FP = A.pt(iPH, B.world("FirePoint")[:3, 3])
        _bow_frame = (AH, FP)
    return _bow_frame


# ------------------------------------------------------------------ helpers de geometria
def gem_fixo(r, col, segs=6, rings=4):
    """weapons_v2.gem com as faces numa ordem FIXA (pelo centro de cada face). No Blender 5.1 o create_uvsphere devolve
    as faces em ordem diferente a cada chamada; como as cores sorteadas das facetas de gelo vao por indice de face, cada
    exportacao recoloria o gelo (crostas, bloco do virote, peixinho) de um jeito. Os vertices nao mudam."""
    g = gem(r, col, segs, rings)
    key = lambda f: tuple(round(sum(g.v[j][k] for j in f) / len(f), 6) for k in range(3))
    order = sorted(range(len(g.f)), key=lambda i: key(g.f[i]))
    g.f = [g.f[i] for i in order]; g.c = [g.c[i] for i in order]
    return g


def vane(L, w, cols, curl=0.0, quill=True, n=5, side=False, qph=0.0, q0=-0.010):
    """Pena de coruja: fita dupla-face ao longo de +Y (base em 0), largura w, faixas de cor cols[k] (k = faixa).
    curl: deslocamento em z da ponta (pena curvada). side=True: a pena sai do eixo para +X (empenagem de virote).
    qph: giro (rad) do canhao triangular em volta do proprio eixo. Penas que saem do mesmo ponto usam qph diferentes:
    com o mesmo giro as faces dos canhoes ficam coplanares e piscam (z-fighting). q0: onde o canhao comeca (atras da
    base); a ponta da frente anda junto (q0 = -0,010 e o canhao original)."""
    rows = []
    for i in range(n + 1):
        t = i / n
        ww = w * math.sin(math.pi * min(1.0, t * 1.15)) ** 0.7 if 0 < i < n else (0.0 if i == n else w * 0.12)
        z = curl * t * t
        rows.append([(0.0 if side else -ww / 2, t * L, z), (ww if side else ww / 2, t * L, z)])
    g = loft(rows, lambda k, j: cols[min(len(cols) - 1, max(0, k))], cap=False)
    if quill:
        g.add(sweep([(0, q0, 0), (0, L * 0.5, curl * 0.25), (0, L * 0.88 + (q0 + 0.010), curl * 0.78)], [0.0022, 0.0015, 0.0007], 3, '#e0dccc', ph=qph))
    return g


OWL = [FEATHER2, FEATHER, BAR, FEATHER, BAR2]       # da base para a ponta (5 faixas): branca com barras escuras


def owl_feather(L=0.10, w=0.032, seed=0, curl=-0.015, side=False, qph=0.0, q0=-0.010):
    rnd = random.Random(seed)
    cols = OWL[:] if rnd.random() > 0.5 else [FEATHER2, BAR, FEATHER, BAR, FEATHER]
    return vane(L, w, cols, curl, side=side, qph=qph, q0=q0)


def fluke(col, s=1.0):
    """Cauda de baleia (silhueta no plano YZ) para embutir na coronha."""
    pts = [(-0.040, -0.030), (-0.057, -0.004), (-0.087, 0.012), (-0.075, -0.004), (-0.0615, -0.012), (-0.083, -0.024),
           (-0.107, -0.022), (-0.093, -0.038), (-0.067, -0.040), (-0.047, -0.038)]
    return slab([(y * s, z * s) for y, z in pts], 0.003, 0.001, col)


def frozen_fish(scale=1.0, seed=3, glow=True):
    """Peixinho congelado (penduricalho): bloco de gelo facetado com um peixe azul dentro + cristal brilhante.
    Devolve (default_geo, glow_geo); eixo do peixe = +Y, centrado na origem."""
    s = scale
    g = Geo()
    body = [(-0.030, 0.000, 0.004, 0.005), (-0.012, 0.001, 0.011, 0.014), (0.012, 0.002, 0.011, 0.013), (0.030, 0.001, 0.004, 0.005)]
    rows = [[(rx * s * math.cos(math.tau * j / 6), y * s, (cz + rz * math.sin(math.tau * j / 6)) * s) for j in range(6)] for y, cz, rx, rz in body]
    g.add(loft(rows, lambda k, j: [BLUE, NAVY, NAVY, BLUE, SILVER, BELLY][j]))
    g.add(slab([(-0.028 * s, 0.004 * s), (-0.044 * s, 0.018 * s), (-0.040 * s, 0.0), (-0.044 * s, -0.018 * s)], 0.004 * s, 0, NAVY))
    g.add(slab([(-0.006 * s, 0.014 * s), (0.000, 0.028 * s), (0.014 * s, 0.016 * s)], 0.004 * s, 0, NAVY))
    ice = gem_fixo(1.0, ICE, 6, 4).sc(0.026 * s, 0.046 * s, 0.028 * s).jit(0.003 * s, seed)
    rnd = random.Random(seed)
    ice.c = [ICE if rnd.random() > 0.4 else (ICE2 if rnd.random() > 0.5 else FROST) for _ in ice.f]
    g.add(ice)
    gl = Geo()
    if glow:
        gl.add(shard(0.016 * s, 0.004 * s, GLOW_C, 4, seed + 1).aim((0.4, 0.3, 1)).mv(0.004 * s, 0.010 * s, 0.020 * s))
    return g, gl


# ------------------------------------------------------------------ VIROTE (peixe-espada congelado com empenagem de coruja)
def bolt_geo(axis=(0.0, 0.0), y_nock=0.0):
    """Virote ao longo de +Y: nock em y_nock, ponta do bico em y_nock + bolt_len; eixo em (x, z) = axis.
    Devolve (default, glow). Orcamento: <= 400 triangulos (e o mesmo modelo do projetil)."""
    L = K["bolt_len"]
    ax, az = axis
    g, gl = Geo(), Geo()
    u = lambda t: y_nock + t                       # posicao ao longo do virote
    # ---- corpo do peixe-espada (cabeca para a frente), 6 lados, gordinho no meio
    secs = [(0.058, 0.000, 0.009, 0.011), (0.105, 0.002, 0.020, 0.026), (0.175, 0.004, 0.026, 0.033), (0.250, 0.004, 0.024, 0.030),
            (0.310, 0.003, 0.016, 0.021), (0.360, 0.001, 0.0090, 0.011)]
    n = 6
    rows = [[(ax + rx * math.cos(math.tau * j / n + math.pi / 6), u(y), az + cz + rz * math.sin(math.tau * j / n + math.pi / 6)) for j in range(n)] for y, cz, rx, rz in secs]
    side = [BLUE, NAVY, BLUE, SILVER, BELLY, SILVER]
    g.add(loft(rows, lambda k, j: side[j]))
    # ---- bico-espada = ponta do virote (4 lados, aco claro) + mandibula curta
    bill = [(0.352, 0.002, 0.0100, 0.012), (0.420, 0.002, 0.0072, 0.0095), (0.490, 0.001, 0.0046, 0.0062), (L, 0.0, 0, 0)]
    rows = [[(ax + rx * math.cos(math.tau * j / 4 + math.pi / 4), u(y), az + cz + rz * math.sin(math.tau * j / 4 + math.pi / 4)) for j in range(4)] for y, cz, rx, rz in bill]
    g.add(loft(rows, lambda k, j: (['#c4d8e4', '#8fb0c8', '#8fb0c8', '#c4d8e4'] if k % 2 == 0 else ['#b4cad8', '#7ea2bc', '#7ea2bc', '#b4cad8'])[j]))
    g.add(sweep([(ax, u(0.349), az - 0.007), (ax, u(0.400), az - 0.005)], [0.0065, 0.0], 3, SILVER))   # comeca em 0,349 (antes 0,350): tampa a 3 mm da tampa do bico
    # ---- olhos de brinquedo (disco claro + pupila)
    for s in (-1, 1):
        g.add(disc(0.0110, 0.005, '#fff4c8', 5).mv(ax + s * 0.0150, u(0.325), az + 0.010))
        g.add(box(0.004, 0.0075, 0.0075, 0, INK).mv(ax + s * 0.0185, u(0.3275), az + 0.011))
    # ---- nadadeiras: dorsal grande saindo do gelo, duas laterais, caudal = leme vertical
    g.add(slab([(0.145, 0.028), (0.172, 0.072), (0.240, 0.104), (0.232, 0.060), (0.262, 0.034), (0.205, 0.030)], 0.008, 0, NAVY).mv(ax, y_nock, az))
    for s in (-1, 1):
        fin = slab([(0, 0), (-0.050, -0.013), (-0.040, 0.004), (-0.008, 0.012)], 0.005, 0, NAVY)
        g.add(fin.rot('Z', s * -30).rot('Y', s * 25).mv(ax + s * 0.019, u(0.295), az - 0.010))
    tail = [(0.054, 0.009), (0.020, 0.040), (-0.004, 0.084), (0.018, 0.000), (-0.004, -0.084), (0.020, -0.040), (0.054, -0.009)]
    g.add(slab(tail, 0.009, 0, NAVY).mv(ax, y_nock, az))
    g.add(lathe([(u(0.012), 0.0125, DWALNUT), (u(0.028), 0.0135, WALNUT), (u(0.060), 0.0100)], 6, cx=ax, cz=az))     # nock de madeira
    # ---- empenagem: 2 penas de coruja-das-neves coladas no rabo (para os lados, um pouco para baixo)
    for s, ang in ((1, -32), (-1, -148)):          # penas para os lados e para CIMA (quem segura ve)
        # os dois canhoes saem do mesmo eixo, girados 116 graus: com o mesmo qph as faces dos prismas de 3 lados ficavam a
        # 4 graus e 0-0,14 mm uma da outra (21 pares piscando). Com 60 graus a mais no segundo nenhuma fica paralela, e o
        # canhao do segundo anda 2,5 mm para a frente (as tampas das pontas ficavam no mesmo plano)
        g.add(owl_feather(0.100, 0.040, seed=10 + s, curl=0.0, side=True, qph=0.0 if s > 0 else math.pi / 3,
                          q0=-0.010 if s > 0 else -0.010 + DECAL).rot('Y', ang).mv(ax, u(0.016), az))
    # ---- bloco de gelo facetado abracando o meio do corpo (opaco, azul-claro) + lascas e cristais brilhantes
    # bloco girado 12 graus no eixo (antes 15): uma faceta de tras ficava paralela a lateral do rabo do peixe, a 1,4-2 mm.
    # Com 12 nenhuma faceta fica a menos de 3,5 mm de uma face paralela do corpo; o contorno muda ~1 mm
    ice = gem_fixo(1.0, ICE, 7, 4).sc(0.044, 0.130, 0.049).rot('Y', 12).jit(0.0045, 7).mv(ax, u(0.205), az + 0.004)
    rnd = random.Random(7)
    ice.c = [ICE if rnd.random() > 0.42 else (ICE2 if rnd.random() > 0.45 else FROST) for _ in ice.f]
    g.add(ice)
    g.add(gem(1.0, ICE2, 4, 2).sc(0.020, 0.036, 0.022).jit(0.003, 8).mv(ax - 0.020, u(0.300), az + 0.004))
    g.add(shard(0.032, 0.0075, ICE, 3, 20, FROST).aim((0.7, 0.2, 0.7)).mv(ax + 0.030, u(0.240), az + 0.030))
    for i, (dx, y, dz, d) in enumerate([(-0.031, 0.228, 0.024, (-0.8, 0.3, 0.6)), (0.006, 0.262, 0.040, (0.1, 0.5, 1))]):
        gl.add(shard(0.026, 0.0062, GLOW_C if i else GLOW_B, 3, 30 + i).aim(d).mv(ax + dx, u(y), az + dz))
    return g, gl



# ------------------------------------------------------------------ gelo: neve nas faces de cima + crostas, pingentes e cristais
def snow(g, col=FROST, nz=0.70, zmin=None, ymin=None, ymax=None, xabs=None):
    """Recolore as faces viradas para cima (neve acumulada). A normal e estimada pela ordem dos vertices e orientada
    para fora (longe do centro da peca)."""
    cen = sum(g.v, Vector()) / max(1, len(g.v))
    for i, f in enumerate(g.f):
        if len(f) < 3:
            continue
        a, b, c = g.v[f[0]], g.v[f[1]], g.v[f[2]]
        n = (b - a).cross(c - a)
        if n.length < 1e-12:
            continue
        n.normalize()
        fc = sum((g.v[j] for j in f), Vector()) / len(f)
        if n.dot(fc - cen) < 0:
            n = -n
        if n.z < nz:
            continue
        if zmin is not None and fc.z < zmin:
            continue
        if ymin is not None and fc.y < ymin:
            continue
        if ymax is not None and fc.y > ymax:
            continue
        if xabs is not None and abs(fc.x) < xabs:
            continue
        g.c[i] = col
    return g


def icicle(L, r, seed, col=ICE2, tip=FROST, d=(0, 0.04, -1), spin=0.0):
    """Pingente de gelo (3 lados) apontando para baixo; base na origem. spin: giro (graus) em volta do proprio eixo."""
    return shard(L, r, col, 3, seed, tip).rot('Y', spin).aim(d)


def patch(sx, sy, sz, seed, col=ICE, col2=FROST):
    """Crosta de gelo facetada (bloquinho achatado, jitter) para encostar numa superficie."""
    g = gem_fixo(1.0, col, 4, 2).sc(sx, sy, sz).jit(min(sx, sy, sz) * 0.35, seed)
    rnd = random.Random(seed)
    g.c = [col if rnd.random() > 0.35 else col2 for _ in g.f]
    return g


def frost(w):
    """Geada da Geleira do Norte: crostas de gelo nas superficies, pingentes pendurados, neve nas reentrancias,
    cristais brilhantes (glow) com parcimonia. Tudo no osso Bow, exceto as crostas dos bracos (~limb)."""
    G = "Bow"
    PY = K["prod_y"]; TX, TY = K["tip"][0], K["tip"][1]
    # crostas de gelo meio afundadas na madeira (flancos da coronha e do fuste, topo da coronha, topo das reguas)
    for i, (x, y, z, sx, sy, sz) in enumerate([(-0.027, -0.255, 0.030, 0.006, 0.046, 0.026), (-0.026, 0.040, 0.050, 0.005, 0.034, 0.018), (-0.026, 0.300, 0.040, 0.006, 0.040, 0.022),
                                               (0.027, -0.200, 0.040, 0.006, 0.040, 0.020), (0.026, 0.330, 0.045, 0.005, 0.030, 0.018), (0.0, -0.290, 0.072, 0.030, 0.034, 0.010),
                                               (-0.018, 0.060, ZR + 0.012, 0.010, 0.026, 0.005), (0.018, 0.240, ZR + 0.012, 0.010, 0.022, 0.005), (-0.018, 0.400, ZR + 0.012, 0.010, 0.020, 0.005),
                                               (0.0, 0.172, 0.082, 0.028, 0.024, 0.008)]):
        w.put(patch(sx, sy, sz, 100 + i).mv(x, y, z), G)
    # neve nas reentrancias: bloco do arco e canto do estribo (nada perto da culatra: fica enorme na camera)
    w.put(slab([(PY - 0.036, ZR + 0.008), (PY - 0.030, ZR + 0.020), (PY + 0.030, ZR + 0.020), (PY + 0.036, ZR + 0.008)], 0.092, 0, FROST), G)
    w.put(box(0.024, 0.020, 0.008, 0, FROST).mv(0, 0.470, 0.0645), G)        # topo 2,5 mm acima do topo da ponteira (antes coplanar)
    # pingentes: embaixo do fuste, da coronha, do bloco do arco, do estribo, do guarda-mato e da carcaca
    for i, (x, y, z, L, r) in enumerate([(-0.014, 0.300, 0.018, 0.050, 0.009), (0.010, 0.345, 0.018, 0.034, 0.007), (-0.006, 0.420, 0.020, 0.040, 0.008), (0.016, 0.110, 0.018, 0.030, 0.007),
                                         (-0.010, -0.240, -0.040, 0.044, 0.008), (0.012, -0.300, -0.046, 0.030, 0.007), (-0.022, -0.330, -0.020, 0.036, 0.007),
                                         (0.030, PY + 0.010, 0.030, 0.040, 0.008), (-0.024, PY - 0.024, 0.030, 0.052, 0.009), (0.034, 0.482, -0.046, 0.028, 0.006),
                                         (-0.030, -0.212, 0.036, 0.030, 0.006), (0.0, 0.098, -0.028, 0.026, 0.006)]):
        # o 7o (i = 6, sob a soleira) tinha uma faceta paralela ao flanco da coronha a 0,1-0,4 mm: girado 60 graus no eixo
        w.put(icicle(L, r, 200 + i, ICE2 if i % 3 else ICE, d=(0.06 * (-1) ** i, 0.03, -1), spin=60 if i == 6 else 0).mv(x, y, z), G)
    # crostas nos bracos do arco (pesos ~limb) + pingentes nas pontas
    for s in (-1, 1):
        for j, (x, y) in enumerate(((0.125, PY - 0.006), (0.215, PY - 0.030))):
            ring = lathe([(-0.013, 0.013, ICE2), (-0.006, 0.019, ICE), (0.006, 0.020, FROST), (0.013, 0.013)], 5, sz=1.9).rot('Z', -90).jit(0.0025, 300 + j + (0 if s > 0 else 2))
            w.put(ring.mv(s * x, y, K["ZS"]), G, group="~limb")
        w.put(icicle(0.036, 0.007, 310 + s, d=(0, 0.02, -1)).mv(s * 0.175, PY - 0.020, K["ZS"] - 0.018), G, group="~limb")
        w.put(icicle(0.026, 0.006, 320 + s, ICE, d=(s * 0.15, -0.1, -1)).mv(s * 0.290, TY - 0.004, K["ZS"] - 0.012), G, group="~limb")
    # cristais brilhantes (glow): poucos, nos pontos que a camera ve
    for i, (x, y, z, d, L) in enumerate([(-0.027, 0.335, 0.056, (-1, 0.2, 0.4), 0.024), (-0.022, -0.265, 0.074, (-0.5, -0.2, 1), 0.022), (0.030, PY - 0.010, ZR + 0.016, (0.6, 0.3, 1), 0.026),
                                         (-0.022, 0.015, 0.060, (-1, 0.3, 0.2), 0.020)]):
        w.put(shard(L, 0.0060, GLOW_C if i != 2 else GLOW_B, 3, 400 + i).aim(d).mv(x, y, z), G, "glow")


# ------------------------------------------------------------------ ARMA
def besta():
    w = WV.Weapon("besta", "Bow", BOW_B, M_BOW, "Besta Baleeira")
    G, S, U, Lo = "Bow", "String", "BowUpper", "BowLower"
    AH, FP = bow_frame()
    # ================= coronha / fuste (madeira escura) com inlays de osso de baleia
    stock = [(-0.330, 0.052), (-0.338, -0.026), (-0.326, -0.046), (-0.250, -0.040), (-0.170, -0.010), (-0.112, 0.018), (-0.060, 0.022),
             (0.060, 0.022), (0.160, 0.016), (0.380, 0.020), (0.456, 0.032), (0.456, 0.062), (0.390, ZR), (-0.120, ZR), (-0.215, 0.070), (-0.330, 0.064)]
    w.put(snow(slab(stock, 0.048, 0.009, WALNUT), zmin=0.055, ymax=-0.10), G)        # neve no topo da coronha
    # trilho (canaleta) de osso em cima do fuste: duas reguas de marfim com o sulco do virote
    for s in (-1, 1):
        w.put(slab([(-0.030, ZR - 0.002), (-0.030, ZR + 0.010), (0.430, ZR + 0.010), (0.440, ZR - 0.002)], 0.009, 0, IVORY2 if s > 0 else IVORY, x=s * 0.0175), G)
    w.put(box(0.026, 0.470, 0.004, 0.0, IVORY3).mv(0, 0.205, ZR + 0.001), G)        # fundo do sulco
    # bochecha de marfim na coronha + cauda de baleia embutida (os dois lados) + soleira de latao
    # [z-fighting] a bochecha fica 3 mm para fora dos flancos (antes 1,5) e o chanfro dela e menor (3 mm, antes 6): com
    # 6 mm o chanfro de cima caia no mesmo plano do chanfro de 45 graus da coronha (0,2 mm). A ponta de tras acaba 1 mm
    # antes da soleira (antes entrava nela ate y = -0,325): la dentro o chanfro de tras ficava a 0,5-2 mm do chanfro da
    # quina da coronha, e a bochecha (3 mm para fora) nao cabe dentro da soleira (2,5 mm para fora) sem encostar nela.
    w.put(slab([(-0.317, 0.060), (-0.200, 0.066), (-0.150, 0.048), (-0.150, 0.030), (-0.317, 0.020)], 0.048 + 2 * 0.003, 0.003, IVORY), G)
    w.put(fluke(DWALNUT).mv(-0.150, 0, 0.048).mv(0.0245).both(), G)
    # soleira: 2,5 mm para fora dos flancos (antes 2) e topo em 0,0675 (antes 0,066, a 1,4-2 mm do topo da coronha)
    w.put(slab([(-0.345, 0.056), (-0.345, -0.030), (-0.332, -0.050), (-0.318, -0.050), (-0.318, 0.0675), (-0.332, 0.0675)], 0.048 + 2 * DECAL, 0.006, BRASS), G)
    # cintas de latao com rebites e amarras de corda
    for y0, y1 in ((-0.128, -0.112), (0.094, 0.107), (0.330, 0.343)):     # a do meio 1 mm para tras (antes 0,095-0,108): ponta do guarda-mato a 2,4 mm
        w.put(snow(slab([(y0, 0.010), (y0, ZR + 0.013), (y1, ZR + 0.013), (y1, 0.010)], 0.054, 0, BRASS), col=ICE), G)   # cinta de latao com geada
        for s in (-1, 1):
            w.put(gem(0.0045, GOLD, 4, 2).mv(s * 0.027, (y0 + y1) / 2, 0.048), G)
    w.put(snow(lathe([(0.140, 0.0300, ROPE1), (0.152, 0.0345, ROPE2), (0.164, 0.0300, ROPE1), (0.176, 0.0345, ROPE2), (0.188, 0.0300, ROPE1), (0.200, 0.0345, ROPE2),
                      (0.212, 0.0300)], 6, cz=0.046, ph=0.3), nz=0.5), G)
    # ================= punho de pistola (osso de baleia, com cordinha) + guarda-mato + gatilho de latao
    grip = [(-0.060, 0.026), (-0.090, -0.072), (-0.082, -0.094), (-0.040, -0.102), (-0.002, -0.094), (0.024, 0.026)]
    w.put(slab(grip, 0.036, 0.008, IVORY), G)
    # amarra de corda e capa de latao do punho: 3 mm para fora dos lados do punho (antes 1 e 2 mm). As bordas da frente e
    # de tras da amarra ficam paralelas as bordas do punho, 3 mm para dentro (antes 3-4 mm e quase paralelas): assim a
    # face da ponta e o chanfro de 45 graus da amarra ficam >= 2,5 mm das faces do punho
    w.put(slab([(-0.074, -0.030), (-0.0826, -0.058), (-0.064, -0.064), (0.0045, -0.050), (0.0101, -0.024)], 0.036 + 2 * 0.003, 0.004, ROPE2), G)
    w.put(slab([(-0.086, -0.078), (-0.084, -0.098), (-0.040, -0.106), (0.000, -0.098), (-0.002, -0.080)], 0.036 + 2 * 0.003, 0.004, BRASS), G)
    w.put(sweep([(0, 0.018, 0.020), (0, 0.028, -0.014), (0, 0.072, -0.028), (0, 0.098, -0.010), (0, 0.100, 0.018)],
                [0.0030] * 5, 4, BRASS, ph=math.pi / 4).sc(sx=2.4), G)
    tr = K["trigger"]
    w.put(slab([(tr[1] - 0.004, 0.020), (tr[1] + 0.004, 0.020), (tr[1] + 0.006, 0.002), (tr[1] + 0.011, -0.010), (tr[1] + 0.008, -0.013), (tr[1] - 0.003, -0.002)], 0.006, 0, GOLD), G)
    # ================= noz (trava da corda): rolete de latao atravessado no trilho + chapas laterais de ferro
    nut = K["nut"]
    # rolete 2,5 mm para dentro dos flancos (antes 1 mm para fora) e pino a 2,5 mm do flanco e da face de fora das chapas
    # (antes 2 mm). As pontas ficam escondidas pelas chapas laterais, como antes
    w.put(disc(0.013, 0.048 - 2 * DECAL, BRASS, 8).rot('X', 22.5).mv(*nut), G)    # girado meio passo: com a corda armada uma face plana ficava a 2 mm da tampa do gancho
    w.put(disc(0.006, 0.048 + 2 * DECAL, DBRONZE, 5).mv(*nut), G)
    for s in (-1, 1):
        w.put(slab([(-0.072, 0.040), (-0.072, 0.096), (-0.020, 0.096), (-0.014, 0.040)], 0.004, 0, IRON, x=s * 0.027), G)
        w.put(gem(0.0040, GOLD, 4, 2).mv(s * 0.029, -0.062, 0.088), G)
    # ================= sarilho (BowUpper): tambor com corda enrolada + flanges + manivela com punho de madeira (lado esquerdo)
    AX = K["axle"]; rD = K["drum_r"]
    # tambor 3,5 mm mais curto de cada lado (flanges de 5 para 1,5 mm): as tampas estavam no MESMO plano dos flancos da
    # coronha (x = +-0,024) e a 1,5 mm da bochecha. As faixas de dentro (corda) nao mudam
    DH = 0.024 - DECAL - 0.001      # +1 mm: nos clipes o osso BowUpper fica ~0,5 mm deslocado em x em relacao a coronha
    drum = lathe([(-DH, 0.012, BRASS), (-DH, rD + 0.006, FROST), (-0.019, rD + 0.006, BRASS), (-0.019, rD - 0.004, ROPE2), (0.0, rD, ROPE1),
                  (0.019, rD - 0.003, ROPE2), (0.019, rD + 0.006, BRASS), (DH, rD + 0.006, FROST), (DH, 0.012, BRASS)], 6)
    w.put(drum.rot('Z', -90).mv(*AX), U)
    w.put(lathe([(-0.0355, 0.0055, IRON), (0.040, 0.0055)], 5).rot('Z', -90).mv(*AX), U)         # eixo (a ponta esquerda acaba no meio do braco: antes no plano do cubo)
    for a in range(4):                                                                           # dentes da catraca no flange esquerdo
        an = a * math.pi / 2 + 0.4
        w.put(gem(0.0040, DBRONZE, 4, 2).mv(-(DH - 0.0015), AX[1] + (rD + 0.004) * math.cos(an), AX[2] + (rD + 0.004) * math.sin(an)), U)   # acompanham o flange
    arm = slab([(0.012, -0.011), (0.012, 0.011), (-(K["crank_r"] + 0.006), 0.009), (-(K["crank_r"] + 0.006), -0.009)], 0.007, 0, IRON, x=-0.0355)   # braco (no plano YZ, para tras)
    w.put(arm.mv(0, AX[1], AX[2]), U)
    # cubo 2,5 mm alem do braco dos dois lados (antes 1 mm) e girado 15 graus no eixo: uma face do sextavado ficava
    # paralela a ponta do braco, a 1,6 mm
    w.put(disc(0.012, 0.007 + 2 * DECAL, BRASS, 6).rot('X', 15).mv(-0.0355, AX[1], AX[2]), U)
    kn = K["knob"]
    w.put(lathe([(0.036, 0.0045, IRON), (0.054, 0.0045)], 5).rot('Z', 90).mv(0, kn[1], kn[2]), U)     # espiga do punho ate o braco (x -0,036..-0,054)
    w.put(lathe([(-0.004, 0.0060, BRASS), (0.000, 0.0085, WOOD_L), (K["knob_len"] * 0.5, 0.0095, WOOD), (K["knob_len"] - 0.004, 0.0085, WOOD_L), (K["knob_len"], 0.0060)], 6)
          .rot('Z', 90).mv(kn[0] + K["knob_len"] / 2 - 0.004, kn[1], kn[2]), U)                 # punho de kn[0]-0,02 a kn[0]+0,02 (sai do braco em x=-0,039)
    # carcaca do sarilho (Bow): chapas de ferro em volta do tambor + pontes em cima
    for s in (-1, 1):
        w.put(slab([(-0.214, 0.036), (-0.210, 0.098), (-0.138, 0.102), (-0.130, 0.036)], 0.005, 0, IRON, x=s * 0.0285), G)
        for y, z in ((-0.204, 0.048), (-0.142, 0.090)):
            w.put(gem(0.0038, GOLD, 4, 2).mv(s * 0.031, y, z), G)
    # pontes: as pontas ficavam no plano da face de fora das chapas (x = +-0,031) e o topo a 0-2 mm do topo delas. Agora
    # acabam no meio da chapa (2,5 mm de cada face) e sobem ate o topo ficar >= 2,5 mm acima do topo da chapa
    w.put(snow(box(0.057, 0.010, 0.012, 0, IRON)).mv(0, -0.209, 0.0955), G)
    w.put(snow(box(0.057, 0.010, 0.012, 0, IRON)).mv(0, -0.136, 0.0985), G)
    # ================= arco (prod): bracos de osso de baleia com cintas de ferro, suporte central, pontas de latao. Pesos ~limb
    PY = K["prod_y"]; TX, TY = K["tip"][0], K["tip"][1]
    # bloco central (neve por cima em frost()). Topo 2,5 mm abaixo do topo das reguas do trilho (antes no mesmo plano);
    # fica escondido sob a neve, como antes
    w.put(slab([(PY - 0.030, 0.030), (PY - 0.034, ZR + 0.010 - DECAL), (PY + 0.034, ZR + 0.010 - DECAL), (PY + 0.030, 0.030)], 0.090, 0.006, IRON), G)
    w.put(box(0.100, 0.052, 0.012, 0, BRASS).mv(0, PY, 0.058), G)
    for s in (-1, 1):
        pts = [(s * 0.040, PY + 0.002, ZS), (s * 0.110, PY - 0.004, ZS), (s * 0.180, PY - 0.018, ZS), (s * 0.240, PY - 0.040, ZS), (s * 0.285, PY - 0.058, ZS), (s * TX, TY, ZS), (s * (TX + 0.018), TY + 0.012, ZS)]
        radii = [0.0125, 0.0125, 0.0115, 0.0105, 0.0095, 0.0085, 0.0]
        cols = [IVORY, IRON, IVORY, IVORY2, IRON, IVORY2, BRASS]
        w.put(snow(sweep(pts, radii, 5, cols, flat=2.1), nz=0.55), G, group="~limb")        # bracos com neve por cima
        w.put(lathe([(-0.006, 0.0110, BRASS), (0.006, 0.0110)], 5).aim((s * 1.0, -0.35, 0)).mv(s * (TX - 0.010), TY + 0.004, ZS), G, group="~limb")   # ponteira
        w.put(lathe([(-0.005, 0.0165, IRON), (0.005, 0.0165)], 5).aim((s * 1.0, -0.08, 0)).mv(s * 0.070, PY - 0.002, ZS), G, group="~limb")   # raio 16,5 mm (antes 15): com a corda armada o braco flexiona e chegava a 1,4 mm da cinta
    # ================= corda do arco: metades (pesos ~string) + centro (serving e gancho, osso String rigido)
    SR = K["string_rest"]
    for s in (-1, 1):
        pts = [(s * (TX + 0.004), TY + 0.006, ZS)] + [(s * (TX - (TX - 0.028) * (i / 5)), TY + (SR[1] - TY) * (i / 5), ZS) for i in range(1, 6)]
        w.put(sweep(pts, [0.0058] * 6, 4, [ROPE1, ROPE2] * 3, ph=0.5), G, group="~string")
    w.put(disc(0.0095, 0.058 + 2 * DECAL, ROPE2, 6).mv(*SR), S)      # serving: na corda armada as pontas caiam no plano de fora das chapas da noz (x = +-0,029)
    w.put(disc(0.0062, 0.070, ROPE1, 5).mv(*SR), S)
    w.put(lathe([(-0.004, 0.0090, BRASS), (0.004, 0.0100, BRASS), (0.010, 0.0070, BRASS)], 6).aim((0, -1, 0)).mv(SR[0], SR[1] - 0.009, SR[2] + 0.004), S)   # gancho/argola
    # corda do sarilho: do alto do tambor ate a argola (pesos ~cord: 0 no tambor, 1 na argola)
    c0 = (AX[0], AX[1] + 0.004, AX[2] + rD + 0.004); c1 = (SR[0], SR[1] - 0.019, SR[2] + 0.006)
    cp = [(c0[0] + (c1[0] - c0[0]) * i / 8, c0[1] + (c1[1] - c0[1]) * i / 8, c0[2] + (c1[2] - c0[2]) * i / 8) for i in range(9)]
    w.put(sweep(cp, [0.0042] * 9, 4, ROPE2, ph=0.4), G, group="~cord")
    # ================= estribo de ferro na frente + ponteira
    w.put(sweep([(-0.030, 0.460, 0.040), (-0.050, 0.476, -0.006), (-0.030, 0.486, -0.048), (0.030, 0.486, -0.048), (0.050, 0.476, -0.006), (0.030, 0.460, 0.040)],
                [0.0062] * 6, 4, IRON, ph=0.3), G)
    w.put(slab([(0.440, 0.028), (0.462, 0.036), (0.462, 0.066), (0.440, 0.066)], 0.048 + 2 * DECAL, 0, BRASS), G)    # ponteira 2,5 mm fora dos flancos (antes 2)
    # ================= trofeus: penas de coruja-das-neves amarradas atras do arco (esquerda, 3) e na coronha (direita, 2)
    def bunch(base, dirs, lens, seed):
        for i, (d, L) in enumerate(zip(dirs, lens)):
            # qph: canhoes do mesmo feixe girados 60 graus entre si (no feixe da direita dois ficavam paralelos a 1,5 mm)
            w.put(owl_feather(L, 0.030 + 0.004 * (i % 2), seed=seed + i, curl=-0.018, qph=i * math.pi / 3).aim(d).mv(*base), G)
        w.put(sweep([(base[0], base[1] - 0.005, base[2] + 0.009), (base[0] - 0.004, base[1] + 0.005, base[2] + 0.003), (base[0], base[1] + 0.002, base[2] - 0.006)], [0.0032, 0.0034, 0.0030], 4, ROPE1), G)
    bunch((-0.028, 0.352, 0.044), [(-0.55, -0.80, -0.30), (-0.30, -0.92, -0.42), (-0.70, -0.65, -0.55)], [0.115, 0.100, 0.095], 40)
    bunch((0.028, 0.352, 0.044), [(0.55, -0.78, -0.40), (0.72, -0.60, -0.50)], [0.100, 0.090], 50)
    # ================= penduricalho (BowLower): peixinho congelado numa cordinha no lado esquerdo do fuste
    pv = K["pendant"]
    fg, fgl = frozen_fish(0.9, 61)
    w.put(sweep([(pv[0], pv[1], pv[2]), (pv[0] - 0.004, pv[1] + 0.002, pv[2] - 0.030), (pv[0] - 0.006, pv[1], pv[2] - 0.058)], [0.0022, 0.0022, 0.0020], 3, ROPE1), Lo)
    w.put(fg.rot('Z', 20).mv(pv[0] - 0.006, pv[1], pv[2] - 0.092), Lo)
    w.put(fgl.rot('Z', 20).mv(pv[0] - 0.006, pv[1], pv[2] - 0.092), Lo, "glow")
    w.put(lathe([(-0.004, 0.0045, BRASS), (0.004, 0.0045)], 5).aim((1, 0, 0)).mv(*pv), G)       # argolinha no fuste
    frost(w)
    # ================= VIROTE (osso Arrow, parte separada "virote"): modelado na casa do osso, ponta no FirePoint do jogo
    y_nock = FP[1] - K["bolt_len"]
    bg, bgl = bolt_geo((AH[0], AH[2]), y_nock)
    w.put(bg, "Arrow", group="virote")
    w.put(bgl, "Arrow", "glow", group="virote")
    w.bolt_home = (AH[0], y_nock, AH[2])
    # marcadores (pose Idle: virote com o nock na corda em repouso)
    w.mark("muzzle", (0, SR[1] + K["bolt_len"], ZB))
    w.mark("grip", K["grip"])
    w.mark("left_hand", K["left_hand"])
    return w


# ------------------------------------------------------------------ pesos misturados (Bow <-> String) das pecas "~"
def blend_weight(group, p):
    """p = vertice em coordenadas de PROJETO. Devolve o peso do osso String (o resto vai para Bow)."""
    TX = K["tip"][0]
    if group == "~limb":
        x = min(1.0, max(0.0, (abs(p[0]) - 0.035) / (TX - 0.035)))
        return 0.22 * (x * x * (3 - 2 * x))
    if group == "~string":
        x = min(1.0, max(0.0, (abs(p[0]) - 0.028) / (TX - 0.028)))
        return 0.22 + 0.78 * (1.0 - x)
    if group == "~cord":
        y0, y1 = K["axle"][1], K["string_rest"][1] - 0.019
        return min(1.0, max(0.0, (p[1] - y0) / (y1 - y0)))
    return 0.0


def export_besta(w, objs):
    """Como weapons_v2.export_weapon, mas os grupos "~x" entram na parte principal com pesos Bow/String misturados."""
    path = os.path.join(OUT_MODELS, f"weapon_{w.id}.htfm")
    data = H.export_model(path, objects=objs, axis="mesh")
    ref = json.load(open(os.path.join(ROOT, "blender", "ref", w.base + ".json"), encoding="utf-8"))
    minv = w.m.inverted()
    bi_bow, bi_str = w.bones.index("Bow"), w.bones.index("String")
    merged, pieces = {}, {}
    for part, o in zip(data["parts"], objs):
        bone, group = o["htf_bone"], o["htf_group"]
        bi = w.bones.index(bone)
        nv = len(part["v"]) // 3
        blend = group.startswith("~")
        key = (part["material"], "" if blend else group)
        name = f"weapon_{w.id}" + ("" if key[0] == "default" else "_" + key[0]) + ("_" + key[1] if key[1] else "")
        m = merged.setdefault(key, {"name": name, "material": key[0], "collider": "none", "v": [], "n": [], "uv": [], "t": [], "bw": []})
        base = len(m["v"]) // 3
        m["v"] += part["v"]; m["n"] += part["n"]; m["uv"] += part["uv"]
        m["t"] += [i + base for i in part["t"]]
        if blend:
            for i in range(nv):
                vu = part["v"][3 * i: 3 * i + 3]
                p = minv @ Vector((vu[0], -vu[1], vu[2]))              # malha Unity -> malha Blender -> projeto
                ws = round(blend_weight(group, p), 4)
                m["bw"] += [bi_bow, bi_str, 0, 0, round(1.0 - ws, 4), ws, 0.0, 0.0]
        else:
            m["bw"] += [bi, 0, 0, 0, 1.0, 0.0, 0.0, 0.0] * nv
        pieces[bone] = pieces.get(bone, 0) + len(part["t"]) // 3
    data["parts"] = [merged[k] for k in sorted(merged)]
    data["skeleton"] = w.base
    data["bones"] = w.bones
    data["bindposes"] = {b: ref["bindposes"][ref["bones"].index(b)] for b in w.bones}
    data["tris_per_bone"] = pieces
    data["bolt_home"] = [round(float(x), 5) for x in w.bolt_home]
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, separators=(",", ":"))
    tris = {p["name"]: len(p["t"]) // 3 for p in data["parts"]}
    for p in data["parts"]:
        nv = len(p["v"]) // 3
        assert len(p["bw"]) == 8 * nv and max(p["t"]) < nv
    print(f"[besta] weapon_{w.id}: {sum(tris.values())} tris | partes {tris} | por osso {pieces} | marcadores {list(data['markers'])}")
    assert sum(tris.values()) <= 3000, sum(tris.values())
    return data


# ------------------------------------------------------------------ projetil
def export_projectile():
    """proj_besta.htfm: o mesmo virote, eixo world, +Y Blender (= +Z Unity) = direcao de voo, origem 5 cm atras do bico."""
    g, gl = bolt_geo((0.0, 0.0), -(K["bolt_len"] - 0.05))
    objs = []
    H.clear_scene()
    for name, mat, geo in (("proj_besta", "default", g), ("proj_besta_glow", "glow", gl)):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(p) for p in geo.v], [], geo.f); me.update()
        bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]); bm.to_mesh(me); bm.free()
        o = H.new_obj(name, me, mat, "none")
        cols = geo.c
        H.paint(o, lambda c, n, f: cols[f.index])
        objs.append(o)
    d = H.export_model(os.path.join(OUT_MODELS, "proj_besta.htfm"), objects=objs, axis="world")
    tris = sum(len(p["t"]) // 3 for p in d["parts"])
    assert tris <= 400, tris
    b = d["bounds"]
    print(f"[besta] proj_besta: {tris} tris, bounds {[round(x, 3) for x in b['min']]} .. {[round(x, 3) for x in b['max']]} (Unity: z = voo)")
    return objs


# ------------------------------------------------------------------ previas do modelo (Workbench), via o Idle dos clipes
def render_model(ctx):
    import animlib as A
    import anims_v2_render as V
    skins, _ = A.load_weapon_skins(os.path.join(OUT_MODELS, "weapon_besta.htfm"))
    st = V.Stage(skins)
    pose = ctx.clips["Idle"]["pose"](0.0)
    st.pose(pose)
    frame = pose.world(ctx.gun) @ A.inv(ctx.B.world(ctx.gun)) @ ctx.PH
    game = ctx.views[1]
    for tag, size, cam in (("perfil", (1600, 700), lambda: V.camera(A.pt(frame, (-2.5, 0.20, 0.10)), A.pt(frame, (0, 0.20, 0.02)), ortho=0.60, up=A.vec(frame, (0, 0, 1)))),
                           ("34", (1400, 900), lambda: V.camera(A.pt(frame, (-1.3, -0.9, 0.75)), A.pt(frame, (0, 0.22, 0.03)), 34, up=A.vec(frame, (0, 0, 1)))),
                           ("cima", (1600, 700), lambda: V.camera(A.pt(frame, (-0.3, 0.20, 2.4)), A.pt(frame, (0, 0.20, 0.0)), ortho=0.75, up=A.vec(frame, (0, 1, 0)))),
                           ("fp", (1280, 720), lambda: V.camera(A.pt(ctx.PH, game["eye"]), A.pt(ctx.PH, game["tgt"]), game["fov"]))):
        V.setup_render(size)
        for sk, o in st.items:
            o.hide_render = (sk not in skins) and tag != "fp" and tag != "34"
        cam()
        bpy.context.scene.camera.data.clip_start = 0.005
        V.render(os.path.join(PREV, f"model_besta_{tag}.png"))
    print("[besta] previas do modelo: build/previews/model_besta_{perfil,34,cima,fp}.png")


# ------------------------------------------------------------------ GIF do ciclo carga -> tiro -> recarga (camera real)
def render_gif(ctx):
    import animlib as A
    import anims_v2_render as V
    skins, _ = A.load_weapon_skins(os.path.join(OUT_MODELS, "weapon_besta.htfm"))
    st = V.Stage(skins)
    game = ctx.views[1]
    seq = []
    fire, shot, idle, rel = ctx.clips["Fire"], ctx.clips["FireLast"], ctx.clips["Idle"], ctx.clips["Reload"]
    fps = 15
    for i in range(int(fire["length"] * fps) + 1):
        seq.append(("Fire", i / fps, True))
    for i in range(int(shot["length"] * fps) + 1):      # tiro: a corda estala, o virote some (escala 0 no osso Arrow)
        seq.append(("FireLast", i / fps, None))
    for i in range(int(rel["length"] * fps) + 1):
        seq.append(("Reload", i / fps, None))
    for i in range(8):
        seq.append(("Idle", i / fps, True))
    frames = []
    V.setup_render((640, 360))
    for k, (name, t, show) in enumerate(seq):
        pose = ctx.clips[name]["pose"](t)
        st.pose(pose)
        for sk, o in st.items:
            if sk.name.endswith("_virote"):
                o.hide_render = (show is False)
        V.camera(A.pt(ctx.PH, game["eye"]), A.pt(ctx.PH, game["tgt"]), game["fov"])
        bpy.context.scene.camera.data.clip_start = 0.005
        p = os.path.join(TMP, f"gif_besta_{k:03d}.png")
        V.render(p)
        frames.append(p)
    man = os.path.join(TMP, "man_gif_besta.json")
    json.dump({"frames": frames, "out": os.path.join(PREV, "anim_besta_ciclo.gif"), "ms": int(1000 / fps)}, open(man, "w"))
    code = ("import json,sys;from PIL import Image;m=json.load(open(sys.argv[1]));ims=[];\n"
            "for f in m['frames']:\n im=Image.open(f).convert('RGBA');bg=Image.new('RGBA',im.size,(206,214,220,255));bg.alpha_composite(im);ims.append(bg.convert('P',palette=Image.ADAPTIVE,colors=128))\n"
            "ims[0].save(m['out'],save_all=True,append_images=ims[1:],duration=m['ms'],loop=0);print('[besta] gif:',m['out'])")
    subprocess.run([VENV_PY, "-c", code, man], check=True)


# ------------------------------------------------------------------ main
def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    steps = [a for a in args if a in ("models", "anims", "render", "props", "gif")] or ["models", "anims", "render", "props", "gif"]
    only = [a.split("=")[1] for a in args if a.startswith("clip=")]
    os.makedirs(TMP, exist_ok=True)
    if "models" in steps:
        w = besta()
        objs = WV.build_objects(w)
        export_besta(w, objs)
    if "props" in steps:
        export_projectile()
    if "anims" in steps or "render" in steps or "gif" in steps:
        import anims_v2 as AV
        import anims_v2_clips as C
        import besta_anims as BA
        C.MAKERS["besta"] = BA.make_besta          # registro em tempo de execucao (nao mexe nos arquivos compartilhados)
        ctx = AV.export_anims("besta")
        if "render" in steps:
            render_model(ctx)
            for name in ctx.clips:
                if (only and name not in only) or (not only and name not in ctx.preview):
                    continue
                AV.render_clip(ctx, "besta", name, cell=(560, 300))
        if "gif" in steps:
            render_gif(ctx)


if __name__ == "__main__":
    main()
