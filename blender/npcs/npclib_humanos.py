"""Helpers dos NPCs humanos (pescadora, velho_gelo, capitao_caveira). So o agente dos humanos edita este arquivo.

Convencao deste arquivo: tudo e modelado no Blender com Z para cima, FRENTE do boneco = +Y, braco "_L" em x<0
(igual ao Character do jogo depois de (x,-y,z)). A exportacao usa axis="mesh" (Blender (x,y,z) -> malha (x,-y,z)).
Pesos: objeto com propriedade htf_bone="<osso>" = rigido (peso 1); sem ela = copia do Character.json (BoneRef).
"""
import bpy, bmesh, json, math, os, random, sys
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
BLENDER_DIR = os.path.dirname(HERE)
ROOT = os.path.dirname(BLENDER_DIR)
sys.path.insert(0, BLENDER_DIR)
import htflib as H

BONES = ['Body', 'Head', 'Eye_L', 'Eye_R', 'MouthUpper', 'MouthLower', 'ArmUpper_L', 'ArmLower_L', 'Hand_L',
         'ArmUpper_R', 'ArmLower_R', 'Hand_R', 'LegUpper_L', 'LegLower_L', 'Foot_L', 'LegUpper_R', 'LegLower_R', 'Foot_R']
# pivos dos ossos em coordenadas Blender deste arquivo (inversa do bindpose, y trocado de sinal)
PIVOT = {'Body': (0, 0, .49), 'Head': (0, 0, 1.09), 'Eye_L': (-.04, .085, 1.281), 'Eye_R': (.04, .085, 1.281),
         'MouthUpper': (0, .04, 1.23), 'MouthLower': (0, .04, 1.21),
         'ArmUpper_L': (-.1, 0, 1.0), 'ArmLower_L': (-.353, 0, 1.0), 'Hand_L': (-.58, 0, 1.0),
         'ArmUpper_R': (.1, 0, 1.0), 'ArmLower_R': (.353, 0, 1.0), 'Hand_R': (.58, 0, 1.0),
         'LegUpper_L': (-.06, 0, .49), 'LegLower_L': (-.06, 0, .26), 'Foot_L': (-.06, 0, 0),
         'LegUpper_R': (.06, 0, .49), 'LegLower_R': (.06, 0, .26), 'Foot_R': (.06, 0, 0)}
REF_JSON = os.path.join(BLENDER_DIR, "ref", "Character.json")


def side(s):
    return "R" if s > 0 else "L"


# ------------------------------------------------------------------ aneis
def _sgn_pow(c, e):
    return math.copysign(abs(c) ** e, c)


def ring_z(z, rx, ry, cx=0.0, cy=0.0, seg=10, flat_front=True, sq=1.0, slope=0.0):
    """Anel no plano XY (eixo Z). flat_front: uma face chata virada para +Y. slope: z += slope*(y-cy)."""
    ph = math.pi / 2 - math.pi / seg if flat_front else math.pi / 2
    out = []
    for i in range(seg):
        a = ph + 2 * math.pi * i / seg
        px, py = rx * _sgn_pow(math.cos(a), sq), ry * _sgn_pow(math.sin(a), sq)
        out.append(Vector((cx + px, cy + py, z + slope * py)))
    return out


def ring_x(x, ry, rz, cy=0.0, cz=1.0, seg=8, sq=1.0):
    out = []
    ph = math.pi / seg
    for i in range(seg):
        a = ph + 2 * math.pi * i / seg
        out.append(Vector((x, cy + ry * _sgn_pow(math.cos(a), sq), cz + rz * _sgn_pow(math.sin(a), sq))))
    return out


def ring_y(y, rx, rz, cx=0.0, cz=0.0, seg=8, sq=1.0):
    out = []
    ph = math.pi / seg
    for i in range(seg):
        a = ph + 2 * math.pi * i / seg
        out.append(Vector((cx + rx * _sgn_pow(math.sin(a), sq), y, cz + rz * _sgn_pow(math.cos(a), sq))))
    return out


def zig(ring, amt, off=0):
    """Pontas alternadas (pelo / barba / pano rasgado): escala radial alternada."""
    c = sum(ring, Vector()) / len(ring)
    return [c + (p - c) * (1 + amt if (i + off) % 2 == 0 else 1 - amt) for i, p in enumerate(ring)]


def xform(rings, M):
    return [[M @ p for p in r] for r in rings]


def jit(rings, amt, seed=1):
    rnd = random.Random(seed)
    return [[p + Vector((rnd.uniform(-amt, amt), rnd.uniform(-amt, amt), rnd.uniform(-amt, amt))) for p in r] for r in rings]


def surf_y(x, rx, ry, cy=0.0):
    """y da frente de uma elipse (rx, ry, centro cy) na posicao x."""
    t = max(0.0, 1 - (x / rx) ** 2)
    return cy + ry * math.sqrt(t)


