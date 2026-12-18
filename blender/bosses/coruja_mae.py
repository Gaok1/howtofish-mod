"""blender --background --factory-startup --python blender/bosses/coruja_mae.py"""
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector as V

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE.parent), str(HERE)]
import bosslib as B
import htflib as H
import v2lib as L
from bosses_v2 import Body, Model, feather, test_pose
from anims import owl

PREV = Path(B.PREV)
MODEL = Path(B.MODELS) / "boss_coruja_mae.htfm"
WHITE, SNOW, SHADE = "#ffffff", "#eeeeee", "#c1dceb"
BAR, INK, BLACK = "#2a2322", "#18110d", "#111114"
BLUE, ICE, FROST, EYE = "#50b6f0", "#50d2f0", "#a1f7ff", "#7fe8ff"
UP = V((0, 0, 1))
D = math.radians
BONES = ["body", "tail", "wing_r", "wing2_r", "foot_r", "wing_l", "wing2_l", "foot_l", "head", "beak"]
HEAD, BEAK = {8: 1.}, {9: 1.}


# Perfis locais de coruja() em bosses_v2. Mesmos índices e transições do filhote.
def w_torso(p):
    hd = L.smooth((-.20 - p.y) / .14)
    tl = L.smooth((p.y - .40) / .2)
    return {0: max(0., 1 - hd - tl), 8: hd, 1: tl}


def w_wing(p):
    x = abs(p.x)
    wi, wo = (2, 3) if p.x < 0 else (5, 6)
    root = L.pl(x, [(.12, 0.), (.27, 1.)])
    outer = L.pl(x, [(.2, .05), (.5, .12), (.7, .25), (.86, .5), (1., .72), (1.1, .87), (1.3, 1.)])
    return {0: 1 - root, wi: root * (1 - outer), wo: root * outer}


def w_tail(p):
    t = L.smooth((p.y - .36) / .14)
    return {1: t, 0: 1 - t}


def trunk(m):
    body = Body([(-.445, .04, .15, .18, .19), (-.30, .016, .28, .31, .34),
                 (-.085, -.022, .352, .37, .448), (.11, -.046, .337, .344, .428),
                 (.29, -.048, .267, .266, .341), (.48, -.046, .147, .165, .202),
                 (.635, -.055, .04, .055, .076)], e=.97)
    # Os V são parte da superfície. Estreitam na barriga e seguem a pele na torção.
    rings = [body.ring(-.445, L.even_phis(28))]
    for row, y in enumerate((-.285, -.151, -.012, .128, .26, .38, .491)):
        for band in range(3):
            ring = []
            for k, phi in enumerate(L.even_phis(28)):
                breast = L.smooth(-math.cos(phi))
                ridge = (k + row) % 2
                w = (.046 - .031 * breast) * (.84 if row > 4 else 1)
                if not ridge:
                    w *= .32 + .48*L.hsh(min(k,28-k), row)
                dy = (-.045, 0, w)[band] + (.039 if ridge else -.002)
                lift = (.0, .013, .025)[band] * ridge
                ring.append(body.pt(y + dy, phi, lift))
            rings.append(ring)
    rings.append(body.ring(.635, L.even_phis(28)))
    # Body usa X longitudinal, a coruja usa Y.
    for i, (a, b) in enumerate(zip(rings, rings[1:])):
        geo = L.loft([a, b], i == 0, i == len(rings) - 2)
        if i == 0:
            geo[1][-1] = geo[1][-1][::-1]
        color = BAR if i % 3 == 2 else WHITE if i % 3 == 1 else SNOW
        m.add(([V((v.y, v.x, v.z)) for v in geo[0]], geo[1]), color, recalc=False)


def crystal(m, start, end, r, weights, pendant=False):
    a, b = V(start), V(end)
    geo = L.tube([a, a.lerp(b, .29 if pendant else .64), b],
                 [r * (.96 if pendant else .68), r, 0], 5, up=(0, 1, 0), phase=17)
    def facets(c, n):
        if n.y < -.72 or n.x > .76:
            return FROST
        return BLUE if n.x < -.33 else ICE
    m.add(geo, facets, mat="glow", w=weights)


