"""Geometria em metros. As peças ficam no referencial global até a exportação."""
import sys, json, math, random
from pathlib import Path
import bpy, bmesh
from math import sin, cos, radians, pi, tau
from mathutils import Vector, Matrix, Euler
sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
MODELS = ROOT/'assets/models'
OUT = ROOT/'build/previews/aviao'
REF = ROOT/'blender/ref'
sys.path[:0] = [str(ROOT/'blender'/d) for d in ('','weapons','npcs')]
import htflib as H
import npclib_humanos as N
import weapons_v2 as W
from weapons_v2 import Geo, loft, slab, lathe, sweep, shard, ball, disc, wrap

WOOD, MID, DARK, TAR = '#8a5030','#6e4426','#4a2c1a','#301c10'
INK, IRON, STEEL, SILVER = '#14181c','#343e46','#6c7c88','#a9bcc8'
BR, GOLD, HIDE, BONE, TAN = '#c8923a','#ffe08a','#7a5428','#f4e2c8','#c4b49c'
FUR, DOWN, SNOW, ICE, SKY = '#eefcff','#c4d4dc','#ffffff','#7fe8ff','#5fb8e0'
COP, RED, TEAL, NAVY = '#b0603c','#c64135','#187e85','#233c55'
X,Y,Z = (1,0,0),(0,1,0),(0,0,1)
sides = [(-1,'l'),(1,'r')]

def block(p,d,c,bev=0,rot=(0,0,0)):
    return W.box(*d,bev,c).xf(Euler(tuple(map(radians,rot))).to_matrix()).mv(*p)

def rod(a,b,r,c,r2=None,n=6):
    return sweep([a,b],[r,r if r2 is None else r2],n,c)

def chip(a,b,r,c=ICE):
    d=Vector(b)-Vector(a)
    return shard(d.length,r,c,4,tipcol=FUR).aim(d).mv(*a)

def oval(p,r,c):
    return ball(1,c).sc(*r).mv(*p)

def realize(g,name,mat='default',col='none'):
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(g.v,[],g.f)
    bm=bmesh.new()
    bm.from_mesh(mesh)
    # Nas pinturas planas, manter a orientação explícita das faces após o sólido.
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:getattr(g,'solid_faces',None)])
    bm.to_mesh(mesh)
    bm.free()
    obj=H.new_obj(name,mesh,mat,col)
    H.paint(obj,lambda p,n,f:g.c[f.index])
    return obj

class Model:
    def __init__(self,prefix):
        H.clear_scene()
        self.parts={}
        self.prefix=prefix
    def part(self,name,mat='default',col='none'):
        return self.parts.setdefault((self.prefix+name,mat,col),Geo())
    def joint(self,name,pt,axis=X,roll=False):
        H.marker('piv_'+name,pt)
        if axis:
            H.marker('eixo_'+name,Vector(pt)+Vector(axis))
        if roll:
            H.marker('eixo_'+name+'_rol',Vector(pt)+Vector(Y))
        return self.part(name)
    def export(self,name):
        objs=[realize(g,*key) for key,g in self.parts.items() if g.v]
        bpy.context.view_layer.update()
        path=MODELS/(name+'.htfm')
        H.export_model(str(path),objects=objs,axis='world')
        return json.loads(path.read_text())

def triangles(data):
    return sum(len(p['t'])//3 for p in data['parts'])

def barred(length,width):
    """Penacho pequeno curvo, base na origem e ponta em +Z."""
    g=Geo()
    g.add(rod((0,0,0),(.12*width,0,length),width*.055,BONE,.001))
    rows=[]
    for t,w in [(.14,.08),(.32,.45),(.41,.5),(.57,.49),(.66,.46),(.79,.39),(.87,.32),(1,0)]:
        x=width*(.22*t*t-.1*t)
        z=t*length
        rows.append([(x+width*w*a,width*w*b,z+length*w*.21*abs(a)) for a,b in ((1,0),(0,.28),(-1,0),(0,-.28))])
    return g.add(loft(rows,lambda i,j:IRON if i in (1,3,5) else FUR))
