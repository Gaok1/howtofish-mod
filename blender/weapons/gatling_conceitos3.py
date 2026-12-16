"""Arpão Baleeiro • três estudos de animação para o mod.
blender -b --factory-startup --python-exit-code 1 -P blender/weapons/gatling_conceitos3.py
Após --: a/b/c para selecionar, silhuetas para os desenhos, prova para enquadramentos.
Os controles são objetos com keyframes, no referencial local de anims_v2 (metros).
"""
import sys
from pathlib import Path
from types import SimpleNamespace
from math import pi, tau, radians, sin, cos
from functools import lru_cache
from unittest.mock import patch

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import bpy
import numpy as np
from mathutils import Vector as V, Matrix
from PIL import Image, ImageDraw, ImageFilter
import gatling_conceitos as R
from gatling_conceitos import H, W, AM, SC, G, mm, pivot, mesh, band, board, rod, dot, camera, tri
from gatling_conceitos2 import paper, dart, RUST, OX, BURNT, STEEL, LIGHT, IRON, DARK, TWINE, WOOD

OUT = HERE.parents[1]/'build/previews/gatling3'
OUT.mkdir(parents=True, exist_ok=True)
R.OUT = OUT
font = lru_cache(None)(R.font)
NAME = dict(a='Luneta de ferro', b='Roda bipartida', c='Leque de porão')
VERB = dict(a='A luva se estende', b='As folhas se fecham', c='As pás se abrem')
COUNT = dict(a=8,b=10,c=8)
PAPER, INK, RED, GRAY = '#f2efe7','#182125','#ff9056','#b6c4c7'
KEYS = [a for a in R.ARGS if a in NAME] or list(NAME)


def silhouettes():
    # Estudos de massas, em vista lateral e de frente, antes de construir em 3D.
    page = Image.new('RGB',(2220,1260),PAPER)
    pen = ImageDraw.Draw(page)
    pen.rectangle((0,0,2220,118), INK)
    pen.text((52,57),'Arpão Baleeiro    /    silhuetas',font=font(53),fill=PAPER,anchor='lm')
    pen.text((2168,58),'ESTUDO  03      •      MASSAS',font=font(27),fill=RED,anchor='rm')
    for j,k in enumerate(NAME):
        y = 296+374*j
        pen.line((50,y+182,2170,y+182),fill='#bdbab0',width=2)
        pen.text((50,y-65),k.upper(),font=font(66),fill='#ad4526')
        pen.text((50,y+22),NAME[k],font=font(35),fill=INK)
        pen.text((50,y+78),VERB[k],font=font(25),fill='#596268')
        def poly(*pts):
            pen.polygon([(866+x,y-z) for x,z in pts],fill='black')
        def disc(x,z,r):
            pen.ellipse((x-r,z-r,x+r,z+r),fill='black')
        poly((-452,40),(-330,40),(-230,17),(0,31),(306,19),(565,20),(565,0),(293,-10),
             (227,-54),(16,-57),(-98,-31),(-179,-38),(-216,-134),(-272,-134),(-261,-51),(-330,-51),(-452,-90))
        for x in (-50,489):
            poly((x-20,12),(x-9,94),(x+12,94),(x+19,12))
        disc(824,y+69,52)
        poly((-69,-64),(-40,-77),(-114,-156),(-140,-153))
        disc(739,y+153,18)
        z = [-63,-100,-86][j]
        poly((270,10),(540,z+22),(837,z+5),(837,z-7),(516,z-29),(259,-39))
        poly((-36,-88),(592,z-51),(590,z-60),(-38,-97))
        a,b,r = [(524,823,87),(648,760,134),(584,792,112)][j]
        for t in range(-2,3):
            h = z+t*(r-15)/2
            poly((a,h+14),(b,h+14),(b+62,h),(b,h-14),(a,h-14))
        for x,l in [(a,58),(b-49,19)] if j!=1 else [(a-12,94)]:
            poly((x,z-r),(x+l,z-r),(x+l,z+r),(x,z+r))
        n = COUNT[k]
        for i in range(n):
            a = tau*(i+.5)/n
            x,h = 1970+int((r-18)*sin(a)),y+20+int((r-18)*cos(a))
            pen.line((1970,y+20,x,h),fill='black',width=16 if j==2 else 34)
            disc(x,h,[22,31,26][j])
        disc(1970,y+20,[64,110,33][j])
    page.save(OUT/'silhuetas.png')



# Todo o desenho local usa mm. A conversão ocorre em mesh, pivot ou na pose.
def origin(o, p, parent=None):
    o.data.transform(Matrix.Translation(-V(p)))
    o.location = p
    o.parent = parent
    return o


