"""Recife Coral. Run with Blender 4.5 in background mode."""
import math
import random
import sys
from pathlib import Path

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "blender"))
import bpy
import htflib as H
from mathutils import Vector
from mathutils.bvhtree import BVHTree

H.clear_scene()
rng = random.Random(1579)
sin, cos, pi, tau = math.sin, math.cos, math.pi, math.tau
V = Vector
parts = {}
marks = {}

class Batch:
    """One material and collider per batch; coordinates stay in island space."""
    def __init__(self, name, mat="default", col="none"):
        self.name, self.mat, self.col = name, mat, col
        self.v, self.f, self.colors = [], [], []
        parts[name] = self

    def add(self, vertices, faces, colors):
        start = len(self.v)
        self.v.extend(tuple(v) for v in vertices)
        for i, face in enumerate(faces):
            self.f.append(tuple(start+j for j in face))
            self.colors.append(colors if isinstance(colors,str) else colors[i])

    def build(self):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata(self.v, [], self.f)
        me.update()
        obj = H.new_obj(self.name, me, self.mat, self.col)
        H.paint(obj, lambda p, n, f: self.colors[f.index])
        return obj


def skin(batch, rings, color, bottom=None, top=None):
    """Cap and bridge counterclockwise polygon rings, bottom first."""
    n = len(rings[0])
    faces = [tuple(reversed(range(n)))]
    colors = [bottom or color(0,0)]
    for j in range(len(rings)-1):
        for i in range(n):
            k = (i+1)%n
            faces.append((j*n+i,j*n+k,(j+1)*n+k,(j+1)*n+i))
            colors.append(color(j,i))
    faces.append(tuple(range((len(rings)-1)*n,len(rings)*n)))
    colors.append(top or color(len(rings)-2,0))
    batch.add([v for ring in rings for v in ring],faces,colors)


