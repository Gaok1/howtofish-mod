"""Arpão Baleeiro • oficina do cais. Estudo visual, exclusivamente para Blender.
blender -b --factory-startup --python-exit-code 1 -P blender/weapons/gatling_conceitos2.py
Após -- use a, b ou c para selecionar uma ideia, ou prova para conferir enquadramentos.
"""
import sys
from pathlib import Path
from math import radians, sin, cos, tau
from types import SimpleNamespace

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import bpy
import numpy as np
from mathutils import Vector as V, Matrix
from PIL import Image, ImageDraw, ImageFilter
import gatling_conceitos as R
from gatling_conceitos import W, AM, H, SC, mesh, pivot, rod, band, board, dot, mm, camera, font, tri

OUT = HERE.parents[1] / 'build/previews/gatling2'
OUT.mkdir(parents=True, exist_ok=True)
R.OUT = OUT
RUST, OX, BURNT = AM.RUST, AM.RUST_O, AM.RUST_D
IRON, STEEL, DARK, LIGHT = W.IRON, W.STEEL, W.DARK, W.LSTEEL
WOOD, TAR, RAG, TWINE = W.DRIFT3, W.DWALNUT, W.DRIFT1, W.ROPE2
G = W.Geo
NAMES = dict(a='Catraca do cais', b='Caldeira furada', c='Guincho de porão')
NUM = dict(a=8, b=10, c=12)
PITCH = dict(a=27, c=23)
INK, WHITE, COPPER, FADED = '#1c2224', '#fff5df', '#ff935b', '#c6c1b8'


def dart(i):
    # Ponta lascada em duas águas, com a mesma farpa recortada do Baleeiro.
    wood = [TAR, WOOD, BURNT, W.WALNUT][i%4]
    g = W.lathe([(-122,9,IRON if i%3 else OX),(-92,9,wood),(57,7)],3,cap=False)
    g.f.append((2,1,0))
    g.c.append(STEEL)
    outline = [(37,-12),(133,0),(45,11),(60,0)]
    head = G([V((0,y,z)) for y,z in outline]+[V((x,71,0)) for x in (-8,8)])
    for j,col in enumerate((RUST if i%3 else STEEL,LIGHT if i%2 else STEEL,OX,BURNT)):
        head.f.extend([(j,(j+1)%4,4),((j+1)%4,j,5)])
        head.c.extend([col,col])
    return g.add(head)


def bundle(d):
    k = d.k
    n = NUM[k]
    d.feed = pivot('Feixe • %d arpões' % n,d.rotor if k=='b' else d.root)
    d.darts = []
    for i in range(n):
        g = dart(i)
        if k=='b':
            g.mv(z=93).rot('Y',-72+360*i/n)
        else:
            g.mv(z=PITCH[k]*((n-1)/2-i))
        d.darts.append(mesh('Arpão curto %02d' % (i+1),g,d.feed))
    ropes = G()
    for y in (-69,24):
        if k=='b':
            loop = band(93,9,8,n,lambda i,j: TWINE if j!=3 else WOOD).rot('Y',18)
        else:
            h = PITCH[k]*n/2+1
            pts = [(0,0,h),(-10,0,h-6),(-10,0,6-h),(0,0,-h),(10,0,6-h),(10,0,h-6),(0,0,h)]
            loop = W.sweep(pts,[7]*7,3,[RAG,TWINE,WOOD,WOOD,TWINE,RAG])
        ropes.add(loop.mv(y=y))
    knot = (-99,24,0) if k=='b' else (-13,24,-34)
    ropes.add(W.ball(13,WOOD).mv(*knot))
    if k=='a':
        ropes.add(rod(knot,V(knot)+V((-11,22,-30)),7,TWINE,4,4))
    d.cord = mesh('Ataduras • corda usada',ropes,d.feed)
    if k=='b':
        d.feed.location.y = .039
    else:
        angle = radians(55 if k=='a' else 96)
        d.feed.rotation_euler.y = angle
        top = mm((-84,680,-288) if k=='a' else (-161,711,-86))
        d.feed.location = top-d.feed.rotation_euler.to_matrix()@mm((0,0,(n-1)*PITCH[k]/2))
    d.rest = d.feed.location.copy()


