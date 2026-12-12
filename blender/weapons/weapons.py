"""Generate the six static hand props and their illustrated inventory sheet."""
import math
import sys
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from modeling import (H, ROOT, Part, bar, barrel, export, gem, relief, skull, tube,
                      BRASS, BRONZE, GOLD, IRON, RIM, DARK, INK, WOOD, WALNUT,
                      ROPE, IVORY, ICE, MINT)


def binding(part, y0, y1, radius, turns, color, thickness, z=0):
    pts=[]
    for i in range(turns*6+1):
        angle=i*math.tau/6
        pts.append((math.cos(angle)*radius,y0+(y1-y0)*i/(turns*6),z+math.sin(angle)*radius))
    tube(part,pts,[thickness]*len(pts),color,4)


def tridente():
    p, pearl = Part('coral_staff'), Part('tide_pearl','glow')
    barrel(p,0,0,[(-.40,.020),(-.38,.035),(-.32,.029),(.54,.027),(.63,.051),(.67,.046)],
           [BRONZE,BRASS,'#bc9271',WALNUT,BRASS,BRONZE])
    binding(p,-.12,.14,.029,7,ROPE,.007)
    for y in [-.14,.145,.475,.514]:
        bar(p,(0,y,0),(0,y+.015,0),.034,BRONZE)
    coral=['#a83962','#f0508c','#f05050','#f07b50','#ffa1a1']
    def branch(yz,rads,colors,offset=0):
        tube(p,[(offset,y,z) for y,z in yz],rads,
             lambda k,j: colors[min(max(k,0),len(colors)-1)],7)
    branch([(.58,0),(.68,0),(.82,.011),(.93,.001),(1.025,.018),(1.10,.012)],
           [.040,.057,.037,.039,.024,.002],coral)
    for sign in [-1,1]:
        branch([(.64,0),(.695,.065*sign),(.70,.139*sign),(.74,.194*sign),
                (.83,.22*sign),(.919,.22*sign),(1.00,.254*sign)],
               [.042,.045,.041,.037,.035,.023,.002],coral)
        branch([(.85,.219*sign),(.876,.180*sign),(.865,.146*sign)],
               [.025,.017,.002],coral[2:])
        branch([(.731,.176*sign),(.746,.245*sign),(.726,.268*sign)],
               [.024,.017,.002],coral[1:])
    branch([(.938,.005),(.946,-.047),(.921,-.071)],[.026,.022,.002],coral[2:])
    for s in [-1,1]:
        bar(p,(s*.03,.665,0),(s*.063,.665,0),.070,BRASS,10,end=.064)
        gem(pearl,(s*.065,.665,.002),(.034,.052,.052),'#50e5f0')
    H.marker('tip',(0,1.10,.012))
    H.marker('left_hand',(0,.37,0))
    return [p,pearl]


