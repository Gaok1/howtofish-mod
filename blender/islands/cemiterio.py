"""Cemitério de Navios · Blender 4.5, model and two in-engine-style previews."""
import math
import random
import sys
from pathlib import Path

import bpy
from mathutils import Euler, Vector
from mathutils.geometry import delaunay_2d_cdt
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "blender"))
import htflib as H

H.clear_scene()
rng = random.Random(1907)
sin, cos, pi = math.sin, math.cos, math.pi
V = Vector
WOOD = ["#794d28", "#875e51", "#a86b39", "#926c5a", "#876851"]
TAR, OAK, OCHRE = "#47322b", "#bc9271", "#c88741"
IRON, VERDIGRIS, TEAL = "#36434a", "#528880", "#235456"
GOLD, BONE, IVORY, SHADOW = "#f0bb50", "#ebdec1", "#ffefca", "#a59c87"
SLATE = ["#434752", "#434d52", "#454352", "#51576a"]
ASH = ["#616576", "#616f76", "#6d6177", "#637779"]


class Frame:
    def __init__(self, origin=(0, 0, 0), angles=(0, 0, 0)):
        self.origin = V(origin)
        self.rotation = Euler(tuple(math.radians(a) for a in angles)).to_matrix()

    def __call__(self, point):
        return self.origin + self.rotation @ V(point)


world = Frame()


class Part:
    """Build disconnected solids directly into one part with shared collider semantics."""
    def __init__(self, name, material="default", collider="none"):
        self.name, self.material, self.collider = name, material, collider
        self.vertices, self.faces, self.colors = [], [], []

    def add(self, verts, faces, colors, at=world):
        offset = len(self.vertices)
        self.vertices.extend(at(v) for v in verts)
        self.faces.extend(tuple(offset+i for i in face) for face in faces)
        self.colors.extend([colors]*len(faces) if isinstance(colors, str) else colors)

    def finish(self):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.vertices, [], self.faces)
        mesh.update()
        obj = H.new_obj(self.name, mesh, self.material, self.collider)
        H.paint(obj, lambda p, n, f: self.colors[f.index])
        return obj


def loft(part, rings, color, at=world, cap=None):
    rings = [[V(p) for p in ring] for ring in rings]
    n = len(rings[0])
    normal = (rings[0][1]-rings[0][0]).cross(rings[0][2]-rings[0][1])
    if normal.dot(sum(rings[-1], V((0,0,0)))-sum(rings[0], V((0,0,0)))) < 0:
        rings = [list(reversed(r)) for r in rings]
    faces = [tuple(reversed(range(n)))]
    colors = [cap or (color if isinstance(color, str) else color[0])]
    for j in range(len(rings)-1):
        for i in range(n):
            k = (i+1) % n
            faces.append((j*n+i, j*n+k, (j+1)*n+k, (j+1)*n+i))
            colors.append(color if isinstance(color, str) else color[(j*n+i) % len(color)])
    faces.append(tuple(range((len(rings)-1)*n, len(rings)*n)))
    colors.append(colors[0])
    part.add([p for r in rings for p in r], faces, colors, at)


def rod(part, a, b, r, color, at=world, end=None, sides=8):
    a, b = V(a), V(b)
    axis = (b-a).normalized()
    u = axis.cross(V((0,1,0)) if abs(axis.y)<.9 else V((1,0,0))).normalized()
    v = axis.cross(u)
    circ = [u*cos(i*2*pi/sides)+v*sin(i*2*pi/sides) for i in range(sides)]
    loft(part, [[p + q*rad for q in circ] for p, rad in [(a,r),(b,r if end is None else end)]], color, at)


def timber(part, a, b, width, depth, color, at=world):
    """Oriented rectangular timber, kept broadside-up wherever possible."""
    a, b = V(a), V(b)
    axis = (b-a).normalized()
    across = V((0,0,1)).cross(axis)
    if across.length < .01:
        across = V((1,0,0))
    across.normalize()
    up = axis.cross(across)
    corners = [across*x*width/2 + up*y*depth/2 for x,y in [(-1,-1),(1,-1),(1,1),(-1,1)]]
    loft(part, [[p+k for k in corners] for p in (a,b)], color, at)


def box(part, center, size, color, at=world, bevel=.05):
    x,y,z = center
    w,d,h = [q/2 for q in size]
    c = min(bevel,w*.4,d*.4,h*.55)
    rings = []
    if min(w,d,h)<.13:
        loft(part,[[(x+i*w,y+j*d,zz) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]]
                   for zz in (z-h,z+h)],color,at)
        return
    for zz, inset in [(z-h,0),(z+h-c,0),(z+h,c*.5)]:
        a,b = w-inset,d-inset
        rings.append([(x+i,y+j,zz) for i,j in
                      [(-a+c,-b),(a-c,-b),(a,-b+c),(a,b-c),(a-c,b),(-a+c,b),(-a,b-c),(-a,-b+c)]])
    loft(part,rings,color,at)


def ribbon(part, points, radii, color, at=world, sides=6):
    """Continuous bent spar in the XZ plane, with mitered joints."""
    pts = list(map(V, points))
    rings = []
    for i,p in enumerate(pts):
        direction = (pts[min(i+1,len(pts)-1)] - pts[max(i-1,0)]).normalized()
        normal = direction.cross(V((0,1,0))).normalized()
        side = normal.cross(direction)
        w,d = radii[i]
        rings.append([p+normal*w*cos(j*2*pi/sides)+side*d*sin(j*2*pi/sides) for j in range(sides)])
    loft(part,rings,color,at)


def plate(part, outline, thickness, color, at=world):
    loft(part,[outline, [V(v)+V(thickness) for v in outline]],color,at)


def line(part, points, radius, color, at=world):
    for a,b in zip(points,points[1:]):
        rod(part,a,b,radius,color,at,sides=5)


