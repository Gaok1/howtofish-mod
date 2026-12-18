"""Blender 5.1: blender -b --factory-startup -P blender/aviao/variantes2.py [-- D E F]"""
import os
import sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(__file__))
from kit import *
from aviao import plume, tail, motor, lantern, canoe, insignia
from cockpit import cockpit

# Pés em metros, Blender. A estação de vante tem espaço longitudinal para o painel.
SEATS = {
    'D': [(-.68,.48,.12), (.68,.48,.12), (-1.12,-.98,.36), (1.12,-.98,.36)],
    'E': [(-1.36,.48,.08), (1.36,.48,.08), (-2.01,-1.02,.22), (2.01,-1.02,.22)],
    'F': [(0,.63,.26), (0,-.98,.68), (-1.38,-.98,.55), (1.38,-.98,.55)],
}
# centro de cada casco, meia boca, tinta, afastamento dos esquis, cubo
SHAPE = {
    'D': (0,1.73,'#da702d',1.16,(0,2.15,3.65)),
    'E': (1.69,1.00,TEAL,1.69,(0,-2.14,3.42)),
    'F': (0,2.04,'#bc3535',1.52,(0,-2.55,3.07)),
}
BACK = -1.67
DIV = -.29

def box_col(m,key,center,dims,color=SKY):
    m.part('col_'+key,'default','box').add(block(center,dims,color))

def plate(m,key,outline,bottom,top,color=GOLD):
    # Um prisma convexo por parte; nunca usar a AABB de uma asa em flecha.
    rows = [[(x,y,z) for x,y in outline] for z in (bottom,top)]
    m.part('col_'+key,'default','mesh').add(loft(rows,color))

class Instruments(Geo):
    """Recebe as peças soltas de cockpit.py. O assoalho, os costados compridos
    e a estação em tandem cruzam y=0 ou ficam atrás; aqui são feitos por casco."""
    def add(self,part):
        if min(v.y for v in part.v) >= 0:
            super().add(part)
        return self

def pilot(m,k,lamp=True):
    x,y,f=SEATS[k][0]
    m.parts['aviao_cockpit','default','none']=Instruments()
    cockpit(m,f,SHAPE[k][2],lamp)
    for g in m.parts.values():
        g.mv(x,y)
    # Curvatura menor para a empunhadura passar sob os relógios em curso total.
    for v in m.part('manche').v:
        v.y-=.076*(v.z-f-.05)
        v.z+=.027*(v.z-f-.05)
    if k!='F':
        partition(m,'lateral_piloto',x-.704,x-.604,y-.137,y+1.36,f)
    for o in list(bpy.context.scene.objects):
        if o.name in ('M_piloto','M_olho_piloto','M_passageiro'):
            bpy.data.objects.remove(o,do_unlink=True)
        else:
            o.location+=Vector((x,y,0))
    # Afastar o pinguim da aba lateral do vidro mesmo com os dois giros a 35°.
    delta=Vector((-.039,-.086,0))
    m.part('amuleto').mv(*delta)
    for key in ('piv_amuleto','eixo_amuleto','eixo_amuleto_rol'):
        bpy.data.objects['M_'+key].location+=delta
    hook=Vector((x+.45,y+.992,f+1.548))
    m.part('pocos').add(rod(hook,hook+delta,.015,IRON))
    for i,pt in enumerate(SEATS[k]):
        eye=Vector(pt)+Vector(Z)*1.65
        H.marker('seat_'+str(i),pt)
        H.marker('olho_seat_'+str(i),eye)
        if i==0:
            H.marker('piloto',pt)
            H.marker('olho_piloto',eye)
        if i==1:
            H.marker('passageiro',pt)
    box_col(m,'painel',(x,y+1.27,f+.64),(1.29,.21,1.28),RED)

def partition(m,key,x1,x2,y1,y2,f,h=1.07):
    w,l=x2-x1,y2-y1
    x,y=(x1+x2)/2,(y1+y2)/2
    g=m.part('pocos')
    g.add(block((x,y,f+h/2),(w,l,h),DARK))
    g.add(block((x,y,f+h-.11),(w+.012,l+.012,.081),HIDE))
    g.add(block((x,y,f+h),(w+.034,l+.034,.09),DOWN))
    box_col(m,key,(x,y,f+(h+.044)/2),(w,l,h+.044),TEAL)

