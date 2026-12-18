"""blender -b --factory-startup --python-exit-code 1 -P blender/aviao/fase2.py"""
import os
import sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(__file__))
from kit import *
import variantes2 as D

# Eixo da pista ao norte. Fora da boca da rampa, que aponta para leste.
PISTA = (70, 51, 0)


class Pieces(Geo):
    """Conserva as peças individuais antes da união por material da variante D."""
    def __init__(self):
        super().__init__()
        self.items = []

    def add(self, part):
        self.items.append(part)
        return super().add(part)


def limits(g):
    return [(min(a), max(a)) for a in zip(*g.v)]


def mask(m):
    # Escudo de proa com discos faciais inclinados e rémiges nas faces.
    g = m.part('casco')
    glow = m.part('gelo', 'glow')
    g.add(lathe([(3.48,.26,TAN),(3.93,.49,FUR),(4.13,.41,DOWN),(4.22,.16)],8,sz=.83,cz=1.035))
    for s,_ in sides:
        g.add(sweep([(s*.26,3.45,.68),(s*.525,3.79,1.02),(s*.61,3.87,1.39),
                     (s*.76,3.71,1.61)], [.155,.145,.097,0],6,[TAN,BONE,FUR]))
        for j in range(3):
            g.add(sweep([(s*(.37+j*.071),3.94,1.18),(s*(.44+j*.099),3.88-.087*j,.967),
                         (s*(.38+j*.14),3.71-.22*j,.59+j*.098)],
                        [.088,.131,0],4,[FUR,DOWN if j%2 else SNOW]))
        pos = (s*.302,4.028,1.112)
        def face(geo):
            return geo.rot('X',10).rot('Z',-s*19).mv(*pos)
        g.add(face(lathe([(-.26,.196,BONE),(-.05,.34,SNOW),(.073,.311,DOWN),
                          (.125,.248,NAVY),(.143,.214,BR),(.162,.178)],10,sz=.96)))
        glow.add(face(lathe([(.158,.16,SKY),(.182,.148,ICE),(.194,.117)],10)))
        g.add(face(rod((0,.187,0),(0,.203,0),.079,INK,n=8)))
        glow.add(face(oval((-.032,.205,.043),(.026,.012,.026),FUR)))
        g.add(face(sweep([(-s*.266,.168,.035),(s*.105,.162,.217),(s*.442,.021,.361)],
                         [.045,.088,0],5,[NAVY,IRON])))
        g.add(face(sweep([(-s*.245,.154,.117),(s*.131,.114,.292),(s*.45,-.065,.432)],
                         [.044,.095,0],5,[SNOW,FUR])))
    g.add(sweep([(0,4.129,1.204),(0,4.303,1.063),(0,4.337,.855),(0,4.302,.739)],
                [.08,.14,.063,0],5,[GOLD,BR,HIDE]))


def feather(a,b,w):
    """Pena de voo, larga na raiz, duas divisas e ponta afilada."""
    dx,dy,dz = Vector(b)-Vector(a)
    width = Vector((-dy,dx,0)).normalized()*w
    rows = []
    for t,r in [(0,.59),(.29,1),(.37,1),(.63,.92),(.73,.83),(.909,.52),(1,0)]:
        rows.append([Vector(a)+Vector((dx,dy,dz))*(t-.075*r*abs(u))+
                     width*u*r+Vector((0,0,r*h)) for u,h in [(1,0),(0,.06),(-1,0)]])
    return loft(rows,lambda i,j: (NAVY if i==3 else STEEL) if i in (1,3) else
                (SNOW if j==0 else FUR if j==1 else DOWN))


