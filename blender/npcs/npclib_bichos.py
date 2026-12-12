"""Helpers dos NPCs bichos (siri, pinguim, papagaio). So o agente dos bichos edita este arquivo.

Convencao de modelagem (Blender): Z para cima, FRENTE do boneco = +Y, lado direito do boneco (ossos *_R) = +X.
A exportacao usa axis="mesh": Blender (x,y,z) -> malha Unity (x,-y,z), igual ao Character do jogo
(rosto em -Y da malha, Eye_L em x<0).

Pesos: cada objeto tem obj["htf_bone"]:
  - nome de um osso ("Head", "Hand_R"...): peso 1 nesse osso (parte rigida);
  - "arm_R"/"arm_L": mistura suave ArmUpper/ArmLower/Hand ao longo de |x| (asas, nadadeiras).
finalize() exporta, preenche bw, junta as partes por material e valida.
"""
import bpy, bmesh, json, math, os, sys
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import htflib as H

ROOT = os.path.dirname(os.path.dirname(HERE))
BONES = ['Body', 'Head', 'Eye_L', 'Eye_R', 'MouthUpper', 'MouthLower', 'ArmUpper_L', 'ArmLower_L', 'Hand_L',
         'ArmUpper_R', 'ArmLower_R', 'Hand_R', 'LegUpper_L', 'LegLower_L', 'Foot_L', 'LegUpper_R', 'LegLower_R', 'Foot_R']
BI = {b: i for i, b in enumerate(BONES)}
PARENT = {'Head': 'Body', 'Eye_L': 'Head', 'Eye_R': 'Head', 'MouthUpper': 'Head', 'MouthLower': 'Head',
          'ArmUpper_L': 'Body', 'ArmLower_L': 'ArmUpper_L', 'Hand_L': 'ArmLower_L',
          'ArmUpper_R': 'Body', 'ArmLower_R': 'ArmUpper_R', 'Hand_R': 'ArmLower_R',
          'LegUpper_L': 'Body', 'LegLower_L': 'LegUpper_L', 'Foot_L': 'LegLower_L',
          'LegUpper_R': 'Body', 'LegLower_R': 'LegUpper_R', 'Foot_R': 'LegLower_R'}
ELBOW, WRIST, SHOULDER = 0.353, 0.58, 0.10

_bone_pos = None

def bone_pos():
    """Posicao de cada osso em coordenadas Blender (x, -y_malha, z), tirada dos bindposes do Character."""
    global _bone_pos
    if _bone_pos is None:
        d = json.load(open(os.path.join(ROOT, "blender", "ref", "Character.json"), encoding="utf-8"))
        bp = d["bindposes"]
        _bone_pos = {}
        for i, b in enumerate(d["bones"]):
            row = bp[i] if isinstance(bp[0], list) else bp[i * 16:(i + 1) * 16]
            m = Matrix([row[r * 4:r * 4 + 4] for r in range(4)]).inverted()
            t = m.translation
            _bone_pos[b] = Vector((t.x, -t.y, t.z))
    return _bone_pos

# ---------------------------------------------------------------- formas
def _finish(name, bm, color, bone, mat="default"):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = H.mesh_from_bm(name, bm)
    o = H.new_obj(name, me, mat, "none")
    o["htf_bone"] = bone
    if color is not None:
        if callable(color):
            H.paint(o, color)
        else:
            H.set_color(o, color)
    return o

def _angles(segs):
    return [2 * math.pi * (i + 0.5) / segs for i in range(segs)]

def lathe(name, rings, segs=12, color=None, bone="Body", mat="default"):
    """Corpo de revolucao em Z. rings: (z, rx, ry_frente, ry_tras[, cy[, cx]])."""
    bm = bmesh.new()
    rs = []
    for r in rings:
        z, rx, ryf, ryb = r[:4]
        cy = r[4] if len(r) > 4 else 0.0
        cx = r[5] if len(r) > 5 else 0.0
        rs.append([bm.verts.new((cx + rx * math.cos(a), cy + (ryf if math.sin(a) > 0 else ryb) * math.sin(a), z)) for a in _angles(segs)])
    for a, b in zip(rs, rs[1:]):
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(rs[0]); bm.faces.new(rs[-1])
    return _finish(name, bm, color, bone, mat)