def head(m):
    # Calota achatada à frente, gola de penas em leque na nuca.
    v, f = L.ico((0, 0, 0), 1, (.375, .323, .337), sub=2)
    v = [V((p.x, max(-.694, p.y - .47), p.z + .09)) for p in v]
    m.add((v, f), lambda c, n: WHITE if n.z > -.4 else SNOW, w=HEAD)
    for i in range(16):
        a = math.tau * i / 16
        d = V((math.sin(a), 0, math.cos(a)))
        p = V((0, -.447, .075)) + d * .287
        for geo, col in feather(p, V((0, 1, -.09)) + .42*d, .21, .162, d,
                                [WHITE, BAR, WHITE], th=.035, segs=(0, .45, .69, 1), wprof=(.68, 1, .86, .12)):
            m.add(geo, col, w={8: .65, 0: .35})
    for s, name in ((-1, "olho_r"), (1, "olho_l")):
        ec = V((s*.128, -.735, .115))
        def disk(y0, y1, r0, r1, color, mat="default", offset=0, n=12):
            pts = [ec + V((s*offset, y, 0)) for y in (y0, y1)]
            m.add(L.tube(pts, [r0, r1], n, phase=15), color, mat=mat, w=HEAD)
        disk(.142, .038, .216, .20, SHADE, offset=.023)
        disk(.104, .016, .214, .185, WHITE, offset=.022)
        # Penas radiais das bochechas.
        for i in range(9):
            a = D(-105 + 24*i)
            d = V((s*math.cos(a), 0, math.sin(a)))
            root = ec + .139*d + V((s*.018, .021, -.013))
            m.add(L.tooth(root, root + d*(.092 + .022*(i % 2)) + V((0, .065, -.025)),
                          d.cross(V((0, 1, 0))), .086, .039), SNOW if i%2 else WHITE, w=HEAD)
        disk(.049, -.009, .116, .108, INK)
        disk(-.007, -.021, .093, .086, EYE, "glow")
        disk(-.02, -.029, .047, .043, BLACK)
        H.marker(name, ec + V((0, -.021, 0)))
        m.add(L.tube([ec + V((-.026, y, .023)) for y in (-.026, -.034)],
                     [.016, .014], 6), WHITE, mat="glow", w=HEAD)
        # Sobrancelha escura sob duas hastes de penas brancas.
        lid = [(s*x, -.762, z) for x, z in ((.012,.11), (.052,.182), (.305,.262), (.24,.19), (.083,.121))]
        m.add(L.plate(lid, (0, -.017, 0)), BAR, w=HEAD)
        m.add(L.tube([(s*.014,-.775,.145), (s*.132,-.777,.222), (s*.25,-.741,.273),
                      (s*.411,-.598,.373)], [.019,.047,.056,0], 5, up=(0,1,0)), WHITE, w=HEAD)
        m.add(L.tooth((s*.238,-.733,.237), (s*.383,-.663,.28), (0,0,1), .073,.044), SNOW, w=HEAD)
        for i in range(3):
            p = V((s*(.047+.024*i), -.734, .03-.025*i))
            m.add(L.tooth(p, p+V((s*.04,-.014,-.106)), (1,0,0), .044,.032), WHITE, w=HEAD)
    # Bico adunco. A mandíbula começa dentro da cabeça junto à dobradiça.
    m.add(L.tube([(0,-.674,.066), (0,-.774,.066), (0,-.858,.019), (0,-.89,-.043),
                  (0,-.867,-.105)], [.076,.071,.052,.03,0], 7, up=(1,0,0)),
          lambda c,n: "#31343b" if n.z > .68 else BLACK, w=HEAD)
    m.add(L.tube([(0,-.599,-.018), (0,-.743,-.045), (0,-.801,-.066), (0,-.843,-.083)],
                 [.046,.045,.032,0], 6, up=(1,0,0)), "#22232a", w=BEAK)
    for i in range(-3, 4):
        k = abs(i)
        x = i*.083
        p = (x, -.508+.016*k*k, .37-.013*k*k)
        crystal(m, p, (x*1.94, p[1]+.067, (.888,.735,.644,.49)[k]), (.082,.07,.06,.056)[k], HEAD)


def wing_point(x, y, z):
    return V((x, y, z + .054*max(0, abs(x)-.29)**1.5))


def quill(m, a, b, width, weights, frozen):
    """Rêmige de seção losangular. As duas faces têm barras quebradas no eixo."""
    d = b-a
    side = d.cross(UP).normalized()
    rings = []
    for t, w in ((0,.53), (.31,.93), (.41,1), (.63,1), (.742,.92), (.804,.721), (1,.21)):
        p = a + d*t
        half = side*(width*w*.5)
        dz = .019*w*UP
        shift = d*(.062 if t < .84 else .025)
        rings.append([p-half, p+shift+dz, p+half, p+shift-dz])
    for j, col in enumerate((SNOW, BAR, WHITE, BAR, WHITE, FROST if frozen else SNOW)):
        geo = L.loft(rings[j:j+2], j == 0, j == 5)
        if j == 0:
            geo[1][-1] = geo[1][-1][::-1]
        if frozen and j == 5:
            col = lambda c,n: FROST if n.dot(side) > 0 else ICE
        m.add(geo, col, mat="glow" if frozen and j == 5 else "default", w=weights, recalc=False)


