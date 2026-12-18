"""Blender -b --factory-startup -P blender/props/mesa21_anims.py
Poses em metros no Blender. O JSON usa o espaço Unity da mesa.
"""
import sys
import json
import math
from pathlib import Path
import bpy
from mathutils import Vector, Matrix

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
MODELS = ROOT/'assets/models'
ANIM = ROOT/'assets/anims/npc_pirata_21.anim.json'
TABLE = json.loads((MODELS/'prop_mesa21.htfm').read_text())
MARK = TABLE['markers']
REF = json.loads((ROOT/'blender/ref/Character.json').read_text())
NPC = json.loads((MODELS/'npc_pirata_21.htfm').read_text())['parts'][0]
NAMES = REF['bones']
FPS = 30
V = Vector
D = math.degrees


def swap(p):
    return (p[0],p[2],p[1])


def point(name,k=0):
    m = MARK[name]
    a = math.radians(-m['rotY'])
    return V(swap(m['pos'])) + Matrix.Rotation(a,3,'Z') @ V((k*.03,k*.02,0))


def rest(m):
    x,y,z = Matrix([m[i:i+4] for i in range(0,16,4)]).inverted().translation
    return V((x,-y,z))*1.25


BONES = [rest(m) for m in REF['bindposes']]
BASE = point('pirata')
PIVOT = BONES[0]+BASE
CHANNELS = ('mao_d','mao_e','olhar','tronco','dedos_d','dedos_e')
READY = ((.192,-.438,.924),(-.192,-.438,.924),(0,.12,.89),(5,0),(.15,),(.15,))
SHOE = point('sapato_boca')
DISCARD = point('descarte')
TRAY = point('bandeja')
PLAYER = (0,.91,1.6)


def rotation(lean,yaw):
    return Matrix.Rotation(math.radians(-yaw),3,'Z') @ Matrix.Rotation(math.radians(-lean),3,'X')


def joint(i,rot):
    return PIVOT + rot @ (BONES[i]-BONES[0])


def solve(i,rot,hand):
    """IK analítica de dois elos. O polo mantém o cotovelo para fora do colete."""
    shoulder = joint(i,rot)
    a,b = (BONES[i+1]-BONES[i]).length,(BONES[i+2]-BONES[i+1]).length
    ray = hand-shoulder
    d = ray.length
    along = (d*d+a*a-b*b)/(2*d)
    pole = V((1 if i==9 else -1,-.85,-.65))
    n = ray.normalized()
    elbow = shoulder+n*along+(pole-n*pole.dot(n)).normalized()*math.sqrt(max(0,a*a-along*along))
    return shoulder,elbow,hand


def mesh(name,p,skin=False):
    data = bpy.data.meshes.new(name)
    v,t = p['v'],p['t']
    pts = [V((x,-y,z))*1.25 if skin else V((x,z,y)) for x,y,z in zip(*[iter(v)]*3)]
    data.from_pydata(pts,[],[(a,c,b) for a,b,c in zip(*[iter(t)]*3)])
    ob = bpy.data.objects.new(name,data)
    bpy.context.collection.objects.link(ob)
    uv = data.uv_layers.new()
    for loop in data.loops:
        j = 2*loop.vertex_index
        uv.data[loop.index].uv = p['uv'][j:j+2]
    return ob


