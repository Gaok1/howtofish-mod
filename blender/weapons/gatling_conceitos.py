"""Adereços de fantasia do Arpão Baleeiro.
blender -b --factory-startup --python-exit-code 1 -P blender/weapons/gatling_conceitos.py
Após --, aceite a, b ou c para refazer uma ideia e 'prova' para ver só os modelos.
Blender 5.1, Cycles CPU, Pillow. Nenhuma exportação para o jogo.
"""
import sys
import subprocess
sys.dont_write_bytecode = True
from pathlib import Path
from math import sin, cos, tau, radians
from types import SimpleNamespace
from unittest.mock import patch

import bpy
import bmesh
import numpy as np
from mathutils import Matrix, Vector
from PIL import Image, ImageDraw, ImageFont, ImageFilter

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent)]
import htflib as H
import anims_v2 as AV
import weapons_v2 as W
import arpao_mag as AM
import sight_arpao as S

OUT = HERE.parents[1] / 'build/previews/gatling'
OUT.mkdir(parents=True, exist_ok=True)
ARGS = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
PROOF = 'prova' in ARGS
SC = bpy.context.scene
V = Vector
G = W.Geo
NAVY, INK, CREAM, GOLD = '#19334a', '#12192a', '#fff6d9', '#ffc047'
RED, RUST, AQUA, SEA = '#f34431', '#a52f25', '#3de6ce', '#087e85'
PINK, PLUM, LILAC, MANGO = '#ec457e', '#65267e', '#bb69eb', '#ff8626'
OAK, BARK, ROPE, CORD = W.WOOD_L, W.WALNUT, W.ROPE1, '#be813c'
NAMES = dict(a='Boia furada', b='Baiacu de corda', c='Lula sanfoneira')
ACCENTS = dict(a=RED, b=GOLD, c=PINK)
COUNTS = dict(a=8, b=10, c=12)

# As formas novas são desenhadas em milímetros. Todos os objetos e pivôs ficam em metros.
def mm(p):
    return V(p) * .001


def mesh(name, geo, parent, p=(0, 0, 0)):
    me = bpy.data.meshes.new(name)
    me.from_pydata([mm(v) for v in geo.v], [], geo.f)
    me.update()
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(me)
    bm.free()
    o = H.new_obj(name, me, parent=parent)
    H.paint(o, lambda c, n, f: geo.c[f.index])
    o.location = mm(p)
    return o


def pivot(name, parent=None, p=(0, 0, 0)):
    o = H.new_obj(name, None, parent=parent)
    o.location = mm(p)
    o.empty_display_size = .025
    return o


def rod(a, b, r, color, n=6, end=None):
    return W.sweep([a, b], [r, r if end is None else end], n, color)


def board(p, size, color, tilt=0):
    return W.box(*size, 0, color).rot('X', tilt).mv(*p)


def dot(p, r, color, n=6, d=5):
    return W.disc(r, d, color, n).mv(*p)


def band(r, thick, depth, n, color, bevel=0):
    """Faixa vazada no plano XZ."""
    sections = [(r-thick, -depth), (r+thick-bevel, -depth)]
    if bevel:
        sections += [(r+thick, -depth+bevel), (r+thick, depth-bevel)]
    sections += [(r+thick-bevel, depth), (r-thick, depth)]
    g = G()
    m = len(sections)
    for j in range(n):
        a = tau*j/n
        g.v.extend(V((rad*cos(a), y, rad*sin(a))) for rad, y in sections)
        for i in range(m):
            g.f.append(tuple((q%n)*m+k%m for q,k in [(j,i),(j+1,i),(j+1,i+1),(j,i+1)]))
            g.c.append(color(j, i) if callable(color) else color)
    return g


def dart(k, j):
    # Um peixinho de lata. Nadadeiras entalhadas, rabo pintado e duas faces de luz.
    color = (ACCENTS[k], (CREAM, SEA, LILAC)['abc'.index(k)])[j % 2]
    g = W.lathe([(-112, 7, color), (-78, 7, OAK if j%2 else BARK), (56, 6)], 3, cap=False)
    g.f += [(2, 1, 0)]
    g.c += [color]
    outline = [(42, -10), (115, 0), (42, 10), (54, 0)]
    head = G([V((0, y, z)) for y,z in outline] + [V((x, 68, 0)) for x in (-7,7)])
    for i in range(4):
        head.f += [(i, (i+1)%4, 4), ((i+1)%4, i, 5)]
        head.c += [('#7e9eae', '#def6fa', NAVY, NAVY)[i]] * 2
    return g.add(head)