def wings(m):
    edge = [(.12,-.178), (.38,-.248), (.62,-.344), (.95,-.397),
            (1.27,-.386), (1.49,-.347), (1.69,-.27), (1.82,-.174), (1.91,-.082)]
    for s in (-1,1):
        rings = []
        for x, y in edge:
            length = L.pl(x, [(.12,.39), (.95,.58), (1.52,.43), (1.91,.045)])
            h = L.pl(x, [(.12,.113), (.65,.081), (1.41,.063), (1.91,.018)])
            rings.append([wing_point(s*x, y+t*length, z*h) for t,z in
                          ((0,0),(.09,.77),(.34,1),(.68,.69),(1,0),(.64,-.44),(.22,-.62),(.06,-.46))])
        m.add(L.loft(rings), lambda c,n: WHITE if n.z > .1 else SNOW, w=w_wing)
        # As pontas descrevem um arco. As primárias mais externas se separam como dedos.
        tips = [(.33+.132*i, .535+.048*math.sin(.45*i)) for i in range(7)]
        tips += [(1.25,.536),(1.39,.514),(1.531,.48),(1.667,.428),(1.789,.358),
                 (1.91,.267),(2,.157),(2.059,.036),(2.068,-.088),(2.009,-.192)]
        for i, (tx,ty) in enumerate(tips):
            x = .242+i*.095
            y = -.064 if i < 8 else -.097-.012*(i-8)
            z = -.012 + .009*(i%2)
            a = wing_point(s*x, y, z)
            b = wing_point(s*tx, ty, z-.046+.009*max(0,i-9))
            quill(m, a, b, .18 if i < 11 else .15, w_wing, i >= 7)
        for row, count in enumerate((12, 11)):
            for i in range(count):
                x = .31+i*.128+row*.043
                y = L.pl(x, edge)
                f = i/(count-1)
                p = wing_point(s*x, y+(.19 if not row else .052), .062+.001*row-.022*f)
                d = V((s*(.12+.91*f**2), 1, -.17+.09*f+.195*row))
                for geo,col in feather(p, d, (.318-.117*f**2) if not row else (.222-.052*f),
                                       .184, UP, [WHITE, BAR, WHITE], th=.029,
                                       segs=(0,.46,.70,1), wprof=(.6,1,.89,.14)):
                    m.add(geo, col, w=w_wing)
        for x,h in ((.474,.154),(.565,.286),(.628,.114),(.77,.185),(.876,.305),
                    (.956,.386),(1.024,.205),(1.135,.142),(1.29,.261),(1.36,.116),
                    (1.495,.213),(1.588,.153),(1.739,.126)):
            p = wing_point(s*x, L.pl(x,edge)+.029, .019)
            crystal(m, p, p+V((s*.024,-.045,-h)), .019+.092*h, w_wing(p), True)
        for x,y,h,dx in ((.367,-.136,.26,.121),(.456,-.155,.335,.176),(.564,-.151,.215,.165),
                         (.528,-.245,.20,.06),(.68,-.185,.165,.143),(.9,-.322,.19,.125),
                         (.995,-.305,.132,.116),(1.085,-.292,.119,.126)):
            p = wing_point(s*x,y,.037)
            crystal(m, p, p+V((s*dx,-.049,h)), .031+h*.111, w_wing(p))


def tail(m):
    for i in range(-4,5):
        a = D(i*10.3)
        root = V((.098*math.sin(a), .397, -.059+.009*(i%2)))
        tip = root + (.553-.012*abs(i))*V((math.sin(a), math.cos(a), -.12))
        quill(m, root, tip, .161, w_tail, True)
        if abs(i) in (0,1,4):
            p = root.lerp(tip,.87)
            crystal(m, p, p+V((.013*i,.03,-.265+.029*abs(i))), .033, w_tail(p), True)


