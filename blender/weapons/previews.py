"""Studio plate and open-water beauty render. These scenes are built after export."""
import math
import random

import bpy
from mathutils import Vector

from modeling import H, ROOT, Part


def rgb(color):
    return (*[H._srgb_to_lin(c) for c in H.hexrgb(color)],1)


def pigment(color, glow=False, graphic=False):
    key=f'preview_{color}_{glow}_{graphic}'
    mat=bpy.data.materials.get(key)
    if mat:
        return mat
    mat=bpy.data.materials.new(key)
    mat.use_nodes=True
    nodes=mat.node_tree.nodes
    surface=nodes.get('Principled BSDF')
    surface.inputs['Base Color'].default_value=rgb(color)
    surface.inputs['Roughness'].default_value=.76
    if glow or graphic:
        surface.inputs['Emission Color'].default_value=rgb(color)
        surface.inputs['Emission Strength'].default_value=.25 if glow else 1
    if graphic:
        emit=nodes.new('ShaderNodeEmission')
        emit.inputs['Color'].default_value=rgb(color)
        mat.node_tree.links.new(emit.outputs[0],nodes.get('Material Output').inputs['Surface'])
    return mat


def colorize(objects):
    palette=H.palette()
    for obj in objects:
        slots={}
        mesh=obj.data
        for face in mesh.polygons:
            u,v=mesh.uv_layers.active.data[face.loop_start].uv
            x=min(31,max(0,int(u*32)))
            y=min(31,max(0,31-int(v*32)))
            color='#%02x%02x%02x'%tuple(round(c*255) for c in palette[y*32+x][2])
            if color not in slots:
                slots[color]=len(mesh.materials)
                mesh.materials.append(pigment(color,obj.get('htf_mat')=='glow'))
            face.material_index=slots[color]


def setup(path,size,samples):
    sc=bpy.context.scene
    sc.render.engine='CYCLES'
    sc.cycles.device='CPU'
    sc.cycles.samples=samples
    sc.cycles.use_denoising=True
    sc.cycles.max_bounces=4
    sc.render.resolution_x,sc.render.resolution_y=size
    sc.render.resolution_percentage=100
    sc.render.image_settings.file_format='PNG'
    sc.render.filepath=str(ROOT/'build/previews'/path)
    sc.view_settings.view_transform='Standard'
    sc.world=bpy.data.worlds.new('Ambient')
    sc.world.use_nodes=True
    bg=sc.world.node_tree.nodes.get('Background')
    bg.inputs[0].default_value=rgb('#e0eafa')
    bg.inputs[1].default_value=.72
    return sc


def camera(sc,location,target,scale=None,lens=50):
    data=bpy.data.cameras.new('Preview')
    obj=bpy.data.objects.new('Preview',data)
    sc.collection.objects.link(obj)
    obj.location=location
    obj.rotation_euler=(Vector(target)-Vector(location)).to_track_quat('-Z','Y').to_euler()
    if scale:
        data.type='ORTHO'
        data.ortho_scale=scale
    data.lens=lens
    sc.camera=obj
    return obj


def light(name,loc,target,energy,size,color):
    data=bpy.data.lights.new(name,'AREA')
    data.energy=energy
    data.shape='DISK'
    data.size=size
    data.color=H.hexrgb(color)
    obj=bpy.data.objects.new(name,data)
    bpy.context.collection.objects.link(obj)
    obj.location=loc
    obj.rotation_euler=(Vector(target)-Vector(loc)).to_track_quat('-Z','Y').to_euler()