def espada_peixe():
    p, frost = Part('frozen_swordfish'), Part('frost_chips','glow')
    # Opaque palette ice encases the edges. The dark-blue fish reads through the large central facet.
    relief(p,[(.08,.014),(.165,.108),(.30,.143),(.49,.152),(.64,.10),(.72,.035),
              (.66,-.077),(.49,-.14),(.28,-.127),(.16,-.079)],.13,ICE,bevel=.22)
    sections=[(.062,.002,.022,.023),(.17,.007,.059,.057),(.29,.012,.095,.096),
              (.45,.015,.100,.114),(.57,.024,.092,.102),(.66,.026,.071,.069),(.725,.02,.020,.028)]
    rows=[]
    for y,z,rx,rz in sections:
        rows.append([(rx*math.cos(a),y,z-rz*math.sin(a)) for a in [i*math.tau/8 for i in range(8)]])
    stripes=['#517287','#c1dceb','#c1dceb','#517287','#285a79','#1c3f54','#1c3f54','#3980a8']
    p.loft(rows,lambda k,j:stripes[j])
    relief(p,[(.63,.051),(.76,.056),(1.02,.037),(.775,.008),(.64,-.006)],.062,'#71a1bc',bevel=.14)
    relief(p,[(.20,.083),(.30,.147),(.454,.248),(.435,.138),(.50,.108)],.038,'#285a79')
    for s in [-1,1]:
        # Pectoral fins, a gold iris and an off-centre glint on each side.
        relief(p,[(.49,.002),(.421,-.020),(.34,-.101),(.428,-.078)],.023,'#285a79',s*.090)
        for x,r,c in [(.081,.038,IRON),(.093,.031,GOLD),(.104,.019,INK)]:
            bar(p,(s*x,.605,.048),(s*(x+.012),.605,.048),r,c,10)
        gem(p,(s*.118,.611,.057),(.005,.006,.006),'#ffffff',6)
    relief(p,[(.08,.014),(-.02,.022),(-.148,.133),(-.112,.029),(-.083,-.006),
              (-.165,-.118),(-.092,-.098),(.014,-.021),(.09,-.016)],.041,'#285a79')
    barrel(p,0,0,[(-.070,.026),(-.058,.034),(.069,.034),(.085,.026)],
           [BRONZE,'#875151',BRONZE,BRONZE])
    binding(p,-.06,.073,.032,5,'#ebc1c1',.009)
    for s in [-1,1]:
        for outline in [[(.19,.077),(.29,.145),(.34,.129),(.275,.075)],
                        [(.46,-.11),(.55,-.119),(.61,-.080),(.52,-.09)],
                        [(.13,.033),(.183,.083),(.20,.074),(.156,.019)]]:
            relief(frost,outline,.010,MINT,s*.070)
    H.marker('tip',(0,1.02,.037))
    return [p,frost]


def stock(p, short=False):
    if short:
        outline=[(-.39,.073),(-.35,.099),(-.14,.100),(-.06,.13),(.14,.125),
                 (.19,.061),(.096,.036),(.036,.032),(-.035,-.067),(-.09,-.066),
                 (-.062,.018),(-.19,-.004),(-.372,-.104),(-.40,-.096)]
    else:
        outline=[(-.39,.118),(-.355,.13),(-.20,.107),(-.10,.11),(-.04,.143),(.32,.116),
                 (.36,.071),(.16,.050),(.046,.054),(.001,.016),(-.05,-.099),
                 (-.11,-.091),(-.084,.016),(-.16,.030),(-.374,-.062),(-.40,-.052)]
    relief(p,outline,.095,WALNUT if short else WOOD,bevel=.085)
    relief(p,[(outline[0][0]-.007,outline[0][1]),(outline[0][0]+.023,outline[0][1]+.009),
              (outline[-2][0]+.018,outline[-2][1]),(outline[-1][0]-.007,outline[-1][1])],.097,BRONZE)


def arpao():
    p, bolt = Part('whaler'),Part('harpoon_bolt')
    stock(p)
    barrel(p,0,.13,[(-.098,.038),(-.07,.047),(.29,.047),(.32,.034),(.695,.031),
                     (.71,.043),(.755,.043),(.755,.022),(.724,.020)],
           [BRONZE,IRON,BRASS,RIM,IRON,BRONZE,BRASS,DARK,INK])
    for y in [.31,.52,.63]:
        bar(p,(0,y,.13),(0,y+.024,.13),.038,BRONZE)
    relief(p,[(.19,.118),(.38,.114),(.36,.066),(.205,.055),(.175,.076)],.081,WOOD)
    bar(bolt,(0,-.02,.181),(0,.812,.181),.012,'#879ba5',8)
    relief(bolt,[(.748,.181),(.789,.21),(.90,.182),(.789,.158),(.745,.127),(.766,.171)],
           .035,'#c1dceb')
    # External reel with deep flanges and four rope turns.
    y,z=.12,.009
    bar(p,(-.074,y,z),(.074,y,z),.065,BRONZE,12)
    for x in [-.057,-.032,-.007,.018,.043]:
        bar(p,(x,y,z),(x+.018,y,z),.073,'#bca371',12)
    for s in [-1,1]:
        bar(p,(s*.060,y,z),(s*.076,y,z),.088,IRON,12)
        bar(p,(s*.077,y,z),(s*.083,y,z),.066,BRONZE,10)
        for a in range(4):
            dy=.044*math.cos(a*math.pi/2+.5); dz=.044*math.sin(a*math.pi/2+.5)
            bar(p,(s*.084,y+dy,z+dz),(s*.085,y+dy,z+dz),.014,DARK,7)
        bar(p,(s*.084,y,z),(s*.092,y,z),.019,GOLD)
    H.marker('muzzle',(0,.755,.13))
    H.marker('left_hand',(0,.274,.079))
    return [p,bolt]