def feet(m):
    tips = []
    for s in (-1,1):
        index = 4 if s < 0 else 7
        foot = {index: 1.}
        def leg(p, bone=index):
            t = L.smooth((-.27-p.z)/.08)
            return {0: 1-t, bone: t}
        ankle = V((s*.18,.414,-.498))
        m.add(L.tube([(s*.111,.103,-.162), (s*.146,.221,-.30), ankle],
                     [.114,.144,.094], 9, up=(0,1,0)), WHITE, w=leg)
        for i in range(8):
            a = i*math.tau/8
            d = V((math.cos(a),math.sin(a),0))
            m.add(L.tooth(ankle+.084*d+.072*UP, ankle+.136*d-(.093+.022*(i%2))*UP,
                          d.cross(UP), .109,.065), SNOW if i%2 else WHITE, w=foot)
        for angle, length in ((-38,.13),(4,.154),(43,.134),(144,.095)):
            a = D(angle)
            d = V((s*math.sin(a), -math.cos(a), 0))
            toe = ankle + d*length*.9 - .143*UP
            m.add(L.tube([ankle, toe], [.056,.037], 6), "#bc8971", w=foot)
            tip = toe + .053*d - .142*UP
            m.add(L.tube([toe-.016*d, toe+.053*d-.012*UP, toe+.087*d-.071*UP, tip],
                         [.037,.041,.027,0], 6, up=d.cross(UP)), BLACK, w=foot)
            tips.append(tip)
    center = sum(tips, V())/len(tips)
    H.marker("garras", (0, center.y, center.z))


def build():
    H.clear_scene()
    assert list(L.find_ref_bone_pos("Albatross")) == BONES
    m = Model(MODEL.stem, "Albatross", w_torso, BONES)
    for part in (trunk, head, wings, tail, feet):
        part(m)
        print(part.__name__, m.ntris())
    return m


