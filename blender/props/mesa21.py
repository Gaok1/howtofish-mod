"""Mesa de 21 do pirata (jogo no feltro), no casino das tres ilhas do mod.
Uso: blender -b --factory-startup -P blender/props/mesa21.py   -> assets/models/prop_mesa21.htfm (axis="world")
Blender: o jogador fica em +Y, o pirata em -Y, Z para cima, origem no chao (as pernas descem 0,25 m para chao torto).
Partes: mesa (colisor caixa), mostra_jogo (sapato e enfeites: contornadas ao olhar), luz (vela, brilho).
"""
import sys
sys.dont_write_bytecode = True
import bpy, bmesh, math, os
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE)); sys.path.insert(0, HERE)
import htflib as H
from mochila import box, cyl, join, finish

OUT = os.path.join(os.path.dirname(os.path.dirname(HERE)), "assets", "models", "prop_mesa21.htfm")
WOOD, WOOD_D, WOOD_L, IRON, IRON_L = "#8a5a12", "#5a3a10", "#9a6a30", "#323232", "#4a4a52"
FELT, FELT_D, GOLD, GOLD_D = "#1f6a6c", "#174f52", "#f0bb50", "#a88439"
RED, NAVY, CREAM, BONE, BLACK, ROPE = "#a83939", "#2c3f6b", "#f4e2c8", "#ebe3c1", "#222222", "#d8c08a"
TOP = 0.86                       # altura do feltro
A, B, Y0 = 1.02, 0.92, -0.46     # meia elipse: raio em x, em y, e a borda reta do pirata


def dee(k=1.0, n=22, inset=0.0):
    """Contorno em D: reto em -Y (pirata), curvo em +Y (jogadores)."""
    a, b = A * k - inset, B * k - inset
    p = [Vector((a * math.cos(math.pi * i / n), Y0 + inset + b * math.sin(math.pi * i / n), 0)) for i in range(n + 1)]
    return p


def slab(name, pts, z0, z1, color, pts2=None):
    bm = bmesh.new()
    lo = [bm.verts.new((p.x, p.y, z0)) for p in pts]
    hi = [bm.verts.new((p.x, p.y, z1)) for p in (pts2 or pts)]
    n = len(pts)
    bm.faces.new(list(reversed(lo))); bm.faces.new(hi)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((lo[i], lo[j], hi[j], hi[i]))
    return finish(name, bm, color)


def band(name, r0, r1, a0, a1, z, color, n=18, c=(0, Y0)):
    """Faixa chata em arco de elipse sobre o feltro."""
    bm = bmesh.new()
    v = []
    for i in range(n + 1):
        t = math.radians(a0 + (a1 - a0) * i / n)
        v.append([bm.verts.new((c[0] + r[0] * math.cos(t), c[1] + r[1] * math.sin(t), z)) for r in (r0, r1)])
    for i in range(n):
        bm.faces.new((v[i][0], v[i][1], v[i + 1][1], v[i + 1][0]))
    return finish(name, bm, color)


def barrel(x, y):
    p = []
    prof = [(-.25, .205), (.02, .215), (.20, .262), (.40, .280), (.60, .262), (.78, .215)]
    seg = 14
    bm = bmesh.new()
    rings = [[bm.verts.new((x + r * math.cos(2 * math.pi * i / seg), y + r * math.sin(2 * math.pi * i / seg), z)) for i in range(seg)] for z, r in prof]
    for a, b in zip(rings, rings[1:]):
        for i in range(seg):
            bm.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i]))
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    def stave(c, n, f):
        k = int(round(math.atan2(c.y - y, c.x - x) / (2 * math.pi / seg) - .5)) % 3
        return (WOOD, WOOD_L, WOOD_D)[k]
    p.append(finish("barril", bm, stave))
    for z, r in ((.07, .238), (.24, .281), (.56, .281), (.72, .240)):
        p.append(cyl("aro", (x, y, z - .022), (x, y, z + .022), r, IRON_L if z in (.24, .56) else IRON, seg))
    return p


DIG = {"2": ["111", "001", "111", "100", "111"], "1": ["110", "010", "010", "010", "111"]}