def terrain():
    ground = Part("Enseada de cinza", "level", "mesh")
    source = random.Random(88)
    planar = [V((0,0))]
    colorface = []
    depths = []
    # A vila ocupa as bordas do platô. A praça central fica no mesmo piso das lojas.
    depths.append(1.35)
    # The western headland shelters a long strand. The village sits on a
    # second shelf, with a broad natural ramp up the middle and two side trails.
    outline=[(40,0),(40,10),(36,18),(37,26),(28,30),(20,29),(13,34),
             (4,36),(-5,39),(-16,38),(-20,34),(-31,34),(-34,29),(-37,22),
             (-44,18),(-43,9),(-39,4),(-34,-2),(-32,-10),(-34,-20),
             (-29,-27),(-24,-29),(-17,-25),(-9,-24),(0,-26),(10,-25),
             (18,-23),(26,-18),(32,-16),(36,-11),(35,-5)]
    def smooth(t):
        t=max(0,min(1,t))
        return t*t*(3-2*t)
    for r,n in [(.18,1),(.31,1),(.44,2),(.53,2),(.62,3),(.71,3),(.8,3),
                (.88,3),(.94,3),(1,3),(1.09,3),(1.16,3)]:
        for i,(ax,ay) in enumerate(outline):
            bx,by=outline[(i+1)%len(outline)]
            for j in range(n):
                t=j/n
                x,y=(ax+(bx-ax)*t)*r,(ay+(by-ay)*t)*r
                if j or r<.8:
                    x+=source.uniform(-.45,.45)
                    y+=source.uniform(-.45,.45)
                # Flat sand in the fighting space, tide line below the quay.
                if abs(x)<3.1 and 8.4<y<16: continue
                street=smooth((abs(x)-3)/4)
                rise=2.35*(street*smooth((y-7+min(4,abs(x)*.22))/8)+(1-street)*max(0,min(1,(y-8.6)/7.2)))
                hill=0
                for u,v,w,d,h in [(-34,15,4,9,5.7),(-23,31,10,3,3.6),(2,29,9,6,3),
                                  (34,4,6,7,3.9),(-26,-18,5,4,1.5),(23,-6,6,4,1.1)]:
                    hill+=h*math.exp(-((x-u)/w)**2-((y-v)/d)**2)
                z=1.35+(rise+hill*max(street,smooth((y-16)/5)))*smooth((1-r)/.19)
                z-=1.45*smooth((r-.79)/.21)
                if y<0 and abs(x)<15 and y>=-19.5:
                    z=1.35
                if r>1: z=-3.4 if r<1.1 else -10
                planar.append(V((x,y)))
                depths.append(z)
    # Walkable lip under the first plank, gently tapering towards the arch.
    for y,z in [(-25.2,.42),(-24.5,.735),(-23.4,.98),(-21,1.35)]:
        for x in (-2,-1,0,1,2):
            planar.append(V((x,y)))
            depths.append(z)
    for i in range(17):
        for x in [-3,-2,-1,0,1,2,3]:
            planar.append(V((x,8.6+.45*i)))
            depths.append(1.35+2.35*i/16)
    xy,_,faces,original,_,_ = delaunay_2d_cdt(planar,[],[],0,.00001)
    verts=[(p.x,p.y,depths[ids[0]]) for p,ids in zip(xy,original)]
    for f in faces:
        x,y,h=sum((V(verts[k]) for k in f),V((0,0,0)))/3
        if h<-.40:
            color="#455456"
        elif h<.20:
            color="#616f76"
        elif h<.58:
            color="#bca371"
        elif y<6+1.9*sin(x*.29)+.9*cos(x*.56) and h<1.86:
            color=source.choice(["#ffdba1"]*18+["#ffdaa8"])
        elif abs(x-2*sin(y*.4))<3 or (10<y<14 and abs(x)<26):
            color=source.choice(["#bc9271","#aa8969","#bc9271"])
        elif h>4.5 or abs(x)>31:
            color=source.choice(ASH)
        else:
            color=source.choice(["#877961","#928572","#877961","#78785d"])
        colorface.append(color)
    ground.add(verts,faces,colorface)
    ground.finish()
    return BVHTree.FromPolygons(verts,faces,all_triangles=True)


surface = terrain()


def floor(x,y):
    hit = surface.ray_cast(V((x,y,25)),V((0,0,-1)))[0]
    return hit.z if hit else -4.2


basalt = Part("Basaltos fraturados", "level", "mesh")
def crag(x,y,z,rx,ry,h,dx=0,dy=0,n=7, light=False):
    angles = [2*pi*(i+rng.uniform(-.14,.14))/n for i in range(n)]
    shape = [rng.uniform(.79,1.15) for i in angles]
    rings = []
    for f,k in [(0,1),(.43,.94),(.85,.67),(1,.30)]:
        rings.append([(x+dx*f+rx*k*s*cos(a),y+dy*f+ry*k*s*sin(a),
                       z+h*(f+rng.uniform(-.07,.07))) for a,s in zip(angles,shape)])
    loft(basalt,rings,ASH if light else SLATE,cap=ASH[0] if light else SLATE[-1])


for x,y,rx,ry,h,dx in [(-7,9,4.2,4,6,-1),(5.5,10,4.4,4,6,1),(-2,12,5,4,6,0),
                         (-9,8,3.5,3,4,-1),(8.4,8,3.1,3,3.9,.7),(-5,4,3,3,2.5,-.5),
                         (5.4,4,2.4,2,2.7,1),(-8,13,2,2,4.2,-1),(7,14,2,2,4,1)]:
    y+=19
    crag(x,y,floor(x,y)-.8,rx,ry,h,dx)
for x,y,h in [(-25,-3,4.8),(-26,4,6),(-23,8,3.3),(23,3,5.5),(24,7,4),(25,-7,3.2),
              (-18,17,5.8),(-15,19,3.8),(17,18,5),(12,26,4),(-8,26,4),(-25,10,2.8)]:
    x,y=x*1.68,y*1.48
    crag(x,y,-1.7,1.7,1.55,h,.55,.25,n=5)
    crag(x+1.7,y-.7,-1.6,1.15,1,h*.72,.3,n=5)


def skull():
    skullrock = Part("A Vigia • crânio de basalto","level","mesh")
    spirits = Part("Fogo-fátuo nas órbitas","glow")
    # Construct the face around three negative contours so the orbital walls are real geometry.
    border = [(-2.7,4.1),(-3.1,5.35),(-4.65,5.9),(-5.45,7),(-5.15,8.2),(-5.72,9.7),
              (-5.25,11.3),(-4.1,12.65),(-2.35,13.5),(-.4,13.85),(1.85,13.65),
              (3.95,12.95),(5.05,11.6),(5.55,9.9),(5.15,8.3),(5.5,7.15),(4.5,5.9),
              (3.15,5.55),(2.8,4.2),(1.3,3.95),(-.9,4.05)]
    eye = [(.58,8.8),(1.25,9.23),(3.6,10.12),(4.33,9.88),(4.37,8.72),
           (3.73,7.78),(2.45,7.45),(1.15,7.83)]
    holes = [[(-x,z+.12) for x,z in eye],eye,[(-.9,6.48),(-.29,7.67),(.15,7.88),(.92,6.46),(.48,6.19),(-.08,6.39),(-.51,6.18)]]
    facepts, constraints, contours = [], [], []
    for contour in [border]+holes:
        first=len(facepts)
        ids=list(range(first,first+len(contour)))
        contours.append(ids)
        constraints.extend(zip(ids,ids[1:]+ids[:1]))
        facepts.extend(contour)
    facepts.extend([(-2.3,11.38),(.0,10.14),(1.9,11.55),(-3.3,6.65),(3.48,6.61),(.03,5.73)])
    verts,_,triangles,_,_,_ = delaunay_2d_cdt([V(v) for v in facepts],constraints,contours,0,.00001)
    def inside(x,z,loop):
        crossings = 0
        for (a,b),(c,d) in zip(loop,loop[1:]+loop[:1]):
            if (b>z)!=(d>z) and x < (c-a)*(z-b)/(d-b)+a:
                crossings+=1
        return crossings%2
    def front(x,z):
        return 3.25+.053*x*x+.088*(z-8.5)**2
    def surf(p):
        x,z=p
        return (x,front(x,z),z)
    skin = ["#879ba5","#878da5","#8c91a1","#879ba5","#8ca6aa"]
    for tri in triangles:
        x,z=sum((verts[i] for i in tri),V((0,0)))/len(tri)
        if inside(x,z,border) and not any(inside(x,z,l) for l in holes):
            skullrock.add([surf(verts[i]) for i in tri],[(0,1,2)],rng.choice(skin))
    edge = [V(surf(p)) for p in border]
    mid = [V((x*1.02,8.75,8.5+(z-8.5)*1.015)) for x,z in border]
    back = [V((x*.78,11.45,8.2+(z-8.5)*.82)) for x,z in border]
    for a,b in [(edge,mid),(mid,back)]:
        for i in range(len(a)):
            k=(i+1)%len(a)
            skullrock.add([a[i],b[i],b[k],a[k]],[(3,2,1,0)],rng.choice(["#616f76","#707789","#747981"]))
    skullrock.add(back,[tuple(range(len(back)))],SLATE[0])
    for j,loop in enumerate(holes):
        cx=sum(p[0] for p in loop)/len(loop)
        cz=sum(p[1] for p in loop)/len(loop)
        rim = [V(surf(p)) for p in loop]
        end = [V((cx+(x-cx)*.76,front(cx,cz)+1.55,cz+(z-cz)*.71)) for x,z in loop]
        for i in range(len(loop)):
            k=(i+1)%len(loop)
            wall=[rim[i],rim[k],end[k],end[i]]
            normal=(wall[1]-wall[0]).cross(wall[2]-wall[0])
            toward=V((cx,wall[0].y,cz))-wall[0]
            skullrock.add(wall,[(0,1,2,3) if normal.dot(toward)>0 else (3,2,1,0)],SLATE[i%len(SLATE)])
        order=tuple(range(len(end)))
        if (end[1]-end[0]).cross(end[2]-end[1]).y>0:
            order=order[::-1]
        skullrock.add(end,[order],"#1a232b")
        if j<2:
            sign = 1 if cx>0 else -1
            y=front(cx,cz)+1.31
            for w,h,depth,tint in [(.82,.46,0,"#39ab98"),(.47,.32,-.06,"#72fb8d"),(.13,.28,-.11,"#e3ffea")]:
                outline=[(cx-w,y+depth,cz-.04-sign*.13),(cx-.20,y+depth,cz+h),(cx+w,y+depth,cz+.05+sign*.13),(cx+.17,y+depth,cz-h)]
                plate(spirits,outline,(0,.025,0),tint)
    for i in range(6):
        x=(i-2.5)*.9
        foot=[3.65,3.81,3.56,3.47,3.97,3.6][i]
        points=[(x*1.025,4.03+.16*abs(x),foot),(x,3.9+.12*abs(x),4.23),(x*.96,4.5,5.43)]
        ribbon(skullrock,points,[(.31,.43),(.48,.59),(.50,.62)],rng.choice(skin))
    # A forked volcanic fissure follows the curvature of the forehead.
    for path in [[(-2.6,13.31),(-2.15,12.45),(-2.43,11.91),(-1.66,11.08)],
                 [(-2.43,11.91),(-3.1,11.82),(-3.45,11.4)],[(4.55,7.18),(4.02,6.82),(4.13,6.37)]]:
        for i,(a,b) in enumerate(zip(path,path[1:])):
            x,z=a
            poly=[surf((x-.07,z)),surf((x+.10,z)),surf((b[0]+.025,b[1])),surf((b[0]-.035,b[1]))]
            poly=[(u,v-.10,w) for u,v,w in poly]
            skullrock.add(poly,[(3,2,1,0)],"#515c69")
    for part in (skullrock,spirits):
        for point in part.vertices: point.y+=19; point.z+=2.35
        part.finish()


