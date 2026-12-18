"""Oficina no extremo leste. Origem na água sob o centro do vão."""
import os,sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.dirname(__file__))
from kit import *

SITE=(39.45,-21.34,0)
YAW=90
F=1.58
SPAWN=10.2

def build():
    m=Model('hangar_')
    deck=m.part('estrado','default','mesh')
    walls=m.part('alvenaria','default','mesh')
    roof=m.part('cobertura')
    trim=m.part('ferragens')
    light=m.part('lampioes','glow')
    air=m.part('varal','windy')
    rng=random.Random(983)
    timbers=[WOOD,MID,'#975e41','#805039']
    # Piso contínuo, corredor de acesso pela retaguarda e toras da rampa
    deck.add(block((0,-1.26,F-.167),(15.72,8.84,.29),DARK))
    for i in range(26):
        deck.add(block((0,-5.5+i*.339,F-.042),(15.64,.328,.084),rng.choice(timbers)))
    deck.add(block((0,-6.16,F-.172),(2.42,1.105,.139),WOOD,rot=(8,0,0)))
    for s,_ in sides:
        deck.add(block((s*5.196,3.835,F-.155),(5.29,1.368,.31),MID))
    for x in [-6.94,-2.42,2.42,6.94]:
        deck.add(block((x,-.56,F-.376),(.32,10.56,.41),DARK))
        for y in (-4.73,.08,4.23):
            walls.add(rod((x,y,.84 if y<0 else -4.26),(x,y,F-.306),.204,MID,n=8))
    for i in range(16):
        x=(i-7.5)*.315
        deck.add(rod((x,3.082,F-.178),(x,8.075,-1.248),.176,rng.choice(timbers),n=8))
    for s,_ in sides:
        trim.add(rod((s*2.28,3.082,F+.036),(s*2.28,8.075,-1.033),.05,IRON))
        for j in range(2):
            x=s*(3.69+.702*j)
            walls.add(rod((x,4.192,-3.798),(x,4.192,F+.486),.156,MID,n=8))
            trim.add(wrap(-.12,.12,.163,4).rot('X',90).mv(x,4.192,F+.22))
            trim.add(oval((x,4.19,F+.49),(.184,.19,.065),FUR))
    # blocos de gelo, esteios e costelas de baleia
    for s,_ in sides:
        for j in range(3):
            z=F+.212+j*.424
            for i in range(7):
                walls.add(block((7.45*s,-4.794+i*1.326,z),(.58,1.32,.422),rng.choice([DOWN,'#a1e7ff','#91cddb']),.041 if i%2 else 0,rot=(0,0,rng.uniform(-2,2))))
            for i in range(4):
                walls.add(block((s*(2.465+i*1.389),-5.178,z),(1.372,.54,.422),rng.choice([FUR,DOWN,'#a1e7ff']),.037 if i%2 else 0))
        for y in [-5.18,-.616,3.969]:
            walls.add(rod((7.373*s,y,F-.2),(7.328*s,y,F+4.72),.235,DARK,.2,8))
            for z in (F+1.48,F+4.149):
                trim.add(wrap(-.131,.131,.245,3).rot('X',90).mv(7.345*s,y,z))
            roof.add(sweep([(s*7.26,y,F+2.11),(s*7.019,y,F+3.531),(s*6.57,y,F+4.279),
                            (s*4.57,y,F+5.109),(s*2.671,y,F+5.526)],[.177,.235,.217,.169,.043],7,[TAN,BONE,BONE,FUR]))
            roof.add(rod((s*7.948,y,F+4.335),(0,y,F+6.527),.182,MID,n=8))
        roof.add(rod((s*7.38,-5.6,F+4.447),(s*7.38,4.578,F+4.447),.174,WOOD))
        # telhado em duas águas com chapas de neve de contorno irregular
        for i in range(21):
            y=-5.605+.499*i
            roof.add(block((s*4.01,y,F+5.596),(8.46,.492,.197),rng.choice(timbers),rot=(0,s*15.42,0)))
            roof.add(block((s*4.038,y,F+5.821),(rng.uniform(8.34,8.66),.542,rng.uniform(.21,.32)),rng.choice([FUR,SNOW]),rot=(0,s*15.42,0)))
        for i in range(14):
            x=.39+i*.574
            roof.add(chip((s*x,4.53,F+6.75-.276*x),(s*x,4.566,F+6.52-.276*x-rng.uniform(.07,.52)),.11,SKY))
        roof.add(rod((s*8.12,4.507,F+4.478),(0,4.507,F+6.679),.156,DARK,n=8))
        # aparadores da fachada
        for i in range(8):
            x=s*(.416+.834*i)
            h=1.888-.255*abs(x)
            roof.add(block((x,4.129,F+4.635+h*.5),(.817,.135,h),rng.choice(timbers)))
        for y in (3.967,-4.46):
            x=s*6.844
            z=F+3.022
            trim.add(rod((x,y,z+.306),(x,y,F+4.588),.032,IRON))
            for u in (-1,1):
                trim.add(rod((x,y,z+u*.242),(x,y,z+u*.377),.274,IRON,.169))
            light.add(rod((x,y,z-.24),(x,y,z+.24),.198,'#ffb845',n=8))
        # cortinas de pele denteadas do lado de fora das colunas
        for j in range(5):
            y=-4.645+j*.816
            low=F+1.306+.22*sin(5*j)
            air.add(loft([[(s*x,y+u*.427,z+u*.071) for x,z in [(7.51,F+4.49),(7.6,F+4.49),(7.821,low),(7.717,low)]] for u in (-1,1)],BONE if j%2 else TAN))
    roof.add(rod((-7.44,4.05,F+4.65),(7.44,4.05,F+4.65),.2,DARK,n=8))
    # placa com hélice de madeira cruzando o emblema
    trim.add(block((0,4.443,F+5.348),(4.599,.355,1.048),TEAL,.113))
    for s,_ in sides:
        trim.add(rod((0,4.68,F+5.35),(s*1.662,4.68,F+5.35+s*.238),.082,WOOD,.158,7))
        trim.add(rod((s*1.647,4.68,F+5.35+s*.238),(s*1.844,4.68,F+5.35+s*.264),.161,GOLD,.139))
        trim.add(barred(.796,.21).rot('Y',s*46).mv(s*1.418,4.72,F+4.989))
    trim.add(rod((0,4.6,F+5.35),(0,4.93,F+5.35),.256,BR,.171,10))
    # bancada, morsa e latas de óleo
    for x in (-6.48,-3.18):
        for y in (-4.64,-3.911):
            trim.add(block((x,y,F+.48),(.184,.186,.96),DARK))
    trim.add(block((-4.84,-4.28,F+.955),(4.124,1.171,.158),WOOD,.047))
    for z,w in [(1.114,.577),(1.256,.434)]:
        trim.add(block((-3.716,-3.973,F+z),(w,.508,.161),IRON))
    for x in (-3.915,-3.546):
        trim.add(block((x,-3.973,F+1.411),(.142,.54,.203),STEEL))
    trim.add(rod((-3.414,-3.968,F+1.266),(-3.075,-3.968,F+1.266),.045,BR))
    trim.add(rod((-3.144,-3.968,F+1.077),(-3.144,-3.968,F+1.484),.036,IRON))
    for x in (-6.31,-5.735):
        trim.add(block((x,-4.22,F+1.323),(.44,.39,.573),RED,.051))
        trim.add(block((x,-4.22,F+1.303),(.467,.403,.157),BONE))
        trim.add(rod((x,-4.22,F+1.569),(x+.076,-4.22,F+1.736),.094,IRON,.058))
    for i in range(3):
        x=3.04+i*1.338
        trim.add(block((x,-4.189,F+.53),(1.24,1.192,1.048),MID,.035))
        for z in (.12,.91):
            trim.add(block((x,-3.574,F+z),(1.243,.061,.139),WOOD))
        trim.add(block((x,-3.558,F+.524),(1.338,.08,.137),TAN,rot=(0,38,0)))
    for s,_ in sides:
        trim.add(rod((s*7.33,-4.88,F+3.362),(s*1.65,-4.88,F+2.964),.037,HIDE))
        for i in range(7):
            x=s*(2.023+i*.751)
            z=F+2.86+abs(x)*.071
            if i in (1,4,5):
                air.add(block((x,-4.889,z-.572),(.729,.105,1.226),[TEAL,RED,BONE][i%3],rot=(0,4*s,0)))
            else:
                air.add(barred(.975,.32).rot('X',180).rot('Y',11*s).mv(x,-4.876,z+.059))
            trim.add(block((x,-4.848,z),(.12,.166,.224),BR))
    H.marker('npc_mecanico',(-4.312,2.946,F),-28)
    H.marker('aviao_inacabado',(0,0,F+.621))
    H.marker('aviao_spawn',(0,SPAWN,0))
    H.marker('aviao_terra',(0,0,F+.448))
    H.marker('placa',(0,4.94,F+5.35))
    data=m.export('prop_hangar_aviao')
    print({p['name']:len(p['t'])//3 for p in data['parts']})
    assert triangles(data)<=10000

if __name__=='__main__':
    build()
