"""Helpers de modelagem low-poly e da prancha de previa das iscas (Arquipelago Perdido).

Tudo em metros, espaco Blender. As iscas sao exportadas com axis="mesh": Blender (x,y,z) -> malha (x,-y,z).
"""
import math
import random
import sys
from pathlib import Path

import bpy
import bmesh
from mathutils import Vector

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
sys.path.insert(0, str(HERE.parent))
import htflib as H  # noqa: E402

STEEL = '#b4bcc2'
IRON = '#616f76'
INK = '#111416'
BRASS = '#f0bb50'
GOLD = '#ffe8a1'
BRONZE = '#a88439'
IVORY = '#ebdec1'
BONE = '#fff6e0'
ICE = '#a1e5ff'
FROST = '#e0f8ff'


class Part:
    def __init__(self, name, material='default'):
        self.name, self.material = name, material
        self.verts, self.faces, self.colors = [], [], []

    def face(self, indices, color):
        self.faces.append(tuple(indices))
        self.colors.append(color)

    def loft(self, rows, color, caps=True, closed=False):
        """Liga aneis de mesmo tamanho. color: str ou f(k, j) (k = faixa, -1/ultimo = tampas)."""
        start = len(self.verts)
        n = len(rows[0])
        for row in rows:
            self.verts.extend(tuple(p) for p in row)
        shade = color if callable(color) else (lambda k, j: color)
        m = len(rows)
        if caps in (True, 'start') and not closed:
            self.face([start + i for i in reversed(range(n))], shade(-1, 0))
        for k in range(m if closed else m - 1):
            for j in range(n):
                a, b = start + k * n + j, start + k * n + (j + 1) % n
                k2 = (k + 1) % m
                c, d = start + k2 * n + (j + 1) % n, start + k2 * n + j
                self.face((a, b, c, d), shade(k, j))
        if caps in (True, 'end') and not closed:
            end = start + (m - 1) * n
            self.face([end + i for i in range(n)], shade(m - 1, 0))

    def build(self):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata([tuple(v) for v in self.verts], [], self.faces)
        mesh.update()
        # normais para fora, ilha por ilha (o jogo faz culling de face traseira)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bm.faces.ensure_lookup_table()
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        seen, flips = set(), 0
        for f0 in bm.faces:
            if f0.index in seen:
                continue
            island, stack = [], [f0]
            seen.add(f0.index)
            while stack:
                f = stack.pop()
                island.append(f)
                for e in f.edges:
                    for g in e.link_faces:
                        if g.index not in seen:
                            seen.add(g.index)
                            stack.append(g)
            cen = sum((f.calc_center_median() for f in island), Vector()) / len(island)
            vol = sum((f.calc_center_median() - cen).dot(f.normal) * f.calc_area() for f in island)
            if vol < 0:
                bmesh.ops.reverse_faces(bm, faces=island)
                flips += 1
        bm.to_mesh(mesh)
        bm.free()
        if flips:
            print(f'[baits] {self.name}: {flips} ilhas viradas')
        obj = H.new_obj(self.name, mesh, self.material, 'none')
        H.paint(obj, lambda c, n, f: self.colors[f.index])
        return obj


def bands(colors):
    """Cor por faixa do loft (k), repetindo a primeira/ultima nas tampas."""
    return lambda k, j: colors[min(max(k, 0), len(colors) - 1)]


def tube(part, points, radii, color, sides=6, phase=0.0, caps=True):
    """Secao poligonal transportada ao longo de um caminho. radii: numero ou (ru, rv) por ponto."""
    points = [Vector(p) for p in points]
    first = (points[1] - points[0]).normalized()
    guide = Vector((1, 0, 0)) if abs(first.x) < .85 else Vector((0, 1, 0))
    rows = []
    for i, (p, r) in enumerate(zip(points, radii)):
        tangent = (points[min(i + 1, len(points) - 1)] - points[max(0, i - 1)]).normalized()
        u = (guide - tangent * guide.dot(tangent)).normalized()
        v = tangent.cross(u)
        ru, rv = (r, r) if isinstance(r, (float, int)) else r
        rows.append([p + ru * math.cos(a) * u + rv * math.sin(a) * v
                     for a in [phase + math.tau * j / sides for j in range(sides)]])
        guide = u
    part.loft(rows, color, caps=caps)


