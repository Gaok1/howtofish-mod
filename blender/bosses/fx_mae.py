"""blender --background --factory-startup --python blender/bosses/fx_mae.py"""
import json
import math
import random
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector as V

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent)]
import bosslib as B
import htflib as H
import v2lib as L
from coruja_mae import studio, PREV, WHITE, SHADE, SNOW, BLUE, ICE, FROST

FOG = Path(B.ROOT) / "assets/art/coruja_mae/nevoa_tufos.png"
DEEP, STEEL, SKY = "#37485e", "#7191bc", "#a1e5ff"


def feather():
    f = B.Fx("fx_pena_mae")
    # Eixo de seção losangular e duas fileiras de farpas voltadas para a cauda.
    f.tube([(0,-.6,0), (0,-.34,0), (0,.08,0), (0,.585,0)],
           [.012,.031,.034,.004], 4, FROST, color2=WHITE)
    for s in (-1,1):
        vanes = [(-.39,-.19,.113,-.475,.099,-.286),
                 (-.26,-.055,.185,-.378,.14,-.157),
                 (-.132,.094,.218,-.245,.17,-.025),
                 (.003,.235,.231,-.103,.175,.112),
                 (.15,.362,.211,.058,.137,.255),
                 (.277,.485,.164,.209,.088,.407)]
        for i, (lo,hi,x,y,u,v) in enumerate(vanes):
            # Facetas inclinadas até a borda. Relevo no centro dos dois lados.
            outline = [(0,lo,0), (x*s,y,0), (u*s,v,0), (0,hi,0)]
            points = outline + [(.083*s if i else .047*s, (lo+v)*.5, z) for z in (.023,-.023)]
            faces = [(j,(j+1)%4,4) for j in range(4)] + [((j+1)%4,j,5) for j in range(4)]
            f.add(points, [face[::s] for face in faces], (SKY, ICE, BLUE)[(i+s)%3], "default")
            # Gume luminoso, presente também no verso.
            f.tube([outline[1],outline[2]], [.004,.012], 4, FROST, color2=ICE)
        f.prism([(0,.306,0),(.115*s,.344,0),(0,.6,0)][::s], .019, SKY, "default")
        f.spike((s*.109,.345,0), (0,.6,0), .017, 4, WHITE, color2=FROST)
    return f


def radial(a):
    return V((math.cos(a), math.sin(a), 0))


def shard(f, a, base, reach, h, width):
    """Lâmina inclinada para fora. Só os quatro triângulos da extremidade emitem luz."""
    up = V((0,0,1))
    d, t = radial(a), radial(a+math.pi/2)
    foot = d*base + .061*up
    tip = d*reach + h*up
    shoulder = foot.lerp(tip,.63)
    u = (tip-foot).cross(t).normalized()
    rings = [[p+v*w for v in (t,.54*u,-t,-.54*u)]
             for p,w in ((foot,width), (shoulder,width*.78))]
    for k, color in enumerate((STEEL,SKY,BLUE,ICE)):
        j = (k+1)%4
        f.add([rings[0][k],rings[0][j],rings[1][j],rings[1][k]], [(0,1,2,3)], color, "default")
        f.add([rings[1][k], rings[1][j], tip], [(0,1,2)], [ICE,FROST,WHITE,FROST][k])