def bundle(k, parent):
    count = COUNTS[k]
    root = pivot('Feixe • %d peixinhos' % count, parent)
    threads = G()
    for j in range(count):
        g = dart(k, j)
        if k == 'b':
            g.mv(z=97).rot('Y', 36*j)
        else:
            g.mv(z=(count/2-.5-j)*22)
            if k == 'a':
                g.rot('Y', 90)
        mesh('Peixinho %02d' % (j+1), g, root)
    for i,y in enumerate((-59, 22)):
        if k == 'b':
            loop = band(97, 10, 8, 10, lambda j,s: ROPE if s != 3 else CORD).rot('Y',18)
        else:
            h = count*11+3
            loop = W.sweep([(0,0,h),(-10,0,h-5),(-10,0,5-h),(0,0,-h),(10,0,5-h),
                            (10,0,h-5),(0,0,h)], [7]*7, 4, [ROPE,ROPE,CORD,CORD,ROPE,ROPE])
            if k == 'a':
                loop.rot('Y',90)
        threads.add(loop.mv(y=y))
    for y in ((22,) if k=='b' else (-59,22)):
        pos = {'a': (-33,y,14), 'b':(-99,y,1),'c':(-14,y,-43)}[k]
        threads.add(W.ball(13,CORD).mv(*pos))
    mesh('Laços de sisal', threads, root)
    return root


def saddle(d, col):
    g = G()
    for i,y in enumerate((86,256)):
        g.add(board((0,y,-17),(58,23,81), BARK if i else NAVY))
        g.add(board((-58,y,-38),(130,28,27), OAK, (-1)**i*5))
        g.add(dot((-125,y,-38),10,GOLD))
        g.add(rod((-31,y-12,-54),(-31,y+12,17), 6,ROPE,4))
        g.add(rod((-33,y+12,-54),(-33,y-12,17), 6,CORD,4))
    g.add(board((-68,171,-58),(36,234,26),BARK,3))
    mesh('Cangalha • cruzetas de sisal', g, d.root)
    lock = W.slab([(-12,-10),(10,-10),(92,0),(98,27),(75,34),(69,19),(-8,12)],15,0,col)
    lock.add(dot((-10,0,0),11,GOLD))
    lock.add(rod((0,75,23), (65,75,23), 10, GOLD))
    d.lock = mesh('Trava • lingueta', lock, d.root, (-46,13,-13))


def crank(d, p, radius, color, angle, back=False):
    g = W.slab([(-18,-11),(-16,14),(15,18),(radius,10),(radius+12,-14),
                (radius-4,-17),(14,-8)], 14, 3, GOLD)
    g.add(dot((-11,0,0),13,NAVY,6,12)).add(dot((-18,0,0),8,CREAM))
    g.add(W.lathe([(-91,14,GOLD),(-83,19,color),(-21,15,NAVY),(-6,10)],7)
          .rot('Z',-90).mv(y=radius))
    if back:
        g.rot('Z',90)
    d.crank = mesh('Manivela • pomo', g, d.root, p)
    d.palm = mm((-radius,-54,0) if back else (-54,radius,0))
    d.axis = int(back)
    d.angle = angle


def buoy(d):
    saddle(d, RED)
    g = G()
    g.add(W.lathe([(-56,85,NAVY),(-48,91),(38,91,BARK),(45,86)],12,
                  lambda i,j: OAK if j%2 else BARK).rot('Z',-90))
    for a in range(0,360,45):
        g.add(board((0,100,0),(90,24,17),SEA if a else GOLD).rot('X',a))
        g.add(board((-67,58,0),(15,96,16), BARK if a%90 else OAK).rot('X',a))
        g.add(dot((-78,67,0),6,GOLD,5).rot('X',a))
    float_ring = band(111, 24, 22, 16, lambda j,i: (CREAM if (j+1)%4<2 else RED), 9)
    g.add(float_ring.rot('Z',-90).mv(x=-66))
    g.add(dot((-87,0,0),35,SEA,8,27)).add(dot((-101,0,0),24,NAVY,8,9))
    for a in (45,135,225,315):
        g.add(board((-67,111,0),(52,55,10), ROPE).rot('X',a))
    d.rotor = mesh('Tambor • boia e pás',g,d.root,(-113,184,-109))
    crank(d,(-224,184,-109),87, RED, -145)
    g = board((-127,110,39),(187,22,15), SEA).rot('Y',27,(-127,110,39))
    g.add(board((-127,196,39),(187,22,15), NAVY).rot('Y',27,(-127,196,39)))
    for y in (110,196):
        g.add(rod((-60,y,-43),(-63,y,17),11,GOLD,5))
        g.add(rod((-207,y,72),(-229,y,118),8,RED,5))
    for y in (58,74):
        g.add(rod((-111,y,-82),(-61,y,-34),8,ROPE,5))
    g.add(board((-106,64,-100),(118,20,32),RED,0))
    g.add(rod((-158,51,-100),(-158,57,-100),10,GOLD))
    mesh('Berço da jangada',g,d.root)
    d.feed.location = mm((-141,164,71))
    d.feed.rotation_euler.y = radians(27)