class Dealer:
    def __init__(self):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        for part in TABLE['parts']:
            mesh(part['name'],part)
        data = bpy.data.armatures.new('Character')
        self.rig = bpy.data.objects.new('pirata_21',data)
        bpy.context.collection.objects.link(self.rig)
        bpy.context.view_layer.objects.active = self.rig
        bpy.ops.object.mode_set(mode='EDIT')
        parents = (None,0,1,1,1,1,0,6,7,0,9,10,None,12,13,None,15,16)
        for i,name in enumerate(NAMES):
            b = data.edit_bones.new(name)
            b.head = BONES[i]
            b.tail = BONES[i+1] if i in (0,6,7,9,10,12,13,15,16) else b.head+V((0,0,.058))
            if parents[i] is not None:
                b.parent = data.edit_bones[NAMES[parents[i]]]
        bpy.ops.object.mode_set(mode='OBJECT')
        self.rig.location = BASE
        self.body = mesh('crupie',NPC,True)
        self.body.location = BASE
        groups = [self.body.vertex_groups.new(name=n) for n in NAMES]
        for j,row in enumerate(zip(*[iter(NPC['bw'])]*8)):
            for bone,w in zip(row[:4],row[4:]):
                if w:
                    groups[int(bone)].add([j],w,'REPLACE')
        self.body.modifiers.new('Character','ARMATURE').object = self.rig
        bpy.context.view_layer.update()

    def pose(self,pose,key=None):
        d,e,look,trunk = pose[:4]
        rot = rotation(*trunk)
        head = joint(1,rot)
        eye = V(look)-head
        yaw = max(-55,min(55,D(math.atan2(eye.x,eye.y))))
        lean = max(-18,min(25,D(math.atan2(-eye.z,math.hypot(eye.x,eye.y)))*.67))
        def setbone(i,r):
            pb = self.rig.pose.bones[NAMES[i]]
            pb.rotation_quaternion = (pb.bone.matrix_local.to_3x3().inverted() @ r @ pb.bone.matrix_local.to_3x3()).to_quaternion()
            if key is not None:
                pb.keyframe_insert('rotation_quaternion',frame=key)
        setbone(0,rot)
        setbone(1,rot.inverted() @ rotation(lean,yaw))
        for i,w in ((9,d),(6,e)):
            shoulder,elbow,hand = solve(i,rot,V(w))
            axis = V((1 if i==9 else -1,0,0))
            upper = axis.rotation_difference(elbow-shoulder).to_matrix()
            lower = axis.rotation_difference(hand-elbow).to_matrix()
            setbone(i,rot.inverted() @ upper)
            setbone(i+1,upper.inverted() @ lower)
        bpy.context.view_layer.update()


def curve(keys,t):
    """Hermite com tangentes monótonas. Para nas inversões de direção."""
    for j,(end,q) in enumerate(keys):
        if end >= t:
            break
    if t==end:
        return tuple(q)
    start,p = keys[j-1]
    u = (t-start)/(end-start)
    def tangent(j,k):
        if j<=0 or j>=len(keys)-1:
            return 0
        (a,l),(b,m),(c,r) = keys[j-1:j+2]
        x,y = (m[k]-l[k])/(b-a),(r[k]-m[k])/(c-b)
        return 0 if x*y<=0 else (end-start)*2*x*y/(x+y)
    return tuple(a+(b-a)*u*u*(3-2*u)+u*(1-u)*((1-u)*tangent(j-1,k)-u*tangent(j,k))
                 for k,(a,b) in enumerate(zip(p,q)))


def unity(p):
    return [round(x,5) for x in (swap(p) if len(p)==3 else p)]