def original(d):
    # Separa os sólidos antes de Weapon.put agregá-los pelo osso. A tampa e o
    # cano aberto da Oficina fazem parte do visual comum da conversão nas duas versões.
    put = W.Weapon.put
    barrel = W.lathe(AM.BARREL_PROF,10,cz=AM.ZB)
    def split(w,g,bone,mat='default',group=''):
        args = R.AV.rule_arpao(g,bone,mat,group)
        if not args:
            return g
        g,bone,mat,group = args
        if g.v == barrel.v:
            g = W.lathe([q for q in AM.BARREL_PROF if q[0]<=AM.CUT],10,cz=AM.ZB)
        elif bone=='Gun' and min(p.y for p in g.v)>.53:
            group = 'boca'
        elif bone=='Mag':
            if max(p.x for p in g.v)<-.039:
                group = 'madeira'
            elif min(p.y for p in g.v)>-.019:
                group = 'fio'
        return put(w,g,bone,mat,group)
    with patch.object(W.Weapon,'put',split):
        w = W.arpao()
    AM.extra_model(w)
    w.items = {key:g for key,g in w.items.items() if key[2] in AM.visible_groups()|{'','boca','madeira','fio'}}
    base = W.build_objects(w)
    d.root = pivot('Gun • Baleeiro')
    d.slide = pivot('Descida • cano e olhal',d.root,(0,324,13))
    d.box = pivot('Caixa • melhoria',d.root)
    for o in base:
        tag,bone = o['htf_group'],o['htf_bone']
        o.name = bone+' • '+(tag or 'original')
        o.parent = d.root
        if tag in ('mag_cano','mag_ferrolho','boca') or bone=='Bolt':
            origin(o,(0,.324,.013),d.slide)
            o.location = (0,0,0)
            if tag=='mag_ferrolho':
                d.bolt = o
            if bone=='Bolt':
                o.name = 'Bolt • arpão central'
                d.spear = o
        elif tag=='mag_pull':
            if bone=='MagRelease':
                d.pull = origin(o,AM.PIVOT,d.root)
        elif tag.startswith('mag_'):
            o.parent = d.box
            if tag=='mag_gate':
                d.gate = origin(o,AM.HINGE_T,d.box)
        elif tag=='madeira':
            d.grip = origin(o,(-.05,-.062,-.086))
        elif bone=='Mag' and not tag:
            d.crank = origin(o,AM.REEL,d.root)
        elif bone=='MagRelease':
            d.latch = origin(o,AM.PIVOT,d.root)
        elif bone=='Trigger':
            d.trigger = origin(o,AM.TRIGGER_PIV,d.root)
    d.grip.parent = d.crank
    d.h = .044+.022*1.327
    for parts,offset in ((R.S.traseira(),.5),(R.S.frente(),.09)):
        for ob in parts:
            ob.parent = d.root
            ob.scale = (1.327,)*3
            ob.location = (0,.612-offset*1.327,d.h)
    d.raw = set(SC.objects)


def fittings(d):
    # Carrinho do cano, ponte fixa da alça e biela visual.
    g = board((0,404,29),(19,211,13),IRON)
    g.add(board((0,319,0),(50,43,60),BURNT))
    g.add(dot((-29,317,1),14,STEEL,6,12))
    g.add(board((0,490,17),(39,29,30),W.BRASS))
    mesh('Gun • ponte da alça',g,d.root)
    d.link = mesh('Corrediça • ferro',board((0,0,-65),(35,32,145),IRON)
                  .add(board((-19,0,-65),(6,15,135),RUST)),d.slide)
    g = board((0,5,-14),(68,55,41),IRON)
    g.add(dot((-38,0,-13),15,LIGHT,6,12))
    mesh('Descida • sapata',g,d.slide)
    d.strut = mesh('Escora • fuste',board((0,100,0),(34,200,23),W.WALNUT)
                   .add(board((-18,105,0),(5,175,15),W.WOOD)),d.root,(0,262,-26))
    # A manivela curta de Mag continua presente. A extensão abre na antiga ponta.
    hub = dot((-39,0,0),36,IRON,9,15)
    hub.add(dot((-49,0,0),26,BURNT,8,9)).add(dot((-56,0,0),13,LIGHT,6,9))
    for angle in range(0,360,60):
        hub.add(board((-40,0,39),(17,17,14),STEEL if angle==60 else IRON).rot('X',angle))
    mesh('Mag • catraca',hub,d.crank)
    g = W.slab([(-14,-8),(8,-13),(24,6),(79,10),(88,21),(72,35),(9,19),(-14,12)],17,0,RUST)
    g.add(dot((2,0,0),9,STEEL,5,40))
    g.add(board((-11,43,16),(8,42,10),LIGHT,10))
    d.arm = mesh('Braço • articulado',g,d.crank,(-65,-20,-16))
    d.handle = mesh('Pomo • bainha de madeira',W.lathe([(-100,15,IRON),(-91,19,WOOD),
                    (-81,15,W.WOOD_L),(-24,16,STEEL),(-14,20,BURNT),(0,13)],7).rot('Z',-90),d.arm,(0,74,21))
    # O punho original viaja dentro da bainha.
    d.grip.parent = d.handle
    d.grip.location = (.012,0,0)
    d.axis,d.palm = 0,V((-.125,-.05,-.03))
    # Correia com dois ramos contínuos, mais duas marcas de estopa em trânsito.
    d.lines = []
    for j in range(2):
        line = mesh(('Corda • ida','Corda • volta')[j],W.lathe([(0,5.8,TWINE if j else W.ROPE1),
                    (500,5.8)],5),d.root)
        mesh('Emenda • '+str(j+1),W.lathe([(-13,8,BURNT),(0,9,WOOD),(13,8)],5),line)
        d.lines.append(line)
    g = dot((-43,0,0),38,DARK,10,26)
    g.add(dot((-60,0,0),33,RUST,9,11)).add(dot((-67,0,0),15,STEEL,6,8))
    g.add(board((-68,16,0),(6,28,11),W.ROPE1))
    g.add(dot((-73,0,0),9,IRON,5,7))
    d.wheel = mesh('Olhal • roldana',g,d.slide,(0,224,-33))
    mesh('Olhal • gancho',board((-18,223,-30),(41,17,20),IRON),d.slide)


