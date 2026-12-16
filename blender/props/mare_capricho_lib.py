"""Reexportação das camadas visuais da Maré. Coordenadas HTFM (Y para cima)."""
import json
from pathlib import Path
from collections import defaultdict
from math import pi, atan2, sin, cos
import numpy as np
from mathutils.geometry import delaunay_2d_cdt
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import bpy
import htflib as h
import mare_dinamica

MODELS = Path(__file__).resolve().parents[2] / "assets" / "models"


def load(name):
    return json.loads((MODELS / (name + ".htfm")).read_text())


def islands(v, faces):
    # Reconecta vértices separados pelo exportador em quinas e trocas de cor.
    links = defaultdict(list)
    for i, p in enumerate(v):
        links[tuple(p)].append(i)
    for i, j, k in faces:
        for a, b in [(i, j), (j, k), (k, i)]:
            links[tuple(v[a])].append(b)
    seen = set()
    for i in range(len(v)):
        if i in seen:
            continue
        stack, group = [i], set()
        while stack:
            j = stack.pop()
            if j not in group:
                group.add(j)
                stack.extend(links[tuple(v[j])])
        seen.update(group)
        yield sorted(group)


def arrays(p):
    return (np.array(p["v"], float).reshape(-1, 3), np.array(p["t"]).reshape(-1, 3),
            np.array(p["uv"]).reshape(-1, 2))


def update(p, v, t, uv):
    v = v.round(5)
    a, b, c = v[t].transpose(1, 0, 2)
    normals = np.cross(b-a, c-a)
    lengths = np.linalg.norm(normals, axis=1)
    assert lengths.min() > 1e-10, p["name"]
    normals /= lengths[:, None]
    n = np.zeros_like(v)
    n[t] = normals[:, None]
    if not np.all((n[t]*normals[:, None]).sum(axis=2) > .999):
        # O chanfro quebra o plano dos quadriláteros das emendas.
        v, uv = v[t.ravel()], uv[t.ravel()]
        t = np.arange(t.size).reshape(-1, 3)
        n = normals.repeat(3, axis=0)
    for key, x in zip(("v", "n", "t", "uv"), (v, n.round(4), t, uv)):
        p[key] = x.ravel().tolist()


def outline(xy, triangles, styles):
    # Retriangula apenas os contornos visíveis, sem as diagonais dos discos
    # sobrepostos nem as interseções que elas geraram nos aros.
    tree = BVHTree.FromPolygons([(p.x, p.y, 0) for p in xy], triangles, all_triangles=True)
    edges = {}
    for face, style in zip(triangles, styles):
        for a, b in zip(face, face[1:]+face[:1]):
            key = min(a, b), max(a, b)
            if key in edges and edges[key] == style:
                del edges[key]
            else:
                edges[key] = style
    neighbors = defaultdict(set)
    for a, b in edges:
        neighbors[a].add(b)
        neighbors[b].add(a)
    for i in list(neighbors):
        if len(neighbors[i]) != 2:
            continue
        a, b = neighbors[i]
        u, w = xy[a]-xy[i], xy[b]-xy[i]
        if u.dot(w) < 0 and abs(u.cross(w)) < .00004*(u-w).length:
            del neighbors[i]
            neighbors[a].remove(i)
            neighbors[b].remove(i)
            neighbors[a].add(b)
            neighbors[b].add(a)
    idx = {k: i for i, k in enumerate(neighbors)}
    lines = [(idx[i], idx[j]) for i in neighbors for j in neighbors[i] if i < j]
    points, _, faces, *_ = delaunay_2d_cdt([xy[i] for i in neighbors], lines, [], 1, .00002)
    for face in faces:
        a, b, c = (points[i] for i in face)
        m = (a+b+c)/3
        _, _, hit, _ = tree.ray_cast((m.x, m.y, 1), (0, 0, -1))
        if hit is not None:
            yield (c, b, a), styles[hit]