def digits(text, M, s, color, depth=.012, name="num"):
    """Numero em blocos no plano XZ local (frente +Y)."""
    out = []
    w = len(text) * 4 - 1
    for k, ch in enumerate(text):
        for r, row in enumerate(DIG[ch]):
            c = 0
            while c < 3:
                if row[c] == "1":
                    e = c
                    while e + 1 < 3 and row[e + 1] == "1":
                        e += 1
                    cx = (k * 4 + (c + e) / 2 + .5) - w / 2
                    o = box(name, (-cx * s, 0, (2 - r) * s), ((e - c + 1) * s, depth, s), color, 0)
                    o.data.transform(M)
                    out.append(o)
                    c = e
                c += 1
    return out


def skull(M, k, color, dark):
    p = [box("cr", (0, 0, .020 * k), (.092 * k, .020, .070 * k), color, .012 * k), box("mx", (0, 0, -.030 * k), (.056 * k, .018, .034 * k), color, .005 * k)]
    for s in (-1, 1):
        p.append(box("olho", (s * .022 * k, .006, .014 * k), (.022 * k, .014, .022 * k), dark, 0))
        p.append(box("osso", (0, -.006, -.010 * k), (.200 * k, .010, .018 * k), color, .003, rot=(0, s * 32, 0)))
        p.append(box("dente", (s * .009 * k, .006, -.036 * k), (.004 * k, .012, .020 * k), dark, 0))
    p.append(box("nariz", (0, .006, -.006 * k), (.010 * k, .014, .012 * k), dark, 0))
    for o in p:
        o.data.transform(M)
    return p


def mesa():
    p = []
    for x in (-.56, .56):
        p += barrel(x, -.06)
    # viga e painel da frente com a bandeira
    p.append(box("viga", (0, -.06, .775), (1.50, .16, .07), WOOD_D, .010))
    for i in range(5):
        p.append(box("tabua", (-.272 + .136 * i, .170, .445), (.128, .034, .60), (WOOD_L, WOOD, WOOD_L, WOOD, WOOD_L)[i], .006))
    for z in (.20, .69):
        p.append(box("trava", (0, .192, z), (.72, .020, .050), WOOD_D, .005))
    p.append(box("bandeira", (0, .196, .445), (.44, .014, .36), BLACK, .004))
    p += skull(Matrix.Translation((0, .210, .500)), 1.25, BONE, BLACK)
    p += digits("21", Matrix.Translation((0, .206, .335)), .020, GOLD)
    # tampo
    p.append(slab("saia", dee(.965), .795, .835, WOOD_D))
    p.append(slab("tampo", dee(1.0), .835, TOP + .018, WOOD))
    # borda de corda grossa na curva
    e = dee(1.0, 30)
    for i in range(30):
        p.append(cyl("corda", (*(e[i].xy), TOP + .016), (*(e[i + 1].xy), TOP + .016), .026, ROPE if i % 2 else "#bc9f6a", 7))
    p.append(box("borda_r", (0, Y0 + .015, TOP + .010), (2.04, .050, .045), WOOD_L, .010))
    for x in (-A + .01, A - .01):
        p.append(cyl("no", (x, Y0 + .012, TOP - .020), (x, Y0 + .012, TOP + .050), .040, GOLD_D, 10))
    return p


Z = TOP + .0205
SHOE = (.577, -.293)
USED = (-.552, -.292)
TRAY = (0, -.372)


def local(x, y, rot, right, up):
    a = math.radians(rot)
    return (x+math.cos(a)*right-math.sin(a)*up, y+math.sin(a)*right+math.cos(a)*up)


def strip(points, width, color, z=Z-.0003):
    """Filete plano contínuo, com as quinas em meia esquadria."""
    bm = bmesh.new()
    v = [Vector(p) for p in points]
    edges = []
    for i,b in enumerate(v):
        a,c = v[i-1],v[(i+1)%len(v)]
        u,w = (b-a).normalized(), (c-b).normalized()
        offset = (u+w).orthogonal()*width/(2*(1+u.dot(w)))
        edges.append([bm.verts.new((*(b+offset*k),z)) for k in (1,-1)])
    for a,b in zip(edges,edges[1:]+edges[:1]):
        bm.faces.new((a[0],a[1],b[1],b[0]))
    ob = finish('filete',bm,color)
    if ob.data.polygons[0].normal.z < 0:
        ob.data.flip_normals()
    return ob