def tube(i,r,length):
    # Bocais escuros, chanfrados, uma listra de leitura no giro.
    col = [RUST,IRON,IRON,DARK,IRON,BURNT,IRON,DARK,IRON,IRON][i]
    return W.lathe([(-length/2,r, col),(length/2-24,r, DARK),(length/2-19,r+3,
                    RUST if i in (2,6) else STEEL),(length/2-4,r+3,LIGHT),
                    (length/2,r,STEEL),(length/2,r*.74,W.INK),(length/2-17,r*.74)],6)


def ring_color(j,i):
    return (STEEL if i==0 else LIGHT if i==2 else RUST if j in (0,1,5) else IRON)


def telescope(d):
    g = band(64,27,42,12,ring_color,5).add(band(89,6,13,12,BURNT))
    g.add(band(88,6,6,12,TWINE).mv(y=-24))
    d.cuff = mesh('Luva • aro do fuste',g,d.rotor,(0,-66,0))
    front = band(82,7,11,12,ring_color)
    rear = G()
    for i,a in enumerate(d.angles):
        rear.add(W.lathe([(-76,23,IRON if i%3 else BURNT),(46,23,STEEL),(57,23)],7).mv(z=66).rot('Y',a))
        front.add(tube(i,17,173).mv(y=31,z=66).rot('Y',a))
    mesh('Luva • tubos externos',rear,d.cuff)
    d.tip = mesh('Luneta • oito tubos',front,d.rotor)
    for j in (-1,1):
        mesh('Luva • tala '+str(j),board((j*88,35,0),(12,133,40),RUST)
             .add(dot((j*98,82,0),11,LIGHT,5,10)),d.cuff)


def book(d):
    # Duas folhas de cinco bocais cada. A lombada fica na haste central.
    d.leaves = []
    for sign in (-1,1):
        g = G()
        for i,a in enumerate(d.angles):
            if sin(radians(a))*sign<=0:
                continue
            unit = tube(i,27,120).mv(z=102)
            unit.add(board((0,-22,101),(61,41,61),IRON if i%3 else BURNT))
            unit.add(board((0,-19,132),(61,17,9),RUST if i%3 else STEEL))
            unit.add(board((0,-28,53),(28,26,73),W.DWALNUT if i%2 else RUST))
            unit.add(W.lathe([(-51,10,LIGHT),(-41,10)],5).mv(z=65))
            g.add(unit.rot('Y',a))
        d.leaves.append(mesh('Folha • '+('bombordo' if sign<0 else 'boreste'),g,d.rotor))
    spine = band(33,12,41,10,ring_color)
    spine.add(board((0,-14,0),(197,22,19),IRON))
    for sign in (-1,1):
        spine.add(rod((sign*87,-14,-20),(sign*87,-14,20),13,RUST,6))
    mesh('Lombada • colar',spine,d.rotor)


def fan(d):
    d.blades = []
    for j in range(4):
        g = W.slab([(-41,27),(-31,10),(-12,13),(31,76),(25,94),(-31,94)],22,0,IRON)
        g.add(board((0,0,79),(112,37,21),RUST if j in (0,3) else STEEL))
        for i in range(2):
            g.add(tube(2*j+i,22,112).mv(z=107).rot('Y',-16+32*i))
        g.add(W.lathe([(-68,17,STEEL),(-56,17)],6).mv(z=62))
        g.add(W.lathe([(-74,9,DARK),(-67,9)],5).mv(z=62))
        g.add(board((0,0,113),(106,20,11),W.WALNUT))
        d.blades.append(mesh('Pá dupla • %d'%(j+1),g,d.rotor))
    hub = band(29,9,99,10,ring_color)
    for y in (-78,78):
        hub.add(band(37,7,13,10,BURNT).mv(y=y))
    mesh('Miolo • coroa',hub,d.rotor)