def wing_tips(m):
    g = m.part('asa')
    for s,lr in sides:
        # Uma cantoneira contínua no bordo externo, com oito dedos em leque.
        g.add(rod((s*5.69,-.318,2.967),(s*5.64,1.223,3.009),.081,BONE))
        for j,(x,y) in enumerate([(6.94,1.39),(7.27,.99),(7.43,.447),(7.405,-.16),
                                  (7.29,-.77),(7.09,-1.35),(6.79,-1.84),(6.68,-2.14)]):
            g.add(feather((s*(5.60+.016*j),1.158-.161*j,3.016-.003*j),
                          (s*x,y,3.21+.26*(x-5.78)-.027*j),.241))
        # Plano inclinado contínuo até as pontas, com sobreposição na asa.
        outline = [(5.68,1.35),(5.68,-.818),(6.63,-2.14),(6.91,-1.85),
                   (7.12,-1.35),(7.33,-.77),(7.45,-.15),(7.45,.5),(7.28,1.02),(6.96,1.404)]
        panel = m.part('col_ponta_'+lr,'default','mesh')
        panel.add(loft([[(s*x,y,3.042+.275*(x-5.68)+.052*y+h) for x,y in outline]
                        for h in (-.137,0)], GOLD))
        for low,high in [(-1.407,-.111),(1.624,1.382)]:
            # Costelas de baleia amarradas ao costado
            g.add(sweep([(s*1.73,low,1.019),(s*1.97,low,1.458),
                         (s*2.269,.66*low+.34*high,1.881),(s*2.381,high,2.431),
                         (s*2.248,high,2.851)],[.102,.079,.064,.081,.117],6,[TAN,BONE,FUR,BONE]))
            g.add(rod((s*1.78,low,1.111),(s*1.863,low,1.263),.111,HIDE))
            g.add(rod((s*1.81,low,1.163),(s*1.836,low,1.213),.118,BR))
        x = s*5.211
        for y in (-.149,.788):
            g.add(sweep([(x,y,.377),(x+s*.289,y,1.289),(x+s*.32,y,1.877),
                         (x,y,2.839)],[.082,.057,.055,.088],6,[TAN,BONE,FUR]))
            g.add(rod((x+s*.041,y,.501),(x+s*.082,y,.641),.093,TEAL))


def tail_fan(m):
    # A segunda fileira acompanha o profundor sem alcançar o leme.
    for s,lr in sides:
        for j in range(6):
            m.part('cauda').add(D.plume(s*(.25+.27*j),-2.96-.082*j,1.834,
                                       .202,.949-.082*j,s*(.03+.074*j),-.028))
        for j in range(5):
            m.part('profundor').add(feather((s*(.47+.335*j),-4.053,1.777),
                                            (s*(.549+.471*j),-5.103+.138*j,1.738),.231))
        D.plate(m,'leque_'+lr,[(s*.28,-4.19),(s*.45,-5.102),(s*.69,-5.092),
                               (s*2.47,-4.566),(s*2.055,-3.818),(s*.37,-3.818)],1.67,1.812,BONE)


def trim_dials(g,passengers=False):
    # Marcas pintadas nos mostradores. Conservar só a face exposta de cada índice.
    faces,colors=[],[]
    for ids,c in zip(g.f,g.c):
        pts=[g.v[i] for i in ids]
        if len(ids)==4:
            if passengers:
                pts=[(a-Vector((x,y+.628,z+1.171))) for a in pts
                     for x,y,z in D.SEATS['D'][1:] if abs(a.x-x)<.14 and abs(a.y-y-.628)<.19]
                pts=[Matrix.Rotation(radians(30),3,'X')@a for a in pts]
                center,thickness=-.070,.005
            else:
                center,thickness=1.6,.003
            if len(pts)==4 and all(abs(abs(a.y-center)-thickness)<.00001 for a in pts):
                if max(a.y for a in pts)>center:
                    continue
        faces.append(ids)
        colors.append(c)
    g.f,g.c=faces,colors


def rigging(m):
    # Dois arpões presos por correias largas e uma aducha na proa.
    g=m.part('carga')
    for s,_ in sides:
        x=s*1.832
        for z in (.391,.521):
            g.add(rod((x,-1.46,z),(x,1.27,z),.035,TAN,n=5))
            g.add(sweep([(x,1.27,z),(x,1.31,z),(x,1.636,z)],[.028,.087,0],4,[BR,SILVER]))
        for y in (-1.059,.69):
            g.add(rod((x,y,.447),(x,y+.124,.447),.112,HIDE,n=5))
    g.add(lathe([(1.256,.304,TAN),(1.366,.312,HIDE),(1.422,.328,TAN),(1.48,.315,DOWN),
                 (1.48,.233,DARK),(1.253,.226)],9,cap=False).rot('X',90).mv(y=2.935))


def span(m):
    # A ponta precisa passar pelas costelas do telhado ao sair da oficina.
    # Conservar os pivôs e os barris. Comprimir apenas a seção externa.
    for (name,mat,col),g in m.parts.items():
        if name.startswith(('aviao_asa','aviao_aileron','aviao_gelo','aviao_col_ponta','aviao_col_asa')):
            for v in g.v:
                if v.z>2.65 and abs(v.x)>3.35:
                    v.x=math.copysign(3.35+.782*(abs(v.x)-3.35),v.x)