def saddle(d):
    # Mesmas duas posições que as cintas da caixa. Um só conjunto no modo gatling.
    g = G()
    for i,y in enumerate((364,536)):
        g.add(band(25,6,15,8,IRON if i else BURNT).mv(0,y,13))
        g.add(board((0,y,-32),(53,31,52),DARK))
        g.add(dot((-30,y,-21),10,STEEL,5,12))
    g.add(W.slab([(278,-30),(341,-14),(573,-35),(595,-68),(334,-91),(281,-65)],
                 71,6,TAR if d.k=='c' else IRON))
    g.add(board((-41,440,-51),(14,179,31),WOOD if d.k=='c' else RUST,-4))
    mesh('Berço • cintas no lugar da caixa',g,d.root)
    latch = W.slab([(-15,-10),(59,-12),(80,-3),(75,19),(54,19),(54,9),(-10,13)],18,0,OX)
    latch.add(dot((-14,0,0),11,LIGHT,5,13))
    d.lock = mesh('Trava • pé de cabra',latch,d.root,(-56,356,-18))


def handle(d,p,r,angle,back=False):
    # Pomo gasto com pano cru. O ponto da palma é local à manivela.
    g = W.slab([(-20,-13),(-21,14),(21,16),(r,5),(r+14,-6),(r+10,-24),(r-19,-20),(6,-9)],
               19,0,RUST if d.k!='c' else STEEL)
    g.add(dot((-14,0,0),14,LIGHT,5,14))
    g.add(W.lathe([(-112,15,DARK),(-104,21,TAR),(-88,19,RAG),(-32,16,WOOD),(-17,16,IRON),
                   (-6,11)],6).rot('Z',-90).mv(y=r,z=-9))
    if back:
        g.rot('Z',90)
    d.axis = int(back)
    d.angle = angle
    d.palm = mm((-r,-62,-9) if back else (-62,r,-9))
    d.crank = mesh('Manivela • cabo de estopa',g,d.root,p)
    d.crank.rotation_euler[d.axis] = radians(angle)


def gear(d):
    # Grande roda aberta, dentes desencontrados e um único raio com remendo claro.
    g = band(121,18,21,12,lambda j,i: (RUST if j in (2,3,8) else IRON,STEEL,DARK,BURNT)[i]).rot('Z',-90)
    for i in range(12):
        tooth = W.slab([(121,-19),(157,-13),(163,12),(134,18)],44,0,
                       [RUST,IRON,IRON,BURNT,IRON,STEEL][i%6])
        g.add(tooth.rot('X',i*30+15))
    for i in range(6):
        spoke = W.slab([(16,-17),(116,-10),(111,14),(22,23)],30,0,
                       RAG if i==0 else RUST if i%2 else IRON)
        g.add(spoke.rot('X',60*i))
        g.add(dot((-26,120,0),11,OX if i%2 else LIGHT,5,13).rot('X',60*i))
    g.add(dot((25,0,0),44,BURNT,8,116)).add(dot((-37,0,0),32,STEEL,6,17))
    g.add(dot((-52,0,0),17,DARK,5,18))
    g.add(board((-16,76,1),(12,15,46),OX,-13))
    d.rotor = mesh('Tambor • catraca dentada',g,d.root,(-83,669,-117))
    d.rot_axis = 0
    g = W.slab([(301,-55),(531,-52),(706,-83),(717,-142),(667,-171),
                (450,-111),(311,-158),(268,-121)],64,6,BURNT)
    g.add(board((-39,445,-113),(17,257,28),STEEL,2))
    g.add(board((0,554,-165),(40,302,27),DARK,-40))
    g.add(board((-47,665,-260),(109,28,35),RUST))
    g.add(board((-55,654,-287),(19,157,21),IRON))
    for y in (349,445):
        g.add(dot((-51,y,-110),10,DARK,6,11))
    # Tala ao longo do vão entre as duas rodas, presa com cabo alcatroado.
    g.add(W.slab([(288,-86),(404,-60),(507,-84),(547,-113),(487,-159),
                  (373,-134),(302,-156)],31,4,BURNT,x=-79))
    g.add(board((-103,430,-114),(19,146,56),IRON,9))
    for y,z,r in [(379,-123,11),(482,-98,9),(467,-124,7)]:
        g.add(dot((-116,y,z),r,STEEL,5,13))
    for y,a in [(422,20),(433,-21)]:
        g.add(board((-121,y,-109),(15,16,91),WOOD if a>0 else TWINE,a))
    for x in (-97,-56):
        g.add(rod((x,625,-235),(x,601,-281),11,RUST,5))
    g.add(board((-108,635,-279),(22,85,28),IRON))
    g.add(dot((-123,609,-281),10,LIGHT,5,9))
    mesh('Garfo • chapa torcida',g,d.root)
    pinion = dot((0,0,0),62,DARK,9,93)
    for i in range(8):
        pinion.add(board((-26,65,0),(41,22,18),STEEL if i!=3 else OX).rot('X',45*i))
    pinion.add(dot((-54,0,0),49,RUST,8,17))
    pinion.add(dot((-76,0,0),30,IRON,6,35))
    d.extra = mesh('Roda da manivela',pinion,d.root,(-72,286,-109))
    handle(d,(-177,286,-109),93,-149)