def escopeta_glacial():
    p, barrels, frost=Part('glacial_stock'),Part('barrels'),Part('barrel_frost','glow')
    stock(p,True)
    relief(p,[(-.125,.115),(-.099,.166),(.105,.158),(.131,.079),(.042,.042),(-.068,.048)],
           .112,IRON)
    for s in [-1,1]:
        bar(p,(s*.054,.04,.108),(s*.061,.04,.108),.022,BRASS)
        barrel(barrels,s*.039,.141,[(.06,.041),(.10,.046),(.53,.039),(.555,.043),(.597,.044),
                                     (.597,.029),(.553,.029)],
               [BRONZE,IRON,'#517287',RIM,ICE,DARK,INK],10)
    relief(barrels,[(.11,.112),(.41,.112),(.43,.079),(.38,.044),(.16,.038),(.111,.057)],
           .125,'#875e51')
    for y in [.168,.216,.264,.312]:
        relief(barrels,[(y,.095),(y+.013,.097),(y+.013,.056),(y,.053)],.128,BRONZE)
    # Faceted collars interrupt the dark barrels. Hanging lobes have irregular lengths.
    for s in [-1,1]:
        for y,length in [(.33,.042),(.435,.077),(.505,.048)]:
            barrel(frost,s*.039,.141,[(y-.012,.040),(y,.047),(y+.025,.048),(y+.038,.040)],
                   ['#71a1bc',ICE,MINT,ICE],8)
            tube(frost,[(s*.066,y+.010,.12),(s*.070,y+.016,.092),
                        (s*.067,y+.021,.112-length)],[.019,.015,.002],ICE,5)
        tube(frost,[(s*.024,.35,.169),(s*.040,.37,.214),(s*.052,.385,.235)],
             [.022,.014,.002],MINT,5)
    H.marker('muzzle',(0,.597,.141))
    H.marker('left_hand',(0,.257,.064))
    return [p,barrels,frost]


def garrucha():
    p,h=Part('privateer'),Part('hammer')
    relief(p,[(-.10,.139),(-.076,.153),(.208,.138),(.245,.105),(.219,.079),(.035,.06),
              (.002,.041),(-.006,-.007),(.008,-.055),(-.014,-.101),(-.062,-.11),
              (-.091,-.088),(-.061,-.054),(-.062,.001),(-.082,.063)],.068,WOOD,bevel=.08)
    relief(p,[(-.083,-.064),(-.040,-.086),(.005,-.058),(.008,-.084),(-.020,-.117),
              (-.064,-.118),(-.093,-.098)],.073,BRASS)
    barrel(p,0,.148,[(-.082,.028),(-.067,.035),(.058,.033),(.075,.027),(.194,.027),
                     (.257,.036),(.308,.054),(.338,.057),(.348,.051),(.348,.038),(.31,.032)],
           [BRASS,IRON,BRONZE,IRON,IRON,BRONZE,BRASS,GOLD,BRASS,DARK,INK],10)
    for y in [-.045,.031,.17]:
        bar(p,(0,y,.148),(0,y+.012,.148),.035 if y<.1 else .030,BRASS,10)
    tube(p,[(0,-.03,.023),(0,.006,-.015),(0,.046,-.01),(0,.068,.026),(0,.071,.066)],
         [.008,.009,.009,.008,.010],BRASS,6)
    relief(p,[(.038,.064),(.036,.041),(.02,.015),(.044,.027),(.055,.056)],.013,RIM)
    for s in [-1,1]:
        relief(p,[(-.08,.107),(-.051,.123),(.076,.106),(.09,.092),(.018,.077),(-.057,.080)],
               .011,BRONZE,s*.035)
        def stamp(poly,c,layer):
            p.patch([(s*(.0346+layer*.00065),-.040+u*.035,-.017+v*.034) for u,v in poly][::s],c)
        skull(stamp,GOLD,'#593b00',False)
    relief(h,[(-.061,.114),(-.08,.134),(-.092,.177),(-.113,.19),(-.107,.203),
              (-.087,.204),(-.083,.191),(-.071,.180),(-.050,.192),(-.040,.183),
              (-.055,.161),(-.067,.162),(-.052,.134),(-.035,.119)],.027,IRON,.029)
    bar(h,(.036,-.060,.12),(.05,-.060,.12),.016,GOLD)
    H.marker('muzzle',(0,.348,.148))
    return [p,h]


