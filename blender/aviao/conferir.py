"""Verificações das malhas exportadas. blender -b -P blender/aviao/conferir.py"""
import sys,os
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.dirname(__file__))
from previas import model
from kit import *
from hangar import SITE,SPAWN,F,YAW
from mathutils.bvhtree import BVHTree
import numpy as np

def tree(obj,transform=None):
    T=obj.matrix_world if transform is None else transform
    return BVHTree.FromPolygons([T@v.co for v in obj.data.vertices],[p.vertices[:] for p in obj.data.polygons],all_triangles=True)

def altitude(b,x,y):
    hit=b.ray_cast((x,y,40),(0,0,-1))[0]
    return hit.z if hit is not None else -100

def survey():
    H.clear_scene()
    island,_=model('island_geleira')
    hangar,m=model('prop_hangar_aviao')
    T=Matrix.Translation(SITE)@Matrix.Rotation(-radians(YAW),4,'Z')
    trees=[tree(o) for o in island]
    for o in hangar:
        world=tree(o,T)
        for i,b in enumerate(trees[1:],1):
            assert not world.overlap(b),(o.name,island[i].name)
    x,y,z=T@m['aviao_spawn']
    print('spawn',x,y,'fundo',altitude(trees[0],x,y))
    assert -6<altitude(trees[0],x,y)<-2
    for ix in range(121):
        for dy in range(-14,15):
            assert all(altitude(b,x+ix*.5,y+dy*.5)<0 for b in trees)
    # Maior envelope, pousado e no cavalete. Verifica interseções reais.
    recinto={o.name:tree(o) for o in hangar}
    for k in 'ABC':
        aircraft,points=model('aviao_'+k)
        for parking in ('aviao_terra','aviao_inacabado','aviao_spawn'):
            pose=Matrix.Translation(m[parking])
            if parking=='aviao_terra':
                pose=pose@Matrix.Rotation(math.atan(.17/2.28),4,'X')
            for o in aircraft:
                b=tree(o,pose)
                for part,other in recinto.items():
                    assert not b.overlap(other),(k,parking,o.name,part)
    # Amostras a cada 25 cm, no eixo e nas duas bordas.
    def top(x,y):
        return max(altitude(b,x,y) for b in trees)
    for x,y,a in [(-37.33,19,22),(-34.67,18,21),(5,5,90)]:
        u,v=sin(radians(a)),cos(radians(a))
        for w in (0,1.3,2.5,5.5,6.5):
            z=[top(x+d*u+offset*v,y+d*v-offset*u)
               for offset in np.linspace(-w,w,round(10*w)+1) for d in np.linspace(-12.5,12.5,101)]
            print('faixa',x,y,a,w,min(z),max(z))
        for t in (-12.5,12.5):
            px,py=x+t*u,y+t*v
            print('extremo',px,top(px,py),py)

def test(k):
    H.clear_scene()
    objs,m=model('aviao_'+k)
    data=json.loads((MODELS/('aviao_'+k+'.htfm')).read_text())
    assert all(p['collider']=='none' for p in data['parts'])
    assert len(m)==55 and len(objs)==28
    assert abs((m['olho_piloto']-m['piloto']).z-1.65)<1e-4
    assert triangles(data)<=16000
    by_name={o.name[6:]:tree(o) for o in objs}
    assert len([n for n in by_name if 'piv_'+n in m])==18
    for o in objs:
        part=o.name[6:]
        if 'piv_'+part in m:
            pt=m['piv_'+part]
            if part!='bolinha':
                d=m['eixo_'+part]-pt
                direction={'helice':Y,'leme':Z,'bussola':Z,'ponteiro_vel':(0,-1,0),'ponteiro_alt':(0,-1,0)}
                assert (d-Vector(direction.get(part,X))).length<1e-4,part
                if part in ('amuleto','manche'):
                    assert (m['eixo_'+part+'_rol']-pt-Vector(Y)).length<1e-4
            coords=[v.co for v in o.data.vertices]
            dist=min((v-pt).length for v in coords)
            assert dist<.105,(k,part,dist)
            if part=='helice':
                radius=max((v-pt).cross(Vector(Y)).length for v in coords)
                assert pt.z-radius>=.6
                print('folga hélice',pt.z-radius)
            if part=='manche':
                for a in range(-15,16,5):
                    for r in range(-15,16,5):
                        rot=Matrix.Rotation(radians(r),4,'Y')@Matrix.Rotation(radians(a),4,'X')
                        T=Matrix.Translation(pt)@rot@Matrix.Translation(-pt)
                        hits=tree(o,T).overlap(by_name['cockpit'])
                        assert all(o.data.polygons[i].center.z<pt.z+.32 for i,j in hits),(k,a,r)
            if part.startswith(('flap_','aileron_')) or part in ('leme','profundor'):
                wing=part.startswith(('flap_','aileron_'))
                course=[0,17,35] if part.startswith('flap_') else [-22,0,22] if wing else [-25,0,25]
                for angle in course:
                    T=Matrix.Translation(pt)@Matrix.Rotation(radians(angle),4,d)@Matrix.Translation(-pt)
                    hits=tree(o,T).overlap(by_name['asa' if wing else 'cauda'])
                    # Os pinos atravessam a parte móvel junto à dobradiça.
                    for i,j in hits:
                        radius=min((coords[n]-pt).cross(d).length for n in o.data.polygons[i].vertices)
                        assert radius<.081,(k,part,angle,radius)
    for key,v in m.items():
        if key.startswith('apoio_') or key=='quilha_degrau':
            assert min(b.find_nearest(v)[3] for b in by_name.values())<1e-4,key
    print(k,triangles(data),data['bounds'])
    return set(m),set(o.name for o in objs)

if __name__=='__main__':
    assert test('A')==test('B')==test('C')
    survey()
