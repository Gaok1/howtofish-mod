"""As animacoes proprias das 6 armas (dados). numpy puro: importavel no venv e no Blender.

Tudo e escrito no REFERENCIAL DE PROJETO da arma (o mesmo de weapons_v2.py: metros, +Y = frente/cano, +Z = cima,
+X = direita) e convertido para o espaco "holder" do jogo pela matriz PH (projeto -> holder na pose Idle do jogo):
    PH = world(Gun, Idle do jogo) @ bindpose(Gun) @ (x,-y,z) @ M_<base>
Movimento da arma = Dp (rigido, no referencial de projeto). Uma peca presa na arma com movimento proprio Mp:
    world(osso) = PH @ Dp @ Mp @ PH^-1 @ world(osso, Idle do jogo)
Mao esquerda: matriz do osso l_IK montada por (ponto da palma, direcao dos dedos, normal da palma).
"""
import json, math, os
import numpy as np
import animlib as A
from animlib import T, R, Rpiv, K, inv, pt, vec, blend, smooth, decomp, trs, frame

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
RIGS = os.path.join(ROOT, "blender", "ref", "rigs")
ORDER = ["canhao_mao", "garrucha", "arpao", "escopeta_glacial", "tridente", "espada_peixe"]

M_PROJ = {"Knife": np.array([[-1, 0, 0, 0], [0, 0, 1, 0], [0, 1, 0, 0], [0, 0, 0, 1.0]]),
          "Pistol": np.diag([1 / 0.03, 1 / 0.03, 1 / 0.03, 1.0]),
          "Shotgun": np.array([[0, -1, 0, 0], [1, 0, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1.0]]),
          "Sniperrifle": np.eye(4)}
FINGERS = [f"{f}_{j}" for f in ("thumb", "index", "middle", "ring", "pinky") for j in ("low", "mid", "tip")]
PALM = np.array([0.2, 3.2, 0.9])       # centro da palma no espaco local do osso IK (unidades do rig)
FOV_GAME = 90.0   # FOV vertical da camera do jogo (calibrado nas fotos reais: build/fotos/anims, sobreposicao com anims_v2_calib.py)

CANHAO = {"ZC": -0.005, "ball_home": (0, 0.100, -0.005), "ram_home": (0, 0.020, -0.005), "grip": (0, -0.100, -0.058),
          "muzzle": (0, 0.302, -0.005), "fuse": (0, 0.052, 0.0275)}
GARRUCHA = {"ZB": 0.0225, "cock_deg": 38.0, "cock_piv": (0, -0.0534, 0.0153), "friz_piv": (0, -0.0125, 0.0415),
            "rod_home": (0, 0.0, -0.0150), "cart_home": (0, 0.050, 0.0225), "grip": (0, -0.044, -0.055), "muzzle": (0, 0.134, 0.0225)}

_open = None


def open_fingers():
    """Rotacoes locais dos dedos com a mao ABERTA (pose de bind = repouso da mao esquerda no rig da faca)."""
    global _open
    if _open is None:
        r = A.Rig(os.path.join(RIGS, "rig_arqtridente.json")).rest()
        _open = {f"l_{f}": r.loc[r.idx(f"l_{f}")][1].copy() for f in FINGERS}
    return _open


def gun_xf(v, piv):
    """v = [tx, ty, tz, pitch, yaw, roll] (m, graus) no referencial de projeto; pitch+ = boca sobe; yaw+ = boca p/ esquerda;
    roll+ = topo tomba p/ direita. Gira em torno de piv."""
    tx, ty, tz, pitch, yaw, roll = [float(x) for x in v]
    return T(tx, ty, tz) @ Rpiv("z", yaw, piv) @ Rpiv("x", pitch, piv) @ Rpiv("y", roll, piv)


class Ctx:
    def __init__(self, wid, base, rigname, title, wbones, gun="Gun", extra_bones=(), gun_bindpose=None):
        self.wid, self.base, self.title, self.gun = wid, base, title, gun
        self.rig = A.Rig(os.path.join(RIGS, f"rig_{rigname}.json"))
        self.B = self.rig.clip_pose("Idle", 0.0)
        if gun_bindpose is None:
            with open(os.path.join(ROOT, "assets", "models", f"weapon_{wid}.htfm"), encoding="utf-8") as f:
                gun_bindpose = json.load(f)["bindposes"][gun]
        bp = np.array(gun_bindpose, float).reshape(4, 4)
        self.PH = self.B.world(gun) @ bp @ np.diag([1.0, -1.0, 1.0, 1.0]) @ M_PROJ[base]
        self.iPH = inv(self.PH)
        self.s = float(decomp(self.PH)[2][1])                 # escala projeto -> holder
        self.hs = float(abs(decomp(self.B.world("l_IK"))[2][1]))   # 1 unidade do osso da mao em metros (holder)
        self.wbones = list(wbones)
        self.bones = list(extra_bones) + self.wbones + ["l_IK", "r_IK"] + [f"{s}_{f}" for s in "lr" for f in FINGERS]
        self.scale_bones, self.hide, self.notes, self.melee, self.hands = [], [], "", None, None
        self.clips, self.preview = {}, ["Reload", "Fire", "Inspect"]
        self.grip_l = {f"l_{f}": self.B.loc[self.B.idx(f"l_{f}")][1].copy() for f in FINGERS}
        # CAMERA REAL (medida no jogo): o olho fica na ORIGEM da raiz animada (ex.: SniperrifleAnimated) olhando o +Z dela;
        # no espaco holder isso e o localPosition da raiz. FOV vertical 90 graus, tela 16:9.
        self.eye_h = np.array(self.rig.tr[0]["lp"], float)
        e = pt(self.iPH, self.eye_h)
        self.eye = e
        self.views = [{"label": "3/4 (de fora)", "eye": (0.62, -0.42, 0.30), "tgt": (0.0, 0.08, 0.02), "fov": 38},
                      {"label": "1a pessoa (camera real do jogo, FOV 90)", "eye": tuple(e), "tgt": tuple(pt(self.iPH, self.eye_h + np.array([0, 0, 1.0]))), "fov": FOV_GAME, "game": True}]

    def cam_pose(self, muzzle_cam, d, top, muzzle):
        """Dp (projeto) que poe a BOCA da arma no ponto muzzle_cam (coordenadas da camera real: x direita, y cima, z frente,
        metros a partir do olho), com o cano apontando em d e o lado de cima da arma virado para 'top'."""
        y = np.asarray(d, float); y = y / np.linalg.norm(y)
        z = np.asarray(top, float); z = z - y * float(np.dot(z, y)); z = z / np.linalg.norm(z)
        sgn = 1.0 if np.linalg.det(self.PH[:3, :3]) > 0 else -1.0
        x = sgn * np.cross(y, z)
        F = np.eye(4)
        F[:3, 0], F[:3, 1], F[:3, 2], F[:3, 3] = x * self.s, y * self.s, z * self.s, self.eye_h + np.asarray(muzzle_cam, float)
        return self.iPH @ F @ inv(self.PH @ T(muzzle)) @ self.PH

    def view_out(self, eye_cam, tgt_cam, fov=40):
        """Vista de fora, dada em coordenadas da camera real."""
        return {"label": "3/4 (de fora)", "eye": tuple(pt(self.iPH, self.eye_h + np.asarray(eye_cam, float))),
                "tgt": tuple(pt(self.iPH, self.eye_h + np.asarray(tgt_cam, float))), "fov": fov}

    def clip(self, name, length, pose, **kw):
        self.clips[name] = dict(length=length, pose=pose, **kw)

    def env(self, Dp=None):
        return Env(self, np.eye(4) if Dp is None else Dp)

    def grip_off(self, point, fingers, normal, home=(0, 0, 0)):
        """Deslocamento fixo mao<-peca: a mao esquerda pega a peca (na casa) no ponto 'point' (projeto)."""
        e = self.env()
        return inv(self.PH @ T(home)) @ e.hand(point, fingers, normal)