def inlay(p, height):
    # Marchetaria: corta as faces escondidas na projeção do desenho original.
    # Preserva o pixel UV da face de cima, inclusive nas interseções.
    v, t, uv = arrays(p)
    top = np.array(p["n"])[1::3][t[:, 0]] > .99
    side = (v[t, 1].max(axis=1) < 0)
    coord, faces, colors, order = {}, [], [], []
    for f in t[top]:
        faces.append([coord.setdefault(tuple(v[i, [0, 2]]), len(coord)) for i in f[::-1]])
        colors.append(uv[f[0]])
        order.append(v[f[0], 1])
    xy, _, triangles, *_ = delaunay_2d_cdt(
        [Vector(q) for q in coord], [], faces, 1, .0003, False)
    # Consulta a malha de origem para resolver também anéis coplanares.
    # A faixa fina da borda tem precedência sobre o fundo de mesma altura.
    projected = v[:, [0, 2, 1]]
    if p["name"] == "03_Rosa_dos_ventos":
        r = np.linalg.norm(projected[:, :2], axis=1)
        trim = np.isin(r.round(2), [23.02, 23.16, 23.76, 23.95])
        projected[trim, 2] += .0005
    source = BVHTree.FromPolygons(projected.tolist(), t[top].tolist(), all_triangles=True)
    verts, result, uvs, ids = [], [], [], {}

    def add(points, color, normal=()):
        face = []
        for pt in points:
            key = (*pt, *color, *normal)
            if key not in ids:
                ids[key] = len(verts)
                verts.append(pt)
                uvs.append(color)
            face.append(ids[key])
        result.append(face)

    visible, styles = [], []
    for face in triangles:
        a, b, c = (xy[j] for j in face)
        m = (a+b+c)/3
        _, _, i, _ = source.ray_cast((m.x, m.y, 1), (0, 0, -1))
        if i is None:
            continue
        # Os traços da borda cruzam por cima do anel luminoso.
        y = .108 if order[i] == .054 else height
        visible.append(face)
        styles.append((y, tuple(colors[i])))
    for face, (y, color) in outline(xy, visible, styles):
        add([(pt.x, y, pt.y) for pt in face], color)
    for f in t[side]:
        add(v[f]*[24.04/24.02, 1, 24.04/24.02], uv[f[0]], p["n"][3*f[0]:3*f[0]+3])
    update(p, np.array(verts), np.array(result), np.array(uvs))


def emblem(q, level):
    # Quatro losangos sobre cada lado curvo do destroço.
    center = q.mean(0)
    axis = center * [1, 0, 1]
    axis /= np.linalg.norm(axis)
    r = center @ axis
    target = (14.505 + level*.032) if r > 14 else (13.355 - level*.032)
    return q + axis*(target-r)


def hardware(p):
    v, t, uv = arrays(p)
    for ids in islands(v, t):
        q = v[ids]
        c = q.mean(0)
        lo, hi = min(q[:, 1]), max(q[:, 1])
        if np.linalg.norm(c[[0, 2]]) < 10:
            # Caixotes. Aros inferiores desencontrados e diagonais em relevo.
            angle = round((atan2(c[2], c[0])-pi/8)/(pi/2))*pi/2+pi/8
            x, y = np.array([cos(angle), 0, sin(angle)]), np.array([-sin(angle), 0, cos(angle)])
            if lo == .05:
                q[:, 1] += .075 if c @ y < 0 else .245
            elif lo > .8:
                q[:, 1] += .042
            else:
                sign = np.sign(c @ x - 7.7)
                diagonal = ((q-c) @ y) @ (q[:, 1]-c[1])
                q += sign*x*(.086 if diagonal > 0 else -.013)
        elif lo == hi:
            q[:, 1] += .033  # rebites
        elif lo < 0:
            # Os montantes envolvem os postes de madeira.
            a = round(atan2(c[2], c[0])/(pi/4))*pi/4
            along = np.array([-sin(a), 0, cos(a)])
            q += np.outer(np.sign((q-c) @ along)*.024, along)
        elif lo < 1:
            q = emblem(q, { .368: 0, .4736: 1, .66: 3 }[lo])
        else:
            # As duas tampas de cada travessa terminam dentro dos montantes.
            a = round(atan2(c[2], c[0])/(pi/4))*pi/4
            along = np.array([-sin(a), 0, cos(a)])
            end = ((q-c) @ along) > 0
            shift = q[end].mean(0)-q[~end].mean(0)
            q -= np.outer(np.where(end, 1, -1), shift/np.linalg.norm(shift)*.06)
        v[ids] = q
    update(p, v, t, uv)


