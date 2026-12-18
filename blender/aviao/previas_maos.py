"""blender -b --factory-startup --python-exit-code 1 -P blender/aviao/previas_maos.py"""
import sys
from pathlib import Path
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from maos import *


class Skin:
    """Pele linear de prévia, em metros no espaço do IK. Não vai para o jogo."""
    def __init__(self,side):
        rig=HANDS[side]
        bones={b['name']:b for b in rig['transforms']}
        ik=bones[rig['ikBone']]
        self.offsets=[Vector(bones[k]['lp'])*rig['ikLossyScale'][0] for k in rig['fingerOrder']]
        # BakeMesh já aplicou a escala do renderer, até na translação do IK.
        # Subtrair as coordenadas grandes em dupla precisão antes de girar.
        mesh=rig['mesh']
        v=np.array(mesh['v'])-np.array(ik['lp'])*rig['ikLossyScale']
        v=v@np.array(quat(ik['lr']).to_matrix())
        _,idx,inv=np.unique(v,axis=0,return_index=True,return_inverse=True)
        order=idx.argsort()
        self.v=v[idx[order]]
        self.t=order.argsort()[inv][mesh['t']].reshape(-1,3)
        self.rest=list(map(quat,rig['fingersRest']))
        self.bind=np.linalg.inv(self.fk(self.rest))
        self.weights=self.paint(side)
        self.local=np.einsum('bij,nj,nb->bni',self.bind,np.c_[self.v,np.ones(len(self.v))],self.weights)

    def fk(self,rotations):
        matrices=[Matrix.Identity(4)]
        for i,(pos,q) in enumerate(zip(self.offsets,rotations)):
            parent=matrices[-1 if i%3 else 0]
            matrices.append(parent @ Matrix.LocRotScale(pos,q,None))
        return np.array(matrices)

    def deform(self,rotations):
        return np.einsum('bij,bnj->ni',self.fk(rotations)[:,:3],self.local)

    def paint(self,side):
        # Anéis de vértices da malha soldada, por ordem de aparição.
        # A pose original tem as pontas encostadas na palma. Distância ao
        # osso mais próximo ali prenderia as unhas na pele da mão.
        assert len(self.v)==281
        w=np.zeros((281,16))
        w[:,0]=1
        def band(b,amount,*indices):
            ids=list(indices)
            w[ids]=0
            w[ids,b]=amount
            w[ids,b-1 if (b-1)%3 else 0]=1-amount

        r=side=='r'
        band(1,.29,13 if r else 14,23 if r else 24,24 if r else 23,139)
        band(1,.76,12,14 if r else 13,44,45,46,135,138)
        band(2,.48,38,39,40,136,137,142,197 if r else 199,198,267,268)
        band(2,.96,66,196,199 if r else 197,222)
        band(3,.53,67,68,99 if r else 100,133,134,216,217,218,219)
        band(3,1,*range(16,23),55,98,100 if r else 99,215)

        band(4,.28,73 if r else 74,221)
        band(4,.79,43 if r else 42,54,57,58,74 if r else 73,75,76)
        band(5,.46,125,126,181,200,201,203,205 if r else 204,207,208,209,210,211,214,225)
        band(5,.96,191,192,194,204 if r else 205)
        band(6,.55,182,183,202,206)
        band(6,1,0,1,2,9,10,11,15,53,187,188,189,190)

        band(7,.28,271,101)
        band(7,.74,34 if r else 35,65,96 if r else 97,102)
        band(8,.49,77,78,79,95,97 if r else 96,212,213,263,264,265)
        band(8,1,111,114,226,261)
        band(9,.51,112,113,184,227,260,262)
        band(9,1,*range(85,91),166,185,186,229,230,231)

        band(10,.29,35 if r else 36,240)
        band(10,.76,36 if r else 34,42 if r else 43,51,59,60,72)
        band(11,.48,69,70,71,155,156,157,167,168,169,170)
        band(11,1,150 if r else 149,164,165,172,272)
        band(12,.48,147,148 if r else 146,160,161 if r else 163,171)
        band(12,1,*range(3,9),37,50,145,146 if r else 148,149 if r else 150,162,163 if r else 161,173)

        band(13,.39,108 if r else 110,232,28,29 if r else 30,127,250)
        band(13,.85,117,118 if r else 116,233,235)
        band(14,.53,151,152 if r else 154,274,116 if r else 118,273)
        band(14,.88,115,153,154 if r else 152,237 if r else 239,238,244 if r else 243,246,257)
        band(13,.23,269)
        band(14,.69,239 if r else 237)
        band(15,.42,236,242,243 if r else 244,247,248,249,251,252,253,256,258,259)
        band(15,1,31,32,33,56,61,62,63,91,92,93,94,140,141,175,176,254,255,266)
        return w


