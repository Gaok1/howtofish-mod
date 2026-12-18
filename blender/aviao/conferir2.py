"""Validação após a gravação. blender -b --factory-startup --python-exit-code 1 -P blender/aviao/conferir2.py"""
import os
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.dirname(__file__))
from conferir import tree, model, BVHTree
from kit import *
from itertools import combinations

def cylinder(pt,r,h):
    # Prisma circunscrito, com a base um décimo de milímetro acima do assoalho.
    n=64
    rings=[[Vector(pt)+Vector((r*cos(i*tau/n)/cos(pi/n),r*sin(i*tau/n)/cos(pi/n),z))
            for i in range(n)] for z in (.0001,h)]
    g=loft(rings,FUR)
    return BVHTree.FromPolygons(g.v,g.f)

def verify(k):
    H.clear_scene()
    objs,m=model('aviao_'+k)
    d=json.loads((MODELS/f'aviao_{k}.htfm').read_text())
    parts={o.name[6:]:o for o in objs}
    trees={n:tree(o) for n,o in parts.items()}
    ref=json.loads((MODELS/'aviao_A.htfm').read_text())['markers']
    assert set(m)==set(ref)|{'embarque_traseiro'}|{f'{prefix}seat_{i}' for i in range(4) for prefix in ('','olho_')}
    assert len([n for n in m if n.startswith('piv_')])==18
    assert d['axis']=='world' and all(not mk['rotY'] for mk in d['markers'].values())
    assert len(parts)==len(d['parts']) and all(p['name'].startswith('aviao_') for p in d['parts'])
    visual=col=inside=0
    ext={'helice','leme','profundor','flap_l','flap_r','aileron_l','aileron_r'}
    xyz=[]
    for p in d['parts']:
        n=p['name'][6:]
        t=len(p['t'])//3
        if n.startswith('col_'):
            col+=t
            assert p['collider'] in ('mesh','box')
            mesh=parts[n].data
            verts={tuple(v.co) for v in mesh.vertices}
            assert 4<=len(verts)<=20
            assert 4<=t<=36
            for face in mesh.polygons:
                assert face.area>1e-7 and max((Vector(v)-face.center).dot(face.normal) for v in verts)<1e-4,(k,n)
        else:
            visual+=t
            if n in ('cockpit','pocos','luz_painel','vidro') or ('piv_'+n in m and n not in ext):
                inside+=t
            assert p['collider']=='none'
            xyz.extend(v.co.copy() for v in parts[n].data.vertices)
    span,length,height=[max(a)-min(a) for a in zip(*xyz)]
    assert abs(min(v.z for v in xyz)+.35)<1e-4
    assert 12<=span<=15 and 8<=length<=10 and inside<=7000 and visual<=18000 and col<=1500
    seats=[m[f'seat_{i}'] for i in range(4)]
    assert (seats[0],seats[1],m['olho_seat_0'])==(m['piloto'],m['passageiro'],m['olho_piloto'])
    sep=min((a-b).xy.length for a,b in combinations(seats,2))
    assert sep>=.8
    bodies=[cylinder(pt,.3,2.25) for pt in seats]
    for i,pt in enumerate(seats):
        eye=m[f'olho_seat_{i}']
        assert (eye-pt-Vector(Z)*1.65).length<1e-5
        for j in range(16):
            foot=pt+Vector((.3*cos(tau*j/16),.3*sin(tau*j/16),0))
            assert any(b.find_nearest(foot)[3]<1e-5 for n,b in trees.items() if n.startswith('col_piso'))
        body=bodies[i]
        for j,other in enumerate(seats):
            if i!=j and other.y>eye.y:
                assert abs(eye.x-other.x)>.25 or eye.z>other.z+1.8,(k,i,j,'visibilidade')
        for name,b in trees.items():
            assert not body.overlap(b),(k,i,name,'volume livre')
            if name.startswith('col_'):
                # Inclui peças inteiramente contidas no cilindro ou que o englobam.
                mesh=parts[name].data
                assert all((v.co-pt).xy.length>=.3 or not 0.0001<v.co.z-pt.z<2.25
                           for v in mesh.vertices)
                assert any((eye-face.center).dot(face.normal)>0 for face in mesh.polygons)
            assert b.ray_cast(eye,Y)[0] is None,(k,i,name,'horizonte')
    for n,v in m.items():
        if n.startswith('apoio_') or n=='quilha_degrau':
            assert min(t.find_nearest(v)[3] for name,t in trees.items() if not name.startswith('col_'))<1e-4,n
    angle=math.atan(.17/(-1.32-m['apoio_cauda'].y))
    assert min((v.z+.35)*cos(angle)+(v.y+1.32)*sin(angle) for v in xyz)>-1e-4
    for name in [n[4:] for n in m if n.startswith('piv_')]:
        obj=parts[name]
        pt=m['piv_'+name]
        assert min((v.co-pt).length for v in obj.data.vertices)<.105,name
        if name=='bolinha': continue
        axis=m['eixo_'+name]-pt
        assert (axis-Vector({'helice':Y,'leme':Z,'bussola':Z,'ponteiro_vel':(0,-1,0),
                             'ponteiro_alt':(0,-1,0)}.get(name,X))).length<1e-5
        if name in ('amuleto','manche'):
            assert (m['eixo_'+name+'_rol']-pt-Vector(Y)).length<1e-5
        if name=='helice':
            radius=max((v.co-pt).cross(axis).length for v in obj.data.vertices)
            clearance=pt.z-radius
            assert clearance>=.6
            for seat in seats:
                assert abs(pt.y-seat.y)>.7 or clearance>seat.z+2.25
        if name not in ext|{'manche','amuleto','sino'}: continue
        angles=range(-25,26,5)
        if name.startswith('aileron'): angles=range(-22,23,2)
        if name.startswith('flap'): angles=range(0,36,5)
        if name=='helice': angles=range(0,360,10)
        rolls=[0]
        if name=='manche':
            angles=rolls=range(-15,16,5)
        elif name=='amuleto':
            angles=rolls=range(-35,36,5)
        for a in angles:
            for r in rolls:
                rot=Matrix.Rotation(radians(r),4,Y)@Matrix.Rotation(radians(a),4,axis)
                moving=tree(obj,Matrix.Translation(pt)@rot@Matrix.Translation(-pt))
                if name!='manche':
                    assert all(not body.overlap(moving) for body in bodies),(k,name,a)
                for other,b in trees.items():
                    if other==name or other.startswith('col_'):continue
                    for j,_ in moving.overlap(b):
                        face=obj.data.polygons[j]
                        dist=min((obj.data.vertices[v].co-pt).cross(axis).length for v in face.vertices)
                        assert dist<(.21 if name=='helice' else .082) or (name=='manche' and face.center.z<pt.z+.321),(k,name,a,r,other,dist)
    hangar,markers=model('prop_hangar_aviao')
    enclosure={o.name:tree(o) for o in hangar}
    for mode in ['aviao_terra','aviao_inacabado','aviao_spawn']:
        pose=Matrix.Translation(markers[mode])
        if mode=='aviao_terra':
            pose=pose@Matrix.Rotation(angle,4,X)
        for name,o in parts.items():
            if name.startswith('col_'):continue
            moved=tree(o,pose)
            for n,b in enclosure.items():
                assert not moved.overlap(b),(k,mode,name,n)
    print(k,'visual, interior, col, total',visual,inside,col,visual+col,'dimensões',span,length,height,
          'hélice',clearance,'menor separação',sep)

if __name__=='__main__':
    for k in 'DEF':
        verify(k)
