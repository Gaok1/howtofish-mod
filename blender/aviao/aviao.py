"""blender -b --factory-startup -P blender/aviao/aviao.py [-- A B C]"""
import sys, os
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.dirname(__file__))
from kit import *
from cockpit import cockpit

# piso, semienvergadura, pintura, patins, pivô do motor, ponta da cauda
DESIGN={
    'A':(.055,5.71,RED,.86,(0,1.89,3.35),1.4),
    'B':(1.04,6.18,'#df4933',1.18,(0,3.24,1.61),1.92),
    'C':(.19,6.42,TEAL,1.04,(0,-1.6,3.42),1.22)
}
def ski(m,s,lr,x,f):
    g=m.part('patins')
    x*=s
    # patim com bico recurvo, tala de ferro e tirantes
    for h,t,c,width in [(0,.026,IRON,.077),(.024,.092,WOOD,.123),(.11,.022,BONE,.095)]:
        g.add(loft([[(x+u*width,y,z+h+v*t) for u,v in [(-1,0),(1,0),(1,1),(-1,1)]]
                    for y,z in [(-1.66,-.31),(-1.32,-.35),(1.88,-.35),(2.37,-.18),(2.57,.086),(2.62,.22)]],c))
    for y,end in [(-1.32,'t'),(1.88,'f')]:
        H.marker('apoio_esqui_'+lr+end,(x,y,-.35))
    for y in (-1.11,1.28):
        g.add(rod((x,y,-.261),(s*.61,y,f+.35),.069,IRON))
        g.add(block((x,y,-.198),(.252,.185,.096),BR))
        g.add(rod((x,y,-.182),(s*.47,y+.25,f+.16),.046,MID))
    g.add(rod((x,2.58,.19),(x,1.25,-.19),.018,TAN))

def canoe(g,x,ys,w,h,bottom,c):
    rows=[]
    for t,a,b in [(-1,.18,.33),(-.79,.76,.09),(-.39,1,0),(.36,.96,0),(.73,.66,.18),(.94,.21,.49),(1,.04,.73)]:
        rows.append([(x+i*w*a,ys[0]+ys[1]*t,bottom+h*(j+b)) for i,j in [(0,0),(.73,.18),(1,.8),(.91,1),(-.91,1),(-1,.8),(-.73,.18)]])
    g.add(loft(rows,lambda i,j:[DARK,c,BONE,MID,BONE,c,DARK][j]))
    for s,_ in sides:
        g.add(sweep([r[3 if s>0 else 4] for r in rows],[w*.091]*7,5,DARK))

def insignia(g,s,f,c):
    # 41 e peixe-esqueleto pintados nos dois costados
    g.add(block((s*.781,.55,f+.688),(.035,.71,.49),c))
    a=W.rune([(-.39,.46,-.6,-.09),(-.6,-.09,-.04,-.09),(-.17,.31,-.17,-.46),(.16,.22,.39,.46),(.39,.46,.39,-.46)],.35,BONE,.012,.132)
    g.add(a.rot('Z',0 if s==1 else 180).mv(s*.803,.55,f+.69))
    a=W.rune([(-.92,0,.89,0),(-.66,0,-1,.32),(-.66,0,-1,-.32)]+[(u-.16,v,u,0) for u in (-.39,0,.37) for v in (-.33,.33)],.427,BONE,.015,.082)
    a.add(slab([(.21,-.12),(.45,0),(.21,.128)],.016,0,BONE))
    a.add(disc(.03,.024,TAR).mv(0,.293,.03))
    g.add(a.mv(s*.781,-.664,f+.697))