def plane():
    m=Model('aviao_')
    interior=D.cabins(m,'D')
    trim_dials(m.part('cockpit'))
    trim_dials(m.part('pocos'),True)
    # Isola a figura antiga, a cobertura da asa e o cavalete do motor.
    parts={}
    for n in ('casco','asa','motor','cauda','patins','flap_l','flap_r','aileron_l','aileron_r'):
        parts[n]=m.parts['aviao_'+n,'default','none']=Pieces()
    m.parts['aviao_gelo','glow','none']=Pieces()
    D.hull(m,'D',0,'m')
    rigging(m)
    D.landing(m,'D')
    D.wing(m,'D')
    D.empennage(m,'D')
    for key in list(m.parts):
        if key[0].startswith('aviao_col_ponta_'):
            del m.parts[key]
    for name,source in parts.items():
        g=m.parts['aviao_'+name,'default','none']=Pieces()
        for item in source.items:
            (l,r),(back,front),(low,high)=limits(item)
            if name=='casco' and back>2.9: # baleia
                continue
            if name=='patins' and abs(l+r)>3.7 and len(item.v)==24:
                item=block(((l+r)/2,(back+front)/2,(low+high)/2),(r-l,front-back,high-low),WOOD)
            if name=='asa':
                if max(abs(l),abs(r))>5.95: # antigas pontas
                    continue
                if 1.5<abs((l+r)/2)<2.4 and .81<low<1.1: # ossos e amarras
                    continue
                if abs((l+r)/2)>5 and low<.5 and high>2: # montantes dos barris
                    continue
            if name=='cauda' and len(item.v)==17 and low>1.78:
                continue
            if len(item.v)==17 and low>2.75: # penas secundárias com dorso chato
                rows=[item.v[i:i+3] for i in (0,4,8)]+[[item.v[-1]]*3]
                palette=[item.c[1+4*j] for j in range(4)]
                item=loft(rows,lambda i,j:palette[i] if i==1 else (SNOW if j==1 else DOWN))
            g.add(item)
    for g in m.parts.values():
        g.c=[TEAL if c==D.SHAPE['D'][2] else c for c in g.c]
    mask(m)
    wing_tips(m)
    tail_fan(m)
    span(m)
    data=m.export('aviao')
    old=json.loads((MODELS/'aviao_D.htfm').read_text())
    assert data['markers']==old['markers']
    names={n for n,mat,col in interior if col=='none'}
    counts={p['name']:len(p['t'])//3 for p in data['parts']}
    inside=sum(counts[n] for n in names)
    col=sum(v for n,v in counts.items() if n.startswith('aviao_col_'))
    print('Interior',inside,'visual',triangles(data)-col,'colisão',col,data['bounds'])
    assert inside<=6000 and triangles(data)<=16000 and col<=1500
    return m


def unfinished(plane):
    # Desmontar a mesma geometria que acabou de ser exportada, antes de perder
    # as separações entre as costelas, a pele, os montantes e as ferragens.
    from hangar import F
    hangar=json.loads((MODELS/'prop_hangar_aviao.htfm').read_text())
    floor=F-hangar['markers']['aviao_inacabado']['pos'][1]
    m=Model('obra_')
    m.part('casco','default','box').add(plane.part('casco'))
    for piece in plane.part('gelo','glow').items:
        if limits(piece)[2][1]<2:
            m.part('olhos','glow').add(piece)
    g=m.part('estrutura')
    for n in ['pocos','patins','carga','leme']:
        g.add(plane.part(n))
    g.add(block((-.68,1.74,.82),(1.215,.16,1.376),MID,.025))
    for x in (-.966,-.394):
        g.add(rod((x,1.645,1.218),(x,1.667,1.218),.146,TAR,n=10))
    g.add(rod((-.68,1.12,.12),(-.68,1.19,.856),.042,BONE))
    # Montantes, boias e tirantes da baleeira.
    for item in plane.part('asa').items:
        (l,r),(a,b),(z,h)=limits(item)
        if z<2.65:
            g.add(item)
    for item in plane.part('cauda').items:
        (l,r),(a,b),(z,h)=limits(item)
        if len(item.v)==17 or r-l>2 or z>2.80:
            continue
        g.add(item)
    for s,_ in sides:
        g.add(rod((s*5.26,-.34,2.88),(s*5.26,1.27,2.88),.059,MID))
        for a,b in [(-.33,-.33),(1.631,1.26)]:
            g.add(rod((0,a,2.88),(s*5.27,b,2.88),.078,BONE))
        for i in range(10):
            x=s*(.358+.546*i)
            y=1.648-.07*abs(x)
            g.add(sweep([(x,-.716,2.847),(x,.223,2.954),(x,y-.193,3.006),
                         (x,y,2.88),(x,.166,2.799),(x,-.716,2.847)],
                        [.037]*6,4,[WOOD,MID,WOOD,DARK,MID]))
        g.add(rod((0,-2.94,1.736),(s*2.07,-3.49,1.736),.064,BONE))
        g.add(rod((0,-3.961,1.736),(s*2.07,-3.961,1.736),.056,MID))
        for j in range(5):
            x=s*(.264+.444*j)
            g.add(rod((x,-3.015-.116*j,1.736),(x,-4.366,1.736),.04,WOOD,n=4))
    cloth=m.part('lona')
    for x,y,width,length in [(-3.82,1.38,1.366,1.16),(2.399,1.51,.877,.89),(4.59,-.32,1.108,.83)]:
        def torn(i):
            u=x+(i/8-.5)*width
            h=2.905-length*(.79+.18*sin(i*2.32)-.32*(i%2))
            a=y-.069*(abs(u)-abs(x))
            return [(u,a-.083,2.96),(u,a+.113,2.953),(u,a+.264,h),(u,a+.211,h+.009)]
        cloth.add(loft([torn(i) for i in range(9)],lambda i,j: BONE if i in (1,6) else TEAL))
        for i in (2,4,6):
            u,v,z=torn(i)[2]
            cloth.add(chip((u,v,z+.07),(u+.032,v,z-.192),.073,SKY))
    # Cada travessa apoia os dois patins na cota exata dos apoios da D.
    for i,y in enumerate((-1.283,1.677)):
        support=m.part('cavalete_'+str(i),'default','box')
        support.add(rod((-1.587,y,-.451),(1.587,y,-.451),.101,MID,n=8))
        for s,_ in sides:
            support.add(block((s*1.16,y,(floor-.45)/2),(.445,.433,-.45-floor),DARK))
            support.add(rod((s*1.325,y,-.451),(s*1.447,y,-.451),.111,BR,n=8))
    # Motor sem os quatro pés do cavalete, no vão entre morsa e latas.
    motor=m.part('motor')
    for piece in plane.part('motor').items:
        if limits(piece)[2][0]>3.2:
            motor.add(piece)
    motor.rot('Z',90).mv(-3.296,-4.292,floor+1.034-limits(motor)[2][0])
    prop=m.part('helice')
    prop.add(plane.part('helice')).mv(0,-2.15,-3.65).rot('Y',15).rot('X',12)
    prop.mv(3.45,2.219,floor-limits(prop)[2][0])
    tools=m.part('ferramentas')
    tools.add(block((3.46,1.717,floor+.355),(1.353,.658,.71),WOOD,.038))
    for x in (3.011,3.899):
        tools.add(block((x,1.717,floor+.3625),(.084,.668,.725),IRON))
    for x in (-2.005,-1.362):
        rail=rod((x,2.942,floor+.032),(x,1.912,1.31),.055,WOOD)
        tools.add(rail.mv(z=floor-limits(rail)[2][0]))
    for i in range(6):
        t=.109+.148*i
        tools.add(rod((-2.005,2.942-1.03*t,floor+.032+1.899*t),
                      (-1.362,2.942-1.03*t,floor+.032+1.899*t),.045,BONE))
    for x,y,theta in [(4.327,2.176,21),(-3.296,2.118,-38),(2.737,2.565,77)]:
        hammer=rod((0,0,0),(0,.594,0),.032,WOOD)
        hammer.add(block((0,.577,0),(.282,.093,.096),IRON,.012))
        tools.add(hammer.rot('Z',theta).mv(x,y,floor+.048))
    data=m.export('aviao_inacabado')
    assert triangles(data)<=12000


def key():
    m=Model('chave_')
    g=m.part('ferro')
    def ring(x,y,r,t,n,color):
        rows=[[(x+(r+u*t)*cos(tau*i/n),y+(r+u*t)*sin(tau*i/n),z*t)
               for u,z in [(1,0),(-.74,1),(-.74,-1)]] for i in range(n+1)]
        g.add(loft(rows,color,cap=False))
    ring(0,.065,.022,.003,10,BR)
    ring(-.012,.028,.016,.0045,8,IRON)
    g.add(lathe([(-.091,.004,STEEL),(-.087,.006,IRON),(-.014,.006,BR),(-.008,.009,
                 GOLD),(-.004,.009,BR),(.001,.007,IRON),(.014,.007)],6,cx=-.012))
    teeth=[(-.086,-.012),(-.086,-.036),(-.076,-.036),(-.076,-.028),(-.069,-.028),
           (-.069,-.033),(-.062,-.033),(-.062,-.023),(-.055,-.023),(-.055,-.036),
           (-.049,-.036),(-.049,-.012)]
    g.add(slab(teeth,.008,0,STEEL).rot('Y',90))
    g.add(rod((-.012,-.044,0),(-.012,-.039,0),.0072,BR,n=5))
    g.add(barred(.111,.034).rot('X',90).rot('Z',13).mv(.011,.049,.001))
    g.add(rod((.011,.052,0),(.014,.033,0),.005,HIDE,n=5))
    g.add(rod((.022,.062,0),(.038,.038,0),.0018,BR,n=4))
    g.add(rod((.036,.041,0),(.041,.034,0),.007,BR,n=5))
    glow=m.part('cristal','glow')
    glow.add(lathe([(-.028,0,ICE),(-.006,.010,SKY),(.005,.007,ICE),(.008,.005)],
                   5).rot('Z',19).mv(.043,.029,.001))
    center=[-(a+b)*.5 for a,b in limits(g.copy().add(glow))]
    for part in (glow,g):
        part.mv(*center)
    data=m.export('item_chave_aviao')
    print(data['bounds'])
    assert triangles(data)<=400


def runway():
    m=Model('pista_')
    # Os 110 x 16 m úteis são lisos. Saia de gelo chanfrada para subir da água.
    deck=m.part('gelo','level','mesh')
    def edge(w,l,h):
        return [(x*w,y*l,h) for x,y in [(-1,-1),(1,-1),(1,1),(-1,1)]]
    deck.add(loft([edge(8.48,55.49,-.91),edge(9.26,56.26,-.16),edge(9.26,56.26,0),
                   edge(8.44,55.44,.45),edge(8,55,.60)],
                  lambda i,j: [SKY,'#3886ac','#82d5ee',DOWN,'#abcbdc'][i]))
    g=m.part('neve')
    # Filetes de neve e fissuras sobre a rampa. Só a placa contínua recebe colisão.
    rng=random.Random(41)
    for s,_ in sides:
        for i in range(42):
            y=rng.uniform(-54.8,54.8)
            width=rng.uniform(.31,1.45)
            a=rng.uniform(8.59,9.16)
            g.add(loft([[(s*8.44,y-width,.449+d),(s*a,y,.45-(a-8.44)*.54878+d),
                         (s*8.44,y+width,.449+d)] for d in (-.027,.011)],
                       rng.choice([SKY,DOWN,'#a4efff'])))
    for s,_ in sides:
        # Cruz de neve e marcas de limiar em baixo relevo, sem degrau físico.
        g.add(block((0,-49,.606+s*.003),(1.12,9.1,.009),SNOW,rot=(0,0,s*44)))
        for i in range(4):
            g.add(block((s*(1+i*1.385),50,.604),(.776,5.3,.006),FUR))
        for j in range(8):
            x,y=s*7.831,-52.5+15*j
            g.add(rod((x,y,.568),(x,y,2.214),.059,MID,.037))
            for z in (.68,1.39,2.163):
                g.add(rod((x,y,z),(x,y,z+.095),.081,BR))
            g.add(rod((x,y,.573),(x,y,.783),.235,NAVY,.151))
            g.add(rod((x,y,.77),(x,y,.851),.208,BR,.169))
            g.add(rod((x,y,1.253),(x,y,1.379),.211,IRON,.128))
            m.part('lampioes','glow').add(lathe([(.84,.149,GOLD),(1.039,.192,ICE),(1.257,.138)],
                                                6).rot('X',90).mv(x,y,0))
            cloth=m.part('flamulas','windy')
            cloth.add(loft([[(x+s*(u+.64*d)+v,y+d,z-h) for v,z in [(-.021,1.518),(.021,1.518),(.021,2.162),(-.021,2.162)]]
                            for u,d,h in [(0,0,0),(.103,.41,.03),(.115,.594,.042),(-.08,1.05,.13),(-.124,1.465,.09)]],
                           lambda i,j:BONE if i==1 else RED))
            if j<7:
                g.add(block((s*7.13,y+7.5,.602),(.227,14.27,.003),FUR))
                for k in range(3):
                    g.add(block((s*(5.489+.511*k),y,.604),(.328,1.9,.005),SNOW))
    for i in range(11):
        g.add(block((0,-39.8+8*i,.603),(.382,4.61,.005),FUR))
    for name,y in [('ini',-55),('fim',55),('estacionar',-37)]:
        H.marker('pista_'+name,(0,y,.6))
    data=m.export('prop_pista_gelo')
    print(data['markers'])


if __name__=='__main__':
    unfinished(plane())
    key()
    runway()
