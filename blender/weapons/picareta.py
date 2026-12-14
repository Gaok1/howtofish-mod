"""Picareta de Gelo (1.2.4, temperos): piolet de cabo de madeira, no rig do Knife (como o Tridente).

Uso (da raiz do repo):
  HTF_SHEET_PY=<python com PIL> blender --background --factory-startup --python-exit-code 1 \
      --python blender/weapons/picareta.py [-- models anims render]
  (sem argumentos: tudo). Usa o kit de weapons_v2.py (Geo, slab, lathe...) e o KnifeCtx de anims_v2_clips.py,
  sem mexer neles.

Saidas:
  assets/models/weapon_picareta.htfm   modelo v2 skinado no osso "Knife" (skeleton Knife, bindposes da ref)
  assets/anims/picareta.anim.json      Idle, Inspect, bloco "melee" (o golpe procedural do Melee) e "hands"
  build/previews/temperos/weapon_picareta.png             folha do modelo (com o tridente do lado, tamanho real)
  build/previews/temperos/anim_picareta_{idle,inspect,golpe}.png   tiras (vista de fora e camera do jogo)

Referencia de verdade: piolet classico de alpinismo (cabo de freixo, anos 50-70). O que faz reconhecer:
1. Cabo reto e comprido, de secao OVAL (mais largo no plano da lamina), com ponteira de aco e espigao embaixo.
2. Cabeca de aco em T: de um lado a PICARETA, curva para baixo, com dentes na parte de baixo e ponta aguda;
   do outro a ENXO (pa), larga, achatada e perpendicular a picareta, levemente caida.
3. Duas talas de aco descendo pelo cabo desde a cabeca, rebitadas.
4. Fita de empunhadura e a alca de pulso (dragona) presa num anel que corre no cabo.

Referencial de projeto (o do weapons_v2): metros, +Y = cabo para a cabeca, +Z = lado da picareta (o "fio" da faca),
+X = direita; origem na pegada (a mao fecha em y -0,12..0,01, como no cabo da faca).
"""
import bpy, json, math, os, sys, random
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(ROOT, "blender"))
sys.path.insert(0, os.path.join(ROOT, "blender", "props"))
import htflib as H
import weapons_v2 as WV
from weapons_v2 import Geo, loft, lathe, sweep, slab, wrap
import animlib as A
from animlib import T, R, K, inv, pt, vec, blend, smooth
import anims_v2_clips as C

PREV = os.path.join(ROOT, "build", "previews", "temperos")
WID = "picareta"

# cores (pixel mais proximo da paleta)
FREIXO, FREIXO_E, FREIXO_C = "#bc9271", "#a86b39", "#ebcdc1"
ACO, ACO_C, ACO_E, ACO_X = "#8794a5", "#c1caeb", "#616f76", "#434d52"
FITA, FITA_E = "#a83939", "#792828"
ALCA, ALCA_E = "#d0594f", "#792d28"


def torus(R_, r, n, m, col):
    """Anel fechado (toro) em volta do eixo Y: sem tampas (um sweep fechado poria duas tampas no mesmo lugar)."""
    g = Geo()
    for i in range(n):
        a = math.tau * i / n
        c, d = math.cos(a), math.sin(a)
        for j in range(m):
            b = math.tau * j / m + 0.3
            rr = R_ + r * math.cos(b)
            g.v.append(WV.Vector((rr * c, r * math.sin(b), rr * d)))
    for i in range(n):
        for j in range(m):
            i2, j2 = (i + 1) % n, (j + 1) % m
            g.f.append((i * m + j, i2 * m + j, i2 * m + j2, i * m + j2))
            g.c.append(col)
    return g