def pista(name, x, y, rot, color):
    # Retângulos chanfrados. Nas laterais, abrir espaço para os fichários e o sapato.
    first = local(x,y,rot,-.09,-.06)
    H.marker(name, (*first,Z), rot)
    cut = .012 if name.endswith('_1') else .074
    corners = [(-.143,-.122),(-.131,-.134),(.143-cut,-.134),(.143,-.134+cut),
               (.143,.122),(.131,.134),(-.143+cut,.134),(-.143,.134-cut)]
    return strip([local(x,y,rot,a,b) for a,b in corners], .0035,color)


def dobro(x,y,rot):
    p = []
    for a,b,c,d in [(-23,-9,-8,9),(-23,9,-8,-9),(3,12,19,12),(19,12,19,0),
                    (19,0,3,0),(3,0,3,-12),(3,-12,19,-12)]:
        cx,cy = local(x,y,rot,(a+c)*.0005,(b+d)*.0005)
        p.append(box('x2',(cx,cy,Z-.0003),(.005+math.hypot(a-c,b-d)*.001,.005,.0003),
                     CREAM,0,rot=(0,0,rot+math.degrees(math.atan2(d-b,c-a)))))
    return p


def feltro():
    p = [slab('feltro',dee(1,32,.055),TOP+.010,Z-.001,lambda c,n,f: FELT if n.z>.5 else FELT_D)]
    for k,w in ((.953,.006),(.941,.003)):
        p.append(band('arco',(A*k,B*k),(A*k+w,B*k+w),6,174,Z-.0003,GOLD,40))
    for i,s in enumerate((1,0,-1)):
        rot = 180 - s*24
        p += [pista(f'cartas_{i}',(.489,0,-.502)[i],(.012,.20,.055)[i],rot,GOLD),
              pista(f'banca_{i}',(.330,0,-.33)[i],(-.245,-.202,-.208)[i],rot,CREAM)]
        x,y = (s*.215,.041) if s else (.024,-.007)
        dx,dy = (s*.304,.094) if s else (-.076,-.007)
        for name,c,r in [('aposta',(x,y),.054),('dobro',(dx,dy),.037)]:
            H.marker(f'{name}_{i}',(*c,Z),rot)
            p.append(band(name,(r-.006,)*2,(r,)*2,0,360,Z-.0003,GOLD,24,c))
        p += dobro(dx,dy,rot)
        p.append(band('interno',(.040,)*2,(.042,)*2,0,360,Z-.0003,CREAM,24,(x,y)))
        a = math.radians(90-46*s)
        x,y = A*math.cos(a),B*math.sin(a)
        angle = 180-39*s
        H.marker(f'ficheiro_{i}',(x*.909,Y0+y*.909,Z),angle)
        H.marker(f'lugar_{i}',(*local(x,Y0+y,angle,0,-.45),0),angle)
    # Dois medalhões de 21 nos espaços entre os três fichários.
    for s in (-1,1):
        x,y = .295*s,.246
        a = -s*18
        base = Matrix.Translation((x,y,Z-.0003)) @ Matrix.Rotation(math.radians(a),4,'Z')
        p += digits("21",base @ Matrix.Rotation(math.pi/2,4,'X'),.011,GOLD,.0003)
        for sign in (-1,1):
            cx,cy = local(x,y,a,.058*sign,0)
            p.append(box("ouro",(cx,cy,Z-.0003),(.014,.014,.0003),CREAM,0,rot=(0,0,a+45)))
        for r in (.058,.065):
            p.append(band("selo",(r+.025,r),(r+.028,r+.003),0,360,Z-.0003,GOLD,24,(x,y)))
    H.marker('pirata',(0,-.70,0))
    H.marker('camera',(0,-.03,Z))
    return p


