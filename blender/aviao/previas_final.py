"""blender -b --factory-startup --python-exit-code 1 -P blender/aviao/previas_final.py [-- fotos giro oficina pista chaves]"""
import os
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.dirname(__file__))
from previas2 import *
from hangar import SITE,YAW,F
from fase2 import PISTA

out=OUT/'final'
out.mkdir(exist_ok=True)
fov=math.degrees(2*math.atan(math.tan(pi/6)*16/9))


def setup_plane(name='aviao',pose=False,crew=range(4)):
    H.clear_scene()
    objs,p=model(name,pose)
    for o in objs:
        o.hide_render=o.name.startswith('aviao_col_')
    for i in crew:
        traveler(p[f'seat_{i}'],i)
    return objs,p


def sea(distance=1):
    ground()
    g=Geo()
    rng=random.Random(75)
    for s,_ in sides:
        for j in range(38):
            y=rng.uniform(-2.05,2.57)
            x=1.32+rng.uniform(-.13,.126)-.59*max(y-1.89,0)-.57*max(-1.51-y,0)
            g.add(oval((x*s,y,.003),(rng.uniform(.04,.12),rng.uniform(.09,.43),.014),rng.choice([DOWN,SKY,ICE])))
    for j in range(24):
        angle=j*tau/24
        d=rng.uniform(10.8,20)*distance
        r=rng.uniform(.65,2.58)
        g.add(loft([[(d*cos(angle)+r*f*cos(i*.785),d*sin(angle)+r*f*sin(i*.785),z) for i in range(8)]
                    for z,f in [(-.014,.98),(.119*r,1),(.17*r,.865)]],
                   lambda i,j:FUR if i==2 else DOWN if i==1 else SKY))
    fit(realize(g,'banquisa'))


def orbit():
    count=270
    objs,p=setup_plane()
    sea()
    sc.cycles.samples=int(os.getenv('VIDEO_SAMPLES',7))
    sc.render.use_persistent_data=True
    sc.render.image_settings.compression=15
    for frame in range(count):
        t=tau*frame/count
        u,v,w=sin(3*t),sin(2*t),sin(4*t)
        angles=dict(helice=360*17*frame/count,aileron_l=22*u,aileron_r=-22*u,
                    flap_l=17.5*(1-v),flap_r=17.5*(1-v),profundor=25*w,leme=-25*v,
                    manche=-15*w,pedal_l=15*v,pedal_r=-15*v,acelerador=-25*(1-u),
                    alavanca_flap=-20*(1-v),amuleto=27*w,sino=22*u,
                    ponteiro_vel=-170+100*u,ponteiro_alt=-720*frame/count,bussola=-360*frame/count)
        for o in objs:
            n=o.name[6:]
            if n=='bolinha':
                o.location.x=.05*u
            if n not in angles:
                continue
            center=p['piv_'+n]
            rot=Matrix.Rotation(radians(angles[n]),4,p['eixo_'+n]-center)
            if n in ('manche','amuleto'):
                rot=Matrix.Rotation(radians(-15*u),4,p['eixo_'+n+'_rol']-center)@rot
            o.matrix_world=Matrix.Translation(center)@rot@Matrix.Translation(-center)
        a=54+360*frame/count
        # A asa distante sobe no quadro no perfil. Abrir a câmera suavemente
        # para enquadrar o leque inteiro, inclusive na passagem pela cauda.
        def ease(lo,hi):
            return sin(pi*(frame-lo)/(hi-lo))**2 if lo<frame<hi else 0
        profile=ease(55,153)
        center=1.66+.50*profile+.386*ease(180,226)
        shot(tmp/f'giro{frame:03}.png',(0,-.29,center),a,20-8*cos(t)+5*sin(2*t),
             15.49-2.41*cos(radians(a))**2+2.26*profile,(1280,720))
    subprocess.run(['ffmpeg','-loglevel','error','-y','-framerate','30','-i',str(tmp/'giro%03d.png'),
                    '-c:v','libx264','-crf','16','-pix_fmt','yuv420p','-movflags','+faststart',
                    str(out/'aviao_giro.mp4')],check=True)


def office():
    H.clear_scene()
    hangar,p=model('prop_hangar_aviao')
    parts,_=model('aviao_inacabado')
    for o in parts:
        o.location=p['aviao_inacabado']
    person(p['npc_mecanico'],-28,True)
    traveler((-3.011,3.382,F),0)
    ground()
    shot(tmp/'oficina.png',(0,1.01,3.673),78,10,20.46,(1800,1080))
    for o in hangar:
        if 'cobertura' in o.name:
            o.hide_render=True
    # Sem telhado, remover também a placa de fachada.
    trim=next(o for o in hangar if 'ferragens' in o.name)
    bm=bmesh.new()
    bm.from_mesh(trim.data)
    bmesh.ops.delete(bm,geom=[v for v in bm.verts if v.co.z>6.15],context='VERTS')
    bm.to_mesh(trim.data)
    bm.free()
    shot(tmp/'teto.png',(0,-.35,3.04),113,44,18.78,(1800,1080))
    join(out/'aviao_inacabado.png',[tmp/'oficina.png',tmp/'teto.png'],2)


