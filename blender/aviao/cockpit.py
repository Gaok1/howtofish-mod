"""O painel, ferragens e comandos são comuns aos três protótipos."""
from kit import *

def cockpit(m,f,accent,lamp=True):
    # y=0 é a estação do piloto. z local medido a partir do assoalho.
    p=m.part('cockpit')
    glass=m.part('vidro','glass')
    glow=m.part('luz_painel','glow')
    def joint(name,x,y,z,axis=X,roll=False):
        return m.joint(name,(x,y,z+f),axis,roll)
    H.marker('piloto',(0,0,f))
    H.marker('olho_piloto',(0,0,f+1.65))
    H.marker('passageiro',(0,-1.13,f))
    for i in range(-3,4):
        p.add(block((i*.18,-.2,-.037),(.177,3.25,.074),[MID,DARK,WOOD][i%3]))
    p.add(block((0,-1.65,.24),(.95,.25,.48),MID,.028))
    p.add(oval((0,-1.66,.48),(.57,.2,.09),DOWN))
    p.add(block((0,-.58,.51),(1.36,.12,1.02),DARK))
    p.add(rod((-.67,-.58,1.02),(.67,-.58,1.02),.077,FUR))
    p.add(sweep([(-.23,-.64,.97),(-.18,-.78,1.07),(.18,-.78,1.07),(.23,-.64,.97)],[.028]*4,6,BR))
    for s,lr in sides:
        p.add(block((s*.658,-.2,.56),(.066,3.25,1.12),DARK))
        p.add(rod((s*.64,-1.82,1.09),(s*.64,1.45,1.09),.078,DOWN,n=8))
        for j in range(10):
            p.add(oval((s*.63,-1.59+j*.314,1.11),(.097,.216,.07+(j%3)*.011),SNOW if j%3 else FUR))
        for y in (-.62,1.08):
            p.add(wrap(y,y+.096,.1,3,segs=6).mv(s*.64,0,1.1))
        # botinas presas por uma correia de couro
        x=s*.226
        g=joint('pedal_'+lr,x,.39,.065)
        g.add(block((x,.435,.145),(.19,.065,.208),WOOD,.012,(-28,0,0)))
        g.add(sweep([(x-.084,.436,.15),(x-.068,.327,.165),(x+.068,.327,.165),(x+.084,.436,.15)],[.022]*4,4,TAR))
        p.add(rod((x-.13,.39,.065),(x+.13,.39,.065),.031,IRON))
        # quadrantes das alavancas
        x=s*.482
        p.add(block((s*.555,.68,.825),(.16,.57,.26),MID,.018))
        p.add(rod((x,.69,.95),(s*.55,.69,.95),.123,IRON,n=10))
        for k in range(6):
            a=radians(12*k-30)
            p.add(rod((x,.69+.108*sin(a),.95+.108*cos(a)),(x,.69+.134*sin(a),.95+.134*cos(a)),.009,GOLD))
        g=joint('acelerador' if s<0 else 'alavanca_flap',x,.69,.95)
        g.add(rod((x,.69,.95),(x,.576,1.297),.019,BR))
        g.add(rod((x,.576,1.297),(s*.397,.576,1.297),.018,IRON))
        g.add(oval((s*.414,.576,1.297),(.074,.048,.052),BONE if s<0 else accent))
    # manche de osso recurvado
    g=joint('manche',0,.64,.05,X,True)
    p.add(block((0,.64,.04),(.22,.23,.08),IRON,.022))
    g.add(sweep([(0,.64,.05),(0,.7,.36),(0,.792,.76),(0,.849,1.003)],[.057,.038,.032,.046],7,[TAN,BONE,IRON]))
    g.add(wrap(-.118,.118,.042,7,(DARK,HIDE)).rot('Z',90).mv(0,.846,.997))
    for s,_ in sides:
        g.add(oval((s*.12,.846,.997),(.034,.053,.054),BR))
    g.add(oval((0,.833,1.023),(.036,.032,.025),RED))
    # ferragens do porão e do apoio dos pés
    for x in (-.55,.55):
        p.add(block((x,.82,.455),(.08,.87,.088),HIDE))
        p.add(rod((x,.804,.458),(x,.804,.826),.033,BR))
    for x in (-.37,.37):
        for y in (.094,.68,1.09):
            p.add(rod((x,y,0),(x,y,.007),.019,STEEL))
    # tampa de caixote e guarnição
    p.add(block((0,1.32,.635),(1.31,.13,1.27),TAR,.03))
    for j in range(3):
        p.add(block((0,1.225,.923+j*.151),(1.218,.076,.148),[MID,WOOD,MID][j],.008))
    for s,_ in sides:
        p.add(block((s*.556,1.18,1.071),(.047,.04,.411),accent))
        for z in (.91,1.23):
            p.add(rod((s*.556,1.141,z),(s*.556,1.168,z),.017,BR))
    p.add(rod((-.604,1.218,1.302),(.604,1.218,1.302),.033,DARK,n=8))
    # mostradores. A graduação de zero fica em baixo à esquerda.
    for s,kind in [(-1,'vel'),(1,'alt')]:
        x,z=s*.286,1.098
        p.add(lathe([(1.13,.148,BR),(1.143,.164,GOLD),(1.16,.167,IRON),(1.199,.164)],12,cx=x,cz=z))
        p.add(rod((x,1.125,z),(x,1.132,z),.138,INK,n=12))
        glass.add(rod((x,1.085,z),(x,1.09,z),.14,SKY,n=12))
        for k in range(25 if s<0 else 24):
            a=radians(-150+12.5*k if s<0 else k*15)
            c=('#52dc89' if k<15 else '#ffca41' if k<20 else '#ff5040') if s<0 else FUR
            p.add(block((x+.113*sin(a),1.12,z+.113*cos(a)),(.019 if s<0 else .009,.006,.033 if k%3==0 else .018),c,rot=(0,math.degrees(a),0)))
        needle=joint('ponteiro_'+kind,x,1.107,z,(0,-1,0))
        a=radians(-150 if s<0 else 0)
        needle.add(rod((x,1.107,z),(x+.107*sin(a),1.107,z+.107*cos(a)),.013,SNOW if s<0 else '#ff6749',.004,4))
        needle.add(rod((x,1.098,z),(x,1.115,z),.022,BR,n=8))
        # marca no centro, índice do instrumento e parafusos de latão
        for dx in (-.047,.047):
            p.add(rod((x+dx,1.116,z-.06),(x+dx,1.128,z-.06),.006,BR))
        strokes=[(-.44,.5),(0,-.5),(.44,.5)] if s<0 else [(-.44,-.5),(0,.5),(.44,-.5)]
        if s>0:strokes.extend([(.27,-.15),(-.27,-.15)])
        p.add(sweep([(x+a*.033,1.116,z-.058+h*.033) for a,h in strokes],[.004]*len(strokes),4,BONE))
    # bússola d'água e peixe vermelho
    p.add(rod((0,1.058,1.122),(0,1.058,1.164),.117,BR,n=10))
    glass.add(rod((0,1.058,1.161),(0,1.058,1.224),.107,SKY,n=10))
    p.add(rod((0,1.058,1.161),(0,1.058,1.167),.105,TEAL,n=10))
    g=joint('bussola',0,1.058,1.194,Z)
    g.add(lathe([(-.088,.029,GOLD),(-.046,.01,RED),(.019,.033,RED),(.074,0)],6,sz=.62).rot('Z',-52).mv(0,1.058,1.194))
    g.add(oval((.034,1.074,1.206),(.008,)*3,INK))
    for i in range(8):
        a=tau*i/8
        p.add(oval((.107*sin(a),1.058+.107*cos(a),1.221),(.009,)*3,GOLD if i else RED))
    glass.add(sweep([(x,1.112,.999+.94*x*x) for x in (-.13,-.06,0,.06,.13)],[.031]*5,6,SKY))
    for s,_ in sides:
        p.add(rod((s*.115,1.112,1.014),(s*.135,1.112,1.014),.035,BR))
        p.add(rod((s*.126,1.112,1.014),(s*.126,1.2,1.014),.018,IRON))
    joint('bolinha',0,1.112,.999,None).add(ball(.025,GOLD).mv(0,1.112,.999))
    # para-brisa tripartido com borda congelada
    edge=[(-.62,1.01),(-.39,1.298),(.39,1.298),(.62,1.01)]
    for (x,y),(u,v) in zip(edge,edge[1:]):
        glass.add(loft([[(a,b+h,z) for h,z in [(-.008,1.225),(.008,1.225),(-.045,1.548),(-.061,1.548)]] for a,b in [(x,y),(u,v)]],SKY))
        p.add(rod((x,y-.054,1.55),(u,v-.054,1.55),.018,BONE))
    for x,y in edge:
        p.add(rod((x,y,1.19),(x,y-.053,1.565),.019,BR))
        for i in range(3):
            glow.add(chip((x+i*.018-.018,y-.07,1.53),(x+i*.022-.022,y-.07,1.47+.022*(i%2)),.014))
    # suporte prolongado sobre o painel, sem bater no vidro
    for s,_ in sides:
        x=s*.45
        p.add(rod((x,1.166,1.55),(x,.977,1.55),.014,IRON))
        for i in range(4):
            glow.add(chip((s*(.486+.028*i),1.139,1.245),(s*(.455+.04*i),1.112,1.28+.062*(i%3)),.025))
        g=joint('sino' if s<0 else 'amuleto',x,.992,1.548,X,s>0)
        g.add(rod((x,.992,1.55),(x,.992,1.46),.006,TAR))
        if s<0:
            g.add(lathe([(1.385,.065,GOLD),(1.398,.065,BR),(1.423,.041,BR),(1.461,.03,GOLD),(1.471,.013)],8).rot('X',90).mv(x,.992,0))
            g.add(ball(.019,IRON).mv(x,.992,1.379))
        else:
            g.add(oval((x,.992,1.419),(.055,.04,.075),INK))
            g.add(oval((x,.961,1.413),(.041,.016,.052),FUR))
            for dx in (-.017,.017):
                g.add(ball(.008,INK).mv(x+dx,.948,1.437))
                g.add(oval((x+dx,.976,1.354),(.023,.029,.012),BR))
            g.add(rod((x,.955,1.423),(x,.922,1.417),.013,BR,0,4))
            g.add(rod((x,.99,1.4),(x,.99,1.41),.056,RED,n=8))
    p.add(barred(.314,.089).rot('Y',-24).mv(-.5,1.13,1.18))
    if lamp:
        p.add(rod((0,1.227,1.279),(0,1.227,1.334),.058,IRON))
        glow.add(chip((0,1.224,1.324),(.014,1.22,1.417),.039))
        for z in (1.33,1.398):
            p.add(rod((0,1.225,z),(0,1.225,z+.012),.052,BR))
    # mapa de navegação, preso por uma faca à direita
    p.add(block((.531,1.122,.694),(.231,.254,.062),WOOD,rot=(20,0,0)))
    p.add(block((.506,1.119,.744),(.241,.179,.014),BONE,rot=(20,0,-8)))
    for i in range(3):
        p.add(oval((.433+.069*i,1.098+i*.021,.755),(.042,.052,.013),TEAL))
    p.add(block((.531,1.092,.824),(.018,.038,.193),STEEL,rot=(0,18,0)))
    p.add(rod((.554,1.092,.894),(.6,1.092,1.026),.018,DARK))
    for g in m.parts.values():
        g.mv(z=f)