# ------------------------------------------------------------------ objetos
def _finish(o, bone, mat):
    o["htf_mat"] = mat
    o["htf_col"] = "none"
    if bone:
        o["htf_bone"] = bone
    return o


def loft(name, rings, color=None, colors=None, caps=(True, True), cap_colors=None, bone=None, mat="default", paint=None):
    """Costura aneis (listas de pontos de mesmo tamanho). colors: cor por faixa (entre anel k e k+1).
    paint: fn(centro, normal, faixa) -> cor (faixa -1/-2 = tampas). A orientacao das faces e corrigida sozinha."""
    bm = bmesh.new()
    vr = [[bm.verts.new(p) for p in r] for r in rings]
    n = len(rings[0])
    bands = []
    for k in range(len(rings) - 1):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((vr[k][i], vr[k][j], vr[k + 1][j], vr[k + 1][i]))
            bands.append(k)
    if caps[0]:
        bm.faces.new(list(reversed(vr[0]))); bands.append(-1)
    if caps[1]:
        bm.faces.new(vr[-1]); bands.append(-2)
    bm.normal_update()
    cen = sum((v.co for v in bm.verts), Vector()) / len(bm.verts)
    vote = sum(f.calc_area() * (f.calc_center_median() - cen).dot(f.normal) for f in bm.faces)
    if vote < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    me = H.mesh_from_bm(name, bm)
    o = H.new_obj(name, me, mat, "none")
    nb = len(rings) - 1

    def fn(c, nrm, f):
        b = bands[f.index]
        if paint:
            return paint(c, nrm, b)
        if b < 0:
            if cap_colors:
                return cap_colors[0 if b == -1 else 1]
            if colors:
                return colors[0 if b == -1 else nb - 1]
            return color
        return colors[b] if colors else color
    H.paint(o, fn)
    return _finish(o, bone, mat)


def tube_z(name, spec, cx=0.0, seg=10, **kw):
    """spec: [(z, rx, ry[, cy])]"""
    rk = {k: kw.pop(k) for k in ("flat_front", "sq") if k in kw}
    return loft(name, [ring_z(s[0], s[1], s[2], cx, s[3] if len(s) > 3 else 0.0, seg, **rk) for s in spec], **kw)


def tube_x(name, s, spec, seg=8, **kw):
    """spec: [(x, ry, rz[, cy, cz])], s = +1 direita / -1 esquerda (x espelhado)."""
    rk = {k: kw.pop(k) for k in ("sq",) if k in kw}
    return loft(name, [ring_x(s * p[0], p[1], p[2], p[3] if len(p) > 3 else 0.0, p[4] if len(p) > 4 else 1.0, seg, **rk) for p in spec], **kw)


def tube_y(name, spec, cx=0.0, seg=8, **kw):
    """spec: [(y, rx, rz, cz)]"""
    rk = {k: kw.pop(k) for k in ("sq",) if k in kw}
    return loft(name, [ring_y(p[0], p[1], p[2], cx, p[3], seg, **rk) for p in spec], **kw)


def box(name, size, loc, color, bone=None, rot=(0, 0, 0), mat="default"):
    o = H.prim("cube", name, size=size, loc=loc, rot=rot, mat=mat, color=color)
    return _finish(o, bone, mat)


def ball(name, r, loc, color, bone=None, scale=(1, 1, 1), rot=(0, 0, 0), mat="default", kind="ico", segments=8, rings=5):
    o = H.prim(kind, name, size=scale, loc=loc, rot=rot, mat=mat, color=color, radius=r, segments=segments, rings=rings)
    return _finish(o, bone, mat)


def cyl(name, r, depth, loc, color, bone=None, rot=(0, 0, 0), seg=8, r2=None, mat="default", scale=(1, 1, 1)):
    o = H.prim("cyl", name, size=scale, loc=loc, rot=rot, mat=mat, color=color, radius=r, radius2=r2, depth=depth, segments=seg)
    return _finish(o, bone, mat)


# ------------------------------------------------------------------ rosto
def eye(s, r=0.034, color="#eeeeee", pupil="#000000", pr=0.013, look=(0, 0)):
    """Olho esbugalhado do jogo, centrado no osso Eye_L/Eye_R (o jogo pisca escalando o osso)."""
    b = "Eye_" + side(s)
    p = PIVOT[b]
    o = ball("eye" + side(s), r, p, color, bone=b, kind="sphere", segments=8, rings=6, rot=(90, 0, 0))
    q = ball("pupil" + side(s), pr, (p[0] + look[0], p[1] + r - pr * 0.45, p[2] + look[1]), pupil, bone=b, kind="sphere",
             segments=6, rings=4, rot=(90, 0, 0), scale=(1, 1, 0.6))
    return [o, q]