def passenger(m,k,i):
    # Travessas com duas pegas e um mostrador na caixa de couro.
    x,y,f=SEATS[k][i]
    g=m.part('pocos')
    c=SHAPE[k][2]
    d=y+.66
    g.add(block((x,d,f+.53),(.87,.128,1.06),MID))
    g.add(block((x,d,f+1.023),(.93,.18,.128),FUR))
    box_col(m,'balaustrada_'+str(i),(x,d,f+.54),(.91,.16,1.08),TEAL)
    for s,_ in sides:
        a=x+.295*s
        g.add(sweep([(a-.105,d,1.06+f),(a-.105,d-.12,1.19+f),
                     (a+.105,d-.12,1.19+f),(a+.105,d,1.06+f)],[.028]*4,5,BR))
        g.add(rod((a-.08,d-.12,f+1.19),(a+.08,d-.12,f+1.19),.036,DARK))
        g.add(block((a,d-.072,f+.85),(.078,.026,.25),c))
    # Rosa-dos-ventos com ponteiro bicolor e aro de latão inclinado para os olhos
    dial=lathe([(-.055,.145,BR),(-.04,.16,GOLD),(.031,.16,TAR),(.104,.13)],10)
    dial.add(rod((0,-.066,0),(0,-.054,0),.128,NAVY,n=10))
    for j in range(8):
        a=j*pi/4
        dial.add(block((.101*sin(a),-.07,.101*cos(a)),(.015,.01,.027 if j%2 else .041),FUR,rot=(0,45*j,0)))
    for s,_ in sides:
        dial.add(rod((0,-.085,0),(.064*s,-.085,.08*s),.028,RED if s>0 else BONE,0,4))
    dial.add(oval((0,-.092,0),(.018,)*3,GOLD))
    g.add(dial.rot('X',-30).mv(x,d-.032,f+1.171))

def floor(m,key,l,r,back,front,z,base):
    g=m.part('pocos')
    n=round((r-l)/.25)
    step=(r-l)/n
    for j in range(n):
        g.add(block((l+(j+.5)*step,(back+front)/2,z-.05),
                    (step-.004,front-back,.10),[MID,WOOD,MID,DARK][j%4]))
    if z-base>.101:
        g.add(block(((l+r)/2,(back+front)/2,(z+base-.10)/2),(r-l,front-back,z-base-.1),DARK))
    box_col(m,'piso_'+key,((l+r)/2,(back+front)/2,(z+base)/2),(r-l,front-back,z-base),'#79da77')

def cabins(m,k,lamp=True):
    pilot(m,k,lamp)
    for i in range(1,4):
        passenger(m,k,i)
    a,w,c,_,_=SHAPE[k]
    f=SEATS[k][0][2]
    h=SEATS[k][3][2]
    front=SEATS[k][0][1]+1.38
    for x,t in ([(-a,'l'),(a,'r')] if a else [(0,'m')]):
        floor(m,t,x-w,x+w,DIV,front,f,f-.11)
        floor(m,t+'a',x-w,x+w,BACK,DIV,h,f-.11)
        partition(m,'popa_'+t,x-w,x+w,BACK-.04,BACK+.072,h)
        partition(m,'proa_'+t,x-w,x+w,front-.08,front+.04,f)
        for s,lr in sides:
            u=x+s*w
            for n,y1,y2,z in [('a',BACK,DIV,h),('b',DIV,front,f)]:
                box_col(m,'borda_'+t+lr+n,(u,(y1+y2)/2,(f+z+1.12)/2),
                        (.147,y2-y1,z-f+1.12),TEAL)
                g=m.part('pocos')

                g.add(loft([[(u+a*.101,y1+(y2-y1)*j/5,z+1.077+b*(.061+.017*(j%2)))
                                 for a,b in [(-1,-.5),(-.76,.83),(.76,1),(1,-.5)]]
                                for j in range(6)],lambda i,j:FUR if j==1 else DOWN))
    if k=='D':
        partition(m,'meio',-.052,.052,DIV,front,f)
    if k=='E':
        floor(m,'ponte',-a+w,a-w,BACK,front,f,f-.116)
    if k=='F':
        floor(m,'vigia',-.627,.627,BACK,DIV,.68,.55)
        for s,lr in sides:
            partition(m,'vigia_'+lr,.65*s-.05,.65*s+.05,BACK,DIV,h)
            partition(m,'piloto_'+lr,.70*s-.05,.70*s+.05,DIV,front,f)
    # As travessas traseiras deixam a passagem central livre.
    for s,lr in sides:
        x,y,z=SEATS[k][2 if s<0 else 3]
        if k!='F':
            partition(m,'apoio_'+lr,x-.5,x+.5,DIV-.047,DIV+.047,z)
    return list(m.parts)