class Env:
    """Um quadro em construcao."""

    def __init__(self, ctx, Dp):
        self.c, self.Dp = ctx, Dp
        self.P = ctx.B.copy()
        self.G = ctx.PH @ Dp
        self.A = self.G @ ctx.iPH
        B = ctx.B
        self.P.set_world(ctx.gun, self.A @ B.world(ctx.gun))
        for b in ctx.wbones:
            if b != ctx.gun:
                self.P.set_world(b, self.A @ B.world(b))
        for h in ("l_IK", "r_IK"):
            self.P.set_world(h, self.A @ B.world(h))

    # ---- pecas
    def part(self, bone, Mp):
        """Peca presa na arma com movimento proprio Mp (projeto)."""
        self.P.set_world(bone, self.G @ Mp @ self.c.iPH @ self.c.B.world(bone))

    def part_f(self, bone, F, home=(0, 0, 0)):
        """Peca solta: F = referencial da peca no holder (eixos do projeto, escala de PH); home = ponto de origem dela."""
        self.P.set_world(bone, F @ inv(self.c.PH @ T(home)) @ self.c.B.world(bone))

    def gf(self, Mp=None, home=(0, 0, 0)):
        """Referencial (holder) de uma peca presa na arma: G @ Mp @ T(home)."""
        return self.G @ (np.eye(4) if Mp is None else Mp) @ T(home)

    def hide(self, bone, s=0.0):
        self.P.scale(bone, s * self.c.B.loc[self.c.B.idx(bone)][2][0] if s else 0.0)

    # ---- maos
    def hand(self, palm, fingers, normal, space="g", side="l"):
        """Matriz (escala 1) do osso IK: palma no ponto 'palm', dedos apontando 'fingers', palma virada p/ 'normal'.
        space 'g' = coordenadas de projeto que acompanham a arma; 'c' = fixas na camera (arma na pose Idle do jogo)."""
        if space == "e":          # coordenadas da camera real (olho na origem)
            p = self.c.eye_h + np.asarray(palm, float); y = np.asarray(fingers, float); z = np.asarray(normal, float)
        else:
            M = self.G if space == "g" else self.c.PH
            p = pt(M, palm); y = vec(M, fingers); z = vec(M, normal)
        f = frame(p, y=y, z=z)
        if side == "r":
            f[:3, 0] = -f[:3, 0]; f[:3, 2] = -f[:3, 2]
        off = PALM * self.c.hs
        f[:3, 3] = p - f[:3, :3] @ off
        return f

    def unit(self, bone):
        p, q, s = decomp(self.P.world(bone))
        return trs(p, q)

    def lhand(self, M):
        self.P.set_world("l_IK", M)

    def rhand(self, M):
        self.P.set_world("r_IK", M)

    def idle_hand(self, side="l"):
        p, q, s = decomp(self.A @ self.c.B.world(f"{side}_IK"))
        return trs(p, q)

    def fingers(self, g, side="l", only=None):
        """g = 0 mao aberta ... 1 pegada do Idle do jogo (pode passar de 1 = mais fechada). g pode ser dict por dedo."""
        op = open_fingers()
        for f in FINGERS:
            fin = f.split("_")[0]
            if only and fin not in only:
                continue
            gg = g.get(fin, g.get("all", 1.0)) if isinstance(g, dict) else g
            a = op["l_" + f]; b = self.c.grip_l["l_" + f]
            if side == "l":
                self.P.set_local("l_" + f, lr=A.q_slerp(a, b, gg))

    def curl(self, bone, deg, axis=(1, 0, 0)):
        self.P.rot_local(bone, axis, deg)


def track(t, keys, env):
    """keys = [(tempo, fn(env)->matriz[, ease])]: mistura as duas chaves vizinhas, cada uma avaliada no quadro atual."""
    if t <= keys[0][0]:
        return keys[0][1](env)
    for i in range(1, len(keys)):
        if t <= keys[i][0]:
            e = keys[i][2] if len(keys[i]) > 2 else "s"
            x = (t - keys[i - 1][0]) / max(1e-9, keys[i][0] - keys[i - 1][0])
            x = smooth(x) if e == "s" else (x * x if e == "i" else (1 - (1 - x) ** 2 if e == "o" else x))
            return blend(keys[i - 1][1](env), keys[i][1](env), x)
    return keys[-1][1](env)


def seq(t, keys):
    """Mistura poses rigidas da arma: keys = [(tempo, Dp[, ease])]."""
    return track(t, [(k[0], (lambda e, m=k[1]: m)) + tuple(k[2:]) for k in keys], None)


AWAY_E = dict(palm=(-0.30, -0.55, 0.30), fingers=(0.3, 0.3, 1.0), normal=(0.6, 0.8, 0.0))     # mao esquerda fora da tela (embaixo, a esquerda)


def sway(t, period, amp):
    """Balanco de respiracao (loop perfeito em 'period')."""
    w = 2 * math.pi * t / period
    return np.array(amp, float) * np.array([math.sin(w), math.sin(w), math.sin(w + 1.3), math.sin(w + 0.6), math.sin(w + 2.1), math.sin(w + 0.9)])


# ====================================================================================================== CANHAO DE MAO
def make_canhao():
    c = Ctx("canhao_mao", "Shotgun", "arqcanhaomao", "Canhão de Mão", ["Gun", "Barrels", "Latch", "ShellL", "ShellR"])
    c.scale_bones = ["Latch", "ShellL", "ShellR"]
    k = CANHAO
    piv = k["grip"]
    IDLE = np.array([0.0, -0.015, -0.040, -3.0, 2.0, -7.0])          # mais baixo, cano pesado caindo, tombado p/ dentro
    UP = np.array([-0.085, -0.03, -0.120, 50.0, 4.0, 10.0])          # boca para cima, perto do centro da tela
    AX = np.array([0, 1.0, 0])
    BALL_R = 0.0205
    off_ball = c.grip_off(np.array(k["ball_home"]) + np.array([-(BALL_R + 0.012), 0.0, 0.0]), (0.3, 0, -1), (1, 0, 0.15), k["ball_home"])   # bala na ponta dos dedos, mao pelo lado esquerdo
    RGRIP = k["ram_home"][1] + 0.192
    off_ram = c.grip_off((-0.012, RGRIP, k["ZC"]), (0.25, 0, -1), (1, 0, 0), k["ram_home"])
    # pose de carga para a CAMERA REAL: canhao em pe na frente do rosto, boca perto e vista de lado
    LOADM = c.cam_pose((-0.03, 0.04, 0.31), (-0.50, 0.80, 0.20), (0.35, 0.1, -1.0), k["muzzle"])
    IDLEM = gun_xf(IDLE, piv)

    def base_env(t, v, fuse=1.0, ball=True):
        e = c.env(v if np.ndim(v) == 2 else gun_xf(v, piv))
        e.hide("ShellR")                      # soquete: so aparece na recarga
        if fuse != 1.0:
            e.part("Latch", T(0, 0, -0.030 * (1 - fuse)))
            e.P.scale("Latch", fuse * 1.0)
        if not ball:
            e.hide("ShellL")
        return e

    def idle(t):
        return base_env(t, IDLE + sway(t, 3.2, [0.001, 0, 0.0025, 0.5, 0.25, 0.4])).P

    c.clip("Idle", 3.2, idle, loop=True, skip={"Latch": ("ls",), "ShellL": ("ls",)},
           desc="Segurado baixo e pesado, cano caindo; respiração lenta. Pavio/bala não têm escala aqui (estado fica como o último clipe deixou).")

    # ---------------- Fire: coice enorme para cima/tras
    def fire(last):
        def f(t):
            kick = K(t, [(0, [0, 0, 0, 0, 0, 0]), (0.07, [0.012, -0.115, 0.050, 34, -3, 9], "o"), (0.20, [0.008, -0.085, 0.060, 27, -2, 6]),
                         (0.55, [0, -0.01, -0.012, -3.5, 0, -1]), (0.80, [0, 0, 0, 0, 0, 0])])
            fuse = 0.0 if last else float(K(t, [(0, 1), (0.04, 0, "l"), (0.50, 0), (0.62, 1.25, "o"), (0.72, 1.0)]))
            if last:
                fuse = float(K(t, [(0, 1), (0.04, 0, "l")]))
            e = base_env(t, IDLE + kick, fuse=fuse, ball=(not last and t > 0.5))
            g = float(K(t, [(0, 1), (0.07, 1.25), (0.5, 1)]))
            e.fingers(g)
            return e.P
        return f
    snd_fire = [{"t": 0.0, "name": "canhao_tiro2", "vol": 1.0}]
    c.clip("Fire", 0.80, fire(False), sounds=snd_fire + [{"t": 0.50, "name": "canhao_pavio", "vol": 0.5}],
           shots=[0, 0.033, 0.07, 0.133, 0.2, 0.4, 0.8],
           desc="Coice: cano sobe 34° e recua 11 cm em 2 quadros; pavio some no disparo e reacende no fim (se ainda houver munição).")
    c.clip("FireLast", 0.80, fire(True), sounds=snd_fire, desc="Igual ao Fire, mas o pavio fica apagado e a bala não volta (espera a recarga).")

    # ---------------- Reload: bala pela BOCA + soquete + reacende o pavio
    def reload(t):
        j = K(t, [(0, [0] * 6), (2.02, [0] * 6), (2.10, [0, -0.016, 0, -2.0, 0, 0], "o"), (2.24, [0] * 6), (2.36, [0] * 6), (2.44, [0, -0.020, 0, -2.5, 0, 0], "o"), (2.60, [0] * 6)])
        v = seq(t, [(0, IDLEM), (0.45, LOADM), (2.95, LOADM), (3.40, IDLEM)]) @ gun_xf(j, k["muzzle"])
        fuse = float(K(t, [(0, 0), (3.12, 0), (3.22, 1.3, "o"), (3.34, 1.0)]))
        e = base_env(t, v, fuse=fuse)
        away = lambda e: e.hand(space="e", **AWAY_E)
        # soquete: s = quanto ele esta para fora ao longo do cano
        s = float(K(t, [(1.60, 0.34), (1.92, 0.305), (2.06, 0.135, "i"), (2.22, 0.235), (2.40, 0.120, "i"), (2.62, 0.32), (2.80, 0.36)]))
        ramF = e.gf(T(0, s, 0), k["ram_home"])
        over = lambda e: e.gf(T(0, k["muzzle"][1] - k["ball_home"][1] + 0.060, 0), k["ball_home"]) @ off_ball     # bala 6 cm acima da boca
        drop = lambda e: e.gf(T(0, k["muzzle"][1] - k["ball_home"][1] + 0.022, 0), k["ball_home"]) @ off_ball
        free = lambda e: e.gf(T(-0.05, k["muzzle"][1] - k["ball_home"][1] + 0.10, 0), k["ball_home"]) @ off_ball
        onram = lambda e: ramF @ off_ram
        lh = track(t, [(0.0, lambda e: e.idle_hand()), (0.40, away), (0.58, away), (1.00, over), (1.12, drop), (1.24, free, "o"), (1.50, away), (1.66, away),
                       (1.92, onram), (2.62, onram, "l"), (2.84, away), (2.98, away), (3.40, lambda e: e.idle_hand())], e)
        e.lhand(lh)
        g = float(K(t, [(0, 1), (0.3, 0.45), (0.5, 0.5), (1.10, 0.5), (1.22, 0.1), (1.5, 0.5), (1.62, 1.25), (2.7, 1.25), (2.95, 0.5), (3.40, 1)]))
        e.fingers(g)
        # bala: na mao -> cai pela boca -> rola ate o fundo
        if t < 0.50:
            e.hide("ShellL")
        elif t <= 1.12:
            e.part_f("ShellL", e.unit("l_IK") @ inv(off_ball), k["ball_home"])
        else:
            y = float(K(t, [(1.12, k["muzzle"][1] + 0.022), (1.30, k["muzzle"][1] - 0.05, "i"), (1.75, k["ball_home"][1], "o")]))
            e.part("ShellL", T(0, y - k["ball_home"][1], 0))
        # soquete
        if 1.56 <= t <= 2.84:
            e.P.scale("ShellR", 1.0)
            if t < 1.92 or t > 2.62:
                e.part_f("ShellR", e.unit("l_IK") @ inv(off_ram), k["ram_home"])
            else:
                e.part("ShellR", T(0, s, 0))
        return e.P

    c.clip("Reload", 3.6, reload, views=[c.view_out((0.75, 0.35, -0.35), (-0.03, 0.05, 0.36)), c.views[1]], shots=[0.0, 0.45, 0.80, 1.02, 1.20, 1.70, 1.95, 2.08, 2.24, 2.42, 2.70, 3.05, 3.28, 3.6],
           sounds=[{"t": 0.05, "name": "tridente_equip", "vol": 0.0}, {"t": 1.12, "name": "canhao_recarga", "vol": 1.0}, {"t": 1.95, "name": "garrucha_vareta", "vol": 0.9},
                   {"t": 2.42, "name": "escopeta_fecha", "vol": 0.55}, {"t": 3.12, "name": "canhao_pavio", "vol": 0.8}],
           desc="Canhão em pé na frente do rosto (boca perto, de lado para a câmera) → mão esquerda traz a BALA e solta na boca → SOQUETE soca 2× → volta → pavio reacende.")
    c.clips["Reload"]["sounds"] = [s for s in c.clips["Reload"]["sounds"] if s["vol"] > 0]
    c.clip("ReloadLast", 3.6, reload, sounds=c.clips["Reload"]["sounds"], desc="Mesmo clipe do Reload.")

    # ---------------- Inspect: vira e mostra o pavio
    def inspect(t):
        v = K(t, [(0, IDLE), (0.55, [-0.10, -0.17, 0.03, 8, 40, -22]), (1.55, [-0.10, -0.17, 0.035, 10, 42, -26]), (2.0, [-0.07, -0.13, 0.05, 30, -12, 28]),
                  (2.7, [-0.07, -0.13, 0.05, 32, -14, 30]), (3.3, IDLE)])
        puff = float(K(t, [(0.8, 1), (0.95, 1.45), (1.1, 0.9), (1.25, 1.4), (1.45, 1.0)]))
        e = base_env(t, v, fuse=1.0)
        e.P.scale("Latch", puff)
        return e.P
    c.clip("Inspect", 3.3, inspect, sounds=[{"t": 0.75, "name": "canhao_pavio", "vol": 0.6}], skip={"ShellL": ("ls",)},
           desc="Tomba o canhão para dentro e mostra o pavio (a brasa pulsa); depois mostra a boca e volta.")
    c.notes = ("Ossos: Latch = PAVIO (nao ha mais alavanca de escopeta), ShellL = BALA de ferro, ShellR = SOQUETE (vareta). "
               "Barrels fica parado em todos os clipes (nada de quebrar). Idle nao tem escala do pavio/bala: Fire/FireLast apagam o pavio, Reload reacende. "
               "Recomendado: pente de 1 tiro (FireLast -> Reload).")
    return c