def puffer(d):
    saddle(d,SEA)
    d.rotor = mesh('Tambor • listras do baiacu',
                   W.lathe([(-109,68),(-91,88),(87,88),(103,70)],10,
                           lambda i,j: [SEA,AQUA,SEA,NAVY,SEA][j%5]),
                   d.root,(-155,210,-111))
    d.feed.parent = d.rotor
    body = W.lathe([(-151,29,SEA),(-125,85,MANGO),(-106,106,GOLD),(-92,103)],10)
    body.add(W.lathe([(78,94),(100,119),(144,109),(180,73),(183,42)],12,
                     lambda i,j: CREAM if j in (7,8,9) else MANGO if i==0 else GOLD))
    for s in (-1,1):
        body.add(W.gem(43,CREAM,8,4).mv(s*102,125,25))
        body.add(dot((s*139,133,25),25,INK,8,12))
        body.add(dot((s*147,141,34),8,CREAM))
        body.add(dot((s*111,128,-14),14,RED))
        fin = W.slab([(-92,0),(-57,29),(-31,22),(-41,-2),(-72,-20)],18,0,MANGO,x=s*113)
        body.add(fin)
    for a in (-45,-15,15,45,145,180,215):
        body.add(rod((0,106,104),(0,102,147),15,MANGO,5,0).rot('Y',a))
    body.add(band(38,14,14,10,RED,6).mv(y=185))
    body.add(W.lathe([(178,30,INK),(183,30)],8))
    tail = W.slab([(-137,10),(-174,61),(-190,58),(-179,0),(-190,-58),(-174,-61),(-137,-10)],27,0,SEA)
    body.add(tail.mv(x=32))
    mesh('Baiacu • bochechas e cauda',body,d.root,(-155,210,-111))
    g = W.lathe([(-24,26,NAVY),(-14,34,GOLD),(19,33)],8)
    for angle in (0,120,240):
        g.add(board((0,0,55),(22,15,44),CREAM).rot('Y',angle))
    for y in (86,256):
        g.add(rod((58,y-68,36),(100,y-68,73),14,BARK,5))
    mesh('Flor de lata',g,d.root,(-155,68,-111))
    crank(d,(-155,31,-111),87,MANGO, -48, True)


def squid(d):
    saddle(d,PINK)
    hood = W.slab([(-107,-41),(-95,29),(-49,80),(22,114),(137,125),
                   (88,85),(95,40),(109,-37),(52,-74),(-56,-78)],147,31,PLUM)
    hood.add(W.slab([(-69,29),(-35,81),(17,123),(139,130),(77,78),(93,28)],
                    159,18,PINK))
    hood.add(W.slab([(2,103),(91,167),(132,123),(67,108)],32,0,LILAC))
    for y,z,r in ((49,81,12),(72,95,7),(-19,64,7)):
        hood.add(dot((-81,y,z),r,CREAM))
    mesh('Capuz • barbatana',hood,d.root,(-133,209,-72))
    eye = W.lathe([(-44,48,CREAM),(-35,74,PINK),(-20,87,PLUM),(15,87,PLUM)],12).rot('Z',-90)
    eye.add(dot((-47,0,0),64,CREAM,12,9))
    eye.add(dot((-54,0,0),46,AQUA,10,9))
    eye.add(dot((-60,11,0),34,INK,10,9))
    eye.add(dot((-66,19,17),11,CREAM,6))
    for a in range(0,360,45):
        eye.add(board((-22,83,0),(27,11,14),GOLD if not a else LILAC).rot('X',a))
    d.rotor = mesh('Tambor • olho vesgo',eye,d.root,(-218,211,-76))
    d.feed.location = mm((-145,210,-290))
    curls = G()
    for s in (1,-1):
        pts = [(-173,207+s*y,z) for y,z in [(53,-109),(97,-174),(113,-247),
               (132,-319),(183,-338),(210,-310),(195,-282),(173,-287)]]
        curls.add(W.sweep(pts,[37,31,26,22,20,17,13,4],6,
                          lambda i,j: CREAM if j==2 else PINK if j in (0,1,5) else PLUM))
        for x,y,z in pts[2:5]:
            curls.add(dot((x-21,y,z),10,LILAC,6))
    d.curls = mesh('Tentáculos • sanfona',curls.mv(173,-207,109),d.root,(-173,207,-109))
    arm = W.slab([(-71,-28),(-44,23),(39,14),(62,-18),(22,-38)],66,0,BARK)
    arm.add(dot((-46,0,0),30,GOLD,8,69)).add(dot((-85,0,0),23,NAVY,8,14))
    for a in (-33,33):
        arm.add(board((0,-42,1),(89,16,13),ROPE).rot('Y',a,(0,-42,1)))
    mesh('Remendo • cotovelo de madeira',arm,d.root,(-197,114,-81))
    crank(d,(-295,114,-81),72,AQUA,-123)


