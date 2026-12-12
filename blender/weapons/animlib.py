"""animlib - matematica de rig/skinning das armas do Arquipelago Perdido (numpy puro; roda no venv e no Blender).

Convencoes: TUDO em espaco Unity (mao esquerda, Y para cima, Z para frente), matrizes 4x4 coluna (M @ v),
quaternions xyzw. "Espaco holder" = espaco do pai da raiz animada (ex.: ShotgunAnimated); a camera em 1a pessoa
fica (por hipotese) na origem dele olhando +Z.
  local = T(lp) @ R(lr) @ S(ls)      world = world(pai) @ local      vertice = sum_i w_i * world(osso_i) @ bindpose_i @ v
"""
import json, math, os
import numpy as np

FPS = 30.0


# ------------------------------------------------------------------ quaternions / matrizes
def q_norm(q):
    q = np.asarray(q, float)
    n = np.linalg.norm(q)
    return q / n if n > 1e-12 else np.array([0, 0, 0, 1.0])


def q_mat(q):
    x, y, z, w = q_norm(q)
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def mat_q(m):
    m = np.asarray(m, float)[:3, :3]
    t = m[0, 0] + m[1, 1] + m[2, 2]
    if t > 0:
        s = math.sqrt(t + 1.0) * 2
        q = [(m[2, 1] - m[1, 2]) / s, (m[0, 2] - m[2, 0]) / s, (m[1, 0] - m[0, 1]) / s, 0.25 * s]
    elif m[0, 0] > m[1, 1] and m[0, 0] > m[2, 2]:
        s = math.sqrt(1.0 + m[0, 0] - m[1, 1] - m[2, 2]) * 2
        q = [0.25 * s, (m[0, 1] + m[1, 0]) / s, (m[0, 2] + m[2, 0]) / s, (m[2, 1] - m[1, 2]) / s]
    elif m[1, 1] > m[2, 2]:
        s = math.sqrt(1.0 + m[1, 1] - m[0, 0] - m[2, 2]) * 2
        q = [(m[0, 1] + m[1, 0]) / s, 0.25 * s, (m[1, 2] + m[2, 1]) / s, (m[0, 2] - m[2, 0]) / s]
    else:
        s = math.sqrt(1.0 + m[2, 2] - m[0, 0] - m[1, 1]) * 2
        q = [(m[0, 2] + m[2, 0]) / s, (m[1, 2] + m[2, 1]) / s, 0.25 * s, (m[1, 0] - m[0, 1]) / s]
    return q_norm(q)


def q_slerp(a, b, t):
    a, b = q_norm(a), q_norm(b)
    d = float(np.dot(a, b))
    if d < 0:
        b, d = -b, -d
    if d > 0.9995:
        return q_norm(a + (b - a) * t)
    th = math.acos(d)
    return (math.sin((1 - t) * th) * a + math.sin(t * th) * b) / math.sin(th)


def trs(lp, lr, ls=(1, 1, 1)):
    m = np.eye(4)
    m[:3, :3] = q_mat(lr) * np.asarray(ls, float)[None, :]
    m[:3, 3] = lp
    return m


def decomp(m):
    """4x4 -> (pos, quat, escala por eixo)."""
    m = np.asarray(m, float)
    s = np.linalg.norm(m[:3, :3], axis=0)
    r = m[:3, :3] / np.where(s > 1e-12, s, 1.0)[None, :]
    if np.linalg.det(r) < 0:           # escala negativa (ossos "Empty" do jogo): joga o sinal no X
        s[0] = -s[0]; r[:, 0] = -r[:, 0]
    return m[:3, 3].copy(), mat_q(r), s


def T(x=0.0, y=0.0, z=0.0):
    m = np.eye(4)
    m[:3, 3] = (x, y, z) if not hasattr(x, "__len__") else x
    return m