def bundle(d):
    d.feed = pivot('Feixe • coroa',d.rotor)
    d.darts = []
    tie = G()
    for i,a in enumerate(d.angles):
        g = dart(i).sc(sx=1.4,sy=d.length/255,sz=1.35).mv(z=d.radius).rot('Y',a)
        d.darts.append(mesh('Farpa • %02d'%(i+1),g,d.feed))
    points = [V((sin(radians(a))*d.radius,0,cos(radians(a))*d.radius)) for a in d.angles]
    for y in (-12,13):
        path = [v+V((0,y,0)) for v in points+[points[0]]]
        tie.add(W.sweep(path,[8]*len(path),4,TWINE if y<0 else W.ROPE1))
    knot = min(points,key=lambda p:p.x)
    tie.add(W.ball(14,WOOD).mv(*knot))
    tie.add(rod(knot,knot+V((-14,16,-26)),7,TWINE,4))
    d.tie = mesh('Atadura • dois laços',tie,d.feed)


def ramp(u,a,b):
    x = max(0,min(1,(u-a)/(b-a)))
    return x*x*(3-2*x)


def span(ob,a,b,length):
    v = V(b)-V(a)
    ob.location = mm(a)
    ob.rotation_euler = V((0,1,0)).rotation_difference(v.normalized()).to_euler()
    ob.scale.y = v.length/length


def pose(d,t,mag=True,spin=0,shot=0,load=1,discard=0):
    # t descreve uma única curva reversível. A variante simples já começa
    # com a caixa fora do enquadramento e tem mais tempo para a abertura.
    u = max(0,(t-.25)/.75) if mag else t
    gone = ramp(t,.045,.26) if mag else 1
    d.box.location = mm((-295*gone,-880*gone**2,-850*gone**1.6))
    d.box.rotation_euler.x = -.25*gone
    d.gate.rotation_euler = Matrix.Rotation(1.14*ramp(t,0,.085) if mag else 1.14,
                                            3,V(AM.tilt_dir((1,0,0)))).to_euler()
    release = ramp(u,.04,.22)-ramp(u,.82,.98)
    d.latch.rotation_euler.x = -.66*release
    d.pull.rotation_euler.x = -1.05*release
    d.trigger.rotation_euler.x = -.24*sin(pi*shot)
    drop = ramp(u,.25,.62)
    glide = ramp(u,.26,.81)
    unfold = ramp(u,.59,.93)
    roll = ramp(u,.21,.98)
    axis = 13+(d.z-13)*drop
    d.slide.location.z = axis*.001
    d.link.scale.z = .1+drop*(13-d.z)/145
    d.link.location.z = .001*(10+drop*(13-d.z))
    span(d.strut,(0,262,-26),(0,535,axis-30),200)
    d.bolt.location.y = -.065*release
    d.spear.location.y = .094*unfold
    d.bolt.rotation_euler.y = -.48*release
    d.crank.rotation_euler.x = tau*(roll+spin)+radians(148)
    d.arm.rotation_euler.x = radians(166*ramp(u,.14,.45))
    d.wheel.rotation_euler.x = tau*(roll+spin)
    for j,line in enumerate(d.lines):
        h = 1 if j else 1-2*ramp(u,.18,.57)
        span(line,(-33-3*j,-42,-70+h*32),(-48-3*j,548,axis-33+h*31),500)
        line.children[0].location.y = .001*(250+(183 if j else -183)*sin(tau*(roll+spin)-1.25))
    d.rotor.rotation_euler.y = radians(360*spin)+radians(18*sin(pi*unfold))
    if d.k=='a':
        d.rotor.location = mm((0,207+471*glide,-52+(d.z+52)*drop))
        d.cuff.location.y = -.066*unfold
        d.tip.location.y = -.029+.052*unfold
    elif d.k=='b':
        d.rotor.location = mm((0,285+417*glide,-105+(d.z+105)*drop))
        for s,o in zip((-1,1),d.leaves):
            o.location.x = s*.090*(1-unfold)
            o.rotation_euler.z = -s*pi/2*(1-unfold)
    else:
        d.rotor.location = mm((0,174+530*glide,-66+(d.z+66)*drop))
        for j,o in enumerate(d.blades):
            sign = 1 if j%2 else -1
            o.rotation_euler.y = radians(sign*(90+(-45 if j<2 else 45)*ramp(u,.49,.87)))
            o.location.y = (.035 if j<2 else -.035)*(1-ramp(u,.78,.95)) + (.031 if j<2 else -.031)
    # A transformação termina descarregada. O feixe tem sua própria entrada.
    d.feed.location = mm((0,d.front+24+560*(1-load),-2050*(1-ramp(load,0,.60))))
    d.tie.location = mm((0,160*ramp(discard,0,.55),-400*ramp(discard,.53,1)))
    d.tie.rotation_euler.x = -1.4*ramp(discard,.53,1)
    for i,o in enumerate(d.darts):
        o.location.y = (2 if discard else 0) if i else .48*max(0,shot-.24)+.7*discard
    bpy.context.view_layer.update()
    handle = d.handle.matrix_world @ mm((-66,0,0))
    start = mm((-144 if d.k=='b' else -112,175,-65))
    if mag:
        start = mm((-151,409,-105))+V((-.144,-.124,-.16))*ramp(t,.045,.16)
        start = start.lerp(mm((-154,120,-98)),ramp(t,.16,.29))
    palm = start.lerp(mm((-96,-85,-86)),ramp(u,0,.13))
    palm = palm.lerp(handle,ramp(u,.13,.22))
    d.hands[0].location = palm-d.home
    work_view(d,28+7*sin(pi*t))
    bpy.context.view_layer.update()