from previas_final import H,setup_plane,ocean,fit,shot,join,tmp,sc,OUT,bpy,math,subprocess
from mathutils.bvhtree import BVHTree

out=OUT/'maos'
out.mkdir(exist_ok=True,parents=True)
skins={h:Skin(h) for h in HANDS}


def world(p,angles):
    pivot,q=angles.get(p["peca"],(Vector(),Quaternion()))
    return pivot+q@Vector(p['pos']),q@quat(p['rot']),list(map(quat,p['dedos']))


def transforms(prof=0,ail=0,acel=0,flap=0,pull=0):
    return {k:(MARK['piv_'+k]+Vector((0,0,pull if k==START else 0)),q) for k,q in
            [(MAN,turn(Z,-15*ail)@turn(X,-15*prof)),(GAS,turn(X,50*acel)),
             (FLAP,turn(X,40*flap)),(START,Quaternion())]}


def vertices(h,pose):
    pos,q,rotations=pose
    return skins[h].deform(rotations)@np.array(q.to_matrix()).T+pos


def setup():
    objs,p=setup_plane(crew=())
    objects={o.name.removeprefix('aviao_'):o for o in objs}
    for h,s in skins.items():
        mesh=bpy.data.meshes.new(h)
        mesh.from_pydata(s.v.tolist(),[],s.t[:,[0,2,1]].tolist())
        obj=H.new_obj(h,mesh)
        H.paint(obj,lambda *args:'#e9a472')
        objects[h]=fit(obj)
    return objects


def frame(objects,angles,hands):
    for k,(pivot,q) in angles.items():
        m=Matrix.LocRotScale(pivot,q,None)@Matrix.Translation(-MARK['piv_'+k])
        swap=Matrix(((1,0,0,0),(0,0,1,0),(0,1,0,0),(0,0,0,1)))
        objects[k].matrix_world=swap@m@swap
    for h in HANDS:
        objects[h].hide_render=h not in hands
        if h in hands:
            v=vertices(h,hands[h])
            objects[h].data.vertices.foreach_set('co',v[:,[0,2,1]].astype('f').flatten())
            objects[h].data.update()


def closeups():
    objects=setup()
    for k,o in objects.items():
        o.hide_render=True
    files=[]
    for name in ['manche_0','manete_0','flap_1','puxar']:
        pose=poses[name]
        k=pose['peca']
        objects[k].hide_render=False
        a=transforms(flap=1)
        frame(objects,a,{pose['mao']:world(pose,a)})
        p,q=a[k]
        x,y,z=p+q@(ORIGIN[k]-MARK['piv_'+k])
        for az,el in [(-55,34),(75,-17),(158,-22)]:
            if pose['mao']=='l':
                az=180-az
            path=tmp/f'close{len(files)}.png'
            files.append(path)
            shot(path,(x,z,y),az,el,.26,(510,360))
        objects[k].hide_render=True
    join(tmp/'folha.png',files,3)
    filters=[]
    for i,title in enumerate(['Manche','Acelerador','Flaps','Partida']):
        y=i*360
        filters.extend([f'drawbox=x=0:y={y}:w=1530:h=2:color=0x588397:t=fill',
                        f'drawbox=x=12:y={y+12}:w=163:h=36:color=0x132632:t=fill',
                        f'drawbox=x=12:y={y+12}:w=5:h=36:color=0xffb662:t=fill',
                        f"drawtext=text='{title}':x=28:y={y+19}:fontsize=22:fontcolor=0xe2f2fa"])
    subprocess.run(['ffmpeg','-loglevel','error','-y','-i',str(tmp/'folha.png'),
                    '-vf',','.join(filters),'-frames:v','1',str(out/'maos_folha.png')],check=True)