def hull(m,k,x,t):
    a,w,c,_,_=SHAPE[k]
    g=m.part('casco')
    f=SEATS[k][0][2]
    h=SEATS[k][3][2]
    front=SEATS[k][0][1]+1.38
    # Duas metades da quilha em V, degrau, bico e espelho de popa
    nose=4.03 if k=='D' else 3.88 if k=='E' else 3.34
    stern=-3.03 if k!='F' else -2.48
    bow=w*(.066 if k!='F' else .57)
    transom=w*(.32 if k!='F' else .88)
    stations=[(stern,transom,.12,h+1.13),(BACK,w,-.17,h+1.07),
              (DIV-.058,w,-.19,h+1.07),(DIV,w,-.296,f+1.07),
              (front,w,-.158,f+1.07),(front+.51,w*.86,-.047,f+1.079),
              (nose,bow,.573 if k!='F' else .165,f+1.326)]
    def frame(y,b,z,top):
        return [(x+u*b,y,z+v*(top-z)) for u,v in [(0,0),(.73,.24),(1,.91),(1,1),(-1,1),(-1,.91),(-.73,.24)]]
    g.add(loft([frame(y,b,z,f-.04) for y,b,z,_ in stations[1:5]],DARK))
    for seg in (stations[:2],stations[4:]):
        g.add(loft([frame(*st) for st in seg],lambda i,j:[TAR,MID,WOOD,WOOD,WOOD,MID,TAR][j]))
    for s,lr in sides:
        for j,color in enumerate([DARK,c,WOOD,MID,c if k!='D' else WOOD,DARK]):
            rows=[]
            for y,b,z,top in stations:
                base=f-.124 if BACK<=y<=front else z+.09
                rows.append([(x+s*(b+u+.006*j),y,base+(v+j)*(top-base)/6)
                             for u,v in [(-.073,0),(.016,0),(.026,1.02),(-.073,1.02)]])
            g.add(loft(rows,lambda i,j:color if j in (1,3) else TAR))
        for seg in (stations[:2],stations[4:]):
            g.add(sweep([(x+s*b,y,z) for y,b,_,z in seg],[.075]*len(seg),6,BONE))
        if not a or s*x>0:
            badge=Geo()
            insignia(badge,s,f,c)
            g.add(badge.mv(x+s*(w-.714),0,.025))
            u=x+s*(w+.067)
            g.add(block((u,-1.32,h+.48),(.036,.383,.285),STEEL,rot=(11,0,0)))
            for v in (-1.45,-1.2):
                for z in (.398,.562):
                    g.add(disc(.023,.036,BR,5).mv(u+s*.019,v,h+z))
            for j in range(5):
                g.add(block((u,1.12+.104*j,f+.64+.043*j),(.04,.041,.22),TAN,rot=(-31,0,0)))
    box_col(m,'quilha_'+t,(x,(BACK+front)/2,(f-.11-.296)/2),(w*1.87,front-BACK,f-.11+.296),NAVY)
    plate(m,'espelho_'+t,[(x-transom,stern),(x+transom,stern),(x+w,BACK),(x-w,BACK)],-.107,h+1.115)
    plate(m,'bico_'+t,[(x-w,front),(x+w,front),(x+bow,nose),(x-bow,nose)],-.08,f+1.143)
    lantern(m,(x-.313,front+.4,f+1.222),.086)
    g.add(rod((x-.313,front+.4,f+1.07),(x-.313,front+.4,f+1.166),.029,IRON))
    # Cada tampo tem travessas e uma escotilha de inspeção reforçada.
    for v,b,z in [(front+.362,.66,f+1.112),(BACK-.475,.56,h+1.113)]:
        g.add(block((x,v,z),(w*b,.467,.084),MID))
        for j in (-1,1):
            g.add(block((x+j*w*b*.365,v,z+.049),(.058,.501,.034),IRON))
        g.add(rod((x-.079,v,z+.072),(x+.079,v,z+.072),.028,BR))
    if k=='D':
        # Baleia entalhada no talha-mar, duas nadadeiras e leque na cauda
        g.add(lathe([(3.16,.07,DARK),(3.58,.294,NAVY),(3.959,.33,NAVY),(4.15,.24,IRON),(4.254,.123)],9,sz=.73,cz=1.439))
        for s,_ in sides:
            g.add(rod((0,3.24,1.48),(s*.405,3.07,1.677),.139,NAVY,.018))
            g.add(oval((s*.274,4,1.493),(.059,)*3,GOLD))
            g.add(oval((s*.308,4.021,1.5),(.037,)*3,INK))
            g.add(rod((s*.178,3.737,1.405),(s*.535,3.479,1.302),.097,NAVY,.022))
        g.add(oval((0,4.08,1.363),(.231,.202,.112),BONE))
    elif k=='E':
        # Proas de narval, canoas unidas por travessas de carga
        g.add(sweep([(x,3.36,.866),(x,3.841,1.297),(x,4.161,1.516),(x,4.504,1.58)],
                    [.185,.145,.096,0],7,[TAN,BONE,FUR]))
        for s,_ in sides:
            g.add(rod((x+s*.28,3.53,1.13),(x+s*.32,3.54,1.13),.103,BR))
            g.add(rod((x+s*.32,3.54,1.13),(x+s*.35,3.55,1.13),.052,INK))
    else:
        # Frente da barraca: vidraças de gelo, caixilhos, beiral com neve
        for i in range(-2,3):
            u=i*.445
            g.add(block((u,3.368,.95),(.418,.077,.606),DARK))
            g.add(block((u,3.413,.954),(.352,.03,.509),SKY))
            for a1,b1 in [(.042,.51),(.36,.044)]:
                g.add(block((u,3.438,.948),(a1,.044,b1),BONE))
        for j in range(8):
            g.add(block(((j-3.5)*.333,3.35,1.542),(.343,.46,.13),SNOW,.039))
        g.add(block((0,3.377,.56),(2.5,.187,.119),BONE))