def weapons_sheet(entries):
    sc=setup('weapons.png',(1800,1240),14)
    direction=Vector((1,.22,.42)).normalized()
    cam=camera(sc,direction*12,(0,0,0),6.3)
    rot=cam.rotation_euler.to_quaternion()
    right,up=rot@Vector((1,0,0)),rot@Vector((0,1,0))
    def pos(x,y,d):
        return x*right+y*up+d*direction
    def rectangle(x1,y1,x2,y2,c,d=-1.2):
        m=bpy.data.meshes.new('Paper')
        m.from_pydata([pos(x,y,d) for x,y in [(x1,y1),(x2,y1),(x2,y2),(x1,y2)]],[],[(0,1,2,3)])
        o=bpy.data.objects.new('Paper',m)
        sc.collection.objects.link(o)
        m.materials.append(pigment(c,graphic=True))
        o.visible_diffuse=False
    def label(content,x,y,size,color,align='LEFT'):
        curve=bpy.data.curves.new('Caption','FONT')
        curve.body=content
        curve.size=size
        curve.align_x=align
        curve.materials.append(pigment(color,graphic=True))
        obj=bpy.data.objects.new('Caption',curve)
        sc.collection.objects.link(obj)
        obj.location=pos(x,y,-1.0)
        obj.rotation_euler=cam.rotation_euler
        obj.visible_diffuse=False
    rectangle(-4,-3,4,3,'#eeeae0',-1.4)
    label('Arsenal do arquipélago',-2.94,1.81,.30,'#233a3b')
    label('ARQUIPÉLAGO PERDIDO',2.94,1.85,.073,'#526961','RIGHT')
    rectangle(-2.94,1.68,2.94,1.688,'#577063')
    rectangle(-.003,-1.99,.003,1.57,'#c3c4b6')
    for y in [.47,-.76]:
        rectangle(-2.94,y,2.94,y+.004,'#bdbfb1')
    for i,(title,objs,data) in enumerate(entries):
        colorize(objs)
        col,row=i%2,i//2
        cx=(-1.55,1.55)[col]
        cy=1.15-row*1.22
        points=[v.co for o in objs for v in o.data.vertices]
        a,b=min(v.dot(right) for v in points),max(v.dot(right) for v in points)
        lo,hi=min(v.dot(up) for v in points),max(v.dot(up) for v in points)
        scale=min(2.62/(b-a),.82/(hi-lo))
        shift=pos(cx-scale*(a+b)/2,cy-scale*(lo+hi)/2,0)
        for o in objs:
            o.scale=(scale,)*3
            o.location=shift
        left,rightedge=cx-1.39,cx+1.39
        label(title,left,cy-.555,.124,'#253c3c')
        length=data['bounds']['max'][2]-data['bounds']['min'][2]
        label(f'{length:.2f} m'.replace('.',','),rightedge,cy-.555,.084,'#586b64','RIGHT')
    light('Softbox',(4,-3,6),(0,0,0),440,5,'#fff2dc')
    light('Rim',(-2,3,4),(0,0,0),290,4,'#dcf4ff')
    bpy.ops.render.render(write_still=True)


def sea():
    rng=random.Random(83)
    p=Part('_water')
    n=65
    for j in range(n):
        for i in range(n):
            x=(i-n//2+rng.uniform(-.29,.29))*1.6
            y=(j-n//2+rng.uniform(-.24,.24))*1.2
            z=.10+.028*math.sin(x*.8+y*2.4)+rng.uniform(-.018,.018)
            p.verts.append((x,y,z))
    colors=['#528880','#52858a','#52858a','#52858a','#528880']
    for j in range(n-1):
        for i in range(n-1):
            a=j*n+i
            p.face((a,a+1,a+n),rng.choice(colors))
            p.face((a+1,a+n+1,a+n),rng.choice(colors))
    water=p.build()
    colorize([water])
    # Slender, broken highlights follow the hull and become rarer farther away.
    foam=Part('_sea_glints')
    for i in range(190):
        x,y=rng.uniform(-15,14),rng.uniform(-13,15)
        if -4.5<x<4.5 and abs(y)<1.8:
            continue
        w=rng.uniform(.10,.48); h=rng.uniform(.013,.036)
        foam.patch([(x-w,y,.16),(x-w*.3,y-h,.16),(x+w,y,.16),(x+w*.3,y+h,.16)],'#74b9c1')
    for s in [-1,1]:
        for i in range(15):
            x=-4.35+i*.62+rng.uniform(-.12,.12)
            y=s*(.30+1.18*min(1,max(0,(x+4.35)/2.45))+.10*math.sin(i*.45))
            w=rng.uniform(.15,.45)
            foam.patch([(x-w,y,.163),(x,y-.053,.163),(x+w,y+.03*s,.163),(x+.08,y+.05,.163)],'#c1e8eb')
    colorize([foam.build()])


def boat_scene(objects,ghost):
    sc=setup('boat_pirata.png',(1500,1180),18)
    colorize([*objects,ghost])
    sea()
    camera(sc,(-10.8,-15.6,7.5),(-.20,0,2.82),lens=55)
    light('Late sun',(-6,-8,12),(0,0,1.6),2100,7,'#ffe7b9')
    light('Sky reflection',(3,5,9),(0,0,2),950,8,'#c3e9ff')
    bpy.ops.render.render(write_still=True)