def boiler(d):
    # Lata amassada e chaminé quebrada. A coroa de sucata veste a parte estreita.
    g = W.lathe([(-219,56,IRON),(-193,94),(-117,109),(-84,100,IRON),(-77,84,DARK),
                 (77,76,BURNT),(85,71)],10,
                lambda i,j: [RUST,RUST,BURNT,IRON,BURNT,RUST,OX,BURNT,RUST,RUST][j])
    for y,r in ((-182,104),(-103,114)):
        g.add(W.lathe([(y-10,r,IRON),(y+10,r)],10))
    for i in range(10):
        g.add(board((0,-79,92),(18,38,21),LIGHT if i==1 else RUST if i%3 else STEEL).rot('Y',i*36))
    g.add(band(45,13,13,10,RUST).mv(y=87))
    g.add(W.lathe([(84,33,DARK),(89,33)],8))
    for i in (0,1,2,5,6,8,9):
        g.add(rod((0,-151,94),(0,-151,117),11,STEEL if i%3 else DARK,5).rot('Y',36*i))
    g.add(board((0,-133,105),(39,85,12),RAG,6).rot('Y',-72))
    d.rotor = mesh('Tambor • caldeira de rebites',g,d.root,(-36,745,-119))
    d.rot_axis = 1
    g = W.lathe([(275,50,DARK),(312,77,BURNT),(356,87,RUST),(486,92,IRON),(526,78)],9,cx=-24,cz=-119)
    g.add(W.slab([(299,-70),(401,-45),(506,-66),(508,-152),(437,-197),
                  (341,-177),(291,-122)],24,5,IRON,x=-94))
    g.add(board((-110,433,-114),(13,109,81),RUST,-11))
    g.add(board((-118,449,-123),(9,42,64),BURNT,18))
    for y,z,r in [(393,-90,10),(483,-105,9),(415,-147,7),(468,-151,6),(314,-94,9)]:
        g.add(dot((-122,y,z),r,LIGHT,5,13))
    g.add(W.sweep([(-98,488,-91),(-143,479,-63),(-162,456,10),(-177,456,51)],
                  [29,27,25,33],7,[DARK,BURNT,RUST]))
    g.add(W.lathe([(-13,38,IRON),(6,36,STEEL),(6,26,DARK),(-11,23)],7)
          .aim((-.36,0,1)).mv(-178,456,54))
    g.add(W.sweep([(-44,340,-147),(-57,367,-216),(-55,447,-230),(-40,481,-169)],
                  [15,16,16,12],5,[STEEL,BURNT,OX]))
    g.add(dot((-129,341,-121),42,DARK,8,69))
    g.add(dot((-166,341,-121),29,STEEL,6,15))
    g.add(rod((-179,456,55),(-181,456,60),25,W.INK,7))
    g.add(board((-137,337,-177),(25,68,24),WOOD,-18))
    for y in (326,346):
        g.add(board((-153,y,-178),(9,9,32),DARK,-18))
    mesh('Lata • respiro rachado',g,d.root)
    handle(d,(-184,341,-121),102,-210)