BUILD = dict(a=buoy,b=puffer,c=squid)


def base():
    # Mesma seleção de anims_v2.build_models, cortando as faces do cano fechado
    # em memória antes de unir os sólidos. Sem chamar o exportador.
    put = W.Weapon.put
    barrel = W.lathe(AM.BARREL_PROF, 10, cz=AM.ZB)
    def visible(w, g, bone, mat='default', group=''):
        args = AV.rule_arpao(g,bone,mat,group)
        if not args:
            return g
        if g.v == barrel.v:
            n = 1 + 10*next(i for i,p in enumerate(AM.BARREL_PROF) if p[0]==AM.CUT)
            g.f, g.c = g.f[:n], g.c[:n]
        return put(w,*args)

    with patch.object(W.Weapon,'put',visible):
        w = W.arpao()
    AM.extra_model(w)
    w.items = {key:g for key,g in w.items.items() if not key[2] or key[2] in AM.visible_groups()}
    objs = W.build_objects(w)
    # Mesmas proporções de HarpoonSight em eixos de projeto (+Y, +Z).
    length = 1.327
    h = .044+.022*length
    for parts,dist in ((S.traseira(),.5),(S.frente(),.09)):
        for obj in parts:
            obj.scale = (length,)*3
            obj.location = (0,.612-dist*length,h)
            objs.append(obj)
    return objs,h


def tri(objects):
    return sum(len(o.data.loop_triangles) for o in objects if o.type=='MESH')


def assemble(k):
    SC.timeline_markers.clear()
    objects,height = base()
    d = SimpleNamespace(k=k, base=objects, h=height, root=pivot('Kit • '+NAMES[k]))
    d.feed = bundle(k,d.root)
    BUILD[k](d)
    d.crank.rotation_euler[d.axis] = radians(d.angle)
    d.ammo = set(d.feed.children_recursive)
    d.kit = set(d.root.children_recursive) - d.ammo
    d.count = (tri(d.kit),tri(d.ammo))
    print('MALHAS',k,d.count,[(o.name,tri([o])) for o in sorted(d.kit,key=lambda o:o.name)],flush=True)
    assert d.count[0]<=1500 and d.count[1]<=400
    return d


def light():
    SC.render.engine = 'CYCLES'
    SC.cycles.device = 'CPU'
    SC.cycles.samples = 3 if PROOF else 8
    SC.cycles.use_denoising = False
    SC.cycles.max_bounces = 0
    SC.render.film_transparent = True
    SC.view_settings.view_transform = 'Standard'
    SC.render.image_settings.file_format = 'PNG'
    SC.render.image_settings.color_mode = 'RGBA'
    SC.render.resolution_percentage = 100
    for name,xyz,power in [('Sol',(-4,-2,6),2.05),('Recorte',(2,4,3),1.7)]:
        lamp = bpy.data.lights.new(name,'SUN')
        lamp.energy = power
        lamp.angle = .15
        obj = bpy.data.objects.new(name,lamp)
        SC.collection.objects.link(obj)
        obj.rotation_euler = V(xyz).to_track_quat('Z','Y').to_euler()
    # Ambiente uniforme, sem reflexos especulares.
    mat = H.palette_material()
    nt = mat.node_tree
    bs = nt.nodes.get('Principled BSDF')
    bs.inputs['Emission Strength'].default_value = .36
    bs.inputs['Specular IOR Level'].default_value = .0
    nt.links.new(bs.inputs['Base Color'].links[0].from_socket,bs.inputs['Emission Color'])
    for o in SC.objects:
        if o.type == 'MESH':
            o.data.materials.clear()
            o.data.materials.append(mat)
    if SC.world.node_tree:
        SC.world.node_tree.nodes.get('Background').inputs[1].default_value = 0


def camera(name, target, offset, width=None, fov=35, up=(0,0,1)):
    cd = bpy.data.cameras.new(name)
    cam = bpy.data.objects.new(name,cd)
    SC.collection.objects.link(cam)
    cam.location = V(target)+V(offset)
    cam.rotation_euler = AV.V._look(-V(offset).normalized(),V(up))
    cd.clip_start = .005
    if width:
        cd.type = 'ORTHO'
        cd.ortho_scale = width
        cd.sensor_fit = 'HORIZONTAL'
    else:
        cd.sensor_fit = 'VERTICAL'
        cd.sensor_height = 24
        cd.lens = 12 / np.tan(radians(fov)/2)
    cd.display_size = .04
    return cam