def picareta():
    w = WV.Weapon(WID, "Knife", WV.KNIFE_B, WV.M_KNIFE, "Picareta de Gelo")
    K_ = "Knife"
    ph8 = math.pi / 8              # facetas do cabo a 22,5 graus dos eixos: nenhuma paralela as talas (+-Z)
    # ---- cabo oval de freixo (veio em faixas)
    ys = [-0.128, -0.06, 0.02, 0.10, 0.18, 0.26, 0.34, 0.41, 0.468]
    cols = [FREIXO, FREIXO_E, FREIXO, FREIXO, FREIXO_E, FREIXO, FREIXO_C, FREIXO, FREIXO]
    w.put(lathe([(y, 0.0155 - 0.0012 * (i / len(ys)), c) for i, (y, c) in enumerate(zip(ys, cols))], 8, sx=0.84, ph=ph8), K_)
    # ---- fita da empunhadura (7 lados: facetas fora de fase com as do cabo)
    w.put(wrap(-0.114, 0.006, 0.0172, 7, (FITA, FITA_E), segs=7, bulge=1.09), K_)
    # ---- ponteira e espigao
    w.put(lathe([(-0.152, 0.0168, ACO_E), (-0.146, 0.0176, ACO), (-0.126, 0.0176, ACO), (-0.120, 0.0166)], 8, ph=0.0), K_)
    w.put(lathe([(-0.150, 0.0135, ACO_X), (-0.188, 0.0072, ACO_E), (-0.222, 0.0)], 4, ph=math.pi / 4 + 0.2), K_)
    # ---- anel corredico e a alca de pulso (dragona), curta, pendurada do lado de fora
    w.put(torus(0.0205, 0.0032, 10, 5, ACO_E).rot('X', 6.0).mv(0, 0.112, 0), K_)
    # alca: fita chata em U pendurada do anel, do lado de fora (+X), num plano levemente girado (sem faces paralelas)
    outer = [(0.112, -0.013), (0.080, -0.016), (0.052, -0.013), (0.038, -0.006), (0.036, 0.0), (0.038, 0.006),
             (0.052, 0.013), (0.080, 0.016), (0.112, 0.013)]
    inner = [(0.104, 0.007), (0.080, 0.009), (0.056, 0.007), (0.046, 0.002), (0.046, -0.002), (0.056, -0.007),
             (0.080, -0.009), (0.104, -0.007)]
    strap = slab(outer + inner, 0.0035, 0.0, lambda k, j: ALCA if j < len(outer) else ALCA_E, x=0.0255)   # sem chanfro: o recuo do U se cruzaria
    w.put(strap.rot('Y', 7.0, (0.0255, 0.08, 0.0)), K_)
    # ---- talas de aco rebitadas (no plano da lamina, +-Z), rebites em ponta baixa
    for sz in (1, -1):
        g = WV.box(0.017, 0.098, 0.0032, 0.0009, ACO_E).mv(0, 0.418, sz * 0.0160)
        w.put(g, K_)
        for y in (0.385, 0.440):
            riv = lathe([(0.0, 0.0042, ACO_C), (0.0012, 0.0036, ACO_C), (0.0030, 0.0)], 6, ph=0.25)
            riv.rot('X', 90 if sz > 0 else -90).mv(0, y, sz * 0.0170)
            w.put(riv, K_)
    # ---- cabeca: bloco central chanfrado
    w.put(WV.box(0.030, 0.054, 0.054, 0.005, ACO).mv(0, 0.487, 0), K_)
    # ---- picareta (+Z): silhueta no plano YZ, curva para baixo, dentes embaixo perto da ponta
    zt = [0.020, 0.060, 0.100, 0.140, 0.175, 0.205]
    yt = [0.507, 0.505, 0.499, 0.488, 0.473, 0.454]
    top = list(zip(yt, zt))
    def ybot(z):
        # linha de baixo: espessura vai de 0,034 na raiz a ~0 na ponta
        yt_ = np.interp(z, zt, yt)
        th = np.interp(z, [0.020, 0.10, 0.17, 0.205], [0.036, 0.024, 0.012, 0.0])
        return float(yt_ - th)
    bot = []
    for z, tooth in [(0.196, 0), (0.184, 1), (0.176, 0), (0.164, 1), (0.156, 0), (0.144, 1), (0.136, 0), (0.124, 1),
                     (0.114, 0), (0.090, 0), (0.060, 0), (0.020, 0)]:
        bot.append((ybot(z) - 0.0045 * tooth, z))
    outline = top + bot
    # chanfro pequeno: com 2,8 mm o recuo dos dentes se cruzava (tampa sobreposta a ela mesma)
    w.put(slab(outline, 0.012, 0.0010, lambda k, j: ACO_C if j < len(top) - 1 and k in (0, 1, 2) else ACO), K_)
    # ---- enxo (-Z): lamina larga e fina, perpendicular a picareta, caindo um pouco na ponta
    secs = [(-0.022, 0.0100, 0.0105, 0.4925), (-0.050, 0.0190, 0.0068, 0.4905), (-0.078, 0.0270, 0.0045, 0.4855),
            (-0.098, 0.0320, 0.0022, 0.4790), (-0.104, 0.0318, 0.0008, 0.4770)]
    rows = [[(-hx, yc - hy, z), (hx, yc - hy, z), (hx, yc + hy, z), (-hx, yc + hy, z)] for z, hx, hy, yc in secs]
    w.put(loft(rows, lambda k, j: ACO_C if j == 2 else (ACO_E if j == 0 else ACO)), K_)
    w.mark("muzzle", (0, 0.454, 0.205))       # ponta da picareta (onde o golpe acerta)
    w.mark("grip", (0, -0.055, 0))
    return w