# ====================================================================================================== GARRUCHA PIRATA
def make_garrucha():
    c = Ctx("garrucha", "Pistol", "arqgarrucha", "Garrucha Pirata", ["Gun", "Hammer", "Slide", "Mag", "Trigger"])
    c.scale_bones = ["Slide"]
    k = GARRUCHA
    piv = k["grip"]
    ZB = k["ZB"]
    # Idle = EXATAMENTE a pose da pistola do jogo (Gun sem rolar, cano reto para a frente, as duas maos como na vanilla).
    IDLE = np.zeros(6)
    SEAT = T(0, -0.002, -0.015)        # as maos descem 1,5 cm no punho (a coronha da garrucha e mais comprida que a da pistola)
    LOADM = c.cam_pose((-0.03, 0.03, 0.27), (-0.45, 0.85, 0.18), (0.5, 0.1, -1.0), k["muzzle"])
    COCKM = c.cam_pose((-0.13, 0.0, 0.30), (-0.85, 0.22, 0.45), (0.1, 1.0, -0.6), k["muzzle"])
    IDLEM = gun_xf(IDLE, piv)
    off_cart = c.grip_off((-0.030, k["cart_home"][1] + 0.030, ZB + 0.006), (0.25, 0, -1), (1, 0, 0), k["cart_home"])
    off_rod = c.grip_off((-0.016, 0.112, k["rod_home"][2] + 0.004), (0.25, 0, -1), (1, 0, 0), k["rod_home"])
    away = lambda e: e.hand(space="e", **AWAY_E)

    def seated(e, h):
        p, q, _ = decomp(e.G @ SEAT @ c.iPH @ c.B.world(h))
        return trs(p, q)
    idleL = lambda e: seated(e, "l_IK")

    def lock(e, a, fz):
        """a = 0 cao armado ... 1 cao caido; fz = 0 fuzil fechado ... 1 aberto (batido para a frente)."""
        e.part("Hammer", Rpiv("x", -k["cock_deg"] * a, k["cock_piv"]))
        e.part("Trigger", Rpiv("x", -62.0 * fz, k["friz_piv"]))

    def base_env(t, v, a=0.0, fz=0.0):
        e = c.env(v if np.ndim(v) == 2 else gun_xf(v, piv))
        e.hide("Slide")
        lock(e, a, fz)
        e.rhand(seated(e, "r_IK"))
        e.lhand(seated(e, "l_IK"))
        return e

    SW = [0.0, 0, 0.0012, 0.25, 0.0, 0.0]

    def idle(t):
        e = base_env(t, IDLE + sway(t, 2.8, SW) - sway(0.0, 2.8, SW))
        return e.P
    c.clip("Idle", 2.8, idle, loop=True, skip={"Hammer": ("lp", "lr"), "Trigger": ("lp", "lr")},
           desc="Empunhadura da pistola do jogo: cano reto, sem rolar, mãos assentadas no punho (1,5 cm mais baixas). Cão e fuzil sem chave (estado).")

    def fire(last):
        def f(t):
            kick = K(t, [(0, [0] * 6), (0.06, [0, -0.075, 0.040, 44, 0, 0], "o"), (0.17, [0, -0.055, 0.045, 33, 0, 0]),
                         (0.46, [0, -0.005, -0.008, -3, 0, 0]), (0.66, [0] * 6)])
            a = float(K(t, [(0, 0), (0.034, 1, "l")])) if last else float(K(t, [(0, 0), (0.034, 1, "l"), (0.50, 1), (0.58, 0)]))
            fz = float(K(t, [(0, 0), (0.05, 1, "l")])) if last else float(K(t, [(0, 0), (0.05, 1, "l"), (0.44, 1), (0.50, 0)]))
            return base_env(t, IDLE + kick, a, fz).P
        return f
    c.clip("Fire", 0.66, fire(False), sounds=[{"t": 0.0, "name": "garrucha_tiro2", "vol": 1.0}, {"t": 0.50, "name": "garrucha_cao", "vol": 0.8}],
           shots=[0, 0.034, 0.066, 0.17, 0.33, 0.5, 0.66],
           desc="t=0 tiro: o cão cai e o fuzil abre; coice reto de 44° para cima (sem rolar); 0,50–0,58 o cão é rearmado (só se ainda houver munição).")
    c.clip("FireLast", 0.66, fire(True), sounds=[{"t": 0.0, "name": "garrucha_tiro2", "vol": 1.0}],
           desc="Igual, mas o cão fica caído e o fuzil aberto até a recarga.")

    # quadros de CONTATO da recarga (os sons caem exatamente neles)
    T_CART, T_SEAT = 0.92, 1.14            # cartucho encosta na boca / assenta
    T_IN, T_HIT1, T_HIT2, T_OUT = 1.70, 1.86, 2.10, 2.30   # vareta entra / bate / bate / sai
    T_FRIZ, T_COCK = 3.04, 3.24            # fuzil fecha / cao arma

    def reload(last):
        def f(t):
            j = K(t, [(0, [0] * 6), (T_HIT1 - 0.03, [0] * 6), (T_HIT1 + 0.03, [0, -0.012, 0, -2.5, 0, 0], "o"), (T_HIT1 + 0.14, [0] * 6),
                      (T_HIT2 - 0.03, [0] * 6), (T_HIT2 + 0.03, [0, -0.014, 0, -3, 0, 0], "o"), (T_HIT2 + 0.14, [0] * 6),
                      (T_COCK, [0] * 6), (T_COCK + 0.08, [0, 0, 0, 4, 0, 0], "o"), (T_COCK + 0.24, [0] * 6)])
            v = seq(t, [(0, IDLEM), (0.42, LOADM), (2.62, LOADM), (3.00, COCKM), (3.40, COCKM), (3.80, IDLEM)]) @ gun_xf(j, k["muzzle"])
            a = float(K(t, [(0, 1 if last else 0), (0.30, 1), (T_COCK - 0.02, 1), (T_COCK + 0.06, 0)]))
            fz = float(K(t, [(0, 1 if last else 0), (0.30, 1), (T_FRIZ - 0.06, 1), (T_FRIZ, 0, "i")]))
            e = base_env(t, v, a, fz)
            # cartucho: sc = distancia para fora ao longo do cano (0,105 = a bala encosta na boca)
            sc = float(K(t, [(0.84, 0.150), (T_CART, 0.105), (T_SEAT, 0.0, "i")]))
            cartF = e.gf(T(0, sc, 0), k["cart_home"])
            # vareta: sr ao longo do cano (0,118 = ponta na boca), dz sobe do passador ate o eixo do cano
            sr = float(K(t, [(1.36, 0.0), (1.54, 0.122), (T_IN, 0.118), (T_HIT1, 0.022, "i"), (T_HIT1 + 0.12, 0.062), (T_HIT2, 0.018, "i"), (T_OUT, 0.122), (2.44, 0.122), (2.62, 0.0)]))
            dz = float(K(t, [(1.54, 0.0), (T_IN - 0.02, ZB - k["rod_home"][2]), (T_OUT, ZB - k["rod_home"][2]), (2.44, 0.0)]))
            rodF = e.gf(T(0, sr, dz), k["rod_home"])
            oncart = lambda e: cartF @ off_cart
            onrod = lambda e: rodF @ off_rod
            lh = track(t, [(0.0, idleL), (0.30, away), (0.50, away), (0.84, oncart), (T_SEAT - 0.08, oncart, "l"), (1.36, onrod), (2.62, onrod, "l"), (2.72, onrod),
                           (3.05, away), (3.45, away), (3.80, idleL)], e)
            e.lhand(lh)
            e.fingers(float(K(t, [(0, 1), (0.3, 0.5), (0.5, 0.8), (T_SEAT - 0.08, 0.8), (1.22, 0.4), (1.36, 1.2), (2.62, 1.2), (2.85, 0.4), (3.45, 0.5), (3.80, 1)])))
            if 0.45 <= t < T_SEAT:
                e.P.scale("Slide", 1.0)
                if t <= 0.84:
                    e.part_f("Slide", e.unit("l_IK") @ inv(off_cart), k["cart_home"])
                else:
                    e.part("Slide", T(0, sc, 0))
            e.part("Mag", T(0, sr, dz))
            return e.P
        return f
    snd = [{"t": T_CART, "name": "arpao_recarga_a", "vol": 0.9},         # cartucho de papel + bala entram na boca (desliza e assenta)
           {"t": T_IN, "name": "garrucha_vareta", "vol": 1.0},           # a vareta entra no cano (o som dura 1,15 s: cobre as 2 socadas)
           {"t": T_HIT1, "name": "escopeta_fecha", "vol": 0.30},         # 1a batida no fundo
           {"t": T_HIT2, "name": "escopeta_fecha", "vol": 0.38},         # 2a batida
           {"t": T_FRIZ, "name": "arpao_recarga_b", "vol": 0.5},         # fuzil fecha (estalo de trinco)
           {"t": T_COCK, "name": "garrucha_cao", "vol": 1.0}]            # cao arma
    rv = [c.view_out((0.55, 0.28, -0.20), (-0.04, 0.04, 0.30), 38), c.views[1]]
    c.clip("Reload", 3.9, reload(False), sounds=snd, views=rv, shots=[0.0, 0.42, 0.84, T_CART, T_SEAT, 1.54, T_IN, T_HIT1, 1.98, T_HIT2, T_OUT, 2.62, T_FRIZ, T_COCK + 0.06],
           desc="Contatos: 0,92 cartucho encosta na boca (assenta 1,14) · 1,70 vareta entra · 1,86 e 2,10 batidas · 2,30 sai · 3,04 fuzil fecha · 3,24 cão arma.")
    c.clip("ReloadLast", 3.9, reload(True), sounds=snd, desc="Igual ao Reload; começa com o cão já caído.")

    # Inspect: gira a garrucha no dedo (truque de pirata) e mostra o fecho
    TRG = (0, 0.0231, -0.020)

    def inspect(t):
        base = K(t, [(0, IDLE), (0.30, [-0.04, -0.15, 0.05, 8, 6, -8]), (1.30, [-0.04, -0.15, 0.05, 8, 6, -8]), (1.75, [-0.07, -0.17, 0.05, 18, 52, -18]),
                     (2.45, [-0.07, -0.17, 0.055, 20, 55, -20]), (2.9, IDLE)])
        spin = -720.0 * smooth(float(K(t, [(0.30, 0), (1.30, 1, "l")])))
        hand_env = c.env(gun_xf(base, piv))
        e2 = c.env(gun_xf(base, piv) @ Rpiv("x", spin, TRG))
        e2.hide("Slide"); lock(e2, 0, 0)
        e2.rhand(seated(hand_env, "r_IK"))
        e2.lhand(track(t, [(0.0, lambda e: seated(hand_env, "l_IK")), (0.24, away), (2.45, away), (2.9, lambda e: seated(hand_env, "l_IK"))], e2))
        e2.fingers(float(K(t, [(0, 1), (0.24, 0.5), (2.45, 0.5), (2.9, 1)])))
        op = float(K(t, [(0.15, 0), (0.30, 1), (1.22, 1), (1.34, 0)]))
        for fn in ("middle", "ring", "pinky"):
            e2.curl(f"r_{fn}_low", -55 * op); e2.curl(f"r_{fn}_mid", -30 * op)
        e2.curl("r_thumb_low", -25 * op, (0, 0, 1))
        return e2.P
    c.clip("Inspect", 2.9, inspect, sounds=[{"t": 0.30, "name": "espada_swing", "vol": 0.5}, {"t": 0.80, "name": "espada_swing", "vol": 0.45}, {"t": 1.30, "name": "garrucha_cao", "vol": 0.7}],
           desc="0,30 começa a 1ª volta no dedo do gatilho · 0,80 2ª volta · 1,30 a mão fecha de novo no punho (estalo) · depois mostra o fecho e volta.")
    c.notes = ("Ossos: Hammer = CAO (modelado ARMADO; caido = -38 graus), Trigger = FUZIL/frizzen (abre -62 graus no tiro; o gatilho virou peca fixa), "
               "Slide = CARTUCHO de papel + bala (escondido dentro do cano; so aparece na recarga), Mag = VARETA guardada sob o cano. "
               "Idle = pose da pistola do jogo (Gun sem rolar), maos 1,5 cm mais baixas no punho. Idle nao tem chave de Hammer/Trigger (estado). "
               "Sons nos quadros de contato: ver 'sounds' de cada clipe.")
    return c