def tube(name, pts, radii, segs=8, color=None, bone="Body", up=(0, 0, 1), mat="default"):
    """Tubo ao longo de pts. radii: r ou (r_horizontal, r_vertical) por ponto (relativo a 'up')."""
    pts = [Vector(p) for p in pts]
    n = len(pts)
    bm = bmesh.new()
    rs = []
    for i, p in enumerate(pts):
        t = (pts[1] - pts[0]) if i == 0 else (pts[-1] - pts[-2]) if i == n - 1 else (pts[i + 1] - pts[i - 1])
        t.normalize()
        upv = Vector(up)
        if abs(t.dot(upv)) > 0.95:
            upv = Vector((0, 1, 0))
        u = t.cross(upv).normalized()
        v = u.cross(t).normalized()
        r = radii[i]
        ru, rv = r if isinstance(r, (tuple, list)) else (r, r)
        rs.append([bm.verts.new(p + u * ru * math.cos(a) + v * rv * math.sin(a)) for a in _angles(segs)])
    for a, b in zip(rs, rs[1:]):
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(rs[0]); bm.faces.new(rs[-1])
    return _finish(name, bm, color, bone, mat)

def ell(name, loc, radii, segs=10, rings=6, color=None, bone="Body", rot=(0, 0, 0), mat="default"):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=1.0)
    m = Matrix.Translation(loc) @ Matrix.Rotation(math.radians(rot[2]), 4, 'Z') @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y') \
        @ Matrix.Rotation(math.radians(rot[0]), 4, 'X') @ Matrix.Diagonal((radii[0], radii[1], radii[2], 1))
    bm.transform(m)
    return _finish(name, bm, color, bone, mat)

def ico(name, loc, r, color=None, bone="Body", mat="default", sub=1):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
    bm.transform(Matrix.Translation(loc))
    return _finish(name, bm, color, bone, mat)

def box(name, loc, size, color=None, bone="Body", rot=(0, 0, 0), bevel=0.0, mat="default"):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bm.transform(Matrix.Diagonal((size[0], size[1], size[2], 1)))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=1, affect='EDGES')
    m = Matrix.Translation(loc) @ Matrix.Rotation(math.radians(rot[2]), 4, 'Z') @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y') \
        @ Matrix.Rotation(math.radians(rot[0]), 4, 'X')
    bm.transform(m)
    return _finish(name, bm, color, bone, mat)

def slab(name, outline, offset, color=None, bone="Body", mat="default"):
    """Poligono (lista de pontos 3D, convexo ou quase) extrudado pelo vetor offset."""
    bm = bmesh.new()
    off = Vector(offset)
    a = [bm.verts.new(Vector(p)) for p in outline]
    b = [bm.verts.new(Vector(p) + off) for p in outline]
    n = len(a)
    bm.faces.new(a); bm.faces.new(b)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((a[i], a[j], b[j], b[i]))
    return _finish(name, bm, color, bone, mat)