def mix(a,b,t):
    x,q,d=a
    y,r,f=b
    return x.lerp(y,t),q.slerp(r,t),[i.slerp(j,t) for i,j in zip(d,f)]


def rest(h):
    fp=HANDS[h]['restFP']
    camera=turn(X,25)
    return MARK['olho_piloto']+camera@Vector(fp['pos']),camera@quat(fp['rot']),skins[h].rest


def sample(t,keys):
    for a,b in zip(keys,keys[1:]):
        if t<=b[0]:
            u=max(0,(t-a[0])/(b[0]-a[0]))
            return a,b,u*u*(3-2*u)
    return keys[-2],keys[-1],1


def pull_at(t):
    a,b,u=sample(t,clips['partida']['peca']['desliza'])
    return a[3]+(b[3]-a[3])*u


def play(name,t,angles):
    c=clips[name]
    h=c['mao']
    keys=[(key['t'],key['pose'],key['peso']) for key in c['chaves']]
    a,b,u=sample(t,keys)
    def key(k):
        p=world(poses[k[1]],angles)
        return p if k[2]==1 else mix(rest(h),p,k[2])
    return mix(key(a),key(b),u)


def controls(prof,ail,acel,flap,pull=0):
    a=transforms(prof,ail,acel,flap,pull)
    def read(name):
        return world(poses[name],a)
    def row(p):
        return mix(read(stick(p,0)),read(stick(p,int(np.sign(ail)))),abs(ail))
    return a,{'r':mix(row(0),row(int(np.sign(prof))),abs(prof)),
              'l':mix(read('manete_0'),read('manete_1'),acel)}


def tree(v,t):
    return BVHTree.FromPolygons(v.tolist(),t.tolist(),all_triangles=True)