skull()


rigging = Part("Adriças e enfrechates")
canvas = Part("Velas puídas e galhardetes","windy")
fittings = Part("Ferragens dos navios")


def sag(part, a, b, drop, radius, color, at=world):
    a,b = V(a),V(b)
    line(part,[a.lerp(b,t)+V((0,0,-4*drop*t*(1-t))) for t in (0,.25,.5,.75,1)],radius,color,at)


def sail(at, base, width, height, shade, stripe):
    x,y,z=base
    n=11
    hem = [.82,.77,1.0,.62,.73,.49,.91,.68,.77,.94,.52,.64]
    def point(i,j):
        u = i/n
        v = (0,.26,.40,hem[i])[j]
        return (x+width*(u-.5)*(1-.22*v)+.17*v,
                y+.28*(u-.5)-.64*sin(pi*v)*sin(pi*u)+.14*v*cos(i),
                z-height*v+.46*(u-.5))
    for i in range(n):
        for j in range(3):
            if j==2 and i in (3,8):
                continue
            quad=[point(i,j),point(i+1,j),point(i+1,j+1),point(i,j+1)]
            if j==2 and i in (1,2,5,7,9,10):
                quad.pop(3)
            plate(canvas,quad,(0,.042,0),stripe if j==1 else shade[i%len(shade)],at)
    rod(fittings,(x-width*.54,y-.16,z-.22),(x+width*.54,y+.16,z+.25),.13,OAK,at,end=.09)


def wreck(name, at, scale=1, enterable=False, colors=None):
    hull=Part(name,"default","mesh")
    def ship(p):
        return at(V(p)*scale)
    xs=[-8,-6.5,-4.7,-2.8,-.8,1.2,3.2,5.05,6.75,8.25]
    widths=[1.85,2.55,2.82,3.03,3.05,2.98,2.7,2.22,1.26,.13]
    sheer=[.95,.58,.29,.10,0,.08,.27,.53,1.0,1.7]
    def shell(i,side,t,outer=0):
        return (xs[i],side*(widths[i]*(.23+.77*sin(t*pi*.49))+outer),
                -.67+3.7*t+sheer[i]*(t*.75+.25))
    for side in (-1,1):
        for i in range(len(xs)-1):
            for j in range(6):
                broken = (j>=3 and i in (3,4,6)) or (j==5 and i in (2,5))
                entrance = enterable and side==-1 and i in (4,5) and j>=1
                if broken or entrance:
                    continue
                low,high=j/6,(j+1)/6-.011
                sec=[]
                for k in (i,i+1):
                    sec.append([shell(k,side,low),shell(k,side,low,-.17),shell(k,side,high,-.17),shell(k,side,high)])
                tint = rng.choice(WOOD) if j!=4 else (colors or TEAL)
                loft(hull,sec,tint,ship)
            if i<=2 or i>=7:
                a,b=shell(i,side,1),shell(i+1,side,1)
                timber(hull,a,b,.31,.18,OAK,ship)
        for i in range(len(xs)):
            t = rng.uniform(.64,.93) if i in (3,4,5,6) else 1.035
            if enterable and side==-1 and i==5:
                t=.13
            pts = [shell(i,side,k,-.18) for k in (0,.29,min(.56,t*.9),t)] if t>.2 else [shell(i,side,0,-.18),shell(i,side,t,-.18)]
            for a,b in zip(pts,pts[1:]):
                timber(hull,a,b,.29,.32,TAR if i%3 else OAK,ship)
    # Walkable hold and a raised gallery at the unbroken stern.
    for i in range(21):
        x=-7.65+i*.68
        half=max(.3,min(1.85,1.85-(max(x-3,0)*.32)))
        timber(hull,(x,-half,.48),(x,half,.48),.69,.19,rng.choice(WOOD),ship)
    for i in range(6):
        z=.12+i*.58
        w=1.0+.15*i
        box(hull,(-7.93,0,z+.54),(.25,w*2,.56),rng.choice(WOOD),ship)
    for y in (-1.18,-.4,.4,1.18):
        box(hull,(-8.10,y,3.14),(.16,.65,.64),OAK,ship)
        box(hull,(-8.20,y,3.15),(.08,.47,.44),TEAL,ship)
    for z in (2.72,3.58):
        box(hull,(-8.17,0,z),(.32,3.9,.14),OCHRE,ship)
    rod(hull,(6.1,0,2.65),(9.9,.14,5.28),.23,OAK,ship,end=.09)
    mast=V((-2.25,.88,.4))
    peak=V((-3.43,1.12,10.35))
    rod(hull,mast,peak,.35,WOOD[0],ship,end=.18)
    for t in (.48,.84,.89):
        rod(fittings,mast.lerp(peak,t),mast.lerp(peak,t+.025),.29 if t<.5 else .24,TAR,ship)
    timber(hull,(-3.44,1.1,10.22),(-3.67,1.1,10.85),.16,.22,OAK,ship)
    sail(ship,(-3.18,1.02,8.89),7.0,4.1,
         ["#a85739","#aa5247","#a84a39"] if enterable else ["#528880","#52858a"],"#ebcdc1")
    for x,y,z in [(-7.1,-1.8,3.6),(6.85,.05,3.85),(4.4,2.1,2.7)]:
        sag(rigging,peak,(x,y,z),.46,.057,TAR,ship)
    # Rope ladder on the seaward side.
    top1,top2=peak+V((-.30,0,-.8)),peak+V((.3,0,-.8))
    low1,low2=V((-5.3,2.6,3.1)),V((-3.5,2.8,3.1))
    for a,b in [(low1,top1),(low2,top2)]:
        rod(rigging,a,b,.046,TAR,ship,sides=5)
    for i in range(1,10):
        t=i/11
        rod(rigging,low1.lerp(top1,t),low2.lerp(top2,t),.042,OAK,ship,sides=5)
    rod(hull,(3.65,.3,.35),(4.33,.3,5.18),.24,WOOD[0],ship,end=.14)
    if enterable:
        # Broken gangway rests on the beach and spans the surviving lower strake.
        for k in range(6):
            y=-1.7-k*.48
            z=.64-k*.035+.40*sin(k*pi/5)
            timber(hull,(1.23,y,z),(3.1,y,z),.49,.13,WOOD[k%5],ship)
        rod(hull,(-5.75,-.4,.38),(-5.75,-.4,2.76),.19,WOOD[0],ship)
        center=V((-5.75,-.61,2.62))
        outer=[center+V((cos(i*pi/4),0,sin(i*pi/4)))*.86 for i in range(8)]
        line(fittings,outer+[outer[0]],.11,OAK,ship)
        for p in outer:
            rod(fittings,center,center+(p-center)*1.25,.063,WOOD[2],ship,sides=5)
        rod(fittings,center,center+V((0,-.17,0)),.18,OCHRE,ship)
    hull.finish()


