"""blender -b --factory-startup --python-exit-code 1 -P blender/aviao/previas_ajustes.py -- /caminho/aviao_anterior.htfm"""
import os
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.dirname(__file__))
from previas_final import *

out=OUT/'ajustes'
out.mkdir(exist_ok=True)


def screen(p):
    """Imagem de teste construída só na cena de prévia, nos eixos do JSON."""
    center=p['radar_centro']
    x=p['radar_direita']-center
    z=p['radar_cima']-center
    normal=x.cross(z).normalized()
    g=Geo()

    def polar(r,a,d):
        return center+r*(x*cos(a)+z*sin(a))+d*normal

    def arc(inner,outer,d,color,start=0,end=tau,steps=96):
        for i in range(steps):
            a=start+(end-start)*i/steps
            b=start+(end-start)*(i+1)/steps
            pts=[polar(outer,a,d),polar(outer,b,d)]
            if inner:
                pts.append(polar(inner,b,d))
            pts.append(polar(inner,a,d))
            g.f.append(tuple(range(len(g.v),len(g.v)+len(pts))))
            g.v.extend(pts)
            g.c.append(color)

    arc(0,1,0,'#073026')
    angle=radians(48)
    for j,c in enumerate(('#0a4333','#0c5735','#137743','#239554')):
        arc(0,.94,.0001,c,angle-(4-j)*.14,angle-(3-j)*.14,6)
    for r in (.31,.62,.93):
        arc(r-.016,r,.0002,'#3fac72')
    for i in range(32):
        a=i*tau/32
        arc(.84 if i%4==0 else .89,.93,.0003,'#8add9b',a-.013,a+.013,1)
    g.add(rod(polar(0,0,.0006),polar(.934,angle,.0006),.0018,'#89ffae'))
    for u,v,c in [(-.47,.3,'#ff6143'),(.12,.43,'#fff060'),(.37,-.48,'#5deaff')]:
        g.add(oval(center+x*u+z*v+normal*.002,(.008,)*3,c))
    fit(realize(g,'teste_radar'),'glow')


def label(name,point,color):
    # A legenda fica de frente para a câmera ortográfica, abaixo da esfera.
    angle=radians(35)
    rot=Matrix.Rotation(angle,3,'X')
    center=point+rot@Vector((0,-.115,1.1))
    bg=block((0,0,0),(.355,.061,.005),INK)
    bg.add(block((-.167,0,.003),(.009,.044,.002),color))
    fit(realize(bg.xf(rot).mv(*center),'fundo')).visible_shadow=False
    text=bpy.data.curves.new(name,'FONT')
    text.body=name
    text.align_x='CENTER'
    text.align_y='CENTER'
    text.size=.039
    obj=H.new_obj('legenda',text)
    obj.rotation_euler.x=angle
    obj.location=center+rot@Vector((.006,0,.006))
    obj.visible_shadow=False


def cockpit_views():
    objs,p=setup_plane(crew=())
    cut(objs)
    shot(out/'cockpit_34.png',(-.651,1.555,1.387),-72,23,1.863,(1680,1010))
    colors={'mao_manche':'#ffdb24','mao_acelerador':'#5aff92','mao_flap':'#ff4569',
            'pe_pedal_l':'#29ceff','pe_pedal_r':'#ba69ff'}
    for name,color in colors.items():
        fit(realize(ball(.067 if name.startswith('mao') else .044,color,3).mv(*p[name]),name))
        label(name,p[name],color)
    shot(out/'maos.png',(-.68,1.1,.817),-90,55,1.872,(1500,1312))

    objs,p=setup_plane(crew=())
    ocean()
    screen(p)
    for tilt in (0,12):
        shot(tmp/f'fp{tilt}.png',None,-90,tilt,0,(1920,1080),p['olho_piloto'],fov)
    subprocess.run(['ffmpeg','-loglevel','error','-y','-i',str(tmp/'fp0.png'),'-i',str(tmp/'fp12.png'),
                    '-filter_complex','vstack','-frames:v','1',str(out/'cockpit_fp.png')],check=True)


def exterior(before):
    assert 'radar_centro' not in json.loads(before.read_text())['markers']
    for i,name in enumerate([str(before.resolve().with_suffix('')),'aviao']):
        setup_plane(name,crew=())
        sea()
        shot(tmp/f'cara{i}.png',(0,3.975,1.127),64,8,2.16,(1080,864))
    join(out/'cara_antes_depois.png',[tmp/'cara0.png',tmp/'cara1.png'],2)
    setup_plane()
    sea(1.76)
    shot(out/'aviao_34.png',(0,-.176,1.563),58,10.5,14.67,(1800,1080))


if __name__=='__main__':
    if '--' in sys.argv:
        exterior(Path(sys.argv[sys.argv.index('--')+1]))
    cockpit_views()
