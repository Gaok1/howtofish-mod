"""Prévias a partir do JSON. Blender -b -P blender/aviao/previas2.py [-- D E F folha]"""
import os
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.dirname(__file__))
from previas import *

def traveler(pt,i):
    # Character com parka e gorro de cores distintas, só para a escala.
    o=person(pt)
    pts=[v.co.z for v in o.data.vertices]
    o.scale=(1.8/(max(pts)-min(pts)),)*3
    o.location.z-=min(pts)*o.scale.z
    color=[RED,TEAL,'#ed962f',NAVY][i]
    def coat(p,n,f):
        if p.z<.103:return DARK
        if p.z<.634:return NAVY
        if p.z<1.004:return color
        return '#d59967'
    H.paint(o,coat)
    g=Geo()
    g.add(lathe([(.66,.19,DARK),(.74,.183,color),(1.223,.196,color),(1.347,.215,FUR),(1.407,.14)],
                9,sz=.904).rot('X',90))
    g.add(rod((0,0,1.374),(0,0,1.46),.191,BONE,n=9))
    g.add(rod((0,.02,1.715),(0,.02,1.761),.149,color,n=10))
    g.add(rod((0,.02,1.758),(0,.02,1.8),.142,color,.096,10))
    for sign,_ in sides:
        g.add(oval((sign*.054,.152,1.674),(.023,.024,.032),INK))
        g.add(rod((sign*.153,0,1.323),(sign*.316,0,.803),.106,color,.077))
        g.add(oval((sign*.322,.002,.745),(.078,.084,.109),DARK))
    fit(realize(g.mv(*pt),'roupa'))

def setup(k,pose=False,crew=()):
    H.clear_scene()
    objs,p=model('aviao_'+k,pose)
    for o in objs:
        o.hide_render=o.name.startswith('aviao_col_')
    for i in crew:
        traveler(p[f'seat_{i}'],i)
    return objs,p

def cut(objs):
    for o in objs:
        if o.name.startswith(('aviao_asa','aviao_motor','aviao_helice','aviao_flap_','aviao_aileron_','aviao_gelo')):
            o.hide_render=True

def ocean():
    ground()
    rng=random.Random(87)
    g=Geo()
    for j in range(19):
        x=rng.uniform(-47,47)
        y=rng.uniform(29,72)
        w=rng.uniform(1.1,5.6)
        h=rng.uniform(.84,4.23)
        g.add(loft([[(x+u*w*cos(i*pi/4)+.31*z,y+u*w*sin(i*pi/4),z) for i in range(8)]
                    for u,z in [(1,-.1),(.83,h*.71),(.72,h*.8),(.47,h)]],
                   lambda i,j:SNOW if i>=2 else (SKY if j%2 else '#97dcfc')))
    fit(realize(g,'banquisa'))

def views(k,out):
    objs,p=setup(k)
    ocean()
    shot(out/'cockpit_fp.png',None,-90,14,0,(1600,900),p['olho_piloto'])
    for i in range(3):
        traveler(p[f'seat_{i}'],i)
    shot(out/'vista_passageiro.png',None,-90,20,0,(1600,900),p['olho_seat_3'],fov=88)
    objs,p=setup(k,crew=range(4))
    ground()
    # Espuma na linha d'água e placas de gelo ao redor do casco
    g=Geo()
    rng=random.Random(42)
    for side in (-1,1):
        x=1.69*side if k=='E' else 0
        w={'D':1.31,'E':.802,'F':1.55}[k]
        for j in range(37):
            y=rng.uniform(-1.987,2.763)
            u=x+side*(w+rng.uniform(-.13,.163)-.57*max(y-1.89,0))
            g.add(oval((u,y,.003),(rng.uniform(.034,.119),rng.uniform(.083,.439),.017),rng.choice([DOWN,SKY,ICE])))
    rot=Euler((pi/2-radians(10.8),0,radians(146))).to_matrix()
    for u,v,r in [(-5.2,3.71,1.95),(5.36,3.31,1.423),(6.45,2.82,.66),(-3.71,2.837,.789),
                  (-6.12,-2.78,1.413),(6.14,-3.15,2.017),(3.81,-3.51,.651)]:
        center=rot@Vector((u,0,-(v+1.55)/sin(radians(10.8))))
        g.add(loft([[(center.x+r*f*cos(j*.785),center.y+r*f*sin(j*.785),z) for j in range(8)]
                    for z,f in [(-.013,.98),(.129*r,1),(.174*r,.89)]],
                   lambda i,j:FUR if i==2 else DOWN if i==1 else SKY))
    fit(realize(g,'placas_de_gelo'))
    shot(out/'externo_34.png',(0,-.21,1.57),56,10.8,15.01,(1600,1000))
    cut(objs)
    bpy.data.objects['placas_de_gelo'].hide_render=True
    width={'D':5.81,'E':6.53,'F':5.94}[k]
    shot(tmp/'top.png',(0,.08,.9),-90,90,width,(1000,940))
    shot(tmp/'crew.png',(0,.04,1.17),53,37,width*1.22,(1000,940))
    join(out/'passageiros.png',[tmp/'top.png',tmp/'crew.png'],2)