wreck("Santa Bruma • porão aberto",Frame((-36,-5,.54),(7,-6,50)),enterable=True)
wreck("Santa Luzia • casco alagado",Frame((30,31,.05),(-15,9,-24)),.86)


def arena():
    sea=Part("Destroços da arena do Megalodon","default","mesh")
    for x,y,h,lean in [(-10,27,6,-1.1),(4.4,29.4,4.9,1.35),(14,25,3.8,-.6)]:
        at=Frame((x,y+14,-1),(0,0,rng.uniform(-28,28)))
        rod(sea,(0,0,0),(lean,.4,h),.26,WOOD[0],at,end=.14)
        rod(sea,(lean-1.7,.28,h*.72-.4),(lean+1.4,.4,h*.72+.4),.11,OAK,at)
        sag(rigging,(lean,.4,h-.2),(-1.8,-.25,1),.24,.055,TAR,at)
        for j in range(3):
            timber(sea,(j*.78-2,-.3,-.2),(j*.78-1.7,-.1,1.7+j*.3),.22,.25,WOOD[j],at)
        timber(sea,(-2,-.21,.87),(.6,-.15,1.22),.19,.44,WOOD[2],at)
    sea.finish()


arena()


def jaw_gate():
    jaw=Part("Boca do Megalodon • arco fóssil","default","mesh")
    at=Frame((.1,-20.5,floor(.1,-20.5)),(0,-3,5))
    for side in (-1,1):
        outline=[(4.25,-.15,-.33),(4.65,-.22,.98),(4.42,-.06,2.12),(3.91,.15,3.59),
                 (2.95,.22,4.86),(1.7,.12,5.62),(.36,.02,5.84),(-.08,.0,5.72)]
        pts=[(side*x,y,z) for x,y,z in outline]
        sizes=[(.66,.72),(.79,.82),(.48,.57),(.45,.61),(.55,.61),(.49,.56),(.47,.53),(.34,.47)]
        ribbon(jaw,pts,sizes,["#bca371","#ebdec1","#c4ae86","#ebd4c1","#a59c87","#ebdec1"],at,8)
        # The shorter lower jawbones fork forward and leave a clear center passage.
        lower=[(side*4.52,.13,1.46),(side*3.98,-.53,.6),(side*3.27,-1.25,.31),(side*2.5,-1.8,.27)]
        ribbon(jaw,lower,[(.55,.66),(.46,.55),(.30,.43),(.14,.20)],SHADOW,at)
        def tooth(cx,cy,cz,dx,dz,w,d):
            root=V((cx,cy,cz))
            axis=V((dx,0,dz)).normalized()
            tang=V((-axis.z,0,axis.x))
            crown=[root-tang*w,root+V((0,-d,0)),root+tang*w,root+V((0,d,0))]
            tip=root+V((dx,-.14,dz))
            loft(jaw,[crown,[tip+(p-root)*.035 for p in crown]], [IVORY,"#ffffff",BONE,"#ffefca"],at)
        for k in range(9):
            # Arc-length interpolation carries the teeth along the underside of the maxilla.
            f=1.15+k*.67
            idx=int(f)
            mix=f-idx
            p=V(pts[idx]).lerp(V(pts[idx+1]),mix)
            inward=V((-side*(.87-.082*k),0,-(.14+.095*k))).normalized()
            p+=inward*.25
            size=1.13+.32*cos(k*1.45)
            tooth(p.x,p.y-.26,p.z,inward.x*size,inward.z*size,.39+.045*cos(k),.31)
        for k in range(3):
            tooth(side*(3.95-.49*k),-.66-.36*k,.52,-side*.16,.64-.07*k,.19,.15)
    # Diâmetro da mandíbula do modelo vivo (0,66 m x 9,5).
    jaw.vertices = [at.origin + (v-at.origin)*.58 for v in jaw.vertices]
    jaw.finish()


jaw_gate()


joinery=Part("Marcenaria do cais e da taverna","default","mesh")
cargo=Part("Tonéis, caixotes e tesouro","default","mesh")
metal=Part("Aros, fechaduras e cavilhas")
glass=Part("Lampadozes de contrabandista","glow")
market=Frame((14.5,20,3.68),(0,0,-8))
marks={}


def mark(name,p,yaw=0):
    marks[name]=V(p)
    H.marker(name,p,yaw)


def barrel(x,y,z,r,h,at=world):
    def ring(rad,level):
        return [(x+rad*cos(2*pi*i/10),y+rad*sin(2*pi*i/10),z+level*h) for i in range(10)]
    loft(cargo,[ring(r*k,t) for t,k in [(0,.82),(.12,.9),(.5,1),(.88,.9),(1,.82)]],
         [WOOD[i%5] for i in (0,1,2,3,0,1,4,2,1,4)],at,cap=OAK)
    for t in (.17,.77):
        loft(metal,[ring(.94*r,t),ring(.954*r,t+.065)],IRON,at)
    box(metal,(x+r*.25,y,z+h+.015),(r*.25,r*.24,.045),TAR,at)


def crate(x,y,z,s,at=world):
    box(cargo,(x,y,z+s*.5),(s,s,s),WOOD[1],at)
    for side in (-1,1):
        yy=y+side*.505*s
        for xx in (-.42,.42):
            box(metal,(x+xx*s,yy,z+s*.5),(.14*s,.09*s,s),OAK,at)
        for zz in (.10,.9):
            box(metal,(x,yy,z+s*zz),(s,.095*s,.14*s),WOOD[2],at)
        timber(metal,(x-.35*s,yy+side*.05,z+s*.19),(x+.35*s,yy+side*.05,z+s*.81),.095*s,.12*s,OAK,at)
    for xx in (-.4,.4):
        box(metal,(x+s*xx,y,z+s),(.13*s,s,.08*s),OAK,at)


