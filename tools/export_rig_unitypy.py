"""Extrai o rig de um item do jogo direto dos assets (UnityPy), no MESMO formato que o comando `rig` do
src/ArquipelagoPerdido/Dev/DevBridge.cs grava em jogo (blender/ref/rigs/rig_<item>.json):
  {item, root, renderers:[{name, mesh, rootBone, bones}], transforms:[{name, parent, lp, lr, ls, meshSpace}],
   animationPath, clips:[{state, clip, length, wrap, frames:[{t, b:{nome:[lp xyz, lr xyzw]}}]}]}
Clipes legacy (Animation) amostrados a 30 qps avaliando as curvas Hermite do Unity.

Uso: python tools/export_rig_unitypy.py <path_id do GameObject do item> <nome do item no mod> [saida.json]
  ex.: python tools/export_rig_unitypy.py 1791 Arqbesta blender/ref/rigs/rig_arqbesta.json
Precisa de UnityPy 1.25 + TypeTreeGeneratorAPI (venv da sessao). Os prefabs de itens estao em sharedassets0.assets.

Diferenca em relacao ao dump em jogo: os GameObjects que so seguram um renderer (os filhos diretos da raiz
animada com MeshRenderer/SkinnedMeshRenderer, como "Bow", "Hands", "Arrow", "BowScope"...) sao omitidos de
`transforms` quando o nome deles repete o de um osso, porque animlib.Rig exige nomes de osso unicos.
"""
import json, math, os, sys
import UnityPy
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator
from UnityPy.files.ObjectReader import ObjectReader as ORC

GAME = os.path.expanduser("~/.local/share/Steam/steamapps/common/How to Fish/How to Fish")
DATA = GAME + "/How to Fish_Data"
FPS = 30.0


def setup_env():
    gen = TypeTreeGenerator("6000.4.4f1")
    gen.load_local_game(GAME)
    orig = ORC.generate_monobehaviour_node
    seen = {}

    def fixed(self, mb_node=None):
        node = orig(self, mb_node)
        if id(node) not in seen:
            for ch in node.m_Children:
                if ch.m_Name == "m_Enabled":
                    ch.m_MetaFlag |= 0x4000           # o gerador esquece o align do m_Enabled
            node.m_Children = [c for c in node.m_Children if c.m_Name != "references"]   # SerializeReference
            seen[id(node)] = 1
        return node
    ORC.generate_monobehaviour_node = fixed
    env = UnityPy.load(DATA + "/sharedassets0.assets")
    env.typetree_generator = gen
    return env