def verify():
    # Interseção triângulo a triângulo contra as peças do HTFM reaberto,
    # na base local da peça em movimento, inclusive entre as chaves.
    bodies={}
    for part in PLANE['parts']:
        k=part['name'][6:]
        if k.startswith('col_'):
            continue
        v=np.array(part['v']).reshape(-1,3)
        t=np.array(part['t']).reshape(-1,3)
        if k not in (MAN,GAS,FLAP,START):
            keep=((v>[-1.38,.78,.14])&(v<[-.01,1.96,1.73])).all(1)
            t=t[keep[t].any(1)]
        if len(t):
            bodies[k]=tree(v,t)
    errors={}
    def check(label,t,a,hands):
        hands_v={h:vertices(h,p) for h,p in hands.items()}
        other={}
        for h,v in hands_v.items():
            hand=tree(v,skins[h].t)
            for k,body in {**bodies,**other}.items():
                local=hand
                if k in a:
                    pivot,q=a[k]
                    local=tree((v-pivot)@np.array(q.to_matrix())+MARK['piv_'+k],skins[h].t)
                hits=local.overlap(body)
                if hits:
                    errors.setdefault((label,h,k),[]).append((round(float(t),4),len(hits)))
            other[h]=hand
    for p in np.linspace(-1,1,9):
        for u in np.linspace(-1,1,9):
            for g in [0,.5,1]:
                check('manche',p,*controls(p,u,g,g))
    for name,c in clips.items():
        for t in np.linspace(0,c['duracao'],int(480*c['duracao'])+1):
            a,hands=controls(0,0,0,int(name=='flap_volta'),pull_at(t) if name=='partida' else 0)
            hands[c['mao']]=play(name,t,a)
            check(name,t,a,hands)
    for t in np.linspace(0,1,41):
        a,hands=controls(0,0,0,t)
        hands['r']=mix(world(poses['flap_0'],a),world(poses['flap_1'],a),t)
        check('flap',t,a,hands)
        for h,name in [('r','manche'),('l','manete')]:
            hands[h]=mix(world(poses[name+'_0'],a),world(poses[name+'_aperto'],a),t)
        check('aperto',t,a,hands)
    # O tranco é aditivo. Aplicar a diferença em relação ao neutro,
    # inclusive nos cantos onde o punho já está em flexão.
    for p in np.linspace(-1,1,9):
        for u in np.linspace(-1,1,9):
            for g in np.linspace(0,1,11):
                a,hands=controls(p,u,g,0)
                for h,n in [('l','manete'),('r','manche')]:
                    pos,rot,_=hands[h]
                    p0,r0,_=world(poses[n+'_0'],a)
                    pt,rt,ft=world(poses[n+'_aperto'],a)
                    hands[h]=pos+(pt-p0),rot@r0.inverted()@rt,ft
                check('tranco',p,a,hands)
    for i in range(315):
        check('vídeo',i,*sequence(i/30))
    for key,events in errors.items():
        print(key,len(events),events[0],events[-1],max(events,key=lambda x:x[1]))
    assert not errors
    print('Sem interseções nos comandos e clipes.')


def sequence(t):
    # Uma volta pelo perímetro da grade do manche, com as duas passagens
    # pelo centro. A alavanca faz uma parada no primeiro dente dos flaps.
    course=[(0,0,0),(.86,0,0),(1.3,-1,0),(1.79,-1,-1),(2.26,0,-1),
            (2.73,1,-1),(3.2,1,0),(3.67,1,1),(4.14,0,1),(4.61,-1,1),(5.1,0,0)]
    def track(keys):
        a,b,u=sample(t,keys)
        return [x+(y-x)*u for x,y in zip(a[1:],b[1:])]
    prof,ail=track(course)
    gas,=track([(0,0),(1.38,0),(3.54,1),(4.3,1),(5.17,0)])
    flap,=track([(0,0),(5.77,0),(6.09,.5),(6.27,.5),(6.57,1)])
    a,hands=controls(prof,ail,gas,flap,pull_at(t-7.3))
    if t<=.67:
        for h in hands:
            hands[h]=play('pegar_'+h,t-(.13 if h=='r' else .21),a)
    elif 5.44<=t<5.69:
        hands['r']=play('flap_ida',t-5.44,a)
    elif 5.69<=t<6.69:
        hands['r']=mix(world(poses['flap_0'],a),world(poses['flap_1'],a),flap)
    elif 6.69<=t<6.99:
        hands['r']=play('flap_volta',t-6.69,a)
    elif 7.3<=t<8.6:
        hands['l']=play('partida',t-7.3,a)
    elif 8.8<=t<9.57:
        w,=track([(8.8,0),(8.91,1),(9.06,.4),(9.17,1),(9.33,.98),(9.57,0)])
        for h,n in [('r','manche'),('l','manete')]:
            hands[h]=mix(hands[h],world(poses[n+'_aperto'],a),w)
    elif t>=9.79:
        for h in hands:
            hands[h]=play('soltar_'+h,t-(9.87 if h=='r' else 9.79),a)
    return a,hands