def cone(part, base, tip, radius, color, sides=4, tipcolor=None, cap=False):
    """Espinho: leque de triangulos ate um vertice (sem tampa por padrao: a base fica enterrada)."""
    base, tip = Vector(base), Vector(tip)
    t = (tip - base).normalized()
    g = Vector((1, 0, 0)) if abs(t.x) < .85 else Vector((0, 1, 0))
    u = (g - t * g.dot(t)).normalized()
    v = t.cross(u)
    s = len(part.verts)
    for j in range(sides):
        a = math.tau * j / sides
        part.verts.append(tuple(base + radius * (math.cos(a) * u + math.sin(a) * v)))
    part.verts.append(tuple(tip))
    for j in range(sides):
        part.face((s + j, s + (j + 1) % sides, s + sides), tipcolor if (tipcolor and j % 2) else color)
    if cap:
        part.face([s + j for j in reversed(range(sides))], color)


def ring(part, center, a, b, wire, color, n=8, sides=4):
    """Argola fechada (elipse com semi-eixos vetoriais a, b)."""
    center, a, b = Vector(center), Vector(a), Vector(b)
    normal = a.cross(b).normalized()
    rows = []
    for i in range(n):
        t = math.tau * i / n
        radial = (math.cos(t) * a + math.sin(t) * b)
        p = center + radial
        rd = radial.normalized()
        rows.append([p + wire * (math.cos(s) * rd + math.sin(s) * normal)
                     for s in [math.tau * j / sides + math.pi / sides for j in range(sides)]])
    part.loft(rows, color, closed=True)


def lathe(part, profile, color, sides=8, center=(0, 0), sx=1.0, sy=1.0, phase=0.0, caps=True):
    """Torneado em torno de Z. profile: [(z, r)...]."""
    rows = [[(center[0] + r * sx * math.cos(a), center[1] + r * sy * math.sin(a), z)
             for a in [phase + math.tau * j / sides for j in range(sides)]] for z, r in profile]
    part.loft(rows, color, caps=caps)


def blob(part, center, radii, color, seg=8, rings=5, noise=0.0, seed=0, phase=0.0):
    """Elipsoide facetado com polos em leque. Devolve as fileiras de vertices (Vector) para espetar coisas."""
    rnd = random.Random(seed)
    c = Vector(center)
    shade = color if callable(color) else (lambda k, j: color)
    s = len(part.verts)
    rows = []
    for i in range(rings):
        lat = math.radians(-90 + 180 * (i + 1) / (rings + 1))
        row = []
        for j in range(seg):
            a = phase + math.tau * j / seg
            f = 1 + rnd.uniform(-noise, noise)
            row.append(c + Vector((radii[0] * math.cos(lat) * math.cos(a) * f,
                                   radii[1] * math.cos(lat) * math.sin(a) * f,
                                   radii[2] * math.sin(lat) * f)))
        rows.append(row)
        part.verts.extend(tuple(p) for p in row)
    bot, top = len(part.verts), len(part.verts) + 1
    part.verts.append(tuple(c - Vector((0, 0, radii[2]))))
    part.verts.append(tuple(c + Vector((0, 0, radii[2]))))
    for j in range(seg):
        j2 = (j + 1) % seg
        part.face((bot, s + j2, s + j), shade(0, j))
        for i in range(rings - 1):
            a, b = s + i * seg + j, s + i * seg + j2
            part.face((a, b, b + seg, a + seg), shade(i + 1, j))
        e = s + (rings - 1) * seg
        part.face((e + j, e + j2, top), shade(rings, j))
    return rows


def slab(part, outline, layers, to3d, color, caps=True):
    """Silhueta 2D extrudada com chanfro. layers: [(profundidade, escala)...]; to3d(u, v, d) -> ponto."""
    if sum(a * d - b * c for (a, b), (c, d) in zip(outline, outline[1:] + outline[:1])) < 0:
        outline = outline[::-1]
    cu = sum(u for u, v in outline) / len(outline)
    cv = sum(v for u, v in outline) / len(outline)
    rows = [[to3d(cu + (u - cu) * s, cv + (v - cv) * s, d) for u, v in outline] for d, s in layers]
    part.loft(rows, color, caps=caps)