def feather(name, base, d, nrm, L, W, T, color=None, bone="Body", mat="default", tip=None, taper=0.3):
    """Pena/placa pontuda: sai de 'base' na direcao d, achatada na direcao nrm. tip: cor do terco final."""
    base = Vector(base); d = Vector(d).normalized(); nrm = Vector(nrm).normalized()
    s = nrm.cross(d).normalized(); nrm = d.cross(s).normalized()
    prof = [(0.0, taper * W), (0.3 * L, 0.5 * W), (0.72 * L, 0.45 * W)]
    bm = bmesh.new()
    def mk(off):
        rows = [(bm.verts.new(base + d * a - s * w + nrm * off), bm.verts.new(base + d * a + s * w + nrm * off)) for a, w in prof]
        return rows, bm.verts.new(base + d * L + nrm * off * 0.4)
    (ta, tt), (ba, bt) = mk(T / 2), mk(-T / 2)
    for rows, tipv in ((ta, tt), (ba, bt)):
        for r0, r1 in zip(rows, rows[1:]):
            bm.faces.new((r0[0], r0[1], r1[1], r1[0]))
        bm.faces.new((rows[-1][0], rows[-1][1], tipv))
    bm.faces.new((ta[0][0], ta[0][1], ba[0][1], ba[0][0]))
    for k in (0, 1):
        for i in range(len(prof) - 1):
            bm.faces.new((ta[i][k], ta[i + 1][k], ba[i + 1][k], ba[i][k]))
        bm.faces.new((ta[-1][k], tt, bt, ba[-1][k]))
    col = color
    if tip is not None:
        col = lambda c, n, f: tip if (c - base).dot(d) > 0.6 * L else color
    return _finish(name, bm, col, bone, mat)

def arc_shell(name, rows, n=8, thick=0.012, color=None, bone="Body", mat="default"):
    """Casca (avental, etc.) em arco: rows = (z, ang0_graus, ang1_graus, rx, ry[, cy]); 90 graus = frente (+Y)."""
    bm = bmesh.new()
    outer, inner = [], []
    for r in rows:
        z, a0, a1, rx, ry = r[:5]
        cy = r[5] if len(r) > 5 else 0.0
        ro, ri = [], []
        for i in range(n + 1):
            a = math.radians(a0 + (a1 - a0) * i / n)
            ro.append(bm.verts.new((rx * math.cos(a), cy + ry * math.sin(a), z)))
            ri.append(bm.verts.new(((rx - thick) * math.cos(a), cy + (ry - thick) * math.sin(a), z)))
        outer.append(ro); inner.append(ri)
    m = len(rows)
    for k in range(m - 1):
        for i in range(n):
            bm.faces.new((outer[k][i], outer[k][i + 1], outer[k + 1][i + 1], outer[k + 1][i]))
            bm.faces.new((inner[k][i], inner[k][i + 1], inner[k + 1][i + 1], inner[k + 1][i]))
        bm.faces.new((outer[k][0], inner[k][0], inner[k + 1][0], outer[k + 1][0]))
        bm.faces.new((outer[k][n], inner[k][n], inner[k + 1][n], outer[k + 1][n]))
    for k in (0, m - 1):
        for i in range(n):
            bm.faces.new((outer[k][i], outer[k][i + 1], inner[k][i + 1], inner[k][i]))
    return _finish(name, bm, color, bone, mat)

def xform(o, m):
    o.data.transform(m)
    o.data.update()
    return o

def rot_about(o, pivot, axis, deg):
    p = Vector(pivot)
    return xform(o, Matrix.Translation(p) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-p))

def mirror(o):
    """Copia espelhada em X; troca _R <-> _L no osso."""
    me = o.data.copy()
    me.transform(Matrix.Diagonal((-1, 1, 1, 1)))
    me.flip_normals()
    me.update()
    c = H.new_obj(o.name + "_m", me, o["htf_mat"], "none")
    b = o["htf_bone"]
    c["htf_bone"] = b[:-2] + ("_L" if b.endswith("_R") else "_R") if b[-2:] in ("_R", "_L") else b
    return c

def with_mirror(objs):
    return list(objs) + [mirror(o) for o in objs]

def front(c, cy=0.0, half=60.0):
    """True se o centro da face esta dentro de +-half graus da frente (+Y)."""
    return abs(math.degrees(math.atan2(c.y - cy, c.x)) - 90.0) < half

# ---------------------------------------------------------------- pesos
def _ramp(t, a, b):
    return 0.0 if t <= a else 1.0 if t >= b else (t - a) / (b - a)