# ====================================================================================================== ARPAO BALEEIRO
# pico (s) de assets/sounds/arpao_gat_monta.wav e arpao_gat_manivela.wav, medido no envelope de 5 ms
GAT_MONTA_PICO, GAT_MANIVELA_PICO = 0.179, 0.488


def gatling_clips(c, idle, pivot):
    """Leque de porão. Uma curva reversível, da posição guardada à montada."""
    import arpao_gatling as g
    import arpao_mag as mag

    # Acrescenta ao fim, sem renumerar os índices do rig publicado.
    rig = c.rig
    for name, parent in g.PARENTS.items():
        rig.first[name], rig.count[name] = rig.n, 1
        rig.tr.append(dict(name=name, parent=parent, lp=[0, 0, 0], lr=[0, 0, 0, 1], ls=[1, 1, 1]))
        rig.parent.append(rig.first[parent])
        rig.n += 1
    c.B = rig.clip_pose("Idle", 0)
    c.bones.extend(g.PARENTS)
    c.scale_bones.append("GatPresilha")
    for clip in c.clips.values():
        clip.setdefault("skip", {}).update(dict.fromkeys(g.PARENTS, ("lp", "lr", "ls")))

    def sound(t, name, vol=0.8):
        return dict(t=round(t, 4), name="arpao_" + name, vol=vol)

    def ramp(t, start, end):
        return smooth((t - start) / (end - start))

    def palm(e, knob):
        return e.hand(knob + [-0.013, 0, 0], (0.2, 0.5, -1), (1, 0, 0.1))

    def box_pose(u):
        # A caixa sai para a esquerda, gira e pende no gancho da sapata.
        box = ramp(u, 0.0833, 0.39)
        return T(0.023 * box - 0.114 * math.sin(math.pi * box), -0.246 * box, -0.209 * box) @ Rpiv(
            "y", -45 * box, (0, 0, mag.ZB)
        )

    def mechanism(e, u):
        # Mesmo percurso nos dois sentidos. As pausas nas pontas deixam
        # tempo para o trinco bater antes de a mão mudar de pega.
        release = ramp(u, 0.10, 0.2222) - ramp(u, 0.80, 0.9333)
        e.part("MagRelease", Rpiv("x", -80 * release, mag.PIVOT))
        swing = ramp(u, 0.39, 0.64)
        glide = ramp(u, 0.2222, 0.51)
        fan = ramp(u, 0.57, 0.83)
        seat = ramp(u, 0.47, 0.55)
        kick = ramp(u, 0.80, 0.86) - ramp(u, 0.86, 0.9333)
        # Os pares ficam um atrás do outro à direita. Primeiro avançam
        # dobrados, só abrem depois de passar a frente do carregador.
        travel = np.array(
            [0.109 * (1 - swing), -0.184 * (1 - glide) + 0.012 * kick, -0.015 * math.sin(math.pi * swing)]
        )
        drum = T(travel) @ Rpiv("y", 8 * math.sin(math.pi * fan) + 4 * kick, g.DRUM)
        e.part("GatTambor", drum)
        for j in range(4):
            stored = (0, 180, 0, 180)[j]
            delta = (stored - g.blade_angle(j)) * (1 - fan)
            shift = (0.027 if j < 2 else -0.027) * (1 - seat)
            e.part(f"GatPa{j + 1}", drum @ T(y=shift) @ Rpiv("y", delta, g.DRUM))

        e.part("Bolt", T(0, 0.094 * ramp(u, 0.78, 0.90), -0.126 * ramp(u, 0.34, 0.46)))
        slide = T(0.109 * (1 - swing), 0, -0.015 * math.sin(math.pi * swing))
        e.part("GatDescida", slide)
        e.part("GatCorredica", T(0.065 * (1 - swing), 0, 0) @ Rpiv("y", -12 * (1 - swing), (0.032, 0.32, 0)))
        e.part(
            "GatEscora",
            T(-0.012 * (1 - swing), 0.012 * (1 - swing), 0)
            @ Rpiv("z", 3 * (1 - swing), g.BRACE)
            @ Rpiv("x", 1 * (1 - swing), g.BRACE),
        )
        for i, name in enumerate(("GatIda", "GatVolta")):
            a, _ = g.line(i)
            e.part(
                name, T((0.018 + 0.016 * i) * (1 - swing), 0, 0) @ Rpiv("z", (-13.4 + 2.4 * i) * (1 - swing), a)
            )

        feed = ramp(u, 0.52, 0.80)
        path = T(0.408 * (1 - feed), -0.084 * (1 - feed) - 0.17 * math.sin(math.pi * feed), -0.046 * (1 - feed))
        e.part("GatBoca", path @ Rpiv("y", 165 * (1 - feed) ** 0.60, g.MOUTH))
        e.part(
            "GatEstrela",
            T(0.383 * (1 - feed), -0.094 * (1 - feed) - 0.029 * math.sin(math.pi * feed), 0.044 * (1 - feed))
            @ Rpiv("z", -90 * (1 - feed), g.STAR),
        )
        # Ponta destacável da esteira, entregue apenas em GatArm.
        e.hide("GatPresilha")

        e.part("GatCaixa", box_pose(u))

        # O braço contorna a mão de apoio por baixo. Sua matriz local
        # continua relativa ao Mag mesmo quando a base gira na recarga.
        turn = ramp(u, 0.36, 0.81)
        reel = Rpiv("x", g.PHASE * ramp(u, 0.31, 0.45) + 360 * turn, mag.REEL)
        arc = ramp(u, 0.13, 0.36)
        elbow = (
            T(
                0.198 * (1 - arc),
                -0.045 * (1 - arc) + 0.076 * math.sin(math.pi * arc),
                0.017 * (1 - arc) - 0.083 * math.sin(math.pi * arc),
            )
            @ Rpiv("y", -180 * (1 - arc), g.ARM)
            @ Rpiv("x", -g.OPEN * (1 - arc), g.ARM)
        )
        e.part("Mag", reel)
        e.part("GatBraco", reel @ elbow)
        return pt(reel @ elbow @ Rpiv("x", g.OPEN, g.ARM), g.HANDLE)

    def change(t, upgraded):
        pose = K(
            t,
            [
                (0, [0] * 6),
                (0.20, [0.028, 0.046, 0.025, 7, 13, 26]),
                (0.38, [0.034, 0.051, 0.034, 9, 18, 31]),
                (0.64, [0.024, 0.044, 0.022, 6, 21, 27]),
                (0.80, [0.012, 0.013, 0.014, 4, 9, 12]),
                (0.86, [0.008, 0.024, 0.009, 1, 7, 9]),
                (0.9333, [0.002, -0.011, 0.002, 1, 1, 3]),
                (1, [0] * 6),
            ],
        )
        e = c.env(idle @ gun_xf(pose, pivot))
        knob = mechanism(e, t)
        if upgraded:
            touch = pt(box_pose(t), mag.tilt_pt((-0.052, 0.401, -0.117)))
            pull = touch
        else:
            touch, pull = (-0.067, 0.284, -0.054), (-0.073, 0.258, -0.171)
        e.lhand(
            seq(
                t,
                [
                    (0, e.idle_hand()),
                    (0.12, e.hand(touch, (0.2, 0.8, -0.7), (1, 0, 0.1))),
                    (0.137, e.hand(pull, (0.2, 0.6, -1), (1, 0, 0.1))),
                    (0.222, e.hand((-0.070, 0.016, -0.262), (0.2, 0.5, -1), (1, 0, 0.1))),
                    (0.25, palm(e, knob + [-0.030, 0, -0.035])),
                    (0.315, palm(e, knob)),
                ],
            )
        )
        e.fingers(
            float(
                K(
                    t,
                    [
                        (0, 1),
                        (0.07, 0.29),
                        (0.13, 1.04),
                        (0.15, 0.93),
                        (0.21, 0.28),
                        (0.275, 1),
                        (0.80, 1),
                        (0.86, 1.08),
                        (0.94, 1),
                    ],
                )
            )
        )
        return e.P

    # Sobreposição local. Nenhuma curva de mão, corpo ou caixa.
    skip = {b: ("lp", "lr", "ls") for b in c.bones if b not in g.PARENTS or b == "GatCaixa"}
    c.clip("GatGuardada", 0.1, lambda t: change(0, False), loop=True, skip=skip)

    def transition(upgraded, back):
        length = 1.0 if back else 1.2
        name = ("GatUnmount" if back else "GatMount") + ("Mag" if upgraded else "")

        def pose(t):
            u = t / length
            return change(1 - u if back else u, upgraded)

        # O pico dos WAV ocorre depois do início do arquivo.
        unlock, start, latch = (6, 7, 24) if back else (8, 12, 34)
        # sons escolhidos pelo dono (ElevenLabs, 16/12/2026), os dois na montagem e na desmontagem: as engrenagens com o
        # pico na destrava e a manivela tensa com o pico no encaixe
        sounds = [
            sound(unlock / 30 - mag.ABRE_PICO, "ferrolho_abre"),
            sound(max(0.0, unlock / 30 - GAT_MONTA_PICO), "gat_monta"),
            sound(latch / 30 - GAT_MANIVELA_PICO, "gat_manivela"),
            sound(latch / 30 - mag.FECHA_PICO, "ferrolho_fecha"),
        ]
        if upgraded:
            if back:
                sounds.append(sound(27 / 30, "recarga_b"))
            else:
                sounds.insert(1, sound(4 / 30, "recarga_a"))
        c.clip(name, length, pose, sounds=sounds, skip={"Bolt": ("ls",)})

    for upgraded in (False, True):
        transition(upgraded, False)
        transition(upgraded, True)

    def rest(t):
        return change(1, False)

    def arm(t):
        # A ponta chega de baixo à esquerda. A mão acompanha a travessa
        # durante o encaixe e volta ao pomo. Depois o jogo assume a esteira.
        hold = K(
            t,
            [
                (0, [0] * 6),
                (0.19, [0.035, 0.058, 0.024, 8, 25, 20]),
                (0.31, [0.032, 0.054, 0.022, 6, 23, 19]),
                (0.5, [0] * 6),
            ],
        )
        e = c.env(idle @ gun_xf(hold, pivot))
        knob = mechanism(e, 1)
        pos = K(
            t,
            [
                (0, [-0.36, 0.21, -0.55]),
                (0.1333, [-0.278, 0.31, -0.164]),
                (0.2333, [-0.224, 0.477, -0.045]),
                (0.30, g.MOUTH),
            ],
        )
        hook = T(pos - g.MOUTH) @ Rpiv("y", 65 * (1 - ramp(t, 0.08, 0.29)), g.MOUTH)
        e.part("GatPresilha", hook)
        if t >= 1 / 30:
            e.P.scale("GatPresilha", 1)
        grip = e.hand(pt(hook, g.MOUTH + [-0.057, -0.026, 0.008]), (0.2, 0.75, -0.65), (1, 0, 0.2))
        crank = palm(e, knob)
        e.lhand(
            seq(
                t,
                [
                    (0, crank),
                    (0.1333, grip),
                    (0.31, grip),
                    (0.39, e.hand((-0.236, 0.267, -0.108), (0.2, 0.55, -1), (1, 0, 0.1))),
                    (0.5, crank),
                ],
            )
        )
        e.fingers(float(K(t, [(0, 1), (0.08, 0.28), (0.14, 1.08), (0.30, 1.08), (0.36, 0.26), (0.5, 1)])))
        return e.P

    c.clip("GatIdle", 0.8, rest, loop=True, skip={"Bolt": ("ls",)})
    c.clip(
        "GatArm",
        0.5,
        arm,
        events=[dict(t=0.3, name="gat_engate")],
        sounds=[sound(0.0333, "corda", 0.5), sound(0.247, "ferrolho_fecha")],
        skip={"Bolt": ("ls",)},
    )