def hook(part, top, length, gape, azim, wire, color=STEEL, sides=4, barb=True):
    """Anzol em J pendurado de `top`, dobrando para o azimute dado (graus, plano XY)."""
    top = Vector(top)
    d = Vector((math.cos(math.radians(azim)), math.sin(math.radians(azim)), 0))
    r = gape / 2
    zc = -(length - r)
    path = [(0, 0), (0, zc)]
    path += [(r + r * math.cos(math.radians(a)), zc + r * math.sin(math.radians(a))) for a in (225, 270, 315, 360)]
    tip = (gape * .96, zc + r * 1.25)
    path.append(tip)
    pts = [top + d * x + Vector((0, 0, z)) for x, z in path]
    tube(part, pts, [wire] * (len(pts) - 1) + [.0005], color, sides)
    if barb:
        b0 = top + d * (gape * .97) + Vector((0, 0, tip[1] - r * .25))
        b1 = top + d * (gape * .74) + Vector((0, 0, tip[1] - r * .78))
        cone(part, b0, b1, wire * .9, color, 3)


def line_eye(part, z, y=0.0, radius=.008, wire=.0024, color=STEEL, x=0.0):
    """Argola da linha no plano YZ, com a base em z."""
    ring(part, (x, y, z + radius), (0, radius, 0), (0, 0, radius), wire, color, 8, 4)


def export(name, parts):
    objects = [p.build() for p in parts]
    bpy.context.view_layer.update()
    data = H.export_model(str(ROOT / 'assets/models' / f'{name}.htfm'), objects=objects, axis='mesh')
    return objects, data


# ---------------------------------------------------------------- previa
def rgb(color):
    return (*[H._srgb_to_lin(c) for c in H.hexrgb(color)], 1)


def pigment(color, glow=False, graphic=False):
    key = f'bait_{color}_{glow}_{graphic}'
    mat = bpy.data.materials.get(key)
    if mat:
        return mat
    mat = bpy.data.materials.new(key)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    surface = nodes.get('Principled BSDF')
    surface.inputs['Base Color'].default_value = rgb(color)
    surface.inputs['Roughness'].default_value = .76
    if glow or graphic:
        surface.inputs['Emission Color'].default_value = rgb(color)
        surface.inputs['Emission Strength'].default_value = .55 if glow else 1
    if graphic:
        emit = nodes.new('ShaderNodeEmission')
        emit.inputs['Color'].default_value = rgb(color)
        mat.node_tree.links.new(emit.outputs[0], nodes.get('Material Output').inputs['Surface'])
    return mat


def colorize(objects):
    palette = H.palette()
    for obj in objects:
        slots = {}
        mesh = obj.data
        for face in mesh.polygons:
            u, v = mesh.uv_layers.active.data[face.loop_start].uv
            x = min(31, max(0, int(u * 32)))
            y = min(31, max(0, 31 - int(v * 32)))
            color = '#%02x%02x%02x' % tuple(round(c * 255) for c in palette[y * 32 + x][2])
            if color not in slots:
                slots[color] = len(mesh.materials)
                mesh.materials.append(pigment(color, obj.get('htf_mat') == 'glow'))
            face.material_index = slots[color]


