"""Prévias dos JSON reabertos. Uso: blender -b -P blender/aviao/previas.py [-- A B C folha oficina pena npc]"""
import os,sys,tempfile,subprocess
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.dirname(__file__))
from kit import *

TMP=tempfile.TemporaryDirectory()
tmp=Path(TMP.name)
sc=bpy.context.scene
sc.render.engine='CYCLES'
sc.cycles.samples=int(os.getenv('SAMPLES',24))
sc.cycles.max_bounces=0
sc.cycles.transparent_max_bounces=10
sc.cycles.use_denoising=False
sc.view_settings.view_transform='Standard'
sc.render.image_settings.file_format='PNG'
sc.render.image_settings.color_mode='RGB'
sc.render.resolution_percentage=100
sc.world=bpy.data.worlds.new('Norte')
sc.world.use_nodes=True
sc.world.node_tree.nodes.get('Background').inputs[0].default_value=(.51,.758,.895,1)
sc.world.cycles.sampling_method='NONE'
OUT.mkdir(exist_ok=True,parents=True)

def material(kind):
    mat=bpy.data.materials.get(kind)
    if mat:return mat
    mat=bpy.data.materials.new(kind)
    mat.use_nodes=True
    nt=mat.node_tree
    nt.nodes.clear()
    new=nt.nodes.new
    link=nt.links.new
    tex=new('ShaderNodeTexImage')
    tex.image=bpy.data.images.load(H.PALETTE_PATH,check_existing=True)
    tex.interpolation='Closest'
    diffuse=new('ShaderNodeBsdfDiffuse')
    em=new('ShaderNodeEmission')
    em.inputs[1].default_value={'glow':1.25,'ghost':.83,'mar':.503,'neve':.53}.get(kind,.424)
    for node in [diffuse,em]:link(tex.outputs[0],node.inputs[0])
    add=new('ShaderNodeAddShader')
    link(em.outputs[0],add.inputs[0])
    link(diffuse.outputs[0],add.inputs[1])
    surf=add
    if kind in ('glass','ghost'):
        surf=new('ShaderNodeMixShader')
        surf.inputs[0].default_value=.123 if kind=='glass' else .42
        link(new('ShaderNodeBsdfTransparent').outputs[0],surf.inputs[1])
        link(add.outputs[0],surf.inputs[2])
    link(surf.outputs[0],new('ShaderNodeOutputMaterial').inputs[0])
    return mat

def fit(o,kind=None):
    kind=kind or o.get('htf_mat','default')
    o.data.materials.clear()
    o.data.materials.append(material(kind))
    return o

def model(name,pose=False):
    data=json.loads((MODELS/(name+'.htfm')).read_text())
    markers={k:Vector((x,z,y)) for k,rec in data['markers'].items() for x,y,z in [rec['pos']]}
    objs=[]
    angles=dict(aileron_l=-22,aileron_r=22,flap_l=35,flap_r=35,leme=25,profundor=-25,manche=-15,
                acelerador=-50,alavanca_flap=-40,pedal_l=15,pedal_r=-15,sino=25,amuleto=-35,
                ponteiro_alt=-200,ponteiro_vel=-220,bussola=80,helice=37)
    for p in data['parts']:
        v,t,uv=p['v'],p['t'],p['uv']
        mesh=bpy.data.meshes.new(p['name'])
        mesh.from_pydata(list(zip(v[::3],v[2::3],v[1::3])),[],list(zip(t[::3],t[2::3],t[1::3])))
        layer=mesh.uv_layers.new()
        for loop in mesh.loops:
            i=loop.vertex_index*2
            layer.data[loop.index].uv=uv[i:i+2]
        o=fit(H.new_obj(p['name'],mesh,p['material']))
        objs.append(o)
        key=p['name'].removeprefix('aviao_')
        if pose and key in angles:
            pt=markers['piv_'+key]
            axis=markers['eixo_'+key]-pt
            rot=Matrix.Rotation(radians(angles[key]),4,axis)
            if key=='manche':rot=Matrix.Rotation(radians(15),4,markers['eixo_manche_rol']-pt)@rot
            mesh.transform(Matrix.Translation(pt)@rot@Matrix.Translation(-pt))
        if pose and key=='bolinha':o.location.x=.05
    return objs,markers

def person(pt,angle=0,helio=False,rest=False,scale=1.8):
    pose=[Matrix.Identity(4) for _ in N.BONES]
    if not rest:
        for i,s in [(6,-1),(9,1)]:
            pose[i:i+3]=[N._rot_about(N.PIVOT[N.BONES[i]],'Y',74*s)]*3
    o=fit(N.load_model(str(MODELS/'npc_mecanico.htfm' if helio else REF/'Character.json'),pose,not helio))
    o.scale=(scale/1.368,)*3
    o.rotation_euler.z=radians(angle)
    o.location=pt
    return o