def rest(k,out):
    objs,p=setup(k)
    ground(True)
    rot=math.atan(.17/(-1.32-p['apoio_cauda'].y))
    for o in objs:
        o.rotation_euler.x=rot
        o.location.z=.35*cos(rot)+1.32*sin(rot)
    shot(out/'em_terra.png',(0,-.32,2.066),27,9,13.41,(1600,900))
    objs,p=setup(k)
    files=[]
    for i,(a,b,w) in enumerate(((90,0,15.23),(0,0,11.02),(-90,90,16.27),(-49,-26,15.34))):
        files.append(tmp/f'ortho{i}.png')
        shot(files[-1],(0,-.409,1.853),a,b,w,(1216,800))
    join(out/'externo_folha.png',files,2)
    traveler((-6,3.02,0),0)
    boat=fit(N.load_model(str(REF/'Boat2.json'),ref=True),'ghost')
    boat.location=(-9.265,0,.109)
    boat.rotation_euler.z=-pi/2
    shot(out/'escala.png',(-2.14,0,1.335),81,34,20.97,(1664,942))
    for pose in (False,True):
        objs,p=setup(k,pose)
        if pose:
            shot(tmp/'mov.png',(0,-.466,1.41),-67,25,15.45,(1540,917))
        cut(objs)
        at=p['piloto']+Vector((0,.73,.855))
        shot(tmp/'stick.png' if pose else out/'cockpit_34.png',at,-81,49,2.46,
             (1196,917) if pose else (1560,1170))
    join(out/'pecas.png',[tmp/'mov.png',tmp/'stick.png'],2)
    # Dar prioridade de leitura às faces dos colisores por cima do desenho.
    objs,p=setup(k)
    for o in objs:
        o.hide_render=False
        o.visible_shadow=False
        fit(o,'placas' if o.name.startswith('aviao_col_') else 'glass')
    shot(tmp/'col.png',(0,-.482,1.221),54,26,15.76,(1520,932))
    cut(objs)
    for o in objs:
        if o.name.startswith(('aviao_col_asa','aviao_col_nacele','aviao_col_leque')):
            o.hide_render=True
    shot(tmp/'deck.png',(0,.115,.848),-90,62,9.94,(1080,932))
    join(out/'colisao.png',[tmp/'col.png',tmp/'deck.png'],2)

def comparison():
    files=[]
    names=['Bote parassol','Duas canoas','Trenó-coruja','Baleeira','Catamarã de gelo','Varanda de pesca']
    for i,k in enumerate('ABCDEF'):
        objs,p=setup(k)
        seats=['piloto','passageiro'] if i<3 else [f'seat_{j}' for j in range(4)]
        for j,n in enumerate(seats):
            traveler(p[n],j)
        ground()
        a,b=radians(48),radians(19)
        target=Vector((0,-.19,1.45))
        rot=Euler((pi/2-b,0,a+pi/2))
        cu=bpy.data.curves.new('nome','FONT')
        cu.body=k+'   /   '+names[i]
        cu.size=.549
        txt=H.new_obj('nome',cu)
        txt.rotation_euler=rot
        txt.location=target+rot.to_matrix()@Vector((-7.413,4.129,12))
        panel=block((0,0,0),(6.938,.931,.032),NAVY)
        panel.xf(rot.to_matrix()).mv(*(target+rot.to_matrix()@Vector((-4.631,4.291,11.936))))
        bg=fit(realize(panel,'fundo'))
        txt.visible_shadow=bg.visible_shadow=False
        files.append(tmp/(k+'.png'))
        shot(files[-1],target,48,19,15.88,(1232,784))
    join(OUT/'variantes2_lado_a_lado.png',files,3)

if __name__=='__main__':
    args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else ['D','E','F','folha']
    for k in 'DEF':
        if k in args:
            out=OUT/('variante_'+k)
            out.mkdir(exist_ok=True)
            if 'rest' not in args:
                views(k,out)
            if 'views' not in args:
                rest(k,out)
    if 'folha' in args:
        comparison()