def baits_sheet(entries, out='baits.png', size=(1800, 1240), samples=16):
    """entries: [(titulo, legenda, objetos, giro_z_graus)] - 4 colunas x 2 linhas."""
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = samples
    sc.cycles.use_denoising = True
    sc.cycles.max_bounces = 4
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'PNG'
    sc.render.filepath = str(ROOT / 'build/previews' / out)
    sc.view_settings.view_transform = 'Standard'
    sc.world = bpy.data.worlds.new('Ambient')
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes.get('Background')
    bg.inputs[0].default_value = rgb('#e0eafa')
    bg.inputs[1].default_value = .72

    direction = Vector((1, -.42, .30)).normalized()
    data = bpy.data.cameras.new('Preview')
    cam = bpy.data.objects.new('Preview', data)
    sc.collection.objects.link(cam)
    cam.location = direction * 12
    cam.rotation_euler = (-direction).to_track_quat('-Z', 'Y').to_euler()
    data.type = 'ORTHO'
    data.ortho_scale = 6.3
    sc.camera = cam
    rot = cam.rotation_euler.to_quaternion()
    right, up = rot @ Vector((1, 0, 0)), rot @ Vector((0, 1, 0))

    def pos(x, y, d):
        return x * right + y * up + d * direction

    def rectangle(x1, y1, x2, y2, c, d=-1.2):
        m = bpy.data.meshes.new('Paper')
        m.from_pydata([pos(x, y, d) for x, y in [(x1, y1), (x2, y1), (x2, y2), (x1, y2)]], [], [(0, 1, 2, 3)])
        o = bpy.data.objects.new('Paper', m)
        sc.collection.objects.link(o)
        m.materials.append(pigment(c, graphic=True))
        o.visible_diffuse = False

    def label(content, x, y, size, color, align='LEFT'):
        curve = bpy.data.curves.new('Caption', 'FONT')
        curve.body = content
        curve.size = size
        curve.align_x = align
        curve.materials.append(pigment(color, graphic=True))
        obj = bpy.data.objects.new('Caption', curve)
        sc.collection.objects.link(obj)
        obj.location = pos(x, y, -1.0)
        obj.rotation_euler = cam.rotation_euler
        obj.visible_diffuse = False

    rectangle(-4, -3, 4, 3, '#eeeae0', -1.4)
    label('Iscas do arquipélago', -2.94, 1.81, .30, '#233a3b')
    label('ARQUIPÉLAGO PERDIDO', 2.94, 1.85, .073, '#526961', 'RIGHT')
    rectangle(-2.94, 1.68, 2.94, 1.688, '#577063')
    tops = (1.60, -.20)
    colw = 5.88 / 4
    for i in range(1, 4):
        rectangle(-2.94 + i * colw - .003, -1.99, -2.94 + i * colw + .003, 1.57, '#c3c4b6')
    rectangle(-2.94, tops[1], 2.94, tops[1] + .004, '#bdbfb1')
    for i, (title, sub, objs, turn) in enumerate(entries):
        colorize(objs)
        col, row = i % 4, i // 4
        cx = -2.94 + (col + .5) * colw
        cy = tops[row] - .74
        spin = Vector((0, 0, 1))
        from mathutils import Matrix
        m = Matrix.Rotation(math.radians(turn), 3, spin)
        points = [m @ v.co for o in objs for v in o.data.vertices]
        a, b = min(v.dot(right) for v in points), max(v.dot(right) for v in points)
        lo, hi = min(v.dot(up) for v in points), max(v.dot(up) for v in points)
        scale = min(1.22 / (b - a), 1.26 / (hi - lo))
        shift = pos(cx - scale * (a + b) / 2, cy - scale * (lo + hi) / 2, 0)
        for o in objs:
            o.rotation_euler = (0, 0, math.radians(turn))
            o.scale = (scale,) * 3
            o.location = shift
        label(title, cx - colw / 2 + .09, tops[row] - 1.56, .112, '#253c3c')
        label(sub, cx - colw / 2 + .09, tops[row] - 1.69, .066, '#586b64')

    def light(name, loc, energy, size, color):
        ld = bpy.data.lights.new(name, 'AREA')
        ld.energy = energy
        ld.shape = 'DISK'
        ld.size = size
        ld.color = H.hexrgb(color)
        obj = bpy.data.objects.new(name, ld)
        sc.collection.objects.link(obj)
        obj.location = loc
        obj.rotation_euler = (-Vector(loc)).to_track_quat('-Z', 'Y').to_euler()

    light('Softbox', (5, -4.5, 5.5), 470, 5, '#fff2dc')
    light('Rim', (2, 4, 4), 260, 4, '#dcf4ff')
    bpy.ops.render.render(write_still=True)
    print('[baits] previa:', sc.render.filepath)
