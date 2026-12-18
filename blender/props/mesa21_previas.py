"""Blender -b --factory-startup -P blender/props/mesa21_previas.py [-- mesa fichas alcance Dar_1 ...]
Requer os quatro geradores já executados, Pillow, g++, fontconfig e ffmpeg.
"""
import sys
import ctypes
import glob
import subprocess
import tempfile
from pathlib import Path
import numpy as np

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))
from mesa21_anims import (ANIM, ROOT, MODELS, MARK, TABLE, NPC, Dealer, V, Matrix, READY,
                          SHOE, TRAY, DISCARD, FPS, json, math, bpy, point, sample)
try:
    from PIL import Image, ImageDraw, ImageFont
except ImportError:
    version = f'{sys.version_info.major}.{sys.version_info.minor}'
    sys.path.extend(glob.glob(f'/nix/store/*-python{version}-pillow-*/lib/python{version}/site-packages'))
    from PIL import Image, ImageDraw, ImageFont

PREV = ROOT/'build/previews/mesa21'
PREV.mkdir(parents=True,exist_ok=True)
ATLAS = np.ascontiguousarray(Image.open(ROOT/'assets/art/mesa21/cartas.png').convert('RGB'))
PALETTE = np.asarray(Image.open(ROOT/'blender/palette.png').convert('RGB'))
ANIMS = json.loads(ANIM.read_text())['clips']
FONT = subprocess.check_output(['fc-match','-f','%{file}','DejaVu Sans:style=Bold']).decode()
BG = '#102431'
CREAM = '#fff1d1'
GOLD = '#ffc458'
VALUES = [100,500,1000,5000,10000]
VIDEOS = ('Embaralhar','Dar_1','Virar_1','Pagar_1','Recolher_1','Rir','Lamentar','Espanto','Saudar')
with tempfile.TemporaryDirectory() as temp:
    lib = Path(temp)/'render.so'
    subprocess.run(['g++','-O3','-shared','-fPIC',HERE/'mesa21_render.cpp','-o',lib],check=True)
    draw = ctypes.CDLL(str(lib)).draw
    draw.restype = None
    draw.argtypes = [ctypes.c_int]*3+[ctypes.c_void_p]*4


def text(im,xy,label,size=20,fill=CREAM,anchor='la'):
    ImageDraw.Draw(im).text(xy,label,font=ImageFont.truetype(FONT,size),fill=fill,anchor=anchor)


def unit(a):
    return a/np.linalg.norm(a)


def axis(deg,dim='Z'):
    return np.asarray(Matrix.Rotation(math.radians(deg),3,dim))


def unpack(p,posed=None):
    idx = np.array(p['t']).reshape(-1,3)[:,[0,2,1]]
    v = np.array(p['v']).reshape(-1,3)[:,[0,2,1]] if posed is None else posed
    uv = np.asarray(p['uv']).reshape(-1,2)[idx[:,0]]
    col = PALETTE[((1-uv[:,1])*32).astype(int),(uv[:,0]*32).astype(int)]
    return v[idx],col


TABLE_MESH = [unpack(p) for p in TABLE['parts']]
CHIPS = [unpack(p) for p in json.loads((MODELS/'prop_fichas21.htfm').read_text())['parts']]