def R(axis, deg):
    """Rotacao em torno de um eixo ('x','y','z' ou vetor), graus, regra da mao direita sobre as coordenadas."""
    ax = {"x": (1, 0, 0), "y": (0, 1, 0), "z": (0, 0, 1)}.get(axis, axis) if isinstance(axis, str) else axis
    ax = np.asarray(ax, float); ax = ax / np.linalg.norm(ax)
    a = math.radians(deg); c, s = math.cos(a), math.sin(a)
    x, y, z = ax
    m = np.eye(4)
    m[:3, :3] = [[c + x * x * (1 - c), x * y * (1 - c) - z * s, x * z * (1 - c) + y * s],
                 [y * x * (1 - c) + z * s, c + y * y * (1 - c), y * z * (1 - c) - x * s],
                 [z * x * (1 - c) - y * s, z * y * (1 - c) + x * s, c + z * z * (1 - c)]]
    return m


def Rpiv(axis, deg, piv):
    return T(piv) @ R(axis, deg) @ T(-np.asarray(piv, float))


def S(s):
    m = np.eye(4); m[0, 0] = m[1, 1] = m[2, 2] = s
    return m


def inv(m):
    return np.linalg.inv(m)


def pt(m, p):
    return (m @ np.array([p[0], p[1], p[2], 1.0]))[:3]


def vec(m, d):
    return m[:3, :3] @ np.asarray(d, float)


def frame(origin, x=None, y=None, z=None, scale=1.0):
    """Matriz com origem e eixos ortonormais montados a partir de dois eixos dados (o 1o dado e respeitado)."""
    def n(v):
        v = np.asarray(v, float); return v / np.linalg.norm(v)
    if y is not None and z is not None:
        y = n(y); x_ = n(np.cross(y, z)); z = np.cross(x_, y); x = x_
    elif z is not None and x is not None:
        z = n(z); y_ = n(np.cross(z, x)); x = np.cross(y_, z); y = y_
    elif x is not None and y is not None:
        x = n(x); z_ = n(np.cross(x, y)); y = np.cross(z_, x); z = z_
    m = np.eye(4)
    m[:3, 0], m[:3, 1], m[:3, 2], m[:3, 3] = x * scale, y * scale, z * scale, origin
    return m


def blend(a, b, t):
    """Mistura duas matrizes rigidas (+escala uniforme): posicao/escala lerp, rotacao slerp."""
    if t <= 0: return a
    if t >= 1: return b
    pa, qa, sa = decomp(a); pb, qb, sb = decomp(b)
    return trs(pa + (pb - pa) * t, q_slerp(qa, qb, t), sa + (sb - sa) * t)


def smooth(x):
    x = min(1.0, max(0.0, x)); return x * x * (3 - 2 * x)


def K(t, keys, ease="s"):
    """Valor de uma trilha [(tempo, valor[, ease])]; ease do trecho que CHEGA na chave: 's' suave, 'l' linear,
    'i' acelera (ease-in), 'o' freia (ease-out), 'h' degrau (segura o anterior ate a chave)."""
    if t <= keys[0][0]: return np.asarray(keys[0][1], float)
    for i in range(1, len(keys)):
        if t <= keys[i][0]:
            t0, v0 = keys[i - 1][0], np.asarray(keys[i - 1][1], float)
            t1, v1 = keys[i][0], np.asarray(keys[i][1], float)
            e = keys[i][2] if len(keys[i]) > 2 else ease
            x = (t - t0) / max(1e-9, t1 - t0)
            if e == "s": x = smooth(x)
            elif e == "i": x = x * x
            elif e == "o": x = 1 - (1 - x) * (1 - x)
            elif e == "h": x = 0.0 if t < t1 else 1.0
            return v0 + (v1 - v0) * x
    return np.asarray(keys[-1][1], float)