# ================================================================== animacao (rig do Knife)
def unity_q(e):
    """Quaternion.Euler(x, y, z) do Unity (R = Ry @ Rx @ Rz), como em anims_v2_clips.unity_euler."""
    return A.mat_q(R("y", e[1]) @ R("x", e[0]) @ R("z", e[2]))


def make_picareta():
    c = C.KnifeCtx(WID, "Picareta de Gelo", (0, -0.055, 0))

    def aim_pick(d, pick, shift=(0, 0, 0)):
        """Matriz (holder) com o cabo na direcao d e a picareta (+Z do projeto) o mais perto possivel de 'pick'."""
        pick = np.asarray(pick, float) / np.linalg.norm(pick)
        best = None
        for tw in range(0, 360, 2):
            Ah = c.aim(d, tw, shift)
            z = vec(Ah @ c.PH, (0, 0, 1.0)); z = z / np.linalg.norm(z)
            s = float(np.dot(z, pick))
            if best is None or s > best[0]:
                best = (s, tw)
        return c.aim(d, best[1], shift), best[1]

    # Idle: cabo subindo para a frente (cabeca acima da linha dos olhos, do lado direito), picareta para a frente
    D_IDLE = (-0.12, 0.78, 0.60)
    IDLE, TW_IDLE = aim_pick(D_IDLE, (0.05, -0.35, 1.0), (0.04, -0.02, 0.0))

    def idle(t):
        w_ = 2 * math.pi * t / 3.2
        return c.pose(IDLE, Mp=R("x", 1.6 * math.sin(w_)))
    c.clip("Idle", 3.2, idle, loop=True, shots=[0.0, 0.8, 1.6, 2.4],
           desc="Picareta em guarda: cabo subindo para a frente, a ponta virada para o alvo; mao direita PARADA (o golpe parte dela).")

    # Inspect: deita a picareta na frente do rosto (cabeca a esquerda, picareta para cima), a esquerda segura o cabo
    # perto da cabeca, gira meia volta no proprio eixo (mostra a enxo), o polegar bate na ponta (gelo estala) e volta.
    SHOW, TW_SHOW = aim_pick((-1.0, 0.10, 0.18), (0.0, 1.0, 0.15), (0.00, 0.10, 0.06))
    AXP = vec(inv(SHOW @ c.PH), np.array([-1.0, 0.10, 0.18]) / np.linalg.norm([-1.0, 0.10, 0.18]))

    def inspect(t):
        x = float(K(t, [(0, 0), (0.50, 1), (2.45, 1), (3.0, 0)]))
        Ah = blend(IDLE, SHOW, x)
        spin = 180.0 * float(K(t, [(0.75, 0), (1.25, 1), (1.95, 1), (2.35, 0)]))
        tap = float(K(t, [(1.40, 0), (1.50, 1), (1.58, -0.3, "i"), (1.70, 0)]))
        Mp = R((0, 1, 0), spin) @ R("x", 4.0 * tap)
        P = c.pose(Ah, Mp=Mp)
        grab = C.lhand_at(c, Ah, (0.0, 0.36, 0.0), (0.15, 0.1, 1.0), (1, 0, 0), Mp)
        xl = float(K(t, [(0.45, 0), (0.75, 1), (2.30, 1), (2.65, 0)]))
        P.set_world("l_IK", blend(c.LAWAY, grab, xl))
        g = float(K(t, [(0.45, 0), (0.75, 1.0), (2.30, 1.0), (2.65, 0)]))
        op = C.open_fingers()
        for f in C.FINGERS:
            P.set_local("l_" + f, lr=A.q_slerp(op["l_" + f], c.grip_l["l_" + f], 0.3 + 1.2 * g))
        return P
    c.clip("Inspect", 3.0, inspect, shots=[0.0, 0.5, 0.8, 1.1, 1.5, 1.95, 2.35, 3.0], per_row=8,
           sounds=[{"t": 0.45, "name": "tridente_swing", "vol": 0.5}, {"t": 1.50, "name": "gelo_cava", "vol": 0.55}],
           desc="Deita a picareta na frente do rosto, a esquerda segura perto da cabeca, gira meia volta (mostra a enxo), da um toque (gelo estala) e volta.")

    P0 = idle(0.0)
    c.hands = c.hands_block(P0)
    # Golpe procedural (Melee): a mao gira do Idle ate _hitRots e avanca ate o alvo. Para cavar, o cabo termina
    # apontando para a frente e um pouco para baixo, com a picareta virada PARA BAIXO; a rotacao vem atrasada
    # (_rotCurve) para o golpe "cair" de cima no fim, como quem cava gelo.
    # fim do golpe: mao baixa e o cabo quase na horizontal (so ~7 graus para baixo), assim a cabeca aparece ACIMA da
    # mao na tela (nao fica escondida atras dela, na linha do olho) e a picareta desce para o alvo, perpendicular ao cabo
    HITS = (((0.08, -0.12, 1.0), (0.06, -1.0, -0.12)), ((-0.06, -0.10, 1.0), (-0.08, -1.0, -0.10)))
    hits, c.hit_twists = [], []
    for d, pick in HITS:
        Ah, tw = aim_pick(d, pick)
        hits.append(c.hit_rot(d, tw, IDLE))
        c.hit_twists.append(tw)
    c.melee = {"_hitRots": hits,
               "_rotCurve": [[0, 0], [0.35, 0.10], [0.80, 1], [1, 1]],
               "_moveForwardCurve": [[0, 0], [0.30, 0.15], [0.85, 1], [1, 1]],
               "_noTargetHitPos": [0.08, -0.25, 0.40], "_hitOffsetDist": 0.45,
               "_range": 2.0, "_hitRadius": 0.40, "_moveForwardSpeed*": 0.95, "_returnSpeed*": 0.85, "_force*": 0.6,
               "_returnPercentForNextAttack": 0.6}
    c.notes = ("PICARETA (cavar): o golpe e o procedural do Knife; a mao desce e o cabo termina quase na horizontal com a picareta para BAIXO "
               "(_hitRots), a rotacao atrasada (_rotCurve) faz a cabeca cair no fim. A mao para 45 cm antes do alvo (_hitOffsetDist; a "
               "cabeca fica a ~49 cm da pegada). Idle novo muda a pose do r_IK: aplicar o bloco 'hands' em "
               "Item._handTransformsRight/_Left (_handPos/_handRot) no PREFAB, como no tridente.")
    c.preview = ["Idle", "Inspect"]
    return c


