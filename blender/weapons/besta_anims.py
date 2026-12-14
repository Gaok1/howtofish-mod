"""Clipes da Besta Baleeira (rig do ARCO do jogo: blender/ref/rigs/rig_arqbesta.json). Usado por besta.py.

O jogo (Bow.cs) toca: Idle (loop), Fire = CARGA (segurar o botao: o clipe fica congelado e o jogo esfrega
normalizedTime = carga 0..1; soltar = tiro -> o jogo toca Idle na hora e o C# esconde o virote e cria o projetil),
Reload (encaixa um virote novo) e Inspect. FireLast/ReloadLast nao existem no Arco (_hasLastFireAnim = 0).

Referencial de projeto da arma (besta.py): +Y frente, +Z cima, +X direita, origem no punho da mao direita.
"""
import json, math, os
import numpy as np
import animlib as A
from animlib import T, R, Rpiv, K, inv, pt, vec, blend, smooth, decomp, trs
import anims_v2_clips as C
from anims_v2_clips import gun_xf, seq, track, sway, AWAY_E, FINGERS
import besta as BM

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
C.M_PROJ["Bow"] = np.array(BM.M_BOW, float)       # registro em tempo de execucao: projeto -> malha do Arco


def unit(m):
    p, q, s = decomp(m)
    return trs(p, q)


def sniper_rhand():
    """Mao direita do rifle do jogo (rig do arpao, Idle): frame do r_IK relativo ao ponto do punho (projeto do arpao)
    + rotacoes locais dos dedos direitos (empunhadura de punho de pistola)."""
    ref = json.load(open(os.path.join(ROOT, "blender", "ref", "Sniperrifle.json"), encoding="utf-8"))
    ca = C.Ctx("arpao", "Sniperrifle", "arqarpao", "", ["Gun", "Bolt", "Mag", "MagRelease", "Trigger"],
               gun_bindpose=ref["bindposes"][ref["bones"].index("Gun")])
    W = ca.iPH @ ca.B.world("r_IK")                      # frame completo (iPH e uma reflexao: NAO tirar com unit())
    rel = T(-np.array((0.0, -0.215, -0.085))) @ W
    fingers = {f"r_{f}": ca.B.loc[ca.B.idx(f"r_{f}")][1].copy() for f in FINGERS}
    return rel, fingers