def clips():
    result = {}

    def clip(name,n,poses,events=()):
        tracks = [[(0,p)] for p in READY]
        for frame,*values in poses:
            for track,v in zip(tracks,values):
                if v is not None:
                    track.append((frame,(v,) if isinstance(v,(int,float)) else v))
        for seq,p in zip(tracks,READY):
            seq.append((n,p))
        data = dict(length=round(n/FPS,6),loop=name=='Esperar')
        for k in CHANNELS:
            data[k] = []
        for frame in range(n+1):
            pose = [curve(seq,frame) for seq in tracks]
            rot = rotation(*pose[3])
            for j,i in enumerate((9,6)):
                # A mão em repouso acompanha a rotação do ombro sem afundar no friso.
                x,y,z = pose[j]
                lift = max(0,pose[3][0]-5)*.0009 * min(1,max(0,(-y-.39)/.045))
                pose[j] = (x,y,z+lift)
                origin = joint(i,rot)
                delta = V(pose[j])-origin
                if delta.length>.577:
                    pose[j] = origin + delta.normalized()*.577
            for k,p in zip(CHANNELS,pose):
                data[k].append([round(frame/FPS,6),*unity(p)])
        data['eventos'] = [[round(f/FPS,6),ev] for f,ev in events]
        result[name] = data

    def pair(x,y,z):
        return (x,y,z),(-x,y,z)

    def touch(p,s):
        return p+V((-.019*s,-.036,.046))

    shoe = SHOE+V((-.028,-.027,.049))
    used = DISCARD+V((.024,-.030,.056))
    clip('Embaralhar',90,[
        (7,(.24,-.28,1.08),(-.37,-.35,1.09),DISCARD,(12,-18)),
        (15,(-.310,-.236,1.013),used,DISCARD,(17,-27),.4,.95),
        (22,(-.025,-.231,1.08),(-.207,-.252,1.08),TRAY,(13,-12),1,1),
        (30,*pair(.158,-.284,1.126),TRAY,(9,0),1,1),
        (36,*pair(.106,-.235,1.032),None,(14,0),.85,.85),
        (42,*pair(.087,-.229,1.082),None,None,.7,.6),
        (47,*pair(.079,-.216,1.048),None,None,.35,.35),
        (51,*pair(.066,-.224,1.032),None,None,.25,.25),
        (58,*pair(.056,-.250,1.154),TRAY,(9,0),1,1),
        (64,*pair(.058,-.234,1.034),None,(13,0),.8,.8),
        (69,(.18,-.254,1.126),(.048,-.26,1.102),SHOE,(12,13),1,.65),
        (79,shoe,(-.19,-.36,1.01),SHOE,(16,24),.3,.2),
        (84,(.415,-.31,1.087),None,None,(11,12),0)],
        [(15,'maco_mao'),(38,'som:embaralhar'),(51,'maco_junta'),(64,'som:maco_bate'),(79,'maco_sapato'),(79,'som:maco_bate')])

    for i,s in enumerate((1,0,-1)):
        row = point(f'banca_{i}',1)
        bet = point(f'aposta_{i}')
        side = s or 1

        def active(t,w,look,trunk,f=None,other=None):
            if side==1:
                return (t,w,other,look,trunk,f,None)
            return (t,other,w,look,trunk,None,f)

        clip(f'Dar_{i}',23,[
            (4,(.402,-.352,1.066),None,SHOE,(11,15),.35),
            (7,shoe,(-.213,-.39,.967),SHOE,(16,23),1),
            (10,(.454,-.194,1.044),None,row,(17,13),1),
            (14,(.178+.152*s,-.124-.057*abs(s),.972),None,bet,(18,8*s),.15),
            (17,(.15+.15*s,-.113-.048*abs(s),.991),None,bet,(18,7*s),0),
            (20,(.19,-.29,1.038),None,None,(10,0))],
            [(7,'pega'),(14,'solta'),(14,'som:carta_desliza')])
        finger = touch(row,side)
        clip(f'Virar_{i}',27,[
            active(6,(.235*side,-.294,1.033),row,(13,10*s),.2),
            active(11,finger,row,(18,16*s),1),
            active(14,finger+V((-.052*side,.012,.085)),row,(18,14*s),.8),
            active(17,finger+V((-.081*side,.028,.035)),row,(17,10*s),0),
            active(21,(.246*side,-.273,1.062),row,(11,6*s))],
            [(11,'vira'),(13,'som:carta_vira')])
        pickup = touch(TRAY,side)
        payout = bet+V((-.015*side,-.055,.063))
        clip(f'Pagar_{i}',33,[
            active(5,(.119*side,-.346,1.044),TRAY,(9,s*4),.2),
            active(9,pickup,TRAY,(11,s*5),1),
            active(14,(.122*side,-.254,1.054),bet,(15,s*6),1),
            active(21,payout,bet,(20,0),.85),
            active(23,payout+V((.01*side,0,.012)),bet,(20,0),0),
            active(28,(.198*side,-.267,1.052),None,(13,0))],
            [(9,'pega_fichas'),(9,'som:fichas'),(21,'solta_fichas'),(22,'som:fichas')])
        clip(f'Cobrar_{i}',30,[
            active(6,(.206*side,-.234,1.033),bet,(15,6*s),0),
            active(12,payout,bet,(20,0),.8),
            active(15,payout+V((0,-.059,-.01)),bet,(19,0),1),
            active(20,(.103*side,-.272,.978),TRAY,(14,s*5),1),
            active(23,pickup,TRAY,(10,s*5),.2),
            active(26,(.128*side,-.385,1.043),None,(9,0),0)],
            [(12,'puxa_fichas'),(13,'som:fichas'),(23,'som:fichas')])
        # A mão esquerda recebe a varredura da direita e larga no descarte.
        clip(f'Recolher_{i}',33,[
            active(5,(.25*side,-.255,1.03),row,(14,9*s),0),
            active(10,finger+V((.02*side,.045,.003)),row,(19,13*s),.25,(-.186*side,-.332,1.012)),
            (15,(.069,-.245,.973) if s>=0 else READY[0],(-.078,-.253,.958) if s>=0 else (-.285,-.243,.961),
             row,(16,-4),.85,.75),
            (19,(.098,-.297,1.052),(-.302,-.273,1.04),DISCARD,(15,-17),0,1),
            (23,READY[0],used,DISCARD,(16,-23),None,.2),
            (27,None,(-.405,-.35,1.046),None,(10,-13))],
            [(10,'recolhe'),(11,'som:carta_desliza'),(23,'som:maco_bate')])

    clip('Saudar',54,[
        (7,(.335,-.41,1.264),(-.23,-.382,1.006),PLAYER,(2,7)),
        (14,(.124,-.493,1.638),None,PLAYER,(3,5),.3),
        (19,(.125,-.434,1.602),None,PLAYER,(8,4),.25),
        (24,(.279,-.418,1.622),None,PLAYER,(1,0),0),
        (34,*pair(.514,-.342,1.228),PLAYER,(0,0),0,0),
        (42,*pair(.46,-.333,1.147),PLAYER,(6,-6),0,0)])
    laugh = [(8,(.081,-.458,1.045),(-.112,-.46,.994),PLAYER,(2,8),.5,.6)]
    for j in range(3):
        laugh += [(12+j*8,(.07,-.508,1.095),(-.128,-.52,1.014),(0,.93,2.4),(-7,-5),.7,.7),
                  (16+j*8,(.062,-.405,1.01),(-.125,-.421,.98),PLAYER,(7,5),.45,.5)]
    for j in range(5):
        a = (-1)**j*.048
        laugh.append((37+4*j,(.047,-.339+a,1.138),(-.047,-.339-a,1.124),TRAY,(8,-3),.43,.43))
    clip('Rir',60,laugh)
    clip('Lamentar',60,[
        (8,(.247,-.281,1.345),None,PLAYER,(1,6)),
        (14,(.048,-.418,1.593),None,TRAY,(10,-2),.2),
        (24,(.039,-.342,1.548),None,TRAY,(16,-6),.54),
        (31,(.244,-.296,1.145),(-.265,-.404,.935),TRAY,(13,-5),0,0),
        (39,*pair(.359,-.325,1.092),PLAYER,(4,0)),
        (45,*pair(.438,-.34,1.34),PLAYER,(-2,7),0,0),
        (51,*pair(.43,-.35,1.261),PLAYER,(0,4))])
    cards = point('cartas_1')
    clip('Espanto',60,[
        (7,*pair(.151,-.315,.972),cards,(13,0),.68,.68),
        (14,*pair(.37,-.425,1.481),cards,(-7,0),0,0),
        (20,*pair(.404,-.54,1.665),cards,(-10,0),0,0),
        (29,*pair(.375,-.504,1.61),PLAYER,(-7,5)),
        (38,*pair(.38,-.389,1.423),cards,(1,-5)),
        (47,*pair(.303,-.313,1.105),cards,(13,0),.45,.45)])
    taps = [(10,None,None,PLAYER,(3,6))]
    for t in (14,22,30,56,64,72):
        taps += [(t,(.194,-.43,.962),None,None,None,.75),(t+3,READY[0],None,None,None,0)]
    taps += [(38,None,None,cards,(7,0)),(51,None,None,cards,(8,-4)),(80,None,None,PLAYER,(3,-3))]
    clip('Esperar',90,sorted(taps))
    return result


def sample(clip,frame):
    return [swap(clip[k][frame][1:]) if i<3 else clip[k][frame][1:] for i,k in enumerate(CHANNELS)]


if __name__=='__main__':
    dealer = Dealer()
    scene = bpy.context.scene
    scene.render.fps = FPS
    data = dict(npc='pirata_21',space='mesa',fps=FPS,pronto=dict(zip(CHANNELS,map(unity,READY[:4]))),clips=clips())
    offset = 1
    for name,clip in data['clips'].items():
        scene.timeline_markers.new(name,frame=offset)
        reach = 0
        for f in range(len(clip['mao_d'])):
            pose = sample(clip,f)
            dealer.pose(pose,offset+f)
            for j,i in enumerate((9,6)):
                shoulder = joint(i,rotation(*pose[3]))
                hand = V(pose[j])
                actual = dealer.rig.pose.bones[NAMES[i+2]].head+BASE
                assert (actual-hand).length<.0001, (name,f,hand,actual)
                reach = max(reach,(hand-shoulder).length)
                assert hand.z>=.9105 and reach<=.58
        print(name,round(reach,4),clip['eventos'])
        offset += f+1
    scene.frame_end = offset-1
    ANIM.write_text(json.dumps(data,separators=(',',':')))