def arm_weights(x, side, blend=0.045):
    t = abs(x)
    w_low = _ramp(t, ELBOW - blend, ELBOW + blend)
    w_hand = _ramp(t, WRIST - blend, WRIST + blend)
    ws = [("ArmUpper_" + side, 1 - w_low), ("ArmLower_" + side, w_low * (1 - w_hand)), ("Hand_" + side, w_low * w_hand)]
    return [(BI[b], w) for b, w in ws if w > 1e-4]

def weights_for(bone, x, y, z):
    if bone in BI:
        return [(BI[bone], 1.0)]
    if bone in ("arm_R", "arm_L"):
        return arm_weights(x, bone[-1])
    raise ValueError("osso desconhecido: " + bone)

def finalize(npc_id, objs):
    """Exporta assets/models/npc_<id>.htfm com bw, juntando partes por material. Retorna (path, tris)."""
    path = os.path.join(ROOT, "assets", "models", f"npc_{npc_id}.htfm")
    objs = [o for o in objs if o.type == 'MESH']
    data = H.export_model(path, objects=objs, axis="mesh")
    merged = {}
    for part, o in zip(data["parts"], objs):
        bone = o["htf_bone"]
        v = part["v"]
        nv = len(v) // 3
        bw = []
        for i in range(nv):
            ws = weights_for(bone, v[3 * i], v[3 * i + 1], v[3 * i + 2])
            ws = sorted(ws, key=lambda t: -t[1])[:4]
            s = sum(w for _, w in ws)
            ids = [b for b, _ in ws] + [0] * (4 - len(ws))
            wv = [round(w / s, 4) for _, w in ws] + [0.0] * (4 - len(ws))
            wv[0] = round(wv[0] + (1.0 - sum(wv)), 4)
            bw.extend(ids + wv)
        m = merged.setdefault(part["material"], {"name": f"npc_{npc_id}" + ("" if part["material"] == "default" else "_" + part["material"]),
                                                 "material": part["material"], "collider": "none", "v": [], "n": [], "uv": [], "t": [], "bw": []})
        base = len(m["v"]) // 3
        m["v"] += v; m["n"] += part["n"]; m["uv"] += part["uv"]; m["bw"] += bw
        m["t"] += [i + base for i in part["t"]]
    data["parts"] = [merged[k] for k in sorted(merged)]
    data["skeleton"] = "Character"
    data["bones"] = BONES
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, separators=(",", ":"))
    tris = sum(len(p["t"]) // 3 for p in data["parts"])
    ok = validate(path)
    print(f"[npc] npc_{npc_id}: {len(data['parts'])} partes ({', '.join(p['name'] for p in data['parts'])}), {tris} triangulos, pesos {'OK' if ok else 'ERRO'}")
    return path, tris

def validate(path):
    d = json.load(open(path, encoding="utf-8"))
    ok = True
    used = set()
    for p in d["parts"]:
        nv = len(p["v"]) // 3
        bw = p.get("bw")
        if bw is None or len(bw) != 8 * nv:
            print(f"[npc] ERRO {p['name']}: bw ausente ou tamanho errado"); ok = False; continue
        bad = 0
        for i in range(nv):
            ids, ws = bw[8 * i:8 * i + 4], bw[8 * i + 4:8 * i + 8]
            if any((not float(b).is_integer()) or b < 0 or b > 17 for b in ids) or abs(sum(ws) - 1.0) > 1e-3 or min(ws) < 0:
                bad += 1
            used.update(int(b) for b, w in zip(ids, ws) if w > 0)
        if max(p["t"]) >= nv:
            print(f"[npc] ERRO {p['name']}: indice de triangulo fora"); ok = False
        if bad:
            print(f"[npc] ERRO {p['name']}: {bad} vertices com bw invalido"); ok = False
        print(f"[npc]   {p['name']}: {nv} vertices, {len(p['t']) // 3} tris, material {p['material']}")
    miss = [b for i, b in enumerate(BONES) if i not in used]
    print(f"[npc]   ossos usados: {len(used)}/18" + (f" (sem geometria: {miss})" if miss else ""))
    return ok

# ---------------------------------------------------------------- previa
def _pose_mats(pose):
    """pose: {osso: Matrix 4x4 de rotacao (Blender)}. Retorna matriz de skinning por indice de osso."""
    bp = bone_pos()
    out = {}
    def get(b):
        if b in out:
            return out[b]
        par = get(PARENT[b]) if b in PARENT else Matrix.Identity(4)
        loc = Matrix.Translation(bp[b]) @ pose.get(b, Matrix.Identity(4)) @ Matrix.Translation(-bp[b])
        out[b] = par @ loc
        return out[b]
    return [get(b) for b in BONES]

def load_htfm(path, pose=None):
    d = json.load(open(path, encoding="utf-8"))
    mats = _pose_mats(pose) if pose else None
    objs = []
    for p in d["parts"]:
        v, t, uv = p["v"], p["t"], p["uv"]
        n = len(v) // 3
        verts = [Vector((v[3 * i], -v[3 * i + 1], v[3 * i + 2])) for i in range(n)]
        if mats and "bw" in p:
            bw = p["bw"]
            verts = [sum(((mats[int(bw[8 * i + k])] @ verts[i]) * bw[8 * i + 4 + k] for k in range(4) if bw[8 * i + 4 + k] > 0), Vector())
                     for i in range(n)]
        me = bpy.data.meshes.new(p["name"])
        me.from_pydata(verts, [], [(t[i], t[i + 2], t[i + 1]) for i in range(0, len(t), 3)])
        uvl = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li in poly.loop_indices:
                vi = me.loops[li].vertex_index
                uvl.data[li].uv = (uv[2 * vi], uv[2 * vi + 1])
        me.materials.append(H.palette_material())
        o = bpy.data.objects.new(p["name"], me)
        objs.append(o)
    return objs

def load_ref(name="Character", pose=None):
    d = json.load(open(os.path.join(ROOT, "blender", "ref", name + ".json"), encoding="utf-8"))
    tmp = {"parts": [{"name": name, "v": d["v"], "t": d["t"], "uv": d["uv"], "bw": d["bw"]}]}
    p = os.path.join("D:/tools/tmp", "_ref_" + name + ".json")
    os.makedirs(os.path.dirname(p), exist_ok=True)
    json.dump(tmp, open(p, "w"))
    return load_htfm(p, pose)

def place(objs, x, z, rotz_deg):
    root = bpy.data.objects.new("root", None)
    bpy.context.scene.collection.objects.link(root)
    for o in objs:
        c = o.copy()
        bpy.context.scene.collection.objects.link(c)
        c.parent = root
    root.location = (x, 0, z)
    root.rotation_euler = (0, 0, math.radians(rotz_deg))
    return root

def render_ortho(path, center, width, height, px_per_m=360, bg=(0.62, 0.68, 0.72)):
    sc = bpy.context.scene
    cd = bpy.data.cameras.new("cam"); cd.type = 'ORTHO'
    cam = bpy.data.objects.new("cam", cd); sc.collection.objects.link(cam)
    cam.location = (center[0], -30, center[1])
    cam.rotation_euler = (math.radians(90), 0, 0)
    rx, ry = int(width * px_per_m), int(height * px_per_m)
    cd.ortho_scale = max(width, height)
    sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_shadows = False; sh.show_cavity = True; sh.cavity_type = 'WORLD'
    sh.background_type = 'VIEWPORT'; sh.background_color = bg
    sc.world = sc.world or bpy.data.worlds.new("w")
    sc.world.use_nodes = False
    sc.world.color = bg
    sc.render.resolution_x, sc.render.resolution_y = rx, ry
    sc.render.resolution_percentage = 100
    sc.render.filepath = path
    sc.view_settings.view_transform = 'Standard'
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)
    print("[npc] previa:", path)