def jogo():
    p = []
    z = Z
    # Gavetas com piso de veludo e cantoneiras. Frente aberta no sapato.
    for (x,y),shoe in ((SHOE,True),(USED,False)):
        h = .067 if shoe else .028
        p.append(box('base',(x,y,Z+.006),(.125,.158,.014),WOOD_D,.003))
        p.append(box('piso',(x,y,Z+.013),(.104,.141,.004),RED if shoe else FELT_D,0))
        for s in (-1,1):
            p.append(box('lado',(x+s*.056,y,Z+h/2),(.012,.158,h),BLACK,.003))
            p.append(box('friso',(x+s*.056,y,Z+h),(.012,.158,.003),GOLD,0))
            if s<0 or not shoe:
                p.append(box('batente',(x,y+s*.074,Z+h/2),(.102,.01,h),WOOD_D,0))
    x,y = SHOE
    for k in range(7):
        p.append(box('maco',(x,y,Z+.018+.006*k),(.090,.126,.006),CREAM if k%2==0 else '#bc9f88',0))
    p.append(box('tampa',(x,y,Z+.058),(.090,.126,.004),RED,0))
    p.append(strip([(x-.038,y-.055),(x+.038,y-.055),(x+.038,y+.055),(x-.038,y+.055)],.003,GOLD,Z+.0603))
    p.append(box('losango',(x,y,Z+.0605),(.038,.038,.001),GOLD,0,rot=(0,0,45)))
    H.marker('sapato_boca',(x,y,Z+.061))
    H.marker('descarte',(*USED,Z+.015))
    x,y = TRAY
    p.append(box('bandeja',(x,y,Z+.006),(.218,.061,.014),WOOD_D,.004))
    for s in (-1,1):
        p.append(box('trilho',(x,y+s*.028,Z+.016),(.218,.005,.012),GOLD_D,0))
    for i,col in enumerate((BLACK,'#008553',NAVY,RED,CREAM)):
        cx = (i-2)*.042
        h = (.043,.033,.053,.038,.048)[i]
        for j in range(3):
            p.append(cyl('pilha',(cx,y,Z+(.012,h-.017,h-.013)[j]),(cx,y,Z+(h-.017,h-.013,h)[j]),
                         .020,GOLD if j==1 else col,10))
    H.marker('bandeja',(x,y,Z+.053))
    for i,(x,y) in enumerate(((-.83,-.24),(-.79,-.19),(-.85,-.17),(-.81,-.22),(-.76,-.25))):
        p.append(cyl('dobrao',(x,y,z+.009*(i==3)),(x,y,z+.008+.009*(i==3)),.027,GOLD,10))
    tip, up = Vector((.81, -.16, TOP)), Vector((.22, -.10, 1)).normalized()
    p.append(cyl("lamina", tip, tip + up * .15, .004, "#bcc4c8", 4, .016))
    p.append(cyl("guarda", tip + up * .148, tip + up * .160, .030, GOLD, 8))
    p.append(cyl("cabo", tip + up * .160, tip + up * .245, .013, "#54321c", 7, .016))
    p.append(cyl("pomo", tip + up * .243, tip + up * .262, .019, GOLD, 8))
    # garrafa de rum
    gx, gy = .745, -.330
    p += [cyl("garrafa", (gx, gy, z), (gx, gy, z + .135), .042, "#2c4a35", 9), cyl("ombro", (gx, gy, z + .135), (gx, gy, z + .175), .042, "#2c4a35", 9, .015),
          cyl("gargalo", (gx, gy, z + .175), (gx, gy, z + .225), .015, "#2c4a35", 8), cyl("rolha", (gx, gy, z + .225), (gx, gy, z + .243), .012, "#bc8f71", 7),
          cyl("rotulo", (gx, gy, z + .045), (gx, gy, z + .100), .0430, CREAM, 9)]
    # castical de caveira
    sx, sy = -.755, -.300
    p += [box("cv", (sx, sy, z + .042), (.074, .078, .062), BONE, .016), box("cv_m", (sx, sy + .006, z + .010), (.050, .060, .022), BONE, .005)]
    for s in (-1, 1):
        p.append(box("cv_o", (sx + s * .018, sy + .038, z + .042), (.020, .010, .020), BLACK, 0))
    p.append(cyl("vela", (sx, sy, z + .070), (sx, sy, z + .135), .016, CREAM, 8, .014))
    return p


def luz():
    sx, sy = -.755, -.300
    z = TOP + .0225 + .135
    return [cyl("chama", (sx, sy, z + .004), (sx, sy, z + .020), .006, "#ffab00", 6, .011, "glow"), cyl("chama2", (sx, sy, z + .020), (sx, sy, z + .052), .011, "#ffffa1", 6, .001, "glow")]


def build():
    H.clear_scene()
    objs = [join(mesa()+feltro(),'mesa','default','box'),join(jogo(),'mostra_jogo'),join(luz(),'luz','glow')]
    data = H.export_model(OUT,objects=objs,axis='world')
    print({p['name']:len(p['t'])//3 for p in data['parts']})
    assert sum(len(p['t']) for p in data['parts']) <= 18000


if __name__ == '__main__':
    build()
