"""blender -b --factory-startup --python-exit-code 1 -P blender/bosses/tempestade_mae.py
Com -- quadros, gera somente os PNGs. Nenhum exportador é chamado.
"""
import json
import math
import random
import subprocess
import sys
import wave
from pathlib import Path
from tempfile import TemporaryDirectory

import bpy
import numpy as np
from mathutils import Vector, Matrix
from PIL import Image, ImageDraw, ImageChops

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import bosslib as B
from anims_mae import FILE, Skin, playback, mist_pass
from coruja_mae import studio

ASSETS = Path(B.ROOT)/"assets"
OUT = Path(B.PREV)
PREFIX = "coruja_mae_tempestade_"
W, H, FPS = 1280, 720, 30
F = 720.0
EYE = 1.6
SCALE = 8 * 1.15
BASE_PITCH = 8
PLATE = (1740, 1130)
SAMPLES = {"chegada": {0:"claro", 27:"chamado", 72:"grito", 117:"300m",
                       198:"150m", 258:"60m", 300:"35m", 340:"fechamento"},
           "luta": {22:"luta", 84:"olhos", 106:"rasante"}}


def smooth(t):
    t = np.clip(t, 0, 1)
    return t*t*(3-2*t)


def rgb(s):
    return tuple(bytes.fromhex(s))


# V, horizonte, alto, raios das três cascas (m), alfa do núcleo e das cascas,
# flocos, velocidade, comprimento e largura (cm), planos, alfa, velocidade, véu, vento.
def phase(v, fog, sky, radii, alpha, snow, cloud, veil, wind):
    return np.array([v, *rgb(fog), *rgb(sky), *radii, *alpha, *snow, *cloud, veil, wind])


ZERO = (0, 0, 0, 0)
FAR = (1.1, 2.4, 4.0)
CLOSE = (.28, .64, 1.10)
CLEAR = phase(420, "d4eafa", "4488b7", FAR, ZERO, ZERO, (0,0,0), 0, 0)
CALL = phase(195, "d1e4f1", "739cbc", FAR, ZERO, (95,1.8,2.5,.65), (3,.09,1.2), .01,.14)
CRY = phase(102, "c4d9e6", "a6bfd3", FAR, ZERO, (215,3.4,4,.75), (6,.17,2.3), .025,.085)
D300 = phase(74, "bbd0df", "b5cbdb", FAR, (.022,.045,.040,.023),
             (330,4.5,5,.8), (8,.21,2.8), .035,.29)
D150 = phase(40, "b5cadb", "afc4d6", (.95,2,3.3), (.035,.067,.054,.030),
             (520,6,7,.85), (10,.26,3.6), .05,.43)
D60 = phase(16, "a9bfd1", "a3bacd", (.62,1.3,2.1), (.075,.10,.07,.036),
            (780,8,10,.92), (12,.30,4.4), .065,.56)
D30 = phase(8, "9ab3c8", "94aec4", CLOSE, (.145,.115,.068,.032),
            (990,10,13,1), (14,.34,5.2), .08,.68)
FIGHT = phase(3, "91aabf", "91aabf", CLOSE, (.22,.125,.075,.035),
              (1450,13,17,1.1), (18,.43,6.6), .12,.85)


def mix(a,b,u):
    return a+(b-a)*u


def weather(t, fight):
    if fight:
        return FIGHT
    for start, end, a, b in [(0,.9,CLEAR,CALL), (.9,2.4,CALL,CRY),
                             (2.4,3.9,CRY,D300), (3.9,6.6,D300,D150),
                             (6.6,8.6,D150,D60), (8.6,10,D60,D30), (10,11.25,D30,FIGHT)]:
        if t <= end:
            u = (t-start)/(end-start)
            if 3.9 <= start < 10:
                d0,d1 = {3.9:(300,150),6.6:(150,60),8.6:(60,35)}[start]
                u = (d0-flight(t,False)[0][1])/(d0-d1)
            else:
                u = smooth(u)
            p = mix(a,b,u)
            if start == 2.4:
                p[10:14] *= smooth((t-3.25)/.65)
            return p
    return FIGHT