def assemble(k):
    SC.timeline_markers.clear()
    SC.frame_set(1)
    d = SimpleNamespace(k=k,prefix=str(OUT/f'conceito_{k}_'))
    d.z,d.radius,d.front,d.length = dict(a=(-67,66,141,298),b=(-110,102,60,204),c=(-113,107,87,230))[k]
    d.angles = [360*(j+.5)/COUNT[k] for j in range(COUNT[k])]
    if k=='c':
        d.angles = [a+b for a in (45,135,225,315) for b in (-16,16)]
    original(d)
    fittings(d)
    d.rotor = pivot('Tambor • '+NAME[k],d.root)
    dict(a=telescope,b=book,c=fan)[k](d)
    bundle(d)
    d.ammo = set(d.feed.children_recursive)
    d.kit = set(SC.objects)-d.raw-d.ammo
    d.count = tri(d.kit),tri(d.ammo)
    print('MALHAS',k,d.count,sorted((o.name,tri([o])) for o in d.kit if o.type=='MESH'),flush=True)
    R.player(d)
    d.home = d.crank.matrix_world @ d.palm
    R.light()
    d.all = [o for o in SC.objects if o.type=='MESH' and o not in d.hands]
    d.side = camera('Perfil',(0,.26,-.066),(-2,.10,.16),1.61)
    d.hero = camera('Três quartos',(0,.302,-.043),(-1.95,1.91,.92),1.32)
    d.item = camera('Inventário',(0,.704+d.front*.001,-.085),(-1.6,2,1.24),.476 if k!='a' else .46)
    d.action = camera('Tiro',(0,.498,-.057),(-2,1.11,.76),1.65)
    d.close = camera('Feixe',(0,.892,-.155),(-1.8,1.47,.72),1.08)
    d.nose = camera('Detalhe • transformação',(0,.484,-.085),(-.98,2.2,.79),.934)
    d.work = d.fp.copy()
    d.work.name = 'Primeira pessoa • gesto'
    SC.collection.objects.link(d.work)
    d.track = [d.work,d.box,d.slide,d.gate,d.bolt,d.spear,d.latch,d.pull,d.trigger,d.link,d.strut,d.crank,
               d.arm,d.wheel,d.rotor,d.feed,d.tie,*d.lines,*(o.children[0] for o in d.lines),
               *d.darts,d.hands[0]]
    d.track += [d.cuff,d.tip] if k=='a' else d.leaves if k=='b' else d.blades
    return d


def render(d,cam,w,h,shadow=True,obs=None):
    if obs is None:
        obs = d.all+d.hands if cam in (d.fp,d.ads,d.work) else d.all
    return paper(R.render(cam,(w,h),obs),shadow)


def gallery(d):
    w = 960 if R.PROOF else 1800
    SC.cycles.samples = 3 if R.PROOF else 12
    pose(d,1)
    for tag,cam,aspect in [('heroi',d.hero,.56),('perfil',d.side,.43),('fp',d.fp,9/16),
                           ('gesto',d.work,9/16),('mira',d.ads,9/16),('feixe',d.item,.82)]:
        width = w if tag!='feixe' else w*2//3
        render(d,cam,width,round(width*aspect),cam not in (d.fp,d.ads,d.work),
               d.ammo if tag=='feixe' else None).save(d.prefix+tag+'.png')



def work_view(d,ang):
    # Mesma lente e mesmo olho de Idle. Inverte a pose do adereço na câmera
    # para preservar as coordenadas locais dos objetos e a vista de perfil.
    pivot_pt = V((0,-.21,0))
    d.work.matrix_world = (Matrix.Translation(pivot_pt) @ Matrix.Rotation(-radians(ang),4,'Y')
                        @ Matrix.Translation(-pivot_pt) @ Matrix.Translation((-.032,-.047,-.041)) @ d.fp.matrix_world @ Matrix.Rotation(.108,4,'X'))
    bpy.context.view_layer.update()



