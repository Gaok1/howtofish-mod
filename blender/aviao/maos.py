"""blender -b --factory-startup --python-exit-code 1 -P blender/aviao/maos.py"""
import json
from math import radians
from pathlib import Path
import numpy as np
from mathutils import Matrix, Vector, Quaternion

HERE = Path(__file__).resolve().parent
ASSETS = HERE.parents[1]/'assets'
RIG = json.loads((HERE/'maos_rig.json').read_text())
HANDS = {'r': RIG['right'], 'l': RIG['left']}
PLANE = json.loads((ASSETS/'models/aviao.htfm').read_text())
MARK = {k: Vector(m['pos']) for k,m in PLANE['markers'].items()}
FILE = ASSETS/'anims/aviao_maos.anim.json'


def quat(q):
    return Quaternion((q[3], *q[:3])).normalized()


def xyzw(q):
    return [round(v,7) for v in (q.x,q.y,q.z,q.w)]


def turn(axis, degrees):
    return Quaternion(Vector(axis), radians(degrees))


X,Y,Z = (1,0,0),(0,1,0),(0,0,1)
MAN, GAS, FLAP, START = 'manche','acelerador','alavanca_flap','partida'


def curl(side, angles, thumb):
    sign = -1 if side=='r' else 1
    rotations = []
    for finger, triple in enumerate(angles):
        for j,angle in enumerate(triple):
            # O mindinho tem a base local invertida depois da 1ª articulação.
            q = turn(X,sign*angle)
            if finger==2 and j:
                flip=turn(Y,180)
                q = q @ flip if j==1 else flip.inverted() @ q
            rotations.append(q)
    for a,b,c in thumb:
        rotations.append(turn(Z,c) @ turn(Y,-sign*b) @ turn(X,-sign*a))
    return rotations


# A palma repousa sobre o cilindro, com o eixo da pega ligeiramente
# oblíquo à linha dos nós dos dedos. O mindinho tem falanges mais curtas.
CLOSED = {'r': [(49,46,42),(54,51,48),(46,37,31),(54,52,42)],
          'l': [(47,45,40),(55,49,45),(46,36,33),(55,52,41)]}
THUMB = [(-70,11,-60),(5,-14,22),(1,0,70)]
OPEN = [(9,14,8),(12,15,12),(19,24,13),(15,19,10)]
SPREAD = [(-96,6,-39),(-7,-15,13),(3,0,32)]
ORIGIN = {MAN:MARK['mao_manche'] + Vector((.092,0,0)),
          GAS:MARK['mao_acelerador']+Vector((.012,0,0)),
          FLAP:MARK['mao_flap']-Vector((.012,0,0)),
          START:MARK['piv_partida'] + Vector((.081,0,-.071))}
poses={}
clips={}


def pose(name,part,roll,offset=(0,0,0),opening=0,pressure=0):
    side='r' if part in (MAN,FLAP) else 'l'
    sign=1 if side=='r' else -1
    flat=Matrix(((-sign,0,0),(0,0,sign),(0,1,0))).to_quaternion()
    rot=turn(X,roll) @ flat @ turn(Z,-7.97)
    pivot=MARK['piv_'+part]
    palm=Vector((0,.0985,-.046*sign))
    pos=ORIGIN[part]-pivot+Vector(offset)-rot@palm
    # No tranco, flexionar as pontas e aliviar a base para manter contato.
    angles=np.array(CLOSED[side])+pressure*np.array([-3,2,3])
    closed=curl(side,angles,THUMB)
    loose=curl(side,OPEN,SPREAD)
    fingers=[a.slerp(b,opening) for a,b in zip(closed,loose)]
    poses[name]=dict(mao=side,peca=part,pos=[round(x,7) for x in pos],rot=xyzw(rot),
                     dedos=list(map(xyzw,fingers)))


def stick(prof,ail):
    suffix=('', '_tras', '_frente')[prof]+('', '_dir', '_esq')[ail]
    return 'manche'+(suffix or '_0')