def hull(m,k,f,c):
    g=m.part('casco')
    if k=='B':
        # ventre entelado, espaldar e capô
        for spec in [
            [(-3.912,.088,.117,1.66),(-3.34,.2,.232,1.59),(-2.34,.48,.46,1.54),(-1.78,.75,.59,1.527)],
            [(-1.82,.72,.185,.828),(-.45,.78,.219,.802),(1.46,.74,.185,.828)],
            [(1.398,.76,.62,1.52),(2.1,.65,.585,1.58),(2.77,.514,.51,1.61)]]:
            g.add(loft([N.ring_y(y,w,h,0,z,10,.64) for y,w,h,z in spec],lambda i,j:(c if j not in (2,7,4,5) else BONE if j in (2,7) else DARK)))
        for s,lr in sides:
            g.add(block((s*.702,-.19,f+.49),(.129,3.27,1.2),c,.046))
            g.add(block((s*.76,-.19,f+.32),(.023,3.16,.11),BONE))
            canoe(g,1.18*s,(.21,2.54),.38,.529,-.301,WOOD)
            for y in (-1.04,1.24):
                g.add(rod((1.18*s,y,.202),(.56*s,y,.73),.069,TAN))
                g.add(rod((1.18*s,y,.22),(.51*s,-y,.73),.036,IRON))
                g.add(block((1.18*s,y,.239),(.71,.099,.048),RED))
            g.add(rod((1.18*s,-1,.225),(1.18*s,1.24,.231),.019,TAN))
        H.marker('quilha_degrau',(-1.18,.21-2.54*.39,-.301))
    else:
        # Casco aberto com degrau vertical e bordas de tábuas sobrepostas
        stations=[(-3.33,.189,.32,.98),(-2.64,.56,.02,1.04),(-1.8,.73,-.133,1.08),
                  (-.52,.745,-.17,1.08),(-.49,.745,-.299,1.08),(1.44,.745,-.219,1.08),
                  (2.27,.58,-.114,1.091),(3.06,.272,.21,1.196),(3.54,.035,.79,1.26)]
        g.add(loft([[(a*w,y,z+(f-.014-z)*b) for a,b in [(-.91,1),(-.66,.42),(0,0),(.66,.42),(.91,1)]] for y,w,z,_ in stations[:6]],DARK))
        for st in (stations[:3],stations[5:]):
            g.add(loft([[(a*w,y,z+(f+h-z)*b) for a,b in [(0,0),(.7,.14),(1,.78),(.98,1),(-.98,1),(-1,.78),(-.7,.14)]] for y,w,z,h in st],lambda i,j:[DARK,MID,WOOD,MID,WOOD,MID,DARK][j]))
        for s,_ in sides:
            for j in range(6):
                rows=[]
                for y,w,z,h in stations:
                    base=max(z,f-.094) if y<=1.44 else z
                    rows.append([(s*(w*(.935+.013*j)+u*min(.045,w)),y,base+(f+h-base)*(j+v)/6) for u,v in [(-1,0),(.83,0),(1,1.014),(-1,1.014)]])
                colors=[DARK,MID,c if k=='C' else WOOD,c if k=='C' else MID,WOOD,DARK]
                g.add(loft(rows,lambda i,b:colors[j] if b==1 else TAR))
            g.add(sweep([(s*w,y,f+h) for y,w,z,h in stations if y!=-.49],[.059]*8,7,BONE))
        H.marker('quilha_degrau',(0,-.49,-.299))
        g.add(rod((0,-2.36,f+.73),(0,-3.863,1.22),.155,MID,.105,8))
        g.add(wrap(-3.64,-3.38,.145,4).mv(z=1.11))
        # figura de proa: pinguim talhado / máscara da coruja
        if k=='A':
            g.add(oval((0,3.314,1.407),(.11,.143,.203),INK))
            g.add(oval((0,3.4,1.384),(.088,.088,.146),FUR))
            g.add(rod((0,3.417,1.498),(0,3.582,1.496),.04,BR,0))
            for s,_ in sides:
                g.add(ball(.02,GOLD).mv(s*.061,3.413,1.517))
        else:
            for s,_ in sides:
                g.add(sweep([(s*.25,2.8,.63),(s*.444,3.04,1.13),(s*.61,3.21,1.505),(s*.68,3.03,1.711)],[.16,.124,.085,0],7,[TAN,BONE,FUR]))
                g.add(oval((s*.24,3.211,1.159),(.242,.159,.209),BONE))
                for y,r,color in [(3.322,.14,INK),(3.354,.111,BR),(3.388,.059,INK)]:
                    g.add(rod((s*.244,y-.033,1.167),(s*.244,y+.033,1.167),r,color,n=10))
            g.add(rod((0,3.536,1.22),(0,3.685,.899),.125,BR,0))
        g.add(rod((-.29,2.52,f+1.08),(-.29,2.52,f+1.35),.024,IRON))
        lantern(m,(-.29,2.52,f+1.264),.081)
    for s,lr in sides:
        insignia(g,s,f,c)
        # chapa de conserto, rebites e costura de couro
        g.add(block((s*.785,-1.32,f+.44),(.034,.376,.265),STEEL,rot=(13,0,0)))
        for y in (-1.46,-1.2):
            for z in (.356,.513):
                g.add(disc(.022,.03,BR,6).mv(s*.81,y,z+f))
        for j in range(5):
            g.add(block((s*.793,1.039+.069*j,f+.69+.017*j),(.022,.023,.189),TAN,rot=(-28,0,0)))
        H.marker('respingo_'+lr,(s*(1.385 if k=='B' else .372),1.97,0))
        H.marker('embarque_'+lr,(s*(2.73 if k=='B' else 2.0),0,0))
    H.marker('desembarque',(-2.73 if k=='B' else -2,0,-.35))
    H.marker('camera_3p',(0,-9,3.5))
    
