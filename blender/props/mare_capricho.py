"""blender --background --factory-startup --python blender/props/mare_capricho.py"""
import sys
from pathlib import Path
from math import pi, tau, sin, cos, sqrt, radians
from random import Random

import bpy
from mathutils import Matrix, Vector

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent)]
import htflib as h
from mare_dinamica import Mesh, polar, pairs, Z, CYAN, MINT, TEAL, ICE, WHITE, CORAL
from mare_capricho_lib import MODELS, arrays, load, restore_layers

PREVIEWS = HERE.parents[1] / "build" / "previews"


def import_model(name):
    objs = []
    for part in load(name)["parts"]:
        v, t, uv = arrays(part)
        mesh = bpy.data.meshes.new(part["name"])
        mesh.from_pydata(v[:, [0, 2, 1]].tolist(), [], t[:, [0, 2, 1]].tolist())
        mesh.update()
        layer = mesh.uv_layers.new()
        for loop in mesh.loops:
            layer.data[loop.index].uv = uv[loop.vertex_index]
        obj = h.new_obj(part["name"], mesh, part["material"], part["collider"])
        obj["model"] = name
        objs.append(obj)
    return objs


def material(kind, intensity, additive):
    mat = h.palette_material().copy()
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex = next(n for n in nt.nodes if n.type == "TEX_IMAGE")
    bsdf.inputs["Specular IOR Level"].default_value = .1
    if kind == "glow" and additive:
        emit = nt.nodes.new("ShaderNodeEmission")
        emit.inputs[1].default_value = intensity
        nt.links.new(tex.outputs[0], emit.inputs[0])
        add = nt.nodes.new("ShaderNodeAddShader")
        nt.links.new(emit.outputs[0], add.inputs[0])
        nt.links.new(nt.nodes.new("ShaderNodeBsdfTransparent").outputs[0], add.inputs[1])
        nt.links.new(add.outputs[0], nt.nodes.get("Material Output").inputs[0])
    elif kind == "glow":
        nt.links.new(tex.outputs[0], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = intensity
    if additive:
        mat.cycles.emission_sampling = "NONE"
        if kind != "glow":
            nt.links.new(tex.outputs[0], bsdf.inputs["Emission Color"])
            bsdf.inputs["Emission Strength"].default_value = .45
    return mat


def preview(deck, size, width, target=(0, 0, 0), elev=0, azim=-90):
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 12 if deck else 32
    sc.cycles.max_bounces = 2 if deck else 0
    sc.cycles.transparent_max_bounces = 16
    sc.cycles.use_denoising = deck
    sc.view_settings.view_transform = "Khronos PBR Neutral"
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = False
    world = sc.world.node_tree
    mix = world.nodes.new("ShaderNodeMixRGB")
    world.links.new(world.nodes.new("ShaderNodeLightPath").outputs["Is Camera Ray"], mix.inputs[0])
    mix.inputs[1].default_value = (.32, .48, .7, 1)
    mix.inputs[2].default_value = (.004, .018, .046, 1) if deck else (.003, .008, .026, 1)
    world.links.new(mix.outputs[0], world.nodes.get("Background").inputs[0])
    mats = {}
    for obj in sc.objects:
        if obj.type != "MESH":
            continue
        strength = {"fx_mare_plancton": 3.3, "fx_mare_fitas": 1.35,
                    "fx_mare_runas": 1.55}.get(obj["model"], 1.1)
        key = obj["htf_mat"], strength
        if key not in mats:
            mats[key] = material(*key, not deck)
        obj.data.materials.append(mats[key])
    for rotation, power, color in [((.5, -.58, -.3), 2.65, (1, .88, .77)),
                                   ((-1.1, .4, .25), 1.7, (.42, .79, 1))]:
        lamp = bpy.data.lights.new("sol", "SUN")
        lamp.energy, lamp.color, lamp.angle = power, color, .12
        obj = bpy.data.objects.new("sol", lamp)
        sc.collection.objects.link(obj)
        obj.rotation_euler = rotation
    cam = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
    sc.collection.objects.link(cam)
    cam.data.type, cam.data.ortho_scale, cam.data.clip_end = "ORTHO", width, 500
    view = polar(radians(azim), cos(radians(elev)), sin(radians(elev)))
    cam.location = Vector(target) + view*150
    cam.rotation_euler = (-view).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam

    nodes = bpy.data.node_groups.new("brilho", "CompositorNodeTree")
    sc.compositing_node_group = nodes
    nodes.interface.new_socket(name="Image", in_out="OUTPUT", socket_type="NodeSocketColor")
    glare = nodes.nodes.new("CompositorNodeGlare")
    glare.inputs["Type"].default_value = "Fog Glow"
    glare.inputs["Threshold"].default_value = 1.18 if deck else .72
    glare.inputs["Strength"].default_value = .42 if deck else .85
    glare.inputs["Size"].default_value = .58
    nodes.links.new(nodes.nodes.new("CompositorNodeRLayers").outputs[0], glare.inputs[0])
    nodes.links.new(glare.outputs[0], nodes.nodes.new("NodeGroupOutput").inputs[0])
    suffix = "_conves" if deck else ""
    sc.render.filepath = str(PREVIEWS / f"mare_capricho{suffix}.png")
    bpy.ops.render.render(write_still=True)


def arena():
    h.clear_scene()
    import_model("mare_conves")
    import_model("mare_plateia")
    preview(True, (1920, 1620), 80, (0, 0, 11.3), 49, -78)


def glyph(mesh, center, x, y, accent):
    # Gota vazada, semente e espuma quebrando sob ela.
    contour = [(0, .97), (-.43, .35), (-.44, .01), (-.26, -.22),
               (0, -.3), (.26, -.22), (.44, .01), (.43, .35)]
    p = center + y*.2
    mesh.strip([[p + (x*u+y*(v-.2))*k for k in (1, .57)] for u, v in contour],
               [accent], True)
    mesh.face(WHITE, p+y*.24, p-x*.115, p-y*.16, p+x*.115)
    wave = [(-1, -.27), (-.55, -.45), (-.26, -.37), (.22, -.61),
            (.56, -.49), (1, -.09)]
    mesh.strip([[center+x*u+y*(v-d), center+x*u+y*v]
                for (u, v), d in zip(wave, (.025, .25, .23, .26, .19, .025))], [ICE])


def runes():
    rings, plaques = [], Mesh()
    for j, (r, z, tint) in enumerate([(1, .004, CYAN), (.72, .008, MINT), (.46, .012, CYAN)]):
        m = Mesh()
        for k in range(12):
            a = (k + (.5 if j == 1 else 0))*tau/12
            radial, tangent = polar(a), polar(a+pi/2)
            # Dentes mais longos nas direções cardeais.
            rows = []
            for i in range(9):
                b = a + i*tau/96
                w = (.034 if i in (0, 8) else .023)
                rows.append([polar(b, r, z), polar(b, r-w, z)])
            m.strip(rows, lambda i: [ICE if i in (0, 7) else tint])
            for i in (1, 2, 6, 7):
                edge = rows[i][1]
                x = polar(a+i*tau/96+pi/2, .008)
                length = (.042 if i in (1, 7) else .021)*(1-j*.2)
                tip = edge - polar(a+i*tau/96, length)
                m.face(WHITE, edge-x, tip-x*.52, tip+x*.52, edge+x)
            foot = rows[0][1]
            w = .03 if j < 2 else .019
            l = (.175 if k % 3 == 0 else .104)*(1-j*.16)
            tip = foot-radial*l
            p = foot-radial*.031
            m.face(WHITE, foot, p+tangent*w, tip)
            m.face(CORAL if k % 3 == 0 else tint, foot, tip, p-tangent*w)
            b = a+pi/12
            size = (.094, .081, .059)[j]
            glyph(m, polar(b, r-.055-size, z), polar(b-pi/2, size),
                  polar(b, size), MINT if j != 1 else CYAN)
            # Arcos descontínuos sob as ondas.
            rr = r-(.238, .217, .173)[j]
            m.strip([[polar(b+i*.079, rr+offset, z) for offset in (0, -.009)]
                     for i in range(-2, 3)], [tint])
        if j == 2:
            m.ring(.069, .091, z, WHITE, 24)
            for i in range(8):
                a = i*pi/4
                p = polar(a, .106, z)
                tip = polar(a, .248 if i % 2 == 0 else .182, z)
                side = polar(a+pi/2, .03)
                m.face(ICE, p, tip, p+side)
                m.face(CORAL if i == 2 else CYAN, p, p-side, tip)
        rings.append(m.obj(f"Anel_{j+1}"))
    for i in range(16):
        a = (i+.5)*tau/16
        x = polar(a+pi/2)
        p = polar(a, 1.217+.026*cos(3*a), .2+.023*sin(3*a))
        size = .12 if i % 2 == 0 else .098
        accent = CORAL if i % 4 == 0 else CYAN
        # Moldura chanfrada em torno do recorte, normal para fora.
        frame = [(0, 1), (-.694, .51), (-.694, -.55), (0, -1),
                 (.694, -.55), (.694, .51)]
        plaques.strip([[p+(x*u+Z*v)*(size*s) for s in (1, .864)] for u, v in frame],
                      lambda k: [accent if k in (0, 5) else MINT], True)
        glyph(plaques, p, x*size*.51, Z*size*.72, ICE)
    return rings+[plaques.obj("Glifos")]


def ribbons():
    result = []
    for k in range(4):
        m = Mesh()
        phase = k*pi/2
        def point(t, u=0, offset=0):
            a = phase+tau*1.25*t
            r = .98 + .019*cos(3*a+phase) - abs(u)*.006*min(1, 10*sin(pi*t))
            return polar(a, r, (.00014+.99972*t)+u*min(.0175, .00014+.066*sin(pi*t))+offset)
        rows = [[point(i/80, u) for u in (-1, -.33, .29, 1)] for i in range(81)]
        m.strip(rows, lambda i: [TEAL if k % 2 else CYAN, "ffffff",
                                  MINT if (i//8+k) % 3 else CYAN])
        # Estilhaços seguindo a mesma curva e estrelas nas cristas.
        for i in range(8):
            t = .074 + i*.11
            hgt = .048 if (k+i) % 2 else -.048
            col = CORAL if i == 2 else MINT
            path = []
            for j in range(6):
                w = (.0005, .003, .006, .005, .003, .0005)[j]
                path.append([point(t+.011*j, offset=hgt+d) for d in (-w, w)])
            m.strip(path, [col])
            center = point(t+.073, offset=hgt)
            along = (point(t+.074)-point(t+.072)).normalized()*.034
            m.face(ICE, center+Z*.014, center-along, center-Z*.014, center+along)
        result.append(m.obj("Fita_"+str(k+1)))
    return result


def pillar():
    rng = Random(751)
    water, foam, spray = Mesh(), Mesh(), Mesh()
    # A espuma ocupa frisos da própria superfície. Duas voltas completas.
    profile = [(0, .99, WHITE), (.17, 1, MINT), (.46, .91, CYAN),
               (.97, .8, "0090b4"), (1.44, .86, TEAL), (1.86, .94, "50e5f0"),
               (2.24, .91, CYAN), (2.63, .82, "0090b4"), (3.04, .94, MINT),
               (3.26, 1, ICE), (3.42, .98, CYAN), (3.86, .79, TEAL),
               (4.41, .88, "0090b4"), (4.92, .96, CYAN), (5.37, .79, TEAL),
               (5.78, .9, MINT)]
    rows = []
    for i in range(33):
        t = i/32
        size = .68-.32*t+.075*(1-t)**12+.061*sin(5*pi*t)
        ring = []
        for j, (a, r, _) in enumerate(profile):
            angle = a + 2*tau*t + .072*sin(t*tau*3+j*.53)
            z = t*(1-.009*(1+sin(3*a+.45))*t**9)
            ring.append(polar(angle, size*r, z))
        rows.append(ring)
    for i, (low, high) in enumerate(zip(rows, rows[1:])):
        for j, (_, _, col) in enumerate(profile):
            k = (j+1) % len(low)
            obj = foam if j in (0, 9) else water
            obj.face(col, low[j], low[k], high[k], high[j])
    for p, q in pairs(rows[-1]):
        foam.face(ICE, p, q, Z)
    for p, q in pairs(rows[0]):
        water.face(TEAL, q, p, Vector())
    # Crinas alternadas que se soltam de cada espiral de espuma.
    for j in range(2):
        for i in range(5):
            trail = []
            for step in range(10):
                u = step/9
                t = .062+i*.18+j*.048+.123*u
                a = tau*2*t + j*pi + .29 + .32*u
                r = .88-.346*t+.042*sin(pi*u)
                w = .012+.105*sin(pi*u)
                trail.append([polar(a-w, r, t), polar(a+w, r, t)])
            foam.strip(trail, lambda k: [ICE if k in (2, 3, 4) else CYAN])
    # Lascas de espuma sobem no mesmo sentido, descoladas da coluna.
    for i in range(34):
        t = rng.uniform(.11, .94)
        a = tau*2*t + rng.choice((.12, 3.29)) + rng.uniform(-.29, .29)
        p = polar(a, .815-.32*t+rng.random()*.104, t)
        up = Z*rng.uniform(.004, .016)+polar(a+pi/2, .065)
        side = polar(a+.93, .048)
        foam.face(ICE, p+up, p-side, p-up, p+side)
    for i in range(24):
        a = i*tau/24
        w = rng.uniform(.076, .122)
        hgt = rng.uniform(.032, .104)
        left, right = polar(a-w, .79), polar(a+w, .79)
        lip = polar(a+.09, .916, hgt*.25)
        tip = polar(a+.22, rng.uniform(.94, 1), hgt)
        spray.face(CYAN, left, lip, tip)
        spray.face(ICE, tip, lip, right)
        spray.face(WHITE, left, right, lip)
        for j in range(2):
            b = a+.28+rng.uniform(-.16, .16)
            p = polar(b, rng.uniform(.885, .937), hgt+rng.uniform(.008, .033))
            side = polar(b+pi/2+.7*j, .058)
            up = Z*rng.uniform(.005, .012)+polar(b+pi/2, .061)
            spray.face(WHITE, p+up, p-side, p-up)
            spray.face(ICE, p+up, p-up, p+side)
    return [water.obj("01_Coluna", "default"), foam.obj("02_Espuma"),
            spray.obj("03_Respingo", "default")]


def cascade():
    rng = Random(432)
    water, foam = Mesh(), Mesh()
    # Filetes pregueados. As margens claras e o veio central dividem
    # os vértices com a água, mesmo na abertura em leque da base.
    tones = [ICE, CYAN, "0090b4", TEAL, MINT, "50e5f0", CYAN, WHITE]
    for k, (x, w) in enumerate([(-.35, .09), (-.124, .113), (.121, .095), (.334, .07)]):
        rows = []
        for i in range(14):
            t = i/13
            a = k*1.7 + t*tau
            cx = x*(.72+.53*t**4)+.037*sin(1.5*t*tau+.3*k)
            y = .062*sin(a)-.25*t**6+.04*cos(k*2)
            span = w*(.78+.075*cos(2*a)+.47*t**5)
            row = []
            for j, u in enumerate((-1, -.878, -.703, -.34, -.196, -.06, .39, .84, 1)):
                dx = span*(u+.039*sin(j*3+a*3))
                depth = .039*cos(j*1.38+a*.43)
                row.append(Vector((cx+dx, y+depth, 1-t)))
            rows.append(row)
        for i, (top, bottom) in enumerate(zip(rows, rows[1:])):
            for j, col in enumerate(tones):
                m = foam if j in (0, 7) else water
                m.face(col, top[j], bottom[j], bottom[j+1], top[j+1])
        for i in range(5):
            t = .14+i*.17+rng.uniform(-.047, .047)
            p = rows[round((1-t)*13)][0 if i % 2 else -1].copy()
            p.y -= .11
            p.x += (-1 if i % 2 else 1)*(.025+.05*(1-t))
            p.z = t
            up = Vector((.002, .001, rng.uniform(.009, .037)))
            side = Vector((.009, .006, 0))
            foam.face(ICE, p+up, p-side, p-up, p+side)
    # Pingos alongados nas duas faces, afastados dos veios da cortina.
    for k in range(4):
        for j in range(7):
            t = .17+j*.113+.032*cos(2*k+j)
            a = k*1.7+t*tau
            x = (-.35, -.124, .121, .334)[k]*(.72+.53*t**4)+.037*sin(1.5*t*tau+.3*k)
            x += .108*sin(2*j+k)
            y = .062*sin(a)-.25*t**6+.04*cos(k*2)
            center = Vector((x, y+(.14 if j % 3 == 0 else -.19), 1-t))
            up = Vector((-.014*cos(1.5*t*tau+.3*k), .018*t, .036+.02*sin(a)))
            side = Vector((.007, .004, 0))
            foam.face(WHITE if j % 2 else MINT, center+up, center-side, center-up*.34, center+side)
    for i in range(18):
        x = (i-8.5)*.06
        p = Vector((x, -.33+.08*(-1)**i, .022))
        dx = Vector((.048, 0, 0))
        dy = Vector((0, .096, 0))
        crest = p + Vector((x*.1, -.073, rng.uniform(.018, .09)))
        for j, (u, v) in enumerate(pairs([dx, dy, -dx, -dy])):
            foam.face((CYAN, MINT, ICE, WHITE)[j], p+u, p+v, crest)
        for j in range(3):
            q = p+Vector((rng.uniform(-.039, .039), -.16-.056*j,
                          rng.uniform(0, .135)*(.6 if j == 0 else 1)))
            size = rng.uniform(.014, .046)*(.54 if j == 2 else 1)
            up = Vector((x*.032, -.008, size*.52))
            side = Vector((size, 0, 0))
            foam.face(WHITE if j else MINT, q+up, q-side, q-up, q+side)
    objects = [water.obj("01_Agua", "default"), foam.obj("02_Espuma")]
    xs = [v.co.x for obj in objects for v in obj.data.vertices]
    width, center = max(xs)-min(xs), .5*(max(xs)+min(xs))
    for obj in objects:
        for v in obj.data.vertices:
            v.co.x = (v.co.x-center)/width
    return objects


def plankton():
    rng, m = Random(173), Mesh()
    def direction():
        z = rng.uniform(-1, 1)
        return polar(rng.random()*tau, sqrt(1-z*z), z)

    def spark(p, size):
        a = rng.random()*tau
        color = rng.choice([CYAN]*6+[MINT]*4+[ICE]*3+[WHITE]*2+[CORAL])
        m.jewel(p, Z*size, polar(a, size*.71), polar(a+pi/2, size*.71), color, ICE)

    for i in range(100):
        r = rng.uniform(.31**3, .99**3)**(1/3)
        spark(direction()*r, .003+.007*sqrt(rng.random()))
    for i in range(8):
        center = direction()*rng.uniform(.42, .89)
        spark(center, .01)
        for j in range(4):
            spark(center+direction()*rng.uniform(.028, .089), rng.uniform(.003, .006))
    return [m.obj("01_Pontos")]


EFFECTS = [
    ("runas", runes, 3000), ("fitas", ribbons, 2400), ("pilar", pillar, 1800),
    ("cascata", cascade, 1500), ("plancton", plankton, 1200),
]


def export_effects():
    for name, make, limit in EFFECTS:
        h.clear_scene()
        objs = make()
        count = sum(len(f.vertices)-2 for o in objs for f in o.data.polygons)
        assert count <= limit, (name, count)
        assert all(o.location.length == 0 for o in objs)
        data = h.export_model(str(MODELS/f"fx_mare_{name}.htfm"), objects=objs, axis="world")
        print([(p["name"], len(p["t"])//3) for p in data["parts"]], data["bounds"])


def showcase():
    h.clear_scene()
    # Escalas de uso em metros e enquadramento independente de cada amostra.
    # A inclinação só muda a vista da prévia. A origem exportada fica na base.
    for name, radius, height, elevation, x, zoom in [
        ("runas", 11, 11, 61, -46, 1.43),
        ("fitas", 34, 42, 13, -7, .516),
        ("pilar", 4, 43, 3, 18, .82),
        ("cascata", 14, 40, 6, 31, .85),
        ("plancton", 19, 19, 0, 57, .86),
    ]:
        objs = import_model("fx_mare_"+name)
        rot = Matrix.Rotation(radians(elevation), 3, "X")
        scale = Vector((radius, radius, height))*zoom
        coords = [rot @ (v.co*scale) for o in objs for v in o.data.vertices]
        center = (max(p.z for p in coords)+min(p.z for p in coords))/2
        for o in objs:
            o.scale = scale
            o.rotation_euler = rot.to_euler()
            o.location = (x-4, 0, -center)
    preview(False, (2920, 880), 146)


if __name__ == "__main__":
    restore_layers()
    export_effects()
    arena()
    showcase()
