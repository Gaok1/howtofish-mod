"""Conferencia do rig do Arco extraido por tools/export_rig_unitypy.py (blender/ref/rigs/rig_arqbesta.json):
reproduz poses dos clipes ORIGINAIS do Arco (Idle, Fire = puxada, Reload, Inspect) com a malha do Arco
(blender/ref/Bow.json) e as maos, e renderiza na camera real de primeira pessoa (FOV 90) + uma vista de fora.
Tambem imprime os eixos do osso Bow no espaco holder (para escolher a matriz projeto -> malha da besta).

  nix shell nixpkgs#blender -c blender --background --factory-startup --python-exit-code 1 --python blender/weapons/besta_rigcheck.py
Saida: build/previews/rig_besta_check.png (tira montada com HTF_SHEET_PY) e os quadros em build/previews/av2/rigchk_*.png
"""
import bpy, json, math, os, sys, subprocess
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(ROOT, "blender"))
import animlib as A
import anims_v2_render as V

PREV = os.path.join(ROOT, "build", "previews")
TMP = os.path.join(PREV, "av2")
REF = os.path.join(ROOT, "blender", "ref")
VENV_PY = os.environ.get("HTF_SHEET_PY", "python3")


def main():
    os.makedirs(TMP, exist_ok=True)
    rig = A.Rig(os.path.join(REF, "rigs", "rig_arqbesta.json"))
    bow = A.load_ref_skin(os.path.join(REF, "Bow.json"))
    B = rig.clip_pose("Idle", 0.0)
    eye = np.array(rig.tr[0]["lp"], float)
    # ---- eixos: direcao da flecha (Arrow +Y) e eixos do osso Bow no holder, na pose Idle
    Wa = B.world("Arrow"); Wb = B.world("Bow")
    fwd = A.vec(Wa, (0, 1, 0)); fwd /= np.linalg.norm(fwd)
    print("[rigchk] olho (holder) =", np.round(eye, 4))
    print("[rigchk] Arrow +Y (direcao da flecha) no holder =", np.round(fwd, 4), " origem Arrow =", np.round(Wa[:3, 3], 4), " FirePoint =", np.round(B.world("FirePoint")[:3, 3], 4))
    print("[rigchk] origem Bow =", np.round(Wb[:3, 3], 4), " String =", np.round(B.world("String")[:3, 3], 4), " BowUpper =", np.round(B.world("BowUpper")[:3, 3], 4), " BowLower =", np.round(B.world("BowLower")[:3, 3], 4))
    bp = np.array(bow.bp[bow.bones.index("Bow")])
    H = Wb @ bp @ np.diag([1.0, -1.0, 1.0, 1.0])          # malha (coords Blender) -> holder
    print("[rigchk] holder <- malha-blender (Bow):\n", np.round(H, 4))
    # permutacao com sinal: projeto +Y -> frente (flecha), +Z -> cima do holder (+Y), +X = o que sobra (mao esquerda)
    Hi = A.inv(H)[:3, :3]
    def snap(v):
        v = Hi @ np.asarray(v, float); i = int(np.argmax(np.abs(v))); out = np.zeros(3); out[i] = np.sign(v[i]); return out, v / np.linalg.norm(v)
    ey, ry = snap(fwd); ez, rz = snap((0, 1, 0)); ex = np.cross(ey, ez)
    print("[rigchk] M_PROJ (colunas = eixos de projeto x,y,z em coords da malha-blender):", ex.tolist(), ey.tolist(), ez.tolist(), " (exatos:", np.round(ry, 3), np.round(rz, 3), ")")
    # ---- conferencia rest x bindpose para os ossos do Arco
    for b in ("Bow", "Arrow", "String", "BowUpper", "BowLower", "l_IK", "r_IK"):
        bpb = np.array(bow.bp[bow.bones.index(b)])
        M = B.world(b) @ bpb      # holder <- malha
        print(f"[rigchk] {b:9s} world@bindpose: escala {np.round(np.linalg.norm(M[:3, :3], axis=0), 4)} origem {np.round(M[:3, 3], 4)}")
    hands = V.hands()
    for sk, nm in zip(hands, ("LeftHand", "RightHand")):
        for b in ("l_IK", "r_IK"):
            if b in sk.bones:
                M = B.world(b) @ np.array(sk.bp[sk.bones.index(b)])
                print(f"[rigchk] {nm} {b}: escala {np.round(np.linalg.norm(M[:3, :3], axis=0), 4)} origem {np.round(M[:3, 3], 4)}")
    # ---- renders
    st = V.Stage([bow])
    shots = [("Idle", 0.0), ("Fire", 0.5), ("Fire", 1.0), ("Reload", 0.25), ("Reload", 0.6), ("Inspect", 0.5)]
    rows = [{"label": "1a pessoa (camera real, FOV 90)", "cells": [], "h": 315}, {"label": "de fora (direita/frente)", "cells": []}]
    cell = (560, 420)
    for k, (state, t) in enumerate(shots):
        P = rig.clip_pose(state, t)
        st.pose(P)
        V.setup_render((cell[0], 315))
        V.camera(eye, eye + np.array([0, 0, 1.0]), 90.0, up=(0, 1, 0))
        bpy.context.scene.camera.data.clip_start = 0.005
        p0 = os.path.join(TMP, f"rigchk_{k}_fp.png"); V.render(p0)
        V.setup_render(cell)
        V.camera(eye + np.array([0.9, 0.1, 0.35]), eye + np.array([0.05, -0.1, 0.55]), 42.0, up=(0, 1, 0))
        p1 = os.path.join(TMP, f"rigchk_{k}_out.png"); V.render(p1)
        rows[0]["cells"].append({"img": p0, "cap": f"{state} t={t:.2f}s"}); rows[1]["cells"].append({"img": p1, "cap": ""})
    man = os.path.join(TMP, "man_rigchk.json")
    json.dump({"out": os.path.join(PREV, "rig_besta_check.png"), "title": "Rig do Arco (rig_arqbesta.json) reproduzido com a malha original do Arco", "subtitle": "Clipes originais do jogo amostrados a 30 qps pelo UnityPy; malha blender/ref/Bow.json + maos", "rows": rows, "cell": list(cell)}, open(man, "w"))
    subprocess.run([VENV_PY, os.path.join(HERE, "anims_v2_sheet.py"), man], check=True)


if __name__ == "__main__":
    main()
