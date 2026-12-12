"""Geleira do Norte. Run with Blender 4.5 --background --factory-startup."""
import math
import os
import random
import sys
from pathlib import Path

import bpy
from mathutils import Euler, Vector

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "blender"))
import htflib as H

TAU = math.tau
R = random.Random(8712)
WHITE, SNOW, SHADE = "#ffffff", "#efefef", "#c1e3eb"
ICE, BLUE, DEEP = "#a1e7ff", "#71adbc", "#398ca8"
SLATE, ROCK, BASALT = "#516787", "#37485e", "#283443"
WOOD, TIMBER, END = "#875c51", "#5e4337", "#bc8971"
RED, RED_DARK = "#d0594f", "#792d28"
GOLD, CREAM = "#ffb854", "#ffefca"


class Part:
    """Accumulate disconnected solids sharing one game material and collider."""

    def __init__(self, name, mat="default", col="mesh"):
        self.name, self.mat, self.col = name, mat, col
        self.verts, self.faces, self.colors = [], [], []

    def solid(self, points, faces, colors):
        offset = len(self.verts)
        self.verts.extend(points)
        self.faces.extend(tuple(i + offset for i in face) for face in faces)
        self.colors.extend([colors] * len(faces) if isinstance(colors, str) else colors)

    def finish(self):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.verts, [], self.faces)
        mesh.update()
        obj = H.new_obj(self.name, mesh, self.mat, self.col)
        H.paint(obj, lambda c, n, f: self.colors[f.index])
        return obj


def prism(p, rings, colors, top, base=None):
    n = len(rings[0])
    faces, palette = [tuple(reversed(range(n)))], [base or top]
    for k, color in enumerate(colors):
        for i in range(n):
            j = (i + 1) % n
            faces.append((k*n+i, k*n+j, (k+1)*n+j, (k+1)*n+i))
            palette.append(color if isinstance(color, str) else color[i])
    faces.append(tuple(range((len(rings)-1)*n, len(rings)*n)))
    p.solid([v for ring in rings for v in ring], faces, palette + [top])


def outline(x, y, z, rx, ry, n, angle=0, irregular=None):
    return [(x + rx*math.cos(angle + TAU*i/n)*(irregular[i] if irregular else 1),
             y + ry*math.sin(angle + TAU*i/n)*(irregular[i] if irregular else 1), z)
            for i in range(n)]


def box(p, center, size, color, rot=(0, 0, 0), bevel=0):
    x, y, z = [v/2 for v in size]
    b = min(bevel, x*.65, y*.65, z*.65)
    ring = [(-x+b,-y), (x-b,-y), (x,-y+b), (x,y-b), (x-b,y),
            (-x+b,y), (-x,y-b), (-x,-y+b)] if b else [(-x,-y),(x,-y),(x,y),(-x,y)]
    matrix = Euler(tuple(map(math.radians, rot))).to_matrix()
    def layer(height, s):
        return [Vector(center) + matrix @ Vector((a*s, d*s, height)) for a,d in ring]
    levels = [layer(-z,1),layer(z-b,1),layer(z,1-b/max(x,y))] if b else [layer(-z,1),layer(z,1)]
    prism(p, levels, [color]*(len(levels)-1), color)


def rod(p, a, b, radius, color, end_radius=None, n=7, tip=None):
    a, b = Vector(a), Vector(b)
    matrix = (b-a).to_track_quat('Z','Y').to_matrix()
    def ring(center, r):
        return [center + matrix @ Vector((r*math.cos(TAU*j/n), r*math.sin(TAU*j/n), 0)) for j in range(n)]
    prism(p, [ring(a,radius), ring(b,radius if end_radius is None else end_radius)], [color], tip or color)


def profile(p, x, y, z, plan, belts, top, n=8, phase=.19):
    rings = [outline(x+dx, y+dy, z+h, rx, ry, n, phase) for h,rx,ry,dx,dy in plan]
    prism(p, rings, belts, top)


def make_ground():
    p = Part("Banquise • praia e fundo", "level", "mesh")
    n = 72
    angles = [TAU*i/n for i in range(n)]
    radii = [46.5+1.4*math.sin(3*a+.5)+.85*math.cos(5*a+.8)+.38*math.sin(9*a) for a in angles]
    rings = []
    for band in range(7):
        ring = []
        for a, coast in zip(angles,radii):
            rad = [coast+8.6,coast+4.2,coast,coast-1.9,coast-4.2,coast*.62,coast*.28][band]
            h = [-4.15,-1.75,.01,.56,1.26,1.6,1.7][band]
            h += (.1*math.sin(4*a)+.11*math.cos(3*a+.5))*min(1,abs(h))
            ring.append((rad*math.cos(a),rad*.96*math.sin(a),h))
        rings.append(ring)
    faces, colors = [], []
    for k in range(len(rings)-1):
        for i,a in enumerate(angles):
            j = (i+1)%n
            face = (k*n+i,k*n+j,(k+1)*n+j,(k+1)*n+i)
            for indices in [(0,1,2),(0,2,3)]:
                faces.append(tuple(face[l] for l in indices))
                beach = math.sin(a)<-.25
                colors.append([ROCK,SLATE,"#a59487" if beach else SLATE,
                               "#c1cdd9" if not beach else "#ebd9c1",
                               SNOW,WHITE][k])
    faces += [tuple(range(6*n,7*n)),tuple(reversed(range(n)))]
    colors += [WHITE,BASALT]
    p.solid([v for r in rings for v in r], faces, colors)
    return p.finish()


# The entire crest is a continuous walking surface. Cross-sections follow a
# horseshoe from the village to the rookery. Its steep sides face the sea.
SPINE = [(28,-16,1.5,2.0),(31,-10,3.0,2.2),(33,-3,5.0,2.4),(32.5,5,7.2,2.5),(30,13,9.4,2.6),
         (25,20,11.6,2.7),(18,25.5,13.8,2.8),(10,29,15.9,2.9),(1.5,30,17.9,3.0),(-7,28.5,19.7,3.2),
         (-14.5,25,21.0,3.6),(-20.5,20,21.8,4.2),(-24,15,21.9,3.9)]
NEST = (-22.3,17.4)
DY = -24.6          # a vila antiga (pier, cabana, loja...) desceu junto com a praia sul


