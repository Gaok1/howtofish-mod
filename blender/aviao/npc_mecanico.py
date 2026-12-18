"""Hélio Asa-Torta. Roupa flexível e acessórios rígidos em T-pose."""
import os,sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.dirname(__file__))
from kit import *

def build():
    H.clear_scene()
    skin='#edaa71'
    coat='#307079'
    belt='#42251d'
    body,head,upper,cold=Geo(),Geo(),Geo(),Geo()
    clothes=Geo()
    def put(g,bone=None,mat='default'):
        o=realize(g,bone or 'parka',mat)
        if bone:o['htf_bone']=bone
    def torso(rows,colors):
        return loft([N.ring_z(z,w,d,x,y,10,sq=.81) for z,w,d,x,y in rows],
                    lambda i,j:colors[max(0,min(i,len(colors)-1))])
    clothes.add(torso([(.372,.129,.113,-.006,0),(.404,.148,.123,-.005,0),(.441,.139,.118,-.004,0),
                       (.63,.116,.098,0,0),(.837,.118,.112,.011,0),(.974,.145,.105,.008,.003),
                       (1.034,.11,.082,0,.003),(1.115,.056,.043,0,.005)],
                      [TAN,BONE,coat,coat,coat,NAVY,DARK]))
    body.add(block((.007,.11,.844),(.018,.015,.374),NAVY,rot=(0,4,0)))
    for z in (.741,.843,.944):
        body.add(rod((.008,.11,z),(.008,.132,z),.012,BR))
    body.add(torso([(.572,.133,.115,0,0),(.643,.138,.117,0,0)],[belt]))
    body.add(block((0,.12,.604),(.064,.019,.059),BR,.006))
    body.add(block((0,.13,.604),(.043,.01,.033),belt))
    body.add(block((.074,.091,.779),(.079,.025,.082),HIDE,rot=(7,-13,-26)))
    for i in range(4):
        body.add(block((.039+.015*i,.121-i*.006,.805+.003*i),(.006,.01,.016),BONE))
    for x,y,z,r in [(-.054,.105,.517,.047),(-.024,.114,.471,.016),(-.063,.104,.554,.017),(-.044,.108,.88,.028)]:
        body.add(oval((x,y,z),(r,.01,r*.79),INK))
    for s,_ in sides:
        side=N.side(s)
        clothes.add(N_arm(s,coat))
        hand=Geo()
        if s<0:
            hand.add(loft([N.ring_x(-x,r,r*.8,seg=7) for x,r in [(.465,.044),(.529,.059),(.588,.052),(.63,.029)]],HIDE))
            hand.add(oval((-.533,.056,1),(.037,.026,.028),WOOD))
        else:
            hand.add(oval((.523,0,1),(.068,.05,.031),skin))
            for j in range(4):
                hand.add(rod((.55,-.029+j*.019,1),(.609-.005*abs(j-2),-.029+j*.019,.993),.012,skin,.009))
            hand.add(oval((.531,.043,1.005),(.036,.018,.018),skin))
        put(hand,'Hand_'+side)
        clothes.add(torso([(.125,.052,.063,s*.062,0),(.27,.061,.068,s*.062,0),(.481,.065,.064,s*.061,0)],[NAVY,IRON]))
        boot=Geo()
        boot.add(torso([(.041,.057,.067,s*.064,0),(.19,.064,.071,s*.064,0),(.223,.073,.079,s*.064,0),(.245,.072,.08,s*.064,0)],[belt,HIDE,BONE]))
        put(boot,'LegLower_'+side)
        boot=loft([N.ring_y(y,w,h,s*.064,z,sq=.59) for y,w,h,z in [(-.077,.049,.034,.039),(.012,.067,.06,.065),(.138,.062,.041,.048),(.196,.046,.029,.035)]],DARK)
        boot.add(block((s*.064,.059,.013),(.119,.271,.025),INK,.01))
        boot.add(block((s*.064,.132,.065),(.113,.034,.039),HIDE,.008))
        put(boot,'Foot_'+side)
        # bainhas e ferramentas
        body.add(block((s*.126,.056,.573),(.072,.085,.102),MID,.009,rot=(0,0,-s*28)))
        body.add(rod((s*.11,.083,.463),(s*.156,.084,.691),.015,WOOD if s<0 else STEEL))
        if s<0:
            body.add(block((-.156,.084,.702),(.094,.043,.039),IRON,.006,(0,12,0)))
        else:
            for u in (-1,1):
                body.add(sweep([(.156,.084,.68),(.16+u*.032,.084,.709),(.161+u*.024,.084,.736)],[.016,.015,.011],5,SILVER))
    # cachecol longo desviado pelo vento
    body.add(torso([(1.002,.128,.116,.005,0),(1.048,.146,.121,0,0),(1.083,.136,.113,-.008,0),(1.12,.088,.08,0,0)],['#992936',RED,'#df4933']))
    body.add(loft([N.ring_z(z,.047,.017,x,y,6) for x,y,z in [(-.091,.087,1.08),(-.103,.122,.991),(-.09,.124,.889),(-.127,.137,.755),(-.148,.142,.716),(-.159,.138,.673)]],lambda i,j:GOLD if i==3 else RED))
    for j in range(4):
        body.add(rod((-.188+j*.019,.139,.688),(-.204+j*.019,.138,.632+j*.004),.008,RED,.005))
    # rosto, olhos nos pivôs do Character, costeletas, bigode de guidão
    head.add(torso([(1.093,.039,.038,0,.01),(1.142,.066,.071,0,.014),(1.212,.087,.085,0,.013),(1.294,.091,.088,0,.009),(1.345,.078,.077,0,.007)],[skin]*4))
    head.add(oval((0,.109,1.249),(.027,.031,.023),RED))
    head.add(block((0,.096,1.206),(.05,.014,.021),TAR))
    put(oval((0,.101,1.20),(.027,.012,.008),'#aa4b39'),'MouthLower')
    head.add(torso([(1.309,.109,.109,0,-.005),(1.361,.115,.113,0,-.005),(1.412,.089,.085,0,-.01),(1.432,.046,.045,0,-.008)],[DARK,MID,WOOD]))
    head.add(torso([(1.15,.081,.067,0,-.034),(1.209,.107,.075,0,-.037),(1.328,.11,.095,0,-.023)],[STEEL,DARK]))
    head.add(torso([(1.33,.121,.12,0,-.005),(1.361,.119,.12,0,-.005)],[INK]))
    head.add(block((0,.115,1.349),(.088,.023,.019),BR))
    for s,_ in sides:
        N.eye(s,r=.032,pr=.012,look=(.002,.001))
        head.add(oval((s*.057,.079,1.238),(.026,.013,.018),'#db7153'))
        head.add(rod((s*.019,.099,1.311),(s*.076,.087,1.318+s*.009),.009,IRON,.006))
        upper.add(sweep([(0,.108,1.222),(s*.035,.118,1.223),(s*.075,.107,1.214),(s*.107,.089,1.243)],[.012,.021,.015,.002],6,[STEEL,DOWN,FUR]))
        for j in range(2):
            upper.add(chip((s*(.053+j*.02),.116,1.213),(s*(.056+j*.021),.113,1.171+j*.014),.009,ICE))
        head.add(oval((s*.106,-.005,1.234),(.043,.074,.126),BONE))
        head.add(oval((s*.123,-.011,1.245),(.035,.067,.111),MID))
        head.add(disc(.032,.023,BR).mv(s*.147,-.004,1.247))
        x=s*.051
        head.add(lathe([(.073,.051,TAR),(.12,.051,BR),(.135,.044,INK),(.14,.039)],10,cx=x,cz=1.358))
        cold.add(lathe([(.14,.036,SKY),(.149,.028,SKY),(.15,0)],10,cx=x,cz=1.358))
        head.add(oval((x-.012,.15,1.369),(.01,.004,.008),SNOW))
    head.add(barred(.249,.063).rot('X',26).rot('Y',-32).mv(-.109,-.027,1.249))
    put(clothes)
    put(head,'Head')
    put(upper,'MouthUpper')
    put(cold,'Head','glow')
    put(body,'Body')
    path=N.export_npc('mecanico',list(bpy.context.scene.objects))
    ok,n=N.validate(path)
    assert ok and 1500<=n<=4000

def N_arm(s,coat):
    return loft([N.ring_x(s*x,r,r*1.03,seg=8) for x,r in [(.081,.056),(.147,.071),(.263,.059),(.318,.063),(.374,.061),(.44,.054),(.462,.064),(.493,.054)]],lambda i,j:[coat,coat,coat,HIDE if s>0 else NAVY,coat,BONE,TAN,TAN][i])

if __name__=='__main__':
    build()