def crater():
    rng = random.Random(214)
    f = B.Fx("fx_garras_impacto")
    n = 26
    rim = []
    for i in range(n):
        a = math.tau*i/n
        def p(r,z):
            return radial(a)*r + V((0,0,z))
        rim.append([p(.544,.021), p(.67+rng.uniform(-.044,.044),.08),
                    p(.768,rng.uniform(.092,.175)), p(rng.uniform(.847,.981),0)])
    for i in range(n):
        l, r = rim[i], rim[(i+1)%n]
        f.add([(0,0,.021), l[0], r[0]], [(0,1,2)], SHADE, "default")
        for k,color in enumerate(("#c1e3eb",WHITE,SNOW)):
            f.add([l[k],l[k+1],r[k+1],r[k]],[(0,1,2),(0,2,3)], color,"default")
    # Três sulcos afilados, centro escuro ladeado por neve arrancada.
    for i in (-1,0,1):
        rows = []
        for y,w in ((-.464,.002),(-.273,.049),(.047,.067),(.309,.044),(.49,.002)):
            x = i*.176 + .144*y + y*y*.235 - .034
            rows.append([(x+u*w, y*(1-.192*abs(i)),z) for u,z in
                         ((-1.36,.023),(-.97,.04),(-.58,.024),(.57,.024),(1,.051),(1.39,.023))])
        for l,r in zip(rows,rows[1:]):
            for k,color in enumerate((WHITE, STEEL, "#283443", "#398ca8", WHITE)):
                f.add([l[k],l[k+1],r[k+1],r[k]], [(0,1,2,3)], color, "default")
    # Fraturas radiais bifurcadas no leito e seguindo a inclinação da borda.
    for i in range(0,n,2):
        a = math.tau*i/n
        s = radial(a+math.pi/2)
        p = radial(a)*rng.uniform(.253,.405)+V((0,0,.023))
        q = radial(a+.125)*.45 + V((0,0,.024))
        edge = rim[i][0]+V((0,0,.005))
        top = rim[i][1]+V((0,0,.009))
        for a0,a1,w0,w1 in ((p,q,0,.008), (q,edge,.008,.013), (edge,top,.013,0),
                            (q, q+s*.138,.006,0)):
            points = [a0-w0*s,a0+w0*s,a1+w1*s,a1-w1*s]
            if a0 == q and w1 == 0:
                points[2] += radial(a)*.064
            face = (0,1,2,3) if w0*w1 else ((0,2,3) if w0 == 0 else (0,1,2))
            f.add(points,[face[::-1]],DEEP,"default")
    for i in range(23):
        a = math.tau*i/23 + rng.uniform(-.064,.064)
        h = rng.uniform(.29,.53) if i%3 == 0 else rng.uniform(.163,.326)
        shard(f,a,.659,1 if i == 0 else rng.uniform(.851,.988),h,rng.uniform(.064,.112))
        if i%3 == 0:
            shard(f,a+.135,.708,.929,.21,.051)
    return f