def export(m):
    assert m.ntris() <= 9000
    m.export(str(MODEL))
    data = json.loads(MODEL.read_text())
    assert data["axis"] == "mesh" and data["base"] == "Albatross" and "length" not in data
    # Conferir as duas coroas de vértices das íris e as oito unhas no próprio JSON.
    markers = data["markers"]
    toes, eyes = set(), {"olho_r": set(), "olho_l": set()}
    seen = set()
    for part in data["parts"]:
        vs, bw, uv = part["v"], part["bw"], part["uv"]
        for i in range(len(vs)//3):
            weights = bw[8*i+4:8*i+8]
            assert abs(sum(weights)-1) < .00021
            bone = bw[8*i]
            seen.add(bone)
            p = tuple(vs[i*3:i*3+3])
            if bone in (4,7) and p[2] == data["bounds"]["min"][2]:
                toes.add(p)
            if part["material"] == "glow" and math.dist(uv[2*i:2*i+2], H.uv_for(EYE)) < 1e-5:
                if abs(p[1]-.756) < 1e-5:
                    eyes["olho_r" if p[0] < 0 else "olho_l"].add(p)
    assert seen == set(range(10)) and len(toes) == 8
    for name, pts in dict(eyes, garras=toes).items():
        assert len(pts) == (8 if name == "garras" else 12)
        mean = sum(map(V,pts), V())/len(pts)
        assert math.dist(markers[name]["pos"], mean) < .0001
    print(markers)


def studio(sky=False):
    """Luz fria de recorte e preenchimento difuso, mantendo os UVs da paleta."""
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 8
    sc.cycles.max_bounces = 1
    sc.cycles.use_denoising = True
    sc.view_settings.view_transform = "Standard"
    sc.render.image_settings.file_format = "PNG"
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = False
    sc.world.use_nodes = True
    nt = sc.world.node_tree
    bg = nt.nodes.get("Background")
    rays = nt.nodes.new("ShaderNodeLightPath")
    mix = nt.nodes.new("ShaderNodeMixRGB")
    mix.inputs[1].default_value = (.404,.51,.69,1)
    mix.inputs[2].default_value = (.013,.034,.067,1)
    if sky:
        # Horizonte de inverno, sem alterar a iluminação da cena de escala.
        coords = nt.nodes.new("ShaderNodeTexCoord")
        height = nt.nodes.new("ShaderNodeVectorMath")
        height.operation = "DOT_PRODUCT"
        height.inputs[1].default_value = (0,0,2)
        gradient = nt.nodes.new("ShaderNodeValToRGB")
        gradient.color_ramp.elements[0].color = (.255,.47,.61,1)
        gradient.color_ramp.elements[1].color = (.012,.038,.088,1)
        gradient.color_ramp.elements.new(.45).color = (.064,.173,.298,1)
        nt.links.new(coords.outputs["Generated"], height.inputs[0])
        nt.links.new(height.outputs["Value"], gradient.inputs["Fac"])
        nt.links.new(gradient.outputs[0], mix.inputs[2])
    nt.links.new(rays.outputs["Is Camera Ray"], mix.inputs[0])
    nt.links.new(mix.outputs[0], bg.inputs["Color"])
    for loc, color, power in [((-4,-6,8),(1,.96,.90),1.53), ((3,5,4),(.45,.82,1),.93)]:
        lamp = bpy.data.lights.new("Sol","SUN")
        lamp.energy, lamp.color, lamp.angle = power, color, .18
        ob = bpy.data.objects.new("Sol", lamp)
        sc.collection.objects.link(ob)
        ob.rotation_euler = V(loc).to_track_quat('Z','Y').to_euler()
    for glow in (False, True):
        mat = H.palette_material().copy()
        nodes = mat.node_tree.nodes
        bs = nodes.get("Principled BSDF")
        tex = bs.inputs["Base Color"].links[0].from_socket
        bs.inputs["Specular IOR Level"].default_value = .1
        mat.node_tree.links.new(tex, bs.inputs["Emission Color"])
        bs.inputs["Emission Strength"].default_value = .34 if glow else .055
        for ob in sc.objects:
            if ob.type == "MESH" and (ob.get("htf_mat") == "glow") == glow:
                ob.data.materials.append(mat)
    PREV.mkdir(exist_ok=True, parents=True)


def view(filename, elev, azim, size=(1400,900)):
    # Mesmas direções de sheet(), enquadrando pelo contorno projetado em cada vista.
    e, a = D(elev), D(azim)
    q = V((math.cos(a)*math.cos(e), math.sin(a)*math.cos(e), math.sin(e))).to_track_quat('Z','Y')
    bpy.context.view_layer.update()
    pts = [q.inverted() @ (ob.matrix_world @ v.co) for ob in bpy.context.scene.objects
           if ob.type == "MESH" for v in ob.data.vertices]
    lo = V(min(p[i] for p in pts) for i in range(3))
    hi = V(max(p[i] for p in pts) for i in range(3))
    width = max(hi.x-lo.x, (hi.y-lo.y)*size[0]/size[1])
    L.render(str(PREV/filename), q @ ((hi+lo)*.5), 14, elev, azim, size=size, ortho=width*1.104)


def sheet(m):
    H.clear_scene()
    m.build()
    studio()
    for i, (el,az) in enumerate([(8,-90), (18,-142), (75,-90.01), (22,-38), (-25,-120), (10,180)]):
        view(f"coruja_mae_sheet_{i}.png", el, az)


def deform():
    H.clear_scene()
    rig = B.Rig("Albatross")
    pose = {"body": Matrix.Identity(4), **test_pose("coruja")}
    B.load_htfm(MODEL.stem, rig, pose, xf=Matrix.Translation((0,0,1.87)))
    attack = rig.fk(owl(flap_r=14, flap2=-38, head_yaw=-44, beak=32, feet=-55, sweep=20))
    B.load_htfm(MODEL.stem, rig, attack)
    studio()
    view("coruja_mae_deform.png", -9, -78, (1740,1580))


def scale_scene():
    H.clear_scene()
    rig = B.Rig("Albatross")
    pose = rig.fk(owl(flap_r=21, flap2=-16, head_yaw=-14, head=18, feet=-23))
    B.load_htfm(MODEL.stem, rig, pose, 8, B.xform((.8, 2, 10), yaw=31))
    # Recorte do próprio cenário para reproduzir as cascas e gravetos de build_rookery.
    island = B.load_htfm("island_geleira")
    origin = json.loads((Path(B.MODELS)/"island_geleira.htfm").read_text())["markers"]["deco_nest"]["pos"]
    nest = V((4.5,-11,0))
    for ob in island:
        if ob.name.startswith(("Ninho •", "Ovos da coruja", "Penas pintadas")):
            rotation = Matrix.Rotation(D(-24), 4, "Z")
            ob.rotation_euler = rotation.to_euler()
            ob.location = nest - rotation @ V((origin[0], origin[2], origin[1]-.25))
        else:
            bpy.data.objects.remove(ob, do_unlink=True)
    chick = rig.fk(owl(flap_r=27, flap2=-51, sweep=32, body=10, head=12))
    B.load_htfm("boss_coruja", rig, chick, 1.15, B.xform(nest+V((-1.78,-2.07,1.58)), yaw=-25))
    L.human((-3.1,-13,0), height=1.8, facing=25)
    H.prim("cube", "Gelo", size=(110,80,.45), loc=(0,0,-.225), color=SHADE)
    studio(sky=True)
    L.render(str(PREV/"coruja_mae_escala.png"), (0,0,8.1), 35, -10.74,-90, size=(1920,1200), lens=33)


if __name__ == "__main__":
    model = build()
    export(model)
    sheet(model)
    deform()
    scale_scene()
