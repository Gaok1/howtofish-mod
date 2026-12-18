"""blender -b --factory-startup --python-exit-code 1 -P blender/aviao/previas_proa.py -- /caminho/aviao_anterior.htfm"""
import os
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.dirname(__file__))
from previas_final import *
from previas_ajustes import screen

out=OUT/'proa'
out.mkdir(exist_ok=True)


def exterior(before):
    for i,name in enumerate((str(before.resolve().with_suffix('')),'aviao')):
        setup_plane(name,crew=())
        sea()
        shot(tmp/f'proa{i}.png',(.21,3.77,1.02),59,8,3.28,(1280,928))
    join(out/'proa_antes_depois.png',[tmp/'proa0.png',tmp/'proa1.png'],2)
    setup_plane()
    sea(1.76)
    shot(out/'aviao_34.png',(0,-.176,1.563),58,10.5,14.67,(1800,1080))


def collision():
    objs,_=setup_plane(crew=())
    cut(objs)
    for o in objs:
        if o.name.startswith(('aviao_col_asa','aviao_col_ponta')):
            continue
        o.hide_render=False
        o.visible_shadow=False
        fit(o,'placas' if o.name.startswith('aviao_col_') else 'glass')
    shot(tmp/'deck.png',(0,2.63,.86),51,33,5.48,(1280,960))
    shot(tmp/'perfil.png',(0,2.66,.68),0,0,3.74,(1280,960))
    join(out/'colisao_proa.png',[tmp/'deck.png',tmp/'perfil.png'],2)


def cockpit():
    _,p=setup_plane(crew=())
    ocean()
    screen(p)
    for tilt in (0,12):
        shot(tmp/f'fp{tilt}.png',None,-90,tilt,0,(1920,1080),p['olho_piloto'],fov)
    subprocess.run(['ffmpeg','-loglevel','error','-y','-i',str(tmp/'fp0.png'),'-i',str(tmp/'fp12.png'),
                    '-filter_complex','vstack','-frames:v','1',str(out/'cockpit_fp.png')],check=True)


if __name__=='__main__':
    exterior(Path(sys.argv[sys.argv.index('--')+1]))
    collision()
    cockpit()