def player(d):
    c = AV.C.make('arpao')
    pose = c.clips['Idle']['pose'](0)
    frame = pose.world(c.gun) @ AV.A.inv(c.B.world(c.gun)) @ c.PH
    # render_arpao_models no referencial local do arpão. A cena permanece em metros.
    view = c.views[1]
    inv = AV.A.inv(frame)
    eye,tgt = [V(AV.A.pt(inv@c.PH,view[k])) for k in ('eye','tgt')]
    d.fp = camera('Câmera • Idle',tgt,eye-tgt,fov=view['fov'],up=AV.A.vec(inv,(0,1,0)))
    d.ads = camera('Câmera • anéis',(0,.49,d.h),(0,-.84,0),fov=26)
    d.hands = []
    for skin,side in zip(AV.V.hands(),['Esquerda','Direita']):
        me = bpy.data.meshes.new(side)
        me.from_pydata(skin.v.tolist(),[],skin.t.tolist())
        uv = me.uv_layers.new()
        uv.data.foreach_set('uv',skin.uv[[l.vertex_index for l in me.loops]].reshape(-1))
        d.hands.append(H.new_obj('Mão • '+side,me))
    env = c.env(c.iPH @ frame)
    def hold():
        bpy.context.view_layer.update()
        palm = d.crank.matrix_world @ d.palm
        if d.axis:
            env.lhand(env.hand(palm+V((0,-.012,0)),(.7,.1,-1),(0,1,.2)))
        else:
            env.lhand(env.hand(palm+V((-.013,0,0)),(.2,.5,-1),(1,0,.1)))
        env.fingers(1.0)
        for o,sk in zip(d.hands,AV.V.hands()):
            v = sk.deform(env.P) @ inv[:3,:3].T + inv[:3,3]
            o.data.vertices.foreach_set('co',v.reshape(-1))
            o.data.update()
    d.hold = hold
    hold()


def render(cam,size,objects):
    SC.camera = cam
    show = set(objects)
    for o in SC.objects:
        if o.type == 'MESH':
            o.hide_render = o not in show
    SC.render.resolution_x, SC.render.resolution_y = size
    path = OUT / '_render.png'
    SC.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    with Image.open(path) as im:
        result = im.convert('RGBA')
    path.unlink()
    return result


def paper(img, shadow=False):
    w,h = img.size
    grad = Image.linear_gradient('L').resize((1,h)).resize(img.size)
    bg = Image.composite(Image.new('RGB',img.size,'#c3d1d5'),Image.new('RGB',img.size,'#eff2ef'),grad)
    if shadow:
        a = img.getchannel('A')
        mask = Image.new('L',img.size)
        mask.paste(a,(0,int(h*.035)))
        bg.paste('#465e70',(0,0,w,h),mask.filter(ImageFilter.GaussianBlur(h*.025)).point(lambda x:x*.27))
    bg.paste(img,(0,0),img)
    return bg


