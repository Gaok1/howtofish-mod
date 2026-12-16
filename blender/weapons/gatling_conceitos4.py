"""Leque de porão, estudo de animação e três adereços do jogo.
blender -b --factory-startup --python-exit-code 1 -P blender/weapons/gatling_conceitos4.py
Após --, 'itens' só para exportar os itens, 'prova' para fotos de teste.
Geometria em mm como na rodada 3. Câmeras, poses e modelos exportados em metros.
"""
import sys
from pathlib import Path
from math import sin, cos, pi, tau, radians
from types import SimpleNamespace

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import bpy
import numpy as np
from mathutils import Vector as V, Matrix
from PIL import Image, ImageDraw
import gatling_conceitos3 as C
from gatling_conceitos3 import (H, W, SC, R, G, mm, mesh, pivot, camera, tri, board,
    rod, dot, paper, RUST, OX, BURNT, STEEL, LIGHT, IRON, DARK, TWINE, font, ramp)

ROOT = HERE.parents[1]
OUT = R.OUT = ROOT/'build/previews/gatling4'
OUT.mkdir(parents=True, exist_ok=True)
PITCH = .056
N = 60
RAILS = (-63, 21)


def farpa(simple=False):
    # Aresta de aço batido e duas farpas assimétricas.
    g = W.lathe([(-102,14,OX),(-84,14,IRON),(-68,11,W.WOOD_L),(58,10)],3,ph=pi/2)
    if simple:
        g = W.lathe([(-102,14,OX),(-75,12,W.WOOD_L),(58,10)],3,ph=pi/2)
    rim = [(-22,29),(-12,67),(0,102),(17,43),(5,54),(-5,54)]
    head = G([V((x,y,0)) for x,y in rim]+[V((0,62,z)) for z in (-12,12)])
    for j,col in enumerate((RUST,STEEL,LIGHT,IRON,BURNT,OX)):
        k = (j+1)%6
        head.f.extend([(j,k,6),(k,j,7)])
        head.c.extend((col,col))
    return g.add(head)


def elo():
    g = farpa()
    for y in RAILS:
        g.add(W.lathe([(-28,8,DARK),(0,19,STEEL),(28,8)],3,ph=pi/3)
              .rot('Z',-90).mv(y=y))
    return g


def ponta():
    # A origem marca o vão do gancho. A travessa fica atrás, junto às correntes.
    g = W.lathe([(-81,20,IRON),(-53,20,RUST),(11,20,STEEL),(39,20)],3,ph=.51).mv(x=-39)
    hook = [(-38,-21,0),(15,-18,0),(25,4,0),(12,26,0),(-3,25,0),(-12,12,0)]
    g.add(W.sweep(hook,[7,15,13,12,10,0],5,[RUST,OX,STEEL,LIGHT,LIGHT],ph=pi/2))
    return g


def shell():
    # Uma peça contínua. Os cantos recortados e a chapa estão na própria parede.
    rows = []
    for a,b,z in [(244,150,0),(257,163,13),(257,163,45),(248,154,49),
                  (248,154,123),(248,154,200),
                  (256,162,205),(256,162,239),(218,124,239),(218,124,28)]:
        quarter = [(a,0),(a,b-21),(a-21,b),(a-64,b)]
        rows.append([(x,y,z) for x,y in quarter+ [(-x,y) for x,y in quarter[:0:-1]]+
                     [(-x,-y) for x,y in quarter]+[(x,-y) for x,y in quarter[:0:-1]]])
    # O lado oposto ao gancho tem um recorte que mostra as dobras.
    for i,row in enumerate(rows):
        if i<5 or i==9:
            continue
        for j in (0,1,13):
            x,y,z = row[j]
            row[j] = (x,y*(.62 if i==8 else .8),z-73)
    def lacquer(k,j):
        if k in (0,2,5,7):
            return STEEL if j%3 else RUST
        if k in (1,6):
            return (IRON, BURNT, RUST, DARK, IRON, RUST, IRON)[j%7]
        if k in (3,4):
            return (W.WALNUT if k==3 else W.WOOD) if j%7 in (0,3,6) else (RUST if j%3 else IRON)
        return W.DWALNUT if k in (4,5) else DARK
    g = W.loft(rows,lacquer)
    def stud(prof):
        nail = W.lathe(prof,5,cap=False)
        return nail
    for s in (-1,1):
        for x in (-207,207):
            for z in (77,175):
                g.add(stud([(154,14,STEEL),(167,0)]).mv(x=x,z=z).sc(sy=s))
        # Tala diagonal de reparo com pregos grandes
        brace = board((0,167.5,0),(322,27,47),IRON)
        back = next(i for i,f in enumerate(brace.f) if all(brace.v[v].y==154 for v in f))
        brace.f.pop(back)
        brace.c.pop(back)
        g.add(brace.rot('Y',-17*s).mv(z=123).sc(sy=s))
        for x in (-129,124):
            g.add(stud([(181,14,RUST),(195,0)])
                  .mv(x=x,z=123+s*x*.306).sc(sy=s))
    return g