def keys():
    H.clear_scene()
    objs,p=model('item_chave_aviao')
    bg=sc.world.node_tree.nodes.get('Background').inputs[0]
    old=tuple(bg.default_value)
    bg.default_value=(.019,.056,.094,1)
    shot(tmp/'frente.png',(0,0,0),-75,80,.218,(800,1140))
    shot(tmp/'verso.png',(0,0,0),-106,-46,.193,(800,1140))
    join(out/'chaves.png',[tmp/'frente.png',tmp/'verso.png'],2)
    bg.default_value=old


def strip():
    H.clear_scene()
    sc.view_settings.exposure=-.56
    model('island_geleira')
    hangar,_=model('prop_hangar_aviao')
    for o in hangar:
        o.location=SITE
        o.rotation_euler.z=-radians(YAW)
    objs,p=model('prop_pista_gelo')
    for o in objs:
        o.location=PISTA
    ground(width=88)
    shot(tmp/'ilha.png',(13,25,0),-90,90,179,(1460,1460))
    plane,marks=model('aviao')
    for o in plane:
        o.hide_render=o.name.startswith('aviao_col_')
        angle=math.atan(.17/2.28)
        o.rotation_euler.x=angle
        o.location=Vector(PISTA)+p['pista_estacionar']+Vector((0,0,.35*cos(angle)+1.32*sin(angle)))
    shot(tmp/'pouso.png',(70,10,1.04),-74,28,33.75,(1130,1460))
    join(out/'pista.png',[tmp/'ilha.png',tmp/'pouso.png'],2)
    sc.view_settings.exposure=0


def photos():
    for name in ('aviao_D','aviao'):
        objs,p=setup_plane(name)
        sea()
        shot(tmp/(name+'.png'),(0,-.24,1.615),53,18,14.74,(1340,848))
    join(out/'antes_depois.png',[tmp/'aviao_D.png',tmp/'aviao.png'],2)
    objs,p=setup_plane()
    sea(1.76)
    shot(out/'aviao_34.png',(0,-.176,1.563),58,10.5,14.67,(1800,1080))
    cut(objs)
    # Manter os olhos da máscara e a luz da proa na vista em corte.
    light=next(o for o in objs if o.name=='aviao_gelo')
    light.hide_render=False
    bm=bmesh.new()
    bm.from_mesh(light.data)
    bmesh.ops.delete(bm,geom=[v for v in bm.verts if v.co.z>2],context='VERTS')
    bm.to_mesh(light.data)
    bm.free()
    shot(tmp/'top.png',(0,.08,.9),-90,90,5.57,(1040,966))
    shot(tmp/'crew.png',(0,.04,1.17),53,37,6.16,(1040,966))
    join(out/'passageiros.png',[tmp/'top.png',tmp/'crew.png'],2)
    objs,p=setup_plane(crew=())
    ocean()
    for tilt,suffix in [(0,'_reto'),(12,'')]:
        shot(out/f'aviao_cockpit_fp{suffix}.png',None,-90,tilt,0,(1600,900),p['olho_piloto'],fov)
    for i in range(3):
        traveler(p[f'seat_{i}'],i)
    shot(out/'vista_passageiro.png',None,-90,17,0,(1600,900),p['olho_seat_3'],fov)
    for pose in (False,True):
        objs,p=setup_plane(pose=pose,crew=())
        if pose:
            shot(tmp/'mov.png',(0,-.51,1.55),-68,26,15.13,(1540,917))
        cut(objs)
        shot(tmp/'stick.png' if pose else out/'aviao_cockpit_34.png',
             p['piloto']+Vector((0,.742,.852)),-80,47,2.45,
             (1196,917) if pose else (1560,1170))
    join(out/'aviao_pecas.png',[tmp/'mov.png',tmp/'stick.png'],2)
    objs,p=setup_plane(crew=())
    paths=[]
    for i,(a,b,w) in enumerate(((90,0,15.23),(0,0,11.23),(-90,90,16.27),(-49,-26,15.34))):
        paths.append(tmp/f'ortho{i}.png')
        shot(paths[-1],(0,-.343,1.853),a,b,w,(1216,800))
    join(out/'aviao_folha.png',paths,2)
    traveler((-5.32,3.02,0),0)
    boat=fit(N.load_model(str(REF/'Boat2.json'),ref=True),'ghost')
    boat.location=(-9.265,0,.109)
    boat.rotation_euler.z=-pi/2
    shot(out/'aviao_escala.png',(-2.14,0,1.335),81,34,20.97,(1664,942))
    objs,p=setup_plane(crew=())
    for o in objs:
        o.hide_render=False
        o.visible_shadow=False
        fit(o,'placas' if o.name.startswith('aviao_col_') else 'glass')
    shot(tmp/'col.png',(0,-.482,1.221),54,26,15.76,(1520,932))
    cut(objs)
    for o in objs:
        if o.name.startswith(('aviao_col_asa','aviao_col_ponta')):
            o.hide_render=True
    shot(tmp/'deck.png',(0,.115,.848),-90,62,12.18,(1080,932))
    shot(tmp/'base.png',(0,-.42,1.08),-58,-29,15.76,(1520,932))
    shot(tmp/'esqui.png',(0,-.2,.22),90,-21,12.18,(1080,932))
    join(out/'colisao.png',[tmp/'col.png',tmp/'deck.png',tmp/'base.png',tmp/'esqui.png'],2)


if __name__=='__main__':
    tasks={'fotos':photos,'oficina':office,'pista':strip,'chaves':keys,'giro':orbit}
    for name in sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else tasks:
        tasks[name]()