def details(m,k):
    g=m.part('carga')
    if k=='E':
        for y in (-1.492,1.726):
            g.add(rod((-1.46,y,-.024),(1.46,y,-.024),.093,MID))
        # Escada de popa no corredor entre os cascos
        for s,_ in sides:
            g.add(rod((s*.564,-1.468,.018),(s*.564,-2.207,-.105),.069,BONE))
        for y in (-1.79,-2.06):
            g.add(block((0,y,.004),(1.17,.235,.113),WOOD))
        box_col(m,'popa_central',(0,-1.933,-.01),(1.184,.582,.138),BR)
    if k=='D':
        # Arpões atados no costado e cabos no castelo de proa
        for s,_ in sides:
            for u in (0,.13):
                g.add(rod((s*1.832,-1.46,.391+u),(s*1.832,1.27,.391+u),.035,TAN))
                g.add(chip((s*1.832,1.27,.391+u),(s*1.832,1.636,.391+u),.087,SILVER))
            for y in (-1.059,.69):
                g.add(wrap(y,y+.135,.107,3,segs=5).mv(s*1.832,0,.447))
        for u in range(3):
            path=[(.294*cos(j*pi/5),2.935+.287*sin(j*pi/5),1.317+.056*u) for j in range(11)]
            g.add(sweep(path,[.038]*11,5,TAN if u!=1 else HIDE))
    if k=='F':
        for s,_ in sides:
            # Varas e linha de pesca com boia vermelha
            x=s*1.836
            g.add(rod((x,1.845,.36),(s*2.321,2.3,2.004),.048,WOOD,.017))
            g.add(rod((s*2.321,2.3,2.004),(s*2.342,2.3,1.391),.009,TAN))
            g.add(oval((s*2.342,2.3,1.393),(.059,.059,.116),RED))
            g.add(rod((s*2.342,2.3,1.379),(s*2.342,2.3,1.417),.059,FUR))
            for j in range(4):
                g.add(chip((s*(.16+j*.277),3.538,1.556),(s*(.18+j*.277),3.571,1.41-.15*(j%2)),.085))
            # Cestos de isca tampados e cintados junto ao bico
            g.add(lathe([(.26,.255,DARK),(.49,.304,WOOD),(.773,.281,HIDE),(.819,.299,BONE),(.857,.299)],9).rot('X',90).mv(s*1.265,1.59,0))
            for z in (.358,.696):
                g.add(rod((s*1.265,1.59,z),(s*1.265,1.59,z+.057),.306,IRON,n=9))
            box_col(m,'cesto_'+('l' if s<0 else 'r'),(s*1.265,1.59,.56),(.55,.55,.6),COP)