# ------------------------------------------------------------------ algebra (matrizes 4x4 como listas de linhas)
def q_mat(q):
    x, y, z, w = q
    n = math.sqrt(x * x + y * y + z * z + w * w) or 1.0
    x, y, z, w = x / n, y / n, z / n, w / n
    return [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
            [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
            [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]


def trs(lp, lr, ls):
    r = q_mat(lr)
    return [[r[0][0] * ls[0], r[0][1] * ls[1], r[0][2] * ls[2], lp[0]],
            [r[1][0] * ls[0], r[1][1] * ls[1], r[1][2] * ls[2], lp[1]],
            [r[2][0] * ls[0], r[2][1] * ls[1], r[2][2] * ls[2], lp[2]],
            [0, 0, 0, 1]]


def mmul(a, b):
    return [[sum(a[i][k] * b[k][j] for k in range(4)) for j in range(4)] for i in range(4)]


def minv(m):
    # inversa geral 4x4 (Gauss-Jordan)
    n = 4
    a = [row[:] + [1.0 if i == j else 0.0 for j in range(n)] for i, row in enumerate(m)]
    for c in range(n):
        p = max(range(c, n), key=lambda r: abs(a[r][c]))
        a[c], a[p] = a[p], a[c]
        pv = a[c][c]
        a[c] = [x / pv for x in a[c]]
        for r in range(n):
            if r != c and a[r][c]:
                f = a[r][c]
                a[r] = [x - f * y for x, y in zip(a[r], a[c])]
    return [row[n:] for row in a]


# ------------------------------------------------------------------ curvas Hermite do Unity
INF = 3.0e38


def eval_curve(keys, t):
    """keys: lista de (time, value, inSlope, outSlope, weightedMode, inWeight, outWeight) com value escalar."""
    if not keys:
        return None
    if t <= keys[0][0]:
        return keys[0][1]
    if t >= keys[-1][0]:
        return keys[-1][1]
    lo, hi = 0, len(keys) - 1
    while hi - lo > 1:
        mid = (lo + hi) // 2
        if keys[mid][0] <= t:
            lo = mid
        else:
            hi = mid
    t0, v0, _, out0, wm0, _, ow0 = keys[lo]
    t1, v1, in1, _, wm1, iw1, _ = keys[hi]
    dt = t1 - t0
    if dt <= 1e-9:
        return v1
    if abs(out0) >= INF or abs(in1) >= INF:
        return v0                                         # tangente infinita = degrau (segura ate a proxima chave)
    u = (t - t0) / dt
    # tangentes ponderadas (Bezier): pesos 1/3 = Hermite classico
    wout = ow0 if (wm0 & 2) else 1.0 / 3.0
    win = iw1 if (wm1 & 1) else 1.0 / 3.0
    if abs(wout - 1.0 / 3.0) < 1e-6 and abs(win - 1.0 / 3.0) < 1e-6:
        m0, m1 = out0 * dt, in1 * dt
        u2, u3 = u * u, u * u * u
        return (2 * u3 - 3 * u2 + 1) * v0 + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * v1 + (u3 - u2) * m1
    # Bezier cubico com pontos de controle ponderados: resolve x(s)=u por bissecao
    x0, x1 = 0.0, 1.0
    p1x, p2x = wout, 1.0 - win
    p1y, p2y = v0 + out0 * dt * wout, v1 - in1 * dt * win
    s_lo, s_hi = 0.0, 1.0
    for _ in range(40):
        s = (s_lo + s_hi) / 2
        xs = 3 * (1 - s) ** 2 * s * p1x + 3 * (1 - s) * s * s * p2x + s ** 3 * x1
        if xs < u:
            s_lo = s
        else:
            s_hi = s
    s = (s_lo + s_hi) / 2
    return (1 - s) ** 3 * v0 + 3 * (1 - s) ** 2 * s * p1y + 3 * (1 - s) * s * s * p2y + s ** 3 * v1


def unpack(curve, comps):
    """Curva vetorial do UnityPy -> uma lista de chaves escalares por componente."""
    out = []
    for c in comps:
        out.append([(k.time, getattr(k.value, c), getattr(k.inSlope, c), getattr(k.outSlope, c), k.weightedMode,
                     getattr(k.inWeight, c), getattr(k.outWeight, c)) for k in curve.m_Curve])
    return out


# ------------------------------------------------------------------ extracao
def main():
    item_pid = int(sys.argv[1])
    item_name = sys.argv[2]
    out = sys.argv[3] if len(sys.argv) > 3 else os.path.join(os.path.dirname(__file__), "..", "blender", "ref", "rigs", f"rig_{item_name.lower()}.json")
    env = setup_env()
    objs = {o.path_id: o for o in env.objects}

    def rd(p):
        return objs[p.path_id].read() if p and p.path_id else None

    def comps(go):
        for c in go.m_Components:
            yield objs[c.component.path_id] if hasattr(c, "component") else objs[c.path_id]

    def comp(go, tname):
        for o in comps(go):
            if o.type.name == tname:
                return o.read()
        return None

    item_go = objs[item_pid].read()
    item_tr = comp(item_go, "Transform")
    # ---- varredura DFS (ordem do GetComponentsInChildren): nome, caminho, componentes
    nodes = []                      # dicts: tr, go, name, path, parent_idx, depth, active

    def walk(tr, path, parent, depth):
        go = rd(tr.m_GameObject)
        name = go.m_Name
        p = (path + "/" + name) if path else name
        i = len(nodes)
        nodes.append({"tr": tr, "go": go, "name": name, "path": p, "parent": parent, "depth": depth, "active": bool(go.m_IsActive),
                      "lp": [tr.m_LocalPosition.x, tr.m_LocalPosition.y, tr.m_LocalPosition.z],
                      "lr": [tr.m_LocalRotation.x, tr.m_LocalRotation.y, tr.m_LocalRotation.z, tr.m_LocalRotation.w],
                      "ls": [tr.m_LocalScale.x, tr.m_LocalScale.y, tr.m_LocalScale.z]})
        for ch in tr.m_Children:
            walk(rd(ch), p, i, depth + 1)
    walk(item_tr, "", -1, 0)
    # ---- renderers skinados (ordem DFS) e raiz = ancestral comum dos ossos (igual ao DevBridge)
    smrs = []
    for n in nodes:
        for o in comps(n["go"]):
            if o.type.name == "SkinnedMeshRenderer":
                smrs.append((n, o.read()))
    byname_tr = {}
    bone_nodes = []
    for n, s in smrs:
        for b in s.m_Bones:
            bt = rd(b)
            key = id(bt)
            node = next((m for m in nodes if m["tr"].m_GameObject.path_id == bt.m_GameObject.path_id), None)
            if node and node not in bone_nodes:
                bone_nodes.append(node)
    root = bone_nodes[0] if bone_nodes else nodes[0]
    # sobe enquanto o pai nao for o item e algum osso estiver sob o pai
    while root["parent"] >= 0 and nodes[root["parent"]]["parent"] >= 0:
        par = nodes[root["parent"]]
        def under(n, anc):
            while n["parent"] >= 0:
                if nodes[n["parent"]] is anc:
                    return True
                n = nodes[n["parent"]]
            return False
        if any(under(b, par) for b in bone_nodes):
            root = par
        else:
            break
    root_idx = nodes.index(root)
    sub = [n for n in nodes if n is root or _is_under(nodes, n, root)]
    # ---- animacao
    anim_node, anim = None, None
    for n in sub:
        a = comp(n["go"], "Animation")
        if a:
            anim_node, anim = n, a
            break
    # ---- transforms exportados: omite os suportes de renderer cujo nome repete um osso
    bone_names = {b["name"] for b in bone_nodes}
    keep = []
    for n in sub:
        is_holder = any(o.type.name in ("MeshRenderer", "SkinnedMeshRenderer") for o in comps(n["go"])) and n not in bone_nodes
        if is_holder and (n["name"] in bone_names or not n["active"]):
            continue
        if not n["active"] and n is not root and any(o.type.name in ("MeshRenderer",) for o in comps(n["go"])) and n["parent"] == root_idx:
            continue
        keep.append(n)
    # matrizes de mundo (relativas ao item) na pose de descanso
    def world_of(n, local=None):
        m = trs(*(local or (n["lp"], n["lr"], n["ls"])))
        if n["parent"] >= 0:
            return mmul(world_of(nodes[n["parent"]]), m)
        return m
    smr0 = smrs[0][0]
    inv_smr0 = minv(world_of(smr0))
    transforms = []
    for n in keep:
        ms = mmul(inv_smr0, world_of(n))
        transforms.append({"name": n["name"], "parent": "" if n is root else nodes[n["parent"]]["name"],
                           "lp": n["lp"], "lr": n["lr"], "ls": n["ls"],
                           "meshSpace": [round(x, 6) for row in ms for x in row]})
    renderers = []
    for n, s in smrs:
        mesh = rd(s.m_Mesh)
        renderers.append({"name": n["name"], "mesh": mesh.m_Name if mesh else "", "rootBone": rd(rd(s.m_RootBone).m_GameObject).m_Name if s.m_RootBone.path_id else "",
                          "bones": [rd(rd(b).m_GameObject).m_Name for b in s.m_Bones]})
    # ---- clipes
    clips = []
    if anim:
        rel = {n["path"][len(anim_node["path"]) + 1:]: n for n in keep if n is not anim_node}
        for a in anim.m_Animations:
            c = rd(a)
            if not c:
                continue
            curves = {}
            for q in c.m_RotationCurves:
                curves.setdefault(q.path, {})["r"] = unpack(q.curve, "xyzw")
            for q in c.m_PositionCurves:
                curves.setdefault(q.path, {})["p"] = unpack(q.curve, "xyz")
            for q in c.m_EulerCurves:
                curves.setdefault(q.path, {})["e"] = unpack(q.curve, "xyz")
            for q in c.m_ScaleCurves:
                curves.setdefault(q.path, {})["s"] = unpack(q.curve, "xyz")
            L = float(c.m_MuscleClip.m_StopTime) if hasattr(c, "m_MuscleClip") else 0.0
            if L <= 0:
                L = max((k[0] for cc in curves.values() for comp_ in cc.values() for comp2 in comp_ for k in comp2), default=0.0)
            nf = max(1, math.ceil(L * FPS - 1e-6))
            frames = []
            for f in range(nf + 1):
                tt = min(L, f / FPS)
                b = {}
                for path, n in rel.items():
                    lp, lr = list(n["lp"]), list(n["lr"])
                    cc = curves.get(path)
                    if cc:
                        if "p" in cc:
                            lp = [eval_curve(cc["p"][i], tt) for i in range(3)]
                        if "r" in cc:
                            q = [eval_curve(cc["r"][i], tt) for i in range(4)]
                            nq = math.sqrt(sum(x * x for x in q)) or 1.0
                            lr = [x / nq for x in q]
                        elif "e" in cc:
                            ex, ey, ez = [math.radians(eval_curve(cc["e"][i], tt)) for i in range(3)]
                            lr = euler_unity(ex, ey, ez)
                    b[n["name"]] = [round(v, 5) for v in lp + lr]
                frames.append({"t": round(tt, 3), "b": b})
            clips.append({"state": c.m_Name, "clip": c.m_Name, "length": round(L, 6), "wrap": "Default", "frames": frames})
            used = sorted({p for p in curves if p in rel})
            missing = sorted({p for p in curves if p not in rel})
            print(f"clip {c.m_Name}: {L:.3f}s, {nf + 1} quadros, {len(used)} transforms animados; curvas fora da lista: {missing}")
    data = {"item": item_name, "root": root["name"], "renderers": renderers, "transforms": transforms,
            "animationPath": f"ArquipelagoPerdido.Holder/{item_name}/{anim_node['name']}" if anim_node else "", "clips": clips}
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    with open(out, "w", encoding="utf-8") as fh:
        json.dump(data, fh, separators=(",", ":"))
    print(f"rig {item_name}: raiz {root['name']}, {len(transforms)} transforms (de {len(sub)}), {len(renderers)} renderers, {len(clips)} clipes -> {out}")
    # conferencia: meshSpace(osso) @ bindpose(osso) deve ser identidade para os ossos do 1o renderer
    s0 = smrs[0][1]
    mesh0 = rd(s0.m_Mesh)
    worst = 0.0
    for bi, b in enumerate(s0.m_Bones):
        bn = rd(rd(b).m_GameObject).m_Name
        t = next((x for x in transforms if x["name"] == bn), None)
        if not t:
            continue
        bp = mesh0.m_BindPose[bi]
        B = [[bp.e00, bp.e01, bp.e02, bp.e03], [bp.e10, bp.e11, bp.e12, bp.e13], [bp.e20, bp.e21, bp.e22, bp.e23], [bp.e30, bp.e31, bp.e32, bp.e33]]
        M = [t["meshSpace"][i * 4:(i + 1) * 4] for i in range(4)]
        P = mmul(M, B)
        err = max(abs(P[i][j] - (1.0 if i == j else 0.0)) for i in range(4) for j in range(4))
        worst = max(worst, err)
    print(f"conferencia meshSpace x bindpose ({renderers[0]['mesh']}): erro maximo {worst:.5f}")


def _is_under(nodes, n, anc):
    while n["parent"] >= 0:
        n = nodes[n["parent"]]
        if n is anc:
            return True
    return False


def euler_unity(x, y, z):
    """Quaternion.Euler (ordem Y X Z do Unity) a partir de radianos."""
    cx, sx = math.cos(x / 2), math.sin(x / 2)
    cy, sy = math.cos(y / 2), math.sin(y / 2)
    cz, sz = math.cos(z / 2), math.sin(z / 2)
    qx = (sx, 0, 0, cx); qy = (0, sy, 0, cy); qz = (0, 0, sz, cz)

    def mul(a, b):
        ax, ay, az, aw = a; bx, by, bz, bw = b
        return (aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx,
                aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz)
    return list(mul(mul(qy, qx), qz))


if __name__ == "__main__":
    main()