def make_arpao():
    c = Ctx("arpao", "Sniperrifle", "arqarpao", "Arpão Baleeiro", ["Gun", "Bolt", "Mag", "MagRelease", "Trigger"])
    c.scale_bones = ["Bolt"]
    piv = (0, -0.215, -0.085)
    ZB = 0.013
    REEL = (0, -0.042, -0.070)
    HANDLE = np.array([-0.058, -0.062, -0.086])
    IDLE = np.array([0.0, -0.01, -0.02, -2.0, 2.0, -8.0])
    LOAD = np.array([-0.09, -0.24, -0.37, 46.0, 8.0, 8.0])
    WIND = np.array([-0.03, -0.06, 0.0, 10.0, 22.0, 30.0])
    MUZ = (0, 0.612, ZB)
    # pose de carga para a CAMERA REAL: cano atravessado na tela (sobe para a esquerda), boca a ~0,5 m do olho, vista de lado
    LOADM = c.cam_pose((-0.10, 0.10, 0.42), (-0.75, 0.62, 0.22), (0.2, 0.5, -1.0), MUZ)
    IDLEM = gun_xf(IDLE, piv)
    WINDM = gun_xf(WIND, piv)
    away = lambda e: e.hand(space="e", **AWAY_E)
    off_harp = c.grip_off((-0.014, 0.790, ZB + 0.004), (0.25, 0, -1), (1, 0, 0))

    def reel(e, turns):
        e.part("Mag", Rpiv("x", 360.0 * turns, REEL))

    def idle(t):
        e = c.env(gun_xf(IDLE + sway(t, 3.4, [0.001, 0, 0.002, 0.4, 0.25, 0.4]), piv))
        return e.P
    c.clip("Idle", 3.4, idle, loop=True, skip={"Bolt": ("ls",), "Mag": ("lp", "lr")},
           desc="Baixo e de lado, como arma pesada de convés. O arpão (osso Bolt) não tem escala no Idle; o carretel não tem chave.")

    def fire_last(t):
        kick = K(t, [(0, [0] * 6), (0.06, [0.004, -0.070, 0.014, 10, -1.5, -4], "o"), (0.20, [0.003, -0.045, 0.012, 7, -1, -3]), (0.55, [0, 0.004, -0.004, -1, 0, 0.5]),
                 (0.75, [0] * 6)])
        e = c.env(gun_xf(IDLE + kick, piv))
        reel(e, -4.0 * (1 - (1 - min(1.0, t / 0.85)) ** 2.5))
        e.part("MagRelease", Rpiv("x", 22.0 * float(K(t, [(0, 0), (0.05, 1), (0.85, 1), (0.95, 0)])), (0, -0.102, -0.040)))
        e.P.scale("Bolt", 0.0)          # escala 0 ja na chave t=0: o arpao some no instante do tiro
        return e.P
    c.clip("FireLast", 1.0, fire_last, sounds=[{"t": 0.0, "name": "arpao_tiro2", "vol": 1.0}],
           desc="A boca fica vazia até a recarga.")

    def reload(t):
        j = K(t, [(0, [0] * 6), (1.44, [0] * 6), (1.52, [0, -0.014, 0, 0, 0, 0], "o"), (1.64, [0] * 6)])
        e = c.env(seq(t, [(0, IDLEM), (0.45, LOADM), (1.62, LOADM), (2.05, WINDM), (3.05, WINDM), (3.5, IDLEM)]) @ gun_xf(j, MUZ))
        turns = 3.0 * smooth(float(K(t, [(2.10, 0), (3.00, 1, "l")])))
        reel(e, turns)
        e.part("MagRelease", Rpiv("x", 22.0 * float(K(t, [(0, 1), (1.50, 1), (1.56, 0)])), (0, -0.102, -0.040)))
        sh = float(K(t, [(1.05, 0.30), (1.20, 0.26), (1.48, 0.0, "i")]))
        harpF = e.gf(T(0, sh, 0))
        onharp = lambda e: harpF @ off_harp
        carry = lambda e: e.gf(T(-0.20, 0.42, 0.04)) @ off_harp        # entra pela esquerda, de comprido, ja paralelo ao cano
        ang = math.radians(360.0 * turns)
        hp = np.array(REEL) + (R("x", 360.0 * turns) @ np.append(HANDLE - np.array(REEL), 1.0))[:3]
        oncrank = lambda e: e.hand(hp + np.array([-0.010, 0, 0]), (0.2, 0.5, -1), (1, 0, 0.1))
        lh = track(t, [(0.0, lambda e: e.idle_hand()), (0.40, away), (0.62, carry), (1.05, onharp), (1.50, onharp, "l"), (1.62, onharp), (2.08, oncrank), (3.02, oncrank, "l"),
                       (3.5, lambda e: e.idle_hand())], e)
        e.lhand(lh)
        e.fingers(float(K(t, [(0, 1), (0.3, 0.4), (0.6, 1.15), (1.55, 1.15), (1.75, 0.5), (2.05, 1.1), (3.02, 1.1), (3.25, 0.5), (3.5, 1)])))
        if t < 0.55:
            e.hide("Bolt")
        elif t <= 1.05:
            e.part_f("Bolt", e.unit("l_IK") @ inv(off_harp))
        else:
            e.part("Bolt", T(0, sh, 0))
        return e.P
    rv = [c.view_out((1.0, 0.45, -0.45), (-0.05, 0.05, 0.45), 44), c.views[1]]
    snd = [{"t": 1.085, "name": "arpao_recarga_a", "vol": 1.0}, {"t": 1.49, "name": "arpao_recarga_b", "vol": 0.9}, {"t": 2.04, "name": "arpao_manivela", "vol": 0.9}]
    c.clip("Reload", 3.7, reload, sounds=snd, views=rv, shots=[0.0, 0.45, 0.85, 1.08, 1.30, 1.52, 2.08, 2.35, 2.60, 2.85, 3.05, 3.30, 3.5, 3.7],
           desc="Cano atravessado na tela, boca perto → a mão esquerda traz o ARPÃO de comprido, alinha e ele desliza pelo eixo do cano até travar → gira a manivela 3 voltas → volta.")
    c.clip("ReloadLast", 3.7, reload, sounds=snd, desc="Mesmo clipe do Reload.")

    def inspect(t):
        v = K(t, [(0, IDLE), (0.5, [-0.03, -0.07, 0.01, 12, 26, 36]), (1.6, [-0.03, -0.07, 0.015, 13, 27, 38]), (2.1, [-0.10, -0.20, -0.07, 20, 22, -6]),
                  (2.8, [-0.10, -0.20, -0.07, 21, 23, -7]), (3.3, IDLE)])
        e = c.env(gun_xf(v, piv))
        tt = float(K(t, [(0.75, 0), (1.9, 1, "l")]))
        reel(e, 5.0 * (1 - (1 - tt) ** 3))
        flick = lambda e: e.hand(np.array(REEL) + np.array([-0.045, 0.02, 0.035]), (0.3, -0.6, -1), (1, 0, 0.2))
        flick2 = lambda e: e.hand(np.array(REEL) + np.array([-0.050, -0.03, -0.02]), (0.3, -0.2, -1), (1, 0, 0.2))
        lh = track(t, [(0.0, lambda e: e.idle_hand()), (0.55, flick), (0.72, flick), (0.84, flick2, "i"), (1.3, flick2), (2.1, lambda e: e.idle_hand())], e)
        e.lhand(lh)
        e.fingers(float(K(t, [(0, 1), (0.5, 0.2), (1.3, 0.3), (2.1, 1)])))
        return e.P
    c.clip("Inspect", 3.3, inspect, sounds=[{"t": 0.7, "name": "arpao_manivela", "vol": 0.55}],
           desc="Deita a arma, dá um tapa no carretel (gira livre 5 voltas e para), depois puxa a arma para conferir a ponta do arpão.")
    c.notes = ("Ossos: Bolt = ARPAO (some no tiro com escala 0; volta na recarga), Mag = CARRETEL com manivela (gira no eixo X do projeto em torno do centro), "
               "MagRelease = trava do carretel; o ferrolho de rifle virou peca fixa (ninguem mais puxa ferrolho). ATENCAO C#: a parte do arpao nao se chama mais *_harpoon "
               "(tirar o forceGun) e o tiro deve criar o projetil proj_arpao no quadro 0 do Fire.")
    c.notes += ' | sons 1.1.5: o carretel (arpao_carretel) so toca quando o jogador se puxa; a recarga usa arpao_manivela; tempos casados com Bolt/MagRelease/Mag (recarga a 0,65x).'
    import arpao_mag
    arpao_mag.clips(c, IDLEM, piv)
    gatling_clips(c, IDLEM, piv)
    return c