def lip(name, z, half_w, smile, bone, color, y_of_x, hz=0.0055, hy=0.011, n=5, dy=0.0):
    rings = []
    for i in range(n):
        x = -half_w + 2 * half_w * i / (n - 1)
        t = x / half_w
        zc = z + smile * t * t
        yc = y_of_x(x) + dy
        k = 1.0 if 0 < i < n - 1 else 0.55
        rings.append([Vector((x, yc + hy, zc - hz * k)), Vector((x, yc + hy, zc + hz * k)),
                      Vector((x, yc - hy, zc + hz * k)), Vector((x, yc - hy, zc - hz * k))])
    return loft(name, rings, color=color, bone=bone)


# ------------------------------------------------------------------ exportacao + validacao
def export_npc(npc_id, objs):
    """Exporta com htflib (pesos do Character por proximidade), aplica os ossos rigidos (htf_bone) e junta as
    partes por material (1 parte 'default' + 1 'glow' se houver)."""
    bpy.context.view_layer.update()
    path = os.path.join(ROOT, "assets", "models", f"npc_{npc_id}.htfm")
    objs = [o for o in objs if o.type == 'MESH']
    ref = H.BoneRef(REF_JSON)
    data = H.export_model(path, objects=objs, bone_ref=ref, axis="mesh")
    merged = {}
    for part, o in zip(data["parts"], objs):
        nv = len(part["v"]) // 3
        b = o.get("htf_bone")
        if b:
            bw = [BONES.index(b), 0, 0, 0, 1.0, 0.0, 0.0, 0.0] * nv
        else:
            src = part["bw"]
            bw = []
            for i in range(nv):
                idx = [int(round(x)) for x in src[8 * i:8 * i + 4]]
                w = [max(0.0, float(x)) for x in src[8 * i + 4:8 * i + 8]]
                # malha "de pano/pele": olho e boca nunca puxam; viram cabeca
                idx = [1 if 2 <= b_ <= 5 else b_ for b_ in idx]
                t = sum(w)
                w = [x / t for x in w] if t > 1e-6 else [1.0, 0.0, 0.0, 0.0]
                idx = [idx[j] if w[j] > 0 else 0 for j in range(4)]
                bw += idx + [round(x, 5) for x in w]
        m = merged.setdefault(part["material"], {"name": f"npc_{npc_id}" + ("" if part["material"] == "default" else "_" + part["material"]),
                                                 "material": part["material"], "collider": "none",
                                                 "v": [], "n": [], "uv": [], "t": [], "bw": []})
        off = len(m["v"]) // 3
        m["v"] += part["v"]; m["n"] += part["n"]; m["uv"] += part["uv"]; m["bw"] += bw
        m["t"] += [i + off for i in part["t"]]
    data["parts"] = [merged[k] for k in sorted(merged)]
    data["skeleton"] = "Character"
    data["bones"] = BONES
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, separators=(",", ":"))
    return path


def validate(path):
    d = json.load(open(path, encoding="utf-8"))
    ok = True
    nt = 0
    used = set()
    for p in d["parts"]:
        nv = len(p["v"]) // 3
        nt += len(p["t"]) // 3
        bw = p.get("bw")
        if bw is None or len(bw) != 8 * nv:
            print(f"[npc] ERRO {p['name']}: bw ausente ou de tamanho errado"); ok = False; continue
        bad = 0
        for i in range(nv):
            idx = bw[8 * i:8 * i + 4]; w = bw[8 * i + 4:8 * i + 8]
            if any((not isinstance(b, int)) or b < 0 or b > 17 for b in idx) or abs(sum(w) - 1) > 1e-3 or min(w) < 0:
                bad += 1
            used.update(b for b, x in zip(idx, w) if x > 0)
        if max(p["t"]) >= nv:
            bad += 1
        if bad:
            print(f"[npc] ERRO {p['name']}: {bad} vertices com bw invalido"); ok = False
    b = d["bounds"]
    print(f"[npc] {os.path.basename(path)}: {len(d['parts'])} parte(s) {[p['material'] for p in d['parts']]}, {nt} triangulos, "
          f"altura {b['max'][2]:.3f} m (pes z={b['min'][2]:.3f}), largura x {b['min'][0]:.2f}..{b['max'][0]:.2f}, "
          f"ossos usados {len(used)}/18 {'OK' if len(used) == 18 else sorted(set(range(18)) - used)}, bw {'OK' if ok else 'FALHOU'}")
    return ok, nt


# ------------------------------------------------------------------ folha de conferencia
def _rot_about(p, axis, deg):
    return Matrix.Translation(p) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-Vector(p))