def clip(name,side,*keys):
    frames=[dict(t=t,pose=p,peso=w[0] if w else 1) for t,p,*w in keys]
    clips[name]=dict(mao=side,duracao=keys[-1][0],chaves=frames)
    return clips[name]


def make():
    for prof in (0,1,-1):
        for ail in (0,1,-1):
            pose(stick(prof,ail),MAN,-8+7*prof+4*ail-2*prof*ail)
    pose('manete_0',GAS,-12)
    pose('manete_1',GAS,-26)
    pose('flap_0',FLAP,-11)
    pose('flap_1',FLAP,-23)
    pose('manche_aperto',MAN,-7,pressure=1)
    pose('manete_aperto',GAS,-11,pressure=1)

    for side,part,hold,roll in [('r',MAN,'manche_0',-8),('l',GAS,'manete_0',-12)]:
        up='alcance_'+side
        opened='aberta_'+side
        touch='apoio_'+side
        pose(up,part,-17,(.018 if side=='r' else .055,.084,-.163),.77)
        if side=='l':
            pose(opened,part,roll-10,(.11,.043,-.063),.75)
        else:
            pose(opened,part,roll-10,(0,.082,-.067),.8)
        pose(touch,part,roll,(0,.018,-.005),.48)
        clip('pegar_'+side,side,(0,up,0),(.19,up),(.285,opened),(.38,touch),(.45,hold))
        clip('soltar_'+side,side,(0,hold),(.055,touch),(.13,opened),(.21,up),(.35,up,0))

    # Cruzar o cockpit no espaço do avião para desviar do painel e do amuleto.
    pose("travessia",MAN,-19,(.114,.307,-.352),.91)
    bridge=poses['travessia']
    bridge.update(peca='',pos=list(Vector(bridge['pos'])+MARK['piv_'+MAN]))
    clip('flap_ida','r',(0,'manche_0'),(.037,'apoio_r'),(.078,'aberta_r'),
         (.129,"travessia"),(.174,"alcance_alavanca"),(.219,"soltar_alavanca"),(.25,'flap_0'))
    pose("soltar_alavanca",FLAP,-25,(-.016,.014,-.008),.36)
    pose("alcance_alavanca",FLAP,-26,(-.178,.037,-.056),.86)
    clip('flap_volta','r',(0,'flap_1'),(.042,"soltar_alavanca"),(.092,"alcance_alavanca"),
         (.15,"travessia"),(.211,'aberta_r'),(.263,'apoio_r'),(.3,'manche_0'))

    pose('partida_aberta',START,-9,(.093,.035,-.046),.97)
    pose('partida_apoio',START,-6,(0,.018,-.003),.44)
    pose('puxar',START,-6)
    pose('tracao',START,3,pressure=1)
    pose("contorno",GAS,-19,opening=.85)
    poses['contorno'].update(peca='',pos=[-.907,1.31,1.185])
    start=clip('partida','l',(0,'manete_0'),(.05,'apoio_l'),(.126,'aberta_l'),
               (.205,"contorno"),(.295,'partida_aberta'),(.36,'partida_apoio'),(.408,'puxar'),
               (.504,'tracao'),(.57,'puxar'),(.69,'tracao'),(.76,'tracao'),
               (.91,'puxar'),(.96,'partida_apoio'),(1.036,'partida_aberta'),
               (1.114,"contorno"),(1.18,'aberta_l'),(1.252,'apoio_l'),(1.3,'manete_0'))
    start['peca']=dict(chave=START,giro=[[0,0],[1.3,0]],desliza=[
        [t,0,0,z] for t,z in [(0,0),(.408,0),(.504,-.068),(.57,-.04),(.69,-.23),
                              (.76,-.219),(.91,0),(1.3,0)]])
    return dict(versao=1,dedos={k:v['fingerOrder'] for k,v in HANDS.items()},
                poses=poses,clipes=clips)


if __name__=='__main__':
    FILE.write_text(json.dumps(make(),indent=2)+'\n')