def gallery(d):
    k = d.k
    d.prefix = str(OUT / ('conceito_'+k+'_'))
    player(d)
    light()
    d.all = list(d.kit | d.ammo) + d.base
    d.side = camera('Câmera • perfil',(-.06,.21,-.102 if k=='c' else -.046),(-2,-.39,.57),1.50)
    mid = d.feed.matrix_world.translation.copy()
    direction = {'a':(-1,1.4,2.4),'b':(-1.55,1.85,1),'c':(-2,1.1,.9)}[k]
    d.item = camera('Câmera • inventário',mid,direction,.39 if k=='a' else .49)
    w = 900 if PROOF else 1800
    for label,cam,sz,obs in [('perfil',d.side,(w,w//2),d.all),('feixe',d.item,(w*2//3,w*5//9),d.ammo),
                             ('fp',d.fp,(w,w*9//16),d.all+d.hands),('mira',d.ads,(w,w*9//16),d.all+d.hands)]:
        im = render(cam,sz,obs)
        paper(im,label in ('perfil','feixe')).save(d.prefix+label+'.png')


# Objetos de cena só para o primeiro quadro. Não são peças do kit.
def prop(d):
    if d.k == 'a':
        g = W.lathe([(-140,145,BARK),(-112,165),(0,181),(106,165,NAVY),
                     (125,168,INK),(125,147,BARK),(62,137)],12,
                    lambda i,j: OAK if j%2 else W.WOOD)
        for z in (-89,82):
            g.add(W.lathe([(z,174,NAVY),(z+19,177)],12))
        g.add(dot((-182,0,0),40,CREAM,8,9))
        g.add(board((-189,0,0),(10,60,15),RED))
        g.add(board((-189,0,0),(10,16,60),RED))
    elif d.k == 'b':
        g = W.lathe([(-125,116,NAVY),(-112,125,SEA),(86,159,CREAM),
                     (110,164,NAVY),(125,167,INK),(125,149,SEA),(85,140)],12)
        g.add(W.sweep([(0,-155,90),(-153,-126,21),(-166,0,-66),(-153,126,21),
                       (0,155,90)],[8]*5,6,ROPE))
        for s in (-1,1):
            g.add(W.ball(18,GOLD).mv(0,s*154,90))
    else:
        g = W.lathe([(-160,119,PLUM),(-121,146,PINK),(-93,146,PLUM),
                     (26,146,LILAC),(85,75,PLUM),(102,75,GOLD),(106,89,GOLD),
                     (135,89,INK),(135,65,NAVY),(115,65)],10)
        g.add(dot((-145,0,-34),52,CREAM,10,11))
        g.add(dot((-154,0,-34),33,AQUA,8,11))
        g.add(dot((-159,0,-34),21,INK,8,11))
    return mesh(['Barril','Balde','Tinteiro']['abc'.index(d.k)],g.rot('X',90),None,(-130,194,-285))


def storyboard(d):
    k = d.k
    d.prop = prop(d)
    d.prop.data.materials.append(H.palette_material())
    d.first = bpy.data.objects['Peixinho 01']
    d.rest = d.feed.location.copy()
    # Plano de detalhe para acompanhar o feixe.
    d.close = camera('Câmera • ciclo',(-.155,.33,-.12),
                     {'a':(-2,.4,.95),'b':(-2,-.81,1.18),'c':(-2,.9,.85)}[k],.941)
    start = camera('Câmera • surpresa',(-.13,.18,-.085),(-2,.65,.73),1.05)
    fit = camera('Câmera • encaixe',(-.11,.19,-.211 if k=='c' else -.136),(-2,-.89,.76),1.36 if k=='c' else 1.23)
    end = camera('Câmera • fecho',(-.11,.165,-.155 if k=='c' else -.093),(-2,-1.45,1.1),1.13)
    d.fly = {'a':(-.21,0,.165), 'b':(0,-.295,.09), 'c':(0,0,-.168)}[k]
    if k=='b':
        d.cheek = bpy.data.objects['Baiacu • bochechas e cauda']
    d.track = [d.root,d.prop,d.lock,d.crank,d.rotor,d.feed,d.first]
    if k=='c':
        d.track.append(d.curls)
    if k=='b':
        d.track.append(d.cheek)
    SC.frame_start, SC.frame_end = 1,9
    SC.render.fps = 4
    SC.frame_set(1)
    shots, mounting, player_frames = [], [], []
    bpy.context.view_layer.update()
    home = d.crank.matrix_world @ d.palm
    for f in range(1,10):
        t = max(0,f-6)
        d.root.rotation_euler.x = radians([12 if k=='b' else -26,16,0][min(2,f-1)])
        d.root.location = [(0,.016,.19),(-.21,0,-.145),(0,0,0)][min(2,f-1)]
        d.prop.scale = (1 if f==1 else 0,)*3
        d.root.scale = (.74 if f==1 else 1,)*3
        d.lock.rotation_euler.x = radians(-82 if f < 5 else 0)
        d.crank.rotation_euler[d.axis] = radians(d.angle + t*40)
        d.rotor.rotation_euler[d.axis] = radians([0,6,27,36][t] if k=='b' else [0,15,53,83][t])
        d.feed.scale = (0 if f<3 else 1,)*3
        d.feed.location = d.rest + V(d.fly)*{3:1,4:.48}.get(f,0)
        d.first.location = (0,0,0)
        if k=='c':
            d.curls.scale.z = [.91,1,1,.94,1,1,.87,.75,1][f-1]
        if f>=6:
            u = [0,.28,.8,1][t]
            if k=='b':
                d.cheek.scale.x = d.cheek.scale.z = [1,1.07,1.18,.98][t]
                d.first.location = d.rotor.rotation_euler.to_matrix().inverted() @ V(
                    (0,[0,.056,.241,.446][t],[0,.053,-.029,-.069][t]))-V((0,0,.097))
                d.first.rotation_euler.y = -d.rotor.rotation_euler.y
            elif k=='a':
                d.feed.location += d.feed.rotation_euler.to_matrix() @ V((.022*u,0,0))
                d.first.location = d.feed.rotation_euler.to_matrix().inverted() @ V(
                    ((0,-.047,-.064,-.064)[t],(0,.03,.177,.422)[t],(0,-.101,-.232,-.232)[t]))
                d.first.rotation_euler.y = radians(63*u)
            else:
                d.feed.location.z += .022*u
                d.first.location = (0,[0,.045,.202,.439][t],0)
        for o in d.track:
            for key in ('location','rotation_euler','scale'):
                o.keyframe_insert(data_path=key,frame=f)
        SC.timeline_markers.new((MOUNT if f<=5 else FIRE)[k][f-1 if f<=5 else t],frame=f)
        SC.frame_set(f)
        if f<=5:
            cam = [start,fit,fit,end,end][f-1]
            objects = (list(d.kit)+[d.prop]) if f==1 else d.all
            im = paper(render(cam,(640,516),objects),True)
            mounting.append(im)
        else:
            im = paper(render(d.close,(768,604),d.all))
            if t>=2:
                wake(d,im)
            shots.append(im)
            # O desenho da mão fica constante no ciclo. A palma acompanha o pomo.
            d.hands[0].location = (d.crank.matrix_world @ d.palm) - home
            d.hands[0].keyframe_insert(data_path='location',frame=f)
            player_frames.append(paper(render(d.fp,(960,540),d.all+d.hands)))
    strip(d,'montagem',mounting,MOUNT[k])
    strip(d,'tiro',shots,FIRE[k])
    player_frames[0].save(d.prefix+'fp.gif',save_all=True,append_images=player_frames[1:],
                          loop=0,duration=[380,200,200,380],disposal=2)
    check_view(d)
    SC.frame_set(6)
    save_scene(d)


def check_view(d):
    # Compara a área central, do anel à conta, nos quatro quadros do giro.
    # Render sem a carcaça como controle. Margem para sombras no aro externo.
    SC.frame_set(6)
    box = (366,191,434,259)
    control = np.asarray(render(d.ads,(800,450),d.base).crop(box),dtype=int)
    for f in range(6,10):
        SC.frame_set(f)
        test = np.asarray(render(d.ads,(800,450),d.all+d.hands).crop(box),dtype=int)
        diff = np.mean(np.abs(test-control))
        print('MIRA', d.k, f, 'diferença média', round(diff,3))
        assert np.array_equal(test[:,:,3],control[:,:,3]) and diff<2


def wake(d,im):
    # Traços de quadrinho no plano da imagem. Âncoras projetadas do modelo.
    from bpy_extras.object_utils import world_to_camera_view
    origin = sum((v.co for v in d.first.data.vertices[:3]), V()) / 3
    def project(y):
        v = world_to_camera_view(SC,d.close,d.first.matrix_world @ (origin+V((0,y+.112,0))))
        return V((im.width*v.x,im.height*(1-v.y)))
    p = project(-.098)
    e = (project(.115)-p).normalized()
    up = V((e.y,-e.x))
    dr = ImageDraw.Draw(im)
    for dy,length in [(18,51),(0,72),(-17,42)]:
        a = p+dy*up-e*24
        dr.line([tuple(a),tuple(a-length*e)],fill=CREAM,width=6)
        dr.line([tuple(a),tuple(a-length*e)],fill=ACCENTS[d.k],width=3)
    for u,v,r in ((-54,30,9),(-38,-32,6),(-88,23,4)):
        c = p+u*e+v*up
        dr.polygon([tuple(c+V((x*r,y*r))) for x,y in
                    [(0,-1.5),(.25,-.3),(1,0),(.25,.3),(0,1.5),(-.25,.3),(-1,0),(-.25,-.3)]],CREAM)


MOUNT = {
    'a':['Salta do barril','Vira de lado','Pousa no berço','Desliza a jangada','A lingueta fecha'],
    'b':['Pula do balde','Mostra o dorso','Encosta no flanco','Veste a coroa','A lingueta fecha'],
    'c':['Escapa do tinteiro','Abre os braços','Abraça a madeira','Puxa a esteira','A lingueta fecha']}
FIRE = {
    'a':['Pomo vermelho','A boia roda','A jangada anda','Um peixe voa'],
    'b':['Cauda em repouso','O dorso gira','Infla a bochecha','Cuspiu!'],
    'c':['Olho à espreita','A pupila gira','A saia encolhe','Soltou um!']}


def font(size,style='Bold'):
    path = subprocess.check_output(['fc-match','-f','%{file}',f'DejaVu Sans Condensed:style={style}'],text=True)
    return ImageFont.truetype(path,size)


def strip(d,tag,images,words):
    w,h = images[0].size
    width = (w+10)*len(words)+22
    page = Image.new('RGB',(width,h+193),NAVY)
    dr = ImageDraw.Draw(page)
    accent = ACCENTS[d.k]
    dr.rounded_rectangle((22,19,88,82),10,accent)
    dr.text((55,50),d.k.upper(),fill=INK,font=font(45),anchor='mm')
    dr.text((109,50),NAMES[d.k],fill=CREAM,font=font(46),anchor='lm')
    label = 'MONTAGEM   /   VOLTE OS QUADROS PARA DESMONTAR' if tag=='montagem' else 'CICLO DE TIRO   /   CÂMERA LENTA'
    dr.text((width-28,52),label,fill='#b1ced7',font=font(29),anchor='rm')
    for j,(im,word) in enumerate(zip(images,words)):
        x = 16+j*(w+10)
        page.paste(im,(x,100))
        dr.text((x+8,h+145),f'{j+1:02}',fill=accent,font=font(34),anchor='lm')
        dr.text((x+80,h+145),word,fill=CREAM,font=font(38),anchor='lm')
    page.save(d.prefix+tag+'.png')
    frames = [im.resize((w*3//4,h*3//4),Image.Resampling.LANCZOS) for im in images]
    if tag=='montagem':
        frames += frames[-2:0:-1]
    frames[0].save(d.prefix+tag+'.gif',save_all=True,append_images=frames[1:],loop=0,
                   duration=[650,350,480,380,950,380,480,350] if tag=='montagem' else [350,200,200,450],
                   disposal=2)


def save_scene(d):
    # O item de inventário usa as mesmas malhas, em coleção independente.
    for col in list(bpy.data.collections):
        if not col.objects:
            bpy.data.collections.remove(col)
    def group(title,objects,hidden=False):
        col = bpy.data.collections.new(title)
        SC.collection.children.link(col)
        col.hide_render = col.hide_viewport = hidden
        for o in objects:
            col.objects.link(o)
            SC.collection.objects.unlink(o)
            o.hide_render = False
        return col
    group('01   Arpão Baleeiro + mira',d.base+[o for o in SC.objects if o.name.startswith('M_')])
    group('02   '+NAMES[d.k],[d.root,*d.kit])
    group('03   Feixe em cena',d.ammo)
    inventory = pivot('Item de inventário')
    copies = []
    for o in d.ammo:
        item = o.copy()
        item.animation_data_clear()
        item.parent = inventory
        copies.append(item)
        SC.collection.objects.link(item)
    group('04   Inventário • isolado na origem',[inventory,*copies],True)
    group('05   Mãos • ciclo (quadros 6–9)',d.hands,True)
    group('06   Origem do kit',[d.prop])
    group('07   Câmeras e luzes',[o for o in SC.objects if o.type in ('CAMERA','LIGHT')])
    SC.camera = d.side
    SC.render.resolution_x, SC.render.resolution_y = 1800,900
    SC.render.filepath = '//'+d.k+'_quadro_'
    for area in bpy.context.screen.areas:
        if area.type == 'VIEW_3D':
            space = area.spaces.active
            space.overlay.show_overlays = False
            space.shading.color_type = 'TEXTURE'
            space.region_3d.view_perspective = 'CAMERA'
            space.region_3d.view_camera_zoom = 12
    for img in bpy.data.images:
        if img.name=='palette.png' and not img.packed_file:
            img.pack()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.context.preferences.filepaths.file_preview_type = 'NONE'
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.wm.save_as_mainfile(filepath=d.prefix[:-1]+'.blend',compress=True,copy=True)


def compare(counts):
    w, gap = 840, 18
    width = 3*w+4*gap
    page = Image.new('RGB',(width,1570),NAVY)
    dr = ImageDraw.Draw(page)
    dr.text((32,65),'Arpão Baleeiro',font=font(68),fill=CREAM,anchor='lm')
    dr.text((width-32,69),'GATLING   /   ESTUDO DE SILHUETAS',font=font(32),fill='#aaccd5',anchor='rm')
    dr.line((26,126,width-26,126),fill='#43647b',width=2)
    for j,k in enumerate(BUILD):
        x = gap+j*(w+gap)
        a,b = counts[k]
        dr.rounded_rectangle((x,151,x+68,219),12,ACCENTS[k])
        dr.text((x+34,184),k.upper(),font=font(47),fill=INK,anchor='mm')
        dr.text((x+90,183),NAMES[k],font=font(48),fill=CREAM,anchor='lm')
        dr.text((x+w-12,185),str(COUNTS[k])+' arpões',font=font(31),fill='#cbe3eb',anchor='rm')
        for label,tag,y,h in [('PERFIL','perfil',245,420),('1ª PESSOA   /   90°','fp',673,473),
                              ('MIRA   /   DETALHE','mira',1154,330)]:
            with Image.open(OUT/f'conceito_{k}_{tag}.png') as im:
                if tag=='mira':
                    im = im.crop((304,272,1496,740))
                page.paste(im.resize((w,h),Image.Resampling.LANCZOS),(x,y))
            dr.text((x+20,y+25),label,font=font(20),fill='#465e70',anchor='lm')
        dr.text((x+15,1524),f'Kit   {a:,} tri'.replace(',','.'),fill=CREAM,font=font(30),anchor='lm')
        dr.text((x+w-15,1524),f'Feixe   {b} tri',fill='#b4cdda',font=font(30),anchor='rm')
    page.save(OUT/'comparacao.png')


def main():
    counts = {}
    for k in [a for a in ARGS if a in BUILD] or list(BUILD):
        d = assemble(k)
        counts[k] = d.count
        gallery(d)
        if not PROOF:
            storyboard(d)
    if len(counts)==3:
        compare(counts)


if __name__ == '__main__':
    main()