def landing(m,k):
    a,w,c,dx,_=SHAPE[k]
    g=m.part('patins')
    for s,lr in sides:
        u=s*dx
        end=3.76 if k=='F' else 2.83
        # O trecho plano termina nos dois apoios. A inclinação traseira é
        # maior que a de repouso em terra para o patim não afundar no gelo.
        path=[(-2.07,-.255),(-1.32,-.35),(1.88,-.35),(end-.53,-.178),(end-.11,.233),(end,.538)]
        width=.186 if k=='F' else .137
        for off,z1,b,col in [(0,.039,.78,IRON),(.039,.114,1,BONE if k=='F' else WOOD),(.152,.029,.94,c)]:
            g.add(loft([[(u+i*b*width,y,z+off+j*z1) for i,j in [(-1,0),(1,0),(1,1),(-1,1)]]
                        for y,z in path],col))
        for y,t in [(-1.32,'t'),(1.88,'f')]:
            H.marker('apoio_esqui_'+lr+t,(u,y,-.35))
            g.add(block((u,y,-.142),(width*2.06,.247,.104),BR))
            g.add(rod((u,y,-.17),(u-s*.19,y,.096),.088,IRON))
        for j,segment in enumerate((path[:4],path[3:5],path[4:])):
            y0,z0=segment[0]
            y1,z1=segment[-1]
            if j==0:
                box_col(m,'esqui_'+lr,(u,(y0+y1)/2,-.233),(width*2,y1-y0,.234),RED)
            else:
                m.part(f'col_esqui_{lr}{j}','default','mesh').add(slab([(y0,z0),(y1,z1),(y1,z1+.174),(y0,z0+.174)],width*2,0,RED,u))
        if k=='F':
            g.add(sweep([(u,end-.15,.389),(u,end,.596),(u,end-.138,.984),
                         (u,end-.521,1.367),(u,end-.776,1.681)],[.177,.155,.117,.09,.012],7,BONE))
            g.add(rod((u,3.544,.79),(u,2.534,.19),.036,BR))
        else:
            g.add(rod((u,end,.529),(u,2.039,.874),.028,TAN))
        sy=2.295 if k=='F' else .04
        edge=a+w-(.249 if k=='F' else 0)
        # É possível alcançar a borda em três degraus largos de cada lado
        for j in range(3):
            b=s*(edge+1.012-j*.396)
            z=.187+.351*j
            g.add(block((b,sy,z-.075),(.469,1.04,.15),WOOD,.025))
            g.add(block((b+s*.199,sy,z-.041),(.058,1.048,.091),BR))
            box_col(m,f'degrau_{lr}{j}',(b,sy,z-.086),(.473,1.04,.172),COP)
        for y in (sy-.364,sy+.364):
            g.add(rod((s*(edge+1.17),y,.036),(s*(edge-.084),y,.864),.062,IRON))
        H.marker('embarque_'+lr,(s*(edge+1.39),sy,0))
        H.marker('respingo_'+lr,(s*(a+w*.83),2.16,0))
    H.marker('desembarque',(-edge-1.65,sy,-.35))
    H.marker('embarque_traseiro',(.94,-3.74,0) if k!='E' else (0,-2.88,0))
    H.marker('camera_3p',(0,-10.3,4.12))
    H.marker('quilha_degrau',(-a,DIV,-.296))