def lantern(x,y,z,at=world):
    for level,rad,rad2,h in [(0,.26,.32,.11),(.11,.32,.26,.09),(.68,.32,.35,.12),(.80,.35,.12,.22)]:
        rod(metal,(x,y,z+level),(x,y,z+level+h),rad,IRON,at,end=rad2,sides=6)
    rod(glass,(x,y,z+.15),(x,y,z+.72),.26,"#e8ffa1",at,end=.29,sides=6)
    for i in range(4):
        a=pi/4+i*pi/2
        rod(metal,(x+.25*cos(a),y+.25*sin(a),z+.12),(x+.28*cos(a),y+.28*sin(a),z+.73),.032,TAR,at,sides=4)
    rod(metal,(x,y,z+1),(x,y,z+1.28),.055,OCHRE,at)


def pirate_flag(at):
    flag=Part("Pavilhão pirata • caveira e tíbias","windy")
    def cloth(u,v,off=0):
        return (.05+3.72*u,-.2*sin(2*pi*u)-.22*u+off,7.98-.21*u+.12*sin(pi*2*u)+1.96*(v-.5))
    for i in range(8):
        u=i/8
        outer=1 if i<7 else 1.02
        corners=[cloth(u,0),cloth((i+1)/8,0),cloth((i+1)/8,outer),cloth(u,1)]
        if i==7:
            corners.insert(2,cloth(.90,.45))
        plate(flag,corners,(0,.04,0),"#29313b",at)
    def motif(points,col,layer):
        poly=[cloth(u,v,layer) for u,v in points]
        plate(flag,poly,(0,.015,0),col,at)
    for a,b in [((.30,.19),(.65,.45)),((.32,.46),(.63,.19))]:
        du,dv=b[0]-a[0],b[1]-a[1]
        motif([(a[0]-.008,a[1]+.027),(b[0]-.008,b[1]+.027),(b[0]+.008,b[1]-.027),(a[0]+.008,a[1]-.027)],BONE,-.16)
    motif([(.36,.67),(.39,.76),(.49,.81),(.57,.77),(.61,.68),(.60,.55),(.55,.51),(.54,.44),
           (.44,.43),(.43,.50),(.38,.53)],IVORY,-.19)
    for u in (.425,.54):
        motif([(u-.031,.65),(u+.03,.64),(u+.023,.574),(u-.027,.58)],TAR,-.22)
    flag.finish()


def tavern():
    roof=Part("Taverna da Quilha • casco emborcado","default","mesh")
    at=market
    stations=[(-6.1,.32,4.51),(-5.3,1.48,4.22),(-3.65,2.21,4.04),(-1,2.5,3.90),
              (1.6,2.47,3.91),(3.8,2.07,4.06),(5.38,1.13,4.28),(6.34,.12,4.66)]
    def skin(k,side,t,offset=0):
        x,w,base=stations[k]
        return (x,side*(w*(1-t**1.64)+offset),base+(1.24+.52*w)*(1-(1-t)**1.42))
    for side in (-1,1):
        for k in range(len(stations)-1):
            for j,tint in enumerate([OAK,TEAL,"#287a6c","#528880","#526e70"]):
                t=j/5
                loft(roof,[[skin(i,side,t),skin(i,side,t,-.11),skin(i,side,t+.198,-.11),skin(i,side,t+.198)]
                           for i in (k,k+1)],tint,at)
            timber(roof,skin(k,side,.08,.03),skin(k+1,side,.08,.03),.13,.13,OCHRE,at)
            if k in (1,2,4,5):
                pts=[skin(k,side,t,.046) for t in (0,.27,.57,.83,.99)]
                line(metal,pts,.08,"#394d50",at)
        for x in (-3.92,3.90):
            y=side*1.62
            rod(joinery,(x,y,-.7),(x+.08,y+.09,4.25),.24,WOOD[0],at,end=.18)
            timber(joinery,(x,y,2.65),(x-(.85 if x>0 else -.85),y,4.08),.22,.22,OAK,at)
    for k in range(len(stations)-1):
        timber(roof,skin(k,1,1),skin(k+1,1,1),.28,.19,WOOD[2],at)
    rod(joinery,(-.05,.2,5.82),(0,0,9.27),.11,WOOD[0],at,end=.075)
    pirate_flag(at)
    for x in (-3.6,0,3.6):
        barrel(x,-1.7,-.26,.58,1.28,at)
    for j in range(3):
        box(joinery,(0,-2.07+j*.35,1.08),(8.65,.36,.20),[OAK,WOOD[2],OAK][j],at)
    for i in range(8):
        mark("shop_"+str(i+1),at(((i-3.5)*1.05,-1.91,1.18)),-172)
    for x in (-4.38,4.38):
        rod(metal,(x,-1.85,3.42),(x,-1.85,4.2),.05,TAR,at,sides=5)
        lantern(x,-1.85,2.34,at)
    # Hanging public-house sign with a golden fish weather vane.
    box(joinery,(0,-2.54,3.33),(2.55,.22,.95),TAR,at,bevel=.15)
    for x in (-.91,.91):
        rod(metal,(x,-2.53,3.72),(x,-2.49,4.12),.049,OCHRE,at)
    plate(metal,[(-.75,-2.68,3.32),(-.37,-2.68,3.55),(.25,-2.68,3.52),
                 (.55,-2.68,3.34),(.24,-2.68,3.14),(-.36,-2.68,3.16)],(0,.05,0),GOLD,at)
    plate(metal,[(.45,-2.69,3.34),(.93,-2.69,3.58),(.87,-2.69,3.08)],(0,.05,0),GOLD,at)
    rod(metal,(-.35,-2.73,3.39),(-.35,-2.68,3.39),.067,TAR,at,sides=6)
    for x in (-3.9,-2.55,2.4,3.78):
        box(joinery,(x,1.47,1.43),(1.33,.19,2.9),rng.choice(WOOD),at)
    box(joinery,(0,1.35,1.3),(6.25,.58,.16),WOOD[0],at)
    for i in range(9):
        x=-2.86+.70*i
        bottle(x,1.29,1.39,.65+rng.random()*.23,at)
    npc=at((.56,-.04,0))
    mark("npc_2",(npc.x,npc.y,floor(npc.x,npc.y)),-172)
    roof.finish()


def bottle(x,y,z,h,at=world):
    r=h*.20
    rings=[[(x+r*k*cos(i*pi/3),y+r*k*sin(i*pi/3),z+h*t) for i in range(6)]
           for k,t in [(.82,0),(1,.1),(1,.52),(.44,.69),(.44,.94),(.54,.97),(.54,1)]]
    loft(metal,rings,rng.choice([TEAL,"#3a7f46","#517287"]),at)
    rod(metal,(x,y,z+h),(x,y,z+h*1.06),r*.38,OAK,at,sides=6)


tavern()
mark("boss_area",(0,-4.5,floor(0,-4.5)))


def dock():
    x=.1
    for i in range(26):
        y=-24.72-i*.50
        top=.63+.13*max(0,1-i/5)
        w=3.05+rng.uniform(-.10,.10)
        timber(joinery,(x-w/2,y,top-.1),(x+w/2,y+rng.uniform(-.045,.045),top-.1),
               .492,.20,rng.choice([WOOD[2],WOOD[4],OAK,WOOD[3]]))
    for side in (-1,1):
        xx=x+side*1.36
        timber(joinery,(xx,-24.6,.30),(xx,-37.3,.30),.23,.33,TAR)
        for i,y in enumerate((-25.25,-28.1,-31.55,-34.45,-37.12)):
            top=.99+(i%2)*.12
            rod(joinery,(xx,y,-4.35),(xx,y,top),.16,WOOD[0],end=.18)
            for z in (top-.23,top-.15):
                rod(metal,(xx,y,z),(xx,y,z+.06),.19,SHADOW,sides=8)
            if side==-1 and i in (1,2):
                sag(rigging,(xx,y,top-.12),(xx,(-31.55 if i==1 else -34.45),.94),.21,.064,OAK)
    x,y=-1.55,-28.1
    rod(joinery,(x,y,-1),(x,y,2.73),.16,WOOD[0],end=.11)
    rod(joinery,(x-.51,y,2.71),(x+.18,y,2.71),.10,OAK)
    lantern(x-.43,y,1.44)
    mark("player_spawn",(.1,-25.72,.708),0)
    mark("boat_spawn",(4.0,-35.8,0),180)
    mark("sign",(2.92,-24.15,floor(2.92,-24.15)),180)