def island():
    """Ninho original sobre uma língua de neve. Rocha, gelo e pinhos em planos de distância."""
    B.H.clear_scene()
    for ob in B.load_htfm("island_geleira"):
        if ob.name.startswith(("Ninho •", "Ovos da", "Penas pintadas")):
            ob.location = (-4.35 + 22.3, 5.75 - 17.4, -21.8807)
        else:
            bpy.data.objects.remove(ob, do_unlink=True)
    studio()
    rng = random.Random(214)
    rand = rng.uniform
    vs, fs, ids = [], [], []

    def tri(a,b,c,i):
        n = len(vs)
        vs.extend((a,b,c))
        fs.append((n,n+1,n+2))
        ids.append(i)

    def rock(x,y,z,r,ry,h,lean,kind,n=7):
        a = rand(0,6.28)
        irr = [rand(.78,1.18) for _ in range(n)]
        shapes = {"ice":[(0,1),(.79,.64),(1,.29)], "pine":[(0,1),(.18,.93),(1,.025)],
                  "mount":[(0,1),(.58,.52),(1,.08)], "stone":[(0,1),(.57,.92),(.9,.65)]}
        layers = {"ice":[(2,3,3,4),(4,5,5)], "pine":[(6,7),(0,1,1)],
                  "mount":[(8,9,9,3),(1,5,1)], "stone":[(8,9),(1,0,1)]}
        prev = None
        for k,(t,s) in enumerate(shapes[kind]):
            ring = []
            for j in range(n):
                b = a+math.tau*j/n
                m = s*irr[j]
                ring.append((x+lean*t+r*math.cos(b)*m, y+ry*math.sin(b)*m,
                             z+h*(t+rand(-.09,.09)*(1 if k == 1 else .32))))
            if prev:
                for j in range(n):
                    shade = rng.choice(layers[kind][k-1])
                    tri(prev[j-1],prev[j],ring[j],shade)
                    tri(prev[j-1],ring[j],ring[j-1],shade)
            prev = ring
        for j in range(n):
            tri(prev[j-1],prev[j],(x+lean,y,z+h*1.035),0)

    for z,r,y,i in [(-1.5,480,460,10),(0,18,16,0)]:
        a,b,c,d = (-r,-5,z),(r,-5,z),(r,y,z),(-r,y,z)
        tri(a,b,c,i)
        tri(a,c,d,i)
    for k in range(26):
        x,y = rand(-180,180),rand(126,185)
        h = rand(26,62)*min(1,.22+abs(x)/90)
        rock(x,y,-4,rand(19,53),30,h,rand(-15,15),"mount")
    for k in range(45):
        x,y = rand(-65,65),rand(36,85)
        rock(x,y,-2,rand(3,10),6,rand(5,21)*min(1,.16+abs(x)/33),rand(-5,5),"ice")
    for k in range(48):
        x,y = rand(-39,39),rand(18,46)
        rock(x,y,-1.7,rand(1,4),2,rand(.3,1),0,"ice")
    for x,y,h in [(7.3,10,6.9),(6.4,12,4.6),(4.5,11,3.5),(10.5,14,9),
                  (-7.8,12,7.7),(-6.6,14,6.3),(-5.2,14,4.6),(-4.1,15,3.8)]:
        for t in (.12,.31,.50,.68):
            r = (.216-.15*t)*h
            rock(x,y,h*t,r,r,h*(.44-.13*t),.025*h,"pine",9)
        rock(x,y,-.1,.045*h,.045*h,h*.49,0,"stone")
    for k in range(115):
        y = rand(3,15)
        x = rand(-1,1)*y
        r = rand(.1,.84)*min(1,abs(x/y)*1.55)
        rock(x,y,-r*.45,r,r*.78,r*rand(.6,1.42),.1*r,"stone")
    for x,y,r,h in [(1.62,2.08,.39,2.25),(1.87,2.95,.35,1.88),(1.62,2.65,.29,1.16),
                    (2.55,2.6,.47,2.97),(3.95,7.4,.85,3.44),(-4.6,10,1.3,3.7)]:
        rock(x,y,-.35,r,r,h,rand(-.55,.23),"ice",5)
    mesh = bpy.data.meshes.new("Costa")
    mesh.from_pydata(vs, [], fs)
    B.H.new_obj("Geleira",mesh)
    for color in ("e8f6ff","accfe3","256086","438eac","73bcd9","a6daed",
                  "163542","235060","324858","506e85","277797"):
        mat = bpy.data.materials.new(color)
        mat.use_nodes = True
        bs = mat.node_tree.nodes.get("Principled BSDF")
        bs.inputs["Base Color"].default_value = (*(np.array(rgb(color))/255)**2.2,1)
        bs.inputs["Roughness"].default_value = .9
        mesh.materials.append(mat)
    mesh.polygons.foreach_set("material_index",ids)


