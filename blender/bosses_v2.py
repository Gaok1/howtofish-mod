"""Chefes e minichefes v2 (Arquipelago Perdido) - modelos detalhados com pesos de osso explicitos.

Uso:
  blender --background --factory-startup --python bosses_v2.py -- [ids...] [--no-export] [--sheet saida.png]
          [--previews]  (gera build/previews/bosses_v2.png, minis_v2.png e deform_v2.png)
ids: jamanta megalodon coruja barracuda narval orca fantasma (padrao: todos)
"""
import bpy, bmesh, json, math, os, random, sys
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import htflib as H
import v2lib as L
from v2lib import V, PI, lerp, clamp, smooth, pl, hsh, Model, Body

D = math.radians
MODELS = os.path.join(L.ROOT, "assets", "models")
PREV = os.path.join(L.ROOT, "build", "previews")

# id -> (arquivo, fator de comprimento no export (None = chefe), escala final proposta (ExtraScale), orcamento)
INFO = {
    "jamanta":   ("boss_jamanta",   None, 4.6, 9000),
    "megalodon": ("fish_megalodon", 1.0,  9.5, 16000),
    "coruja":    ("boss_coruja",    None, 1.15, 9000),
    "barracuda": ("fish_barracuda", 1.25, 1.0, 5000),
    "narval":    ("fish_narval",    1.05, 1.0, 5000),
    "orca":      ("fish_orca",      1.10, 1.0, 5000),
    "fantasma":  ("fish_fantasma",  1.05, 1.0, 5000),
}

def add_all(M, items, **kw):
    for geo, col in items:
        M.add(geo, col, **kw)

def algae(M, root, length, seed, cols=("#3f7a3a", "#2f5f33", "#5d8f3f"), sway=(0.25, 0.0), width=0.014, anchor=None, n=5):
    """Alga pendurada: fita achatada que desce e vai para tras (+X)."""
    rnd = random.Random(seed)
    root = V(root)
    pts, rad = [], []
    for i in range(n + 1):
        f = i / n
        pts.append(root + V((sway[0] * length * f * f + 0.012 * math.sin(f * 7 + seed), sway[1] * length * f + 0.012 * math.sin(f * 9 + seed * 2), -length * f)))
        rad.append(width * (0.6 + 0.6 * math.sin(PI * min(1, f * 1.15)) ) * (1 - 0.75 * f * f))
    M.add(L.tube(pts, rad, n=4, up=V((1, 0, 0)), squash=(1.0, 0.22)), rnd.choice(cols), anchor=anchor if anchor is not None else root)

def add_fin(M, rows, origin, A, Bv, thick, color, **kw):
    mk = {k: kw.pop(k) for k in ("anchor", "mat", "m") if k in kw}
    M.add(L.fin(rows, origin, A, Bv, thick, **kw), color, recalc=False, **mk)

def teeth_row(M, pts, direction, length, tw, tt=None, color="#f2efe2", lean=None, m=None, skip=None, alt=0.0):
    """Dentes em pts (lista de pontos da borda). direction: vetor (ou fn(i,p)) para onde apontam."""
    n = len(pts)
    for i, p in enumerate(pts):
        if skip and skip(i):
            continue
        a, b = pts[max(0, i - 1)], pts[min(n - 1, i + 1)]
        wdir = (b - a).normalized() if (b - a).length > 1e-9 else V((1, 0, 0))
        d = direction(i, p) if callable(direction) else V(direction)
        ln = length(i) if callable(length) else length
        ln *= 1.0 - alt * (i % 2)
        geo = L.tooth(p - d.normalized() * ln * 0.12, p + d.normalized() * ln, wdir, tw(i) if callable(tw) else tw, tt or (tw(i) if callable(tw) else tw) * 0.45)
        M.add(geo, color, m=m)