def deck(parts):
    _, wood, rose, seals, _, iron = parts
    inlay(wood, .027)
    inlay(rose, .054)
    v, t, uv = arrays(seals)
    for ids in islands(v, t):
        if min(v[ids, 1]) < .1:
            v[ids, 1] = .081
        else:
            v[ids] = emblem(v[ids], 2)
    update(seals, v, t, uv)
    hardware(iron)


def stands(parts):
    p = parts[2]
    v, t, uv = arrays(p)
    for ids in islands(v, t):
        q = v[ids]
        lo, hi = min(q[:, 1]), max(q[:, 1])
        if lo == hi and lo > 6:
            q[:, 1] += .02
        elif (lo, hi) in [(6.36, 6.44), (8.49, 8.57)]:
            r = np.linalg.norm(q[0, [0, 2]])
            offset = .019 if round(r, 3) in (26.715, 36.215) else -.019
            q[:, [0, 2]] *= 1 + offset/r
        elif (lo, hi) in [(6.83, 7.1), (8.89, 9.16)]:
            q[:, 1] += .02
        v[ids] = q
    update(p, v, t, uv)


def sky(parts):
    # Descola as três fitas que se cruzam e uma partícula junto ao astrolábio.
    for p, selected in [(parts[1], [109, 454, 519]), (parts[2], [200])]:
        v, t, uv = arrays(p)
        starts = set(t[selected, 0])
        for ids in islands(v, t):
            if starts.intersection(ids):
                v[ids, 1] += .18
        update(p, v, t, uv)


def barrier(parts):
    # Casca exterior contínua. Chanfrar a espessura pela face de dentro
    # evita paredes coincidentes sem abrir frestas entre os cacos.
    for p in parts:
        if not p["name"].startswith("Painel_"):
            continue
        v, t, uv = arrays(p)
        r = np.linalg.norm(v, axis=1)
        inner = r < .994
        q = v[inner]
        c = np.unique(q, axis=0).mean(0)
        foot = q[:, 1] == -.3
        q += (c-q)*.014
        q *= (.988/np.linalg.norm(q, axis=1))[:, None]
        q[foot, 1] = -.3
        base = q[foot][:, [0, 2]]
        base *= (np.sqrt(.988**2-.3**2)/np.linalg.norm(base, axis=1))[:, None]
        q[np.ix_(foot, [0, 2])] = base
        v[inner] = q
        update(p, v, t, uv)


def invocation(parts):
    p = parts[2]
    v, t, uv = arrays(p)
    v[v[:, 1] == .036, 1] = .06
    update(p, v, t, uv)


def restore_layers():
    # Recria apenas as partes decorativas a partir das fontes intocadas.
    # Os dados de colisão, marcadores e pivôs permanecem no JSON de origem.
    for name, fix, edited in [
        ("mare_conves", deck, (1, 2, 3, 5)), ("mare_plateia", stands, (2,)),
        ("mare_firmamento", sky, (1, 2)), ("fx_mare_invocacao", invocation, (2,)),
        ("fx_mare_barreira", barrier, range(32)),
    ]:
        model = load(name)
        parts = model["parts"]
        h.clear_scene()
        if fix in (deck, stands, sky):
            path = Path(__file__).with_name("Mare_Invertida.blend")
            with bpy.data.libraries.load(str(path)) as (_, data):
                data.objects = [parts[i]["name"] for i in edited]
            for obj in data.objects:
                bpy.context.scene.collection.objects.link(obj)
        else:
            maker = mare_dinamica.invocation if fix is invocation else mare_dinamica.barrier
            maker()
        graph = bpy.context.evaluated_depsgraph_get()
        for i in edited:
            p = parts[i]
            obj = bpy.data.objects[p["name"]]
            fresh = h._part_data(obj, graph)
            assert p["collider"] == fresh["collider"] == "none"
            assert p["material"] == fresh["material"]
            parts[i] = fresh
        fix(parts)
        pos = np.concatenate([arrays(p)[0] for p in parts])
        model["bounds"] = {"min": pos.min(0).tolist(), "max": pos.max(0).tolist()}
        path = MODELS / (name + ".htfm")
        output = json.dumps(model, separators=(",", ":"))
        if output != path.read_text():
            path.write_text(output)
        print(name, sum(len(p["t"])//3 for p in parts), model["bounds"])