def winch(d):
    # Carretel largo de eixo vertical, pés de madeira lascada, corrente de lastro.
    g = W.lathe([(-87,103,DARK),(-71,138,BURNT),(-50,136,TAR),(47,105,IRON),
                 (56,136,RUST),(75,132,WOOD),(79,99)],10)
    for i in range(4):
        y = -42+23*i
        g.add(W.lathe([(y-8,112),(y+9,116)],10,WOOD if i in (0,2) else TWINE))
    for i in range(8):
        blade = board((0,0,130),(35,122,35),RUST if i%3 else IRON,7)
        blade.add(board((0,66,128),(40,14,51),RAG if i==1 else STEEL))
        g.add(blade.rot('Y',45*i))
    d.rotor = mesh('Tambor • cabeço e cabo de reboque',g.rot('X',90),d.root,(0,712,-114))
    d.rot_axis = 2
    g = W.slab([(252,-69),(281,-25),(548,-31),(743,-9),(759,15),(658,10),(604,-13),
                (534,-11),(335,-17),(258,-31)],55,0,WOOD)
    g.add(board((0,522,-175),(48,460,41),TAR,-10))
    g.add(board((0,460,-113),(62,247,44),WOOD,36))
    g.add(board((0,374,-115),(83,165,47),RUST,-62))
    g.add(board((-49,445,-124),(23,224,22),IRON,35))
    g.add(rod((0,711,-244),(0,711,24),31,DARK,7))
    g.add(rod((0,711,17),(0,711,31),42,STEEL,6))
    g.add(board((-116,599,-95),(272,34,19),IRON))
    g.add(board((-184,572,-108),(117,82,18),RUST))
    g.add(board((-225,578,-98),(22,87,37),DARK,7))
    for y,z in [(350,-85),(441,-111),(506,-82)]:
        g.add(dot((-61,y,z),13,STEEL,5,27))
    for y in (302,330):
        g.add(board((0,y,-86),(130,18,118),TWINE,-13))
    g.add(board((-68,336,-112),(178,84,67),IRON))
    g.add(W.lathe([(253,58,BURNT),(316,60)],8).mv(-121,0,-110))
    for a in (-32,26):
        g.add(board((-181,335,-109),(15,16,82),TWINE if a<0 else WOOD,a))
    for y in (593,758):
        g.add(board((-181,y,-99),(83,27,19),BURNT,4).rot('Y',6,(-181,y,-99)))
        g.add(dot((-225,y,-98),9,STEEL,5,16))
    g.add(board((-213,672,-98),(17,169,19),IRON))
    g.add(board((-172,572,-94),(139,26,24),IRON))
    mesh('Viga • talas e estopa',g,d.root)
    links = G()
    for i in range(4):
        links.add(band(21,7,7,6,STEEL if i%2 else BURNT)
                  .sc(sz=1.39).rot('Z',58 if i%2 else 115).mv(z=-48*i))
    links.add(W.slab([(-14,-163),(-24,-192),(-3,-222),(31,-210),(38,-176),(18,-198),
                      (1,-201),(-4,-186),(8,-164)],24,0,IRON))
    d.extra = mesh('Corrente • gancho torto',links,d.root,(-22,492,-162))
    handle(d,(-121,237,-110),83,-31,True)


BUILD = dict(a=gear,b=boiler,c=winch)


def assemble(k):
    SC.timeline_markers.clear()
    SC.frame_set(1)
    objs,height = R.base()
    d = SimpleNamespace(k=k,h=height,root=pivot('Kit • '+NAMES[k]),extra=None)
    d.prefix = str(OUT/f'conceito_{k}_')
    d.box = pivot('Caixa • ripas, gaiola e reservas')
    d.upgrade = pivot('Melhoria • versão com carregador')
    d.normal = pivot('Versão comum')
    d.long = pivot('Arpão longo • recolhido no modo gatling')
    d.base = []
    d.box.parent = d.upgrade
    for o in objs:
        group = o.get('htf_group','')
        if group in ('mag_cano','mag_ferrolho','mag_pull'):
            o.parent = d.upgrade
        elif group.startswith('mag_'):
            o.parent = d.box
            if group=='mag_gate':
                d.gate = o
                o.data.transform(Matrix.Translation(-V(AM.HINGE_T)))
                o.location = AM.HINGE_T
        elif o.get('htf_bone')=='Bolt':
            o.parent = d.long
        else:
            d.base.append(o)
    prof = [p for p in AM.BARREL_PROF if p[0]>=AM.CUT]
    closed = W.lathe(prof,10,cz=AM.ZB)
    closed.v = [v*1000 for v in closed.v]
    d.base.append(mesh('Cano • comum',closed,d.normal))
    saddle(d)
    BUILD[k](d)
    bundle(d)
    d.ammo = set(d.feed.children_recursive)
    d.kit = set(d.root.children_recursive)-d.ammo
    d.all = d.base+list(d.ammo | d.kit)
    d.count = tri(d.kit),tri(d.ammo)
    print('MALHAS',k,d.count,sorted((o.name,tri([o])) for o in d.kit),flush=True)
    R.player(d)
    R.light()
    SC.cycles.samples = 4 if R.PROOF else 16
    return d


def paper(im,shadow=False):
    w,h = im.size
    grad = Image.linear_gradient('L').resize((1,h)).resize(im.size)
    bg = Image.composite(Image.new('RGB',im.size,'#b3b9ba'),Image.new('RGB',im.size,'#f1eee6'),grad)
    if shadow:
        mask = Image.new('L',im.size)
        mask.paste(im.getchannel('A'),(0,int(.035*h)))
        bg.paste('#293036',(0,0,w,h),mask.filter(ImageFilter.GaussianBlur(h*.026)).point(lambda x:x*.34))
    bg.paste(im,(0,0),im)
    return bg