class View:
    def __init__(self):
        self.tris,self.colors,self.uv = [],[],[]

    def add(self,v,c,tex=None):
        self.tris.append(v)
        self.colors.append(np.broadcast_to(c,(len(v),3)))
        self.uv.append(tex if tex is not None else np.full((len(v),3,2),-1.))

    def table(self,dealer,pose,deck=True):
        for p in TABLE_MESH:
            self.add(*p)
        dealer.pose(pose)
        obj = dealer.body.evaluated_get(bpy.context.evaluated_depsgraph_get())
        pts = np.empty(3*len(obj.data.vertices),np.float32)
        obj.data.vertices.foreach_get('co',pts)
        self.add(*unpack(NPC,pts.reshape(-1,3)+np.asarray(obj.location)))
        if not deck:
            return
        # Tábuas do convés, apenas nas prévias.
        for i in range(-18,19):
            x = i*.252
            self.quad([[x,-7,0],[x+.25,-7,0],[x+.25,7,0],[x,7,0]],np.array((55,82,95))+[0,6,3,8,4][i%5])
            self.quad([[x+.25,-7,0],[x+.252,-7,0],[x+.252,7,0],[x+.25,7,0]],(30,50,65))

    def quad(self,v,color):
        self.add(np.array(v)[[[0,1,2],[2,3,0]]],color)

    def card(self,center,angle,code,turn=0,tilt=0):
        # Cantos arredondados. O verso tem a mesma orientação no eixo longo.
        edge = []
        for k,(x,y) in enumerate(((.04,.058),(-.04,.058),(-.04,-.058),(.04,-.058))):
            for a in np.linspace(k*math.pi/2,(k+1)*math.pi/2,4):
                edge.append((x+.005*math.cos(a),y+.005*math.sin(a),0))
        edge = np.asarray(edge)
        v = np.stack([np.zeros_like(edge),edge,np.roll(edge,-1,axis=0)],axis=1)
        uv = v[:,:,:2]*[2199,-2200]+[code%13*200+100,code//13*280+140]
        r = axis(angle) @ axis(turn,'Y') @ axis(tilt,'X')
        self.add(v@r.T+center,(255,255,255),uv)

    def hand(self,mark,codes):
        for i,c in enumerate(codes):
            self.card(point(mark,i)+V((0,0,.001+i*.0011)),-MARK[mark]['rotY'],c)

    def stack(self,p,ids):
        for i,k in enumerate(ids):
            v,c = CHIPS[k]
            self.add(v@axis(i*6).T+np.array(p)+[0,0,i*.0046],c)

    def bank(self):
        for i,n in enumerate((7,10,6,4,3)):
            self.stack(point('ficheiro_1')+V(((2-i)*.052,0,0)),[i]*n)

    def render(self,w,h,target,eye,span=None,aa=2):
        tw,th = w*aa,h*aa
        v = np.concatenate(self.tris)
        normals = np.cross(v[:,1]-v[:,0],v[:,2]-v[:,0])
        normals /= np.maximum(1e-10,np.linalg.norm(normals,axis=1,keepdims=True))
        forward = unit(np.subtract(target,eye))
        right = unit(np.cross(forward,[0,0,1])) if abs(forward[2])<.999 else np.array([-1.,0,0])
        up = np.cross(right,forward)
        cam = (v-eye) @ np.stack([right,-up,forward]).T
        if span:
            xy = cam[:,:,:2]*(tw/span)
            depth = 100-cam[:,:,2:3]
        else:
            depth = 1/cam[:,:,2:3]
            xy = cam[:,:,:2]*depth*th*.5/math.tan(math.pi/6)
        xy += [tw*.5-.5,th*.5-.5]
        light = unit(np.array([.48,.35,1.]))
        sx = unit(np.cross(light,[0,0,1]))
        sy = np.cross(light,sx)
        shadow = v@np.stack([sx*362,sy*362,light]).T+[768,768,0]
        lum = .72+.29*np.maximum(0,normals@light)+.091*(normals[:,2]+1)*.5
        cols = np.ascontiguousarray(np.concatenate(self.colors)*lum[:,None],np.float32)
        pts = np.ascontiguousarray(np.concatenate([xy,depth,shadow,np.concatenate(self.uv)],axis=2),np.float32)
        rgb = np.empty((th,tw,3),np.uint8)
        rgb[:]=[36,61,76]
        draw(tw,th,len(pts),pts.ctypes.data,cols.ctypes.data,ATLAS.ctypes.data,rgb.ctypes.data)
        return Image.fromarray(rgb).resize((w,h),Image.Resampling.LANCZOS)


def stills(dealer):
    scene = View()
    scene.table(dealer,READY)
    scene.bank()
    scene.hand('cartas_1',[22,0])
    scene.hand('cartas_0',[27,4,25])
    scene.hand('banca_1',[45,52])
    scene.stack(point('aposta_1'),[2,1,0,0])
    center = point('camera')
    scene.render(1600,900,center,center+V((0,0,1.25)),aa=3).save(PREV/'mesa_cima.png')
    # Manequim de escala com roupa de marinheiro.
    from mochila import box,cyl,join
    pants,skin,blue = '#223355','#efad76','#26779a'
    parts = [box('camisa',(0,0,.986),(.37,.28,.61),blue,.06),
             box('calca',(0,0,.667),(.36,.286,.23),pants,.04),
             box('rosto',(0,0,1.49),(.32,.31,.41),skin,.083),
             box('gorro',(0,0,1.673),(.375,.36,.21),'#eb6342',.074),
             box('aba',(0,0,1.608),(.394,.37,.068),'#b63325',.017)]
    for s in (-1,1):
        for x,z0,z1,r,c in [(s*.091,.045,.62,.083,pants),(s*.25,.686,1.04,.069,skin),(s*.235,1.005,1.24,.09,blue)]:
            parts.append(cyl('membro',(x,0,z0),(x,0,z1),r,c,9))
        parts.append(box('bota',(s*.092,.041,.075),(.17,.32,.15),'#422d28',.033))
        parts.append(box('olho',(s*.066,.157,1.51),(.025,.018,.05),'#111111',.005))
    man = join(parts,'escala')
    import htflib
    tri,col = unpack(htflib._part_data(man,bpy.context.evaluated_depsgraph_get()))
    scene.add((tri*(1.8/tri[:,:,2].max()))@axis(-MARK['lugar_2']['rotY']).T+point('lugar_2'),col)
    scene.render(1600,1000,(-.12,-.015,.88),(2.85,4,3.13),3.53,aa=3).save(PREV/'mesa_34.png')


def chips():
    im = Image.new('RGB',(1500,950),BG)
    text(im,(54,36),'FICHAS   /   21',32,GOLD)
    text(im,(1440,47),'Ø 44 mm     ×     4,5 mm',22,CREAM,'ra')
    for i,n in enumerate(VALUES):
        scene = View()
        scene.stack((0,0,0),[i])
        x = 50+i*282
        im.paste(scene.render(272,248,(0,0,0),(0,0,1),.061,3),(x,110))
        im.paste(scene.render(272,104,(0,0,.002),(0,1,.15),.061,3),(x,363))
        text(im,(x+136,499),f'{n:,}'.replace(',','.'),26,CREAM,'mm')
    for j,k in enumerate((1,5,20)):
        scene = View()
        for i in range(5):
            scene.stack(((2-i)*.053,0,0),[i]*k)
        im.paste(scene.render(460,260,(0,0,.038),(.15,1,.53),.29,3),(50+j*470,566))
        text(im,(280+j*470,862),f'{k} ×',25,GOLD,'mm')
    im.save(PREV/'fichas.png')


def fraction(f,start,end):
    return max(0,min(1,(f-start)/(end-start)))


def game(view,name,f,pose):
    d,e = map(V,pose[:2])
    action,_,i = name.partition('_')
    i = i or '1'
    player,bank,bet = [label+'_'+i for label in ('cartas','banca','aposta')]
    hand = e if i=='2' else d
    angle = -MARK[bank]['rotY']
    if name=='Embaralhar':
        def pack(pos,height,tilt=0):
            for j in range(height):
                view.card(pos+V((0,0,.002*j)),0,52 if j==height-1 else 55,tilt)
        if f<15:
            pack(DISCARD,14)
        elif f<51:
            for k,p in enumerate((d,e)):
                sign = 1-2*k
                pos = p+V((-.041*sign,.032,-.041))
                if f<22:
                    pos = DISCARD.lerp(e+V((.043,.033,-.036)),fraction(f,15,22)) if k else pos
                pack(pos,7,sign*max(0,1-abs(f-42)/9)*19)
        elif f<79:
            pos = ((e+d)*.5).lerp(d,fraction(f,65,72))+V((0,.025,-.047))
            bend = max(0,1-abs(f-58)/6)
            if bend>0:
                for s in (-1,1):
                    pack(pos+V((s*.034,0,0)),7,bend*s*23)
            else:
                pack(pos,14)
        return
    view.bank()
    cash = [2,1,0,0]
    if action=='Cobrar':
        dest = point(bet).lerp(hand+V((0,.031,-.042)),fraction(f,12,15))
        view.stack(dest.lerp(TRAY,fraction(f,20,23)),cash)
    else:
        view.stack(point(bet),cash)
    if action=='Pagar' and f>=9:
        p = hand+V((0,.028,-.045))
        view.stack(p.lerp(point(bet)+V((0,0,.0184)),fraction(f,21,25)),cash)
    if action=='Dar':
        view.hand(bank,[45])
        view.hand(player,[22])
        if f>=7:
            k = fraction(f,14,21)
            p = (d+V((.023,.032,-.041))).lerp(point(player,1)+V((0,0,.002)),k)
            p.z += .055*math.sin(math.pi*k)
            view.card(p,angle*k,52 if k<.5 else 0,180*(1-k))
    elif action=='Virar':
        view.hand(player,[22,0])
        view.hand(bank,[45])
        k = fraction(f,11,18)
        p = point(bank,1)+V((0,0,.0025+.060*math.sin(k*math.pi)))
        view.card(p,angle,52 if k<.5 else 25,180*(1-k))
    elif action=='Recolher':
        for j,(mark,c) in enumerate(((player,22),(player,0),(bank,45),(bank,25))):
            k = fraction(f,10,23)
            p = (point(mark,j%2)+V((0,0,.001))).lerp(DISCARD,k)
            p.z += .055*math.sin(k*math.pi)+j*.0015
            view.card(p,angle*(1-k),c if k<.5 else 52,180*k)
    else:
        view.hand(player,[21,25] if action in ("Pagar","Lamentar") else [22,0])
        view.hand(bank,[45,25 if action in ('Pagar','Cobrar','Rir','Lamentar') else 52])


def frame(dealer,name,f,reach=False):
    pose = sample(ANIMS[name],f)
    scene = View()
    scene.table(dealer,pose,False)
    game(scene,name,f,pose)
    if reach:
        return scene.render(780,466,(0,-.275,1.18),(1.72,3,3.57),2.25)
    if name in ('Rir','Lamentar','Espanto','Saudar','Esperar'):
        return scene.render(960,540,(0,-.39,1.29),(-2.2,3.74,2.41),2.29)
    return scene.render(960,540,(0,-.31,1.23),(1.64,3.74,2.94),2.31)


def reach_sheet(dealer):
    im = Image.new('RGB',(1600,1060),BG)
    for j,(label,n,f) in enumerate([('SAPATO','Dar_1',7),('PISTA 0','Virar_0',11),
                                    ('PISTA 2','Virar_2',11),('BANDEJA','Pagar_1',9)]):
        x,y = 14+792*(j%2),12+526*(j//2)
        im.paste(frame(dealer,n,f,True),(x,y+42))
        text(im,(x+8,y+6),label,23,GOLD)
        text(im,(x+770,y+8),f'{n}   /   {f/FPS:.3f} s',18,CREAM,'ra')
    im.save(PREV/'alcance.png')


FRAMES = {
    'Embaralhar':[0,15,30,42,51,58,79,90],
    'Dar':[0,4,7,10,14,17,20,23],
    'Virar':[0,6,11,14,16,18,21,27],
    'Recolher':[0,5,10,15,19,23,27,33],
    'Pagar':[0,5,9,14,19,21,27,33],
    'Cobrar':[0,6,12,15,20,23,26,30],
    'Rir':[0,8,12,24,37,41,49,60],
    'Saudar':[0,7,14,19,24,34,42,54],
    'Lamentar':[0,8,14,24,31,39,45,60],
    'Espanto':[0,7,14,20,29,38,47,60],
    'Esperar':[0,10,14,17,38,56,75,90]
}


def sheet(dealer,name,video):
    clip = ANIMS[name]
    frames = FRAMES[name.split('_')[0]]
    assert frames[-1]==len(clip['mao_d'])-1
    events = {round(t*FPS):act for t,act in clip['eventos'] if not act.startswith('som:')}
    im = Image.new('RGB',(1660,634),BG)
    text(im,(25,17),name,28,GOLD)
    text(im,(1634,22),f"21    /    PIRATA     •     {clip['length']:.2f} s     •     30 fps",19,CREAM,'ra')
    path = PREV/f'clipe_{name}'
    if video:
        ff = subprocess.Popen(['ffmpeg','-v','error','-y','-f','rawvideo','-pixel_format','rgb24','-s','960x540',
                               '-r','30','-i','-','-c:v','libx264','-threads','4','-crf','16','-pix_fmt','yuv420p',
                               '-movflags','+faststart',path.with_suffix('.mp4')],stdin=subprocess.PIPE)
    for f in (range(frames[-1]+1) if video else frames):
        picture = frame(dealer,name,f)
        if video and f<frames[-1]:
            ff.stdin.write(picture.tobytes())
        if f in frames:
            j = frames.index(f)
            x,y = 12+412*(j%4),68+279*(j//4)
            im.paste(picture.resize((400,225),Image.Resampling.LANCZOS),(x,y))
            text(im,(x+3,y+234),f'{f/FPS:.3f} s',16)
            if f in events:
                text(im,(x+398,y+234),events[f],16,GOLD,'ra')
    if video:
        ff.stdin.close()
        assert ff.wait()==0
    im.save(path.with_suffix('.png'))
    print(name,flush=True)


if __name__=='__main__':
    args = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    dealer = Dealer()
    if not args or 'mesa' in args:
        stills(dealer)
    if not args or 'fichas' in args:
        chips()
    if not args or 'alcance' in args:
        reach_sheet(dealer)
    for name in ANIMS:
        if not args or name in args or 'folhas' in args or ('videos' in args and name in VIDEOS):
            sheet(dealer,name,name in VIDEOS and 'folhas' not in args)