dock()


def treasure():
    x,y=-6.8,17.6
    z=floor(x,y)
    at=Frame((x,y,z),(0,0,11))
    box(cargo,(0,0,.45),(2.18,1.36,.9),WOOD[0],at,bevel=.12)
    profile=[(-.71,.86),(-.66,1.10),(-.40,1.37),(0,1.48),(.41,1.38),(.67,1.10),(.71,.86)]
    def end(xx):
        return [(xx,yy,zz) for yy,zz in profile]
    loft(cargo,[end(-1.11),end(1.11)],WOOD[2],at)
    for xx in (-.78,.78):
        for a,b in zip(profile,profile[1:]):
            timber(metal,(xx,a[0],a[1]+.04),(xx,b[0],b[1]+.04),.17,.095,OCHRE,at)
        box(metal,(xx,-.68,.47),(.18,.10,.86),OCHRE,at)
    box(metal,(0,-.72,.85),(2.19,.10,.105),OCHRE,at)
    box(metal,(0,-.81,.82),(.36,.15,.37),GOLD,at)
    box(metal,(0,-.90,.82),(.08,.02,.16),TAR,at)
    mark("chest",(x,y,z),-169)


treasure()
for x,y,s in [(20,14,.9),(21,15,1.12),(-26,12,1.05),(19,-10,.87),(-9,-21,.82)]:
    crate(0,0,0,s,Frame((x,y,floor(x,y)),(0,0,rng.uniform(-28,28))))
for x,y,h in [(22,14,1.23),(21,13,1.35),(-28,12,1.35),(-10,-21,1.05)]:
    barrel(x,y,floor(x,y)-.04,h*.43,h)
bottle(-10,-21,floor(-10,-21)+1.01,.5)


relics=Part("Âncoras, canhões e sepulturas","default","mesh")
bones=Part("Espinhas e ossadas na praia")

def anchor(x,y,s,angle,tilt):
    at=Frame((x,y,floor(x,y)+.05),(tilt,-14,angle))
    def local(p):
        return at(V(p)*s)
    rod(relics,(0,0,.22),(0,0,2.9),.16,IRON,local,end=.125)
    timber(relics,(-.97,0,2.31),(.97,0,2.31),.25,.22,WOOD[0],local)
    for side in (-1,1):
        pts=[(0,0,.28),(side*.53,0,.36),(side*.91,0,.66),(side*1.19,0,1.04)]
        ribbon(relics,pts,[(.16,.19),(.15,.17),(.13,.16),(.10,.14)],IRON,local)
        plate(relics,[(side*.78,-.12,1.04),(side*1.36,-.12,1.48),(side*1.36,-.12,.78)],(0,.24,0),VERDIGRIS,local)
    pts=[(.265*cos(i*pi/4),0,3.04+.265*sin(i*pi/4)) for i in range(9)]
    line(relics,pts,.09,IRON,local)


def cannon(x,y,yaw):
    at=Frame((x,y,floor(x,y)),(0,0,yaw))
    for yy in (-.45,.45):
        box(relics,(-.1,yy,.60),(1.94,.21,.53),WOOD[0],at)
        for xx in (-.73,.56):
            rod(relics,(xx,yy*.95,.33),(xx,yy*1.48,.33),.33,WOOD[3],at)
            rod(metal,(xx,yy*1.48,.33),(xx,yy*1.58,.33),.10,IRON,at)
    a,b=V((-1.04,0,.99)),V((1.42,0,1.42))
    rod(relics,a,b,.42,IRON,at,end=.34,sides=10)
    for t,rad in [(0,.46),(.30,.43),(.89,.38)]:
        rod(metal,a.lerp(b,t),a.lerp(b,t+.09),rad,"#52646a",at,sides=10)
    rod(metal,b,b+(b-a).normalized()*.025,.24,"#171b22",at,sides=10)


anchor(6,-21,1.13,-17,-24)
anchor(-17,-13,.99,46,-48)
cannon(-28,17,-119)
cannon(31,11,-49)


def skeleton():
    x,y=-25,-15
    at=Frame((x,y,floor(x,y)+.21),(0,0,-28))
    def spine(x):
        return .23*sin(x*.7),.16+.09*cos(.6*x)
    for i in range(11):
        xx=-2.66+i*.48
        yy,zz=spine(xx)
        rod(bones,(xx-.27,yy,zz),(xx+.26,yy+.05,zz+.01),.13,BONE,at,end=.11,sides=6)
        rod(bones,(xx-.12,yy,zz),(xx+.13,yy,zz),.22,SHADOW,at,end=.19,sides=6)
        spread=.34+1.04*sin((i+1)*pi/12)**.78
        for side in (-1,1):
            pts=[(xx,yy,zz),(xx+.09,yy+side*.36*spread,zz+.15),
                 (xx+.37,yy+side*.81*spread,zz+.15),(xx+.56,yy+side*spread,zz-.04)]
            for k in range(3):
                rod(bones,pts[k],pts[k+1],.13-.025*k,BONE,at,end=.105-.028*k,sides=4)
    for side in (-1,1):
        plate(bones,[(2.32,0,.17),(3.32,side*.93,.20),(3.04,side*.24,.25),(3.27,0,.20)],(0,0,.10),SHADOW,at)
        jaw=[(-2.63,side*.29,.30),(-3.26,side*.73,.56),(-3.96,side*.50,.48),(-4.42,side*.11,.12)]
        for a,b in zip(jaw,jaw[1:]):
            rod(bones,a,b,.18,BONE,at,end=.14,sides=5)
        rod(bones,(-3.97,side*.49,.48),(-3.85,0,.70),.16,BONE,at)
        rod(bones,(-3.25,side*.72,.56),(-3.35,0,.72),.18,BONE,at)
    for j in range(7):
        x,y=rng.choice([(-18,-11),(19,-10),(-27,13)])
        x+=rng.uniform(-1.6,1.6)
        y+=rng.uniform(-.6,.6)
        z=floor(x,y)+.08
        at=Frame((x,y,z),(4,3,rng.uniform(0,180)))
        rod(bones,(-.49,0,0),(.49,0,0),.09,SHADOW,at,sides=6)
        for side in (-1,1):
            rod(bones,(side*.39,0,0),(side*.53,0,0),.15,BONE,at,sides=6)


skeleton()
for x,y,tilt in [(-10.1,1.9,-15),(-9,3.2,10),(-10.9,4.6,-6),(9.6,5.8,14),(11.4,5.1,-12),(8.1,4.4,-20)]:
    y+=19
    at=Frame((x,y,floor(x,y)),(4,tilt,rng.uniform(-25,25)))
    timber(relics,(0,0,-.15),(0,0,1.68),.23,.26,WOOD[0],at)
    timber(relics,(-.65,-.05,1.14),(.62,-.05,1.19),.17,.22,OAK,at)
    box(metal,(0,-.14,.77),(.43,.09,.29),IRON,at)