def make_cliff():
    p = Part("Passo da Coruja • escarpa glacial", "level", "mesh")
    sides = [[],[]]
    for i,(x,y,h,w) in enumerate(SPINE):
        prev, nxt = SPINE[max(0,i-1)], SPINE[min(len(SPINE)-1,i+1)]
        forward = Vector((nxt[0]-prev[0],nxt[1]-prev[1])).normalized()
        normal = Vector((-forward.y,forward.x))
        for j,sign in enumerate([-1,1]):
            side = []
            phase = math.sin(i*1.43+j*2.3)
            for k,(extra, height) in enumerate([(0,h),(.52,h-.38),(1.1,h*(.81+.09*phase)),
                                  (1.55,h*(.59+.13*phase)),(2.2,h*(.42+.10*phase)),
                                  (3.1,h*(.29+.09*phase)),(4.2,h*(.14+.06*phase)),(5.5,-.45)]):
                d = w*(1+.13*phase) + extra*(.65 if i<2 else 1) + .23*math.sin(k*1.6+i)*min(1,extra)
                v = Vector((x,y)) + sign*d*normal
                if k==0:
                    height += .12*phase
                if height>0 and extra:
                    height += .22*math.sin(i*1.8+j)*min(1,extra)
                side.append((v.x,v.y,height))
            sides[j].append(side)
    end = len(SPINE)-1
    # Sweep the rounded nose out to the western, sea-facing end of the cliff.
    a = Vector(SPINE[-1][:2])
    nose = []
    for s in range(1,8):
        theta = math.pi*s/8
        section = []
        for k,pt in enumerate(sides[0][-1]):
            v = Vector(pt[:2])-a
            v = Vector((v.x*math.cos(theta)-v.y*math.sin(theta),
                        v.x*math.sin(theta)+v.y*math.cos(theta)))
            v *= 1+.045*math.sin(s*2.2+k*.35)
            section.append((a.x+v.x,a.y+v.y,pt[2]+.15*math.sin(s+k*.6)))
        nose.append(section)
    # From the right bank the rounded nose sweeps forward to the left bank.
    sections = sides[0]+nose+list(reversed(sides[1]))
    def face(points, color):
        p.solid(points,[tuple(range(len(points)))],color)
    for i in range(end):
        face([sides[0][i][0],sides[0][i+1][0],sides[1][i+1][0],sides[1][i][0]], WHITE if i%4 else SNOW)
    center = (*a,SPINE[-1][2]+.06)
    for first,last in zip(sections[end:end+8],sections[end+1:end+9]):
        pts = [center,first[0],last[0]]
        if (Vector(pts[1])-Vector(pts[0])).cross(Vector(pts[2])-Vector(pts[0])).z < 0:
            pts.reverse()
        face(pts,WHITE)
    for i,cur in enumerate(sections):
        nxt = sections[(i+1)%len(sections)]
        tangent=Vector(nxt[0][:2])-Vector(cur[0][:2])
        normal=Vector((tangent.y,-tangent.x,0)).normalized()
        cuts=[]
        for j,t in enumerate([0,.34,.74,1]):
            section=[]
            for k,(start,stop) in enumerate(zip(cur,nxt)):
                v=Vector(start).lerp(Vector(stop),t)
                if j in (1,2):
                    # Faceted buttresses alternate with thin, inset blue fractures.
                    overhang=(.58 if j==1 else -.38)*min(1,v.z/4)
                    v+=normal*overhang*(1+.43*math.sin(i+k*.8))
                    v.z+=min(.74,abs(v.z)*.09)*math.sin(2*i+j+k*.75)
                    if k==0:
                        v.z=cur[k][2]*(1-t)+nxt[k][2]*t
                        v.x=cur[k][0]*(1-t)+nxt[k][0]*t
                        v.y=cur[k][1]*(1-t)+nxt[k][1]*t
                section.append(v)
            cuts.append(section)
        for j,(left,right) in enumerate(zip(cuts,cuts[1:])):
            q=i+j/3
            ice_depth=5.3+1.15*math.sin(q*1.68)+.92*math.sin(q*3.1)
            if q<3.5 or q>len(sections)-3.5:
                ice_depth=1+.5*math.cos(q)
            elif q>len(sections)-5.6:
                ice_depth-=(q-(len(sections)-5.6))*1.6
            for k in range(7):
                if k==0:
                    color=SHADE
                elif k<ice_depth:
                    color=([ICE,"#a1f7ff","#a1d9ff"][i%3] if k==1 else
                           [BLUE,"#719fbc",ICE][(j+i//2)%3] if k<4 else [BLUE,DEEP,"#517c87"][j])
                else:
                    color=[ROCK,SLATE,"#616976",BASALT,ROCK][(k+i//2)%5]
                a,b,c,d=left[k],left[k+1],right[k+1],right[k]
                face([a,b,c],color)
                face([a,c,d],color)
    return p.finish()


def ground_z(x,y):
    zs = []
    for obj in ground_objects:
        hit, point, _, _ = obj.ray_cast((x,y,40),(0,0,-1))
        if hit:
            zs.append(point.z)
    return max(zs,default=-5)


H.clear_scene()
base = make_ground()
cliff = make_cliff()
ground_objects = [base,cliff]
bpy.context.view_layer.update()
parts = []


def group(name, mat="default", col="mesh"):
    p = Part(name,mat,col)
    parts.append(p)
    return p


wood = group("Estruturas de larício")
trim = group("Ferragens, frisos e entalhes","default","none")
roof = group("Telhados e montes de neve","level")
light = group("Âmbar das lanternas","glow","none")
cloth = group("Flâmulas e panos","windy","none")
glassp = group("Vidraças e lâminas de gelo","glass","none")


def pointed_panel(p, pts, color, thickness=.045):
    # Decorative cutouts lie in the vertical x/z plane, facing the harbor.
    f = [Vector(q) for q in pts]
    if (f[1]-f[0]).cross(f[2]-f[0]).y > 0:
        f.reverse()
    n = len(f)
    p.solid(f+[v+Vector((0,thickness,0)) for v in f],
            [tuple(range(n)),tuple(reversed(range(n,2*n)))]+
            [(i,i+n,(i+1)%n+n,(i+1)%n) for i in range(n)],color)


def lantern(x,y,z,s=1):
    profile(trim,x,y,z,[(0,.3*s,.3*s,0,0),(.13*s,.36*s,.36*s,0,0)],
            [TIMBER],TIMBER,6)
    profile(light,x,y,z,[(.12*s,.24*s,.24*s,0,0),(.36*s,.30*s,.30*s,0,0),
                        (.78*s,.23*s,.23*s,0,0)], [GOLD,CREAM],CREAM,6)
    profile(trim,x,y,z,[(.76*s,.34*s,.34*s,0,0),(.96*s,.14*s,.14*s,0,0)],
            [ROCK],ROCK,6)
    rod(trim,(x,y,z+.94*s),(x,y,z+1.22*s),.045*s,WOOD,n=5)


def owl_badge(x,y,z,s):
    def cut(coords,c):
        pointed_panel(trim,[(x+dx*s,y,z+dz*s) for dx,dz in coords],c)
    cut([(-.92,.64),(-.43,.51),(0,.58),(.43,.51),(.92,.64),(.77,-.1),
         (0,-.7),(-.77,-.1)],CREAM)
    for sign in (-1,1):
        box(trim,(x+.36*s*sign,y-.035,z+.14*s),(.42*s,.085,.17*s),ROCK,
            rot=(0,-19*sign,0),bevel=.025)
    pointed_panel(trim,[(x-.17*s,y-.1,z),(x+.17*s,y-.1,z),(x,y-.1,z-.32*s)],"#cd8748")


def build_cabin(x=.3,y=-3.3,smoke=True):
    b = ground_z(x,y)+.11
    # Log ends project from alternating courses at the corners.
    box(wood,(x,y,b+.22),(5.7,4.55,.68),ROCK,bevel=.19)
    for i in range(7):
        z = b+.54+i*.405
        box(wood,(x,y,z),(5.75+(i%2)*.24,4.52+(1-i%2)*.22,.425),
            [TIMBER,"#705247","#805b4b",TIMBER][i%4],bevel=.09)
    eave, peak = b+3.25,b+5.55
    for side in [-1,1]:
        gy = y+side*2.28
        pointed_panel(wood,[(x-2.88,gy,eave-.15),(x+2.88,gy,eave-.15),(x,gy,peak)],WOOD,.12)
    for sign in [-1,1]:
        angle = sign*36
        mid = (x+sign*1.62,y,peak-1.18)
        box(wood,mid,(4.14,5.75,.30),RED_DARK,(0,angle,0),.07)
        box(roof,(mid[0],y,mid[2]+.21),(4.15,5.80,.33),WHITE,(0,angle,0),.11)
        rod(trim,(x,y-2.91,peak+.06),(x+sign*3.3,y-2.91,eave-.15),.15,RED,n=6)
    for i in range(9):
        dx = -1.9+i*.22
        box(trim,(x+dx,y-2.42,b+1.43),(.21,.17,2.10),WOOD if i%3 else TIMBER,bevel=.025)
    for h in [.56,2.3]:
        box(trim,(x-1.04,y-2.54,b+h),(1.95,.12,.13),END)
    box(trim,(x-.43,y-2.61,b+1.37),(.16,.15,.16),GOLD,bevel=.03)
    wx,wy,wz = x+1.17,y-2.39,b+1.85
    box(trim,(wx,wy,wz),(1.61,.16,1.42),RED_DARK,bevel=.08)
    box(trim,(wx,wy-.11,wz),(1.30,.08,1.09),GOLD)
    for dims in [(.1,.12,1.12),(1.34,.12,.12)]:
        box(trim,(wx,wy-.18,wz),dims,TIMBER)
    box(glassp,(wx,wy-.155,wz),(1.30,.02,1.09),ICE)
    box(roof,(wx,wy-.17,wz-.73),(1.84,.42,.15),SNOW,bevel=.055)
    owl_badge(x,y-2.52,eave+.65,.78)
    for i in range(2):
        box(wood,(x-1.05,y-2.67-i*.36,b+.16-i*.18),(2.1,.73,.32),WOOD,bevel=.085)
    cx,cy=x+1.63,y+.65
    box(wood,(cx,cy,peak-.12),(.84,.92,3.4),ROCK,bevel=.09)
    for i in range(3):
        box(trim,(cx,cy,peak+.57+i*.34),(.87,.95,.09),SLATE)
    box(roof,(cx,cy,peak+1.56),(1.14,1.2,.22),SNOW,bevel=.07)
    box(trim,(cx,cy,peak+1.69),(.64,.65,.06),BASALT)
    if smoke:
        H.marker("deco_smoke",(cx,cy,peak+1.75))


def build_shop(x,y):
    for dx in [-3.22,3.22]:
        for dy in [-1.42,1.5]:
            rod(wood,(x+dx,y+dy,1.12),(x+dx,y+dy,4.85+dy*.25),.16,TIMBER)
            if dy<0:
                rod(trim,(x+dx,y+dy,3.7),(x+dx-math.copysign(.68,dx),y+dy,4.42),.095,WOOD)
    box(wood,(x,y,4.78),(7.25,3.65,.20),WOOD,(14,0,0),.065)
    for i in range(9):
        xx=x+(i-4)*.804
        c = [BLUE,BLUE,SHADE][i%3]
        box(trim,(xx,y,4.91),(.803,3.71,.15),c,(14,0,0),.035)
        pointed_panel(trim,[(xx-.40,y-1.81,4.55),(xx+.40,y-1.81,4.55),(xx+.34,y-1.81,4.26),
                            (xx,y-1.81,4.08),(xx-.34,y-1.81,4.26)],c)
    box(roof,(x,y+1.15,5.26),(7.32,1.33,.18),WHITE,(14,0,0),.07)
    cy, top = y-1.01,2.65
    box(wood,(x,cy,1.91),(6.75,1.20,1.30),TIMBER,bevel=.13)
    for i in range(14):
        box(trim,(x+(i-6.5)*.47,cy-.61,1.98),(.43,.09,1.00),
            [WOOD,"#976e5c",END,WOOD][i%4],bevel=.035)
    box(wood,(x,cy,top-.095),(7.03,1.4,.19),END,bevel=.055)
    for i in range(8):
        H.marker("shop_"+str(i+1),(x+(i-3.5)*.92,cy-.13,top))
    for xx in [x-3.10,x+3.10]:
        lantern(xx,y-1.82,3.03,.98)
    # A painted char on the roof identifies the fishmonger from the pier.
    yy=y-1.22
    for dx in [-.69,.71]:
        rod(trim,(x+dx,yy,4.61),(x+dx,yy,5.48),.068,WOOD,n=6)
    fish=[(-1.37,.36),(-.88,.14),(-.54,.39),(.25,.46),(.91,.27),(1.24,-.03),
          (.81,-.28),(.03,-.35),(-.57,-.20),(-.89,-.03),(-1.33,-.33)]
    pointed_panel(trim,[(x+dx,yy,5.49+dz) for dx,dz in fish],END,.16)
    pointed_panel(trim,[(x+dx*.92,yy-.015,5.49+dz*.79) for dx,dz in fish],CREAM)
    pointed_panel(trim,[(x-.48,yy-.036,5.52),(x+.52,yy-.036,5.48),(x-.39,yy-.036,5.39)],RED)
    box(trim,(x+.76,yy-.048,5.56),(.13,.08,.14),ROCK,bevel=.025)
    H.marker("npc_2",(x,y+.42,ground_z(x,y+.42)),180)


def build_dock():
    x=1.8
    for i in range(31):
        y=-12.3+DY-i*.52
        height=max(.635,ground_z(x,y)+.18)
        slope=math.degrees(math.atan((max(.635,ground_z(x,y+.26)+.18)-max(.635,ground_z(x,y-.26)+.18))/.52))
        box(wood,(x+R.uniform(-.055,.055),y,height-.115),(3.05+R.uniform(-.11,.11),.52,.23),
            [END,"#a08069",WOOD,"#bc8f71"][i%4],rot=(slope,0,R.uniform(-.8,.8)),bevel=.045)
    for dx in [-1.16,1.16]:
        box(wood,(x+dx,-19.95+DY,.23),(.24,15.8,.32),TIMBER)
    for i,y in enumerate([-15+DY,-19.5+DY,-23.7+DY,-27.7+DY]):
        for sign in [-1,1]:
            xx=x+1.55*sign
            rod(wood,(xx,y,-3.95),(xx,y,1.27),.21,WOOD,.17,tip=END)
            rod(trim,(xx,y,.87),(xx,y,1.01),.205,CREAM)
            if i in (2,3):
                rod(roof,(xx,y,1.26),(xx,y,1.36),.19,SNOW,.155)
    # (as cordas do lado oeste sairam: ali encosta a doca de motores do lojas_kit)
    rod(wood,(x-1.5,-25.5+DY,-3.5),(x-1.5,-25.5+DY,3.55),.13,TIMBER,.09)
    rod(wood,(x-1.5,-25.5+DY,3.48),(x-.52,-25.5+DY,3.48),.085,WOOD)
    lantern(x-.65,-25.5+DY,2.30,.9)


build_cabin(.3,-3.3+DY)
build_cabin(-12,-6,False)          # cabana do lago
build_cabin(17.5,-8.5,False)       # cabana do guia, ao pe da trilha
build_shop(6.85,-5.65+DY)
build_dock()


def build_igloo(x,y,r):
    icehouse = group("Iglu de aduelas","level")
    z = ground_z(x,y)-.17
    # Wedge-shaped blocks with a slight recess at the mortar joints.
    rings = [(0,1),(.68,.98),(1.34,.91),(1.94,.79),(2.48,.60),(2.86,.34)]
    for row,((h0,r0),(h1,r1)) in enumerate(zip(rings,rings[1:])):
        count = [16,16,14,12,9][row]
        for i in range(count):
            center = -math.pi/2 + TAU*(i+(.5 if row%2 else 0))/count
            if row<2 and abs(math.atan2(math.sin(center+math.pi/2),math.cos(center+math.pi/2))) < .39:
                continue
            amin,amax = center-math.pi/count+.006,center+math.pi/count-.006
            def quad(rad, h):
                return [(x+math.cos(a)*rr,y+math.sin(a)*rr,z+h)
                        for rr,a in [(rad-.32,amin),(rad,amin),(rad,amax),(rad-.32,amax)]]
            color = R.choice([WHITE,SNOW,"#dfdfdf","#c1e3eb"])
            prism(icehouse,[quad(r0*r,h0+.012),quad(r1*r,h1)],[color],SNOW)
    profile(icehouse,x,y,z,[(2.84,r*.35,r*.35,0,0),(3.02,.51,.51,-.04,0)], [SNOW],WHITE,9)
    # Freestanding entrance vault, with an open passage below each arch.
    for row in range(2):
        front = y-r-1.15+row*.78
        for i in range(9):
            a,b = math.pi*i/9+.007,math.pi*(i+1)/9-.007
            pts=[(x+rr*math.cos(q),front,z+.02+rr*math.sin(q))
                 for rr,q in [(1.01,a),(1.49,a),(1.49,b),(1.01,b)]]
            pointed_panel(icehouse,pts,[WHITE,SHADE,SNOW][(row+i)%3],.77)


def build_rookery():
    branches = group("Ninho • galhos entrelaçados")
    shells = group("Ovos da coruja")
    plumage = group("Penas pintadas e pintas dos ovos","default","none")
    x,y=NEST
    z=ground_z(x,y)
    for k in range(4):
        for i in range(13):
            a=TAU*(i+k*.36)/13+.025*R.uniform(-1,1)
            span=R.uniform(.64,1.22)
            rad=2.58+.15*k+R.uniform(-.14,.14)
            pts=[]
            for t,dr,dz in [(0,.12,.15),(.50,-.11,0),(1,.20,.25)]:
                q=a+t*span
                pts.append((x+(rad+dr)*math.cos(q),y+.90*(rad+dr)*math.sin(q),
                            z+.18+.22*k+dz+R.uniform(-.12,.12)))
            c=R.choice([TIMBER,WOOD,END,"#946b56"])
            rod(branches,pts[0],pts[1],.17,c,.17,n=6)
            rod(branches,pts[1],pts[2],.17,c,.091,n=6,tip=END)
            if (k+i)%4==0:
                a1=Vector(pts[1])
                rod(branches,a1,a1+Vector((.52*math.cos(a),.55*math.sin(a),.63)),.11,c,.045,6)
    for dx,dy,h,r,lean in [(-.95,.12,2.95,.94,-.27),(.89,.55,2.65,.84,.22),(.34,-.82,2.31,.77,.19)]:
        cx,cy=x+dx,y+dy
        stages=[(0,.55),(.12,.84),(.35,1),(.59,.96),(.81,.74),(.95,.41),(1,.13)]
        rings=[outline(cx+lean*t,cy,z+.28+t*h,r*f,.89*r*f,10,.1) for t,f in stages]
        prism(shells,rings,[SHADE,"#c1e3eb","#e1f0ef",CREAM,CREAM,SNOW],CREAM)
        for ang,frac in [(-1.55,.61),(-1.02,.69),(-1.88,.77),(-2.6,.53),(.25,.70)]:
            lo,hi=next((l,u) for l,u in zip(stages,stages[1:]) if l[0]<=frac<=u[0])
            f=lo[1]+(hi[1]-lo[1])*(frac-lo[0])/(hi[0]-lo[0])
            cx1,cy1=cx+lean*frac+r*f*math.cos(ang),cy+.89*r*f*math.sin(ang)
            pos=Vector((cx1,cy1,z+.28+h*frac))
            tangent=Vector((-math.sin(ang),math.cos(ang),0))
            up=Vector((-.23*math.cos(ang),-.23*math.sin(ang),1))
            # Small diamond markings on the upper shell.
            points=[pos+.16*up,pos+.11*tangent,pos-.12*up,pos-.09*tangent]
            plumage.solid(points,[(3,2,1,0),(0,1,2,3)],"#719fbc")
    for i,(dx,dy,slant,h) in enumerate([(-2.35,.3,-1.18,2.1),(2.35,.9,.94,1.7),(-1.65,1.65,-.55,2.7)]):
        root=Vector((x+dx,y+dy,z+.52))
        axis=Vector((slant,.33,h))
        width=Vector((.40,-.13,-slant*.11))
        rod(plumage,root,root+axis,.064,CREAM,.025,5)
        levels=[(.07,.06),(.26,.65),(.45,1),(.63,.9),(.79,.66),(.93,.36),(1,0)]
        for j,((t0,w0),(t1,w1)) in enumerate(zip(levels,levels[1:])):
            for side in [-1,1]:
                pts=[root+t0*axis,root+t1*axis,root+(t1+.022)*axis+side*w1*width,
                     root+(t0+.045)*axis+side*w0*width]
                plumage.solid(pts,[(0,1,2,3),(3,2,1,0)],
                              [SNOW,SLATE,SNOW,WHITE,SLATE,WHITE][j])
    H.marker("deco_nest",(x,y,z+.25))


def make_berg(name,x,y,r,ry,h,phase):
    p=group(name,"level")
    n=R.choice([6,7,8])
    irregular=[R.uniform(.87,1.1) for _ in range(n)]
    rings=[]
    for height,scale,dx in [(-.75,.83,.1),(.05,1,0),(h*.57,.91,-.12),(h*.83,.64,-.24),(h,.30,-.32)]:
        ring=outline(x+dx*r,y,height,r*scale,ry*scale,n,phase,irregular)
        rings.append([(a,b,c+.22*h*math.sin(k*2.3+phase)*scale if height>0 else c) for k,(a,b,c) in enumerate(ring)])
    prism(p,rings,[DEEP,[BLUE,ICE,BLUE,"#71a2bc"]*(n//4+1),ICE,SHADE],WHITE)


def floe(name,x,y,rx,ry,h=.39):
    p=group(name,"level")
    n=8
    irr=[R.uniform(.84,1.1) for _ in range(n)]
    phase=R.random()
    rings=[outline(x,y,z,rx*s,ry*s,n,phase,irr) for z,s in [(-.45,.95),(.09,1),(h,.96)]]
    prism(p,rings,[BLUE,ICE],SNOW)


def ice_fishing(x,y,rx,ry,hole_x,hole_y):
    p=group("Gelo perfurado • pesca","level")
    n=12
    outer=outline(x,y,.36,rx,ry,n,.17,[R.uniform(.91,1.04) for _ in range(n)])
    inner=outline(hole_x,hole_y,.36,.86,.71,n,.17)
    low=[(a,b,-.52) for a,b,c in outer+inner]
    faces,colors=[],[]
    for i in range(n):
        j=(i+1)%n
        faces.extend([(i,j,n+j,n+i),(i,2*n+i,2*n+j,j),
                      (n+i,n+j,3*n+j,3*n+i),(2*n+i,3*n+i,3*n+j,2*n+j)])
        colors.extend([SNOW,ICE,BLUE,DEEP])
    p.solid(outer+inner+low,faces,colors)
    sy=hole_y+.95
    for dx,dy in [(-.32,-.18),(.32,-.18),(0,.23)]:
        rod(wood,(hole_x+dx*1.4,sy+dy*1.4,.34),(hole_x+dx,sy+dy,1.00),.083,WOOD)
    box(wood,(hole_x,sy,1.03),(1.10,.68,.18),END,rot=(0,0,8),bevel=.07)
    rod(trim,(hole_x+.52,sy-.13,.46),(hole_x+.16,hole_y+.22,1.37),.045,WOOD,.022,5)


def mast(x,y):
    z=max(.2,ground_z(x,y))
    a=Vector((x,y,z-.3))
    b=a+Vector((-1.45,.75,7.7))
    rod(wood,a,b,.37,TIMBER,.16,8)
    mid=a.lerp(b,.72)
    left,right=mid+Vector((-2.27,.12,-.26)),mid+Vector((2.14,-.13,.26))
    rod(wood,left,right,.14,WOOD,.12,7)
    for i in range(6):
        t=i/6
        v=left.lerp(right,t)+Vector((0,-.025,-.12))
        w=left.lerp(right,t+1/6)+Vector((0,-.025,-.12))
        dz=[1.14,1.38,1.28,.72,.98,.76,.43]
        pts=[v,w,w+Vector((.28,-.25,-dz[i+1])),v+Vector((.28,-.25,-dz[i]))]
        cloth.solid(pts,[(0,1,2,3),(3,2,1,0)],RED if i%3!=1 else CREAM)
    for f in [.27,.65,.73,.92]:
        start=a.lerp(b,f)
        rod(trim,start,start+(b-a)*.021,.33-.12*f,CREAM,n=8)
    for tip in [left,right]:
        rod(trim,tip,b-Vector((0,0,.27)),.045,END,n=5)
    for i in range(3):
        profile(roof,x+.48*i-.4,y+.35*math.sin(i),z,
                [(0,.72,.51,0,0),(.86,.40,.33,-.19,0),(1.77-i*.32,.07,.13,-.4,0)],
                [BLUE,ICE],SHADE,5,.4*i)


def fish_rack(x,y):
    z=ground_z(x,y)
    for dx in [-1.93,1.93]:
        rod(wood,(x+dx,y,z-.18),(x+dx,y,z+2.45),.13,WOOD,.10)
        rod(wood,(x+dx,y+.65,z-.1),(x+dx,y,z+1.7),.09,TIMBER)
    rod(wood,(x-2.15,y,z+2.32),(x+2.15,y,z+2.38),.09,END)
    for i in range(6):
        xx=x+(i-2.5)*.59
        zz=z+2.06-.09*math.cos(i*2)
        rod(trim,(xx,y,zz),(xx,y,z+2.37),.032,CREAM,n=5)
        fish=[(-.15,0),(.20,-.04),(.09,-.21),(.19,-.40),(.21,-.60),(.12,-.87),
              (-.15,-1.04),(-.25,-.83),(-.23,-.57),(-.13,-.36),(.008,-.19)]
        pointed_panel(trim,[(xx+dx,y-.05,zz+dz) for dx,dz in fish],["#7191bc",END,"#71adbc"][i%3],.12)
        pointed_panel(trim,[(xx-.15,y-.07,zz-.75),(xx+.11,y-.07,zz-.83),(xx-.12,y-.07,zz-1.0)],CREAM)
        box(trim,(xx-.106,y-.09,zz-.86),(.061,.043,.068),BASALT)


LAKE = (5.0,5.0,12.0,8.5)
LAKE_Z = ground_z(LAKE[0],LAKE[1])+.09


def build_lake():
    p=group("Lago congelado","level")
    x,y,rx,ry=LAKE
    n=18
    irr=[R.uniform(.9,1.08) for _ in range(n)]
    spec=[(1.07,-.3),(1.0,.12),(.93,0),(.62,0),(.3,0)]
    rings=[[(a,b,LAKE_Z+dz) for a,b,_ in outline(x,y,0,rx*s,ry*s,n,.1,irr)] for s,dz in spec]
    tints=[[SHADE],[SNOW,WHITE],[ICE,"#a1f7ff","#a1d9ff"],["#a1d9ff",ICE,BLUE]]
    for k,(lo,hi) in enumerate(zip(rings,rings[1:])):
        for i in range(n):
            j=(i+1)%n
            p.solid([lo[i],lo[j],hi[j],hi[i]],[(0,1,2,3)],tints[k][(i+k)%len(tints[k])])
    p.solid(rings[-1],[tuple(range(n))],"#a1e7ff")
    for a,l,w0 in [(.4,7,.9),(2.3,5.5,.6),(3.6,6.5,.75),(5.2,4.5,.5)]:   # trincas
        c,s_=math.cos(a),math.sin(a)
        q=[(x+c*1.2-s_*.06,y+s_*.9+c*.06),(x+c*l,y+s_*l*.7),(x+c*1.2+s_*.06,y+s_*.9-c*.06)]
        p.solid([(u,v,LAKE_Z+.012) for u,v in q],[(0,1,2)],BLUE)


def lake_hole(x,y):
    p=lake_bits
    prism(p,[outline(x,y,LAKE_Z+.0,1.05,.9,9,.2),outline(x,y,LAKE_Z+.1,.98,.84,9,.2),outline(x,y,LAKE_Z+.1,.8,.68,9,.2),
             outline(x,y,LAKE_Z+.02,.74,.62,9,.2)],[SNOW,WHITE,ICE],DEEP)
    sy=y+1.25
    for dx,dy in [(-.32,-.18),(.32,-.18),(0,.23)]:
        rod(wood,(x+dx*1.4,sy+dy*1.4,LAKE_Z-.02),(x+dx,sy+dy,LAKE_Z+.62),.083,WOOD)
    box(wood,(x,sy,LAKE_Z+.66),(1.10,.68,.18),END,rot=(0,0,8),bevel=.07)
    rod(trim,(x+.52,sy-.13,LAKE_Z+.1),(x+.16,y+.42,LAKE_Z+1.0),.045,WOOD,.022,5)


def shack(x,y,ang,tint):
    """Cabaninha de pesca no gelo: caixa de tabuas, telhado de uma agua com neve, porta e janela de vidro."""
    z=LAKE_Z
    a=math.radians(ang)
    f=Vector((math.sin(a),-math.cos(a),0)); r=Vector((math.cos(a),math.sin(a),0)); c=Vector((x,y,z))
    box(wood,c+Vector((0,0,1.0)),(2.1,1.8,2.0),tint,rot=(0,0,ang),bevel=.06)
    for dz in (.35,1.0,1.65):
        box(trim,c+Vector((0,0,dz)),(2.16,1.86,.07),TIMBER,rot=(0,0,ang))
    box(wood,c+Vector((0,0,2.14)),(2.5,2.25,.14),RED_DARK,rot=(9,0,ang))
    box(roof,c+Vector((0,0,2.29)),(2.52,2.27,.2),WHITE,rot=(9,0,ang),bevel=.07)
    box(trim,c+f*.91-r*.45+Vector((0,0,.75)),(.72,.06,1.42),END,rot=(0,0,ang))
    box(trim,c+f*.95-r*.2+Vector((0,0,.8)),(.07,.06,.12),GOLD,rot=(0,0,ang))
    box(trim,c+f*.905+r*.5+Vector((0,0,1.25)),(.74,.05,.64),RED_DARK,rot=(0,0,ang))
    box(light,c+f*.92+r*.5+Vector((0,0,1.25)),(.58,.04,.48),GOLD,rot=(0,0,ang))
    box(glassp,c+f*.95+r*.5+Vector((0,0,1.25)),(.58,.02,.48),ICE,rot=(0,0,ang))
    rod(trim,c+r*.6-f*.4+Vector((0,0,2.2)),c+r*.6-f*.4+Vector((0,0,2.95)),.09,ROCK,n=6)


def shard(x,y,h,along_x=True,lean=0.0):
    """Lamina fina de gelo translucido (material de vidro do jogo)."""
    z=ground_z(x,y)-.25
    w,t=(h*.24,h*.05) if along_x else (h*.05,h*.24)
    rings=[outline(x+lean*f,y,z+h*f,w*s,t*s,4) for f,s in [(0,.8),(.25,1),(.8,.7),(1,.06)]]
    prism(glassp,rings,[ICE,"#a1f7ff","#a1d9ff"],WHITE)


lake_bits=group("Buracos de pesca do lago","level")
build_lake()
for hx,hy,ang,tint in [(-.5,4.2,20,TIMBER),(8.2,8.3,-25,WOOD),(11.5,1.6,160,"#705247")]:
    lake_hole(hx,hy)
    shack(hx+2.6*math.cos(math.radians(ang)),hy+2.6*math.sin(math.radians(ang))+.3,ang-90,tint)
lake_hole(3.6,.3)
build_igloo(-10.2,-6.65+DY,3.22)
build_igloo(-3.2,-8.2,2.6)
build_igloo(13.2,-10.6,2.3)
build_rookery()
OUT = 1.17          # gelo a deriva: posicoes desenhadas para a ilha menor, empurradas para fora da costa
for spec in [("Serac ocidental",-46,8,4.0,3.1,4.8,.6),("Iceberg da corrente",-43.5,22,2.6,2.4,3.15,.27),
             ("Iceberg da enseada",46,-8,3.7,2.5,3.9,.5),("Iceberg do norte",8,44,3.4,2.6,3.4,.8),
             ("Iceberg do ninho",-28,36,3.8,2.9,4.4,.4),("Iceberg leste",40,26,3.2,2.6,3.6,.2),
             ("Iceberg do sul",-24,-43,2.6,2.1,2.8,.9),("Iceberg da boca",27,-40.5,2.4,2.0,2.6,.3)]:
    make_berg(spec[0],spec[1]*OUT,spec[2]*OUT,*spec[3:])
for spec in [("Placa do mastro",-40.5,-12.3,4.05,2.26,.42),("Placa oeste",-44.5,-1,2.5,1.4,.38),
             ("Placa leste",45.5,4,2.9,1.7,.43),("Placa do estreito",36,-27.5,2.9,1.47,.33),
             ("Placa à deriva",-13,-46,2.14,1.27,.27),("Placa polar",-20,40.5,3.1,2.1,.40),
             ("Placa norte",22,40,2.6,1.6,.35),("Placa sudoeste",-34,-30.5,2.7,1.6,.36)]:
    floe(spec[0],spec[1]*OUT,spec[2]*OUT,*spec[3:])
ice_fishing(-31.8,-39.0,4.0,2.7,-32.5,-39.8)
ice_fishing(36.6,-34.2,3.7,2.15,37.65,-34.95)
mast(-40.2*OUT,-11.8*OUT)
fish_rack(-5.5,-6.55+DY)
fish_rack(4.2,-9.8)
fish_rack(-17.5,-9.5)


foliage=group("Pinheiros • agulhas e neve","windy","none")
trunks=group("Pinheiros • troncos")
stones=group("Matacões nevados","level")
crystals=group("Quartzo de gelo","glow","none")


def pine(x,y,h):
    z=ground_z(x,y)-.35
    lean=R.uniform(-.35,.35)
    rod(trunks,(x,y,z-.2),(x+lean*.4,y,z+h*.72),h*.055,TIMBER,h*.03)
    for tier,(base_h,width,length) in enumerate([(.19,.27,.47),(.40,.223,.40),(.60,.16,.40)]):
        rad=h*width
        cx=x+lean*(tier+1)/3
        phase=R.uniform(-.35,.35)+.38*tier
        n=8
        noise=[R.uniform(.86,1.12) for _ in range(n)]
        rings=[]
        for height,scale in [(0,.84),(.055,1),(.28,.84),(.31,.875),(.95,.075),(1,.025)]:
            ring=outline(cx+lean*height*.20,y,z+h*(base_h+height*length),rad*scale,rad*.94*scale,n,phase,noise)
            rings.append([(a,b,c+(.28*math.cos(3*i+.5*tier)-(.18 if i%2 else 0))*h*width*(1-height))
                          for i,(a,b,c) in enumerate(ring)])
        prism(foliage,rings,["#284240","#375e5e","#517c77",SNOW,WHITE],WHITE)


def boulder(x,y,r,h):
    z=ground_z(x,y)
    phase=R.uniform(0,TAU)
    n=7
    shape=[R.uniform(.77,1.13) for _ in range(n)]
    rings=[outline(x+ox*r,y,z+dz*h,r*sc,r*.79*sc,n,phase,shape)
           for dz,sc,ox in [(-.36,.77,0),(.13,1,0),(.67,.82,.09),(.72,.85,.09),(.98,.49,.17)]]
    prism(stones,rings,[ROCK,SLATE,SHADE,SNOW],WHITE)


def crystal_fan(x,y,s):
    z=ground_z(x,y)-.22
    for dx,dy,h,lean,r in [(-.33,.11,1.7,-.50,.32),(.02,0,2.65,.24,.42),(.52,.11,1.22,.5,.30)]:
        r*=s
        rings=[]
        for t,scale in [(0,.76),(.20,1),(.74,.92),(1,.047)]:
            rings.append(outline(x+(dx+lean*t)*s,y+(dy+.11*t)*s,z+t*h*s,r*scale,r*.8*scale,5,.28))
        prism(crystals,rings,[DEEP,[ICE,"#50d2f0",BLUE,"#a1f7ff","#71adbc"],
                              [WHITE,ICE,"#a1f7ff",SHADE,ICE]],WHITE)


for tree in [(-30,-12,6.0),(-33,-6,5.0),(-28,-3,7.0),(-31,3,5.5),(-26,-16,4.5),(-34,-14,4.2),(-22,-11,5.2),(-36,2,4.6),
             (-9,-16,5.5),(-4,-15,4.2),(2,-16.5,6.2),(7,-15.5,4.6),(12,-15.6,5.6),(-15,-15.5,4.8),
             (-9,3,5.8),(-11,9,4.6),(-6,13,6.4),(0,16.5,5.0),(8,17.5,6.2),(15,15,4.8),(20,9,5.6),(22,1,4.4),(22,-9,5.2),
             (-17,3,6.0),(-21,-1,4.8),(-15,-1.5,4.2),(27,-25,4.8),(31,-21,4.2),(-27,-22,5.0),(-30,-19.5,3.8),
             (-21,-31,5.0),(-23.5,-27.5,4.2),(18.5,-33.5,4.6),(22,-30,5.4),(-33,10,5.2),(-37,-16,4.4)]:
    pine(*tree)
for rocks in [(-25,-8,1.5,1.2),(-26.8,-8.9,.8,.6),(-37,-9,1.4,1.1),(-19.5,-14,1.0,.8),(11.5,-12.6,1.3,1.0),(12.6,-13.4,.7,.5),
              (24,-12,1.2,.9),(-2.6,-15.7+DY,.75,.62),(-3.3,-15.6+DY,.47,.39),(12.6,-32.2,1.1,.9),(13.6,-31.7,.65,.5),
              (17,11,1.2,1.0),(-7.4,0,1.1,.9),(-6.0,.7,.7,.5),(-33,-20,1.3,1.0),(26,-29,1.0,.8)]:
    boulder(*rocks)
for fan in [(-20,-15.5,1.0),(23.5,-15.5,.9),(-2,15.5,1.25),(16,13.4,1.1),(-13,5,1.0),(23,-3.5,.9),(-31,-1,1.1),(4.5,-13,.85)]:
    crystal_fan(*fan)
for sh in [(-.4,15.2,2.6,True,.3),(-3.6,15.9,1.7,False,-.2),(17.6,13.0,2.2,True,-.3),(14.4,13.9,1.5,False,.2),
           (-14.6,5.4,2.0,False,.3),(24.4,-4.2,1.8,True,.2),(-29.4,-.4,2.3,True,-.3),(6.2,-13.4,1.4,False,.2)]:
    shard(*sh)


glacier=group("Séracs • língua de gelo e cornijas","level")


def serac(x,y,w,d,h,lean):
    z=ground_z(x,y)
    n=6
    shape=[R.uniform(.79,1.14) for _ in range(n)]
    phase=R.uniform(0,TAU)
    rings=[]
    for t,scale in [(-1.05,1.15),(.16,1.04),(.73,.91),(.96,.60),(1,.53)]:
        ring=outline(x+lean*t,y+.31*t,z+h*t,w*scale,d*scale,n,phase,shape)
        rings.append([(xx,yy,zz+(xx-x)*.27+(yy-y)*.16) for xx,yy,zz in ring])
    prism(glacier,rings,[[DEEP,BLUE,BLUE,DEEP,BLUE,ICE],[ICE,BLUE,ICE,"#a1f7ff",BLUE,"#71adbc"],
                         ICE,SHADE],WHITE)


# lingua de gelo ao pe do pico e blocos soltos
for spec in [(-27,4,1.85,1.52,3.74,-.42),(-24.6,3.0,1.13,1.08,3.18,.32),(-22.2,4.2,1.5,1.35,4.3,-.2),
             (-19.6,5.6,1.25,1.15,2.85,.45),(-30,6.8,1.52,1.16,3.6,.1),(-17.4,7.6,.94,.97,2.69,-.34),
             (19.5,16.5,1.43,1.41,2.56,-.39),(21.3,14.6,1.06,.88,1.84,.19)]:
    serac(*spec)
# desfiladeiro: paredes de gelo dos dois lados da trilha, na subida final
for i in (5,6,7,8):
    for t in (.15,.65):
        a,b=SPINE[i],SPINE[i+1]
        px,py,pw=a[0]+(b[0]-a[0])*t,a[1]+(b[1]-a[1])*t,a[3]+(b[3]-a[3])*t
        d=Vector((b[0]-a[0],b[1]-a[1])).normalized()
        for sign in (-1,1):
            off=pw+.95
            serac(px-d.y*off*sign,py+d.x*off*sign,R.uniform(1.25,1.6),R.uniform(1.05,1.3),R.uniform(4.2,6.6),-.25*sign*d.y)
for i,t,sign,h in [(5,.4,1,3.4),(6,.9,-1,2.8),(8,.4,1,3.0),(7,.4,-1,2.4)]:
    a,b=SPINE[i],SPINE[i+1]
    px,py,pw=a[0]+(b[0]-a[0])*t,a[1]+(b[1]-a[1])*t,a[3]+(b[3]-a[3])*t
    d=Vector((b[0]-a[0],b[1]-a[1])).normalized()
    shard(px-d.y*(pw+.2)*sign,py+d.x*(pw+.2)*sign,h,abs(d.x)>abs(d.y),0)


def ice_arch(x,y,ang,span,h):
    a=math.radians(ang)
    dx,dy=math.cos(a),math.sin(a)
    for sgn in (-1,1):
        serac(x+dx*span*sgn,y+dy*span*sgn,1.15,1.0,h,-.5*sgn*dx)
    z=ground_z(x,y)+h*.86
    box(glacier,(x,y,z),(span*2+1.6,1.25,.95),ICE,rot=(0,4,ang),bevel=.22)
    box(roof,(x,y,z+.55),(span*2+1.9,1.45,.3),WHITE,rot=(0,4,ang),bevel=.12)
    for k,sgn in enumerate((-1,-.3,.35,.9)):
        px,py=x+dx*span*.62*sgn,y+dy*span*.62*sgn
        prism(glassp,[outline(px,py,z-.45,.13,.13,4),outline(px,py,z-.45-.6-.3*(k%2),.02,.02,4)],[ICE],ICE)


ice_arch(26.6,-17.2,-35,2.5,4.4)


def snowman(x,y):
    z=ground_z(x,y)
    for dz,r in [(.42,.55),(1.13,.4),(1.66,.28)]:
        prism(roof,[outline(x,y,z+dz-r*.8,r*.62,r*.62,7),outline(x,y,z+dz,r,r,7),outline(x,y,z+dz+r*.8,r*.6,r*.6,7)],[WHITE,SNOW],WHITE)
    box(trim,(x,y,z+1.98),(.5,.5,.06),BASALT)
    box(trim,(x,y,z+2.14),(.32,.32,.3),BASALT)
    rod(trim,(x,y-.26,z+1.66),(x,y-.62,z+1.62),.05,GOLD,.01,5)
    box(cloth,(x,y,z+1.42),(.66,.66,.1),RED,bevel=.03)
    rod(trim,(x-.36,y,z+1.2),(x-.95,y-.1,z+1.6),.03,WOOD,n=4)
    rod(trim,(x+.36,y,z+1.2),(x+.95,y-.1,z+1.55),.03,WOOD,n=4)


snowman(4.6,-21.5)
snowman(-6.4,-12.2)


def drift(x,y,w,d,h):
    # A wind-packed shelf follows the slope under it, down to the exposed lip.
    n=8
    phase=R.uniform(0,1)
    irr=[R.uniform(.68,1.14) for _ in range(n)]
    rings=[]
    for scale,ox,dz in [(1,0,-.22),(1,0,.045),(.66,.09,h*.80),(.31,.18,h)]:
        ring=outline(x+w*ox,y,0,w*scale,d*scale,n,phase,irr)
        rings.append([(a,b,ground_z(a,b)+dz) for a,b,_ in ring])
    prism(stones,rings,[SHADE,SNOW,WHITE],WHITE)


for spec in [(-13,-15.4,1.6,1.0,.5),(-1,-17.5,1.5,.7,.5),(9,-17.2,1.2,.7,.4),(-24,-13.5,2.0,1.1,.45),(-8,8,1.6,.9,.4),
             (18.5,4,1.5,.8,.4),(2,-6.3,1.7,.9,.45),(-29,6.5,1.8,1.0,.4),(-13.25,-6.3+DY,1.54,1.0,.52),
             (-2.38,-4.89+DY,.94,.69,.39),(25,-20,1.7,.9,.4),(-36,-4,1.6,.9,.35)]:
    drift(*spec)

for stone in [(-17.6,24.2,1.3,1.1),(-18.8,23.4,.75,.55),(-27.0,19.6,1.2,1.0),(-27.6,13.2,.9,.7),
              (8.5,31.2,1.1,.9),(27.0,21.6,1.2,.9),(34.8,4,1.0,.8)]:
    boulder(*stone)


def barrel(x,y,z,r):
    profile(wood,x,y,z,[(0,r*.84,r*.84,0,0),(.20,r,r,0,0),(.87,r,r,0,0),(1.14,r*.83,r*.83,0,0)],
            [WOOD,END,WOOD],WOOD,9)
    for dz in [.17,.86]:
        rod(trim,(x,y,z+dz),(x,y,z+dz+.115),r*1.016,ROCK,n=9)
    box(trim,(x,y,z+1.16),(r*1.28,.11,.035),TIMBER)


for x,y,r in [(-3.4,-4.1+DY,.49),(-3.53,-5.12+DY,.43),(-9.0,-4.2,.45),(3.0,-24.4+DY,.34),(20.9,-9.6,.43)]:
    barrel(x,y,.65 if y< -40 else ground_z(x,y)-.07,r)
for x,y in [(-3.5,-2.9+DY),(-8.9,-5.3),(21.0,-8.4)]:
    z=ground_z(x,y)
    box(wood,(x,y,z+.37),(1.02,.93,.84),WOOD,bevel=.075)
    for dz in [.09,.69]:
        box(trim,(x,y-.49,z+dz),(1.10,.14,.13),END)
    box(trim,(x,y-.52,z+.40),(.94,.11,.13),END,(0,-31,0))


def signpost(x,y):
    z=ground_z(x,y)
    for dx in [-.85,.85]:
        rod(wood,(x+dx,y,z-.25),(x+dx,y,z+2.28),.115,TIMBER)
    box(wood,(x,y,z+1.76),(2.67,.24,.95),ROCK,bevel=.10)
    box(roof,(x,y,z+2.24),(2.78,.32,.13),SNOW,bevel=.045)
    font=bpy.data.curves.new("Carving","FONT")
    font.body="GELEIRA"
    font.align_x='CENTER'
    font.align_y='CENTER'
    font.size=.53
    font.space_character=1.10
    label=bpy.data.objects.new("Placa • letras",font)
    bpy.context.collection.objects.link(label)
    label.location=(x,y-.131,z+1.74)
    label.rotation_euler.x=math.pi/2
    bpy.context.view_layer.objects.active=label
    label.select_set(True)
    bpy.ops.object.convert(target='MESH')
    label["htf_mat"],label["htf_col"]="default","none"
    H.set_color(label,CREAM)
    label.select_set(False)
    H.marker("sign",(x,y,z),180)


signpost(-3.95,-13.15+DY)
# Trail cairns leave the full width of the climbing path free.
for i in [1,3,5,7,9,11]:
    x,y,h,w=SPINE[i]
    prev,nxt=SPINE[i-1],SPINE[i+1]
    d=Vector((nxt[0]-prev[0],nxt[1]-prev[1])).normalized()
    x-=d.y*(w-.40)
    y+=d.x*(w-.40)
    z=ground_z(x,y)
    rod(wood,(x,y,z-.12),(x+.06,y,z+1.29),.10,WOOD,.076,6)
    rod(trim,(x+.06,y,z+.95),(x+.06,y,z+1.18),.094,RED,n=6)
    pointed_panel(cloth,[(x+.06,y,z+1.26),(x+.88,y,z+1.12),(x+.58,y,z+.89),(x+.06,y,z+.99)],RED)


characters = {"player_spawn":(1.65,-11.35+DY,0),"npc_main":(-2.85,-8.85+DY,193)}
for name,(x,y,angle) in characters.items():
    H.marker(name,(x,y,ground_z(x,y)),angle)
H.marker("boat_spawn",(5.15,-26.15+DY,0),180)
H.marker("spawn_birds",(-4,2,24))
for name,x,y in [("spawn_beach_1",-6.3,-18.7+DY),("spawn_beach_2",10.35,-15.9+DY)]:
    H.marker(name,(x,y,ground_z(x,y)))
for name,loc in [("boss_area",(-49,41,0)),("mini_1",(-47,-27,0)),
                 ("mini_2",(48,21,0)),("fish_1",(6.2,-27.3+DY,0)),
                 ("fish_2",(-51,-8,0)),("fish_3",(37,37,0))]:
    H.marker(name,loc)
    print("[geleira] %-9s r=%.1f fundo=%.2f"%(name,math.hypot(loc[0],loc[1]),ground_z(loc[0],loc[1])))
    assert ground_z(loc[0],loc[1])<-1.2,name


# ---- Pontos de venda no padrao do jogo (BRIEF_lojas.md)
sys.path.insert(0, str(Path(__file__).resolve().parent))
import lojas_kit
K = lojas_kit.Kit(ground_z, lojas_kit.THEMES["geleira"])
# LOJAS-BEGIN
# pisos planos (neve batida) para os predios vanilla clonados pelo plugin (GunShop 9x9, Shop 11x9), frente para o sul (praca do pier)
K.pad("bld_gunshop",-13.0,-22.5,0,9,9)
K.pad("bld_shop",15.5,-22.0,0,11,9)
K.casino(7.9,-11.7+DY,-90,ramps="FL")          # praca leste, crupie de costas para a loja
K.bait_stall(6.2,-17.3+DY,-90,ramps="FL")      # ao pe do pier, lado leste
K.armory(-7.9,-15.7+DY,90,ramps="FR")          # lado oeste, de frente para o pier
K.store(-14.5,-10.6+DY,0)                      # entre o iglu e a praia oeste
K.motor_dock(-.93,-23.1+DY,90,.635)            # doca de motores, lado oeste do pier
K.grill(-6.6,-9.6+DY,0)
K.stepping([(x,y+DY) for x,y in [(-.2,-13.2),(-1.2,-13.9),(-2.2,-14.6),(-3.3,-15.2),(-4.4,-15.6),(3.9,-13.3),(4.4,-14.3),
            (4.2,-15.4),(-9.4,-12.1),(-10.6,-12.5),(-11.8,-12.9),(-13.0,-13.2),(-14.1,-13.3),(-4.6,-10.5),(-5.5,-11.0)]]
           +[(-4.6,-27.2),(-5.6,-26.2),(-6.6,-25.3),(-7.4,-24.3),(4.6,-26.6),(5.8,-25.7),(7.0,-24.9),(8.2,-24.1),
             (1.0,-22.6),(1.3,-20.8),(1.8,-19.0),(2.4,-17.2),(3.0,-15.4),(3.4,-13.6),(3.6,-11.8),
             (22.4,-20.4),(23.6,-19.4),(24.6,-18.4)])
# LOJAS-END
K.finish()

for part in parts:
    part.finish()
bpy.context.view_layer.update()
model_path=ROOT/"assets/models/island_geleira.htfm"
data=H.export_model(str(model_path))
nt=sum(len(p["t"])//3 for p in data["parts"])
assert nt<=45000 and len(data["parts"])<=180,(nt,len(data["parts"]))
assert max(math.hypot(x,y) for p in data["parts"] for x,y in zip(p["v"][::3],p["v"][2::3]))<=60
assert ground_z(5.15,-26.15+DY)<=-2 and ground_z(1.8,-27.9+DY)<=-2
assert all(ground_z(*bpy.data.objects["M_"+name].location[:2])>0 for name in ("spawn_beach_1","spawn_beach_2"))
print("[geleira] Pico %.2f m; fundo do atracadouro %.2f m."%(ground_z(*NEST),ground_z(5.15,-26.15+DY)),flush=True)


def preview_people():
    for name,coat,cap in [("npc_main",RED,CREAM),("npc_2","#508bb9",RED),("player_spawn","#cd8748",ROCK)]:
        p=Part("_dbg_"+name,"default","none")
        x,y,z=bpy.data.objects["M_"+name].location
        for dx in [-.16,.16]:
            box(p,(x+dx,y,z+.24),(.25,.36,.47),ROCK,bevel=.07)
        profile(p,x,y,z,[(.43,.36,.25,0,0),(.62,.4,.27,0,0),(1.15,.32,.23,0,0),
                        (1.29,.23,.19,0,0)],[coat,coat,coat],coat,8)
        for s in [-1,1]:
            rod(p,(x+.33*s,y,z+1.11),(x+.405*s,y-.05,z+.71),.128,coat,.115)
        box(p,(x,y-.04,z+1.43),(.44,.43,.40),"#ffcbA1",bevel=.11)
        rod(p,(x,y,z+1.56),(x,y,z+1.70),.293,cap,.26,8)
        rod(p,(x,y,z+1.70),(x+.045,y,z+1.84),.24,cap,.10,8)
        p.finish()


def preview_water():
    p=Part("_dbg_mar","level","none")
    box(p,(0,0,-.055),(1100,1100,.10),"#398ca8")
    # Thin graphic wavelets establish the water plane and relative scale.
    wave="#71adbc"
    for i in range(420):
        x,y=R.uniform(-105,105),R.uniform(-90,110)
        if math.hypot(x,y)<42:
            continue
        length=R.uniform(.48,2.4)
        y2=y+R.uniform(-.19,.19)
        p.solid([(x-length,y,.012),(x-.25*length,y+.09,.012),(x+length,y2,.012),
                 (x+.24*length,y-.07,.012)],[(3,2,1,0)],wave)
    p.finish()


preview_people()
preview_water()
out=ROOT/"build/previews"
out.mkdir(exist_ok=True,parents=True)
sc=bpy.context.scene
sc.display.shading.studio_light='paint.sl'
sc.display.shading.background_color=(.54,.74,.81)
sc.display.render_aa='16'
for suffix,target,dist,elev,azim,lens in [
    ("a",(0,-3,5),172,30,-70,40),
    ("b",(1.5,-33,3),70,18,-72,42),
    ("c",(-2,20,13),96,27,132,40),
]:
    H.render_preview(str(out/f"island_geleira_{suffix}.png"),target,dist,elev,azim,(1600,1000),lens,water=False)
if os.environ.get("HTF_PLAN"):
    K.plan(str(out/"plan_geleira.png"))
else:
    K.preview(str(out/"lojas_geleira.png"),target=(1,-31,1),dist=80,elev=48,azim=-86,lens=40)
    if os.environ.get("HTF_CLOSE"):
        K.closeups("D:/tools/tmp","geleira")
print(f"[geleira] {nt} triângulos, {len(data['parts'])} objetos, {len(data['markers'])} marcadores. "
      "Penhasco, ninho, ovos, porto pesqueiro, iglu, pinheiros e gelo à deriva.")
_pts=[(26.6,-17.2)]+[(a[0],a[1]) for a in SPINE]+[NEST]
_worst=0
for (ax,ay),(bx,by) in zip(_pts,_pts[1:]):
    L=math.hypot(bx-ax,by-ay); k=max(2,int(L/1.0))
    for i in range(k):
        t0,t1=i/k,(i+1)/k
        z0=ground_z(ax+(bx-ax)*t0,ay+(by-ay)*t0); z1=ground_z(ax+(bx-ax)*t1,ay+(by-ay)*t1)
        _worst=max(_worst,math.degrees(math.atan2(abs(z1-z0),L/k)))
print("[geleira] trilha ate o ninho: inclinacao maxima %.1f graus; ninho z=%.2f"%(_worst,ground_z(*NEST)))
assert _worst<35