def ground(snow=False,width=23):
    rng=random.Random(96)
    g=Geo()
    g.add(block((0,0,-.05),(1500,1500,.1),'#d3e9f6' if snow else '#398ca8'))
    for i in range(170):
        x,y=rng.uniform(-width,width),rng.uniform(-width,width)
        r=rng.uniform(.16,.87)*width/13
        g.add(oval((x,y,-.002),(r,r*rng.uniform(.04,.24),.008),rng.choice([FUR,DOWN] if snow else ['#67b5c7','#4999b9'])))
    fit(realize(g,'gelo' if snow else 'mar'),'neve' if snow else 'mar')

def shot(path,at,az,el,width,size=(1400,900),eye=None,fov=80,shift=0):
    cam=bpy.data.cameras.new('lente')
    obj=H.new_obj('camera',cam)
    cam.clip_start=.006
    cam.clip_end=1400
    if eye is None:
        cam.type='ORTHO'
        cam.ortho_scale=width
    else:
        cam.angle=radians(fov)
    a,b=radians(az),radians(el)
    ray=Vector((cos(a)*cos(b),sin(a)*cos(b),sin(b)))
    obj.location=Vector(at)+ray*138 if eye is None else Vector(eye)
    obj.rotation_euler=(pi/2-b,0,a+pi/2)
    cam.shift_y=shift
    sc.camera=obj
    for i,(angle,power) in enumerate([((32,-29,18),1.46),((-49,36,0),.46)]):
        lamp=bpy.data.lights.new('lua','SUN')
        lamp.energy=power
        lamp.angle=.124
        sun=H.new_obj('luz',lamp)
        sun.rotation_euler=Euler(tuple(map(radians,angle)))
        if i:lamp.use_shadow=False
    sc.render.resolution_x,sc.render.resolution_y=size
    sc.render.filepath=str(path)
    bpy.ops.render.render(write_still=True)
    for o in list(sc.objects):
        if o.type in ('LIGHT','CAMERA'):bpy.data.objects.remove(o,do_unlink=True)

def join(out,files,cols):
    args=['ffmpeg','-loglevel','error','-y']
    for f in files:args+=['-i',str(f)]
    rows=len(files)//cols
    filt=''.join(''.join('[%d:v]'%(i*cols+j) for j in range(cols))+f'hstack={cols}[r{i}];' for i in range(rows))
    filt+=''.join(f'[r{i}]' for i in range(rows))+f'vstack={rows}' if rows>1 else '[r0]null'
    subprocess.run(args+['-filter_complex',filt,'-frames:v','1',str(out)],check=True)

def pilot(k,out,pose=False):
    H.clear_scene()
    objs,p=model('aviao_'+k,pose)
    f=p['piloto'].z
    ground()
    if not pose:
        shot(out/'cockpit_fp.png',None,-90,13,0,(1600,900),p['olho_piloto'])
    # corte apenas para a câmera superior
    for o in objs:
        if o.name in ('aviao_asa','aviao_motor','aviao_helice','aviao_flap_r','aviao_flap_l','aviao_gelo'):o.hide_render=True
    shot(tmp/'stick.png' if pose else out/'cockpit_34.png',(.003,.755,f+.844),-85,51,2.39,(1100,820) if pose else (1560,1170))

def external(k,out):
    H.clear_scene()
    objs,p=model('aviao_'+k)
    person(p['piloto'])
    ground()
    shot(out/'externo_34.png',(0,-.12,1.447),55,17,13.22,(1600,1000))
    H.clear_scene()
    objs,p=model('aviao_'+k)
    ground(True)
    for o in objs:
        o.rotation_euler.x=math.atan(.17/2.28)
        o.location.z=.35*cos(o.rotation_euler.x)+1.32*sin(o.rotation_euler.x)
    shot(out/'em_terra.png',(0,-.37,1.904),24,10,11.89,(1600,900))
    H.clear_scene()
    model('aviao_'+k)
    paths=[]
    for i,(a,b,w) in enumerate(((90,0,14.25),(0,0,10.78),(-90,90,14.6),(-49,-29,13.28))):
        paths.append(tmp/('o%d.png'%i))
        shot(paths[-1],(0,-.324,1.591),a,b,w,(1140,705))
    join(out/'externo_folha.png',paths,2)
    H.clear_scene()
    model('aviao_'+k)
    person((-4.01,3.18,0),-27)
    boat=fit(N.load_model(str(REF/'Boat2.json'),ref=True),'ghost')
    boat.location=(-9.12,0,.109)
    boat.rotation_euler.z=-pi/2
    shot(out/'escala.png',(-2.345,0,1.352),83,34,19.35,(1600,920))
    pilot(k,out,True)
    H.clear_scene()
    model('aviao_'+k,True)
    shot(tmp/'mov.png',(0,-.503,1.44),-70,24,14.43,(1400,820))
    join(out/'pecas.png',[tmp/'mov.png',tmp/'stick.png'],2)