shingle=Part("Seixos de cinza e lascas de basalto","level")
wrack=Part("Capim salgado","windy")
# Three shelves of worn basalt tie the skull's lower silhouette into the hillside.
for x,y,rx,ry,h in [(-2.1,4.9,2.85,1.77,1.1),(1.35,4.45,2.5,1.55,1.05),
                      (-4.95,2.94,2.45,1.15,.68),(4.1,2.84,2.1,1.06,.75),
                      (-2,2.52,1.65,.77,.39),(1.1,2.20,1.4,.72,.36)]:
    y+=19
    crag(x,y,floor(x,y)-.20,rx,ry,h,.36,n=7)
# Pockets of storm debris, with bare routes between the quay and village.
weather = random.Random(414)
pick, rand = weather.choice, weather.uniform
jetsam = Part("Relíquias da ressaca")
straw = ["#c4ae86", "#bc9271", "#a88439", "#927445", "#876851"]
def tuft(x,y,h):
    z=floor(x,y)-.055
    for i in range(5):
        a=i*2.4+rand(-.35,.35)
        u,v=cos(a),sin(a)
        w=rand(.065,.14)*h
        r=rand(.17,.64)*h
        top=(x+u*r+.19*h,y+v*r,z+h*rand(.6,1.18))
        a1,b1=x+u*.11*h,y+v*.11*h
        wrack.add([(a1-v*w,b1+u*w,z),(a1+v*w,b1-u*w,z),top],
                  [(0,1,2),(2,1,0)],pick(straw))

def pebble(x,y,r):
    at=Frame((x,y,floor(x,y)-r*.13),(0,0,rand(0,360)))
    shingle.add([(r*cos(i*1.257),.65*r*sin(i*1.257),0) for i in range(5)]
                +[(-r*.24,0,r*.55),(r*.47,0,r*.44)],
                [(0,1,6),(1,2,5),(2,3,5),(3,4,5),(4,0,6),(1,5,6),(5,4,6)],
                [pick(ASH+SLATE) for _ in range(5)]+[ASH[1],SHADOW],at)

# Group large, medium and fine details in the lee of outcrops.
banks=[(-33,13,3.4),(-30,21,2.5),(-31,-9,1.7),(-22,-15,1.1),
       (34,6,2.7),(33,1,1.3),(33,12,1.5),(11,26,1.25),(-16,28,1.7),
       (-8,-20,1),(10,-20,1.15),(-5,19,.92),(7.8,18,.8)]
for x,y,s in banks:
    for dx,dy,k in [(0,0,1),(1.2,-.42,.55),(-.87,-.72,.39)]:
        u,v=x+dx*s,y+dy*s
        crag(u,v,floor(u,v)-.6,s*k,s*k*.82,s*k*1.23+.5,.24,.08,n=5,light=k<.6)
beds=[(x,y-1.2*s) for x,y,s in banks]+[
    (-14.6,-11),(-16.1,3.5),(-15,11),(-14.7,-4),(14.8,-6),(15.45,5.4),
    (14.3,10),(-9.7,14.6),(3,15),(-2.5,15),(-5.3,-20.2),(5.1,-19.6),
    (-7.8,-22),(8.9,-22),(-20,-10.7),(-25,7),(-25,-6),(21,10.3),
    (23,-15),(31,-5),(33,10),(-27,-12),(-30,3),(-18,-19)]
for x,y in beds:
    for i in range(13):
        u,v=x+rand(-1.65,1.65),y+rand(-1.1,1.1)
        if floor(u,v)<.22 or (abs(u)<13.35 and abs(v+4.5)<13.35): continue
        if i<6: tuft(u,v,rand(.28,.86))
        else: pebble(u,v,rand(.095,.47))

# Wind-bent, bleached snags on the skyline.
for x,y,s,yaw in [(-31,11,1.1,-27),(30,9,1.3,39),(-23,-13,.86,12),
                  (9,23,.9,145),(-15,16,.8,20),(28,-4,.71,174)]:
    at=Frame((x,y,floor(x,y)),(0,0,yaw))
    for path in [[(0,0,-.48,.48),(.25,0,1.48,.32),(-.21,0,2.8,.23),(.35,.1,4,.11),(.23,0,4.66,.02)],
                 [(.12,0,1.7,.23),(-1.28,-.12,2.46,.14),(-1.83,-.3,3.46,.025)],
                 [(-1.2,-.12,2.45,.09),(-2.15,.2,2.71,.025)],
                 [(-.18,0,2.7,.17),(1.38,.16,3.16,.11),(1.94,.07,3.96,.025)],
                 [(1.33,.16,3.15,.09),(2.38,.36,3.24,.015)],
                 [(.15,0,1,.21),(.45,-.9,1.87,.12),(.26,-1.16,2.46,.018)]]:
        for a,b in zip(path,path[1:]):
            rod(jetsam,V(a[:3])*s,V(b[:3])*s,a[3]*s,[TAR,WOOD[0],WOOD[4],WOOD[1],TAR],at,end=b[3]*s,sides=5)
    for k in range(4):
        rod(jetsam,(0,0,.6*s),(cos(k*1.57)*s,sin(k*1.57)*s,-.25*s),.23*s,WOOD[0],at,end=.06,sides=4)

# Inert silhouettes among the bones and flotsam.
for x,y,yaw,lean in [(-6.4,-19,17,32),(7.5,-20,-24,-43),(-24,-11,-18,56),
                     (14.8,9,32,-35),(-14.6,10,20,21),(10,16,-33,48)]:
    at=Frame((x,y,floor(x,y)),(0,lean,yaw))
    rod(jetsam,(0,0,-.38),(0,0,1.76),.055,WOOD[2],at,sides=5)
    plate(jetsam,[(-.06,-.04,1.65),(.075,-.04,1.65),(.07,-.04,1.94),
                  (.23,-.04,1.79),(0,-.04,2.41),(-.17,-.04,1.98),(-.06,-.04,2.04)],(0,.08,0),ASH[1],at)
    rod(jetsam,(0,0,1.4),(0,0,1.61),.085,OAK,at,sides=5)
    plate(jetsam,[(0,0,1.43),(-.43,0,1.39),(-.73,0,1.16),(-.46,0,1.2),(-.56,0,1.07),(0,0,1.29)],
          (0,.025,0),"#b64b32",at)
# Match the sloping walk to the terrain collider with no stair edges.
for j in range(16):
    y=8.825+.45*j
    at=Frame((rand(-.08,.08),y,floor(0,y)-.045),(18.08,0,0))
    box(jetsam,(0,0,0),(rand(4.22,4.56),.45,.15),pick(WOOD),at)
for side in (-1,1):
    prev=None
    for j in range(4):
        x,y=side*2.23,8.85+j*2.25
        z=floor(x,y)
        rod(jetsam,(x,y,z-.3),(x,y,z+1.15),.16,WOOD[0],end=.135,sides=6)
        rod(jetsam,(x,y,z+.82),(x,y,z+1),.17,OAK,sides=6)
        if j in (0,3): lantern(x,y,z+1.15)
        point=(x,y,z+.92)
        if prev: sag(rigging,prev,point,.23,.048,OAK)
        prev=point
    for j in range(6):
        x,y=side*(3.3+.49*j),10+rand(-.38,.38)
        crag(x,y,floor(x,y)-1,rand(.57,.88),.82,rand(1.3,2.4),.08,.12,n=5)
        for k in range(5):
            tuft(x+rand(-.45,.45),y-rand(.8,1.3),rand(.45,.86))
    # Salvaged pennants strung along the village street.
    for j in range(2):
        x,y=side*(3.5+9*j),11.35
        rod(jetsam,(x,y,floor(x,y)-.2),(x,y,7.1),.105,WOOD[0],end=.072,sides=5)
    def pennant(t):
        return (side*(3.5+9*t),11.35,6.94-3.4*t*(1-t))
    line(rigging,[pennant(i/12) for i in range(13)],.033,TAR)
    for j in range(11):
        t=(j+1)/12
        x,y,z=pennant(t)
        canvas.add([pennant(t-.032),pennant(t+.032),(x+.16,y-.1,z-rand(.6,1.1))],
                   [(0,1,2),(2,1,0)],[TEAL,OCHRE,"#a84331",BONE][j%4])