def golpe_clip(c):
    """Clipe SO de previa (nao vai para o .anim.json): simula o Melee do jogo entre o Idle e cada _hitRots."""
    m = c.melee
    P0 = c.clips["Idle"]["pose"](0.0)
    i_rik = P0.idx("r_IK")
    lp0, lr0, _ = P0.loc[i_rik]
    w0 = P0.world("r_IK")[:3, 3].copy()
    tgt = c.eye_h + np.asarray(m["_noTargetHitPos"], float)
    def curve(keys, x):
        k = np.asarray(keys, float)
        return float(np.interp(x, k[:, 0], k[:, 1]))
    def pose(t):
        side = 0 if t <= 1.0 else 1
        x = t if t <= 1.0 else t - 1.2
        x = min(max(x, 0.0), 1.0)
        P = P0.copy()
        q = A.q_slerp(lr0, unity_q(m["_hitRots"][side]), curve(m["_rotCurve"], x))
        P.set_local("r_IK", lr=q)
        Wm = P.world("r_IK").copy()
        Wm[:3, 3] = w0 + (tgt - w0) * curve(m["_moveForwardCurve"], x)
        P.set_world("r_IK", Wm)
        return P
    c.clip("Golpe", 2.2, pose, shots=[0.0, 0.35, 0.6, 0.8, 1.0, 1.2, 1.6, 1.85, 2.2], per_row=9,
           desc="Previa do golpe procedural do jogo (Melee): Idle -> _hitRots[0] (t 0..1) e Idle -> _hitRots[1] (t 1,2..2,2). A picareta tem de chegar com a ponta para BAIXO.")


# ================================================================== folha do modelo
def model_sheet():
    import temperos as TP
    TP.sheet("weapon_picareta", ref=["htfm:weapon_tridente"], ref_rz=0,
             views=[(0, 0), (0, 90), (18, -35), (90, 0)], px=1600)


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    steps = [a for a in args if a in ("models", "anims", "render")] or ["models", "anims", "render"]
    os.makedirs(PREV, exist_ok=True)
    if "models" in steps:
        w = picareta()
        objs = WV.build_objects(w)
        WV.export_weapon(w, objs)
        if "render" in steps:
            model_sheet()
    if "anims" in steps or "render" in steps:
        import anims_v2 as AV
        C.MAKERS[WID] = make_picareta                      # registra so neste processo (nao edita anims_v2_clips.py)
        ctx = AV.export_anims(WID)
        print(f"[picareta] hitRots {ctx.melee['_hitRots']} (twist {ctx.hit_twists}) hands {ctx.hands}")
        if "render" in steps:
            AV.PREV = PREV
            AV.TMP = os.environ.get("PICARETA_TMP", os.path.join(PREV, "_quadros"))
            os.makedirs(AV.TMP, exist_ok=True)
            golpe_clip(ctx)
            for name in ("Idle", "Inspect", "Golpe"):
                AV.render_clip(ctx, WID, name)


if __name__ == "__main__":
    main()