def wing(m,k):
    g=m.part('asa')
    glow=m.part('gelo','glow')
    a,w,c,_,hub=SHAPE[k]
    # Semi-envergadura rígida, raiz, charneira, altura, bordo de ataque
    end,root,y,z,front,tip={
        'D':(5.78,.87,-.38,2.88,1.68,1.28),
        'E':(6.55,.60,-1.16,2.69,1.11,.474),
        'F':(4.99,2.174,-.614,1.198,1.783,1.273),
    }[k]
    length={'D':.423,'E':.63,'F':.84}[k]
    for s,lr in sides:
        def section(u,back,lead):
            return [(s*u,b,z+h) for b,h in [(back,-.046),(lead-.19,-.113),(lead,-.042),
                                           (lead,.045),(lead-.18,.126),(back,.063)]]
        start=0 if k!='F' else 1.987
        notch=.636 if k=='D' else y+.034
        g.add(loft([section(start,notch,front),section(root,y+.034,front),section(end,y+.034,tip)],
                   lambda i,j:[TAN,BONE,c,DOWN,FUR,DARK][j]))
        plate(m,'asa_'+lr,[(s*start,notch-.015),(s*root,y-length),(s*end,y-length),
                           (s*end,tip),(s*root,front),(s*start,front)],z-.052,z+.151,SKY)
        mid=(end+root)*.5
        outer=end-(.358 if k=='F' else .038)
        if k=='F':
            g.add(block((s*(outer+.155),y-.267,z),(.274,.626,.104),BONE))
        for key,lo,hi in [('flap_',root+.044,mid-.021),('aileron_',mid+.021,outer)]:
            p=m.joint(key+lr,(s*lo,y,z))
            p.add(loft([[(s*x,y-b,z+h) for b,h in [(0,0),(.061,.056),(length-.075,.012),
                                                     (length-.075,-.029),(.061,-.056)]]
                        for x in (lo,hi)],lambda i,j:[IRON,FUR,c,DOWN,DARK][j]))
            count=round((hi-lo)/.403)
            step=(hi-lo)/count
            for j in range(count):
                p.add(plume(s*(lo+(j+.5)*step),y-.066,z+.057,.478*step,length-.042,0,-.048))
            for u in (lo+.115,hi-.115):
                g.add(rod((s*(u-.103),y,z),(s*(u+.103),y,z),.045,BR,n=8))
        count=round((end-root)/.402)
        step=(end-root)/count
        for j in range(count):
            x=root+step*(j+.5)
            lead=front+(tip-front)*(x-root)/(end-root)
            chord=lead-y
            for row in range(2):
                g.add(plume(s*x,lead-(.083+.361*row)*chord,z+.158-row*.038,step*.579,
                            (.515 if row else .484)*chord+.028*sin(4*j),s*.082,-.049,
                            NAVY if row else STEEL))
            g.add(chip((s*x,lead-.05,z+.028),(s*(x+.09),lead+.16,z+.181+.081*cos(j*4)),.146,SKY))
            if j%2==0:
                glow.add(chip((s*(x-.12),lead,z+.044),(s*(x-.141),lead+.134,z+.197),.076))
        g.add(rod((s*end,y+.082,z),(s*end,tip,z),.082,MID))
        g.add(rod((s*root,front-.35,z-.113),(s*end,tip-.35,z-.109),.067,BONE))
        if k=='F':
            # Grandes penas em leque, desdobradas nas pontas.
            for j in range(8):
                g.add(plume(s*(end-.15),tip-.208*j,z+.096-j*.012,.362,
                            .39+.273*j,s*(1.904-.101*j),.548-.065*j))
            plate(m,'leque_'+lr,[(s*(end-.04),tip),(s*6.67,.974),(s*6.11,-2.375),(s*(end-.04),-1.39)],
                  z+.042,z+.294,BONE)
            for b in (.184,1.31):
                g.add(rod((s*2,b,.412),(s*4.511,b-.116,z-.078),.077,BONE))
        else:
            if k=='D':
                # Ponta levantada como a cauda de uma baleia
                for j in range(4):
                    g.add(plume(s*(end-.16),tip-.289*j,z+.072,.246,.804+.328*j,s*(.36+.142*j),.695-.14*j))
                plate(m,'ponta_'+lr,[(s*end,tip),(s*6.06,.614),(s*6.366,-1.057),(s*end,-1)],z+.056,z+.316)
            else:
                for j in range(2):
                    g.add(block((s*(end-.19-.34*j),-.24,z+.156),(.239,.994,.042),c,rot=(3,0,0)))
            for j,(low,high) in enumerate([(-1.407,y+.269),(1.624,front-.298)]):
                edge=a+w
                g.add(sweep([(s*edge,low,1.025),(s*(edge+.233),low,1.643),
                             (s*(edge+.518),high,z-.049)],[.091,.067,.078],7,[TAN,BONE]))
                g.add(rod((s*edge,low,.574),(s*4.7,high-.208,z-.078),.058,MID))
                g.add(rod((s*edge,low,.97),(s*4.76,y+.294 if j else tip-.25,z-.08),.021,IRON,n=4))
                g.add(rod((s*edge,low,1.057),(s*(edge+.093),low,1.283),.099,HIDE))
        # Flutuadores de ponta
        x=s*(4.44 if k=='F' else end-.569)
        b=.312 if k!='E' else -.031
        if k=='D':
            g.add(lathe([(-.763,.199,DARK),(-.54,.269,WOOD),(.54,.269,MID),(.763,.199)],8,cx=x,cz=.284).mv(y=b))
            for dy in (-.5,.5):
                g.add(rod((x,b+dy-.059,.284),(x,b+dy+.059,.284),.283,IRON,n=8))
            base=min((p for p in g.v if abs(p.x-x)<.3),key=lambda v:v.z)
        else:
            canoe(g,x,(b,.975),.236,.378,.019,c)
            base=(x,b-.975*.39,.019)
        H.marker('apoio_boia_'+lr,base)
        box_col(m,'boia_'+lr,(x,b,base[2]+.213),(.454,1.53,.426),COP)
        for dy in (-.461,.476):
            top=max(y+.136,b+dy)
            g.add(rod((x,b+dy,.359),(x,top,z-.024),.055,MID))
            g.add(rod((x,b+dy,.35),(x-s*1.09,top,z-.064),.027,TAN))
    if k=='E':
        box_col(m,'nacele',(0,-.799,2.735),(1.15,1.762,.259))
        g.add(block((0,-.799,2.735),(1.15,1.762,.259),c,.074))
    if k=='F':
        # Cavalete de popa sobre a casinha de iscas
        for s,_ in sides:
            g.add(rod((s*.554,-1.756,1.477),(s*.217,-1.841,2.935),.107,WOOD))
            g.add(rod((s*.425,-2.325,1.636),(s*.182,-1.547,2.829),.083,BONE))
    else:
        g.add(rod((-.869,front-.296,z),(.869,front-.296,z),.135,MID))
    # Reutiliza a mecânica de popa. No propulsor, o cavalete fica atrás.
    motor(m,'A' if k=='D' else 'C',z-2.47,c,hub)
    if k!='D':
        engine=m.part('motor')
        for p in engine.v:
            if p.y>.5:
                p.y-=2.46 if k=='F' else 1.32
                if k=='F':
                    p.z+=.943