def stock():
    # Só a parte aparente das voltas de baixo. A largura de uma dobra é sete elos.
    g = G()
    for j in range(7):
        g.add(farpa(True).mv(x=(j-3)*56,z=242))
    for y in RAILS:
        curve = [(181,176),(-181,176),(-199,194),
                 (-181,212),(181,212),(199,228),(181,242),(-178,242),(-221,275),(-267,270),(-294,231),(-294,164)]
        g.add(W.sweep([(x,y,z) for x,z in curve],[12]*(len(curve)-1)+[0],3,
                      [DARK,IRON,STEEL,IRON,BURNT,RUST,IRON,OX,STEEL,IRON,STEEL,IRON,STEEL,IRON]))
    for x,z,ang in [(-221,275,18),(-274,268,-44),(-294,211,-90)]:
        g.add(farpa(True).rot('Y',ang).mv(x=x,z=z))
    for x,z in [(165,176),(165,212),(109,212),(53,212),(-3,212)]:
        g.add(W.lathe([(-97,14,OX),(-76,12,W.WOOD),(52,10,STEEL),(102,0)],3,ph=pi/2).mv(x=x,z=z))
    return g.add(ponta().rot('Y',90).mv(x=-294,z=120))


def props():
    H.clear_scene()
    items = {}
    for tag,name,g,limit in [('elo','fx_esteira_elo',elo(),60),
                             ('ponta','fx_esteira_ponta',ponta(),80),
                             ('caixote','item_caixote_arpoes',shell().add(stock()),900)]:
        o = mesh(name,g,None)
        bpy.context.view_layer.update()
        assert tri([o])<=limit
        data = H.export_model(str(ROOT/'assets/models'/(name+'.htfm')),[o])
        print(data['bounds'],flush=True)
        part, = data['parts']
        assert part['material']=='default' and part['collider']=='none'
        assert len(part['t'])//3==tri([o])
        items[tag] = o
    R.light()
    SC.cycles.samples = 4 if R.PROOF else 16
    for tag,target,eye,width in [
            ('elo',(0,0,0),(-2,.7,4),.265),
            ('ponta',(-.011,-.021,0),(-1.2,.65,3),.19),
            ('dobras',(-.021,0,.136),(2.8,1.45,1.1),.82),
            ('caixote',(-.021,0,.136),(-3,1.78,1.9),.786)]:
        cam = camera(tag,target,eye,width)
        w = 720 if R.PROOF else 1440
        paper(R.render(cam,(w,w*3//4),[items.get(tag,items['caixote'])]),True).save(OUT/(tag+'.png'))


# Coordenadas de animação em Gun. A boca acompanha a viagem, sem herdar o giro.
OPEN = V((0,.704,-.113))
MOUTH = V((-.154,.501,-.071))
STAR = V((-.188,.407,-.128))


def mouth(d):
    d.inlet = pivot('Boca',d.root,MOUTH*1000)
    frame = board((48,94,-34),(117,25,107),IRON)
    frame.add(board((36,0,31),(70,205,18),BURNT))
    frame.add(board((31,-6,-34),(86,187,16),DARK))
    frame.add(board((0,-2,36),(12,216,16),STEEL))
    frame.add(board((22,-96,-6),(48,19,87),RUST))
    frame.add(board((58,101,-61),(39,62,23),W.WALNUT))
    frame.add(board((-5,0,57),(48,24,10),IRON))
    frame.add(rod((0,0,-34),(0,0,69),7,LIGHT,6))
    mesh('Boca • guias e pino',frame,d.inlet)
    teeth = G()
    for j in range(6):
        teeth.add(board((0,0,42),(24,30,32),LIGHT if j==0 else OX).rot('Y',j*60))
    teeth.add(W.lathe([(-19,36,RUST),(19,36)],9))
    teeth.add(W.lathe([(-29,19,IRON),(-18,19)],6))
    teeth.add(W.lathe([(-36,10,LIGHT),(-27,10)],5))
    d.star = mesh('Estrela',teeth,d.inlet,(STAR-MOUTH)*1000)
    d.socket = pivot('Engate',d.inlet)


def assemble():
    H.clear_scene()
    SC.timeline_markers.clear()
    d = SimpleNamespace(k='c',z=-113,front=87)
    C.original(d)
    C.fittings(d)
    d.rotor = pivot('Tambor • Leque de porão',d.root)
    C.fan(d)
    mouth(d)
    d.kit = set(SC.objects)-d.raw
    print('KIT',tri(d.kit),flush=True)
    assert tri(d.kit)<=2200
    # C.pose também calcula a antiga coroa. Desprezamos esses canais.
    d.feed,d.tie,d.darts = SimpleNamespace(),SimpleNamespace(rotation_euler=V()),[]
    R.player(d)
    d.home = d.crank.matrix_world @ d.palm
    d.work = d.fp.copy()
    SC.collection.objects.link(d.work)
    d.gun = [o for o in d.root.children_recursive if o.type=='MESH' and o not in d.box.children_recursive]
    d.links = [mesh('Elo 01',elo(),None)]
    for i in range(1,N):
        o = d.links[0].copy()
        o.name = 'Elo %02d'%(i+1)
        SC.collection.objects.link(o)
        d.links.append(o)
    d.hook = mesh('Presilha',ponta(),None)
    d.fly = mesh('Farpa • saída',farpa(),None)
    d.crate = mesh('Caixote',shell(),None)

    d.hero = camera('Três quartos',(-.175,.21,-.174),(-2.4,1.75,1.08),1.64)
    d.eye = camera('Primeira pessoa',(-.312,.35,.041),(-.16,-.98,.31),fov=43)
    d.detail = camera('Entrada',(-.155,.574,-.066),(-1.18,-1.84,1.4),.905)
    return d


def pose(d,t=1,mag=True,step=0):
    C.pose(d,t,mag,spin=step/8,shot=step%1,load=0)
    d.star.rotation_euler.y = tau*step/6
    d.inlet.location = MOUTH+d.rotor.location-OPEN
    u = max(0,(t-.25)/.75) if mag else t
    d.inlet.location.x -= .046*(1-ramp(u,.70,.96))
    d.inlet.location.y += .204*(1-ramp(u,.25,.81))
    # As duplas não são equidistantes. A farpa sai da pá que acabou de passar.
    i = int(step)%8
    a = radians([ -61,-119,-151,-209,-241,-299,-331,-389 ][i]+45*(i+min(.1,step%1)))
    d.fly.location = V((.107*sin(a),.77+(step%1)*1.46,-.113+.107*cos(a)))
    bpy.context.view_layer.update()


def sample(points):
    """Parametriza a curva por distância para manter o passo nas curvas."""
    p = np.array(points)
    dist = np.r_[0,np.linalg.norm(np.diff(p,axis=0),axis=1).cumsum()]
    def at(s):
        return V(tuple(np.interp(s,dist,col) for col in p.T))
    return at,dist[-1]


def place(obj,p,x,y):
    x = x.normalized()
    z = x.cross(y).normalized()
    obj.location = p
    obj.rotation_euler = Matrix((x,z.cross(x),z)).transposed().to_euler()


def belt(d,points,phase=0,count=N,hook=True,floor=None):
    at,length = sample(points)
    visible = []
    if hook:
        place(d.hook,at(0),at(0)-at(.02),V((0,1,0)))
        visible.append(d.hook)
    for j,o in enumerate(d.links[:count]):
        s = (.068 if hook else .018)+(j-phase)*PITCH
        if s>length:
            break
        if s<=0:
            continue
        x = at(s-.027)-at(s+.027)
        y = V((0,1,0))
        if floor is not None:
            # Em uma dobra de 180° a largura permanece paralela aos vizinhos.
            across = floor.cross(x).normalized()
            if floor.z>.9 and s>1.3 and x.y<0 and abs(x.x)>abs(x.y):
                across = y
            y = y.lerp(across,ramp(s,.26,1.22))
        place(o,at(s),x,y)
        visible.append(o)
    return visible


def hanging(d,step=0,hook=False):
    pts = [] if hook else [MOUTH+V((.079,0,0))]
    for u in np.linspace(0,1,140):
        pts.append(MOUTH+V((-.47*(1-(1-u)**3)+.075*u*sin(9*u-step*pi/4),
                          -.87*u*u,-1.04*u**1.65+.025*u*sin(16*u-step*pi/2))))
    return belt(d,pts,phase=step%1,hook=hook)


def shot(d,j):
    pose(d,step=j)
    return d.gun+d.hands+hanging(d,j)+[d.fly]


def picture(cam,objects,w=960,aspect=9/16,shadow=False):
    return paper(R.render(cam,(w,round(w*aspect)),objects),shadow)


def stills(d):
    SC.cycles.samples = 3 if R.PROOF else 14
    w = 960 if R.PROOF else 1920
    objs = shot(d,0)
    for name,cam,group in [('fp',d.eye,objs),('mira',d.ads,objs),('idle',d.fp,objs),
                           ('entrada',d.detail,None),('heroi',d.hero,None)]:
        if group is None:
            group = d.gun+hanging(d,hook=name=='entrada')
        picture(cam,group,w,shadow=cam in (d.detail,d.hero)).save(OUT/(name+'.png'))


def stage(d):
    # A pose da rodada anterior é calculada no espaço local. Este pai leva
    # toda a pose, inclusive as mãos, ao mesmo tablado que o caixote.
    d.stage = pivot('Pose no cais')
    for o in [d.root,*d.hands,d.hook,*d.links,d.fly]:
        o.parent = d.stage
    deck = G()
    for j in range(-16,24):
        y = j*321
        deck.add(board((-2270,y,-42),(7460,315,84),'#bfbab3'))
        for i in (-1,1):
            x = (-2260 if i<0 else 625) + 245*(j%3)
            deck.add(board((x,y,0),(5,314,2),W.DRIFT3))
            for k in (-1,1):
                deck.add(rod((x+35*k,y+82*k,0),(x+35*k,y+82*k,3),11,W.DRIFT3,6))
    deck.add(board((1450,0,-42),(98,16000,140),W.DRIFT3))
    deck.add(board((5800,0,-317),(10500,20000,46),'#4985a3'))
    for j in range(-5,8):
        x,y = 1500,j*1740+360
        deck.add(rod((x,y,-440),(x,y,214),106,W.WALNUT,8))
        deck.add(rod((x,y,154),(x,y,222),110,IRON,8))
        for z in (67,98):
            deck.add(rod((x,y,z),(x,y,z+29),121,TWINE,8))
    rng = np.random.default_rng(471)
    for x,y,length in rng.uniform((1610,-4500,90),(5600,5600,610),(220,3)):
        deck.add(board((x,y,-293),(25,length,4),'#7db1c1'))
    deck.mv(x=620)
    d.deck = mesh('Cais',deck,None)
    d.walk = camera('A esteira no cais',(0,0,.75),(-4,1.47,2.41),4.81)
    d.down = camera('À deriva',(-.68,-.58,.10),(-1.86,2.12,4.55),3.52)
    d.look = camera('Engate',(-.38,.51,-.24),(.02,-1.05,.53),fov=45)
    d.look.parent = d.stage
    sailor(d)


def sailor(d):
    # Boneco articulado de referência em casaco de oleado, gorro e botas.
    d.body = pivot('Marinheiro')
    cloth,coat,skin,boot = '#23445a','#ce7225','#bd8053','#332721'
    def vertical(profile,n=9):
        return W.lathe(profile,n).rot('X',90)
    body = vertical([(-156,205,cloth),(-58,199,coat),(168,225,coat),(245,146,cloth),
                     (286,140)],10).sc(sy=.72)
    body.add(vertical([(-112,208,W.DWALNUT),(-57,206)],10).sc(sy=.72))
    body.add(board((0,152,-84),(77,15,44),W.BRONZE))
    body.add(vertical([(255,76,skin),(317,116,skin),(474,131,skin),(546,73)]).mv(y=32))
    body.add(vertical([(304,91,boot),(361,121)]).mv(y=52))
    body.add(vertical([(438,146,cloth),(489,150,IRON),(559,123,cloth),(585,64)]).mv(y=24))
    body.add(board((0,159,399),(54,38,43),skin))
    body.add(board((0,170,476),(214,73,24),cloth,8))
    mesh('Oleado',body,d.body)
    d.limbs = []
    for side in (-1,1):
        leg = mesh('Calça',vertical([(-475,78,cloth),(-45,102)]),d.body,(side*104,0,-79))
        shin = mesh('Bota',vertical([(-418,72,boot),(-175,81,boot),(-150,88,W.WALNUT),
                    (-112,86,cloth),(21,75)]),leg,(0,0,-455))
        foot = mesh('Sola',board((0,49,-18),(151,264,91),boot),shin,(0,0,-403))
        upper = mesh('Manga',vertical([(0,83,coat),(100,94,coat),(340,71)]).rot('X',-90),d.body)
        lower = mesh('Punho',W.lathe([(0,72,coat),(185,74,cloth),(236,69,boot),(311,52)]),d.body)
        d.limbs.append((leg,shin,foot,upper,lower))
    d.actor = [o for o in d.body.children_recursive if o.type=='MESH']


def reset(d):
    d.stage.matrix_world = Matrix.Identity(4)
    d.crate.rotation_euler.z = 0
    bpy.context.view_layer.update()
    pose(d)


def stride(d,dist):
    a = tau*dist/1.28
    hip = 1.000-.061*cos(a)**2
    d.body.location = (0,dist,hip)
    d.stage.location = (-.115,.395+dist,hip+.206)
    d.stage.rotation_euler.x = -.095+.032*sin(a*2)
    bpy.context.view_layer.update()
    for side,(leg,shin,foot,upper,lower) in zip((-1,1),d.limbs):
        # Duas barras e uma sola horizontal. A perna de apoio corre para trás.
        phase = a if side<0 else a+pi
        reach = .297*cos(phase)
        drop = hip-.079-.064-.115*max(0,-sin(phase))**2
        alpha = np.arccos(np.clip((drop*drop+reach*reach-.455**2-.403**2)/(2*.455*.403),-1,1))
        angle = np.arctan2(reach,drop)+np.arctan2(.403*sin(alpha),.455+.403*cos(alpha))
        leg.rotation_euler.x,shin.rotation_euler.x,foot.rotation_euler.x = angle,-alpha,alpha-angle
        palm = d.handle.matrix_world @ V((-.066,0,0)) if side<0 else d.stage.matrix_world @ V((0,-.19,-.076))
        palm -= d.body.location
        elbow = V((side*.29,.11,-.078))
        C.span(upper,(side*187,0,198),elbow*1000,340)
        C.span(lower,elbow*1000,palm*1000,311)


def bezier(a,b,c,e,n=40):
    return [a*(1-u)**3+3*u*(1-u)**2*b+3*u*u*(1-u)*c+e*u**3 for u in map(float,np.linspace(0,1,n))]


def folded(d):
    # A prévia move os 60 elos reais, inclusive nas fiadas que o item simplifica.
    pts = [V((-.294,0,.218)),V((-.264,0,.275)),V((-.219,0,.277))]
    for j in range(9):
        z = .244-.026*j
        s = (-1)**j
        pts.extend([V((s*x,0,z)) for x in (-.174,.174)])
        pts.append(V((s*.195,0,z-.013)))
    return [d.crate.location+p for p in pts]


def engage(d,t):
    reset(d)
    d.stage.location.z = 1.09
    d.stage.rotation_euler.x = -.40
    d.crate.location = (-.63,.655,0)
    bpy.context.view_layer.update()
    inv = d.stage.matrix_world.inverted()
    end = inv @ (d.crate.location+V((-.294,0,.244)))
    start = inv @ (d.crate.location+V((-.294,0,.120)))
    p = start.lerp(MOUTH,t)+V((-.20,-.075,.19))*sin(pi*t)
    a = p+V((-.25*t,0,.05*(1-t)))
    b = end+V((-.055*t,0,.195*t-.04))
    path = bezier(p,a,b,end)+[inv @ v for v in folded(d)[1:]]
    obs = belt(d,path)
    # A travessa acompanha o salto. No último quadro assume a base do Engate.
    d.hook.rotation_euler = (0,(1-t)*pi/2,0)
    if t==1:
        assert (d.hook.location-MOUTH).length<1e-5
    return d.gun+d.hands+obs+[d.deck,d.crate]


def third(d,dist,spent=0):
    reset(d)
    if spent:
        pose(d,step=spent)
    stride(d,dist)
    d.crate.location = (-.39,-.40,0)
    inv = d.stage.matrix_world.inverted()
    start = d.stage.matrix_world @ MOUTH
    lip = folded(d)[0]
    # A curva se assenta no convés. A ponta livre conserva a ondulação de
    # passos anteriores quando a última dobra deixa o caixote.
    u = ramp(dist,.26,1.00)
    foot = V((-.76,dist-.27,.021))
    crest = lip+V((-.066,.053,.113))
    drop = (crest+V((-.074,.11,.05))).lerp(foot,u)
    pts = bezier(start,start+V((-.48,0,0)),drop+V((-.05,.47,.08+.52*(1-u))),drop,65)
    for j,p in enumerate(pts):
        p.x += .069*sin(6*dist-j*.045)*sin(pi*j/64)**2
    if u==1:
        for s in np.arange(.02,dist-.74,.022):
            pts.append(V((foot.x+.15*sin(s*5.4-dist*1.8)*min(1,s*3)+.045*sin(s*9-dist*5)*min(1,s*4),
                          foot.y-s,.021+.015*(1+sin(s*10-6*dist)))))
    pts.extend(bezier(pts[-1],pts[-1]+V((-.06,-.23,0))*u,crest,lip))
    pts.extend(folded(d)[1:])
    # No cais, o +Y do elo acompanha a curva no plano horizontal.
    obs = belt(d,[inv @ p for p in pts],phase=spent%1,count=N-int(spent),
               floor=inv.to_3x3() @ V((0,0,1)))
    assert len(obs)==1+N-int(spent)
    if spent:
        obs.append(d.fly)
    d.walk.location.y = 1.47+dist-.34-.33*ramp(dist,0,1.38)
    return d.actor+d.gun+obs+[d.crate,d.deck]


def fallen(d):
    reset(d)
    d.stage.location = (0,0,.067)
    d.stage.rotation_euler = (Matrix.Rotation(.093,3,'X') @ Matrix.Rotation(pi/2,3,'Y')).to_euler()
    bpy.context.view_layer.update()
    inv = d.stage.matrix_world.inverted()
    m = d.stage.matrix_world @ MOUTH
    pts = bezier(m,m+V((0,0,.22)),V((-.75,.61,.042)),V((-.88,.17,.021)))
    for u in np.linspace(0,1,180):
        pts.append(V((-.88-.18*sin(9*u)-.56*u,.17-2.42*u,.021+.004*sin(17*u))))
    obs = belt(d,[inv @ p for p in pts],floor=inv.to_3x3() @ V((0,0,1)))
    return d.gun+obs+[d.deck]


def test_sight(d):
    reset(d)
    # O disco central é o mesmo teste de transparência da rodada 3.
    y,x = np.ogrid[-40:40,-40:40]
    opening = (x+.5)**2+(y+.5)**2 <= 26**2
    SC.cycles.samples = 2
    for j in range(24):
        step = j/3
        pose(d,step=step)
        img = R.render(d.ads,(800,450),list(d.kit)+d.hands+hanging(d,step)+[d.fly])
        assert not np.array(img.crop((360,185,440,265)))[:,:,3][opening].any(), j
    top = max(-.113+np.hypot(q.x,q.z) for ob in d.rotor.children_recursive
              for v in ob.data.vertices for q in [ob.matrix_world@v.co-OPEN])
    assert top<d.h
    print(f'MIRA 24/24 • topo {top:.5f} m • linha {d.h:.5f} m',flush=True)


def action(d):
    w = 640 if R.PROOF else 1024
    SC.cycles.samples = 2 if R.PROOF else 6
    reset(d)
    frames = [picture(d.eye,shot(d,j/4),w) for j in range(96)]
    C.movie(OUT/'fp_tiro.gif',frames,[30,30,30,40,30,30,30,30]*12)
    frames = [picture(d.detail,shot(d,j/6),w) for j in range(36)]
    C.movie(OUT/'detalhe.gif',frames,60)


def dock(d):
    for lamp in bpy.data.lights:
        if lamp.type=='SUN':
            lamp.angle = .022
            if lamp.name.startswith('Recorte'):
                lamp.use_shadow = False
    SC.cycles.samples = 4 if R.PROOF else 16
    w = 960 if R.PROOF else 1920
    picture(d.down,fallen(d),w).save(OUT/'caido.png')
    picture(d.walk,third(d,2.00),w).save(OUT/'rabo.png')
    w = 640 if R.PROOF else 960
    SC.cycles.samples = 2 if R.PROOF else 5
    frames = []
    for j in range(27):
        im = picture(d.look,engage(d,ramp(j,4,25)),w)
        pen = ImageDraw.Draw(im)
        if j<10:
            x,y = int(w*.39),int(w*.206)
            size = int(w*.022)
            pen.rounded_rectangle((x-size,y-size,x+size,y+size),radius=5,
                                  fill=C.INK if j<4 else C.RED)
            pen.text((x,y),'R',font=font(size+4),fill=C.PAPER if j<4 else C.INK,anchor='mm')
            pen.text((x+size*1.4,y),'Engatar',font=font(size),fill=C.INK,anchor='lm')
        frames.append(im)
    C.movie(OUT/'engatar.gif',frames,[410]+[40]*25+[800])
    frames = []
    for j in range(81):
        spent = max(0,j-52)/2.5
        im = picture(d.walk,third(d,j*.052,spent),w)
        frames.append(im)
    C.movie(OUT/'rabo.gif',frames,[350]+[50]*79+[530])


def wind(d,t):
    """Estudo de volta com uma sobra curta. O rolo divide o eixo X de Mag."""
    pose(d,t,False)
    lift = ramp(1-t,0,.32)
    # A presilha vem primeiro. A boca se recolhe com as pás.
    turn = ramp(1-t,.32,1)*tau*1.52
    center = V((-.275,-.042,-.070))
    pts = []
    for a in np.linspace(-turn,0,128):
        radius = .088+.034*(a+turn)/tau
        pts.append(center+V((0,-radius*cos(a),-radius*sin(a))))
    tip = pts[-1]
    pts.extend(tip+V((0,0,-s)) for s in np.linspace(.01,1.20,120))
    at,_ = sample(pts)
    left = V((1,0,0))
    across = V((0,1,0)).lerp(left,lift)
    def point(s):
        p = MOUTH+V((-.38*(1-np.exp(-s*3)),-.20*s,-.80*s**1.38))
        return p.lerp(at(s),lift)
    result = [d.hook]+d.links[:18]
    for i,o in enumerate(result):
        s = 0 if not i else .068+(i-1)*PITCH
        place(o,point(s),point(max(0,s-.01))-point(s+.01),across)
    return result


def transitions(d):
    # Guarda as curvas originais em objetos como na entrega 3. Os cortes do
    # cais ficam no gerador, para poder recalcular as curvas por distância.
    reset(d)
    d.side = camera('Volta ao carretel',(-.11,.16,-.17),(-2.9,1.14,1.21),1.62)
    d.track = [d.work,d.box,d.slide,d.gate,d.bolt,d.spear,d.latch,d.pull,d.trigger,d.link,
               d.strut,d.crank,d.arm,d.wheel,d.rotor,*d.lines,*(o.children[0] for o in d.lines),
               d.hands[0],*d.blades,d.inlet,d.star,d.fly,d.hook,*d.links]
    for o in [d.deck,d.crate,*d.actor]:
        o.hide_render = o.hide_viewport = True
    SC.cycles.samples = 3 if R.PROOF else 6
    f = 0
    frames = []
    def capture(label,cam,visible):
        nonlocal f
        f += 1
        if label:
            SC.timeline_markers.new(label,frame=f).camera = cam
        for o in d.track:
            for channel in ('location','rotation_euler','scale'):
                o.keyframe_insert(data_path=channel,frame=f)
        for o in [d.fly,d.hook,*d.links,*d.hands,*d.box.children_recursive]:
            o.hide_render = o.hide_viewport = o not in visible
            for channel in ('hide_viewport','hide_render'):
                o.keyframe_insert(data_path=channel,frame=f)
        SC.frame_set(f)
    for tag,label,mag,back in C.CLIPS:
        n = 20 if back else 24
        for j in range(n+1):
            pose(d,1-j/n if back else j/n,mag)
            capture(label if not j else '',d.work,d.hands+(list(d.box.children_recursive) if mag else []))
    for j in range(61):
        pose(d,step=j*.4)
        capture('ESTEIRA' if j==0 else '',d.eye,d.hands+hanging(d,j*.4)+[d.fly])
    for back in [True,False]:
        for j in range(21 if back else 25):
            links = wind(d,1-j/20 if back else j/24)
            capture(('RECOLHER' if back else 'ABRIR') if not j else '',d.side,links)
            frames.append(picture(d.side,d.gun+links,640 if R.PROOF else 960,shadow=True))
    C.movie(OUT/'carretel.gif',frames,[500]+[60]*19+[550]+[50]*25)
    SC.frame_start,SC.frame_end,SC.render.fps = 1,f,20
    SC.frame_set(93)
    for im in bpy.data.images:
        if im.name=='palette.png' and not im.packed_file:
            im.pack()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.context.preferences.filepaths.file_preview_type = 'NONE'
    SC.render.resolution_x,SC.render.resolution_y = 1600,900
    SC.render.filepath = '//leque_'
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            space = area.spaces.active
            space.overlay.show_overlays = False
            space.shading.color_type = 'TEXTURE'
            space.region_3d.view_perspective = 'CAMERA'
            space.region_3d.view_camera_zoom = 12
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'conceito_c.blend'),compress=True,copy=True)


def main():
    if 'itens' in R.ARGS:
        return props()
    d = assemble()
    stage(d)
    R.light()
    test_sight(d)
    stills(d)
    action(d)
    dock(d)
    transitions(d)
    props()
    comparison()


def comparison():
    ink,cream,red,gray = C.INK,C.PAPER,C.RED,C.GRAY
    page = Image.new('RGB',(2184,2552),ink)
    dr = ImageDraw.Draw(page)
    def label(x,y,text,size,color=cream,anchor='lm'):
        dr.text((x,y),text,font=font(size),fill=color,anchor=anchor)
    def tile(name,x,y,w,h,frame=None):
        path = OUT/(name+('.png' if frame is None else '.gif'))
        with Image.open(path) as im:
            if frame is not None:
                im.seek(frame if frame>=0 else im.n_frames+frame)
            im = im.convert('RGB')
            scale = min(im.width/w,im.height/h)
            a,b = (im.width-w*scale)/2,(im.height-h*scale)/2
            im = im.crop((round(a),round(b),round(im.width-a),round(im.height-b)))
            page.paste(im.resize((w,h),Image.Resampling.LANCZOS),(x,y))
    dr.rectangle((32,32,123,123),red)
    label(78,78,'C',59,ink,'mm')
    label(150,76,'Leque de porão',68)
    label(2150,50,'ARPÃO BALEEIRO     /     RODADA  04',28,red,'rm')
    label(2150,102,'Esteira de 60 arpões',37,cream,'rm')
    for i,(name,caption) in enumerate([('heroi','Quatro pás duplas'),('entrada','Presilha e estrela')]):
        x = 32+i*1068
        tile(name,x,156,1052,592)
        label(x,785,'0'+str(i+1),28,red)
        label(x+66,785,caption,32)
    for j,(name,frame,title) in enumerate([('engatar',0,'R   /   Engatar'),('engatar',-6,'A presilha salta'),
                                          ('fp_tiro',4,'Um elo por disparo')]):
        x = 32+j*712
        tile(name,x,834,696,392,frame)
        label(x,1261,title,29,gray)
    for i,(name,title) in enumerate([('rabo','O caixote fica no cais'),('caido','A esteira fica com o arpão')]):
        x = 32+i*1068
        tile(name,x,1308,1052,592)
        label(x,1937,'0'+str(i+3),28,red)
        label(x+66,1937,title,32)
    for j,(name,title,note) in enumerate([('caixote','Caixote','892 tri'),('elo','Elo','60 tri'),
                                          ('ponta','Presilha','68 tri'),('mira','Mira','24 poses')]):
        x = 32+j*534
        tile(name,x,1988,518,388)
        label(x,2417,title,30)
        label(x+517,2417,note,25,gray,'rm')
    dr.line((32,2463,2152,2463),fill='#536065',width=2)
    label(32,2506,'Passo de 56 mm    /    Arpão de 204 mm',29,red)
    label(2152,2506,'2.080 tri no kit',29,gray,'rm')
    page.save(OUT/'comparacao.png')


if __name__=='__main__':
    main()