# ====================================================================================================== ESCOPETA GLACIAL
def make_escopeta():
    """Mantem a quebra do cano duplo (clipes do jogo re-temporizados), com gestos proprios por cima no osso Rig
    (pai de Gun, maos e cartuchos): sopra o gelo da culatra aberta, tranco de gelo ao fechar, coice proprio."""
    c = Ctx("escopeta_glacial", "Shotgun", "arqcanhaomao", "Escopeta Glacial", ["Gun", "Barrels", "Latch", "ShellL", "ShellR"], extra_bones=["Rig"])
    piv = (0, -0.100, -0.058)
    IDLE = np.array([0.0, 0.0, -0.012, 1.0, 2.0, -6.0])
    Z = np.zeros(6)

    def posed(clip, tau, v):
        P = c.rig.clip_pose(clip, tau)
        A_h = c.PH @ gun_xf(v, piv) @ c.iPH
        P.set_world("Rig", A_h @ P.world("Rig"))
        return P

    def idle(t):
        return posed("Idle", 0.0, IDLE + sway(t, 3.0, [0.001, 0, 0.002, 0.4, 0.25, 0.5]))
    c.clip("Idle", 3.0, idle, loop=True, desc="Levemente tombada, respiração lenta.")

    def fire(t):
        kick = K(t, [(0, Z), (0.05, [0.004, -0.090, 0.024, 18, -2, 7], "o"), (0.16, [0.003, -0.06, 0.02, 12, -1, 4]), (0.42, [0, 0.004, -0.006, -2, 0, -1]), (0.6, Z)])
        shiver = 3.5 * math.sin(55.0 * t) * math.exp(-7.0 * t) * (1 if t > 0.05 else 0)
        P = posed("Idle", 0.0, IDLE + kick + [0, 0, 0, 0, 0, shiver])
        return P
    sf = [{"t": 0.0, "name": "escopeta_tiro2", "vol": 1.0}, {"t": 0.14, "name": "gelo_quebra", "vol": 0.35}]
    c.clip("Fire", 0.6, fire, sounds=sf, shots=[0, 0.034, 0.066, 0.13, 0.2, 0.4, 0.6],
           desc="Coice próprio: 18° para cima + 9 cm para trás e um tremor de gelo (rolagem amortecida) no retorno.")
    c.clip("FireLast", 0.6, fire, sounds=sf, desc="Mesmo clipe do Fire.")

    def reload(clip):
        Lg = c.rig.clips[clip]["length"]
        k = Lg / 1.9167

        def f(t):
            tau = float(K(t, [(0, 0), (0.40, 0.36 * k), (1.05, 0.42 * k), (1.95, 1.0 * k), (2.35, Lg), (3.1, Lg)], "l"))
            v = K(t, [(0, IDLE), (0.40, IDLE), (0.62, [-0.085, -0.11, 0.05, 6, 0, -4]), (0.74, [-0.085, -0.085, 0.05, 9, 0, -4]), (0.90, [-0.085, -0.115, 0.05, 5, 0, -4]),
                      (1.15, IDLE), (2.30, IDLE), (2.37, IDLE + [0, 0.03, -0.022, -9, 0, 9], "o"), (2.50, IDLE + [0, -0.01, 0.005, 2, 0, -5]),
                      (2.62, IDLE + [0, 0, 0, 0, 0, 3]), (2.80, IDLE), (3.1, IDLE)])
            return posed(clip, tau, v)
        return f
    sr = [{"t": 0.10, "name": "escopeta_abre", "vol": 1.0}, {"t": 0.64, "name": "gelo_congela", "vol": 0.8}, {"t": 1.72, "name": "escopeta_cartucho", "vol": 1.0},
          {"t": 2.10, "name": "escopeta_fecha", "vol": 1.0}, {"t": 2.37, "name": "gelo_quebra", "vol": 0.7}]
    c.clip("Reload", 3.1, reload("Reload"), sounds=sr, shots=[0.0, 0.40, 0.62, 0.74, 0.90, 1.30, 1.60, 1.80, 1.95, 2.10, 2.25, 2.37, 2.55, 3.1],
           desc="Quebra o cano (clipe do jogo, mais lento) → traz a culatra ao rosto e SOPRA o gelo → cartuchos de gelo → fecha → tranco que estala o gelo.")
    c.clip("ReloadLast", 3.1, reload("ReloadLast"), sounds=sr, desc="Mesmo gesto sobre o ReloadLast do jogo.")

    def inspect(t):
        tau = float(K(t, [(0, 0), (1.0, 0), (1.40, 0.34), (2.20, 0.37), (2.55, 0.0), (3.2, 0)], "l"))
        v = K(t, [(0, IDLE), (0.50, [-0.06, -0.06, 0.02, 8, 30, -32]), (0.95, [-0.06, -0.06, 0.02, 9, 32, -34]), (1.45, [-0.085, -0.11, 0.05, 6, 0, -4]),
                  (2.2, [-0.085, -0.11, 0.055, 7, 0, -4]), (2.75, IDLE), (3.2, IDLE)])
        return posed("Reload", tau, v)
    c.clip("Inspect", 3.2, inspect, sounds=[{"t": 1.05, "name": "escopeta_abre", "vol": 0.8}, {"t": 1.45, "name": "gelo_congela", "vol": 0.7}, {"t": 2.50, "name": "escopeta_fecha", "vol": 0.9}],
           desc="Mostra as runas da lateral, abre a culatra perto do rosto para ver os cartuchos de gelo brilhando e fecha.")
    c.notes = ("Cano duplo de verdade: a quebra fica (clipes do jogo re-temporizados), com gestos proprios no osso Rig. "
               "ShellL/ShellR = cartuchos de gelo (glow). O osso Rig e animado em todos os clipes (pai de Gun/maos/cartuchos).")
    return c