def movie(side=False):
    objs=setup()
    sc.view_settings.exposure=-.48
    sc.render.use_persistent_data=True
    sc.render.image_settings.compression=8
    bg=sc.world.node_tree.nodes['Background'].inputs[0]
    bg.default_value=(.033,.072,.112,1) if side else (.51,.758,.895,1)
    size=(1280,720)
    title='lado' if side else 'piloto'
    moving=['r','l',GAS,MAN,FLAP,START]
    fps=30
    sc.render.film_transparent=False
    sc.render.image_settings.color_mode='RGB'
    if side:
        # Corte lateral visto do nariz. Isolar as peças que tapariam os dedos.
        camera=((-.68,1.067,1.26),40,13,1.75,size)
        # Deixar visíveis as bases das duas alavancas e a guia da partida.
        import bmesh
        mesh=objs['cockpit'].data
        bm=bmesh.new()
        bm.from_mesh(mesh)
        def keep(p):
            x,y,z=p
            return ((1.50<y<1.68 and abs(x+1.16)<.042 and abs(z-1.198)<.043)
                    or (.945<z<1.209 and (x<-.95 or x>-.41) and abs(y-1.17)<.14 and abs(abs(x+.68)-.508)<.055))
        bmesh.ops.delete(bm,geom=[v for v in bm.verts if not keep(v.co)],context='VERTS')
        bm.to_mesh(mesh)
        bm.free()
        moving.append('cockpit')
    else:
        ocean()
        fov=math.degrees(2*math.atan(math.tan(radians(RIG['camera']['fov']/2))*16/9))
        camera=(None,-90,25,0,size,MARK['olho_piloto'].xzy,fov)
        for k in moving:
            objs[k].hide_render=True
        sc.cycles.samples=48
        shot(tmp/'cockpit.png',*camera)
        sc.render.film_transparent=True
        sc.render.image_settings.color_mode='RGBA'
    for o in sc.objects:
        o.hide_render=o.name not in ['aviao_'+k for k in moving]+['l','r']
    end=[v for v in objs[START].data.vertices if v.co.y>MARK['piv_partida'].z+.20]
    sc.cycles.samples=10 if side else 8
    for i in range(315):
        a,hands=sequence(i/fps)
        frame(objs,a,hands)
        if not side:
            # O cockpit é a camada de fundo. Ocultar a cauda do êmbolo que
            # fica atrás da boca da guia, inclusive durante a puxada.
            cap=MARK['piv_partida'].z-.006-objs[START].location.y
            for vertex in end:
                vertex.co.y=cap
            objs[START].data.update()
        shot(tmp/f'{i:03}.png',*camera)
    args=['ffmpeg','-loglevel','error','-y']
    if not side:
        args+=['-loop','1','-framerate',str(fps),'-i',str(tmp/'cockpit.png')]
    args+=['-framerate',str(fps),'-i',str(tmp/'%03d.png')]
    if not side:
        args+=['-filter_complex','[0:v][1:v]overlay=shortest=1']
    else:
        cards=[(0,'Pegar'),(.82,'Manche e acelerador'),(5.34,'Flaps'),(7.2,'Partida'),
               (8.72,'Aperto'),(9.69,'Soltar'),(10.5,'')]
        args+=['-vf',','.join(
            f"drawtext=text='{label}':x=44:y=40:fontsize=30:fontcolor=0xcfeaf2:enable='gte(t,{t})*lt(t,{end})'"
            for (t,label),(end,_) in zip(cards,cards[1:]))]
    subprocess.run(args+['-c:v','libx264','-crf','15','-pix_fmt','yuv420p','-movflags','+faststart',
                         str(out/('maos_'+title+'.mp4'))],check=True)


if __name__=='__main__':
    data=json.loads(FILE.read_text())
    poses.update(data['poses'])
    clips.update(data['clipes'])
    args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else ['teste','folha','piloto','lado']
    if 'teste' in args:
        verify()
    if 'folha' in args:
        sc.view_settings.exposure=-.4
        sc.world.node_tree.nodes['Background'].inputs[0].default_value=(.036,.086,.128,1)
        closeups()
    for view in ('piloto','lado'):
        if view in args:
            movie(view=='lado')