if __name__=='__main__':
    args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else ['A','B','C','folha','npc','pena','oficina']
    for k in 'ABC':
        if k in args:
            out=OUT/('variante_'+k)
            out.mkdir(exist_ok=True)
            pilot(k,out)
            if 'fp' not in args:external(k,out)
    if 'npc' in args:
        H.clear_scene()
        for i,angle in enumerate((0,-44,-90)):
            person((.72,0,-i*1.557),angle,rest=True,scale=1.368)
            person((-.72,0,-i*1.557),angle,True,True,1.368)
        shot(OUT/'npc_mecanico.png',(0,0,-.834),90,0,4.962,(1380,2180))
    if 'pena' in args:
        paths=[]
        for i,kind in enumerate(['detalhe','neve','mar']):
            H.clear_scene()
            objs,_=model('item_pena_coruja')
            for o in objs:
                o.location.z=.034 if i!=2 else .019
            if i:
                person((-.248,.067,-.001 if i==1 else -.018),angle=0)
                ground(i==1,1.2)
            else:
                sc.world.node_tree.nodes.get('Background').inputs[0].default_value=(.045,.103,.158,1)
            paths.append(tmp/(kind+'.png'))
            shot(paths[-1],(-.064 if i else 0,0,.047 if i else 0),-57,61,.847 if i else .645,(700,916))
        join(OUT/'pena.png',paths,3)
        sc.world.node_tree.nodes.get('Background').inputs[0].default_value=(.51,.758,.895,1)
    if 'oficina' in args:
        from hangar import SITE,YAW,F,SPAWN
        H.clear_scene()
        sc.view_settings.exposure=-.46
        hangar,marks=model('prop_hangar_aviao')
        person(marks['npc_mecanico'],-28,True)
        person((-3.027,3.285,F),110)
        ground()
        shot(OUT/'aviao_inacabado.png',(0,1.11,3.749),77,10,21.51,(1800,1110))
        H.clear_scene()
        model('island_geleira')
        hangar,marks=model('prop_hangar_aviao')
        for o in hangar:
            o.location=SITE
            o.rotation_euler.z=-radians(YAW)
        ground(width=80)
        # 60 metros desde aviao_spawn. Setas no plano da água.
        x,y,z=SITE
        x+=SPAWN
        g=Geo()
        g.add(rod((x,y,.4),(x+59,y,.4),.418,GOLD))
        g.add(rod((x,y,0),(x,y,.5),1.192,RED,n=10))
        for s,_ in sides:
            g.add(rod((x+54,y+3.5*s,.4),(x+60,y,.4),.536,GOLD))
        fit(realize(g,'rota'))
        shot(OUT/'hangar_na_ilha.png',(26,0,0),-90,89.99,184,(2176,1440))
    sc.view_settings.exposure=0
    if 'folha' in args:
        files=[]
        for i,k in enumerate('ABC'):
            H.clear_scene()
            _,p=model('aviao_'+k)
            person(p['piloto'])
            ground()
            # Rótulos em coordenadas da câmera
            a,b=radians(46),radians(23)
            t=Vector((0,-.16,1.49))
            R=Euler((pi/2-b,0,a+pi/2))
            cu=bpy.data.curves.new('legenda','FONT')
            cu.body=['A    /    Bote parassol','B    /    Duas canoas','C    /    Trenó-coruja'][i]
            cu.size=.516
            txt=H.new_obj('legenda',cu)
            txt.rotation_euler=R
            txt.location=t+R.to_matrix()@Vector((-6.6,3.75,12))
            txt.visible_shadow=False
            panel=block((0,0,0),(5.58,.795,.03),NAVY,.01)
            panel.xf(R.to_matrix()).mv(*(t+R.to_matrix()@Vector((-4.32,3.92,11.93))))
            bg=fit(realize(panel,'fundo'))
            bg.visible_shadow=False
            files.append(tmp/(k+'.png'))
            shot(files[-1],t,46,23,14,(1050,705))
        join(OUT/'variantes_lado_a_lado.png',files,3)