def make_besta():
    k = BM.K
    c = C.Ctx("besta", "Bow", "arqbesta", "Besta Baleeira", ["Bow", "Arrow", "String", "BowUpper", "BowLower"], gun="Bow")
    c.scale_bones = ["Arrow"]
    c.preview = ["Idle", "Fire", "FireLast", "Reload", "Inspect"]
    AH, FP = BM.bow_frame()
    y_nock = FP[1] - k["bolt_len"]
    OFF = np.array([-AH[0], k["string_rest"][1] - y_nock, k["ZB"] - AH[2]])     # casa do osso -> virote em repouso (nock na corda)
    piv = np.array(k["grip"], float)
    AXLE = np.array(k["axle"], float); KNOB = np.array(k["knob"], float); PEND = np.array(k["pendant"], float)
    SR = np.array(k["string_rest"], float)
    rel_r, rfing = sniper_rhand()
    R_SEAT = T(0.004, 0.004, -0.006)                      # ajuste fino da palma direita no punho de osso
    # poses da arma na CAMERA REAL (x direita, y cima, z frente, metros a partir do olho); virote sempre paralelo ao olhar
    # (AimConverge.cs do mod reaponta o FirePoint para o centro da tela, entao uns poucos graus de guinada/inclinacao sao aceitaveis)
    IDLEM = c.cam_pose((0.24, -0.25, 0.18), (-0.14, 0.06, 1.0), (-0.50, 0.87, 0.0), piv)      # perto, embaixo/direita, topo tombado p/ o olho: trilho e peixe a vista
    CHARGEM = c.cam_pose((0.25, -0.29, 0.36), (-0.08, 0.06, 1.0), (0.0, 1.0, 0.0), piv)        # mais baixa: a mao na manivela fica embaixo/direita, peixe e arco acima dela
    away = lambda e: e.hand(space="e", **AWAY_E)
    LH = np.array(k["left_hand"], float)
    idleL = lambda e: e.hand(LH + [-0.016, 0, -0.004], (0.92, 0.12, 0.38), (0.45, 0.0, 0.89))
    # virote na mao esquerda (pega o bloco de gelo pelo lado esquerdo)
    off_bolt = c.grip_off((AH[0] - 0.050, y_nock + 0.215, AH[2] + 0.006), (0.25, 0.0, -1.0), (1.0, 0.0, 0.05))

    def knob_at(angle):
        return pt(Rpiv("x", angle, AXLE), KNOB)

    def base(v, d=0.0, crank=0.0, pend=(0.0, 0.0), bolt=True):
        e = c.env(v if np.ndim(v) == 2 else gun_xf(v, piv))
        e.part("String", T(0, -d, 0))                                       # antes dos filhos (BowUpper/BowLower)
        e.part("BowUpper", Rpiv("x", crank, AXLE))
        e.part("BowLower", Rpiv("x", pend[0], PEND) @ Rpiv("y", pend[1], PEND))
        if bolt:
            e.part("Arrow", T(OFF) @ T(0, -d, 0))
        else:
            e.hide("Arrow")
        e.rhand(unit(e.G @ T(piv) @ R_SEAT @ rel_r))
        for f, q in rfing.items():
            e.P.set_local(f, lr=q)
        return e

    def pend_sway(t, period, amp, phase=0.0):
        w = 2 * math.pi * t / period
        return (amp * math.sin(w + phase), 0.6 * amp * math.sin(0.7 * w + 1.1 + phase))

    # ---------------------------------------------------------------- Idle: baixo, levemente tombado p/ a camera, respiracao
    def idle(t):
        e = base(IDLEM @ gun_xf(sway(t, 3.2, [0.0012, 0, 0.0025, 0.35, 0.25, 0.5]), piv), pend=pend_sway(t, 3.2, 4.0))
        e.lhand(idleL(e))
        e.fingers(1.0)
        return e.P
    c.clip("Idle", 3.2, idle, loop=True, skip={"Arrow": ("ls",)},
           desc="Corda desarmada (para a frente) com o virote encaixado no trilho; o C# esconde o virote no tiro. Sem chave de escala do virote.")

    # ---------------------------------------------------------------- Fire = CARGA (normalizedTime = carga): a mao esquerda gira o sarilho
    T_GRAB = 0.18

    def fire(t):
        v = seq(t, [(0, IDLEM), (T_GRAB, CHARGEM), (1.0, CHARGEM)])
        p = float(K(t, [(T_GRAB, 0.0), (1.0, 1.0, "l")]))
        d = k["stroke"] * p
        crank = 900.0 * p                                                   # 2,5 voltas do sarilho
        j = 0.8 * math.sin(2 * math.pi * 2.5 * p)                            # solavanco da catraca
        e = base(v @ gun_xf([0, 0, 0, 0, 0, j], piv), d, crank, pend=(6.0 * math.sin(2 * math.pi * p * 2.5 + 1.0) * p, 2.0 * p))
        hp = knob_at(crank)
        oncrank = lambda e: e.hand(hp + np.array([-0.014, 0.0, 0.0]), (0.0, -0.30, 1.0), (1.0, 0.0, 0.10))   # pega por baixo: pulso abaixo do punho
        e.lhand(track(t, [(0, idleL), (T_GRAB, oncrank), (1.0, oncrank)], e))
        e.fingers(float(K(t, [(0, 1.0), (0.06, 0.45), (T_GRAB, 1.15), (1.0, 1.15)])))
        e.P.scale("Arrow", 1.0)                                              # com municao o virote esta sempre a vista
        return e.P
    PROFILE = {"label": "Perfil (lado da manivela)", "eye": (-2.2, 0.08, 0.16), "tgt": (0, 0.14, 0.04), "gun": True, "ortho": 0.86}
    c.clip("Fire", 1.0, fire, shots=[0, 0.07, T_GRAB, 0.30, 0.50, 0.70, 0.85, 1.0], per_row=4, views=[PROFILE, c.views[1]], sounds=[],
           desc="CARGA (o jogo esfrega normalizedTime com a carga): a besta desce um pouco, a mao esquerda pega a manivela em 0,18 s e da 2,5 voltas; "
                "a CORDA e o virote recuam 28 cm ate a noz (metades da corda esticam pelos pesos). Sem sons: com pente de 1 o jogo toca _fireLastAudioSeq no tiro.")

    # ---------------------------------------------------------------- FireLast = TIRO (o C# troca o Idle de Bow.PlayShotAnimation por este clipe):
    # a corda estala para a frente e LANCA o peixe (o virote some no quadro 0: o projetil proj_besta nasce no FirePoint = bico), coice, sarilho desenrola
    LEN_S = 0.45

    def shot(t):
        kick = K(t, [(0, [0] * 6), (0.04, [0.004, -0.028, 0.016, 7.0, -1.0, -4.0], "o"), (0.14, [0.002, -0.014, 0.010, 4.0, 0, -2.0]), (0.32, [0] * 6)])
        v = seq(t, [(0, CHARGEM), (0.10, CHARGEM), (LEN_S, IDLEM)]) @ gun_xf(kick, piv)
        d = float(K(t, [(0, k["stroke"]), (0.05, -0.022, "l"), (0.10, 0.014), (0.15, -0.007), (0.21, 0.003), (0.30, 0.0)]))     # corda estala e vibra
        crank = 900.0 - 900.0 * (1.0 - (1.0 - float(K(t, [(0.0, 0), (0.30, 1, "l")]))) ** 2.2)
        e = base(v, d, crank, pend=(float(K(t, [(0, 0), (0.08, 16), (0.2, -12), (0.32, 7), (LEN_S, -2)])), float(K(t, [(0, 0), (0.12, 6), (0.3, -4), (LEN_S, 0)]))), bolt=False)
        hp = knob_at(900.0)
        release = lambda e: e.hand(hp + np.array([-0.030, 0.015, -0.025]), (0.0, -0.30, 1.0), (1.0, 0.0, 0.10))
        held = lambda e: e.hand(hp + np.array([-0.014, 0.0, 0.0]), (0.0, -0.30, 1.0), (1.0, 0.0, 0.10))
        e.lhand(track(t, [(0, held), (0.03, held), (0.12, release), (LEN_S, idleL)], e))
        e.fingers(float(K(t, [(0, 1.15), (0.05, 0.4), (0.3, 0.5), (LEN_S, 1.0)])))
        return e.P
    c.clip("FireLast", LEN_S, shot, shots=[0, 0.033, 0.067, 0.10, 0.15, 0.25, 0.35, LEN_S], per_row=4, views=[PROFILE, c.views[1]],
           sounds=[{"t": 0.0, "name": "besta_tiro", "vol": 1.0}, {"t": 0.02, "name": "gelo_estalos", "vol": 0.35}, {"t": 0.10, "name": "arpao_manivela", "vol": 0.35}],
           desc="TIRO: a corda volta da noz ate o repouso em 0,05 s (passa um pouco e vibra), o virote some no quadro 0 (escala 0; o projetil nasce no bico), "
                "coice de 7 graus, o sarilho desenrola 2,5 voltas, a mao esquerda solta a manivela e volta ao fuste. Sons = _fireLastAudioSeq.")

    # ---------------------------------------------------------------- Reload: virote novo entra pela esquerda e assenta no trilho
    PRES = c.cam_pose((0.03, -0.12, 0.40), (-0.62, 0.20, 0.76), (-0.42, 0.90, 0.10), (0, SR[1], k["ZB"]))   # trilho atravessado na tela: o peixe deita de lado p/ a camera
    T_TAKE, T_ABOVE, T_SEAT, T_PAT, T_PAT2, T_BACK, LEN_R = 0.55, 1.02, 1.20, 1.38, 1.50, 1.70, 2.30
    carry = lambda e: e.gf(T(-0.16, -0.06, -0.09) @ Rpiv("z", -25, SR) @ Rpiv("x", 12, SR) @ T(OFF)) @ off_bolt
    above = lambda e: e.gf(T(-0.030, 0.0, 0.065) @ Rpiv("z", -6, SR) @ T(OFF)) @ off_bolt
    seated = lambda e: e.gf(T(OFF)) @ off_bolt
    pat = lambda e: e.hand((-0.018, SR[1] + 0.075, k["ZB"] + 0.062), (0.75, 0.55, 0.0), (0.1, 0.0, -1.0))
    pat2 = lambda e: e.hand((-0.018, SR[1] + 0.075, k["ZB"] + 0.045), (0.75, 0.55, 0.0), (0.1, 0.0, -1.0))

    def reload(t):
        jolt = K(t, [(T_SEAT - 0.02, [0] * 6), (T_SEAT + 0.05, [0, -0.010, -0.006, -2.0, 0, 0], "o"), (T_SEAT + 0.20, [0] * 6)])
        v = seq(t, [(0, IDLEM), (0.38, PRES), (T_BACK, PRES), (LEN_R, IDLEM)]) @ gun_xf(jolt, SR)
        swing = (float(K(t, [(0, 0), (0.38, -10), (T_SEAT, 6), (T_SEAT + 0.3, -7), (T_SEAT + 0.6, 4), (LEN_R, 0)])), float(K(t, [(0, 0), (0.5, 5), (1.3, -4), (LEN_R, 0)])))
        e = base(v, pend=swing, bolt=False)
        lh = track(t, [(0.0, idleL), (0.08, idleL), (0.34, away), (T_TAKE, away), (T_ABOVE, above), (T_SEAT, seated, "o"), (T_SEAT + 0.06, seated),
                       (T_PAT, pat), (T_PAT2, pat2, "i"), (T_PAT2 + 0.12, pat), (T_BACK + 0.05, away), (LEN_R, idleL)], e)
        e.lhand(lh)
        e.fingers(float(K(t, [(0, 1.0), (0.3, 0.45), (T_TAKE - 0.05, 0.45), (T_TAKE, 1.1), (T_SEAT, 1.1), (T_SEAT + 0.12, 0.35), (T_PAT, 0.25), (T_BACK, 0.4), (LEN_R, 1.0)])))
        if t < T_TAKE:
            e.hide("Arrow")
        elif t < T_SEAT:
            e.P.scale("Arrow", 1.0)
            e.part_f("Arrow", e.unit("l_IK") @ inv(off_bolt))
        else:
            e.P.scale("Arrow", 1.0)
            e.part("Arrow", T(OFF))
        return e.P
    c.clip("Reload", LEN_R, reload, shots=[0, 0.38, T_TAKE, 0.80, T_ABOVE, T_SEAT, T_PAT2, 1.85, 2.05, LEN_R], per_row=5,
           views=[c.view_out((0.70, 0.30, -0.25), (-0.05, -0.02, 0.40), 44), c.views[1]],
           events=[{"t": T_TAKE, "name": "take"}, {"t": T_SEAT, "name": "chamber"}],
           sounds=[{"t": T_TAKE, "name": "espada_equip", "vol": 0.5}, {"t": T_SEAT, "name": "arpao_recarga_a", "vol": 0.8}, {"t": T_SEAT + 0.02, "name": "gelo_quebra", "vol": 0.35},
                   {"t": T_PAT2, "name": "coruja_asas", "vol": 0.45}],
           desc="Trilho virado p/ a camera; a mao esquerda some pela esquerda, volta com o PEIXE congelado (0,55 s), pousa no trilho com o nock na corda (1,20 s), "
                "da um tapinha nas penas (1,50 s) e volta ao fuste. Escala do virote: 0 ate 0,55 s, 1 depois.")

    # ---------------------------------------------------------------- Inspect: mostra o sarilho (gira livre), depois a cara do peixe
    SHOW1 = c.cam_pose((0.06, -0.10, 0.46), (0.62, 0.18, 0.76), (-0.30, 0.92, 0.0), (0, -0.12, 0.09))
    SHOW2 = c.cam_pose((-0.06, -0.01, 0.36), (-0.88, 0.12, 0.46), (0.20, 0.95, 0.0), (0, SR[1] + 0.33, k["ZB"]))
    T_FLICK = 0.62

    def inspect(t):
        v = seq(t, [(0, IDLEM), (0.5, SHOW1), (1.55, SHOW1), (2.05, SHOW2), (2.55, SHOW2), (3.2, IDLEM)])
        spin = -400.0 * (1 - (1 - float(K(t, [(T_FLICK, 0), (1.75, 1, "l")]))) ** 3)
        e = base(v, crank=spin, pend=(float(K(t, [(0, 0), (0.5, -12), (1.0, 8), (1.5, -5), (2.05, 14), (2.5, -8), (2.9, 4), (3.2, 0)])), float(K(t, [(0, 0), (0.7, 6), (1.6, -5), (2.4, 3), (3.2, 0)]))))
        hp = knob_at(0.0)
        flick0 = lambda e: e.hand(hp + np.array([-0.014, 0.0, 0.0]), (0.0, -0.30, 1.0), (1.0, 0.0, 0.10))
        flick1 = lambda e: e.hand(knob_at(-70.0) + np.array([-0.02, 0.01, 0.02]), (0.0, -0.30, 1.0), (1.0, 0.0, 0.10))
        wait = lambda e: e.hand(space="e", palm=(-0.22, -0.42, 0.34), fingers=(0.4, 0.3, 1.0), normal=(0.6, 0.8, 0.0))
        e.lhand(track(t, [(0, idleL), (0.42, flick0), (T_FLICK, flick0), (T_FLICK + 0.10, flick1, "o"), (0.95, wait), (2.6, wait), (3.2, idleL)], e))
        e.fingers(float(K(t, [(0, 1.0), (0.42, 0.9), (T_FLICK, 0.9), (0.95, 0.35), (2.6, 0.35), (3.2, 1.0)])))
        return e.P
    c.clip("Inspect", 3.2, inspect, shots=[0, 0.5, T_FLICK, 0.80, 1.2, 1.55, 2.05, 2.3, 2.7, 3.2], per_row=5, skip={"Arrow": ("ls",)},
           views=[c.view_out((0.35, 0.30, -0.30), (-0.02, -0.04, 0.42), 46), c.views[1]],
           sounds=[{"t": T_FLICK, "name": "arpao_manivela", "vol": 0.6}, {"t": 2.1, "name": "coruja_pio", "vol": 0.7}, {"t": 2.35, "name": "gelo_estalos", "vol": 0.3}],
           desc="Vira o lado esquerdo p/ a camera, da um tapa na manivela (sarilho gira livre e para), depois traz a cara do peixe-espada perto do rosto (a coruja pia).")

    # bloco 'hands' (pose Idle das maos, caso o C# queira aplicar em Item._handTransforms*)
    P0 = idle(0.0)
    c.hands = {h: {"lp": [round(float(x), 5) for x in P0.loc[P0.idx(h)][0]], "lr": [round(float(x), 5) for x in P0.loc[P0.idx(h)][1]], "euler": C.unity_euler(A.q_mat(P0.loc[P0.idx(h)][1]))}
               for h in ("r_IK", "l_IK")}
    c.notes = ("Rig do ARCO (Bow). Ossos: Bow = corpo, Arrow = VIROTE (parte weapon_besta_virote; o C# esconde no tiro e o Reload devolve com escala 1 em 0,55 s), "
               "String = centro da corda (translada -Y na carga; metades da corda/corda do sarilho/pontas dos bracos tem pesos misturados Bow+String), "
               "BowUpper = SARILHO (gira em X em torno de axle), BowLower = penduricalho. Fire = clipe de CARGA (Bow.cs esfrega normalizedTime); "
               "o tiro em si e o jogo tocando Idle (corda volta na hora). ATENCAO: 'Bow' e 'Arrow' existem 2x no prefab do Arco (suportes de renderer antes dos ossos em Rig/): "
               "o C# deve resolver os ossos por caminho (Rig/Bow, Rig/Arrow) e nao pelo primeiro nome.")
    return c