# ====================================================================================================== TRIDENTE / ESPADA (base Knife)
def unity_euler(m):
    """Matriz de rotacao -> angulos (x, y, z) de Quaternion.Euler do Unity (R = Ry @ Rx @ Rz)."""
    m = np.asarray(m, float)[:3, :3]
    x = math.asin(max(-1.0, min(1.0, -m[1, 2])))
    y = math.atan2(m[0, 2], m[2, 2])
    z = math.atan2(m[1, 0], m[1, 1])
    e = [math.degrees(a) for a in (x, y, z)]
    chk = (R("y", e[1]) @ R("x", e[0]) @ R("z", e[2]))[:3, :3]
    assert np.abs(chk - m).max() < 1e-6
    return [round(a, 1) for a in e]


class KnifeCtx(Ctx):
    def __init__(self, wid, title, grip):
        super().__init__(wid, "Knife", "arqtridente", title, ["Knife"], gun="Knife")
        self.g = pt(self.PH, grip)                               # ponto da pegada no holder
        self.a0 = vec(self.PH, (0, 1, 0)); self.a0 /= np.linalg.norm(self.a0)   # direcao da ponta no Idle do jogo
        self.preview = ["Idle", "Inspect"]
        self.views = [{"label": "3/4 (de fora)", "eye": tuple(pt(self.iPH, (1.1, 0.55, -1.0))), "tgt": tuple(pt(self.iPH, (-0.05, 0.1, 0.25))), "fov": 44, "up_h": True},
                      self.views[1]]
        self.LAWAY = trs((-0.36, -0.30, -0.12), decomp(self.B.world("l_IK"))[1])

    def aim(self, d, twist=0.0, shift=(0, 0, 0)):
        """Matriz (holder) que leva a mao direita + arma do Idle do jogo para: ponta na direcao d, girada 'twist' graus
        no proprio eixo, pegada deslocada de 'shift'."""
        d = np.asarray(d, float); d = d / np.linalg.norm(d)
        ax = np.cross(self.a0, d)
        ang = math.degrees(math.atan2(np.linalg.norm(ax), float(np.dot(self.a0, d))))
        R1 = R(ax, ang) if np.linalg.norm(ax) > 1e-9 else np.eye(4)
        return T(shift) @ T(self.g) @ R(d, twist) @ R1 @ T(-self.g)

    def pose(self, Ah, Mp=None, lh=None, lg=0.6):
        B = self.B
        P = B.copy()
        P.set_world("r_IK", Ah @ B.world("r_IK"))
        if Mp is not None:
            P.set_world("Knife", Ah @ self.PH @ Mp @ self.iPH @ B.world("Knife"))
        P.set_world("l_IK", self.LAWAY if lh is None else lh)
        op = open_fingers()
        for f in FINGERS:
            P.set_local("l_" + f, lr=A.q_slerp(op["l_" + f], self.grip_l["l_" + f], lg))
        return P

    def hit_rot(self, d, twist, Ah_idle):
        """Euler (Unity) do localRotation do r_IK para a arma apontar em d no fim do golpe."""
        Ah = self.aim(d, twist)
        W = Ah @ self.B.world("r_IK")
        par = self.B.world(self.rig.parent[self.rig.first["r_IK"]])
        L = inv(par) @ W
        return unity_euler(A.q_mat(decomp(L)[1]))

    def hands_block(self, P):
        out = {}
        for h in ("r_IK", "l_IK"):
            lp, lr, _ = P.loc[P.idx(h)]
            out[h] = {"lp": [round(float(x), 5) for x in lp], "lr": [round(float(x), 5) for x in lr], "euler": unity_euler(A.q_mat(lr))}
        return out