def test_pose():
    """Pose de teste (bracos para baixo, cabeca virada, boca aberta, perna a frente) para conferir os pesos."""
    I = Matrix.Identity(4)
    M = [I.copy() for _ in BONES]
    head = _rot_about(PIVOT['Head'], 'Z', 28)
    for b in (1, 2, 3, 4, 5):
        M[b] = head
    M[5] = head @ Matrix.Translation((0, 0, -0.02))
    aL = _rot_about(PIVOT['ArmUpper_L'], 'Y', -72)
    aR = _rot_about(PIVOT['ArmUpper_R'], 'Y', 50)
    eR = aR @ _rot_about(PIVOT['ArmLower_R'], 'Z', 70)
    M[6] = M[7] = M[8] = aL
    M[9] = aR; M[10] = M[11] = eR
    lL = _rot_about(PIVOT['LegUpper_L'], 'X', -28)
    M[12] = lL; M[13] = M[14] = lL @ _rot_about(PIVOT['LegLower_L'], 'X', 35)
    return M


def load_model(path, pose=None, ref=False):
    """Carrega .htfm exportado (ou json de ref do jogo) como um objeto Blender (frente +Y)."""
    d = json.load(open(path, encoding="utf-8"))
    parts = [d] if ref else d["parts"]
    verts, faces, uvs = [], [], []
    for p in parts:
        v, t, uv, bw = p["v"], p["t"], p["uv"], p.get("bw")
        off = len(verts)
        for i in range(len(v) // 3):
            co = Vector((v[3 * i], -v[3 * i + 1], v[3 * i + 2]))
            if pose and bw:
                acc = Vector()
                for j in range(4):
                    w = bw[8 * i + 4 + j]
                    if w > 0:
                        acc += w * (pose[int(bw[8 * i + j])] @ co)
                co = acc
            verts.append(co)
            uvs.append((uv[2 * i], uv[2 * i + 1]))
        faces += [(t[i] + off, t[i + 2] + off, t[i + 1] + off) for i in range(0, len(t), 3)]
    name = os.path.splitext(os.path.basename(path))[0]
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    uvl = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        for li in poly.loop_indices:
            uvl.data[li].uv = uvs[me.loops[li].vertex_index]
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def sheet(out, paths, refs, pose=None, angles=(0, -40, -90), cell=(1.45, 1.74), px=420, labels=None, zc=0.75):
    """Linhas = angulos (frente, 3/4, perfil). Colunas = boneco original do jogo + cada NPC."""
    H.clear_scene()
    mat = H.palette_material()
    cols = [("ref", refs)] + [(p, None) for p in paths]
    for r, ang in enumerate(angles):
        for c, (p, rf) in enumerate(cols):
            objs = [load_model(x, pose, ref=True) for x in rf] if rf else [load_model(p, pose)]
            for o in objs:
                o.data.materials.append(mat)
                o.rotation_euler = (0, 0, math.radians(ang))
                o.location = (-c * cell[0], 0, -r * cell[1])
    sc = bpy.context.scene
    if labels:
        tm = bpy.data.materials.new("_txt"); tm.diffuse_color = (1, 1, 1, 1)
        for c, lb in enumerate(labels):
            cu = bpy.data.curves.new("t", 'FONT'); cu.body = lb; cu.size = 0.085; cu.align_x = 'CENTER'
            t = bpy.data.objects.new("t", cu); sc.collection.objects.link(t)
            t.location = (-c * cell[0], 0.6, zc + cell[1] / 2 - 0.13); t.rotation_euler = (math.radians(90), 0, math.radians(180))
            cu.materials.append(tm)
    nc, nr = len(cols), len(angles)
    cam_data = bpy.data.cameras.new("cam"); cam_data.type = 'ORTHO'
    W, Hh = nc * cell[0], nr * cell[1]
    cam_data.ortho_scale = max(W, Hh * (nc * px * cell[0] / cell[1]) / (nr * px)) if False else W
    cam = bpy.data.objects.new("cam", cam_data); sc.collection.objects.link(cam)
    cx = -(nc - 1) * cell[0] / 2
    cz = zc - (nr - 1) * cell[1] / 2
    cam.location = (cx, 20, cz)
    cam.rotation_euler = (math.radians(90), 0, math.radians(180))
    sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'
    sh.show_shadows = False
    sh.show_cavity = True; sh.cavity_type = 'BOTH'
    w = bpy.data.worlds.new("_w"); w.color = (0.42, 0.47, 0.52); sc.world = w
    sh.background_type = 'WORLD'
    sc.render.resolution_x = int(nc * px)
    sc.render.resolution_y = int(nc * px * Hh / W)
    sc.render.filepath = out
    sc.view_settings.view_transform = 'Standard'
    bpy.ops.render.render(write_still=True)
    print(f"[npc] previa: {out}")