def plate(tmp):
    # Uma única posição de câmera. Reservar margem para elevar a mirada sem translação.
    island()
    sc = bpy.context.scene
    cam = bpy.data.objects.new("Ninho", bpy.data.cameras.new("Jogador"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.location = (0,0,EYE)
    cam.rotation_euler.x = math.radians(90+BASE_PITCH)
    cam.data.clip_end = 900
    cam.data.lens = F*cam.data.sensor_width/PLATE[0]
    sc.render.resolution_x, sc.render.resolution_y = PLATE
    sc.render.film_transparent = True
    sc.render.image_settings.color_mode = "RGBA"
    sc.render.filepath = str(tmp/"ilha.png")
    sc.cycles.samples = 12
    sc.cycles.use_denoising = True
    mist_pass(sc,tmp)
    sc.world.mist_settings.depth = 512
    bpy.ops.render.render(write_still=True)
    raw = Image.open(tmp/"ilha.png").convert("RGBA")
    depth = np.array(Image.open(tmp/"mistdepth.png"),"f")*(512/65535)
    # Remover a parcela de céu do passe Mist nos limites antisserrilhados.
    a = np.asarray(raw.getchannel("A"),"f")/255
    depth = np.where(a > .05, 512-(512-depth)/np.maximum(.05,a), 512).clip(0,512)
    return cam,raw,depth


def background(plate_data,p,pitch):
    cam,raw,depth = plate_data
    cam.rotation_euler.x = math.radians(90+pitch)
    fog = tuple(np.rint(p[1:4]).astype(int))
    y = (H/2-np.arange(H))/F
    high = np.clip(np.sin(np.arctan(y)+math.radians(pitch))*1.38,0,1)
    sky = mix(p[1:4],p[4:7],high[:,None])
    image = Image.fromarray(np.rint(sky).astype("uint8")[:,None,:]).resize((W,H))
    # A perspectiva inversa só muda a direção dos raios da câmera original.
    c,s = math.cos(math.radians(pitch-BASE_PITCH)), math.sin(math.radians(pitch-BASE_PITCH))
    a = np.array([[1,0,PLATE[0]/2],[0,1,PLATE[1]/2],[0,0,1]])
    rot = np.array([[1,0,0],[0,c,-F*s],[0,s/F,c]])
    m = a @ rot @ np.array([[1,0,-W/2],[0,1,-H/2],[0,0,1]])
    transform = ((W,H),Image.Transform.PERSPECTIVE,(m/m[2,2]).ravel()[:8],Image.Resampling.BILINEAR)
    if pitch == BASE_PITCH:
        x0,y0 = (PLATE[0]-W)//2,(PLATE[1]-H)//2
        terrain = raw.crop((x0,y0,x0+W,y0+H))
        dist = depth[y0:y0+H,x0:x0+W]
    else:
        terrain = raw.transform(*transform)
        dist = np.asarray(Image.fromarray(depth).transform(*transform,fillcolor=512))
    trans = np.exp(-((1.6/p[0])*dist)**2)
    seen = Image.fromarray(np.rint(trans*255).astype("uint8"))
    color = Image.composite(terrain.convert("RGB"),Image.new("RGB",(W,H),fog),seen)
    image.paste(color,mask=terrain.getchannel("A"))
    return image, dist


def flight(t,fight):
    # O rasante passa à direita. Tempo dilatado para ler a passagem dos olhos.
    if fight:
        y = 46-11*t
        return (4.6,y,9.6+8*smooth((y-27)/19)), 14+24*smooth((29-y)/16), "MaeRasante", t*11/46
    # Hermite com velocidade contínua em 150 e 60 m e freio no fim.
    d = 300
    for start,end,a,b,u,v in [(3.9,6.6,300,150,0,-54),(6.6,8.6,150,60,-54,-31),
                               (8.6,10,60,35,-31,0)]:
        if t >= start:
            f = min(1,(t-start)/(end-start))
            d = mix(a,b,smooth(f)) + (end-start)*f*(1-f)*((1-f)*u-f*v)
    height = 24+(d-35)*36/265
    pitch = BASE_PITCH + math.degrees(math.atan2(height-EYE,d)-math.atan2(60-EYE,300))
    return ((0,d,height),pitch,"MaeChegada" if t<10 else "MaeRugido",
            (t-4)%3 if t<10 else t-10)


def coverage(points,faces):
    """Uma cobertura por casca, sem somar as faces internas. Recorte no plano próximo."""
    z = -points[:,2]
    uv = points[:,:2]*[F,-F]/np.maximum(.05,z[:,None])+[W/2,H/2]
    keep = (z > .05)[faces].any(axis=1)
    triangles = uv[faces[keep]]
    keep = ((triangles.max(axis=1) >= 0) & (triangles.min(axis=1) < (W,H))).all(axis=1)
    triangles = triangles[keep]
    if not len(triangles):
        return None
    lo = np.maximum(0, np.floor(triangles.min(axis=(0,1))-2)).astype(int)
    hi = np.minimum((W,H), np.ceil(triangles.max(axis=(0,1))+2)).astype(int)
    size = tuple(hi-lo)
    n = 4 if max(size)<400 else 2
    mask = Image.new("L",tuple(n*(hi-lo)))
    draw = ImageDraw.Draw(mask)
    for tri in ((triangles-lo)*n).astype(int).reshape(-1,6).tolist():
        draw.polygon(tri,fill=255)
    return tuple(lo),mask.resize(size,Image.Resampling.BOX)


def eyes(image,skin,head):
    # Interseção do raio de cada pixel com o plano local de cada íris.
    normal = np.array(head.to_3x3().col[1])/-SCALE
    for name in ("olho_r","olho_l"):
        x,y,z = skin.data["markers"][name]["pos"]
        c = np.array(head @ Vector((x,-y-.014,z)))
        d = np.linalg.norm(c)
        gain = .33*smooth((16-d)/5)
        if gain <= 0 or c[2] > -.5 or normal @ c >= 0:
            continue
        u,v = [W/2,H/2]+c[:2]*[-F,F]/c[2]
        r = math.ceil(F*1.25/max(.1,-c[2]-1.25))
        x0,x1 = max(0,int(u)-r),min(W,int(u)+r)
        y0,y1 = max(0,int(v)-r),min(H,int(v)+r)
        if x1<=x0 or y1<=y0:
            continue
        dy,dx = np.ogrid[y0:y1,x0:x1]
        a,b = (dx-W/2)/F,(H/2-dy)/F
        k = (normal @ c)/(normal[0]*a+normal[1]*b-normal[2])
        rad = np.sqrt((k*a-c[0])**2+(k*b-c[1])**2+(k+c[2])**2)/(.093*SCALE)
        light = gain*np.clip(np.minimum((rad-.5)/.5,(1.35-rad)/.35),0,1)
        add = Image.fromarray((light[:,:,None]*[100,216,255]).astype("uint8"))
        image.paste(ImageChops.add(image.crop((x0,y0,x1,y1)),add),(x0,y0))


class Owl:
    def __init__(self,cam):
        self.cam = cam
        rig = B.Rig("Albatross")
        self.skin = Skin("boss_coruja_mae",rig)
        data = json.loads(FILE.read_text())
        self.fps = data["fps"]
        self.clips = {k:playback(rig,data,data["clips"][k])
                      for k in ("MaeChegada","MaeRugido","MaeRasante")}
        # Soldar os vértices duplicados pela paleta só para calcular a normal média.
        faces,offset = [],0
        for part in self.skin.data["parts"]:
            faces.append(offset+np.array(part["t"]).reshape(-1,3)[:,::-1])
            offset += len(part["v"])//3
        pts = np.vstack([np.array(p["v"]).reshape(-1,3) for p in self.skin.data["parts"]])
        _,self.first,idx = np.unique(pts,axis=0,return_index=True,return_inverse=True)
        self.faces = idx.ravel()[np.vstack(faces)]

    def draw(self,image,dist,p,flight_data,fight,t):
        pos,_,clip,clock = flight_data
        d = np.linalg.norm(np.array(pos)-[0,0,EYE])
        if (not fight and t<=3.25) or pos[1]<-13:
            return
        frames = self.clips[clip]
        f = (clock*self.fps) % (len(frames)-1)
        a,b = frames[int(f):int(f)+2]
        delta = {key:a[key].lerp(b[key],f%1) for key in a}
        world = Matrix.Translation(Vector(pos)) @ Matrix.Scale(SCALE,4)
        for ob,_ in self.skin.parts:
            ob.matrix_world = world
        self.skin.pose(delta)
        bpy.context.view_layer.update()
        view = self.cam.matrix_world.inverted() @ world
        parts = []
        for ob,_ in self.skin.parts:
            co = np.empty(len(ob.data.vertices)*3,"f")
            ob.data.vertices.foreach_get("co",co)
            parts.append(co.reshape(-1,3))
        points = np.vstack(parts)[self.first] @ np.array(view)[:3,:3].T+np.array(view.translation)
        # Casca de verdade: deslocar cada vértice ao longo da normal, em metros.
        a,b,c = points[self.faces].transpose(1,0,2)
        n = np.cross(b-a,c-a)
        normals = np.zeros_like(points)
        for corner in self.faces.T:
            np.add.at(normals,corner,n)
        normals /= np.maximum(1e-9,np.linalg.norm(normals,axis=1)[:,None])
        near = smooth((43-d)/32)
        fade = smooth((t-10)/1.25) if not fight else 1
        battle = FIGHT[10:14]*near
        alpha = mix(D30[10:14],battle,fade) if fade else p[10:14]
        alpha *= 1-math.exp(-(1.6*d/p[0])**2)
        for i,(offset,opacity) in enumerate(zip([0,*p[7:10]],alpha)):
            if opacity < .001:
                continue
            shape = coverage(points+offset*normals,self.faces)
            if not shape:
                continue
            (x,y),mask = shape
            w,h = mask.size
            local = dist[y:y+h,x:x+w]
            # A ilha precede a camada sem fog quando há geometria na frente.
            if local.min() < 19:
                mask = Image.fromarray(np.where(local<min(19,d*.4),0,np.asarray(mask)).astype("uint8"))
            # Mesmo a face mais próxima está atrás do fog nestas tomadas.
            # O material opaco sob a silhueta já tem a cor do fog.
            if i == 0:
                image.paste(tuple(p[1:4].round().astype(int)), (x,y,x+w,y+h),mask)
            image.paste((24,37,50),(x,y,x+w,y+h),mask.point(lambda a:a*opacity))
        if fight:
            eyes(image,self.skin,view @ delta["head"])

class Storm:
    def __init__(self, fight):
        self.fight = fight
        self.params = np.array([weather(i/FPS,fight) for i in range((6 if fight else 12)*FPS)])
        speed = self.params[:,15]
        self.travel = np.cumsum(np.stack([speed,self.params[:,20],1.4*np.minimum(speed,1)],axis=1),axis=0)/FPS
        atlas = Image.open(ASSETS/"art/coruja_mae/nevoa_volume.png").convert("RGBA")
        self.cells = [atlas.crop((i*256,0,(i+1)*256,256)) for i in range(6)]
        rng = np.random.default_rng(925 if fight else 214)
        self.flakes = rng.random((7,1450))
        self.planes = []
        for i in range(18):
            z = rng.uniform(2.6,6.2)
            self.planes.append((z,rng.uniform(-.63,.63),rng.uniform(0,1),rng.uniform(.78,1.18),
                                rng.uniform(2.2,3.4),rng.uniform(.85,1.6),i%6))
        self.planes = sorted(enumerate(self.planes),key=lambda x:-x[1][0])

    def banks(self,im,p,travel):
        # Quads no referencial da câmera. O centro percorre a tela inteira, inclusive sem alvo.
        w,h,f = W//2,H//2,F/2
        layer = Image.new("RGBA",(w,h))
        for i,(z,y,u,speed,sx,sy,slot) in self.planes:
            gain = np.clip(p[18]-i,0,1)*p[19]
            if gain <= .001:
                continue
            x = ((u+travel*speed/(4.6*z))%1-.5)*4.6
            cx,cy = w/2+f*x,h/2+f*(y+.12*x)
            width,height = f*sx,f*sy
            l,r = max(0,int(cx-width/2)),min(w,int(cx+width/2)+1)
            a,b = max(0,int(cy-height*.72)),min(h,int(cy+height*.72)+1)
            if r<=l or b<=a:
                continue
            dx,dy = l-cx,a-cy
            affine = (256/width,0,128+256*dx/width,-.12*256/height,256/height,128+(dy-.12*dx)*256/height)
            tex = self.cells[slot].transform((r-l,b-a),Image.Transform.AFFINE,affine,Image.Resampling.BILINEAR)
            tex.putalpha(tex.getchannel("A").point(lambda a:a*gain))
            layer.alpha_composite(tex,(l,a))
        layer = layer.resize(im.size,Image.Resampling.BILINEAR)
        im.paste(layer,mask=layer.getchannel("A"))

    def snow(self,im,p,travel,fall):
        n = round(p[14])
        if not n:
            return
        u,v,depth,spd,sz,slant,light = self.flakes[:,:n]
        z = 1.4+depth*6.6
        s = F/z
        slope = .11+.21*slant+1.4/max(1,p[15])
        shift = travel*(.74+.52*spd)*s
        x = (u*(W+180)+shift)%(W+180)-90
        y = (v*(H+130)+shift*(.11+.21*slant)+fall*(.74+.52*spd)*s)%(H+130)-65
        size = s*(.55+.7*sz)
        length = size*p[16]/100
        width = np.maximum(1,np.rint(size*p[17]/100))
        opacity = np.rint((.19+.57*light)*(1-.45*depth)*255)
        mask = Image.new("L",(W,H))
        draw = ImageDraw.Draw(mask)
        for x0,y0,x1,y1,w,a in np.column_stack((x,y,x+length,y+length*slope,width,opacity)).astype(int).tolist():
            draw.line((x0,y0,x1,y1),fill=a,width=w)
        im.paste((247,252,255),(0,0,W,H),mask)

    def frame(self,i,plate_data,owl):
        t = i/FPS
        p = self.params[i]
        move = flight(t,self.fight)
        image,dist = background(plate_data,p,move[1])
        owl.draw(image,dist,p,move,self.fight,t)
        self.banks(image,p,self.travel[i,1])
        self.snow(image,p,self.travel[i,0],self.travel[i,2])
        return Image.blend(image,Image.new("RGB",image.size,"white"),p[21])


def sound(tmp,storm):
    """Mix mono dos próprios WAVs do jogo. O vento acompanha a curva da imagem."""
    rate = 44100
    n = len(storm.params)*rate//FPS
    clock = np.arange(n)/rate
    wind = np.interp(clock,np.arange(len(storm.params))/FPS,storm.params[:,22])

    def read(name):
        with wave.open(str(ASSETS/"sounds"/(name+".wav"))) as wav:
            assert (wav.getnchannels(),wav.getsampwidth(),wav.getframerate()) == (1,2,rate)
            return np.frombuffer(wav.readframes(wav.getnframes()),"<i2")/32768

    if storm.fight:
        offset = 13
        cues = [(1.34,"mae_asas",.44),(2.83,"mae_rasante",.78),(4.26,"mae_asas",.47)]
    else:
        offset = 1
        cues = [(0,"filhote_chama",.42),(1.44,"mae_piado",.72),(3.45,"mae_chegada",.32),
                (5.62,"mae_asas",.28),(8.62,"mae_asas",.49),(11.16,"mae_rugido",.70)]
        wind *= 1-.53*smooth((clock-11)/.15)
    audio = wind*read("nevasca")[offset*rate:offset*rate+n]
    for at,name,level in cues:
        i = round(at*rate)
        clip = read("coruja_"+name)[:n-i]
        audio[i:i+len(clip)] += level*clip
    audio *= smooth(clock/.035)*smooth((clock[-1]-clock)/.24)
    audio *= min(1,.93/max(abs(audio)))
    path = tmp/"som.wav"
    with wave.open(str(path),"wb") as wav:
        wav.setparams((1,2,rate,n,"NONE",""))
        wav.writeframes(np.rint(audio*32767).astype("<i2").tobytes())
    return path


def encode(path,wav):
    return subprocess.Popen(["ffmpeg","-loglevel","error","-y","-f","rawvideo","-pix_fmt","rgb24",
                             "-s",f"{W}x{H}","-r",str(FPS),"-i","pipe:0","-i",str(wav),
                             "-c:v","libx264","-pix_fmt","yuv420p","-preset","fast","-crf","15",
                             "-c:a","aac","-b:a","160k","-movflags","+faststart",str(path)],
                            stdin=subprocess.PIPE)


def still(im,label):
    im.save(OUT/(PREFIX+label+".png"))


def main():
    OUT.mkdir(parents=True,exist_ok=True)
    with TemporaryDirectory() as folder:
        tmp = Path(folder)
        data = plate(tmp)
        owl = Owl(data[0])
        for name,shots in SAMPLES.items():
            storm = Storm(name=="luta")
            if "quadros" in sys.argv:
                for i,label in shots.items():
                    still(storm.frame(i,data,owl),label)
            else:
                with encode(OUT/(PREFIX+name+".mp4"),sound(tmp,storm)) as enc:
                    for i in range(len(storm.params)):
                        image = storm.frame(i,data,owl)
                        if i in shots:
                            still(image,shots[i])
                        enc.stdin.write(image.tobytes())
                        if i%FPS == 0:
                            print(name,i//FPS,flush=True)
                if enc.returncode:
                    raise RuntimeError(name)
            if name=="chegada":
                # Referência extra no limite de 30 m, além do freio da prévia.
                move = ((0,30,24),34,"MaeChegada",0)
                image,dist = background(data,D30,move[1])
                owl.draw(image,dist,D30,move,False,10)
                storm.banks(image,D30,storm.travel[300,1])
                storm.snow(image,D30,storm.travel[300,0],storm.travel[300,2])
                still(Image.blend(image,Image.new("RGB",image.size,"white"),D30[21]),"30m")
            else:
                # Meio da recuperação, já sem sombra. Interpolar V geometricamente.
                p = mix(FIGHT,CLEAR,.5)
                p[0] = math.sqrt(FIGHT[0]*CLEAR[0])
                image,_ = background(data,p,BASE_PITCH)
                storm.banks(image,p,storm.travel[-1,1])
                storm.snow(image,p,storm.travel[-1,0],storm.travel[-1,2])
                still(Image.blend(image,Image.new("RGB",image.size,"white"),p[21]),"morte")


if __name__ == "__main__":
    main()