def lhand_at(c, P_ref_Ah, point_proj, fingers_h, normal_h, Mp=None):
    """l_IK (escala 1) com a palma num ponto da arma (coordenadas de projeto), eixos dados no holder."""
    M = P_ref_Ah @ c.PH @ (np.eye(4) if Mp is None else Mp)
    p = pt(M, point_proj)
    f = frame(p, y=np.asarray(fingers_h, float), z=np.asarray(normal_h, float))
    f[:3, 3] = p - f[:3, :3] @ (PALM * c.hs)
    return f


def make_tridente():
    c = KnifeCtx("tridente", "Tridente de Coral", (0, -0.055, 0))
    D_IDLE = (-0.20, 0.36, 0.91)
    IDLE = c.aim(D_IDLE, 90.0, (0.03, -0.03, 0.02))
    GUARD = c.aim((0.06, 1.0, 0.10), 90.0, (-0.10, -0.16, 0.22))        # cajado em pe na frente do rosto

    AXP = vec(inv(GUARD @ c.PH), (0, 0, 1.0)); AXP = AXP / np.linalg.norm(AXP)

    def idle(t):
        w = 2 * math.pi * t / 3.0
        return c.pose(IDLE, Mp=R("y", 2.0 * math.sin(w)))
    c.clip("Idle", 3.0, idle, loop=True, shots=[0.0, 0.75, 1.5, 2.25],
           desc="Lança em riste: ponta para a frente/centro da tela; a mão direita fica PARADA (o golpe procedural parte dela).")

    def inspect(t):
        x = float(K(t, [(0, 0), (0.45, 1), (2.45, 1), (3.0, 0)]))
        Ah = blend(IDLE, GUARD, x)
        spin = 720.0 * smooth(float(K(t, [(0.45, 0), (1.75, 1, "l")])))
        Mp = T(0, -0.055, 0) @ R(AXP, spin) @ T(0, 0.055, 0)       # gira no plano da tela, em torno da pegada
        slam = float(K(t, [(1.75, 0), (1.90, 0.05), (2.02, -0.07, "i"), (2.14, -0.05), (2.45, 0)]))
        Ah = T(0, slam, 0) @ Ah
        P = c.pose(Ah, Mp=Mp)
        grab = lhand_at(c, Ah, (0.035, 0.26, 0.0), (0.2, 0.1, 1.0), (1, 0, 0), Mp)
        xl = float(K(t, [(1.70, 0), (1.95, 1), (2.40, 1), (2.75, 0)]))
        P.set_world("l_IK", blend(c.LAWAY, grab, xl))
        g = float(K(t, [(1.70, 0), (1.95, 1.0), (2.40, 1.0), (2.75, 0)]))
        op = open_fingers()
        for f in FINGERS:
            P.set_local("l_" + f, lr=A.q_slerp(op["l_" + f], c.grip_l["l_" + f], 0.3 + 1.2 * g))
        return P
    c.clip("Inspect", 3.0, inspect, shots=[0.0, 0.45, 0.80, 1.10, 1.40, 1.75, 2.02, 2.40, 3.0], per_row=9,
           sounds=[{"t": 0.50, "name": "tridente_swing", "vol": 0.7}, {"t": 1.05, "name": "tridente_swing", "vol": 0.8}, {"t": 2.02, "name": "tridente_raio", "vol": 0.8}],
           desc="Levanta o tridente em pé, gira 2 voltas na mão como cajado, a esquerda agarra a haste e bate o cabo no chão (raio).")
    P0 = idle(0.0)
    c.hands = c.hands_block(P0)
    c.melee = {"_hitRots": [c.hit_rot((0.04, -0.03, 1.0), 60.0, IDLE), c.hit_rot((-0.04, -0.03, 1.0), 120.0, IDLE)],
               "_rotCurve": [[0, 0], [0.2, 0.75], [0.45, 1], [1, 1]],
               "_moveForwardCurve": [[0, 0], [0.25, 0.03], [0.6, 1], [1, 1]],
               "_noTargetHitPos": [0.10, -0.12, 0.62], "_hitOffsetDist": 0.62,
               "_range": 2.7, "_hitRadius": 0.35, "_moveForwardSpeed*": 0.85, "_returnSpeed*": 0.7, "_force*": 1.3, "_returnPercentForNextAttack": 0.55}
    c.notes = ("ESTOCADA longa: a ponta alinha para a frente no 1o quinto do golpe e a mao so avanca depois (curvas); a mao para 62 cm antes do alvo (a haste tem 72 cm). "
               "Idle novo muda a pose do r_IK: aplicar o bloco 'hands' em Item._handTransformsRight/_Left (_handPos/_handRot) no PREFAB, senao ha um tranco no fim de cada golpe.")
    return c


def make_espada():
    c = KnifeCtx("espada_peixe", "Peixe-Espada Congelado", (0, -0.055, 0))
    D_IDLE = (-0.42, 0.52, 0.74)
    IDLE = c.aim(D_IDLE, 35.0, (0.02, -0.05, 0.0))
    SHOW = c.aim((-1.0, 0.10, 0.12), 0.0, (0.02, 0.03, 0.14))            # peixe deitado na frente do rosto, de lado

    def idle(t):
        w = 2 * math.pi * t / 2.6
        return c.pose(IDLE, Mp=R("y", 2.5 * math.sin(w)))
    c.clip("Idle", 2.6, idle, loop=True, shots=[0.0, 0.65, 1.3, 1.95],
           desc="Guarda de espada: bico em diagonal para cima/esquerda, barbatana dorsal para cima; mão direita PARADA.")

    def inspect(t):
        x = float(K(t, [(0, 0), (0.55, 1), (2.50, 1), (3.1, 0)]))
        Ah = blend(IDLE, SHOW, x)
        flop = float(K(t, [(1.20, 0), (1.30, 1), (1.42, -1), (1.54, 0.8), (1.66, -0.6), (1.80, 0)]))
        Mp = R("y", 14.0 * flop) @ Rpiv("x", 5.0 * flop, (0, -0.055, 0))
        P = c.pose(Ah, Mp=Mp)
        sup = lhand_at(c, Ah, (0.0, 0.40, -0.035), (0.15, 0.2, 1.0), (0, 1, 0))
        xl = float(K(t, [(0.40, 0), (0.85, 1), (2.30, 1), (2.75, 0)]))
        P.set_world("l_IK", blend(c.LAWAY, sup, xl))
        return P
    c.clip("Inspect", 3.1, inspect, shots=[0.0, 0.55, 0.90, 1.30, 1.42, 1.80, 2.50, 3.1], per_row=8,
           sounds=[{"t": 0.50, "name": "espada_equip", "vol": 0.8}, {"t": 1.25, "name": "gelo_quebra", "vol": 0.5}, {"t": 2.55, "name": "espada_swing", "vol": 0.4}],
           desc="Deita o peixe na frente do rosto para mostrar o lado, apoia o bico na mão esquerda; o peixe dá uma sacudida (gelo estala) e volta para a guarda.")
    P0 = idle(0.0)
    c.hands = c.hands_block(P0)
    c.melee = {"_hitRots": [c.hit_rot((-0.62, -0.50, 0.60), 35.0, IDLE), c.hit_rot((0.66, -0.46, 0.60), 35.0, IDLE)],
               "_rotCurve": [[0, 0], [0.3, 0.12], [0.75, 1], [1, 1]],
               "_moveForwardCurve": [[0, 0], [0.35, 0.25], [0.8, 1], [1, 1]],
               "_noTargetHitPos": [0.0, -0.10, 0.60], "_hitOffsetDist": 0.50,
               "_range": 2.1, "_hitRadius": 0.75, "_moveForwardSpeed*": 0.75, "_returnSpeed*": 0.85, "_force*": 1.5, "_returnPercentForNextAttack": 0.6}
    c.notes = ("CORTE largo em diagonal: _hitRots[0] termina com o bico embaixo/esquerda, [1] embaixo/direita (o jogo sorteia o lado); a rotacao acontece junto com o avanco (arco), "
               "raio de acerto maior. Aplicar o bloco 'hands' em Item._handTransformsRight/_Left no PREFAB (ver nota do tridente).")
    return c


MAKERS = {"canhao_mao": make_canhao, "garrucha": make_garrucha, "arpao": make_arpao, "escopeta_glacial": make_escopeta,
           "tridente": make_tridente, "espada_peixe": make_espada}


def make(wid):
    return MAKERS[wid]()