def canhao_mao():
    p, ember=Part('deck_cannon'),Part('fuse_ember','glow')
    sections=[(-.40,.055),(-.37,.101),(-.31,.142),(-.24,.152),(-.10,.157),
              (.05,.145),(.38,.118),(.49,.119),(.55,.138),(.61,.155),(.66,.154),
              (.68,.143),(.68,.107),(.62,.100),(.50,.086)]
    barrel(p,0,.205,sections,[BRONZE,IRON,IRON,DARK,IRON,IRON,IRON,DARK,RIM,IRON,BRONZE,
                              BRASS,DARK,'#141d22',INK],12)
    for y,r,w in [(-.252,.16,.046),(-.112,.164,.038),(.072,.15,.035),(.46,.127,.031)]:
        barrel(p,0,.205,[(y-.009,r-.009),(y,r),(y+w,r),(y+w+.009,r-.009)],
               [BRONZE,BRASS,BRONZE,BRONZE],12)
    relief(p,[(-.116,.098),(.071,.087),(.052,.024),(.003,.018),(-.043,-.114),
              (-.119,-.098),(-.080,.041)],.115,WOOD)
    relief(p,[(.206,.095),(.426,.095),(.419,.050),(.386,.023),(.264,.005),(.226,.028)],.141,WALNUT)
    for s in [-1,1]:
        bar(p,(s*.127,-.028,.203),(s*.155,-.028,.203),.062,BRONZE,10)
        bar(p,(s*.155,-.028,.203),(s*.164,-.028,.203),.043,BRASS,10)
        bar(p,(s*.164,-.028,.203),(s*.166,-.028,.203),.027,IRON,8)
    bar(p,(0,-.276,.31),(0,-.292,.364),.028,BRONZE)
    tube(p,[(0,-.29,.355),(.006,-.305,.398),(.012,-.344,.426),(.019,-.39,.418),
            (.016,-.425,.398)],[.016,.015,.014,.013,.012],ROPE,7)
    gem(ember,(.016,-.429,.399),(.022,.020,.024),'#f07b50',7)
    for dx,dy,dz in [(.006,-.032,.018),(-.011,-.005,.040),(.018,.024,.028)]:
        tube(ember,[(.016+dx,-.429+dy,.399+dz),(.016+1.45*dx,-.429+1.55*dy,.399+dz*1.55)],
             [.006,.002],BRASS,5)
    H.marker('muzzle',(0,.68,.205))
    H.marker('left_hand',(0,.32,.048))
    return [p,ember]


CATALOG=[
    (tridente,'Tridente de Coral'),(espada_peixe,'Peixe-Espada Congelado'),
    (arpao,'Arpão'),(escopeta_glacial,'Escopeta Glacial'),
    (garrucha,'Garrucha Pirata'),(canhao_mao,'Canhão de Mão'),
]

if __name__=='__main__':
    from previews import weapons_sheet
    H.clear_scene()
    entries=[]
    for make,title in CATALOG:
        parts=make()
        meshes,data=export('weapon_'+make.__name__,parts)
        count=sum(len(p['t'])//3 for p in data['parts'])
        assert 300<=count<=1500,(make.__name__,count)
        for obj in list(H.bpy.context.scene.objects):
            if obj.type=='EMPTY' and obj.name.startswith('M_'):
                H.bpy.data.objects.remove(obj,do_unlink=True)
        entries.append((title,meshes,data))
    weapons_sheet(entries)