def lantern(m,pt,r):
    x,y,z=pt
    for t in (-1,1):
        m.part('casco').add(rod((x,y,z+t*r),(x,y,z+t*1.39*r),r*1.21,IRON,r))
    m.part('gelo','glow').add(rod((x,y,z-r),(x,y,z+r),r,GOLD))

def plume(x,y,z,w,l,lean=0,rise=0,bar=IRON):
    # Uma pena com nervura central em relevo e divisa escura na ponta
    return loft([[(x+lean*t+a*w*r,y-l*(t-.057*abs(a)*r),z+rise*t+b*.044*r)
                  for a,b in [(1,0),(0,1),(-1,0),(0,-.59)]]
                  for t,r in [(0,.61),(.49,1),(.627,.95),(.88,.73),(1,0)]],
                lambda i,j:bar if i==1 else (DOWN if j in (0,3) else SNOW))

def wing(m,k,f,span,c):
    a=m.part('asa')
    glow=m.part('gelo','glow')
    z=f+2.47
    y=-.146 if k!='C' else -.39
    front={'A':1.289,'B':1.45,'C':1.46}[k]
    end=span-(1.49 if k=='C' else .21)
    for s,lr in sides:
        # nariz arredondado e caixa de torção, recorte central para ver o céu
        def section(x,back,lead,thick):
            return [(s*x,b,z+h*thick) for b,h in [(back,-.059),(lead-.207,-.111),(lead,-.032),(lead,.042),(lead-.21,.122),(back,.063)]]
        a.add(loft([section(0,.583,front,1),section(.53,.575,front,1),section(.89,y+.035,front,1),section(end,y+.035,front-(.39 if k=='B' else 0),.88)],lambda i,j:[TAN,BONE,c,DOWN,FUR,DARK][j]))
        a.add(rod((s*.73,.83,z-.107),(s*end,.733,z-.094),.055,BONE))
        for j in range(2):
            g=m.joint(('flap_' if not j else 'aileron_')+lr,(s*(.918 if not j else 2.762),y,z))
            lo,hi=(.918,2.73) if not j else (2.762,end-.027)
            length=.45 if k!='C' else .706
            g.add(loft([[(s*x,y-b,z+h) for b,h in [(0,0),(.05,.06),(length-.057,.018),(length-.057,-.03),(.05,-.06)]] for x in [lo,hi]],lambda i,j:[IRON,FUR,c,DOWN,DARK][j]))
            count=round((hi-lo)/.35)
            step=(hi-lo)/count
            for i in range(count):
                g.add(plume(s*(lo+step*(i+.5)),y-.057,z+.056,.485*step,length-.026,0,-.037))
            for u in (lo+.067,hi-.067):
                a.add(rod((s*(u-.062),y,z),(s*(u+.062),y,z),.038,BR,n=8))
        count=round((end-.82)/.356)
        step=(end-.82)/count
        for i in range(count):
            x=.82+(i+.5)*step
            lead=front-(.39*(x-.89)/(end-.89) if k=='B' else 0)
            length=lead-y
            for row in range(2):
                a.add(plume(s*x,lead-length*(.093+.37*row),z+.146-row*.018,step*.567,length*(.516 if row else .505)+.044*sin(i*7),s*.047,-.049,NAVY if row else STEEL))
            a.add(chip((s*x,lead-.051,z+.026),(s*(x+.064),lead+.124,z+.139+.079*sin(i*2)),.114,SKY))
            if i%2==0:
                glow.add(chip((s*(x-.109),lead,z+.023),(s*(x-.14),lead+.102,z+.154),.073))
        for b in (end-.089,end):
            a.add(rod((s*b,y+.062,z),(s*b,front-(.41 if k=='B' else 0),z),.08,MID))
        if k=='B':
            # lona de resgate laçada por cima das penas
            for i in range(2):
                a.add(block((s*(end-.42-.292*i),.47,z+.153),(.221 if i==0 else .09,1.183,.043),c,rot=(2,0,0)))
            for i in range(4):
                a.add(block((s*(end-.57),.077+i*.234,z+.182),(.206,.022,.019),TAN,rot=(0,0,-17*s)))
        if k=='C':
            for i in range(7):
                a.add(plume(s*(end-.299),1.474-.169*i,z+.11-i*.013,.314,.476+.355*i,s*(1.48+.057*i),.542-.058*i))
            # plano inferior curto sustentado por ossos curvos
            a.add(loft([section(x,-.75+i*.13,1.076-i*.3,.84) for i,x in enumerate((.71,3.38,4.24))],lambda i,j:[DARK,BONE,BR,TEAL,TEAL,WOOD][j]).mv(z=-1.639))
            for i in range(9):
                a.add(plume(s*(1.018+i*.364),.647-.04*i,z-1.515,.239,1.54+.083*sin(i*2),.351*s,-.057))
            for yy in (-.27,.65):
                a.add(sweep([(s*3.5,yy,z-1.62),(s*3.89,yy,z-.87),(s*3.71,yy,z-.051)],[.097,.068,.085],6,BONE))
        else:
            a.add(rod((s*end,y+.049,z),(s*(end+.19),.309,z+.074),.073,c))
            a.add(rod((s*(end+.19),.309,z+.074),(s*end,front-(.406 if k=='B' else 0),z),.072,c))
        # montantes e estais
        for i,(yy,top) in enumerate([(-.864,.024),(1.233,1.044)]):
            a.add(rod((s*.697,yy,f+.96),(s*1.028,top,z-.045),.057,WOOD))
            a.add(rod((s*.718,yy,f+.36),(s*3.65,top,z-.07),.058,BONE))
            a.add(rod((s*.751,yy,f+.886),(s*4.361,1-top,z-.06),.014,IRON,n=4))
            a.add(rod((s*.697,yy,f+.97),(s*.736,yy+(top-yy)*.12,f+1.143),.068,HIDE))
        x=s*(end-.58 if k!='C' else 3.494)
        canoe(a,x,(.442,.867),.185,.351,.026,c)
        H.marker('apoio_boia_'+lr,(x,.442-.867*.39,.026))
        for yy in (-.091,.955):
            a.add(rod((x,yy,.287),(x+s*.123,yy if yy>0 else .112,z-.074 if k!='C' else z-1.7),.039,MID))
            a.add(rod((x,yy,.31),(s*2.5,.541,z-.083 if k!='C' else z-1.68),.018,IRON,n=4))