jetsam.finish()

for p in [basalt,rigging,canvas,fittings,joinery,cargo,metal,glass,relics,bones,shingle,wrack]:
    p.finish()

for name,x,y,angle in [("npc_main",4,16,175),("spawn_beach_1",-13,-22,0),
                       ("spawn_beach_2",19,-19,0)]:
    mark(name,(x,y,floor(x,y)),angle)
for name,x,y,z in [("spawn_birds",0,6,20),("mini_1",-48,6,0),
                   ("mini_2",45,12,0),("fish_1",-40,-21,0),("fish_2",44,-9,0),("fish_3",12,48,0)]:
    mark(name,(x,y,z))


# ---- Pontos de venda no padrao do jogo (BRIEF_lojas.md)
import os
sys.path.insert(0, str(Path(__file__).resolve().parent))
import lojas_kit
K = lojas_kit.Kit(floor, lojas_kit.THEMES["cemiterio"])
# LOJAS-BEGIN
if os.environ.get("HTF_PLAN"):
    lojas_kit.ascii_map(floor)
# pisos planos para os predios vanilla clonados pelo plugin (GunShop 9x9, Shop 11x9)
K.pad("bld_gunshop",-22,20,10,9,9,ramps="FLR")
K.pad("bld_shop",26,18,-12,11,9,ramps="FLR")
K.bait_stall(-8.5,14.5,14)
K.armory(-13,23,12)
K.store(9,14.5,-18)
K.casino(-20,8,26,ramps="FL")
K.motor_dock(2.83,-29.6,-90,.63)
K.grill(15,14,0)
# LOJAS-END
K.finish()


def preview_people():
    figures=Part("_dbg_tripulantes")
    for name,coat,hat in [("player_spawn","#a85739","#515c87"),("npc_main","#3980a8",TAR),("npc_2","#a88439",TEAL)]:
        at=Frame(marks[name],(0,0,16 if name=="npc_main" else -10))
        for s in (-1,1):
            box(figures,(s*.15,0,.25),(.24,.37,.50),IRON,at)
            rod(figures,(s*.26,0,1.14),(s*.38,-.05,.70),.12,coat,at)
        rod(figures,(0,0,.46),(0,0,1.29),.32,coat,at,end=.29)
        rod(figures,(0,0,.67),(0,0,.77),.33,TAR,at)
        box(figures,(0,-.01,1.49),(.45,.42,.47),"#fdc587",at,bevel=.14)
        rod(figures,(0,0,1.69),(0,0,1.76),.40,hat,at,sides=6)
        rod(figures,(0,0,1.74),(0,0,1.91),.28,hat,at,end=.20,sides=6)
    figures.finish()


def preview_sea():
    water=Part("_dbg_baia")
    col="#285a79"
    water.add([(-2500,-2500,-.045),(2500,-2500,-.045),(2500,2500,-.045),(-2500,2500,-.045)],[(0,1,2,3)],col)
    # Create a little refracted colour over the sand shelf in the preview sea.
    count=124
    coast=[]
    for i in range(count):
        a=2*pi*i/count
        lo,hi=19,48
        for _ in range(12):
            mid=(lo+hi)*.5
            if floor(mid*cos(a),mid*sin(a))>0:
                lo=mid
            else:
                hi=mid
        coast.append((a,lo))
    def band(i,dist,z):
        a,r=coast[i%count]
        rr=r+dist*(1+.23*sin(a*7)+.10*cos(11*a))
        return (rr*cos(a),rr*sin(a),z)
    for i in range(count):
        for low,high,shade in [(-.7,1.36,"#52858a"),(1.36,3.65,"#316e82")]:
            water.add([band(i,low,-.02),band(i,high,-.02),band(i+1,high,-.02),band(i+1,low,-.02)],[(0,1,2,3)],shade)
        if sin(i*.28)+.78*cos(i*.58)>-.32:
            width=.07+.055*(1+cos(i*.42))
            water.add([band(i,.09,.012),band(i,.09+width,.012),band(i+1,.09+width,.012),band(i+1,.09,.012)],[(0,1,2,3)],"#c1dce0")
        if sin(i*.34)>.63:
            water.add([band(i,1.64,.009),band(i,1.71,.009),band(i+1,1.71,.009),band(i+1,1.64,.009)],[(0,1,2,3)],"#88a8a1")
    for j in range(200):
        a=rng.random()*2*pi
        r=rng.uniform(21,53)
        x,y=r*cos(a),r*sin(a)
        length=rng.uniform(.44,1.85)
        width=rng.uniform(.045,.12)
        water.add([(x-length,y,0),(x-.22*length,y-width,0),(x+length,y+.025,0),(x,y+width,0)],
                  [(0,1,2,3)],rng.choice(["#52858a","#517287","#617774"]))
    water.finish()


def main():
    path=ROOT/"assets/models/island_cemiterio.htfm"
    bpy.context.view_layer.update()
    data=H.export_model(str(path))
    tris=sum(len(p["t"])//3 for p in data["parts"])
    assert tris<=40000 and len(data["parts"])<=120 and len(data["markers"])==23+len(K.markers)
    assert floor(4,-35.8)<-2
    assert floor(.1,-25.72)<.708 and abs(floor(.1,-24.5)-.76)<.08
    for part in data["parts"]:
        if part["collider"]=="none" or part["name"]=="Enseada de cinza": continue
        coords = part["v"]
        assert all(abs(x)>13 or abs(z+4.5)>13 for x,z in zip(coords[::3], coords[2::3])), part["name"]
    assert all(max(math.hypot(x,z) for x,z in zip(p["v"][::3],p["v"][2::3]))<72 for p in data["parts"])
    for i in range(33):
        y=8.6+i*.225
        for x in (-2,-1,0,1,2):
            assert abs(floor(x,y)-(1.35+2.35*i/32))<.04, (x,y,floor(x,y))
    preview_people()
    preview_sea()
    directory=ROOT/"build/previews"
    directory.mkdir(parents=True,exist_ok=True)
    scene=bpy.context.scene
    scene.display.shading.studio_light="paint.sl"
    scene.display.render_aa="16"
    for suffix,target,dist,elev,azim,lens in [
            ("a",(0,4,1),143,56,-84,43),
            ("b",(0,13,4),49,19,-103,35)]:
        H.render_preview(str(directory/f"island_cemiterio_{suffix}.png"),target,dist,elev,azim,
                         size=(1600,1000),lens=lens,water=False)
    if os.environ.get("HTF_PLAN"):
        K.plan(str(directory/"plan_cemiterio.png"))
    else:
        K.preview(str(directory/"lojas_cemiterio.png"),target=(0,12,3),dist=74,elev=33,azim=-75,lens=39)
        if os.environ.get("HTF_CLOSE"):
            K.closeups("D:/tools/tmp","cemiterio")
    print(f"[cemiterio] {tris} triângulos, {len(data['parts'])} objetos, {len(marks)} marcadores. "
          "Rochedo-caveira, mandíbula fóssil, taverna, píer, dois naufrágios e destroços da arena.")


if __name__=="__main__":
    main()