# ------------------------------------------------------------------ rig
class Rig:
    def __init__(self, path):
        d = json.load(open(path, encoding="utf-8"))
        self.d = d
        self.tr = d["transforms"]
        self.n = len(self.tr)
        self.parent = [-1] * self.n
        stack = []
        for i, t in enumerate(self.tr):
            p = t.get("parent") or ""
            while stack and self.tr[stack[-1]]["name"] != p:
                stack.pop()
            self.parent[i] = stack[-1] if stack else -1
            stack.append(i)
        self.first = {}
        self.count = {}
        for i, t in enumerate(self.tr):
            self.first.setdefault(t["name"], i)        # igual ao C#: o 1o transform com o nome (ordem DFS)
            self.count[t["name"]] = self.count.get(t["name"], 0) + 1
        self.clips = {c["state"]: c for c in d["clips"]}

    def rest(self):
        return Pose(self, [(np.array(t["lp"], float), q_norm(t["lr"]), np.array(t["ls"], float)) for t in self.tr])

    def clip_pose(self, state, t):
        """Pose do clipe ORIGINAL do jogo no tempo t (interpola os quadros do dump)."""
        c = self.clips[state]; fr = c["frames"]
        P = self.rest()
        x = min(max(t, fr[0]["t"]), fr[-1]["t"])
        i = 0
        while i + 1 < len(fr) - 1 and fr[i + 1]["t"] <= x: i += 1
        a, b = fr[i], fr[min(i + 1, len(fr) - 1)]
        u = 0.0 if b["t"] <= a["t"] else (x - a["t"]) / (b["t"] - a["t"])
        for name, va in a["b"].items():
            if self.count.get(name, 0) != 1 and name != "Knife":
                continue
            i0 = self.first[name]
            vb = b["b"].get(name, va)
            if name == "Knife" and abs(va[0]) + abs(va[1]) + abs(va[2]) < 1e-6:
                continue      # o dump guardou o "Knife" do renderer (nome repetido): o osso fica no repouso
            lp = np.array(va[:3]) + (np.array(vb[:3]) - np.array(va[:3])) * u
            lr = q_slerp(va[3:7], vb[3:7], u)
            P.loc[i0] = (lp, lr, P.loc[i0][2])
        P._w = {}
        return P


class Pose:
    def __init__(self, rig, loc):
        self.rig, self.loc, self._w = rig, list(loc), {}

    def copy(self):
        return Pose(self.rig, [(a.copy(), b.copy(), c.copy()) for a, b, c in self.loc])

    def idx(self, name):
        return name if isinstance(name, int) else self.rig.first[name]

    def local(self, name):
        return trs(*self.loc[self.idx(name)])

    def world(self, name):
        i = self.idx(name)
        if i not in self._w:
            p = self.rig.parent[i]
            self._w[i] = (self.world(p) @ trs(*self.loc[i])) if p >= 0 else trs(*self.loc[i])
        return self._w[i]

    def _dirty(self, i):
        self._w = {}

    def set_local(self, name, lp=None, lr=None, ls=None):
        i = self.idx(name); a, b, c = self.loc[i]
        self.loc[i] = (a if lp is None else np.asarray(lp, float), b if lr is None else q_norm(lr), c if ls is None else np.asarray(ls, float))
        self._dirty(i)

    def set_world(self, name, m, keep_scale=True):
        """Poe o osso na matriz de mundo m (espaco holder). A escala local do osso e preservada."""
        i = self.idx(name); p = self.rig.parent[i]
        l = (inv(self.world(p)) @ m) if p >= 0 else m
        lp, lr, ls = decomp(l)
        self.loc[i] = (lp, lr, self.loc[i][2] if keep_scale else ls)
        self._dirty(i)

    def rot_local(self, name, axis, deg):
        """Gira o osso em torno de um eixo LOCAL dele (pos-multiplica)."""
        i = self.idx(name); a, b, c = self.loc[i]
        self.loc[i] = (a, mat_q(q_mat(b) @ R(axis, deg)[:3, :3]), c)
        self._dirty(i)

    def scale(self, name, s):
        i = self.idx(name); a, b, c = self.loc[i]
        self.loc[i] = (a, b, np.array([s, s, s], float))
        self._dirty(i)


# ------------------------------------------------------------------ malhas
class Skin:
    """Malha skinada: v (N,3) no espaco da malha, bw (N,4 indices + 4 pesos), nomes de osso e bindposes."""

    def __init__(self, v, t, bidx, bwgt, bones, bindposes, uv=None, name="", material="default"):
        self.v = np.asarray(v, float).reshape(-1, 3)
        self.t = np.asarray(t, int).reshape(-1, 3)
        self.bidx = np.asarray(bidx, int).reshape(-1, 4)
        self.bwgt = np.asarray(bwgt, float).reshape(-1, 4)
        self.bones = list(bones)
        self.bp = [np.asarray(b, float).reshape(4, 4) for b in bindposes]
        self.uv = None if uv is None else np.asarray(uv, float).reshape(-1, 2)
        self.name, self.material = name, material

    def deform(self, pose):
        mats = np.stack([pose.world(b) @ self.bp[i] if b in pose.rig.first else np.eye(4) for i, b in enumerate(self.bones)])
        vh = np.concatenate([self.v, np.ones((len(self.v), 1))], axis=1)
        out = np.zeros((len(self.v), 3))
        for k in range(4):
            w = self.bwgt[:, k]
            if not w.any(): continue
            m = mats[self.bidx[:, k]]
            out += w[:, None] * np.einsum("nij,nj->ni", m, vh)[:, :3]
        return out