# ====================================================================== MEGALODON (base Blue Shark)
def megalodon():
    # A mandíbula fóssil mede 6,28 x 4,12 m. X aponta para a cauda.
    # A mandíbula é uma peça separada para o movimento em MegalodonBody.cs.
    weights = L.w_fish([(-.07, 0), (.12, .19), (.31, .57), (.60, .88), (.91, 1)])
    M = Model("megalodon", "BlueShark", weights, ["Bone", "Bone.001"])
    M.tris["bone"] = []
    M.tris["pupil"] = []
    M.tris["ribs"] = []
    M.tris["specter"] = []
    M.tris["jaw"] = []
    B = Body([
        (-1.149, .064, .002, .002, .006), (-1.12, .069, .037, .032, .112),
        (-1.058, .039, .089, .018, .179), (-.99, .028, .152, .081, .225),
        (-.89, .009, .198, .125, .271), (-.75, -.012, .245, .161, .308),
        (-.63, -.016, .278, .188, .326), (-.54, 0, .28, .223, .33),
        (-.36, .016, .277, .262, .327), (-.16, .025, .25, .261, .30),
        (.10, .033, .211, .224, .25), (.35, .036, .162, .164, .175),
        (.6, .035, .108, .11, .10), (.84, .04, .064, .073, .06),
        (1.02, .05, .059, .056, .047), (1.14, .075, .066, .047, .022)
    ], e=.94)
    ink, deep, slate, teal, mist = "#080d19", "#101626", "#172b3b", "#225363", "#62848c"
    ivory, spirit = "#ebdec1", "#a2bea0"
    def hide(p, n):
        z, ht, hb, _, _ = B.par(p.x)
        level = (p.z-z) / (ht if p.z > z else hb)
        line = -.29 + .075*math.sin(17*p.x) + .04*math.cos(36*p.x)
        if level < line-.18: return "#8fafa9" if level < -.72 else mist
        if level < line: return teal
        if level < .20: return slate
        return deep if level < .77 else ink

    # Duas metades assimétricas, com focinho saliente, palato côncavo e queixo recuado.
    def lip(x, s=1):
        z, _, _, w, _ = B.par(x)
        return V((x, w*s, z))
    hinge = (-.54, 0, 0)
    rest = L.rot_y(-11, hinge)
    def half(x, jaw):
        angles = [PI*(i/16-.5) for i in range(17)]
        arc = [B.pt(x, PI-a if jaw else a) for a in angles]
        z, ht, hb, w, _ = B.par(x)
        if jaw: arc = [V((p.x,p.y*.918,p.z)) for p in arc]
        roof = [arc[-1].lerp(arc[0], i/10) + V((0,0,(-.22*hb if jaw else .32*ht)*math.sin(PI*i/10))) for i in range(1,10)]
        return arc+roof
    def palate(p, n):
        z, ht, hb, w, _ = B.par(p.x)
        if n.z < -.35 and p.z >= z-.001: return "#091022" if p.x > -.85 else "#213448"
        if p.z-z < .028 and abs(p.y) > .86*w: return slate
        return hide(p,n)
    def chin(p,n):
        q = rest.inverted() @ p
        if (rest.inverted().to_3x3() @ n).z > .35: return "#182338" if q.x < -.85 else ink
        return "#988e80" if q.z > B.par(q.x)[0]-.045 else "#d4cfba"
    xs = [-1.058,-1.026,-.99,-.94,-.89,-.83,-.75,-.68,-.63,-.59,-.54]
    M.add(L.loft([half(x,False) for x in xs]), palate,mat="specter")
    # O interior da boca fica em sombra, sem a luz nem a transparência do dorso.
    roof, skin = [], []
    for tri in M.tris["specter"]:
        (roof if tri[3] in ("#091022","#213448") else skin).append(tri)
    M.tris["default"].extend(roof)
    M.tris["specter"]=skin
    # Focinho em cunha com uma aresta transversal curva em vez de tampa frontal.
    # As faixas dorsal e ventral compartilham os mesmos vértices na crista.
    def nose(t, phase):
        rear=B.pt(-1.058,phase)
        f=abs(rear.y)/.179
        tip=V((-1.157+.086*f**2.4,rear.y*.91,.066+.009*f-.035*f*f))
        a=t*PI*.5
        return V((lerp(rear.x,tip.x,math.sin(a)),lerp(rear.y,tip.y,1-math.cos(a)),
                  lerp(rear.z,tip.z,1-math.cos(a))))
    rows=[[nose(t,j*PI/16) for j in range(32)] for t in (0,.28,.56,.78,1)]
    M.add(L.loft(rows,True,False),lambda p,n: ink if n.z>.38 else deep if n.z>-.27 else slate,mat="specter")
    for s in (-1,1):
        nostril=[nose(t,s*D(phi))+V((-.001,0,-.001)) for t,phi in [(.69,136),(.65,128),(.55,121),(.37,114)]]
        M.add(L.tube(nostril,[.001,.006,.007,.001],n=5),"#030511")
    jaws = [half(x,True) for x in xs[1:]]
    jaws.insert(0,[V((-1.055, p.y*.71,p.z*.62+.012)) for p in jaws[0]])
    M.add(L.loft(jaws),chin,mat="jaw",m=rest)
    # A garganta recua no crânio. A dobradiça não deixa fendas quando abre.
    rings = [B.ring(x, L.even_phis(32)) for x in [-.54,-.49,-.44,-.39,-.34,-.29,-.24,-.18,-.11,-.04,.04,.12,.21,.31,.41,.51,.60,.69,.77,.84,.92,1.02,1.09,1.14]]
    M.add(L.loft(rings),lambda p,n: "#070c19" if p.x < -.539 else hide(p,n),mat="specter")
    # A tampa atrás da espiral também tem que bloquear a luz.
    neck = M.tris["specter"]
    M.tris["default"].extend(t for t in neck if t[3]=="#070c19")
    M.tris["specter"]=[t for t in neck if t[3]!="#070c19"]
    # O fundo da garganta é uma espiral de dentes voltados para dentro.
    for i in range(3):
        r = .167-.036*i
        def throat(t,dist):
            return V((-.605+.022*i,dist*math.cos(t),-.055+.69*dist*math.sin(t)))
        arc = [throat(2*PI*j/24,r) for j in range(25)]
        M.add(L.tube(arc,.012,n=5,up=V((1,0,0))),deep)
        M.add(L.tube([p-V((.010,0,0)) for p in arc],.004,n=4,up=V((1,0,0))),
              spirit if i else teal)
        for j in range(13-2*i):
            t=2*PI*j/(13-2*i)+.31*i
            base=throat(t,r)
            tip=throat(t+.14,r-.04)+V((.008,0,0))
            M.add(L.tooth(base,tip,V((0,-math.sin(t),math.cos(t))),.027,.012),"#598a90")
    M.add(L.ico((-.551,0,-.064),.083,(.13,1.08,.79),sub=2),"#050511")
    # A fileira da frente desenha o arco da ilha. As lâminas internas são menores.
    for jaw in (False,True):
        mat = "jaw" if jaw else "default"
        m = rest if jaw else None
        edge = []
        for s in (-1,1):
            side = [lip(x,s) for x in [-.99,-.944,-.89,-.83,-.759,-.69,-.63,-.579]]
            if jaw:
                side = [V((p.x,p.y*.918,p.z)) for p in side]
            front = []
            for j in range(5):
                u = (j+.5)/5
                front.append(V(((-1.05 if jaw else -1.084)+.055*u*u,s*.202*u,
                               (.028 if jaw else .044)-(.003 if jaw else .018)*u*u)))
            path = front + side
            edge = list(reversed(path)) + edge if s < 0 else edge + path
        M.add(L.tube(edge,.015,n=7), "#645249" if jaw else "#897465",mat=mat,m=m)
        for i,p in enumerate(edge):
            span = edge[min(len(edge)-1,i+1)]-edge[max(0,i-1)]
            inward = V((span.y,-span.x,0)).normalized()
            hook = i in ((6,10,15,19) if jaw else (4,8,17,21))
            length = (.093 if jaw else .123)*(.72+.34*hsh(i,2,jaw))*clamp((-p.x-.54)*2.42,.19,1)
            if hook: length *= 1.37
            for row in (0,1):
                if row==0 and i==(3 if jaw else 23): continue
                d = length*(.61 if row else 1)
                base = p + inward*((.024 if jaw else -.004)+.038*row)
                tip = base + V((d*(.27 if hook else .16),0,d*(1 if jaw else -1))) + inward*d*(.13 if jaw else .026)
                tw = min(.076,span.length*.51)*(.8 if row else 1)
                if not row:
                    # Presas recurvadas, com raiz escurecida e aresta de esmalte.
                    axis=span.normalized()
                    sections=[]
                    for u,r in [(0,1),(.39,.68),(.76,.31),(1,.012)]:
                        q=base.lerp(tip,u)-V((d*.11*math.sin(PI*u),0,0))
                        sections.append([q+axis*tw*r*.54,q+inward*r*.013,q-axis*tw*r*.54,q-inward*r*.013])
                    M.add(L.loft(sections), "#fff6da" if hook else ivory,mat=mat,m=m)
                else:
                    M.add(L.tooth(base,tip,span,tw,.016),"#799899",mat=mat,m=m)
    # Olhos fundos, crista supraorbital, cicatrizes e fendas branquiais.
    def stripe(s, coords, width, col, lift=.005):
        pts = [(x,D(a)*s) for x,a in coords]
        M.add(L.ribbon_on(B,pts,width,lift),col,
              recalc=False,orient=B.nrm(*pts[len(pts)//2]))
    # Os arcos da órbita nascem na maxila. Partes do osso se perderam de um lado.
    def bone(p, n):
        stain=hsh(p.x,p.y,p.z)
        if stain<.085: return "#8d7155"
        return "#e4ce99" if stain>.63 else "#cbb486" if stain>.26 else "#baa076"

    def ridge(s, coords, radii, color=bone, mat="default", squash=(1,.7)):
        path = [B.pt(x,D(angle)*s,lift) for x,angle,lift in coords]
        if color != bone:
            M.add(L.tube(path,radii,n=6,squash=squash),color,mat=mat)
            return
        if mat=="default": mat="bone"
        rings=[]
        frames=L.frames(path)
        for i,(p,radius) in enumerate(zip(path,radii)):
            _,u,w=frames[i]
            ring=[]
            for j in range(8):
                a=PI*.25*j
                factor=1+.118*(2*hsh(p.x,s,j)-1)
                if i>0 and i<len(path)-1 and hsh(i,p.x,j)<.095: factor*=.62
                ring.append(p+(math.cos(a)*squash[0]*u+math.sin(a)*squash[1]*w)*radius*factor)
            if i:
                # Entalhe de erosão no osso, afundado entre dois cortes.
                prev=rings[-1]
                if (p-path[i-1]).length>.067 and i%2==0:
                    groove=[q.lerp(z,.49+.16*hsh(i,s,j)) for j,(q,z) in enumerate(zip(prev,ring))]
                    middle=sum(groove,V((0,0,0)))/8
                    rings.extend([[q.lerp(z,.15) for q,z in zip(groove,prev)],
                                  [q.lerp(middle,.11+.28*hsh(s,i,j)) for j,q in enumerate(groove)],
                                  [q.lerp(z,.11) for q,z in zip(groove,ring)]])
            rings.append(ring)
        M.add(L.loft(rings),bone,mat=mat)

    for s in (-1,1):
        # Uma fenda preta sob a testa partida, com três pontos de luz em profundidade.
        brow = [(-1.09,68,.003),(-1.02,75,.039),(-.945,67,.045),(-.862,53,.032),
                (-.77,42,.028),(-.655,37,.018),(-.525,37,.003)]
        ridge(s,brow,[.009,.031,.049,.067,.063,.035,.007])
        ridge(s,[(-1.12,52,.005),(-1.045,37,.012),(-.973,28,.018),(-.91,26,.01),(-.789,24,.001)],
              [.002,.022,.029,.023,.003])
        ridge(s,[(-1.045,84,.002),(-.98,79,.022),(-.88,72,.025),(-.797,65,.018),(-.721,54,.004)],
              [.009,.025,.059,.047,.003],"#030512",squash=(1,.85))
        # Orla inferior da órbita segue para trás e se divide junto do ouvido.
        ridge(s,[(-1.042,91,.002),(-.968,90,.006),(-.88,86,.013),(-.784,76,.02),
                 (-.705,55,.014),(-.59,45,.008),(-.494,36,.002)],
              [.006,.014,.022,.036,.047,.033,.002])
        ridge(s,[(-.786,76,.011),(-.714,77,.016),(-.633,72,.012),(-.568,60,.004)],
              [.023,.034,.026,.002])
        # A sombra das pálpebras continua em volta da íris quando vista de frente.
        for ix,(x,ang,r,lift) in enumerate([(-.962,77,.036,.044),(-.841,68,.017,.068),(-.78,57,.012,.051)]):
            center=B.pt(x,D(ang)*s,lift)
            normal=V((-.785,s*.62,.02)).normalized() if ix==0 else B.nrm(x,D(ang)*s)
            across=V((abs(normal.y),-normal.x*s,0)).normalized()
            up=across.cross(normal)*s
            def orb(u,v,w):
                return center+r*(u*across+(.84*v+.16*u)*up+w*normal)
            def oval(a,b,z,slant=0,count=16):
                return [orb(a*math.cos(t),b*math.sin(t)+slant*math.cos(t),z)
                        for t in (PI*2*j/count for j in range(count))]
            M.add(L.loft([oval(1.1,.81,-1.05,.35),oval(1.98,1.1,-.54,.56),
                          oval(1.67,.91,.015,.42),oval(1,.8,.12,.13)]),"#050410")
            # Borda escarlate e fibras radiais da íris. O centro preto contrai na Fúria.
            M.add(L.loft([oval(1.39,.68,.09,.36),oval(1.09,.602,.22,.28),
                          oval(.91,.47,.28,.19)]),"#68080a",mat="default")
            M.add(L.loft([oval(.78,.68,.25,.09),oval(.69,.625,.32,.06),oval(.41,.53,.38,.02)]),
                  lambda p,n:"#ff5326" if (p-center).dot(normal)<r*.32 else
                  ("#ffb328" if hsh(p.x,p.y,p.z)>.32 else "#ff7c00"),mat="glow")
            M.add(L.loft([oval(.277,.53,.39,0,8),oval(.245,.578,.428,0,8)]),"#070311",mat="pupil" if ix==0 else "default")
            if ix==0:
                M.add(L.ico(orb(-.43,.26,.396),.0038),"#ffe4a1",mat="glow")
        # Suturas a céu aberto no crânio, entre o focinho e a grande crista.
        side = .016 if s>0 else -.01
        ridge(s,[(-.827,18,.003),(-.717,20,.009),(-.631,18,.021),(-.55,18,.047),
                 (-.412+side,18,.091),(-.28+side,18,.144)],
              [.003,.036,.054,.057,.037,.001])
        # Três arcos branquiais rasgados. A base das costelas é embutida no flanco.
        for g in range(5):
            gx=-.503+g*.052
            cuts=[(gx-.054,39+g*4),(gx,62),(gx+.019,85),(gx+.008,108),(gx-.024,135-g*4)]
            stripe(s,cuts,.029,"#122428",.008)
            if g in (0,2,4):
                length = (.154-.014*g) * (.67 if s==-1 and g==2 else 1)
                ridge(s,[(gx-.017,124,0),(gx+.044,102,.012),(gx+.052,83,.019),
                         (gx+.034,62,.029),(gx+.055,48,.068),(gx+.185,42,length)],
                      [.003,.021,.029,.032,.024,.001],mat="ribs")
        # Costelas por baixo da membrana. As últimas se perdem na névoa da cauda.
        for i in range(8):
            x=-.185+i*.101
            root=B.pt(x,0)
            root.z=B.par(x)[0]+.42*B.par(x)[1]
            path=[root]
            for dx,a in [(.018,37),(.055,61),(.069,85),(.053,108),(.019,135-i*2)]:
                q=B.pt(x+dx,D(a)*s)
                mid=V((q.x,0,B.par(q.x)[0]))
                path.append(mid.lerp(q,.86-.013*i))
            r=.024-i*.00165
            if i==4 and s<0: path=path[:-2]
            M.add(L.tube(path,[r*f for f in (1,.84,.79,.59,.4,.045)][:len(path)],n=5),bone,mat="bone")
    # Vértebras articuladas pelos mesmos pesos que movem a pele.
    for i in range(14):
        x=-.185+i*.094
        z,h,_,w,_=B.par(x)
        r=min(.052,w*.48)
        M.add(L.tube([(x+d,0,z+.42*h) for d in (-.045,0,.045)],[r,.7*r,r],n=6),bone,mat="bone")

    def blade(rows, origin, axis, thick, col=deep, **kw):
        add_fin(M,rows,origin,(1,0,0),axis,thick,col,mat="specter",**kw)
    # Dorsal em foice e cauda heterocerca, com entalhes na borda de fuga.
    dorsal=[(0,-.267,.231),(.075,-.218,.155),(.148,-.168,.106),(.193,-.12,.139),
            (.215,-.10,.041),(.265,-.056,.066),(.29,-.029,.122),(.31,-.011,.064),
            (.388,.08,.118),(.478,.20,.22),(.505,.252,.257)]
    blade(dorsal,(0,0,.205),(0,0,1),.085,lambda p,n: ink if p.z>.44 else deep)
    # Espinho da própria dorsal exposto acima da pele, com membrana rasgada atrás.
    M.add(L.tube([(x,0,h+.205) for h,x,_ in dorsal],[.012,.025,.028,.022,.022,.021,.019,.018,.016,.01,.001],n=6),bone,mat="bone")
    for i in range(3):
        x=.115+i*.177
        h=.235-i*.048
        blade([(0,-.045,.138),(.05,.012,.11),(h*.60,.075,.132),(h,.211,.216)],
              (x,0,B.top(x)-.062),(0,0,1),.046,ink)
    for s in (-1,1):
        blade([(0,-.369,-.033),(.096,-.31,-.064),(.23,-.219,-.035),(.31,-.146,.064),
               (.33,-.131,-.024),(.39,-.076,.056),(.414,-.048,.011),(.505,.045,.102),
               (.61,.163,.178)],(0,.215*s,-.085),(0,s,-.22),.058,
              lambda p,n: ink if abs(p.y)>.65 else (slate if n.z>0 else mist),
              warp=lambda p,f:p+V((0,0,-.066*math.sin(PI*f))),anchor=(-.2,0,0))
        blade([(0,.34,.56),(.07,.424,.57),(.153,.575,.599)],(0,.08*s,-.068),(0,s,-.5),.034)
        # Quilha lateral.
        M.add(L.tube([(x,s*y,.04) for x,y in [(.62,.08),(.82,.068),(.99,.061),(1.14,.02)]],
                     [.018,.021,.024,.006],n=6,squash=(1,.38)),slate,mat="specter")
    for s in (1,-1):
        blade([(0,.601,.783),(.055,.662,.754),(.112,.772,.785)],(0,0,.109 if s>0 else -.024),(0,0,s),.026)
    tail=[(0,.926,1.215),(.09,1.029,1.235),(.18,1.115,1.266),(.29,1.204,1.32),
          (.385,1.299,1.394),(.4,1.318,1.37),(.416,1.338,1.426),(.49,1.445,1.49),(.521,1.501,1.51)]
    blade(tail,(0,0,.031),(0,0,1),.072,lambda p,n: ink if p.z>.44 else deep)
    blade([(0,.944,1.21),(.07,1.044,1.226),(.17,1.106,1.25),(.28,1.198,1.303),
           (.361,1.30,1.36),(.41,1.38,1.394)],(0,0,.041),(0,0,-1),.068,deep)
    return M

def eye(M, B, x, phi, r, col="#0b0d10", pupil=None, pupil_mat="glow", pr=0.42, squash=(1.1, 0.8, 1.0), sink=0.25, mat="default", poff=(-0.2, 0, 0.1)):
    p = B.pt(x, phi); n = B.nrm(x, phi)
    M.add(L.ico(p - n * r * sink, r, squash), col, mat=mat)
    if pupil:
        M.add(L.ico(p + n * r * 0.55 + V(poff) * r, r * pr), pupil, mat=pupil_mat)
    return p, n

def scar_on(M, B, x, ph, dx, dph, w=0.014, col="#c7a9a4", k=5, lift=0.005, mat="default"):
    pts = [(x + dx * i / k, D(ph + dph * i / k)) for i in range(k + 1)]
    M.add(L.ribbon_on(B, pts, w, lift), col, recalc=False, orient=B.nrm(x + dx / 2, D(ph + dph / 2)), mat=mat)

def crystal(M, p, d, h, r, col="#9ff4ff", seed=0, mat="glow", anchor=None):
    """Cristal de gelo: prisma hexagonal fino com ponta."""
    p, d = V(p), V(d).normalized()
    up = V((0, 0, 1)) if abs(d.z) < 0.9 else V((1, 0, 0))
    M.add(L.tube([p - d * h * 0.15, p + d * h * 0.62, p + d * h], [r * 0.8, r, 0.0], n=5, up=up, phase=seed * 37), col, mat=mat, anchor=anchor if anchor is not None else p)

def chain(M, pts, size, cols=("#4c525a", "#363b42"), anchor=None, mat="default"):
    """Corrente: elos (caixas alternadas) ao longo de uma lista de pontos."""
    n = len(pts)
    for i, p in enumerate(pts):
        a, b = pts[max(0, i - 1)], pts[min(n - 1, i + 1)]
        t = (b - a).normalized()
        up = V((0, 0, 1)) if abs(t.z) < 0.9 else V((0, 1, 0))
        u = up.cross(t).normalized(); w = t.cross(u).normalized()
        m = Matrix((t, u, w)).transposed()
        sz = (size * 1.5, size * 1.0, size * 0.42) if i % 2 == 0 else (size * 1.5, size * 0.42, size * 1.0)
        M.add(L.box(p, sz, m), cols[i % 2], anchor=anchor if anchor is not None else None, mat=mat)

# ====================================================================== BARRACUDA-REI (base Tuna)
def barracuda():
    M = Model("barracuda", "Tuna", L.W_TUNA, ["Bone", "Bone.001"])
    B = Body([
        (-1.36, -0.020, 0.012, 0.012, 0.012),
        (-1.26, -0.015, 0.050, 0.045, 0.042),
        (-1.05, -0.010, 0.100, 0.092, 0.080),
        (-0.80, 0.000, 0.150, 0.135, 0.115),
        (-0.35, 0.000, 0.195, 0.180, 0.145),
        (0.15, 0.000, 0.190, 0.172, 0.135),
        (0.60, 0.000, 0.130, 0.118, 0.085),
        (0.90, 0.000, 0.065, 0.060, 0.040),
        (1.06, 0.000, 0.055, 0.050, 0.020),
    ], e=0.95)
    BACK, BAR, SIDE, SIDE2, BELLY, GOLD, GOLD2, GOLD3 = "#2f6f80", "#173a48", "#9fb6c6", "#7f9bb0", "#e8eef0", "#f2c230", "#d0901a", "#ffe066"
    def skin(c, n):
        x = clamp(c.x, B.x0, B.x1)
        zc, ht, hb, w, e = B.par(x)
        zr = (c.z - zc) / (ht if c.z > zc else hb)
        if zr < -0.42:
            return BELLY
        if zr > 0.08:
            # faixas em V no dorso
            if x > -0.8 and ((x * 5.2 - zr * 0.35) % 1.0) < 0.36:
                return BAR
            return BACK
        if x > -0.1 and hsh(int(x * 9), int(zr * 5), 1 if c.y > 0 else 2) > 0.86:
            return BAR
        return SIDE if zr < -0.15 else SIDE2
    xs = [-1.36, -1.32, -1.27, -1.21, -1.15, -1.09, -1.03, -0.97, -0.91, -0.86, -0.78, -0.68, -0.57, -0.45, -0.33, -0.21, -0.09,
          0.03, 0.15, 0.27, 0.39, 0.51, 0.62, 0.72, 0.82, 0.91, 0.99, 1.06]
    mouth = dict(x0=-1.36, xh=-0.86, km=5, open=13.0, chin=0.075, jaw_w=0.95, palate=0.3, blend=0.3,
                 phim=lambda x: D(lerp(100, 110, smooth((x + 1.36) / 0.5))), inside="#7d1b22", tongue="#b8454a", throat="#1e070b")
    info = L.fish_hull(M, B, xs, skin, nseg=16, mouth=mouth, keep=1)
    jm = info["jawm"]
    TOOTH = "#f4f1e4"
    for side in (1, -1):
        ux = [-1.31 + i * 0.047 for i in range(9)]
        up = [info["up"](x, side) + V((0, -side * 0.004, 0.003)) for x in ux]
        teeth_row(M, up, lambda i, p: V((-0.12, side * 0.12, -1)), lambda i: (0.075, 0.04, 0.06, 0.035, 0.05, 0.03, 0.04, 0.028, 0.03)[i], 0.022, 0.012, TOOTH)
        lx = [-1.33 + i * 0.047 for i in range(9)]
        lo = [info["lo"](x, side) + V((0, -side * 0.004, -0.003)) for x in lx]
        teeth_row(M, lo, lambda i, p: V((0.05, side * 0.1, 1)), lambda i: (0.05, 0.085, 0.045, 0.06, 0.035, 0.045, 0.03, 0.035, 0.028)[i], 0.022, 0.012, TOOTH, m=jm)
    # duas presas na ponta da mandibula (mordida invertida)
    a, b = info["front_lo"]
    for f in (0.25, 0.75):
        p = a.lerp(b, f) + V((0.01, 0, 0))
        M.add(L.tooth(p - V((0, 0, 0.01)), p + V((-0.02, 0, 0.1)), V((0, 1, 0)), 0.024, 0.014), TOOTH, m=jm)
    # olhos amarelos ferozes
    for side in (1, -1):
        ex, eph = -0.98, D(62) * side
        p, n = eye(M, B, ex, eph, 0.034, "#f5d020", "#0b0d10", "default", pr=0.5, sink=0.3, mat="glow")
        brow = [B.pt(ex - 0.07, eph * 0.86, 0.004), B.pt(ex + 0.0, eph * 0.60, 0.016), B.pt(ex + 0.07, eph * 0.66, 0.006),
                B.pt(ex + 0.06, eph * 0.82, 0.016), B.pt(ex - 0.06, eph * 1.0, 0.018)]
        M.add(L.plate(brow, -n * 0.025), BAR)
        # operculo (linha da guelra)
        pts = [(-0.80 + 0.03 * math.sin(f * PI), D(lerp(48, 125, f)) * side) for f in (0, 0.2, 0.4, 0.6, 0.8, 1.0)]
        M.add(L.ribbon_on(B, pts, 0.018, 0.003), BAR, recalc=False, orient=B.nrm(-0.8, D(88) * side))
        # linha lateral dourada
        pts = [(x, D(88) * side) for x in (-0.72, -0.5, -0.25, 0.0, 0.25, 0.5, 0.72, 0.9)]
        M.add(L.ribbon_on(B, pts, 0.016, 0.004), GOLD2, recalc=False, orient=V((0, side, 0)))
    # ---- coroa de escamas douradas
    cx = -0.70
    band = [(cx - 0.035 + 0.075 * abs(lerp(-72, 72, f)) / 60, D(lerp(-72, 72, f))) for f in [i / 10 for i in range(11)]]
    M.add(L.ribbon_on(B, band, 0.07, 0.016, taper=False), GOLD2, recalc=False, orient=V((0, 0, 1)), anchor=B.pt(cx, 0))
    for i, a in enumerate((-60, -40, -20, 0, 20, 40, 60)):
        xx = cx - 0.035 + 0.075 * abs(a) / 60
        p = B.pt(xx, D(a), 0.008); n = B.nrm(xx, D(a))
        hgt = (0.085, 0.11, 0.135, 0.17, 0.135, 0.11, 0.085)[i]
        d = (n + V((0.35, 0, 0))).normalized()
        side_dir = n.cross(V((1, 0, 0))).normalized()
        M.add(L.tooth(p - d * 0.01, p + d * hgt, side_dir, 0.062, 0.02), GOLD if i % 2 == 0 else GOLD3, anchor=B.pt(cx, 0))
    for a in (-30, 0, 30):
        p = B.pt(cx - 0.02, D(a), 0.02)
        M.add(L.ico(p, 0.016), "#ff3b3b" if a == 0 else "#49e0ff", mat="glow", anchor=B.pt(cx, 0))
    # escamas douradas ao longo do dorso (losangos em relevo) e nos flancos
    rnd = random.Random(3)
    def scale_plate(x, ph, sz, col):
        o = [(-sz, 0), (0, sz * 0.62), (sz * 0.9, 0), (0, -sz * 0.62)]
        M.add(L.patch_on(B, x, D(ph), o, lift=0.012), col, recalc=False, orient=B.nrm(x, D(ph)))
    for i in range(11):
        x = -0.55 + i * 0.125
        if -0.33 < x < 0.12 or 0.42 < x < 0.68:
            for s2 in (1, -1):
                scale_plate(x, s2 * 24, 0.04, GOLD if i % 2 else GOLD3)
        else:
            scale_plate(x, 0, 0.045, GOLD if i % 2 else GOLD3)
    for side in (1, -1):
        for i in range(9):
            scale_plate(-0.6 + i * 0.16 + rnd.uniform(-0.03, 0.03), side * (58 + rnd.uniform(-8, 8)), 0.032, GOLD2 if i % 3 else GOLD)
    # ---- nadadeiras (pontas douradas)
    FIN, FIN2 = "#2b4254", "#3d5a70"
    def fc(tipz):
        return lambda c, n: (GOLD2 if abs(c.z) > tipz else (FIN2 if hsh(int(c.x * 25), int(c.z * 25)) > 0.6 else FIN))
    # primeira dorsal (espinhosa: recortada)
    rows = [(0.00, -0.02, 0.36), (0.05, 0.0, 0.36), (0.10, 0.03, 0.30), (0.13, 0.05, 0.345), (0.17, 0.085, 0.29), (0.20, 0.11, 0.33),
            (0.235, 0.15, 0.275), (0.26, 0.175, 0.30), (0.285, 0.215, 0.26)]
    add_fin(M, rows, (-0.30, 0, 0.165), (1, 0, 0), (0, 0, 1), 0.035, fc(0.36))
    add_fin(M, [(0, 0, 0.22), (0.06, 0.04, 0.22), (0.12, 0.09, 0.225), (0.17, 0.15, 0.235), (0.19, 0.2, 0.24)], (0.42, 0, B.top(0.5) - 0.02), (1, 0, 0), (0, 0, 1), 0.03, fc(0.25))
    add_fin(M, [(0, 0, 0.22), (0.06, 0.04, 0.22), (0.12, 0.09, 0.225), (0.16, 0.15, 0.235), (0.18, 0.2, 0.24)], (0.44, 0, B.bot(0.52) + 0.02), (1, 0, 0), (0, 0, -1), 0.03, fc(0.23))
    for side in (1, -1):
        o = B.pt(-0.66, D(112) * side, -0.02)
        add_fin(M, [(0, 0, 0.11), (0.07, 0.03, 0.14), (0.14, 0.08, 0.17), (0.20, 0.14, 0.20), (0.23, 0.2, 0.22)], o, (1, 0, 0), V((0.25, 0.6 * side, -0.75)), 0.025, lambda c, n: FIN)
        o = B.pt(-0.18, D(158) * side, -0.02)
        add_fin(M, [(0, 0, 0.12), (0.06, 0.03, 0.14), (0.11, 0.08, 0.16), (0.14, 0.13, 0.17)], o, (1, 0, 0), V((0.2, 0.35 * side, -0.9)), 0.022, lambda c, n: FIN)
    o = V((0.97, 0, 0.0))
    for sgn in (1, -1):
        rows = [(0.00, -0.04, 0.14), (0.06, 0.0, 0.15), (0.13, 0.05, 0.17), (0.21, 0.12, 0.215), (0.26, 0.165, 0.21), (0.30, 0.20, 0.265),
                (0.37, 0.275, 0.33), (0.43, 0.345, 0.385), (0.47, 0.41, 0.43)]
        add_fin(M, rows, o, (1, 0, 0), (0, 0, sgn), 0.04, fc(0.33))
    # cicatrizes de batalha
    scar_on(M, B, -1.12, 20, 0.16, 50, 0.012)
    scar_on(M, B, -0.1, -55, 0.2, -30, 0.012); scar_on(M, B, -0.04, -55, 0.2, -30, 0.012)
    scar_on(M, B, 0.4, 50, 0.16, 40, 0.011)
    return M

# ====================================================================== NARVAL BRAVO (base Goblin Shark)
def narval():
    M = Model("narval", "GoblinShark", L.W_GOBLIN, ["Bone", "Bone.001"])
    B = Body([
        (-0.99, 0.000, 0.030, 0.030, 0.030),
        (-0.95, 0.000, 0.125, 0.110, 0.125),
        (-0.82, 0.015, 0.225, 0.190, 0.215),
        (-0.55, 0.010, 0.262, 0.235, 0.250),
        (-0.15, 0.010, 0.275, 0.250, 0.255),
        (0.30, 0.020, 0.225, 0.200, 0.195),
        (0.75, 0.030, 0.125, 0.110, 0.095),
        (1.10, 0.035, 0.062, 0.055, 0.045),
        (1.32, 0.035, 0.030, 0.028, 0.050),
    ], e=0.93)
    BACK, SPOT, FLANK, BELLY, SPOT2 = "#8494a0", "#46525e", "#b4c0c8", "#eceeea", "#66737f"
    def skin(c, n):
        x = clamp(c.x, B.x0, B.x1)
        zc, ht, hb, w, e = B.par(x)
        zr = (c.z - zc) / (ht if c.z > zc else hb)
        s = 1 if c.y > 0 else 2
        h = hsh(int(x * 17), int(zr * 7), s)
        if zr < -0.45:
            return BELLY
        if zr < 0.0:
            return SPOT2 if h > 0.84 else FLANK
        return SPOT if h > 0.74 else (SPOT2 if h < 0.14 else BACK)
    xs = [-0.99, -0.975, -0.95, -0.91, -0.87, -0.82, -0.77, -0.72, -0.64, -0.55, -0.45, -0.35, -0.25, -0.15, -0.05, 0.05, 0.15, 0.25,
          0.35, 0.45, 0.55, 0.65, 0.75, 0.85, 0.95, 1.04, 1.12, 1.2, 1.27, 1.32]
    mouth = dict(x0=-0.95, xh=-0.72, km=6, open=9.0, chin=0.02, jaw_w=0.96, palate=0.25, blend=0.25,
                 phim=lambda x: D(lerp(128, 118, smooth((x + 0.95) / 0.23))), inside="#7d1b22", tongue="#b8454a", throat="#1e070b")
    info = L.fish_hull(M, B, xs, skin, nseg=16, mouth=mouth)
    # ---- presa espiralada (marfim), ponta congelada (glow)
    t0, t1 = V((-0.93, 0.035, 0.03)), V((-1.668, 0.0, -0.01))
    N_T = 16
    pts = [t0.lerp(t1, i / N_T) for i in range(N_T + 1)]
    rad = [0.046 * (1 - 0.86 * (i / N_T)) for i in range(N_T + 1)]
    IV, IV2 = "#efe6c8", "#bfae84"
    axis = (t1 - t0).normalized()
    def tusk_col(c, n):
        t = (c - t0).dot(axis) / (t1 - t0).length
        ang = math.atan2(n.y, n.z) / (2 * PI)
        return IV if int(math.floor((ang + t * 7.0) * 2)) % 2 == 0 else IV2
    cut = 13
    M.add(L.tube(pts[:cut + 1], rad[:cut + 1], n=6, twist=22), tusk_col, anchor=t0)
    M.add(L.tube(pts[cut:], rad[cut:-1] + [0.0], n=6, twist=22, phase=22 * cut), "#bff3ff", mat="glow", anchor=t0)
    # filete helicoidal em relevo
    hel = []
    for i in range(53):
        t = i / 64
        c = t0.lerp(t1, t)
        r = 0.046 * (1 - 0.86 * t) * 1.02
        a = t * 7.0 * 2 * PI
        u = axis.cross(V((0, 0, 1))).normalized(); w = axis.cross(u)
        hel.append(c + (u * math.cos(a) + w * math.sin(a)) * r)
    M.add(L.tube(hel, 0.008, n=3), "#fff8e2", anchor=t0)
    # base da presa: gengiva/labio levantado
    M.add(L.tube([t0 + V((0.06, 0, 0)), t0 + V((-0.03, 0, 0))], [0.065, 0.052], n=6), SPOT, anchor=t0)
    # toco de uma segunda presa quebrada
    s0 = V((-0.93, -0.05, 0.02))
    M.add(L.tube([s0 + V((0.03, 0, 0)), s0 + V((-0.07, -0.01, -0.005)), s0 + V((-0.1, -0.012, 0.0))], [0.03, 0.026, 0.012], n=5), IV2, anchor=s0)
    # ---- olhos bravos: branco + pupila + sobrancelha pesada
    for side in (1, -1):
        ex, eph = -0.80, D(76) * side
        p, n = eye(M, B, ex, eph, 0.026, "#f2f2ee", "#0b0d10", "default", pr=0.55, sink=0.35, poff=(-0.35, 0, -0.1))
        M.add(L.ico(p + n * 0.02 + V((-0.012, 0, 0.0)), 0.007), "#ff3b1f", mat="glow")
        brow = [B.pt(ex - 0.065, eph * 0.97, 0.01), B.pt(ex - 0.02, eph * 0.78, 0.026), B.pt(ex + 0.07, eph * 0.62, 0.012),
                B.pt(ex + 0.075, eph * 0.80, 0.03), B.pt(ex - 0.05, eph * 1.06, 0.03)]
        M.add(L.plate(brow, -n * 0.035), SPOT)
        # nadadeiras peitorais curtas
        o = B.pt(-0.50, D(128) * side, -0.03)
        add_fin(M, [(0, 0, 0.17), (0.07, 0.02, 0.20), (0.15, 0.06, 0.22), (0.22, 0.12, 0.23), (0.26, 0.18, 0.225)], o, (1, 0, 0),
                V((0.3, 0.6 * side, -0.72)), 0.04, lambda c, n: SPOT if n.z > -0.2 else FLANK, nu=4)
    # espiraculo
    M.add(L.tube([B.pt(-0.62, 0, -0.01), B.pt(-0.62, 0, 0.012)], [0.035, 0.026], n=6), SPOT)
    # crista dorsal baixa (narval nao tem nadadeira dorsal)
    for i in range(6):
        x = -0.05 + i * 0.11
        add_fin(M, [(0, 0, 0.12), (0.03, 0.03, 0.115), (0.05 - i * 0.004, 0.07, 0.105)], (x, 0, B.top(x + 0.05) - 0.012), (1, 0, 0), (0, 0, 1), 0.03, SPOT)
    # cauda horizontal (baleia)
    o = V((1.20, 0, 0.035))
    for sgn in (1, -1):
        rows = [(0.00, -0.06, 0.27), (0.07, 0.0, 0.30), (0.16, 0.07, 0.35), (0.26, 0.16, 0.40), (0.34, 0.25, 0.44), (0.40, 0.34, 0.455), (0.425, 0.42, 0.465)]
        add_fin(M, rows, o, (1, 0, 0), (0, sgn, 0), 0.045, lambda c, n: SPOT if hsh(int(c.x * 20), int(c.y * 20)) > 0.3 else SPOT2)
    # ---- cicatrizes
    SC = "#d9c7c2"
    scar_on(M, B, -0.90, 20, 0.2, 40, 0.016, SC)       # atravessa o olho
    for j in range(3):
        scar_on(M, B, -0.4 + j * 0.055, -(30 + 3 * j), 0.2, -35, 0.016, SC)
    for j in range(2):
        scar_on(M, B, 0.25 + j * 0.06, 35, 0.16, 38, 0.014, SC)
    scar_on(M, B, 0.6, -20, 0.2, -40, 0.013, SC); scar_on(M, B, -0.25, 95, 0.22, 20, 0.014, SC); scar_on(M, B, -0.6, -100, 0.14, -25, 0.013, SC)
    # ---- crosta de gelo (Geleira)
    rnd = random.Random(5)
    for (x, ph, k) in [(-0.38, 12, 4), (0.42, -18, 3), (0.9, 8, 2)]:
        for i in range(k):
            xx = x + rnd.uniform(-0.06, 0.06); pp = D(ph + rnd.uniform(-16, 16))
            n = B.nrm(xx, pp)
            crystal(M, B.pt(xx, pp), n + V((rnd.uniform(-0.4, 0.5), rnd.uniform(-0.4, 0.4), 0)), rnd.uniform(0.07, 0.14), rnd.uniform(0.022, 0.034), rnd.choice(["#9ff4ff", "#d6fbff", "#6fd8ff"]), i)
    return M

# ====================================================================== ORCA-MIRIM (base Blue Shark)
def orca():
    M = Model("orca", "BlueShark", L.W_BLUESHARK, ["Bone", "Bone.001"])
    B = Body([
        (-0.975, 0.000, 0.030, 0.030, 0.030),
        (-0.93, 0.000, 0.135, 0.120, 0.135),
        (-0.80, 0.015, 0.230, 0.205, 0.225),
        (-0.55, 0.020, 0.290, 0.270, 0.280),
        (-0.20, 0.020, 0.305, 0.285, 0.285),
        (0.20, 0.030, 0.255, 0.235, 0.225),
        (0.60, 0.040, 0.160, 0.145, 0.125),
        (0.95, 0.050, 0.075, 0.068, 0.052),
        (1.16, 0.050, 0.034, 0.030, 0.060),
    ], e=0.93)
    BLK, BLK2, WHT, WHT2, GREY = "#15171c", "#22252c", "#f3f3ee", "#d9dcda", "#70777f"
    def skin(c, n):
        x = clamp(c.x, B.x0, B.x1)
        zc, ht, hb, w, e = B.par(x)
        zr = (c.z - zc) / (ht if c.z > zc else hb)
        # branco: queixo/barriga + lingua branca que sobe no flanco atras da dorsal
        lim = pl(x, [(-0.97, -0.05), (-0.75, -0.22), (-0.45, -0.5), (0.05, -0.5), (0.25, -0.1), (0.5, 0.12), (0.68, -0.15), (0.8, -0.6), (1.2, -0.9)])
        if zr < lim:
            return WHT if zr < lim - 0.25 or x > 0.1 else WHT2
        if 0.2 < x < 0.5 and zr > 0.42 + 1.2 * abs(x - 0.33):
            return GREY          # sela cinza atras da dorsal
        return BLK2 if (zr > 0.75 and hsh(int(x * 9), 4) > 0.5) else BLK
    xs = [-0.975, -0.955, -0.93, -0.89, -0.85, -0.80, -0.75, -0.70, -0.66, -0.58, -0.49, -0.40, -0.31, -0.22, -0.13, -0.04, 0.05, 0.14,
          0.23, 0.32, 0.41, 0.5, 0.59, 0.68, 0.77, 0.86, 0.95, 1.03, 1.1, 1.16]
    mouth = dict(x0=-0.93, xh=-0.66, km=6, open=11.0, chin=0.02, jaw_w=0.96, palate=0.3, blend=0.25,
                 phim=lambda x: D(lerp(124, 114, smooth((x + 0.93) / 0.27))), inside="#8a2a36", tongue="#e07a8a", throat="#2a0a0e")
    info = L.fish_hull(M, B, xs, skin, nseg=16, mouth=mouth)
    jm = info["jawm"]
    for side in (1, -1):
        ux = [-0.905 + i * 0.036 for i in range(6)]
        up = [info["up"](x, side) + V((0, -side * 0.01, 0.004)) for x in ux]
        teeth_row(M, up, lambda i, p: V((0, side * 0.05, -1)), 0.034, 0.02, 0.016, "#f8f6ee")
        lo = [info["lo"](x + 0.018, side) + V((0, -side * 0.01, -0.004)) for x in ux]
        teeth_row(M, lo, lambda i, p: V((0, side * 0.05, 1)), 0.03, 0.02, 0.016, "#f8f6ee", m=jm)
    fu = info["front_up"]
    fpts = [fu[i].lerp(fu[i + 1], 0.5) + V((0.008, 0, 0.008)) for i in range(len(fu) - 1)]
    teeth_row(M, fpts, lambda i, p: V((-0.1, 0, -1)), 0.032, 0.02, 0.016, "#f8f6ee")
    for side in (1, -1):
        # mancha branca do olho (inclinada = cara de brava) + olho + sobrancelha
        cx, cph = -0.60, D(52) * side
        o = [(-0.12, 0.035), (-0.06, 0.07), (0.03, 0.085), (0.10, 0.06), (0.125, 0.015), (0.07, -0.02), (-0.02, -0.03), (-0.10, -0.012)]
        o = [(a, b * side) for a, b in o]
        M.add(L.patch_on(B, cx, cph, o, lift=0.012), WHT, recalc=False, orient=B.nrm(cx, cph))
        ex, eph = -0.745, D(74) * side
        p, n = eye(M, B, ex, eph, 0.024, "#0b0d10", "#ffffff", "default", pr=0.34, sink=0.2, poff=(-0.3, 0, 0.35))
        brow = [B.pt(ex - 0.06, eph * 0.985, 0.012), B.pt(ex - 0.01, eph * 0.80, 0.026), B.pt(ex + 0.085, eph * 0.60, 0.014),
                B.pt(ex + 0.085, eph * 0.74, 0.03), B.pt(ex - 0.045, eph * 1.06, 0.03)]
        M.add(L.plate(brow, -n * 0.03), BLK2)
        # bochecha rosada (fofinha)
        M.add(L.patch_on(B, -0.76, D(100) * side, [(-0.03, 0), (-0.015, 0.022 * side), (0.015, 0.022 * side), (0.03, 0), (0.015, -0.022 * side), (-0.015, -0.022 * side)], lift=0.008), "#f08a9a", recalc=False, orient=B.nrm(-0.76, D(100) * side))
        # nadadeira peitoral em remo
        o = B.pt(-0.42, D(125) * side, -0.03)
        rows = [(0.00, 0.0, 0.16), (0.06, 0.0, 0.20), (0.13, 0.02, 0.24), (0.20, 0.06, 0.265), (0.26, 0.11, 0.275), (0.30, 0.17, 0.27), (0.32, 0.22, 0.255)]
        add_fin(M, rows, o, (1, 0, 0), V((0.25, 0.62 * side, -0.72)), 0.045, lambda c, n: BLK if n.z > -0.3 else BLK2)
    # mancha cinza (sela) atras da dorsal
    # espiraculo
    M.add(L.tube([B.pt(-0.6, 0, -0.01), B.pt(-0.6, 0, 0.01)], [0.03, 0.022], n=6), BLK2)
    # dorsal alta
    rows = [(0.00, -0.03, 0.34), (0.06, 0.0, 0.335), (0.13, 0.04, 0.32), (0.20, 0.085, 0.31), (0.27, 0.135, 0.305), (0.33, 0.19, 0.31), (0.375, 0.245, 0.32), (0.40, 0.30, 0.335)]
    add_fin(M, rows, (-0.22, 0, 0.29), (1, 0, 0), (0, 0, 1), 0.055, BLK)
    # cauda horizontal
    o = V((1.07, 0, 0.05))
    for sgn in (1, -1):
        rows = [(0.00, -0.05, 0.24), (0.06, 0.0, 0.27), (0.14, 0.06, 0.31), (0.23, 0.14, 0.35), (0.30, 0.22, 0.375), (0.35, 0.30, 0.385), (0.37, 0.365, 0.39)]
        add_fin(M, rows, o, (1, 0, 0), (0, sgn, 0), 0.045, lambda c, n: BLK if n.z > -0.3 else WHT2)
    # marcas de dentes (cicatrizes claras) - e brava
    for j in range(3):
        scar_on(M, B, -0.3 + j * 0.045, 28, 0.13, 30, 0.012, GREY)
    scar_on(M, B, 0.45, -30, 0.14, -30, 0.011, GREY); scar_on(M, B, 0.5, -30, 0.14, -30, 0.011, GREY)
    return M

# ====================================================================== TUBARAO-FANTASMA (base Goblin Shark)
def fantasma():
    M = Model("fantasma", "GoblinShark", L.W_GOBLIN, ["Bone", "Bone.001"])
    B = Body([
        (-1.667, 0.075, 0.008, 0.008, 0.020, 0.7),
        (-1.45, 0.070, 0.022, 0.020, 0.075, 0.7),
        (-1.25, 0.055, 0.060, 0.070, 0.105, 0.8),
        (-1.05, 0.030, 0.135, 0.140, 0.145, 0.92),
        (-0.75, 0.020, 0.190, 0.180, 0.172, 0.94),
        (-0.30, 0.020, 0.205, 0.190, 0.178, 0.94),
        (0.20, 0.030, 0.165, 0.150, 0.130, 0.94),
        (0.70, 0.040, 0.100, 0.090, 0.070, 0.94),
        (1.10, 0.050, 0.055, 0.050, 0.035, 0.94),
        (1.26, 0.055, 0.050, 0.045, 0.018, 0.94),
    ], e=0.94)
    G = "glow"
    MAIN, DARK, LIGHT, PALE, VOID = "#7fe6c4", "#3fb39a", "#b9f7df", "#e4fff4", "#0f2b2c"
    def skin(c, n):
        x = clamp(c.x, B.x0, B.x1)
        zc, ht, hb, w, e = B.par(x)
        zr = (c.z - zc) / (ht if c.z > zc else hb)
        h = hsh(int(x * 8), int(zr * 3), 1 if c.y > 0 else 2)
        if zr < -0.4:
            return PALE if h > 0.3 else LIGHT
        if zr > 0.55:
            return DARK if h > 0.35 else MAIN
        return LIGHT if h > 0.8 else MAIN
    xs = [-1.667, -1.6, -1.52, -1.44, -1.36, -1.29, -1.22, -1.15, -1.08, -1.0, -0.92, -0.83, -0.73, -0.62, -0.5, -0.38, -0.26, -0.14,
          -0.02, 0.1, 0.22, 0.34, 0.46, 0.58, 0.7, 0.82, 0.94, 1.05, 1.15, 1.26]
    mouth = dict(x0=-1.22, xh=-0.92, km=5, open=24.0, chin=0.03, jaw_w=0.9, palate=0.3, blend=0.3,
                 phim=lambda x: D(lerp(138, 116, smooth((x + 1.22) / 0.3))), inside="#12403c", tongue="#1f5f58", throat="#061516")
    info = L.fish_hull(M, B, xs, skin, nseg=16, mouth=mouth, mat=G)
    jm = info["jawm"]
    TOOTH = "#f4fff8"
    for side in (1, -1):
        ux = [-1.2 + i * 0.03 for i in range(9)]
        up = [info["up"](x, side) + V((0, -side * 0.006, 0.003)) for x in ux]
        teeth_row(M, up, lambda i, p: V((-0.25, side * 0.1, -1)), lambda i: 0.06 - 0.003 * i, 0.016, 0.01, TOOTH, alt=0.35)
        lo = [info["lo"](x, side) + V((0, -side * 0.006, -0.003)) for x in ux]
        teeth_row(M, lo, lambda i, p: V((-0.2, side * 0.1, 1)), lambda i: 0.065 - 0.003 * i, 0.016, 0.01, TOOTH, m=jm, alt=0.35)
    a, b = info["front_lo"]
    for f in (0.15, 0.5, 0.85):
        p = a.lerp(b, f)
        M.add(L.tooth(p - V((0, 0, 0.008)), p + V((-0.03, 0, 0.07)), V((0, 1, 0)), 0.016, 0.01), TOOTH, m=jm)
    # ---- orbitas vazias com um ponto de luz
    for side in (1, -1):
        ex, eph = -1.02, D(60) * side
        p, n = eye(M, B, ex, eph, 0.036, "#06100f", "#ffffff", G, pr=0.3, sink=0.45, squash=(1.2, 0.7, 1.0), poff=(-0.1, 0, 0.0))
        brow = [B.pt(ex - 0.07, eph * 0.92, 0.006), B.pt(ex - 0.01, eph * 0.66, 0.02), B.pt(ex + 0.08, eph * 0.6, 0.008),
                B.pt(ex + 0.07, eph * 0.80, 0.022), B.pt(ex - 0.05, eph * 1.02, 0.022)]
        M.add(L.plate(brow, -n * 0.03), DARK, mat=G)
        # guelras
        for g in range(4):
            gx = -0.82 + g * 0.04
            pts = [(gx + 0.012 * math.sin(f * PI), D(lerp(72, 108, f)) * side) for f in (0, 0.25, 0.5, 0.75, 1.0)]
            M.add(L.ribbon_on(B, pts, 0.014, 0.003), VOID, recalc=False, orient=B.nrm(gx, D(90) * side))
        # janela das costelas: buraco escuro + costelas brilhantes
        cx, cph = -0.33, D(92) * side
        hole = [(-0.26, 0.02), (-0.2, 0.10), (-0.08, 0.13), (0.06, 0.12), (0.17, 0.085), (0.24, 0.02), (0.2, -0.07), (0.07, -0.12), (-0.08, -0.13), (-0.2, -0.09)]
        hole = [(u, v * side) for u, v in hole]
        M.add(L.patch_on(B, cx, cph, hole, lift=0.006), VOID, recalc=False, orient=B.nrm(cx, cph))
        for r in range(6):
            rx = -0.53 + r * 0.075
            pts = [(rx + 0.03 * f, D(lerp(62, 122, f)) * side) for f in (0, 0.2, 0.4, 0.6, 0.8, 1.0)]
            M.add(L.ribbon_on(B, pts, 0.022, 0.016, taper=True), PALE, recalc=False, orient=B.nrm(rx, D(90) * side), mat=G)
        M.add(L.ribbon_on(B, [(-0.56 + 0.1 * i, D(60) * side) for i in range(6)], 0.03, 0.016, taper=False), PALE, recalc=False, orient=B.nrm(-0.3, D(60) * side), mat=G)
    # ---- nadadeiras esfarrapadas
    def fcol(c, n):
        return DARK if hsh(int(c.x * 18), int(c.z * 18), int(c.y * 18)) > 0.55 else MAIN
    rows = [(0.00, -0.02, 0.32), (0.05, 0.02, 0.30), (0.09, 0.05, 0.235), (0.12, 0.075, 0.30), (0.16, 0.11, 0.24), (0.19, 0.14, 0.31),
            (0.225, 0.18, 0.265), (0.25, 0.21, 0.33), (0.28, 0.26, 0.335)]
    add_fin(M, rows, (-0.12, 0, 0.19), (1, 0, 0), (0, 0, 1), 0.04, fcol, mat=G)
    add_fin(M, [(0, 0, 0.14), (0.04, 0.03, 0.11), (0.07, 0.06, 0.15), (0.1, 0.11, 0.16)], (0.62, 0, B.top(0.68) - 0.015), (1, 0, 0), (0, 0, 1), 0.025, fcol, mat=G)
    add_fin(M, [(0, 0, 0.16), (0.04, 0.03, 0.12), (0.08, 0.07, 0.17), (0.11, 0.12, 0.18)], (0.52, 0, B.bot(0.6) + 0.015), (1, 0, 0), (0, 0, -1), 0.025, fcol, mat=G)
    for side in (1, -1):
        o = B.pt(-0.62, D(122) * side, -0.03)
        rows = [(0.00, -0.02, 0.2), (0.06, 0.0, 0.215), (0.12, 0.03, 0.17), (0.16, 0.05, 0.22), (0.21, 0.085, 0.175), (0.25, 0.11, 0.225),
                (0.30, 0.15, 0.2), (0.34, 0.19, 0.235), (0.38, 0.24, 0.25)]
        add_fin(M, rows, o, (1, 0, 0), V((0.3, 0.72 * side, -0.6)), 0.04, fcol, mat=G)
        o = B.pt(0.2, D(150) * side, -0.02)
        add_fin(M, [(0, 0, 0.14), (0.05, 0.03, 0.11), (0.09, 0.07, 0.16), (0.12, 0.12, 0.17)], o, (1, 0, 0), V((0.2, 0.5 * side, -0.8)), 0.025, fcol, mat=G)
    # caudal comprida (lobo de cima longo), esfarrapada, desfazendo-se em fragmentos
    o = V((1.16, 0, 0.055))
    up = [(0.00, -0.05, 0.16), (0.04, 0.0, 0.18), (0.08, 0.06, 0.16), (0.11, 0.11, 0.25), (0.145, 0.17, 0.235), (0.175, 0.225, 0.33),
          (0.21, 0.29, 0.35), (0.24, 0.36, 0.44), (0.27, 0.43, 0.47), (0.29, 0.49, 0.51)]
    add_fin(M, up, o, (1, 0, 0), (0, 0, 1), 0.04, fcol, mat=G)
    lo = [(0.00, -0.05, 0.16), (0.04, 0.0, 0.17), (0.08, 0.03, 0.13), (0.11, 0.06, 0.19), (0.14, 0.11, 0.2), (0.16, 0.16, 0.21)]
    add_fin(M, lo, o, (1, 0, 0), (0, 0, -1), 0.04, fcol, mat=G)
    rnd = random.Random(11)
    for (p, k) in [(V((1.5, 0, 0.16)), 5), (V((0.25, 0, 0.47)), 3), (V((1.3, 0, -0.12)), 3)]:
        for i in range(k):
            q = p + V((rnd.uniform(0.0, 0.16), rnd.uniform(-0.03, 0.03), rnd.uniform(-0.08, 0.08)))
            s = rnd.uniform(0.018, 0.04)
            m = Matrix.Rotation(rnd.uniform(0, 3), 3, V((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 1)).normalized())
            pts = [q + m @ V(v) for v in ((-s, 0, 0), (0, 0, s * 0.7), (s * 1.2, 0, 0), (0, 0, -s * 0.5))]
            M.add(L.plate(pts, m @ V((0, 0.008, 0))), rnd.choice([MAIN, LIGHT, DARK]), mat=G, anchor=p)
    # ---- correntes (ferro velho) enroladas no corpo + ponta pendurada com ancora
    def loop(x, tilt, n=18, size=0.034, out=0.016):
        pts = []
        for i in range(n):
            ph = 2 * PI * i / n
            xx = x + tilt * math.cos(ph)
            pts.append(B.pt(xx, ph, out))
        chain(M, pts + [pts[0]], size)
    loop(-0.50, 0.07); loop(-0.40, -0.09); loop(0.42, 0.06, n=14, size=0.03)
    # corrente cruzando o dorso entre as duas voltas
    pts = [B.pt(lerp(-0.42, 0.42, i / 11), D(lerp(40, -35, i / 11)), 0.016) for i in range(12)]
    chain(M, pts, 0.032)
    # ponta pendurada + ancora pequena
    top = B.pt(-0.47, D(172), 0.01)
    pts = [top + V((0.03 * i, 0.004 * math.sin(i), -0.045 * i)) for i in range(6)]
    chain(M, pts, 0.032, anchor=top)
    ab = pts[-1] + V((0.02, 0, -0.03))
    IRON, RUST = "#3b4047", "#7a4326"
    M.add(L.tube([ab, ab + V((0.05, 0, -0.2))], 0.014, n=5, up=V((0, 1, 0))), IRON, anchor=top)
    M.add(L.tube([ab + V((-0.03, 0, 0.0)), ab + V((0.03, 0, 0.0))], 0.01, n=4, up=V((0, 1, 0))), RUST, anchor=top)
    base = ab + V((0.05, 0, -0.2))
    arms = [base + V((-0.1, 0, 0.07)), base + V((-0.07, 0, 0.0)), base, base + V((0.045, 0, 0.04)), base + V((0.11, 0, 0.11))]
    M.add(L.tube(arms, [0.004, 0.014, 0.016, 0.014, 0.004], n=5, up=V((0, 1, 0))), RUST, anchor=top)
    # cadeado quebrado no dorso
    lk = B.pt(-0.45, D(20), 0.03)
    M.add(L.box(lk, (0.07, 0.03, 0.06)), RUST, anchor=lk)
    M.add(L.tube([lk + V((-0.02, 0, 0.03)), lk + V((-0.02, 0, 0.065)), lk + V((0.02, 0, 0.065))], 0.008, n=4, up=V((0, 1, 0))), IRON, anchor=lk)
    return M


# ====================================================================== JAMANTA-TROVAO (base Manta)
class MantaSurf:
    """Planta da arraia: por estacao de envergadura s=|y|: bordo de ataque/fuga (x), centro z e espessura.
    side +1 = +Y. pt(x, y)/nrm(x, y) = superficie de CIMA (para faixas/raios); bot=True = de baixo."""
    TOPF = 0.64

    def __init__(self):
        inner = [0.0, 0.12, 0.24, 0.34, 0.45, 0.58]
        sc = [0.70 + 0.1 * i for i in range(17)]       # 0.70 .. 2.30 (recortes do bordo de fuga)
        self.S = inner + sc + [2.37]
        LE = [(0, -1.02), (0.24, -1.04), (0.34, -1.07), (0.45, -1.00), (0.7, -0.84), (1.0, -0.62), (1.4, -0.32), (1.8, 0.02), (2.1, 0.30), (2.3, 0.54), (2.37, 0.66)]
        TE = [(0, 1.0), (0.12, 0.90), (0.24, 0.76), (0.45, 0.62), (0.7, 0.52), (1.0, 0.45), (1.4, 0.45), (1.8, 0.51), (2.1, 0.59), (2.3, 0.67), (2.37, 0.70)]
        TH = [(0, 0.31), (0.2, 0.285), (0.45, 0.18), (0.7, 0.115), (1.0, 0.082), (1.5, 0.056), (2.0, 0.036), (2.3, 0.02), (2.37, 0.008)]
        self.tab = {}
        for side in (1, -1):
            rows = []
            for i, s in enumerate(self.S):
                te = pl(s, TE)
                k = i - len(inner)
                if k >= 0 and s < 2.36:
                    te += 0.10 if k % 2 == 1 else -0.04      # pontas recortadas para tras
                    if side > 0 and 1.25 < s < 1.55:
                        te -= (0.2 if k % 2 == 0 else 0.13)     # mordida antiga na asa direita
                    if side < 0 and 1.75 < s < 1.95:
                        te -= 0.1
                rows.append((s, pl(s, LE), te, 0.035 + 0.12 * (s / 2.37) ** 2, pl(s, TH)))
            self.tab[side] = rows

    def at(self, s, side):
        rows = self.tab[side]
        s = clamp(s, 0, 2.37)
        for i in range(len(rows) - 1):
            a, b = rows[i], rows[i + 1]
            if s <= b[0]:
                f = (s - a[0]) / (b[0] - a[0])
                return tuple(lerp(a[k], b[k], f) for k in range(1, 5))
        return rows[-1][1:]

    def prof(self, u, s):
        lens = math.sin(PI * clamp(u) ** 0.8) ** 0.62 if 0 < u < 1 else 0.0
        front = 0.62 * smooth(1 - s / 0.5) * clamp(1 - u * 3.0)
        return max(lens, front)

    def z(self, x, y, bot=False):
        side = 1 if y >= 0 else -1
        s = abs(y)
        le, te, zc, t = self.at(s, side)
        u = clamp((x - le) / max(1e-6, te - le))
        p = self.prof(u, s)
        return zc - t * (1 - self.TOPF) * p if bot else zc + t * self.TOPF * p

    def pt(self, x, y, out=0.0):
        return V((x, y, self.z(x, y) + out))

    def nrm(self, x, y):
        d = 0.01
        a = V((2 * d, 0, self.z(x + d, y) - self.z(x - d, y)))
        b = V((0, 2 * d, self.z(x, y + d) - self.z(x, y - d)))
        return a.cross(b).normalized()

class _Bot:
    def __init__(self, S):
        self.S = S
    def pt(self, x, y, out=0.0):
        return V((x, y, self.S.z(x, y, True) - out))
    def nrm(self, x, y):
        d = 0.01
        a = V((2 * d, 0, self.S.z(x + d, y, True) - self.S.z(x - d, y, True)))
        b = V((0, 2 * d, self.S.z(x, y + d, True) - self.S.z(x, y - d, True)))
        return -a.cross(b).normalized()

def zigzag(a, b, n, amp, seed=0, lateral=None):
    """Pontos em zigue-zague de a ate b (2D)."""
    a, b = V((a[0], a[1], 0)), V((b[0], b[1], 0))
    d = b - a
    side = V((-d.y, d.x, 0)).normalized()
    rnd = random.Random(seed)
    pts = []
    for i in range(n + 1):
        f = i / n
        off = 0.0 if i in (0, n) else amp * (1 if i % 2 else -1) * rnd.uniform(0.7, 1.2)
        p = a + d * (f + (rnd.uniform(-0.25, 0.25) / n if 0 < i < n else 0)) + side * off
        pts.append((p.x, p.y))
    return pts

def jamanta():
    M = Model("boss_jamanta", "Manta", L.w_manta, ["body", "wing_r", "wing_l"])
    S = MantaSurf()
    NU = 10
    us = [(j / NU) ** 1.25 for j in range(NU + 1)]
    verts, faces = [], []
    def vid(side, i, j, top):
        return ((0 if side > 0 else 1) * len(S.S) + i) * (NU + 1) * 2 + j * 2 + (0 if top else 1)
    for side in (1, -1):
        for i, s in enumerate(S.S):
            le, te, zc, t = S.at(s, side)
            for j, u in enumerate(us):
                x = lerp(le, te, u)
                p = S.prof(u, s)
                # leve tremida em x no interior da grade (visual menos regular)
                if 0 < j < NU and 0 < i < len(S.S) - 1:
                    x += (hsh(i, j, 5) - 0.5) * 0.3 * (te - le) / NU
                    p = S.prof(clamp((x - le) / (te - le)), s)
                verts.append(V((x, side * s, zc + t * S.TOPF * p)))
                verts.append(V((x, side * s, zc - t * (1 - S.TOPF) * p)))
        for i in range(len(S.S) - 1):
            for j in range(NU):
                a, b, c, d = vid(side, i, j, 1), vid(side, i, j + 1, 1), vid(side, i + 1, j + 1, 1), vid(side, i + 1, j, 1)
                faces.append((a, b, c, d) if side > 0 else (d, c, b, a))
                a, b, c, d = vid(side, i, j, 0), vid(side, i, j + 1, 0), vid(side, i + 1, j + 1, 0), vid(side, i + 1, j, 0)
                faces.append((d, c, b, a) if side > 0 else (a, b, c, d))
            # parede do bordo de ataque (so existe onde a frente e grossa: cabeca)
            a, b, c, d = vid(side, i, 0, 1), vid(side, i + 1, 0, 1), vid(side, i + 1, 0, 0), vid(side, i, 0, 0)
            faces.append((a, b, c, d) if side > 0 else (d, c, b, a))
    NAVY, NAVY2, DEEP, PALE, PALE2, SPOTC = "#17213f", "#22315e", "#0d1328", "#8ea2cc", "#c3d0ea", "#3c56a4"
    UW, UG, UD = "#e9eef2", "#a3b3cb", "#55648a"
    def mcol(c, n):
        s = abs(c.y)
        side = 1 if c.y >= 0 else -1
        le, te, zc, t = S.at(s, side)
        u = clamp((c.x - le) / max(1e-6, te - le))
        if n.z < -0.15:
            # barriga: branca no centro, borda cinza-azulada, manchas escuras
            if u > 0.84 or s > 2.0:
                return UD if (u > 0.93 or s > 2.25) else UG
            if hsh(int(c.x * 5), int(s * 5), 9) > 0.9 and s > 0.5:
                return UD
            return UW if s < 1.5 else UG
        if n.x < -0.6 and s < 0.3 and c.x < -0.95:
            return "#080b16"                       # boca
        if u > 0.9 or s > 2.22:
            return DEEP
        # marcas claras em "V" nos ombros (classico de jamanta)
        d1 = abs((c.x + 0.62) - (s - 0.45) * 0.55)
        if 0.4 < s < 1.25 and d1 < 0.09 * (1.3 - s) + 0.03:
            return PALE2 if d1 < 0.04 else PALE
        if s < 0.2 and -0.9 < c.x < -0.72:
            return PALE
        h = hsh(int(c.x * 6.5), int(s * 6.5), 3 + side)
        if h > 0.9:
            return SPOTC
        if s > 1.1 and h < 0.22:
            return NAVY2
        return NAVY if s < 1.45 else (NAVY2 if h > 0.5 else NAVY)
    M.add((verts, faces), mcol, recalc=False)
    BT = _Bot(S)
    YEL, CYA, WHT = "#ffe84a", "#8ff0ff", "#f4ffff"
    def bolt(pts, w, col, lift=0.016, surf=S, sign=1):
        dense = []
        for i in range(len(pts) - 1):
            a, b = pts[i], pts[i + 1]
            k = max(1, int(math.hypot(b[0] - a[0], b[1] - a[1]) / 0.11))
            for q in range(k):
                dense.append((lerp(a[0], b[0], q / k), lerp(a[1], b[1], q / k)))
        dense.append(pts[-1])
        M.add(L.ribbon_on(surf, dense, w, lift), col, mat="glow", recalc=False, orient=V((0, 0, sign)))
    for side in (1, -1):
        y = lambda v: v * side
        # raio principal (amarelo): da espinha ate a ponta da asa, com ramos
        main = zigzag((-0.28, y(0.14)), (0.50, y(2.12)), 9, 0.12, seed=3)
        bolt(main, 0.075, YEL)
        bolt(zigzag(main[3], (-0.42, y(1.25)), 3, 0.06, seed=5), 0.05, YEL)
        bolt(zigzag(main[5], (0.36, y(1.02)), 3, 0.05, seed=6), 0.045, YEL)
        bolt(zigzag(main[7], (0.02, y(1.95)), 2, 0.04, seed=7), 0.04, YEL)
        # raio secundario (azul): mais atras
        sec = zigzag((0.34, y(0.12)), (0.36, y(1.5)), 6, 0.075, seed=8)
        bolt(sec, 0.055, CYA)
        bolt(zigzag(sec[3], (0.12, y(1.1)), 2, 0.04, seed=9), 0.035, CYA)
        # raio da cabeca ate o olho
        bolt(zigzag((-0.6, y(0.1)), (-0.9, y(0.5)), 3, 0.045, seed=10), 0.04, CYA)
        # por baixo: um raio azul
        bolt(zigzag((-0.3, y(0.3)), (0.4, y(1.9)), 7, 0.1, seed=12), 0.06, CYA, surf=BT, sign=-1)
        # faiscas nas pontas recortadas do bordo de fuga
        rows = S.tab[side]
        for i, r in enumerate(rows):
            k = i - 6
            if k >= 1 and k % 2 == 1 and r[0] < 2.36:
                p = V((r[2] - 0.012, side * r[0], r[3]))
                M.add(L.tooth(p, p + V((0.085, 0, 0.012)), V((0, 1, 0)), 0.05, 0.016), YEL if (k // 2) % 2 == 0 else CYA, mat="glow")
        # ponta da asa
        r = rows[-1]
        crystal(M, V((r[2] - 0.05, side * 2.34, r[3])), V((0.5, side * 0.9, 0.25)), 0.2, 0.035, CYA, 1)
        # ---- chifres cefalicos (curvos para dentro, ponta eletrica)
        path = [V((-0.96, y(0.335), 0.03)), V((-1.10, y(0.385), 0.025)), V((-1.24, y(0.395), 0.03)), V((-1.36, y(0.365), 0.05)),
                V((-1.45, y(0.305), 0.085)), V((-1.50, y(0.235), 0.125))]
        rad = [0.105, 0.092, 0.078, 0.062, 0.044, 0.024]
        def horncol(c, n):
            return DEEP if (int((c.x + 2) * 14) % 2 == 0) else NAVY
        M.add(L.tube(path, rad, n=6, up=V((0, 0, 1)), squash=(0.55, 1.0)), horncol)
        tip = path[-1]
        M.add(L.tube([tip - V((-0.015, 0, 0.01)), tip + V((-0.035, -y(0.05), 0.045)), tip + V((-0.05, -y(0.085), 0.10))], [0.026, 0.017, 0.0], n=5), YEL, mat="glow")
        # ---- olho brilhante com sobrancelha
        ep = V((-0.90, y(0.50), S.z(-0.90, y(0.50)) - 0.035))
        M.add(L.ico(ep + V((-0.02, y(0.03), 0)), 0.052, (1.1, 0.8, 0.9)), YEL, mat="glow")
        M.add(L.ico(ep + V((-0.045, y(0.062), 0.0)), 0.022), "#0a0c14")
        brow = [ep + V((-0.11, y(0.05), 0.035)), ep + V((-0.03, y(0.11), 0.06)), ep + V((0.07, y(0.07), 0.075)), ep + V((0.06, y(-0.01), 0.07)), ep + V((-0.06, y(-0.02), 0.045))]
        M.add(L.plate(brow, V((0, 0, 0.03))), DEEP)
        # ---- guelras (por baixo)
        for g in range(5):
            gx = -0.62 + g * 0.085
            bolt_pts = [(gx, y(0.22)), (gx + 0.02, y(0.36)), (gx + 0.05, y(0.50 - g * 0.02))]
            M.add(L.ribbon_on(BT, bolt_pts, 0.03, 0.004), UD, recalc=False, orient=V((0, 0, -1)))
    # arco eletrico entre as pontas dos chifres
    a, b = V((-1.545, 0.15, 0.22)), V((-1.545, -0.15, 0.22))
    arc = []
    for i in range(8):
        f = i / 7
        arc.append(a.lerp(b, f) + V(((0.03 if i % 2 else -0.03) * (0 < i < 7), 0, (0.045 if i % 2 else -0.02) * (0 < i < 7))))
    M.add(L.tube(arc, [0.012, 0.016, 0.016, 0.018, 0.018, 0.016, 0.016, 0.012], n=4), WHT, mat="glow")
    # ---- cristais eletricos na espinha
    for i in range(8):
        x = -0.68 + i * 0.2
        hgt = (0.16, 0.24, 0.30, 0.26, 0.22, 0.18, 0.14, 0.11)[i]
        crystal(M, V((x, 0, S.z(x, 0) - 0.02)), V((0.35, 0, 1)), hgt, 0.05 * (0.6 + hgt * 1.6), CYA if i % 2 else "#c9fbff", i)
        if i < 6:
            for sd in (1, -1):
                crystal(M, V((x + 0.08, sd * 0.07, S.z(x + 0.08, sd * 0.07) - 0.015)), V((0.3, sd * 0.6, 1)), hgt * 0.5, 0.028, YEL if i % 2 else CYA, i + 9)
    # ---- cicatrizes
    SC, SC2 = "#b79aae", "#7d8fb8"
    def scar(pts, w, col):
        M.add(L.ribbon_on(S, pts, w, 0.008), col, recalc=False, orient=V((0, 0, 1)))
    for j in range(3):
        scar([(-0.15 + j * 0.07 + 0.05 * q, -(0.8 + 0.09 * q)) for q in range(5)], 0.03, SC)
    scar([(0.1 + 0.04 * q, 1.5 + 0.1 * q) for q in range(5)], 0.03, SC2)
    scar([(-0.55 + 0.07 * q, 0.55 + 0.03 * q) for q in range(5)], 0.028, SC)
    scar([(0.3 - 0.03 * q, -(1.65 + 0.08 * q)) for q in range(4)], 0.026, SC2)
    # ---- cauda-chicote com aneis de luz, farpas e ferrao em forma de raio
    tp = []
    for i in range(15):
        f = i / 14
        tp.append(V((0.86 + 1.62 * f, 0.05 * math.sin(f * 5.0), 0.045 + 0.07 * math.sin(f * 3.6) - 0.02 * f)))
    trad = [0.085 * (1 - f) ** 1.3 + 0.013 for f in [i / 14 for i in range(15)]]
    M.add(L.tube(tp, trad, n=6), lambda c, n: DEEP if int((c.x - 0.86) / 0.116) % 2 else NAVY2)
    for i in (2, 5, 8, 11):
        M.add(L.tube([tp[i] - V((0.018, 0, 0)), tp[i] + V((0.018, 0, 0))], trad[i] + 0.014, n=6), CYA if i % 2 else YEL, mat="glow")
    add_fin(M, [(0, 0, 0.30), (0.05, 0.05, 0.31), (0.10, 0.12, 0.30), (0.13, 0.2, 0.29)], (0.74, 0, 0.09), (1, 0, 0), (0, 0, 1), 0.035, DEEP)
    for i in (4, 6, 9):
        M.add(L.spike(tp[i], tp[i] + V((0.07, 0, 0.11)), 0.02, n=4), PALE)
    e = tp[-1]
    zz = [(0.0, 0.03), (0.14, 0.085), (0.11, 0.015), (0.25, 0.05), (0.22, -0.015), (0.40, 0.0), (0.20, -0.07), (0.23, -0.02), (0.09, -0.075), (0.12, -0.02), (0.0, -0.03)]
    M.add(L.plate([e + V((a, -0.012, b * 1.5)) for a, b in zz], V((0, 0.024, 0))), YEL, mat="glow")
    return M


# ====================================================================== CORUJA-DAS-NEVES (base Albatross)
def feather(root, d, length, width, up, cols, th=0.014, segs=(0.0, 0.5, 0.8, 1.0), wprof=(0.5, 1.0, 0.9, 0.22), split=None):
    """Pena: perfil triangular (lente), segmentos coloridos (barras). Devolve [(geo, cor)] por segmento.
    cols: lista de cores por segmento. split: indice do segmento a partir do qual vira peca separada (ponta)."""
    root, d, up = V(root), V(d).normalized(), V(up).normalized()
    side = d.cross(up).normalized()
    rings = []
    for t, wf in zip(segs, wprof):
        c = root + d * (length * t)
        w = width * wf
        rings.append([c - side * w / 2, c + up * (th * (0.4 + 0.6 * wf)), c + side * w / 2])
    out = []
    for i in range(len(rings) - 1):
        out.append((L.loft(rings[i:i + 2], True, True), cols[i]))
    return out

def coruja():
    BONES = ["body", "tail", "wing_r", "wing2_r", "foot_r", "wing_l", "wing2_l", "foot_l", "head", "beak"]
    def w_torso(p):
        hd = smooth((-0.20 - p.y) / 0.14)
        tl = smooth((p.y - 0.40) / 0.2)
        return {0: max(0.0, 1 - hd - tl), 8: hd, 1: tl}
    def w_wing(p):
        x = abs(p.x)
        wi, wo = (2, 3) if p.x < 0 else (5, 6)
        root = pl(x, [(0.12, 0.0), (0.27, 1.0)])
        outer = pl(x, [(0.2, 0.05), (0.5, 0.12), (0.7, 0.25), (0.86, 0.5), (1.0, 0.72), (1.1, 0.87), (1.3, 1.0)])
        return {0: 1 - root, wi: root * (1 - outer), wo: root * outer}
    def w_tail(p):
        t = smooth((p.y - 0.36) / 0.14)
        return {1: t, 0: 1 - t}
    HEAD, BEAK = {8: 1.0}, {9: 1.0}
    M = Model("boss_coruja", "Albatross", w_torso, BONES)
    WHITE, WHITE2, GREY, DARK, DARK2 = "#f6f6f2", "#e4e6e6", "#c2c8d0", "#34343e", "#55555f"
    ICE, ICE2, ICE3 = "#9ff4ff", "#d2fbff", "#63d2ff"
    T = Matrix(((0, 1, 0, 0), (1, 0, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)))   # corpo (x ao longo) -> coruja (y ao longo)
    # ---------------- tronco
    B = Body([
        (-0.42, 0.030, 0.120, 0.140, 0.150),
        (-0.26, 0.000, 0.250, 0.270, 0.300),
        (-0.02, -0.040, 0.300, 0.330, 0.400),
        (0.22, -0.060, 0.270, 0.280, 0.340),
        (0.45, -0.050, 0.160, 0.160, 0.200),
        (0.64, -0.040, 0.040, 0.040, 0.060),
    ], e=0.95)
    def torso_col(c, n):
        if n.z < -0.55:
            return GREY if hsh(int(c.x * 8), int(c.y * 8)) > 0.6 else WHITE2
        return WHITE
    ys = [-0.42, -0.36, -0.29, -0.21, -0.12, -0.02, 0.09, 0.2, 0.31, 0.41, 0.5, 0.58, 0.64]
    rings = [B.ring(y, L.even_phis(12)) for y in ys]
    M.add(L.loft(rings, True, True), torso_col, m=T)
    # penas em camadas no tronco (telhas): costas mais pintadas, peito mais branco
    rnd = random.Random(21)
    rows = [(-0.25, 9, 0.105), (-0.14, 10, 0.12), (-0.02, 11, 0.13), (0.10, 11, 0.13), (0.22, 10, 0.125), (0.34, 9, 0.115), (0.45, 7, 0.10)]
    for ri, (xb, cnt, ln) in enumerate(rows):
        for k in range(cnt):
            ph = 2 * PI * (k + (0.5 if ri % 2 else 0.0)) / cnt
            if abs(abs(ph % (2 * PI) - PI) - PI / 2) < 0.42 and -0.2 < xb < 0.3:
                continue        # deixa livre a raiz das asas
            root = B.pt(xb, ph, -0.008); n = B.nrm(xb, ph)
            tip_ref = B.pt(min(0.62, xb + ln), ph, 0.012)
            d = (tip_ref - root).normalized()
            back = math.cos(ph) > 0.1
            dark = rnd.random() < (0.5 if back else 0.16)
            cols = [WHITE if back else WHITE2, DARK if dark else (WHITE2 if back else WHITE)]
            wdt = 2 * PI * (B.par(xb)[3] + 0.05) / cnt * 0.95
            for geo, col in feather(root, d, ln * 1.05, wdt, n, cols, th=0.02, segs=(0.0, 0.62, 1.0), wprof=(0.75, 1.0, 0.3)):
                M.add(geo, col, m=T, anchor=T @ root)
    # ---------------- cabeca
    C = V((0, -0.50, 0.10))
    hv, hf = L.ico((0, 0, 0), 1.0, (0.335, 0.29, 0.30), sub=2)
    hv = [V((v.x, max(v.y, -0.235), v.z)) + C for v in hv]
    def head_col(c, n):
        if n.y < -0.5:
            return WHITE
        if n.z > 0.2 and hsh(int(c.x * 11), int(c.y * 11), 5) > 0.72:
            return DARK
        return WHITE if n.z > -0.5 else WHITE2
    M.add((hv, hf), head_col, w=HEAD)
    # gola de penas entre cabeca e tronco
    for k in range(12):
        a = 2 * PI * k / 12
        root = V((0.25 * math.sin(a), -0.40, 0.08 + 0.24 * math.cos(a)))
        out = V((math.sin(a), 0, math.cos(a)))
        dark = k in (0, 1, 11) and True
        for geo, col in feather(root, V((0.45 * math.sin(a), 1, 0.45 * math.cos(a) - 0.1)), 0.2, 0.15, out, [WHITE, DARK if (k % 3 == 0 and math.cos(a) > -0.2) else WHITE2], th=0.022, segs=(0, 0.6, 1.0), wprof=(0.8, 1.0, 0.3)):
            M.add(geo, col, w={8: 0.5, 0: 0.5})
    FY = -0.735
    for s in (1, -1):
        ec = V((s * 0.128, FY, 0.115))
        # disco facial em duas camadas
        M.add(L.tube([ec + V((s * 0.012, 0.045, -0.005)), ec + V((s * 0.012, 0.0, -0.005))], [0.19, 0.178], n=10, up=V((0, 0, 1))), GREY, w=HEAD)
        M.add(L.tube([ec + V((0, 0.02, 0)), ec + V((0, -0.018, 0))], [0.155, 0.142], n=10, up=V((0, 0, 1))), "#fdfdfb", w=HEAD)
        # raios do disco (penas finas escuras em volta)
        for k in range(7):
            a = D(-20 + k * 37) if s > 0 else D(200 - k * 37)
            d = V((math.cos(a), 0, math.sin(a)))
            p = ec + d * 0.118 + V((0, -0.02, 0))
            M.add(L.tooth(p, p + d * 0.062 + V((0, 0.012, 0)), d.cross(V((0, 1, 0))), 0.035, 0.012), DARK2 if k % 2 else GREY, w=HEAD)
        # olho de gelo: aro escuro, iris brilhante, pupila, brilho
        M.add(L.tube([ec + V((0, -0.012, 0)), ec + V((0, -0.03, 0))], [0.102, 0.096], n=10, up=V((0, 0, 1))), "#1d2028", w=HEAD)
        M.add(L.tube([ec + V((0, -0.026, 0)), ec + V((0, -0.042, 0))], [0.084, 0.076], n=10, up=V((0, 0, 1))), "#7fe8ff", mat="glow", w=HEAD)
        M.add(L.tube([ec + V((0, -0.038, 0)), ec + V((0, -0.052, 0))], [0.046, 0.04], n=8, up=V((0, 0, 1))), "#07090d", w=HEAD)
        M.add(L.box(ec + V((s * -0.03, -0.056, 0.03)), (0.022, 0.008, 0.022)), "#ffffff", mat="glow", w=HEAD)
        # palpebra brava (escura, inclinada para o bico)
        lid = [ec + V((s * -0.115, -0.034, 0.02)), ec + V((s * -0.06, -0.034, 0.105)), ec + V((s * 0.115, -0.034, 0.118)), ec + V((s * 0.118, -0.034, 0.07))]
        M.add(L.plate(lid, V((0, -0.022, 0))), WHITE2, w=HEAD)
        # sobrancelha de gelo: cristal comprido que vira "chifre" para fora
        b0 = V((s * 0.02, FY - 0.035, 0.135)); b1 = V((s * 0.20, FY - 0.02, 0.265)); b2 = V((s * 0.40, FY + 0.10, 0.44))
        M.add(L.tube([b0, b0.lerp(b1, 0.5) + V((0, -0.01, 0.01)), b1, b2], [0.012, 0.04, 0.05, 0.0], n=5, up=V((0, 1, 0))), ICE, mat="glow", w=HEAD)
        M.add(L.tube([b1 + V((s * -0.02, 0.01, 0.0)), b1 + V((s * 0.05, 0.05, 0.16))], [0.032, 0.0], n=4, up=V((0, 1, 0))), ICE2, mat="glow", w=HEAD)
        M.add(L.tube([b1 + V((s * 0.05, 0.02, -0.03)), b1 + V((s * 0.19, 0.08, 0.02))], [0.028, 0.0], n=4, up=V((0, 1, 0))), ICE3, mat="glow", w=HEAD)
    # bico: de cima curvo (cabeca), de baixo (osso beak, abre com a animacao)
    M.add(L.tube([V((0, FY + 0.02, 0.075)), V((0, FY - 0.075, 0.045)), V((0, FY - 0.115, -0.012)), V((0, FY - 0.10, -0.07))], [0.055, 0.05, 0.035, 0.0], n=5, up=V((1, 0, 0))), "#26262c", w=HEAD)
    M.add(L.tube([V((0, FY + 0.02, 0.085)), V((0, FY - 0.03, 0.08))], [0.066, 0.05], n=5, up=V((1, 0, 0))), "#55555f", w=HEAD)
    M.add(L.tube([V((0, FY + 0.03, -0.005)), V((0, FY - 0.045, -0.03)), V((0, FY - 0.08, -0.05))], [0.04, 0.032, 0.0], n=5, up=V((1, 0, 0))), "#3a3a42", w=BEAK)
    # bigodes de penas ao lado do bico
    for s in (1, -1):
        for k in range(3):
            p = V((s * (0.03 + 0.02 * k), FY - 0.012, 0.03 - 0.03 * k))
            M.add(L.tooth(p, p + V((s * 0.07, -0.02, -0.07 - 0.01 * k)), V((0, 1, 0)), 0.03, 0.012), WHITE, w=HEAD)
    # coroa de cristais de gelo
    for i, (x, hgt) in enumerate([(-0.19, 0.15), (-0.10, 0.22), (0.0, 0.31), (0.10, 0.22), (0.19, 0.15)]):
        base = V((x, -0.47 + 0.02 * abs(i - 2), 0.10 + 0.29 * math.sqrt(max(0.05, 1 - (x / 0.335) ** 2)) - 0.03))
        M.add(L.tube([base, base + V((x * 0.5, 0.03, 1)).normalized() * hgt * 0.6, base + V((x * 0.5, 0.03, 1)).normalized() * hgt], [0.038, 0.048, 0.0], n=5, up=V((0, 1, 0)), phase=i * 30),
              (ICE, ICE2, "#eaffff", ICE2, ICE)[i], mat="glow", w=HEAD)
    # ---------------- asas
    def dih(p):
        ax = abs(p.x)
        return V((p.x, p.y + 0.04 * max(0.0, ax - 1.0), p.z + 0.055 * max(0.0, ax - 0.3) ** 1.5))
    def wadd(geo, col, mat="default"):
        M.add(([dih(v) for v in geo[0]], geo[1]), col, mat=mat, w=w_wing)
    for s in (1, -1):
        rnd = random.Random(40)
        slab = [(0.10, -0.20, 0.12), (0.3, -0.26, 0.07), (0.6, -0.32, 0.03), (0.9, -0.375, -0.01), (1.2, -0.355, -0.04), (1.5, -0.305, -0.06),
                (1.75, -0.225, -0.055), (1.92, -0.125, -0.04), (2.0, -0.07, -0.03)]
        g = L.fin(slab, (0, 0, 0.0), (0, 1, 0), (s, 0, 0), 0.07, min_t=0.3)
        M.add(([dih(v) for v in g[0]], g[1]), lambda c, n: (GREY if n.z < -0.3 else (DARK if hsh(int(c.x * 9), int(c.y * 14), 7) > 0.86 else WHITE)), recalc=False, w=w_wing)
        up = V((0, 0, 1))
        # secundarias
        for i in range(9):
            X = 0.26 + i * 0.092
            a = D(3 + i * 2.2)
            cols = [WHITE, DARK if i % 2 == 0 else WHITE2, WHITE if i % 2 == 0 else DARK]
            for geo, col in feather(V((s * X, -0.07, -0.006 + 0.006 * (i % 2))), V((s * math.sin(a), math.cos(a), 0)), 0.50 - 0.006 * i, 0.125, up, cols):
                wadd(geo, col)
        # primarias (dedos), pontas congeladas nas de fora
        for i in range(10):
            f = i / 9
            X = 1.06 + i * 0.074
            a = D(9 + (f ** 1.15) * 74)
            ln = 0.50 - 0.11 * f
            frozen = i >= 5
            cols = [WHITE, DARK if i % 2 else WHITE2, (ICE if i % 2 else ICE2) if frozen else (WHITE if i % 2 else DARK)]
            parts = feather(V((s * X, -0.085 - 0.02 * f, -0.012 + 0.006 * (i % 2))), V((s * math.sin(a), math.cos(a), 0)), ln, 0.118 - 0.03 * f, up, cols)
            for j, (geo, col) in enumerate(parts):
                wadd(geo, col, "glow" if (frozen and j == 2) else "default")
        # coberteiras grandes e medias (camadas por cima)
        for i in range(13):
            X = 0.24 + i * 0.125
            f = i / 12
            yr = pl(X, [(0.2, -0.10), (0.9, -0.2), (1.5, -0.2), (1.8, -0.14)])
            a = D(4 + f * 40)
            cols = [WHITE, DARK if rnd.random() < 0.45 else WHITE2]
            for geo, col in feather(V((s * X, yr, 0.024)), V((s * math.sin(a), math.cos(a), 0)), 0.21 - 0.05 * f, 0.15, up, cols, th=0.018, segs=(0, 0.6, 1.0), wprof=(0.7, 1.0, 0.3)):
                wadd(geo, col)
        for i in range(11):
            X = 0.30 + i * 0.14
            f = i / 10
            yr = pl(X, [(0.2, -0.2), (0.9, -0.31), (1.5, -0.27), (1.8, -0.18)])
            a = D(4 + f * 36)
            cols = [WHITE, DARK if rnd.random() < 0.3 else WHITE]
            for geo, col in feather(V((s * X, yr, 0.036)), V((s * math.sin(a), math.cos(a), 0)), 0.16 - 0.04 * f, 0.16, up, cols, th=0.018, segs=(0, 0.6, 1.0), wprof=(0.7, 1.0, 0.3)):
                wadd(geo, col)
        # cristais de gelo: punho (cluster grande), bordo de ataque e ombro
        def wcrystal(p, d, hgt, r, col, seed):
            p, d = V(p), V(d).normalized()
            g = L.tube([p - d * hgt * 0.15, p + d * hgt * 0.62, p + d * hgt], [r * 0.8, r, 0.0], n=5, up=V((0, 1, 0)), phase=seed * 37)
            pp = dih(p)
            M.add(([dih(v) for v in g[0]], g[1]), col, mat="glow", w=w_wing(pp) if True else None)
        for j, (dx, dy, dz, hgt, r) in enumerate([(0.0, -1, 0.45, 0.26, 0.05), (0.09, -0.8, 0.8, 0.19, 0.04), (-0.1, -0.9, 0.6, 0.17, 0.038), (0.03, -0.3, 1, 0.15, 0.036), (-0.17, -0.7, 0.5, 0.11, 0.03)]):
            wcrystal((s * (0.92 + dx), -0.34, 0.02), (s * dx * 2, dy, dz), hgt, r, (ICE, ICE2, ICE3, ICE2, ICE)[j], j)
        for j, X in enumerate((0.42, 0.62, 1.22, 1.45, 1.66, 1.84)):
            yl = pl(X, [(0.3, -0.25), (0.6, -0.31), (0.9, -0.37), (1.2, -0.35), (1.5, -0.30), (1.75, -0.22), (1.92, -0.12)])
            wcrystal((s * X, yl + 0.02, 0.01), (s * 0.15, -0.8, 0.7), 0.09 + 0.03 * (j % 2), 0.026, ICE2 if j % 2 else ICE, j + 7)
        wcrystal((s * 0.30, -0.16, 0.05), (s * 0.3, -0.2, 1), 0.13, 0.034, ICE, 15)
        wcrystal((s * 0.38, -0.08, 0.05), (s * 0.5, 0.2, 1), 0.09, 0.028, ICE3, 16)
    # ---------------- cauda em leque
    for i in range(7):
        a = D(-39 + i * 13)
        cols = [WHITE, DARK, WHITE] if i % 2 == 0 else [WHITE, WHITE2, DARK]
        for geo, col in feather(V((0.05 * math.sin(a), 0.46, -0.05 + 0.006 * (i % 2))), V((math.sin(a), math.cos(a), -0.06)), 0.40 - 0.03 * abs(i - 3) / 3, 0.135, V((0, 0, 1)), cols, th=0.016):
            M.add(geo, col, w=w_tail)
    # ---------------- pernas emplumadas + garras
    for s in (1, -1):
        FOOT = {4: 1.0} if s < 0 else {7: 1.0}
        hip, ank = V((s * 0.125, 0.13, -0.26)), V((s * 0.125, 0.19, -0.385))
        M.add(L.tube([hip + V((0, -0.03, 0.08)), hip, ank], [0.085, 0.10, 0.058], n=6, up=V((0, 1, 0))), lambda c, n: WHITE if hsh(int(c.x * 30), int(c.z * 30)) > 0.2 else GREY,
              w=lambda p, FOOT=FOOT: {0: 1 - smooth((-0.27 - p.z) / 0.08), list(FOOT)[0]: smooth((-0.27 - p.z) / 0.08)})
        # tufo de penas da perna
        for k in range(4):
            a = D(k * 90 + 45)
            d = V((math.cos(a) * 0.35, math.sin(a) * 0.35, -1))
            M.add(L.tooth(ank + V((math.cos(a) * 0.04, math.sin(a) * 0.04, 0.03)), ank + V((math.cos(a) * 0.07, math.sin(a) * 0.07, -0.035)), V((-math.sin(a), math.cos(a), 0)), 0.06, 0.02), WHITE2, w=FOOT)
        for k, (ang, ln) in enumerate([(-38, 0.10), (0, 0.115), (38, 0.10), (180, 0.075)]):
            a = D(ang)
            d = V((math.sin(a), -math.cos(a), 0))
            t0 = ank + V((0, 0, -0.012))
            t1 = t0 + d * ln + V((0, 0, -0.022))
            M.add(L.tube([t0, t1], [0.026, 0.021], n=5, up=V((0, 0, 1))), "#cfc7b2", w=FOOT)
            M.add(L.tube([t1 - d * 0.01, t1 + d * 0.045 + V((0, 0, -0.012)), t1 + d * 0.07 + V((0, 0, -0.06))], [0.02, 0.015, 0.0], n=4, up=V((0, 0, 1))), "#121216", w=FOOT)
    return M

BUILDERS = {"jamanta": jamanta, "megalodon": megalodon, "coruja": coruja, "barracuda": barracuda, "narval": narval, "orca": orca, "fantasma": fantasma}

# ====================================================================== principal
def sheet(M, path, scale=1.0, pose=None):
    """Folha de conferencia de UM modelo: lado, 3/4 de frente, de cima, 3/4 de tras."""
    H.clear_scene()
    objs = M.build(scale=scale, pose=pose)
    L.setup_render()
    pts = [o.matrix_world @ V(c) for o in objs for c in o.bound_box]
    mn = V([min(p[i] for p in pts) for i in range(3)]); mx = V([max(p[i] for p in pts) for i in range(3)])
    ctr = (mn + mx) / 2
    size = max(mx - mn)
    views = [(8, -90), (18, -142), (75, -90.01), (22, -38), (-25, -120), (10, 180)]
    for i, (el, az) in enumerate(views):
        L.render(path.replace(".png", f"_{i}.png"), ctr, size * 2.6, el, az, size=(1400, 900), lens=70)


def bone_pivots(base):
    return L.find_ref_bone_pos(base)

def test_pose(bid):
    """Pose de teste (prova que a malha acompanha os ossos do base): devolve {osso: Matrix} no espaco da malha."""
    if bid == "jamanta":
        pv = bone_pivots("Manta")
        return {"wing_r": L.rot_axis(32, (1, 0, 0), pv["wing_r"]), "wing_l": L.rot_axis(-32, (1, 0, 0), pv["wing_l"])}
    if bid == "coruja":
        pv = bone_pivots("Albatross")
        wl = L.rot_axis(-28, (0, 1, 0), pv["wing_l"]); wr = L.rot_axis(28, (0, 1, 0), pv["wing_r"])
        hd = L.rot_axis(28, (0, 0, 1), pv["head"])
        return {"wing_l": wl, "wing_r": wr,
                "wing2_l": wl @ L.rot_axis(-24, (0, 1, 0), pv["wing2_l"]), "wing2_r": wr @ L.rot_axis(24, (0, 1, 0), pv["wing2_r"]),
                "head": hd, "beak": hd @ L.rot_axis(-22, (1, 0, 0), pv["beak"]),
                "tail": L.rot_axis(-18, (1, 0, 0), pv["tail"]),
                "foot_l": L.rot_axis(25, (1, 0, 0), pv["foot_l"]), "foot_r": L.rot_axis(25, (1, 0, 0), pv["foot_r"])}
    base = BUILDERS_BASE[bid]
    pv = bone_pivots(base)
    return {"Bone.001": L.rot_axis(28, (0, 0, 1), pv["Bone.001"])}

BUILDERS_BASE = {"megalodon": "BlueShark", "orca": "BlueShark", "barracuda": "Tuna", "narval": "GoblinShark", "fantasma": "GoblinShark"}

def stack(out, files, cols=1):
    """Junta imagens (pixels do Blender, sem depender de PIL)."""
    import numpy as np
    ims = []
    for f in files:
        im = bpy.data.images.load(f)
        w, h = im.size
        a = np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4)
        ims.append(a)
        bpy.data.images.remove(im)
    rows = []
    for r in range(0, len(ims), cols):
        row = ims[r:r + cols]
        while len(row) < cols:
            row.append(np.zeros_like(ims[0]))
        rows.append(np.concatenate(row, axis=1))
    full = np.concatenate(list(reversed(rows)), axis=0)   # linha 0 em cima
    h, w = full.shape[:2]
    im = bpy.data.images.new("_stack", w, h, alpha=True)
    im.pixels = full.ravel()
    im.filepath_raw = out
    im.file_format = 'PNG'
    sc = bpy.context.scene
    old = sc.view_settings.view_transform
    sc.view_settings.view_transform = 'Standard'
    im.save()
    bpy.data.images.remove(im)
    for f in files:
        os.remove(f)
    print("[v2] previa final:", out)

def make_previews(built):
    os.makedirs(PREV, exist_ok=True)
    tmp = lambda n: os.path.join(PREV, f"_tmp_{n}.png")
    # ---------- chefes na escala final proposta, com humano de 1,8 m
    bosses = [b for b in ("coruja", "megalodon", "jamanta") if b in built]
    if len(bosses) == 3:
        H.clear_scene()
        lay = {"coruja": ((-17.0, 0, 4.0), 90), "megalodon": ((0.0, 0, 3.4), 0), "jamanta": ((27.0, 0, 2.2), 0)}
        for b in bosses:
            M = built[b]
            sc = INFO[b][2] * (INFO[b][1] or 1.0)
            objs = M.build(scale=sc, suffix="_pv")
            loc, rz = lay[b]
            L.place(objs, loc, 1.0, (0, 0, rz))
        for x in (-17.0, -8.5, 16.5):
            L.human((x, -3.0 if x > -10 else -1.2, 0.0), facing=0)
        # chao de referencia (grade de 1 m nao; so um plano escuro)
        bpy.ops.mesh.primitive_plane_add(size=400, location=(8, 0, 0))
        pl_ = bpy.context.active_object
        m = bpy.data.materials.new("_floor"); m.diffuse_color = (0.05, 0.11, 0.17, 1); pl_.data.materials.append(m)
        H.set_color(pl_, "#16324a")
        L.setup_render()
        L.render(tmp("b0"), (11.0, 0, 2.5), 74, 24, -72, size=(2000, 900), lens=42)
        L.render(tmp("b1"), (10.5, 0, 3.0), 200, 4, -90, size=(2000, 520), lens=50, ortho=65)
        L.render(tmp("b2"), (10.5, 0, 0), 200, 89.9, -90, size=(2000, 900), lens=50, ortho=65)
        stack(os.path.join(PREV, "bosses_v2.png"), [tmp("b0"), tmp("b1"), tmp("b2")])
    minis = [b for b in ("barracuda", "narval", "orca", "fantasma") if b in built]
    if len(minis) == 4:
        H.clear_scene()
        for i, b in enumerate(minis):
            M = built[b]
            sc = INFO[b][2] * (INFO[b][1] or 1.0)
            objs = M.build(scale=sc, suffix="_pv")
            L.place(objs, (0.3 if b != "orca" else 0.0, i * 2.6, 1.3))
        L.human((-3.0, 3.9, 0.0), facing=90)
        bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 4, 0))
        H.set_color(bpy.context.active_object, "#16324a")
        L.setup_render()
        L.render(tmp("m0"), (0.2, 3.9, 1.1), 15.5, 30, -128, size=(2000, 1000), lens=45)
        # perfil de cada um (lado a lado, ortografico)
        H.clear_scene()
        for i, b in enumerate(minis):
            M = built[b]
            sc = INFO[b][2] * (INFO[b][1] or 1.0)
            objs = M.build(scale=sc, suffix="_pv2")
            L.place(objs, ((i % 2) * 4.6, 0, -(i // 2) * 1.9))
        hm = L.human((-2.55, 0, -2.8), facing=0)
        L.setup_render()
        L.render(tmp("m1"), (2.0, 0, -1.0), 100, 0, -90, size=(2000, 880), lens=50, ortho=10.2)
        stack(os.path.join(PREV, "minis_v2.png"), [tmp("m0"), tmp("m1")])
    # ---------- teste de deformacao: cada modelo com um osso girado (pesos exportados)
    files = []
    for b, (el, az, dist) in {"megalodon": (80, -90.01, 2.3), "jamanta": (12, 180, 2.0), "coruja": (10, -90, 2.0),
                              "barracuda": (80, -90.01, 2.3), "narval": (80, -90.01, 2.3), "orca": (80, -90.01, 2.3), "fantasma": (80, -90.01, 2.3)}.items():
        if b not in built:
            continue
        H.clear_scene()
        objs = built[b].build(scale=1.0, pose=test_pose(b), suffix="_pose")
        L.setup_render()
        pts = [o.matrix_world @ V(c) for o in objs for c in o.bound_box]
        mn = V([min(p[i] for p in pts) for i in range(3)]); mx = V([max(p[i] for p in pts) for i in range(3)])
        L.render(tmp("d_" + b), (mn + mx) / 2, max(mx - mn) * dist, el, az, size=(1000, 560), lens=60)
        files.append(tmp("d_" + b))
    if files:
        stack(os.path.join(PREV, "deform_v2.png"), files, cols=2)

if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    def opt(name):
        if name in args:
            i = args.index(name); v = args[i + 1]; del args[i:i + 2]; return v
        return None
    sheet_path = opt("--sheet")
    export = "--no-export" not in args
    previews = "--previews" in args
    ids = [a for a in args if not a.startswith("--")] or list(BUILDERS)
    built = {}
    for bid in ids:
        H.clear_scene()
        M = BUILDERS[bid]()
        fname, lf, final, budget = INFO[bid]
        nt = M.ntris()
        print(f"[v2] {bid}: {nt} triangulos (orcamento {budget})", {k: len(v) for k, v in M.tris.items()}, "flips", Model.flips)
        assert nt <= budget, f"{bid} estourou o orcamento: {nt}"
        if export:
            M.export(os.path.join(MODELS, fname + ".htfm"), lf)
        built[bid] = M
        if sheet_path:
            sheet(M, sheet_path.replace(".png", f"_{bid}.png"))
    if previews:
        make_previews(built)