def pole(batch, a, b, radius, color, end=None, n=7, phase=.12):
    a,b=V(a),V(b)
    axis=(b-a).normalized()
    ref=V((0,1,0)) if abs(axis.y)<.85 else V((1,0,0))
    u=axis.cross(ref).normalized()
    v=axis.cross(u)
    dirs=[u*cos(tau*i/n+phase)+v*sin(tau*i/n+phase) for i in range(n)]
    r2=radius if end is None else end
    pts=[a+d*radius for d in dirs]+[b+d*r2 for d in dirs]
    faces=[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    if batch not in (coral,hemp,lights):
        faces.append(tuple(reversed(range(n))))
    faces.append(tuple(range(n,2*n)))
    batch.add(pts,faces,color)


def board(batch,x,y,z,w,d,h,color,angle=0,bevel=.05):
    q=min(bevel,w*.18,d*.18,h*.30)
    if min(w,d)<.65:
        corners=[(-w/2,-d/2),(w/2,-d/2),(w/2,d/2),(-w/2,d/2)]
        skin(batch,[[(x+u*cos(angle)-v*sin(angle),y+u*sin(angle)+v*cos(angle),zz) for u,v in corners]
                    for zz in (z-h/2,z+h/2)],lambda j,i:color)
        return
    def ring(dw,dd,zz):
        a,b=w/2-dw,d/2-dd
        pts=[(-a+q,-b),(a-q,-b),(a,-b+q),(a,b-q),(a-q,b),(-a+q,b),(-a,b-q),(-a,-b+q)]
        return [(x+u*cos(angle)-v*sin(angle),y+u*sin(angle)+v*cos(angle),zz) for u,v in pts]
    skin(batch,[ring(0,0,z-h/2),ring(0,0,z+h/2-q),ring(q,q,z+h/2)],lambda j,i:color)


def pebble(batch,p,radii,colors,n=8,twist=0):
    x,y,z=p
    rx,ry,rz=radii
    rings=[]
    profile=((.45,-.86),(.93,-.40),(1,.17),(.75,.73),(.32,1))
    if max(radii)<.35:
        profile=((.44,-.85),(1,.05),(.50,.90))
    for j,(s,h) in enumerate(profile):
        rings.append([(x+rx*s*cos(twist+tau*i/n+.10*(j%2)),y+ry*s*sin(twist+tau*i/n+.10*(j%2)),z+rz*h) for i in range(n)])
    skin(batch,rings,lambda j,i:colors[min(j,len(colors)-1)],top=colors[-1])


def mark(name,x,y,z,rot=0):
    marks[name]=(x,y,z)
    H.marker(name,(x,y,z),rot)


terrain=Batch("Atol - areia, canal e coral fossil","level","mesh")
stone=Batch("Cabecos de coral fossil","level","mesh")
trunks=Batch("Troncos de coqueiro",col="mesh")
leaves=Batch("Copas e vegetacao tropical","windy")
plants=Batch("Cocos e frutos")
deck=Batch("Trapiche e passarela",col="mesh")
hut=Batch("Palafita de pescadores",col="mesh")
roof=Batch("Telhados de palha e folhas",col="mesh")
shop=Batch("Barraca e balcao de bambu",col="mesh")
hemp=Batch("Amarras, redes e boias")
carved=Batch("Santuario e placa do recife",col="mesh")
coral=Batch("Jardins de chifres e leques",col="mesh")
brains=Batch("Colonias de corais-cerebro",col="mesh")
shells=Batch("Conchas estriadas",col="mesh")
lights=Batch("Perola, polipos e fogo","glow")
sand,cream,honey,wet="#ffefca","#ffe8a1","#ffdba1","#bca371"
wood,dark,cane,straw="#a87539","#795328","#fdc587","#f0bb50"
jade,fern,lime="#29795a","#3baa7e","#84ab39"


# ---- Terreno. Atol largo: plato de areia PLANO (z = P) em volta da lagoa, que fica deslocada para o norte,
# deixando uma faixa sul de ~22 m para a praca, as lojas e o cais. Aneis polares a partir do centro da lagoa.
P=1.0                       # altura do plato andavel (tudo que e loja/praca fica nesta cota)
LC=(4.0,8.0)                # centro da lagoa
CHANNEL=math.radians(40)    # canal da lagoa para o mar (nordeste, longe das lojas)
RIDGE=math.radians(112)     # morro de coral fossil (norte/noroeste, atras da lagoa)
LAND=(28.0,24.0)            # semi-eixos do plato (superelipse); a linha d'agua fica ~3.6 m alem

def wrap(a):
    return math.atan2(sin(a),cos(a))

def outline(x,y,d=0.0):
    th=math.atan2(y,x)
    k=1+.012*sin(3*th+.4)+.008*cos(5*th-.5)
    return (abs(x)/((LAND[0]+d)*k))**3+(abs(y)/((LAND[1]+d)*k))**3

def reach(a,d):
    lo,hi=0.0,90.0
    for _ in range(36):
        mid=(lo+hi)/2
        if outline(LC[0]+mid*cos(a),LC[1]+mid*sin(a),d)<1: lo=mid
        else: hi=mid
    return lo

N=96
rings=[[] for _ in range(10)]
band_in=[];band_out=[]
for i in range(N):
    a=tau*i/N
    c,s=cos(a),sin(a)
    inner=(1+.05*sin(3*a+.6)+.03*cos(5*a))/math.sqrt((c/10)**2+(s/7)**2)
    edge=reach(a,0)
    cut=math.exp(-(abs(wrap(a-CHANNEL))/.19)**3)
    w=wrap(a-RIDGE)
    ridge=cos(w/.8*pi/2)**2 if abs(w)<.8 else 0
    a4=inner+3.2
    band_in.append(a4);band_out.append(edge)
    profile=[(inner*.48,-1.55),(inner*.80,-1.48),(inner,-.72),(inner+1.5,.08),
             (a4,P+1.2*ridge),(a4+(edge-a4)*.55,P+7.6*ridge),(edge,P+3.2*ridge),
             (reach(a,3.6),.02),(reach(a,7.2),-1.80),(reach(a,11.6),-4.06)]
    for j,(r,z) in enumerate(profile):
        if 2<=j<=8:
            z=z*(1-cut)+min(z,-1.80)*cut
        rings[j].append((LC[0]+r*c,LC[1]+r*s,z))
terrain.add([(LC[0],LC[1],-1.53)]+rings[0],[(0,1+i,1+(i+1)%N) for i in range(N)],"#39ab98")
for j in range(len(rings)-1):
    cuts=(0,.18,.45,.53,.78,.88,1) if j in (4,5) else (0,1)
    courses=[]
    for t in cuts:
        course=[]
        for i in range(N):
            a,b=V(rings[j][i]),V(rings[j+1][i])
            p=a.lerp(b,t)
            if len(cuts)>2:
                relief=min(1,max(0,(max(a.z,b.z)-2.2)/4))
                variation=sin(pi*t)*(.13*sin(i*.7)+.09*sin(i*2.1))
                offset={.18:.07,.45:-.05,.53:.045,.78:-.055,.88:.06}.get(t,0)
                p+=(b-a)*((variation+offset)*relief)
                p.z+=sin(t*pi)*(.15*sin(i*.8)+.09*cos(i*.34))*relief
            course.append(p)
        courses.append(course)
    for band,(inner_ring,outer_ring) in enumerate(zip(courses,courses[1:])):
        verts=inner_ring+outer_ring
        faces=[];cols=[]
        for i in range(N):
            k=(i+1)%N
            pair=((i,N+i,N+k),(i,N+k,k)) if i%2 else ((i,N+i,k),(k,N+i,N+k))
            high=max(rings[5][i][2],rings[5][k][2])
            if j in (4,5) and high>3.1:
                tiers=("#ebdec1","#ebd2c1","#bc9971","#ebcdc1","#ebc1c1","#ebdec1")
                color=tiers[band if j==4 else 5-band]
            else:
                color=("#72beb2","#72beb2","#ebdec1",sand,sand,sand,sand,"#ebdec1","#71bbbb")[j]
            faces.extend(pair);cols.extend((color,color))
        terrain.add(verts,faces,cols)
floor_tree=BVHTree.FromPolygons(terrain.v,terrain.f,all_triangles=True)

def floor(x,y):
    p=floor_tree.ray_cast((x,y,35),(0,0,-1))[0]
    return p.z if p else -4.1

def band(deg,t):
    """Ponto (x,y) na faixa de terra, na direcao 'deg' vista da lagoa; t=0 margem da lagoa, t=1 borda do plato."""
    i=round(deg/360*N)%N
    r=band_in[i]+(band_out[i]-band_in[i])*t
    return LC[0]+r*cos(tau*i/N),LC[1]+r*sin(tau*i/N)

# Poucos cabecos, todos juntos no morro.
for deg,t,s in [(98,.30,2.3),(111,.26,2.0),(124,.36,2.4),(137,.42,1.8),(84,.40,1.6)]:
    x,y=band(deg,t)
    pebble(stone,(x,y,floor(x,y)-.34),(s,s*.72,s*.76),["#875e51","#bc8571","#ebcdc1","#ebdec1"],7,rng.random())


def palm(x,y,h,dx,dy,az):
    z=floor(x,y)-.12
    rings=[]
    for i in range(9):
        t=i/8
        r=h*(.043*(1-t)+.019*t)+(.11 if i==0 else 0)
        rings.append([(x+dx*t*t+r*cos(tau*k/7),y+dy*t*t+r*sin(tau*k/7),z+h*t) for k in range(7)])
    skin(trunks,rings,lambda j,i:("#926c5a","#bc9271","#bc9971")[j%3])
    for i in (3,6):
        p=V((x+dx*(i/8)**2,y+dy*(i/8)**2,z+h*i/8))
        pole(trunks,p-V((0,0,.09)),p+V((0,0,.03)),h*(.043-.024*i/8)+.042,"#876751")
    top=V((x+dx,y+dy,z+h))
    for i in range(9):
        a=az+tau*i/9+rng.uniform(-.15,.15)
        d=V((cos(a),sin(a),0));side=V((-sin(a),cos(a),0))
        length=h*rng.uniform(.46,.68)
        rise=(.22 if i%3 else .36)*length
        end_z=rng.uniform(-.32,.16)*length
        verts=[]; faces=[]; colors=[]
        for t,width in [(0,.03),(.24,.14),(.48,.175),(.64,.135),(.70,.071),(.74,.127),(.90,.067),(1,.004)]:
            axis=top+d*length*t+V((0,0,4*t*(1-t)*rise+end_z*t*t))
            w=width*length
            verts.extend([axis-side*w-V((0,0,w*.34)),axis,axis+side*w-V((0,0,w*.42))])
        lo,hi=[(jade,fern),("#3a7f46","#66ab40"),("#497a2d",lime)][i%3]
        for j in range(7):
            k=j*3
            faces.extend([(k,k+3,k+4,k+1),(k+1,k+4,k+5,k+2)])
            colors.extend([lo,hi])
        leaves.add(verts,faces,colors)
    for i in range(3):
        a=az+tau*i/3
        pebble(plants,top+V((.28*cos(a),.28*sin(a),-.32)),(.27,.27,.30),["#795328","#a87539"],5)

# Coqueiros em poucos grupos: crista do morro, canto da perola (leste) e os fundos das duas lojas.
for (x,y),h,dx,dy,az in [(band(95,.55),4.8,-1.3,.1,.4),(band(118,.60),5.6,1.3,-.4,1),(band(141,.50),4.2,.7,.6,.3),
                         ((25.2,11.6),6.5,1.8,-.8,1.4),((26.2,6.4),4.8,1.4,.32,.3),
                         ((-23.6,-15.2),6.1,-2,-.65,0),((-24.8,-11.2),4.8,-.4,.7,1),
                         ((24.2,-14.6),5.6,1.7,.65,.8),((-25.2,3.2),5.0,-1,1,.3)]:
    palm(x,y,h,dx,dy,az)


def agave(x,y,scale):
    z=floor(x,y)-.08
    for i in range(8):
        a=tau*i/8+rng.uniform(-.2,.2)
        d=V((cos(a),sin(a),0));side=V((-sin(a),cos(a),0))
        p=V((x,y,z)); s=scale*rng.uniform(.72,1.15)
        m=p+d*.45*s+V((0,0,.59*s))
        leaves.add([p,m-side*.22*s,m+V((0,0,.16*s)),m+side*.22*s,p+d*s+V((0,0,.86*s))],
                   [(0,1,2),(0,2,3),(1,4,2),(2,4,3)],[jade,fern,fern,lime])
for x,y in [(-22.6,-13.4),(26.6,9.2),(24.8,4.6),(-25.6,1.0),(25.4,-12.4),band(150,.30)]:
    agave(x,y,rng.uniform(.95,1.5))

# Trapiche largo (4 m) no eixo da praca; a palafita fica num braco a oeste, fora do caminho.
PX=0.0
planks=(wood,"#bc9271","#bc9971","#a86b39")
def pier_z(y):
    return max(.64,min(1.35,floor(PX,y)+.07))
for i in range(33):
    y=-38.755+i*.49
    board(deck,PX,y,pier_z(y)-.13,4.0,.485,.26,planks[(i*7)%4],rng.uniform(-.008,.008))
for y in (-38.5,-35.0,-31.5,-28.2):
    for x in (PX-2.08,PX+2.08):
        pole(deck,(x,y,min(-.55,floor(x,y)-.25)),(x+.04,y,1.10),.17,dark)
        pole(hemp,(x+.04,y,.88),(x+.04,y,1.03),.19,cane)
hx,hy=-7.3,-31.2
hz=-.21                      # a plataforma da palafita fica rente ao trapiche (z .64)
for i in range(14):
    board(deck,PX-2.29-i*.58,hy-.65,.49,.575,4.85,.30,planks[i%4])
for x in (hx-2.55,hx+1,hx+3.9):
    for y in (hy-2.8,hy+1.55):
        pole(deck,(x,y,floor(x,y)-.25),(x,y,.52),.19,dark)


# Draw a sagging line through successive segments.
def line(batch,points,r,color,n=5):
    for a,b in zip(points,points[1:]):
        pole(batch,a,b,r,color,n=n)

def sag(a,b,dip,t):
    return V(a).lerp(V(b),t)-V((0,0,4*t*(1-t)*dip))

def rope(a,b,dip=.3,r=.045,color=cane):
    line(hemp,[sag(a,b,dip,k/5) for k in range(6)],r,color)

# Cabin with a cut-out doorway and an open, shuttered counter window.
# (hx,hy definidos acima, junto do trapiche)
for x in (hx-2.15,hx+2.15):
    for y in (hy-1.65,hy+1.65):
        pole(hut,(x,y,.77+hz),(x,y,3.92+hz),.16,dark)
for i in range(5):
    z=1.1+hz+i*.49
    for x in (hx-2.14,hx+2.14):
        board(hut,x,hy,z,.18,3.3,.49,planks[i%4])
    board(hut,hx,hy+1.63,z,4.35,.22,.49,planks[i%4])
    # One-metre doorway on the east of the facade.
    board(hut,hx+1.98,hy-1.64,z,.3,.19,.49,planks[i%4])
    if i<2 or i==4:
        board(hut,hx-.65,hy-1.64,z,3.00,.19,.49,planks[(i+1)%4])
    else:
        for xx in (hx-1.84,hx+.52):
            board(hut,xx,hy-1.64,z,.60,.19,.49,planks[(i+1)%4])
board(hut,hx-.63,hy-1.83,1.87+hz,2.2,.44,.12,cane)
for xx in (hx-1.82,hx+.57):
    for j in range(3):
        board(hut,xx,hy-1.82,2.04+hz+j*.21,.58,.15,.17,jade)
# Shingled hipped roofs: trapezoidal folded bundles, with staggered ragged eaves.
def thatch(x,y,z,w,d,h,leaf=False):
    ridge=max(.40,w/2-d*.56)
    corners=[V((x-w/2,y-d/2,z)),V((x+w/2,y-d/2,z)),V((x+w/2,y+d/2,z)),V((x-w/2,y+d/2,z))]
    left=V((x-ridge,y,z+h));right=V((x+ridge,y,z+h))
    tops=[(left,right),(right,right),(right,left),(left,left)]
    shades=(jade,fern,"#3a7f46","#66ab40") if leaf else ("#f0bb50","#f0a750","#fdc587","#ffdba1")
    for k in range(4):
        a,b=corners[k],corners[(k+1)%4]
        p,q=tops[k]
        roof.add([a,b,q,p] if p!=q else [a,b,p],[(0,1,2,3)] if p!=q else [(0,1,2)],shades[0])
        direction=(b-a).normalized()
        outward=V((direction.y,-direction.x,0))
        for row in range(3):
            low=row*.29
            high=min(.97,low+.39)
            count=max(3,round((a.lerp(p,low)-b.lerp(q,low)).length/(.68 if leaf else .50)))
            for i in range(count):
                t=(i+.05)/count; u=(i+.97)/count
                def at(f,r):
                    return a.lerp(b,f).lerp(p.lerp(q,f),r)
                lip=outward*(.08+.08*(2-row))+V((0,0,.085+row*.045))
                v0=at(t,low)+lip;v1=at(u,low)+lip
                mid=(v0+v1)/2+outward*.09-V((0,0,rng.uniform(.10,.24)))
                back=(at(t,high)+at(u,high))/2+V((0,0,.14+row*.045))
                roof.add([v0,mid,v1,at(u,high)+V((0,0,.09+row*.045)),back,at(t,high)+V((0,0,.09+row*.045))],
                         [(0,1,4,5),(1,2,3,4)],[shades[(i+row)%4],shades[(i+row+1)%4]])
    pole(roof,left-V((.22,0,-.12)),right+V((.22,0,.12)),.18,cane if leaf else straw)

thatch(hx,hy,3.45+hz,5.7,4.65,2.15)
# Lozenge-mesh fishing net, floats strung along its sagging headrope.
def net(a,b,depth):
    def point(i,j):
        t=i/8
        return sag(a,b,.32,t)-V((0,0,depth*j/4)) + V((0,-.09*sin(pi*t)*j,0))
    rope(a,b,.32,.058)
    for j in range(4):
        for i in range(j%2,9,2):
            for k in (i-1,i+1):
                if 0<=k<=8:
                    pole(hemp,point(i,j),point(k,j+1),.025,"#ebdec1",n=4)
    for i in (1,3,5,7):
        p=point(i,0)
        pebble(hemp,p,(.10,.10,.14),["#ffbea1","#f07b50"],6)
for xx in (hx-2.8,hx+1.9):
    pole(hut,(xx,hy-2.91,.60),(xx,hy-2.91,2.52+hz),.105,dark)
net((hx-2.8,hy-2.91,2.46+hz),(hx+1.9,hy-2.91,2.46+hz),1.05)

# Barraca de bambu do comprador de peixe (shop_1..8 + npc_2), no fundo da praca, de frente para o cais.
# Um unico piso de tabuas, numa cota so: corpo da barraca + 3.5 m de varanda livre diante do balcao
# (nada de degrau nem rampa encostados no balcao; a borda do piso fica 6 cm acima da areia plana).
sx,sy=0.0,-4.5
sz=P+.06
PORCH=3.2
y0,y1=sy-1.725-PORCH,sy+1.725
for i in range(13):
    d=(y1-y0)/13
    board(shop,sx+.03*sin(i*2.1),y0+d*(i+.5),sz-.20,9.3+.06*cos(i*1.3),d-.014,.40,planks[(i*3)%4],bevel=.03)
# Postes do teto FORA da largura do balcao, para nao haver quina na frente de quem vende.
for xx in (sx-4.22,sx+4.22):
    for yy in (sy-1.33,sy+1.34):
        pole(shop,(xx,yy,sz-.1),(xx,yy,sz+3.45),.14,cane)
        for h in (.55,1.26,2.28,3.15):
            pole(hemp,(xx,yy,sz+h),(xx,yy,sz+h+.09),.164,dark)
for xx in (sx-3.13,sx+3.13,sx):
    for yy in (sy-1.14,sy-.53):
        pole(shop,(xx,yy,sz),(xx,yy,sz+.98),.13,dark)
for i in range(3):
    board(shop,sx,sy-1.23+i*.30,sz+1.04,7.72,.30,.16,planks[i])
board(shop,sx,sy-1.28,sz+.50,7.39,.15,.92,jade)        # saia lisa do balcao, do piso ao tampo
for xx in (sx-2.65,sx-1.35,sx,sx+1.35,sx+2.65):
    # Ivory diamonds painted on the counter fascia.
    yy=sy-1.37;zz=sz+.57
    hemp.add([(xx-.20,yy,zz),(xx,yy,zz-.17),(xx+.20,yy,zz),(xx,yy,zz+.17)],[(0,1,2,3)],cream)
thatch(sx,sy,sz+2.79,9.4,3.88,1.30,True)
for i in range(8):
    mark("shop_"+str(i+1),sx+(i-3.5)*.95,sy-1.04,sz+1.12)
mark("npc_2",sx,sy+.38,sz,180)


# The wooden manta is folded in relief, with upturned wing tips and a striped back.
def ray_icon(batch,x,y,z,s):
    outline=[(0,1.02),(.36,.88),(.50,.48),(2.04,1.07),(1.36,.08),(.50,-.34),(.12,-.48),
             (0,-.53),(-.12,-.48),(-.50,-.34),(-1.36,.08),(-2.04,1.07),(-.50,.48),(-.36,.88)]
    rim=[(x+u*s,y+.07*abs(u)*s,z+v*s) for u,v in outline]
    front=(x,y-.40*s,z+.27*s)
    back=(x,y+.28*s,z+.32*s)
    n=len(rim);faces=[];cols=[]
    for i in range(n):
        j=(i+1)%n
        faces.extend([(i,n,j),(i,j,n+1)])
        cols.extend([("#bc9271",wood,dark,"#bc9971")[i%4],dark])
    batch.add(rim+[front,back],faces,cols)
    line(batch,[(x,y,z-.40*s),(x+.08*s,y,z-.95*s),(x+.41*s,y,z-1.47*s),(x+.55*s,y,z-1.64*s)],.066*s,dark)
    for sign in (-1,1):
        pebble(batch,(x+sign*.23*s,y-.29*s,z+.67*s),(.085*s,.065*s,.085*s),[cream],6)

tx,ty=7.3,-4.5
tz=floor(tx,ty)
pebble(carved,(tx,ty,tz+.10),(1.10,.75,.45),["#875e51","#bc9271"],8)
pole(carved,(tx,ty,tz+.2),(tx,ty,tz+3.27),.34,dark,.21)
for h in (.50,.75,1.42,1.69,2.15):
    pole(carved,(tx,ty,tz+h),(tx,ty,tz+h+.13),.34,cane)
ray_icon(carved,tx,ty-.1,tz+2.88,1.05)
for xx,yy in ((-2.95,-23.5),(2.95,-23.5)):       # duas tochas so, marcando a chegada do trapiche
    zz=max(.69,floor(xx,yy))
    pole(carved,(xx,yy,zz-.24),(xx,yy,zz+2.27),.11,wood,.16)
    pole(carved,(xx,yy,zz+1.94),(xx,yy,zz+2.43),.16,dark,.29)
    for h in (2.05,2.29):
        pole(hemp,(xx,yy,zz+h),(xx,yy,zz+h+.055),.26,cane)
    pole(lights,(xx,yy,zz+2.36),(xx+.10,yy,zz+2.93),.20,"#ffab00",.025)
    pole(lights,(xx,yy-.075,zz+2.39),(xx-.07,yy-.09,zz+2.75),.12,"#fff7a1",.02)

# Physical nameboard. Text geometry is exported with the same palette UVs.
gx,gy=4.5,-24.3
gz=floor(gx,gy)
for dx in (-.94,.94):
    pole(carved,(gx+dx,gy,gz-.25),(gx+dx,gy,gz+1.57),.105,dark)
board(carved,gx,gy,gz+1.38,2.82,.21,.70,jade)
def lettering():
    curve=bpy.data.curves.new("Letras entalhadas","FONT")
    curve.body="RECIFE CORAL"
    curve.align_x="CENTER";curve.align_y="CENTER"
    curve.size=.34;curve.resolution_u=2
    obj=bpy.data.objects.new("Inscricao do cais",curve)
    bpy.context.collection.objects.link(obj)
    obj.location=(gx,gy-.116,gz+1.38);obj.rotation_euler.x=pi/2
    bpy.context.view_layer.objects.active=obj
    obj.select_set(True)
    bpy.ops.object.convert(target="MESH")
    obj["htf_mat"]="default";obj["htf_col"]="none"
    H.set_color(obj,cream)
    obj.select_set(False)
lettering()

mark("sign",gx,gy,gz,180)
mark("player_spawn",PX,-24.6,pier_z(-24.6),0)
mark("boat_spawn",-5.6,-37.6,0,180)
mark("npc_main",6.7,-6.9,floor(6.7,-6.9),159)
mark("spawn_birds",0,4,20)
for i,(x,y) in enumerate([(-29.0,-6.5),(28.6,-4.0)],1):
    mark("spawn_beach_"+str(i),x,y,floor(x,y))
BOSS=(1,49)
for name,(x,y) in {"boss_area":BOSS,"mini_1":(-43,5),"mini_2":(41,-12),"fish_1":(4,7),
                   "fish_2":(36.5,-3),"fish_3":(-13,-35)}.items():
    mark(name,x,y,0)


# Radial fluting is built into each valve. Alternating ridges catch the light around the pearl.
def scallop(x,y,z,size,opening,heading,hero=False):
    side=V((cos(heading),sin(heading),0))
    fore=V((sin(heading),-cos(heading),0))
    hinge=V((x,y,z))
    def valve(tilt,upper):
        pts=[]; faces=[]; cols=[]
        span=24 if hero else 12
        for band,r in enumerate((.035,.28,.60,.84,1)):
            for k in range(span+1):
                a=-1.22+2.44*k/span
                flute=k%2
                reach=size*r*(1-.074*flute*r)
                lateral=sin(a)*reach
                dist=(.28+.91*cos(a))*reach
                bowl=(.24*sin(pi*r)-.08*r*r)*size
                height=(bowl if upper else -bowl)+.055*size*r*(1-flute)
                p=hinge+side*lateral+fore*(cos(tilt)*dist-sin(tilt)*height)
                pts.append(p+V((0,0,sin(tilt)*dist+cos(tilt)*height)))
        for b in range(4):
            for k in range(span):
                i=b*(span+1)+k; j=i+span+1
                faces.append((i,i+1,j+1,j))
                if upper:
                    colors=(("#ebc1d0","#ffa1c8"),("#ffa1c8","#ffa1a1"),("#ffbea1","#ffa1c8"),("#ffe8a1","#ffbea1"))
                else:
                    colors=(("#bc7196","#ffa1c8"),("#ebc1d0","#ffa1c8"),("#ffa1a1","#ffbea1"),("#ffe8a1","#ffbea1"))
                cols.append(colors[b][k%2])
        # Offset reverse side and provide a pink lip with a thickness visible edge-on.
        edge=[0,span]+[(b+1)*(span+1)-1 for b in range(1,5)]+list(range(5*(span+1)-2,4*(span+1)-1,-1))+[3*(span+1),2*(span+1),span+1]
        off=-fore*.105*size if upper else V((0,0,-.105*size))
        count=len(pts)
        back=[pts[i]+off for i in edge]
        hub=sum(back,V((0,0,0)))/len(back)+off
        for j,a in enumerate(edge):
            k=(j+1)%len(edge)
            faces.extend([(a,edge[k],count+k,count+j),(count+j,count+k,count+len(back))])
            cols.extend(["#ffdba1","#bc7196" if a%2 else "#ebc1c1"])
        if not upper:
            faces=[tuple(reversed(f)) for f in faces]
        shells.add(pts+back+[hub],faces,cols)
    valve(.12,False)
    valve(opening,True)
    if hero:
        p=hinge+fore*(size*.62)+V((0,0,size*.28))
        pebble(lights,p,(size*.29,)*3,["#71bbbb","#a1e5ff","#c5efe0","#ffffff"],10)
        mark("deco_pearl",*p)
scallop(22.8,9.0,floor(22.8,9.0)+.12,3.05,1.30,-pi/2,True)      # concha da perola, aberta para a lagoa
scallop(26.6,-10.6,floor(26.6,-10.6)+.12,1.22,.49,.70)


pink=("#aa396d","#f0508c","#ffa1c8")
orange=("#a85739","#f07b50","#ffcba1")
violet=("#7639aa","#aa71bc","#dca1ff")
gold=("#a87539","#f0bb50","#fff7a1")
aqua=("#287a6c","#39ab98","#50f0d8")

def antler(x,y,z,h,colors,az,glowing=False):
    """Stout, forked Acropora with contrasting terminal growth."""
    origin=V((x,y,z))
    for i in range(3):
        a=az+i*tau/3
        d=V((cos(a),sin(a),0));v=V((-sin(a),cos(a),0))
        t=h*rng.uniform(.74,1.05)
        root=origin+d*.08*t
        elbow=root+d*.30*t+V((0,0,.27*t))
        fork=elbow+d*.18*t+V((0,0,.28*t))
        pole(coral,root,elbow,.132*t,colors[0],.105*t,n=5)
        pole(coral,elbow,fork,.115*t,colors[1],.091*t,n=5)
        for sign in (-1,1):
            knuckle=fork+v*(.16*t*sign)+d*.10*t+V((0,0,.16*t))
            end=knuckle+v*(.045*t*sign)+V((0,0,.22*t))
            pole(coral,fork,knuckle,.086*t,colors[1],.072*t,n=5)
            pole(lights if glowing else coral,knuckle,end,.076*t,colors[2],.040*t,n=5)

def fan(x,y,z,h,col,az):
    """Open lattice with diverging radial ribs and staggered crossbars."""
    origin=V((x,y,z))
    side=V((cos(az),sin(az),0)); bend=V((-sin(az),cos(az),0))
    def pos(i,r):
        a=(i-3)*.334
        length=h*(1+.055*cos(i*2.3))
        return origin+side*(sin(a)*r*length*.92)+bend*(.14*r*r*h*cos(i*.6))+V((0,0,cos(a*.80)*r*length))
    for i in range(7):
        p=origin
        for j,r in enumerate((.34,.65,1)):
            tip=pos(i,r)
            pole(coral,p,tip,h*(.055-.008*j),col[min(j,2)],h*(.048-.008*j),n=4)
            p=tip
        if i<6:
            for r in (.48,.78):
                p=pos(i,r)
                q=pos(i+1,r+.05*(-1)**i)
                pole(coral,p,q,.028*h,col[1],n=4)

def brain(x,y,z,s,cols,az):
    # Meandering raised ridges follow the convex head.
    pebble(brains,(x,y,z+.30*s),(s,.78*s,.60*s),[cols[0],cols[1],cols[1],cols[1]],9,az)
    for lane in (-.49,0,.49):
        pts=[]
        for i in range(6):
            u=(i/5-.5)*1.34
            v=lane+.085*sin(i*1.62+lane*4)
            zz=.30+.60*math.sqrt(max(0,1-u*u-v*v))
            pts.append((x+s*(u*cos(az)-v*.78*sin(az)),y+s*(u*sin(az)+v*.78*cos(az)),z+zz*s))
        ribbon=[]
        for i,point in enumerate(pts):
            p=V(point)
            tangent=(V(pts[min(len(pts)-1,i+1)])-V(pts[max(0,i-1)])).normalized()
            side=V((-tangent.y,tangent.x,0))*.058*s
            ribbon.extend([p-side,p+V((0,0,.057*s)),p+side])
        faces=[]
        for j in range(len(pts)-1):
            k=j*3
            faces.extend([(k,k+3,k+4,k+1),(k+1,k+4,k+5,k+2)])
        brains.add(ribbon,faces,cols[2])

# Quatro jardins de coral (dois macicos cada), todos NA AGUA: fora de qualquer caminho.
gardens=[(-33.0,-6.2,2.5,pink),(-34.3,-2.4,2.0,orange),          # praia oeste
         (31.4,-14.2,2.6,violet),(33.3,-10.6,2.0,gold),           # praia sudeste
         (1.2,12.4,1.6,orange),(5.6,13.1,1.5,violet),              # lagoa, ao pe do morro
         (31.2,13.4,2.4,pink),(32.8,9.6,2.0,orange)]               # ponta da perola

for i,(x,y,s,col) in enumerate(gardens):
    z=max(-.65,floor(x,y))-.12
    base=floor(x,y)
    if base<z:
        pebble(stone,(x,y,(z+base)/2),(s*.65,s*.50,(z-base)*.7+.25),["#875e51","#bc9271"],7,i)
    if i%3==1:
        fan(x,y,z,s*1.21,col,i*.42)
    else:
        antler(x,y,z,s,col,i*.78)
    bx=x+1.35*cos(i+.8);by=y+1.35*sin(i+.8)
    brain(bx,by,max(-.50,floor(bx,by)),s*.47,[gold,violet,orange,pink][i%4],i*.60)
for x,y in ((3.4,11.2),(33.0,-13.0)):
    antler(x,y,max(-.58,floor(x,y)),1.15,aqua,.6,True)

# The arena is the intentional offshore exception to the island's 32 m footprint.
pillars=Batch("Circulo submerso da Jamanta","level","mesh")
for i,h in enumerate((2.25,1.05,3.7,2.35,1.25,3.0,1.8,2.75,1.20)):
    a=tau*i/9+.17
    x,y=BOSS[0]+6.8*cos(a),BOSS[1]+5.9*sin(a)
    n=7; rad=rng.uniform(.69,1.07)
    section=[]
    for k,(z,r) in enumerate(((-5,1.38),(-.25,1.07),(.52,.91),(h*.67,.96),(h,.74))):
        section.append([(x+.22*k/4+rad*r*cos(tau*j/n+a),y+rad*r*sin(tau*j/n+a),
                         z+(.40*sin(j*2.7+a) if k==4 else .08*cos(j*1.3))) for j in range(n)])
    skin(pillars,section,lambda k,j:("#875e51","#bc8571","#bc7196","#ffa1a1")[k],top="#ffbea1")
    if i in (2,5,7):
        fan(x+.32,y,h-.1,.84,violet if i==2 else pink,a)

# Barrel-shaped net floats tied to the dock.
for i in range(2):
    x,y=PX-2.33,-33.0+i*.8
    rope((x+.26,y,1.02),(x,y-.09,.32),.04,.032)
    pebble(hemp,(x,y,.30),(.19,.19,.32),["#f07b50","#f07b50",cream,"#f07b50"],7)


# ---- Pontos de venda no padrao do jogo (BRIEF_lojas.md)
import os
sys.path.insert(0, str(Path(__file__).resolve().parent))
import lojas_kit
K = lojas_kit.Kit(floor, lojas_kit.THEMES["recife"])
# LOJAS-BEGIN
if os.environ.get("HTF_PLAN"):
    lojas_kit.ascii_map(floor,-30,30,-26,26)
ZD=P+.06        # todos os pisos de loja na mesma cota: 6 cm acima da areia plana, sem rampas nem degraus
# predios vanilla clonados pelo plugin (GunShop 9x9, Shop 11x9): piso = predio + 1 m; em volta, areia plana
# (zona livre de 14 x 12 m ou mais) e a frente virada para a praca.
K.pad("bld_gunshop",-15.0,-12.0,90,9,9,margin=1.0,ramps="",z=ZD)     # oeste da praca, frente para leste
K.pad("bld_shop",15.0,-12.0,-90,11,9,margin=1.0,ramps="",z=ZD)       # leste da praca, frente para oeste
# balcoes do kit: 'apron' estende o piso na frente ate dar >= 3 m livres diante do balcao, numa cota so
K.bait_stall(-6.2,-20.5,90,apron=2.6,ramps="",z=ZD)     # a esquerda de quem chega do trapiche
K.grill(5.5,-20.8,-90)                                   # a direita de quem chega
K.armory(-19.0,-1.0,90,apron=2.0,ramps="",z=ZD)         # lobo oeste, ao norte da armaria vanilla
K.store(20.5,-1.0,-90,apron=2.6,ramps="",z=ZD)          # lobo leste, ao norte da loja vanilla
K.motor_dock(PX+3.2,-34.5,-90,.64)                       # colada no lado leste do trapiche

def casino_pavilion(cx,cy,yaw):
    """Cassino no chao: piso de tabuas 9 x 9 m todo livre e plano. So ha postes nos cantos e um toldo de
    folhas no fundo (por tras do crupie). 'roulette' no centro, NA COTA DO PISO; 'npc_3' a 1.55 m, por dentro."""
    T=K.T
    F=K.site(cx,cy,yaw,9.0,9.0,ramps="",z=ZD)
    K._canopy(F,-4.6,4.6,1.95,4.6,2.75,.75)                     # toldo so na faixa do fundo (fora dos 8 x 8)
    K.box("solid",F,(0,4.32,1.80),(2.6,.1,1.3),T["planks"][0])   # painel dos dados
    K.sign(F,0,4.26,1.80,"dice",1.7,1.15)
    for sgn in (-1,1):                                          # dois postes de lanterna na entrada
        x,y=sgn*4.3,-4.3
        K.post(F,x,y,0,2.9)
        K.cyl("glow",F,(x,y,2.92),(x,y,3.18),.11,T["glow"],r2=.13,top=T["glow2"])
        K.cyl("deco",F,(x,y,3.18),(x,y,3.30),.15,T["metal"],r2=.03)
    m=8                                                         # uma unica guirlanda, na entrada
    pts=[(-4.3+8.6*i/m,-4.3,2.86-1.5*(i/m)*(1-i/m)) for i in range(m+1)]
    for k,(p,q) in enumerate(zip(pts,pts[1:])):
        K.cyl("deco",F,p,q,.018,T["band"],n=3,caps="")
        mid=((p[0]+q[0])/2,(p[1]+q[1])/2,(p[2]+q[2])/2-.34)
        K.face("cloth",F,[p,q,mid],T["cloth"][k%len(T["cloth"])],toward=(0,-1,0),double=True)
    K.marker("roulette",F,(0,0,0))
    K.marker("npc_3",F,(0,1.55,0))
    K.proxies.append(("roulette",F,0,0))
    K._note(F,("roulette\nnpc_3",F((0,0,4.6))))
    return F
CASINO=casino_pavilion(-18.5,8.0,90)                     # lobo oeste, aberto para a lagoa (leste)
# LOJAS-END
K.finish()

for batch in list(parts.values()):
    if batch.f:
        batch.build()
bpy.context.view_layer.update()
model=H.export_model(str(ROOT/"assets/models/island_recife.htfm"))
tris=sum(len(p["t"])//3 for p in model["parts"])
assert tris<=31000 and len(model["parts"])<=120,(tris,len(model["parts"]))
assert floor(*marks["boat_spawn"][:2])<=-2
for i in range(1,4):
    assert floor(*marks["fish_"+str(i)][:2])<0
# Chao plano (cota P) nas zonas que precisam: 14 x 12 m por predio, 9 x 9 do cassino, praca e frente dos balcoes.
def flat(x0,x1,y0,y1,what):
    zs=[floor(x0+(x1-x0)*u/8,y0+(y1-y0)*v/8) for u in range(9) for v in range(9)]
    assert max(zs)-min(zs)<.02 and abs(zs[0]-P)<.02,(what,min(zs),max(zs))
flat(-21,-9,-19,-5,"bld_gunshop 12x14");flat(9,21,-19,-5,"bld_shop 12x14")
flat(-23,-14,3.5,12.5,"cassino 9x9");flat(-9,9,-19.5,-9.5,"praca 18x10")
flat(-4.7,4.7,-9.5,-2.7,"barraca de bambu");flat(-7.6,-2.2,-22.5,-18.5,"iscas")
flat(-21.2,-14.8,-3.8,1.8,"armaria");flat(16.5,21.9,-3.7,1.7,"mercadinho")
print(f"[recife] {tris} triangulos, {len(model['parts'])} objetos, {len(marks)+len(K.markers)} marcadores. "
      "Atol largo com plato plano, praca central, cassino no chao, palafita, santuario da jamanta, corais e perola.")
for name,(x,y,z) in marks.items():
    print(f"[recife] M {name:13s} pos=({x:7.2f},{y:7.2f},{z:5.2f})")


# Preview-only figures provide scale. The runtime places actual NPCs at the empties.
fig=Batch("_dbg Visitantes")
for i,name in enumerate(("player_spawn","npc_main","npc_2")):
    x,y,z=marks[name]
    for dx in (-.14,.14):
        pole(fig,(x+dx,y,z+.03),(x+dx,y,z+.57),.105,dark,n=6)
    pole(fig,(x,y,z+.48),(x,y,z+1.14),.265,(fern,"#f07b50","#50b6f0")[i],.21)
    pebble(fig,(x,y,z+1.37),(.22,.20,.24),["#bc8571","#fdc587"],8)
    if i!=1:
        pole(fig,(x,y,z+1.52),(x,y,z+1.57),.34,straw)
        pole(fig,(x,y,z+1.56),(x,y,z+1.72),.225,cane,.14)
fig.build()

# A depth-tinted sea for the two postcards. In game the sea is supplied by Unity.
# Use the actual bathymetry to blend the turquoise lagoon into the deeper ocean.
import numpy as np
def preview_sea():
    n=560; half=95
    uv=(np.arange(n)+.5)/n
    x,y=np.meshgrid((uv*2-1)*half,(uv*2-1)*half)
    depth=np.full((n,n),-4.2)
    for row,col in zip(*np.where((abs(x)<42)&(abs(y)<38))):
        depth[row,col]=floor(float(x[row,col]),float(y[row,col]))
    # Only submerged pixels show. Bilinear sampling softens the shallow shelf.
    dist=np.hypot(x,y)
    keys=[-7,-4,-2,-.85,.12]
    safe=depth-.09*np.sin(x*.8+np.sin(y*.44))-.07*np.cos(y*1.5+x*.35)
    safe-=np.maximum(dist-39,0)*.082

    hues=np.array([(50,127,153),(56,154,172),(72,190,189),(116,218,203),(163,231,210)])/255
    img=np.ones((n,n,4),dtype=np.float32)
    for k in range(3):
        img[:,:,k]=np.interp(safe,keys,hues[:,k])
    img[:,:,:3]+= (.007*np.sin(2.2*y+.7*np.sin(x*1.3))+.005*np.sin(y*.3+x*.5))[:,:,None]
    tex=bpy.data.images.new("_dbg Mar por profundidade",n,n)
    tex.pixels.foreach_set(np.ravel(img));tex.update()
    sea=Batch("_dbg Superficie do mar")
    sea.add([(-600,-600,0),(600,-600,0),(600,600,0),(-600,600,0)],[(0,1,2,3)],"#71bbbb")
    obj=sea.build()
    for loop in obj.data.loops:
        p=obj.data.vertices[loop.vertex_index].co
        obj.data.uv_layers.active.data[loop.index].uv=(.5+p.x/(2*half),.5+p.y/(2*half))
    m=bpy.data.materials.new("_dbg Agua");m.use_nodes=True
    nodes=m.node_tree.nodes
    it=nodes.new("ShaderNodeTexImage");it.image=tex;it.extension="EXTEND"
    m.node_tree.links.new(it.outputs["Color"],nodes["Principled BSDF"].inputs["Base Color"])
    nodes.active=it
    def apply_water(scene,*args):
        obj.data.materials.clear();obj.data.materials.append(m)
        scene.display.shading.show_shadows=False
        scene.display.shading.background_color=(.46,.74,.83)
        scene.world.color=(.46,.74,.83)
    bpy.app.handlers.render_pre.append(apply_water)
    return apply_water

water_handler=preview_sea()
# Tapered glints on the moving surface. Neighbouring strokes share the wind direction.
glints=Batch("_dbg Reflexos")
for i in range(1100):
    x=rng.uniform(-95,95);y=rng.uniform(-80,95)

    if floor(x,y)>-.12: continue
    length=rng.uniform(.20,1.2)*(1.2 if i%9==0 else 1)
    w=rng.uniform(.027,.095)
    glints.add([(x-length,y,.013),(x+.14*length,y-w,.013),(x+length,y+.02,.013),(x-.07*length,y+w,.013)],
               [(0,1,2,3)],"#72beb2" if i%4 else "#c1e3eb")
glints.build()
scene=bpy.context.scene
scene.display.shading.studio_light="paint.sl"
scene.display.shading.show_specular_highlight=False
scene.display.render_aa="16"
out=ROOT/"build/previews"
out.mkdir(exist_ok=True,parents=True)
H.render_preview(str(out/"island_recife_a.png"),target=(0,0,1.0),dist=132,elev=36,azim=-78,size=(1600,1000),lens=46,water=False)
H.render_preview(str(out/"island_recife_b.png"),target=(0.5,-12.5,2.0),dist=50,elev=17,azim=-83,size=(1600,1000),lens=34,water=False)
H.render_preview(str(out/"island_recife_topo.png"),target=(0,-3,0),dist=300,elev=89.9,azim=-90,size=(1600,1300),lens=118,water=False)
if os.environ.get("HTF_PLAN"):
    K.plan(str(out/"plan_recife.png"),center=(0,-3),span=92)
else:
    K.preview(str(out/"lojas_recife.png"),target=(0,-7,1),dist=104,elev=52,azim=-86,lens=40)
    for o in [o for o in bpy.data.objects if o.name.startswith("_dbg_label")]:
        bpy.data.objects.remove(o,do_unlink=True)
    H.render_preview(str(out/"island_recife_cassino.png"),target=(-17.5,7.5,1.3),dist=26,elev=27,azim=-24,size=(1600,1000),lens=34,water=False)
    H.render_preview(str(out/"island_recife_balcao.png"),target=(0,-7.5,1.2),dist=20,elev=24,azim=-62,size=(1600,1000),lens=34,water=False)
    if os.environ.get("HTF_CLOSE"):
        K.closeups("D:/tools/tmp","recife")
bpy.app.handlers.render_pre.remove(water_handler)