CLIPS = (
    ('transforma_com_carregador','COM CARREGADOR',True,False),
    ('volta','VOLTA COM CARREGADOR',True,True),
    ('transforma_sem','SEM CARREGADOR',False,False),
    ('volta_sem','VOLTA SEM CARREGADOR',False,True))
FPS = 20


def label_sheet(d,tag,title,rows,notes,times=None):
    n = len(notes)
    w,h = rows[0][0].size
    width = n*(w+9)+27
    height = len(rows)*(h+9)+185
    page = Image.new('RGB',(width,height),INK)
    dr = ImageDraw.Draw(page)
    dr.rectangle((18,16,81,79),RED)
    dr.text((49,46),d.k.upper(),font=font(42),fill=INK,anchor='mm')
    dr.text((102,47),NAME[d.k],font=font(40),fill=PAPER,anchor='lm')
    dr.text((width-25,48),title,font=font(28),fill=GRAY,anchor='rm')
    for j in range(n):
        x = 18+j*(w+9)
        for i,row in enumerate(rows):
            page.paste(row[j],(x,96+i*(h+9)))
        dr.text((x+9,height-49),times[j] if times else '%02d'%(j+1),
                font=font(27),fill=RED,anchor='lm')
        dr.text((x+(126 if times else 69),height-49),notes[j],font=font(30),fill=PAPER,anchor='lm')
    page.save(d.prefix+tag+'.png')