def tail(m,k,f,c,tz):
    g=m.part('cauda')
    y=-3.965
    if k!='B':
        g.add(rod((0,-3.751,1.181),(0,y+.102,tz),.091,WOOD))
    e=m.joint('profundor',(0,y,tz))
    for s,_ in sides:
        tip=1.723 if k!='C' else 2.102
        g.add(loft([[(s*x,b,tz+h) for b,h in [(y+.034,-.04),(v,-.053),(v,.069),(y+.034,.04)]] for x,v in [(0,-2.87),(tip-.26,-3.195),(tip,-3.523)]],lambda i,j:[TAN,WOOD,FUR,DARK][j]))
        e.add(loft([[(s*x,y+b,tz+h) for b,h in [(0,0),(-.064,.042),(-d,.025),(-d,-.025),(-.064,-.043)]] for x,d in [(0,.406),(tip-.225,.483),(tip,.285)]],lambda i,j:BONE if j==1 else c))
        for i in range(5):
            g.add(plume(s*(.245+.291*i),-2.981-i*.086,tz+.091,.183,.926-i*.086,s*.094,-.017))
        for x in (.188,tip-.231):
            g.add(rod((s*x-.087,y,tz),(s*x+.087,y,tz),.04,BR))
        g.add(rod((0,-3.114,tz-.248),(s*1.219,-3.586,tz),.034,MID))
    # folga sobre o profundor mesmo em curso total
    g.add(slab([(-3.99,tz),(-2.939,tz),(-3.395,tz+.764),(-3.653,tz+1.125),(-3.98,tz+1.17)],.133,.023,c))
    g.add(rod((0,-4.013,tz+.045),(0,-4.013,tz+1.165),.054,IRON))
    r=m.joint('leme',(0,-4.013,tz+.291),Z)
    r.add(slab([(-4.034,tz+.301),(-4.489,tz+.351),(-4.583,tz+.843),(-4.421,tz+1.099),(-4.038,tz+1.163)],.081,.016,MID))
    for h in (.422,.974):
        r.add(block((0,-4.226,tz+h),(.102,.411,.085),BONE))
    for s,_ in sides:
        g.add(disc(.164,.018,FUR,10).mv(.069*s,-3.669,tz+.597))
        g.add(disc(.115,.02,NAVY,10).mv(.08*s,-3.669,tz+.597))
        g.add(disc(.057,.021,GOLD,8).mv(.092*s,-3.669,tz+.597))
    # peixe seco no mastro
    g.add(rod((0,-3.747,tz+1.09),(0,-3.747,tz+1.548),.022,BR))
    g.add(rod((0,-3.747,tz+1.528),(0,-3.84,tz+1.476),.012,TAR))
    m.part('biruta','windy').add(lathe([(-4.538,.128,RED),(-4.359,.051,GOLD),(-4.248,.087,RED),(-3.982,.109,BONE),(-3.823,.065)],6, sx=.54,cz=tz+1.481))
    # os três apoios assentam ao levantar o nariz em atan(.17 / 2.28)
    g.add(sweep([(0,-3.06,tz-.15),(0,-3.28,.232),(0,-3.6,-.109)],[.076,.054,.062],6,MID))
    g.add(rod((0,-2.178,f+.12),(0,-3.47,.041),.035,IRON))
    g.add(slab([(-3.82,-.11),(-3.60,-.18),(-3.17,-.12),(-3.065,-.008),(-3.39,-.067),(-3.735,-.055)],.117,0,IRON))
    H.marker('apoio_cauda',(0,-3.6,-.18))