def load_ref_skin(path, material="default"):
    r = json.load(open(path, encoding="utf-8"))
    bw = np.asarray(r["bw"], float).reshape(-1, 8)
    return Skin(r["v"], r["t"], bw[:, :4], bw[:, 4:], r["bones"], r["bindposes"], r.get("uv"), r.get("name", ""), material)


def load_weapon_skins(path):
    m = json.load(open(path, encoding="utf-8"))
    out = []
    for p in m["parts"]:
        bw = np.asarray(p["bw"], float).reshape(-1, 8)
        out.append(Skin(p["v"], p["t"], bw[:, :4], bw[:, 4:], m["bones"], [m["bindposes"][b] for b in m["bones"]], p.get("uv"), p["name"], p["material"]))
    return out, m


# ------------------------------------------------------------------ assar clipes
def reduce_keys(times, vals, tol):
    """Tira chaves que a interpolacao linear reproduz (erro < tol). Mantem a 1a e a ultima."""
    n = len(times)
    if n <= 2: return list(range(n))
    keep = [0]
    i = 0
    while i < n - 1:
        j = n - 1 if False else min(n - 1, i + 1)
        best = j
        k = i + 2
        while k < n:
            ok = True
            for m in range(i + 1, k):
                u = (times[m] - times[i]) / (times[k] - times[i])
                if np.abs(vals[i] + (vals[k] - vals[i]) * u - vals[m]).max() > tol:
                    ok = False; break
            if not ok: break
            best = k; k += 1
        keep.append(best); i = best
    return keep


def bake(rig, length, pose_fn, bones, base, scale_bones=(), tol_p=None, tol_q=2e-4):
    """Roda pose_fn(t) -> Pose em cada quadro (30 qps) e devolve {"osso": {"lp": [[t,x,y,z]], "lr": [[t,x,y,z,w]], ("ls")}}.
    bones: nomes a gravar. Chaves redundantes (lineares) sao removidas; a interpolacao no jogo e LINEAR."""
    n = int(round(length * FPS)) + 1
    times = [min(length, i / FPS) for i in range(n)]
    poses = [pose_fn(t) for t in times]
    out = {}
    for b in bones:
        i = rig.first[b]
        lp = np.array([p.loc[i][0] for p in poses]); lr = np.array([p.loc[i][1] for p in poses]); ls = np.array([p.loc[i][2] for p in poses])
        for k in range(1, n):
            if np.dot(lr[k - 1], lr[k]) < 0: lr[k] = -lr[k]
        tp = tol_p if tol_p is not None else max(1e-5, 2e-4 * float(np.abs(lp).max() + 1e-3))
        kp = reduce_keys(times, lp, tp); kq = reduce_keys(times, lr, tol_q)
        e = {"lp": [[round(times[k], 4)] + [round(float(x), 5) for x in lp[k]] for k in kp],
             "lr": [[round(times[k], 4)] + [round(float(x), 5) for x in lr[k]] for k in kq]}
        if b in scale_bones:
            ks = []
            for k in range(n):
                if k == 0 or np.abs(ls[k] - ls[k - 1]).max() > 1e-6 or k == n - 1:
                    if k > 0 and np.abs(ls[k] - ls[k - 1]).max() > 1e-6 and times[k] - 0.002 > times[k - 1]:
                        ks.append([round(times[k] - 0.002, 4)] + [round(float(x), 5) for x in ls[k - 1]])   # degrau
                    ks.append([round(times[k], 4)] + [round(float(x), 5) for x in ls[k]])
            e["ls"] = ks
        out[b] = e
    return out, poses, times