def stills(d):
    k = d.k
    d.side = camera('Câmera • perfil',(0,.20,-.184 if k!='b' else -.094),
                    (-2,{'a':.42,'b':.75,'c':.63}[k],.48 if k!='c' else 1.09),1.54)
    mid = d.feed.matrix_world.translation.copy()
    angle = {'a':(-2,1.1,.3),'b':(-1.6,2.35,1.42),'c':(-.9,1.5,2)}[k]
    d.item = camera('Câmera • inventário',mid,angle,.43 if k!='c' else .49)
    w = 1000 if R.PROOF else 1800
    for tag,cam,sz,obs in [('perfil',d.side,(w,w//2),d.all),('feixe',d.item,(w*2//3,w*5//9),d.ammo),
                           ('fp',d.fp,(w,w*9//16),d.all+d.hands),('mira',d.ads,(w,w*9//16),d.all+d.hands)]:
        im = R.render(cam,sz,obs)
        paper(im,tag in ('perfil','feixe')).save(d.prefix+tag+'.png')


def main():
    counts = {}
    for k in [a for a in R.ARGS if a in BUILD] or list(BUILD):
        d = assemble(k)
        stills(d)
        counts[k] = d.count
        if not R.PROOF:
            assert d.count[0]<=1500 and d.count[1]<=400
            storyboard(d)
    if len(counts)==3 and not R.PROOF:
        compare(counts)

def crate():
    g = G()
    for j in range(6):
        g.add(board((0,126*j-315,-52),(494,122,28),WOOD if j%2 else TAR))
    for x in (-237,237):
        for z in (-23,26):
            g.add(board((x,0,z),(25,764,44),W.WALNUT if z<0 else WOOD))
        for y in (-309,293):
            g.add(board((x*1.06,y,-4),(18,55,139),IRON))
            g.add(dot((x*1.11,y,26),11,RUST,5))
    for y in (-373,373):
        g.add(board((0,y,0),(468,22,102),TAR))
    return mesh('Caixote • sucata de bordo',g,None,(-63,505,-601))


FIRE = {
    'a':['Pomo em repouso','Gira a catraca','A faixa sobe','Sai pela base'],
    'b':['Coroa cheia','Gira a caldeira','Abre uma lacuna','Nove na coroa'],
    'c':['Faixa na lateral','Gira o guincho','A faixa corre','Balança o gancho']}
LOAD = dict(a='Faixa por baixo', b='Coroa pela frente', c='Faixa pela esquerda')
DROP = dict(a='Baixa a faixa', b='Solta a coroa', c='Puxa a faixa')
FLY = dict(a=(-.098,0,-.159),b=(0,.271,0),c=(-.236,.035,-.014))


def key(objects,f):
    for ob in objects:
        for channel in ('location','rotation_euler','scale'):
            ob.keyframe_insert(data_path=channel,frame=f)


def visible(o,yes):
    o.scale = (int(yes),)*3


def mount(d,step,upgraded):
    visible(d.upgrade,upgraded and step<=1)
    visible(d.normal,not upgraded or step>=2)
    visible(d.long,step<=1)
    d.box.location = (-.135,.012,-.225) if step==1 else (0,0,0)
    d.gate.rotation_euler = Matrix.Rotation(radians(63 if step==1 else 0),3,
                                           V(AM.tilt_dir((1,0,0)))).to_euler()
    visible(d.root,step>=2)
    visible(d.prop,step==2)
    d.root.location = (-.065,0,-.235) if step==2 else (0,0,0)
    d.lock.rotation_euler.x = radians(-106 if step<5 else 0)
    visible(d.feed,step>=4)
    d.feed.location = d.rest+(V(FLY[d.k]) if step==4 else V())
    d.rotor.rotation_euler = (0,0,0)
    d.crank.rotation_euler[d.axis] = radians(d.angle)


def turn(d,u,shot=True):
    # Leitura do gesto por poses, sem simulação mecânica. Pré-giro não consome o item.
    k = d.k
    d.crank.rotation_euler[d.axis] = radians(d.angle+u*(-138 if k=='a' else 138))
    roll = dict(a=74,b=36,c=-78)[k] if shot else (-138 if k=='c' else 138)
    d.rotor.rotation_euler[d.rot_axis] = radians(roll*u)
    if k=='a':
        d.extra.rotation_euler.x = radians(-138*u)
    elif k=='c':
        d.extra.rotation_euler.x = radians(16*sin((4.2 if shot else radians(138))*u))
    delta = V()
    if shot and k!='b':
        delta = mm((0,0,PITCH[k]*min(1,u*1.25)))
    d.feed.location = d.rest + d.feed.rotation_euler.to_matrix()@delta
    d.darts[0].location = -delta
    if shot:
        d.darts[0].location.y += max(0,u-.28)*.54
    bpy.context.view_layer.update()
    d.hands[0].location = (d.crank.matrix_world @ d.palm)-d.home


def gif(path,frames,ms):
    frames[0].save(path,save_all=True,append_images=frames[1:],duration=ms,loop=0,disposal=2)


def strip(d,tag,frames,words,back=None):
    w,h = frames[0].size
    count = len(frames)
    width = (w+8)*count+24
    height = h+(253 if back else 184)
    page = Image.new('RGB',(width,height),INK)
    dr = ImageDraw.Draw(page)
    dr.rectangle((16,19,79,81),COPPER)
    dr.text((47,49),d.k.upper(),font=font(44),fill=INK,anchor='mm')
    dr.text((102,50),NAMES[d.k],font=font(46),fill=WHITE,anchor='lm')
    label = {'montagem_com_carregador':'COM CARREGADOR','montagem_sem':'SEM CARREGADOR',
             'tiro':'CICLO DE TIRO     /     CÂMERA LENTA'}[tag]
    if back:
        label += '       /       MONTAGEM  →        ←  DESMONTAGEM'
    dr.text((width-25,50),label,font=font(29),fill=FADED,anchor='rm')
    for i,(img,title) in enumerate(zip(frames,words)):
        x = 16+(w+8)*i
        page.paste(img,(x,99))
        dr.text((x+13,h+141),f'{i+1:02}',font=font(31),fill=COPPER,anchor='lm')
        dr.text((x+72,h+141),title,font=font(34),fill=WHITE,anchor='lm')
        if back:
            dr.line((x+12,h+177,x+w-12,h+177),fill='#586063',width=2)
            dr.text((x+12,h+211),'←',font=font(36),fill=COPPER,anchor='lm')
            dr.text((x+72,h+211),back[i],font=font(30),fill=FADED,anchor='lm')
    page.save(d.prefix+tag+'.png')
    if back:
        seq = frames+frames[-2:0:-1]
        gif(d.prefix+tag+'.gif',seq,[1000 if i in (0,count-1) else 545 for i in range(len(seq))])


def shot_lines(d,im):
    from bpy_extras.object_utils import world_to_camera_view
    o = d.darts[0]
    c = sum((v.co for v in o.data.vertices[:3]),V())/3
    def point(at):
        p = world_to_camera_view(SC,d.close,o.matrix_world@at)
        return V((p.x*im.width,(1-p.y)*im.height))
    a = point(c)
    e = (point(c+V((0,.1,0)))-a).normalized()
    dr = ImageDraw.Draw(im)
    for offset,length in [(-14,46),(0,78),(14,32)]:
        start = a-e*13+V((e.y,-e.x))*offset
        dr.line((tuple(start),tuple(start-e*length)),fill=WHITE,width=6)
        dr.line((tuple(start),tuple(start-e*length)),fill='#b04a21',width=3)


def storyboard(d):
    k = d.k
    SC.cycles.samples = 8
    d.prop = crate()
    d.prop.data.materials.append(H.palette_material())
    d.home = d.crank.matrix_world @ d.palm
    d.close = camera('Câmera • ciclo',(-.086,.69,-.166 if k!='b' else -.083),
                     {'a':(-2,.31,.55),'b':(-2,1.05,.76),'c':(-2,.61,2.45)}[k],{'a':1.15,'b':1.32,'c':1.26}[k])
    first = camera('Câmera • caixa',(-.06,.419,-.122),(-2,-.54,.89),1.025)
    source = camera('Câmera • caixote',(-.04,.437,-.285),(-2,.61,.78),1.27)
    fitting = camera('Câmera • montagem',(-.078,.55,-.227 if k=='a' else -.13),
                     (-2,.72,2.35 if k=='c' else .64),1.31 if k=='b' else 1.22)
    SC.frame_start,SC.frame_end,SC.render.fps = 1,23,8
    track = [d.crank,d.rotor,d.darts[0],d.feed,d.hands[0]]
    if d.extra:
        track.append(d.extra)
    track += [d.box,d.normal,d.upgrade,d.long,d.gate,d.root,d.prop,d.lock]
    f = 0
    finals = []
    for upgraded in (True,False):
        shots = []
        words = ['Solta o trinco','Retira a caixa','Do caixote','Ocupa o vão',LOAD[k],'Fecha a trava']
        back = ['Trava a caixa','Repõe a caixa','Guarda o kit','Baixa o kit',DROP[k],'Abre a trava']
        steps = list(range(6))
        if not upgraded:
            words[:2],back[:2],steps[:2] = ['Arpão comum'],['Arpão comum'],[0]
        for j,step in enumerate(steps):
            f += 1
            mount(d,step,upgraded)
            key(track,f)
            SC.timeline_markers.new(('Com • ' if upgraded else 'Sem • ')+words[j],frame=f)
            SC.frame_set(f)
            cam = [first,first,source,fitting,fitting,fitting][step]
            obs = [o for o in SC.objects if o.type=='MESH' and o not in d.hands]
            im = paper(R.render(cam,(620,492),obs),True)
            shots.append(im)
        finals.append(np.array(shots[-1]))
        strip(d,'montagem_com_carregador' if upgraded else 'montagem_sem',shots,words,back)
    assert np.array_equal(*finals), 'Divergência entre montagens'
    print('MONTAGEM',k,'quadros finais idênticos',flush=True)
    frames = []
    for j,u in enumerate((0,.27,.68,1)):
        f += 1
        turn(d,u)
        key(track,f)
        SC.timeline_markers.new(FIRE[k][j],frame=f)
        SC.frame_set(f)
        im = paper(R.render(d.close,(820,603),d.all))
        if j>=2:
            shot_lines(d,im)
        frames.append(im)
    strip(d,'tiro',frames,FIRE[k])
    gif(d.prefix+'tiro.gif',frames,[370,175,155,435])
    spin = []
    for i in range(8):
        f += 1
        turn(d,i*360/138/8,False)
        key(track,f)
        SC.timeline_markers.new('Pré-giro %d' % (i+1),frame=f)
        SC.frame_set(f)
        spin.append(paper(R.render(d.fp,(960,540),d.all+d.hands)))
    gif(d.prefix+'fp.gif',spin,105)
    SC.frame_set(12)
    check(d)
    discard(d,track)
    save(d)


def discard(d,track):
    # O último arpão deixa duas voltas de corda. Elas afrouxam e caem juntas.
    # Um corte de storyboard separa o pré-giro da última unidade do feixe.
    k = d.k
    track = track + d.darts[1:]+[d.cord]
    SC.frame_end = 30
    SC.frame_set(23)
    key(track,23)
    cam = camera('Câmera • descarte',(-.09,.714,-.245 if k=='a' else -.171),
                 {'a':(-2,.74,.92),'b':(-2,1.34,.85),'c':(-2,.45,2.03)}[k],1.16)
    frames = []
    for i in range(7):
        f = 24+i
        turn(d,min(i/2,1))
        for o in d.darts[1:]:
            visible(o,False)
        visible(d.darts[0],i<3)
        d.feed.location = d.rest.copy()
        d.darts[0].location = (0,[0,.113,.328,0,0,0,0][i],0)
        u = max(0,i-2)/4
        if k=='b':
            drift = V((-.056*u,.26*min(1,u*2),-.39*max(0,2*u-1)**2))
            d.cord.location = d.rotor.rotation_euler.to_matrix().inverted()@drift
            d.cord.scale.z = 1-.72*max(0,2*u-1)
        else:
            drift = V((-.09*u if k=='a' else -.18*u,0,-.31*u**2))
            d.cord.location = d.feed.rotation_euler.to_matrix().inverted()@drift
            d.cord.scale.z = 1-.52*u
        d.cord.rotation_euler.x = radians(-38*u)
        key(track,f)
        SC.timeline_markers.new('Último arpão' if i==0 else 'Descarte %d' % i,frame=f)
        SC.frame_set(f)
        frames.append(paper(R.render(cam,(720,572),d.all)))
    gif(d.prefix+'vazio.gif',frames,[650,130,130,150,150,150,600])
    SC.frame_set(12)


def check(d):
    # Controle do miolo do anel na imagem, incluindo as mãos. Confere também
    # o envelope de uma volta inteira de cada tambor, inclusive entre poses.
    box = (360,185,440,265)
    def center(obs):
        return np.array(R.render(d.ads,(800,450),obs).crop(box),dtype=int)
    # A abertura projetada da alça da frente tem raio de 24 px nesta resolução.
    # Verifica inclusive os cantos livres ao redor da conta, até o aro.
    y,x = np.ogrid[-40:40,-40:40]
    opening = (x+.5)**2+(y+.5)**2 <= 27**2
    for f in range(12,24):
        SC.frame_set(f)
        # Teste isolado evita confundir o antialiasing da própria alça com obstrução.
        extra = center(list(d.kit|d.ammo)+d.hands)
        assert not extra[:,:,3][opening].any(), f
    SC.frame_set(12)
    zmax = -1
    moving = [d.rotor]
    if d.k=='b':
        moving.extend(d.ammo)
    for o in moving:
        for v in o.data.vertices:
            p = o.matrix_world @ v.co
            r = p-d.rotor.location
            if d.rot_axis==2:
                zmax = max(zmax,p.z)
            else:
                r[d.rot_axis] = 0
                zmax = max(zmax,d.rotor.location.z+r.length)
    print('MIRA',d.k,'12 poses, topo do giro',round(zmax,4),'linha',round(d.h,4),flush=True)
    assert zmax<d.h


def save(d):
    for col in list(bpy.data.collections):
        if not col.objects:
            bpy.data.collections.remove(col)
    def group(name,obs,hide=False):
        c = bpy.data.collections.new(name)
        SC.collection.children.link(c)
        c.hide_render = c.hide_viewport = hide
        for ob in obs:
            c.objects.link(ob)
            SC.collection.objects.unlink(ob)
            ob.hide_render = False
    group('01   Arpão • comum e melhoria',d.base+[d.long,*d.long.children,d.normal,d.upgrade,
           *d.upgrade.children_recursive]+[o for o in SC.objects if o.name.startswith('M_')])
    group('02   '+NAMES[d.k],[d.root,*d.kit])
    group('03   Feixe montado',d.ammo)
    inventory = pivot('Feixe de inventário')
    copies = []
    for ob in d.ammo:
        item = ob.copy()
        item.parent = inventory
        item.animation_data_clear()
        copies.append(item)
        SC.collection.objects.link(item)
    group('04   Inventário • isolado',[inventory,*copies],True)
    group('05   Mãos • ciclo e pré-giro',d.hands,True)
    group('06   Caixote',[d.prop])
    group('07   Câmeras e luzes',[o for o in SC.objects if o.type in ('CAMERA','LIGHT')])
    SC.camera = d.side
    SC.render.resolution_x,SC.render.resolution_y = 1800,900
    SC.render.filepath = '//'+d.k+'_quadro_'
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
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
    w,gap = 840,16
    width = 3*w+4*gap
    page = Image.new('RGB',(width,1664),INK)
    dr = ImageDraw.Draw(page)
    dr.text((29,65),'Arpão Baleeiro',font=font(67),fill=WHITE,anchor='lm')
    dr.text((width-30,68),'GATLING    /    OFICINA DO CAIS      +      RODADA 02',font=font(31),fill=FADED,anchor='rm')
    dr.line((23,126,width-23,126),fill='#596061',width=2)
    for j,k in enumerate(BUILD):
        x = gap+j*(w+gap)
        a,b = counts[k]
        dr.rectangle((x+4,152,x+71,219),fill=COPPER)
        dr.text((x+38,185),k.upper(),font=font(45),fill=INK,anchor='mm')
        dr.text((x+94,184),NAMES[k],font=font(46),fill=WHITE,anchor='lm')
        dr.text((x+w-12,185),str(NUM[k])+' arpões',font=font(30),fill=FADED,anchor='rm')
        for name,tag,y,h in [('PERFIL','perfil',246,420),('1ª PESSOA   /   DETALHE','fp',674,444),
                             ('MIRA','mira',1126,444),('FEIXE','feixe',1126,444)]:
            dx = x+(424 if tag=='feixe' else 0)
            tw = w if y!=1126 else 416
            with Image.open(OUT/f'conceito_{k}_{tag}.png') as im:
                if tag=='fp':
                    im = im.crop((364,354,1609,1012))
                if tag=='mira':
                    im = im.crop((592,213,1208,871))
                if tag=='feixe':
                    tile = Image.new('RGB',(tw,h))
                    strip = im.crop((0,0,1,im.height))
                    tile.paste(strip.resize((tw,49),box=(0,0,1,2)),(0,0))
                    tile.paste(im.resize((tw,346),Image.Resampling.LANCZOS),(0,49))
                    tile.paste(strip.resize((tw,49),box=(0,998,1,1000)),(0,395))
                    im = tile
                page.paste(im.resize((tw,h),Image.Resampling.LANCZOS),(dx,y))
            dr.text((dx+18,y+26),name,font=font(20),fill='#565953',anchor='lm')
        dr.text((x+15,1613),f'Kit   {a:,} tri'.replace(',','.'),fill=WHITE,font=font(30),anchor='lm')
        dr.text((x+w-15,1613),f'Feixe   {b} tri',fill=FADED,font=font(30),anchor='rm')
    page.save(OUT/'comparacao.png')


if __name__=='__main__':
    main()