def motor(m,k,f,c,pt):
    x,y,z=pt
    g=m.part('motor')
    d=-1 if k=='C' else 1
    if k=='B':
        g.add(lathe([(2.618,.551,IRON),(2.784,.59,c),(3.024,.59,BR),(3.094,.512,INK)],12,cz=z))
        for i in range(9):
            a=tau*i/9
            g.add(rod((.181*sin(a),3.104,z+.181*cos(a)),(.442*sin(a),3.104,z+.442*cos(a)),.068,STEEL))
        base=2.696
    else:
        base=y-d*.977
        for s,_ in sides:
            g.add(rod((s*.397,.893,f+2.546),(s*.172,y-d*.426,z-.139),.06,MID))
            g.add(rod((s*.397,.635,f+2.543),(s*.176,base,z-.138),.059,WOOD))
        g.add(block((0,y-d*.691,z),(.666,.971,.548),c,.103))
        g.add(block((0,y-d*.683,z-.077),(.699,.97,.151),BONE,.044))
        g.add(block((0,y-d*.683,z+.259),(.494,.719,.098),IRON,.037))
        for u in (.389,.924):
            g.add(block((0,y-d*u,z),(.701,.06,.571),HIDE,.022))
        for s,_ in sides:
            for j in range(4):
                g.add(block((s*.331,y-d*(.51+j*.09),z+.107),(.034,.041,.129),IRON))
    g.add(rod((0,y-.232*d,z),(0,y,z),.165,IRON,.12,10))
    exit=(.721,base-.479,z+.068)
    g.add(sweep([(.29,base,z),(.631,base,z),(.685,base-.094,z),exit],[.073]*4,7,IRON))
    g.add(rod((.688,base-.144,z+.009),(.703,base-.247,z+.028),.084,COP))
    g.add(rod(exit,(.722,base-.497,z+.071),.059,INK))
    H.marker('escape',exit)
    p=m.joint('helice',pt,Y)
    p.add(lathe([(-.146,.087,BR),(-.071,.17,STEEL),(.059,.166,BR),(.152,.097,GOLD),(.18,0)],10).mv(*pt))
    n=2 if k=='A' else 3
    for i in range(n):
        blade=loft([[(a*w+off,b*.032+a*w*.18,h) for a,b in [(-1,0),(0,-1),(1,0),(0,1)]] for h,w,off in [(.092,.046,0),(.473,.097,-.025),(.769,.096,.018),(.814,.094,.029),(.891,.067,.05),(.939,0,.066)]],lambda i,j:[DARK,WOOD,GOLD,RED,BONE,DARK][i])
        p.add(blade.rot('Y',(24 if k=="A" else 16)+360*i/n).mv(*pt))

def build(k):
    f,span,c,x,hub,tz=DESIGN[k]
    m=Model('aviao_')
    cockpit(m,f,c)
    hull(m,k,f,c)
    for s,lr in sides:
        ski(m,s,lr,x,f)
    wing(m,k,f,span,c)
    tail(m,k,f,c,tz)
    motor(m,k,f,c,hub)
    data=m.export('aviao_'+k)
    nt={p['name'][6:]:len(p['t'])//3 for p in data['parts']}
    inside=sum(list(nt.values())[:list(nt).index('casco')])
    print(nt,inside,data['bounds'])
    assert inside<=6000 and triangles(data)<=16000
    return data

if __name__=='__main__':
    for k in (sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else 'ABC'):
        build(k)