def empennage(m,k):
    a,w,c,_,hub=SHAPE[k]
    z={'D':1.736,'E':1.344,'F':1.523}[k]
    tail(m,'C',.26,c,z)
    g=m.part('cauda')
    u=-3.965
    g.add(rod((0,u+.218,1.181),(0,u+.83,.476),.068,WOOD))
    plate(m,'estabilizador',[(-2.094,u-.302),(2.094,u-.302),(2.094,u+.464),
                             (1.842,u+.77),(0,u+1.09),(-1.842,u+.77),(-2.094,u+.464)],z-.062,z+.092)
    box_col(m,'cauda',(0,u+.4,-.103),(.149,.686,.154),RED)
    for s,lr in sides:
        x=s*(a if a else .736)
        p=(x,-2.148,1.056)
        q=(s*(1.532 if a else .137),u+.607,z-.059)
        g.add(rod(p,q,.154,MID,.103,8))
        g.add(rod((x,-2.1,.386),(0,u+.649,.28),.062,IRON))
        g.add(rod(q,(0,u+.735,.144),.034,TAN))
        if a:
            g.add(slab([(u+.041,z),(u+.913,z),(u+.302,z+.748),(u+.072,z+.701)],.106,.014,c,s*1.58))
            g.add(rod((s*1.58,u+.042,z+.264),(s*1.58,u+.641,z+.264),.061,BONE))

def build(k):
    m=Model('aviao_')
    interior=cabins(m,k)
    a=SHAPE[k][0]
    for x,t in ([(-a,'l'),(a,'r')] if a else [(0,'m')]):
        hull(m,k,x,t)
    details(m,k)
    landing(m,k)
    wing(m,k)
    empennage(m,k)
    data=m.export('aviao_'+k)
    names={t[0] for t in interior}
    count={p['name']:len(p['t'])//3 for p in data['parts']}
    visual={n:t for n,t in count.items() if not n.startswith('aviao_col_')}
    inside=sum(visual.get(n,0) for n in names)
    assert inside<=7000 and sum(visual.values())<=18000 and triangles(data)-sum(visual.values())<=1500
    print(k,'interior',inside,'visual',sum(visual.values()),'colisão',triangles(data)-sum(visual.values()),data['bounds'])
    return data

if __name__=='__main__':
    for k in sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else 'DEF':
        assert k in ('D','E','F')
        build(k)