def export(f, limit):
    H.clear_scene()
    path = Path(B.MODELS)/(f.name+".htfm")
    # As placas do piso e os flancos das lascas são abertos. Preservar a
    # ordem explícita dos vértices evita recalcular normais de faces isoladas.
    objects = []
    for mat, (verts, faces, colors) in f.geo.items():
        name = f.name + ("_glow" if mat == "glow" else "")
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(verts, [], faces)
        obj = H.new_obj(name, mesh, mat=mat)
        H.paint(obj, lambda c, n, face: colors[face.index])
        objects.append(obj)
    H.export_model(str(path), objects=objects, axis="world")
    fx = json.loads(path.read_text())
    assert fx["axis"] == "world" and not fx["markers"]
    assert sum(len(p["t"])//3 for p in fx["parts"]) == f.ntris() <= limit
    vertices = np.vstack([np.array(p["v"]).reshape(-1,3) for p in fx["parts"]])
    if f.name == "fx_pena_mae":
        assert (vertices[:,2].min(), vertices[:,2].max()) == (-.6,.6)
    else:
        assert vertices[:,1].min() == 0 and abs(np.hypot(vertices[:,0],vertices[:,2]).max()-1) < .00001


def smooth(t):
    t = np.clip(t,0,1)
    return t*t*(3-2*t)


def cloud(i):
    # Mistura suave de lóbulos, deslocada por ruído de valor em várias escalas.
    rng = np.random.default_rng(2140+i)
    y,x = np.mgrid[:256,:256]/255
    def noise(n):
        lattice = rng.uniform(-1,1,(n+2,n+2))
        a,b = (x*n).astype(int), (y*n).astype(int)
        u,v = smooth(x*n-a), smooth(y*n-b)
        return ((1-u)*lattice[b,a]+u*lattice[b,a+1])*(1-v) + ((1-u)*lattice[b+1,a]+u*lattice[b+1,a+1])*v

    def drift():
        return sum(gain*noise(n) for n,gain in ((4,.051),(9,.028),(18,.015),(36,.008),(72,.003)))
    u,v = x+drift(), y+drift()
    shapes = [
        [(.22,.44,.128,.115),(.377,.53,.148,.161),(.545,.545,.191,.228),(.728,.45,.172,.136)],
        [(.198,.45,.095,.103),(.36,.557,.196,.208),(.56,.495,.175,.152),(.763,.427,.147,.105)],
        [(.221,.437,.132,.153),(.443,.483,.189,.19),(.655,.551,.159,.215),(.799,.45,.114,.1)],
        [(.22,.48,.14,.129),(.405,.521,.142,.207),(.619,.48,.184,.16),(.793,.505,.105,.099)],
    ]
    distance = [np.hypot((u-cx)/rx,(v-cy)/ry)-1 for cx,cy,rx,ry in shapes[i]+[(.5,.411,.345,.146)]]
    field = -np.log(np.exp(-np.array(distance)*5).sum(axis=0))/5
    alpha = smooth((.47-field)*.95) * (.859+.026*noise(11)+.014*noise(26))
    alpha *= smooth((np.minimum.reduce((x,y,1-x,1-y))-.037)/.112)
    shade = smooth((.565-y+.032*noise(6))/.306)
    return np.stack((1-.071*shade,1-.037*shade,np.ones_like(x),alpha),axis=-1)


def fog():
    rgba = np.concatenate([cloud(i) for i in range(4)],axis=1).astype(np.float32)
    img = bpy.data.images.new("Tufos",1024,256,alpha=True,float_buffer=False)
    img.alpha_mode = "STRAIGHT"
    img.pixels.foreach_set(rgba.ravel())
    img.file_format = 'PNG'
    FOG.parent.mkdir(parents=True,exist_ok=True)
    img.filepath_raw = str(FOG)
    img.save()
    return bpy.data.images.load(str(FOG),check_existing=False)


def preview(atlas):
    H.clear_scene()
    B.load_htfm("fx_garras_impacto", scale=5, xf=B.xform((2,.05,0)))
    B.load_htfm("fx_pena_mae", scale=2.5, xf=B.xform((-4.61,.18,.66),yaw=-26,roll=33))
    studio()
    path = str(PREV/"coruja_mae_fx.png")
    L.render(path,(.63,0,.95),22,49,-90,size=(1728,1180),ortho=14.25)
    # Compor os próprios pixels da folha sobre o mesmo fundo, em alfa reto.
    shot = bpy.data.images.load(path, check_existing=False)
    w,h = shot.size
    pixels = np.empty((h,w,4),np.float32)
    shot.pixels.foreach_get(pixels.ravel())
    atlas.scale(w,w//4)
    strip = np.empty((w//4,w,4),np.float32)
    atlas.pixels.foreach_get(strip.ravel())
    a = strip[:,:,3:4]
    strip[:,:,:3] = a*strip[:,:,:3]+(1-a)*pixels[:80,:80,:3].mean(axis=(0,1))
    strip[:,:,3] = 1
    combined = np.concatenate((strip,pixels))
    out = bpy.data.images.new("Efeitos",w,len(combined),alpha=True)
    out.pixels.foreach_set(combined.ravel())
    out.filepath_raw = path
    out.file_format = 'PNG'
    out.save()


if __name__ == "__main__":
    export(feather(),300)
    export(crater(),900)
    preview(fog())