def movie(path,frames,ms=50):
    # Paleta comum para que o fundo e os metais não pisquem entre quadros.
    atlas = Image.new('RGB',(192*5,108*((len(frames)+4)//5)))
    for j,im in enumerate(frames):
        atlas.paste(im.resize((192,108)),(192*(j%5),108*(j//5)))
    pal = atlas.quantize(256)
    seq = [im.quantize(palette=pal,dither=Image.Dither.NONE) for im in frames]
    seq[0].save(path,save_all=True,append_images=seq[1:],duration=ms,loop=0,disposal=1,optimize=False)


def key(d,f,tag=''):
    if tag:
        SC.timeline_markers.new(tag,frame=f)
    for o in d.track:
        for channel in ('location','rotation_euler','scale'):
            o.keyframe_insert(data_path=channel,frame=f)
    SC.frame_set(f)


def transitions(d):
    f = 0
    ends = {}
    details = []
    for j in range(25):
        pose(d,j/24,False,load=0)
        details.append(render(d,d.nose,864,486,False))
    movie(d.prefix+'detalhe.gif',details,80)
    label_sheet(d,'detalhe','TRANSFORMAÇÃO    /    DETALHE',[[details[j] for j in (0,8,11,14,16,18,20,24)]],
                ['No fuste','Destrava','O cano baixa','Avança','O eixo desce','O aro gira',VERB[d.k],'Trava'])

    w,h = (512,288) if R.PROOF else (800,450)
    SC.cycles.samples = 2 if R.PROOF else 5
    for tag,title,mag,back in CLIPS:
        last = FPS if back else 24
        frames = [[],[]]
        # A pose de saída é também a primeira do clipe seguinte em cada par.
        for j in range(last+1):
            t = 1-j/last if back else j/last
            f += 1
            pose(d,t,mag,load=0)
            key(d,f,title if not j else '')
            for dest,cam in zip(frames,(d.work,d.side)):
                im = render(d,cam,w,h,False)
                if t==1:
                    arr = np.asarray(im)
                    assert np.array_equal(ends.setdefault(cam,arr),arr), (tag,cam.name)
                dest.append(im)
        assert all(not np.array_equal(np.asarray(seq[0]),np.asarray(seq[-1])) for seq in frames)
        words = ['Arpão','Solta a caixa','Caixa fora','Puxa a trava','Gira o carretel',
                 'O cano desce',VERB[d.k],'Trava no eixo']
        marks = [0,.128,.25,.395,.535,.685,.832,1]
        if not mag:
            words[1:3] = ['Puxa a trava','Abre o braço']
            words[3] = 'Estica a corda'
            marks = [0,.13,.27,.38,.49,.61,.77,1]
        if back:
            words = ['Destrava',dict(a='Encurta a luva',b='Abre a roda',c='Recolhe as pás')[d.k],
                     'Recua ao fuste','O cano sobe','Rebate o braço','Alivia a corda',
                     'Repõe a caixa' if mag else 'Fecha a trava','Arpão']
            marks = [1-v for v in marks[::-1]]
        idx = [round(q*last) for q in marks]
        times = [f'{j/FPS:.2f} s'.replace('.',',') for j in idx]
        rows = [[seq[j] for j in idx] for seq in frames]
        label_sheet(d,tag,title+'     /     1ª PESSOA  +  PERFIL',rows,words,times)
        for which,row,seq in zip(('fp','perfil'),rows,frames):
            label_sheet(d,tag+'_'+which,title+'     /     '+('1ª PESSOA' if which=='fp' else 'PERFIL'),[row],words,times)
            movie(d.prefix+tag+'_'+which+'.gif',seq)
        both = []
        for j,(fp,side) in enumerate(zip(*frames)):
            im = Image.new('RGB',(w,2*h-68),INK)
            im.paste(fp,(0,0))
            im.paste(side.crop((0,37,w,h-37)),(0,h+6))
            dr = ImageDraw.Draw(im)
            dr.text((18,22),d.k.upper()+'   /   '+NAME[d.k],font=font(20),fill=INK,anchor='lm')
            dr.text((w-18,22),title,font=font(16),fill=INK,anchor='rm')
            dr.rectangle((0,h,round(w*(j+1)/len(frames)),h+5),RED)
            both.append(im)
        movie(d.prefix+tag+'.gif',both)
        print('CLIPE',d.k,tag,f-last,f,flush=True)
    return f


def cycle(d,f):
    # A entrada do feixe é um plano separado, também com a volta da corda vazia.
    clips = (
        ('carga',d.close,15,['Sobe o feixe','Alinha a coroa','Entram juntos','Laços à vista']),
        ('pre_giro',d.work,21,None),
        ('tiro',d.action,11,['Puxa a manivela','O tambor gira','A farpa avança','Uma vaga']),
        ('vazio',d.close,15,['Última farpa','Sai do tubo','Escapam os laços','Cai a corda']))
    SC.cycles.samples = 3 if R.PROOF else 6
    for tag,cam,n,words in clips:
        seq,gestures = [],[]
        for j in range(n):
            u = j/(n-1)
            if tag=='carga':
                pose(d,1,load=.40+.60*u)
            elif tag=='pre_giro':
                pose(d,1,spin=u)
            elif tag=='tiro':
                pose(d,1,spin=min(1,u/.68)/COUNT[d.k],shot=u)
            else:
                pose(d,1,shot=min(1,2.4*u),discard=max(.001,(u-.29)/.71))
            f += 1
            key(d,f,tag.upper() if not j else '')
            seq.append(render(d,cam,960,540,False))
            if tag=='tiro':
                assert all(not ob.location.y for ob in d.darts[1:])
                gestures.append(render(d,d.work,960,540,False))
        if words:
            sample = [round(q*(n-1)) for q in (0,.34,.68,1)]
            rows = [[seq[j] for j in sample]]
            if gestures:
                rows.append([gestures[j] for j in sample])
            label_sheet(d,tag,{'carga':'ENTRADA DO FEIXE','tiro':'CICLO DE TIRO    /    CÂMERA LENTA',
                        'vazio':'DESCARTE'}[tag],rows,words)
        movie(d.prefix+tag+'.gif',seq[:-1] if not words else seq,50 if not words else 85)
    return f


def check(d):
    # Envoltória de rotação de cada vértice, incluindo nó, ataduras e pontas.
    pose(d,1)
    top = -1
    for ob in d.rotor.children_recursive:
        if ob.type=='MESH':
            for vertex in ob.data.vertices:
                q = ob.matrix_world@vertex.co-d.rotor.location
                top = max(top,d.rotor.location.z+(q.x*q.x+q.z*q.z)**.5)
    assert top<d.h, (d.k,top,d.h)
    y,x = np.ogrid[-40:40,-40:40]
    opening = (x+.5)**2+(y+.5)**2 <= 26**2
    SC.cycles.samples = 2
    for j in range(24):
        pose(d,1,spin=j/24)
        img = R.render(d.ads,(800,450),list(d.kit|d.ammo)+d.hands)
        assert not np.array(img.crop((360,185,440,265)))[:,:,3][opening].any(), (d.k,j)
    print('MIRA',d.k,round(top,5),d.h,flush=True)


def save(d,frames):
    SC.frame_start,SC.frame_end,SC.render.fps = 1,frames,FPS
    SC.frame_set(1)
    SC.camera = d.work
    for marker in SC.timeline_markers:
        marker.camera = {93:d.close,108:d.work,129:d.action,140:d.close}.get(marker.frame,d.work)
    SC.render.resolution_x,SC.render.resolution_y = 1600,900
    SC.render.filepath = '//'+d.k+'_quadro_'
    for o in SC.objects:
        o.hide_render = False
        if o.type=='EMPTY':
            o.empty_display_size = .012
    for img in bpy.data.images:
        if img.name=='palette.png' and not img.packed_file:
            img.pack()
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            space = area.spaces.active
            space.overlay.show_overlays = False
            space.shading.color_type = 'TEXTURE'
            space.region_3d.view_perspective = 'CAMERA'
            space.region_3d.view_camera_zoom = 12
    bpy.context.preferences.filepaths.save_version = 0
    bpy.context.preferences.filepaths.file_preview_type = 'NONE'
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.wm.save_as_mainfile(filepath=d.prefix[:-1]+'.blend',compress=True,copy=True)


def compare(counts):
    w = 880
    width = 3*w+64
    page = Image.new('RGB',(width,2160),INK)
    dr = ImageDraw.Draw(page)
    dr.text((28,63),'Arpão Baleeiro',font=font(67),fill=PAPER,anchor='lm')
    dr.text((width-32,65),'TRANSFORMAÇÃO    /    RODADA   03',font=font(31),fill=GRAY,anchor='rm')
    dr.line((20,126,width-20,126),fill='#566468',width=2)
    for j,k in enumerate(NAME):
        x = 16+(w+16)*j
        dr.rectangle((x,148,x+70,218),RED)
        dr.text((x+35,183),k.upper(),font=font(43),fill=INK,anchor='mm')
        dr.text((x+90,183),NAME[k],font=font(45),fill=PAPER,anchor='lm')
        dr.text((x+w-10,183),str(COUNT[k])+' arpões',font=font(28),fill=GRAY,anchor='rm')
        for tag,text,y,h in [('heroi','3/4',242,492),('perfil','PERFIL',742,378),
                             ('fp','1ª PESSOA   /   DETALHE',1128,462),
                             ('mira','MIRA',1598,412),('feixe','FEIXE',1598,412)]:
            dx = x+(444 if tag=='feixe' else 0)
            tw = w if y!=1598 else 436
            with Image.open(OUT/f'conceito_{k}_{tag}.png') as im:
                if tag=='fp':
                    im = im.crop((350,345,1620,1012))
                if tag=='mira':
                    im = im.crop((552,198,1248,856))
                if tag=='feixe':
                    im = im.crop((63,0,1137,984))
                page.paste(im.resize((tw,h),Image.Resampling.LANCZOS),(dx,y))
            dr.text((dx+16,y+16),text,font=font(20),fill='#545851')
        dr.text((x+16,2050),VERB[k],font=font(32),fill=RED,anchor='lm')
        a,b = counts[k]
        dr.text((x+16,2109),f'Peças novas   {a:,} tri'.replace(',','.'),font=font(28),fill=PAPER,anchor='lm')
        dr.text((x+w-14,2109),f'Feixe   {b} tri',font=font(28),fill=GRAY,anchor='rm')
    page.save(OUT/'comparacao.png')
    comparison_movie()


def comparison_movie():
    # As três ideias no mesmo relógio, primeiro de frente e depois em duas vistas.
    frames,delays = [],[]
    w = 528
    for tag,n,ms in [('detalhe',25,80),('transforma_com_carregador',25,50),('volta',21,50)]:
        sources = [Image.open(OUT/f'conceito_{k}_{tag}.gif') for k in NAME]
        starts = [0,0,0]
        t = 0
        for j in range(n):
            im = Image.new('RGB',(3*w+32,616),INK)
            dr = ImageDraw.Draw(im)
            for i,(k,source) in enumerate(zip(NAME,sources)):
                x = 8+(w+8)*i
                while starts[i]+source.info['duration']<=t and source.tell()+1<source.n_frames:
                    starts[i] += source.info['duration']
                    source.seek(source.tell()+1)
                detail = tag=='detalhe'
                if detail:
                    dr.text((x+14,46),k.upper()+'   /   '+NAME[k],font=font(28),fill=PAPER,anchor='lm')
                    dr.text((x+14,553),VERB[k],font=font(25),fill=RED,anchor='lm')
                tile = source.convert('RGB').resize((w,297 if detail else 549),Image.Resampling.LANCZOS)
                im.paste(tile,(x,138 if detail else 8))
            dr.text((18,590),'ABERTURA    /    CÂMERA LENTA' if detail else
                    'COM CARREGADOR    /    '+('VOLTA' if tag=='volta' else 'TRANSFORMAÇÃO'),
                    font=font(19),fill=GRAY,anchor='lm')
            frames.append(im)
            delays.append(520 if j==n-1 else ms)
            t += 80 if detail else 50
        for source in sources:
            source.close()
    movie(OUT/'comparacao.gif',frames,delays)


def main():
    silhouettes()
    if 'silhuetas' in R.ARGS:
        return
    counts = {}
    for k in KEYS:
        d = assemble(k)
        counts[k] = d.count
        assert d.count[0]<=2200 and d.count[1]<=450
        gallery(d)
        if 'fotos' in R.ARGS:
            continue
        check(d)
        f = transitions(d)
        f = cycle(d,f)
        save(d,f)


    if len(counts)==3:
        compare(counts)


if __name__=='__main__':
    main()

