"""Enguia-Corrente (Cemiterio de Navios, morde). Base do jogo: Eel (3 ossos: cabeca, meio e rabo).
Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/enguia_corrente.py
Saidas: assets/models/fish_enguia_corrente.htfm, fish_enguia_corrente_drip.htfm, build/previews/peixes/enguia_corrente.png

Normal: uma enguia presa numa corrente de ancora enferrujada. A corrente da uma volta inteira em helice no terco da
frente do corpo, apertada (os elos deitados encostam na pele), e a ponta solta pende embaixo da barriga. Os elos sao
elos de verdade: argola alongada de arame, um deitado na pele e o seguinte em pe, encaixados um no outro.

Drip: a enguia VIRA a ancora (no jogo o Gar-drip vira carrinho e o Pike-drip vira bicicleta). O corpo e a haste:
a argola da ancora passa pela boca (ela morde a argola), o cepo atravessa o pescoco e a coroa com os dois bracos e
as patas em ponta de flecha nasce no rabo. A corrente desce da argola. A ideia do brief era "enrolada numa ancora
inteira", mas enrolar exige dobrar o corpo, e os pesos dos ossos vem do Eel reto; aqui o corpo fica no lugar e a
piada vai presa nele, e a silhueta de perfil e a do icone de ancora.

O que faz uma enguia (Anguilla) ser enguia, e foi modelado aqui:
1. Corpo de cobra, rolico na frente e achatado de lado no terco de tras, que vira um remo; a franja e que fecha o
   remo, o corpo afina ate quase sumir na ponta.
2. Cabeca pequena e pontuda, com a mandibula um pouco mais comprida que a maxila; a boca vai ate embaixo do olho.
3. Olho pequeno, perto do focinho, logo acima do canto da boca.
4. Peitoral pequena e redonda logo atras da cabeca, quase na linha do meio do flanco.
5. Dorsal comeca longe, no terco do corpo, e emenda com a caudal e a anal numa franja so que contorna o rabo,
   cada vez mais alta para tras. Sem pelvicas.
6. Costas escuras, barriga amarelada ("enguia amarela"), peitoral clara; a franja e escura e alta no rabo.
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import bpy, bmesh, math
from mathutils import Vector, Matrix

ID, BASE = "enguia_corrente", "Eel"

# Paleta do jogo (conferida em blender/palette.png).
COSTAS, FLANCO, FLANCO_BAIXO, BARRIGA, BOCA = "#3b3b31", "#525143", "#8a8552", "#bcad71", "#1e0a0a"
NAD, NAD_BORDA = "#2f2c1d", "#8a8552"     # franja mais escura que as costas, de margem oliva (no jogo o Eel e preto)
PEITORAL = "#8a8552"                       # a peitoral e clara, contra o flanco escuro
FERRUGEM, FERRUGEM_ESC, FERRUGEM_CLARA, FERRO = "#a85739", "#793e28", "#c3703f", "#54321c"
# drip: ferro da ancora, mais claro que as costas da enguia para nao sumir em cima dela
ANCORA, ANCORA_ESC, ANCORA_CLARA = "#766c61", "#525143", "#888888"

# ---------------------------------------------------------------- helpers
ANG = [0, 52, 104, 154, -154, -104, -52]       # aresta no dorso (onde nasce a franja), barriga chata
NA = len(ANG)

def ring(x, zc, w, up, dn, e=2.0):
    pts = []
    for a in ANG:
        r = math.radians(a)
        s, c = math.sin(r), math.cos(r)
        y = w * math.copysign(abs(s) ** (2 / e), s)
        z = zc + (up if c >= 0 else dn) * math.copysign(abs(c) ** (2 / e), c)
        pts.append((x, y, z))
    return pts

def hit(body, x, ang, zc=.008):
    r = math.radians(ang)
    d = Vector((0, -math.sin(r), -math.cos(r)))
    o = Vector((x, 0, zc)) - d * 2.0
    ok, p, n, _ = body.ray_cast(o, d)
    assert ok, f"sem superficie em x={x} ang={ang}"
    return Vector(p), Vector(n).normalized()

def fan(name, rays, nrm, hb, ht, color, pleat=0.0):
    """Nadadeira em leque/franja: rays = [(base, ponta)]; base dentro do corpo, sem face. Faces k*3 + (0 lado+,
    1 borda, 2 lado-), depois as duas tampas."""
    nrm = Vector(nrm).normalized()
    bm = bmesh.new()
    R = []
    for i, (B, T) in enumerate(rays):
        B, T = Vector(B), Vector(T)
        off = nrm * (pleat if i % 2 else -pleat)
        R.append([bm.verts.new(v) for v in (B + nrm * hb, T + off + nrm * ht, T + off - nrm * ht, B - nrm * hb)])
    for a, b in zip(R, R[1:]):
        bm.faces.new((a[0], a[1], b[1], b[0]))
        bm.faces.new((a[1], a[2], b[2], b[1]))
        bm.faces.new((a[2], a[3], b[3], b[2]))
    bm.faces.new(R[0])
    bm.faces.new(R[-1])
    return P._finish(name, bm, color)

def tris(objs):
    return sum(len(pl.vertices) - 2 for o in objs for pl in o.data.polygons)

# ---------------------------------------------------------------- corpo
PERFIL = [   # x, centro z, meia largura, cima, baixo
    (-.498, .031, .003, .003, .003),     # ponta do focinho
    (-.484, .029, .011, .010, .012),     # mandibula passa um pouco da maxila
    (-.462, .025, .017, .017, .020),     # canto da boca
    (-.434, .021, .022, .024, .026),     # olho
    (-.400, .017, .026, .029, .031),     # abertura branquial / peitoral
    (-.330, .013, .030, .034, .035),
    (-.200, .010, .032, .036, .038),     # a dorsal comeca logo atras
    (-.040, .007, .032, .037, .039),
    (.110, .006, .030, .036, .038),
    (.240, .005, .024, .033, .034),      # o rabo comeca a achatar: vira um remo alto e fino
    (.340, .004, .016, .028, .029),
    (.420, .003, .009, .020, .021),
    (.470, .002, .005, .011, .012),
    (.495, .001, .002, .004, .004),      # ponta: a franja e que fecha o remo
]
EYE_X, EYE_Z, EYE_R = -.452, .036, .0085

def pele(c, n, f):
    k, i = divmod(f.index, NA)
    if f.index >= NA * (len(PERFIL) - 1):
        return COSTAS
    a0, a1 = ANG[i - 1], ANG[i]
    m = 180 if a0 * a1 < 0 and abs(a0) > 90 else (abs(a0) + abs(a1)) / 2    # so a face de baixo cruza o 180
    if m < 52:
        return COSTAS
    if m < 104:
        return FLANCO
    return FLANCO_BAIXO if m < 154 else BARRIGA

def corpo():
    return P.section_mesh("corpo", [ring(*r) for r in PERFIL], pele)

def cabeca(body):
    pecas = []
    # boca: risco escuro do focinho ate embaixo do olho, a mandibula de baixo passando um pouco
    for s in (-1, 1):
        pts = []
        for x in (-.496, -.476, -.458):
            zc = .031 + (x + .498) * (-.25)
            p, n = hit(body, x, s * 100, zc=zc)
            pts.append(p - n * .0012)
        pecas.append(P.tube("boca", pts, [(.0026, .0030), (.0026, .0030), (.0020, .0024)], 4, BOCA))
    # olho pequeno, de conta, perto do focinho
    eye = P.eye(body, EYE_X, EYE_Z, EYE_R, iris="#060814", white="#bcad71", rim="#3b3b31", look=(.3, 0))
    for o in eye[1::2]:
        P.H.set_color(o, "#ffffff")
    pecas += eye
    # peitorais redondas logo atras da abertura branquial
    for s in (-1, 1):
        rays = []
        for j, (dz, L, up) in enumerate([(.008, .020, .010), (.001, .030, .002), (-.007, .022, -.010)]):
            p, n = hit(body, -.396, s * (90 - dz * 900), zc=.017)
            rays.append((p - n * .003, p + Vector((L, s * .013, up))))
        pecas.append(fan("peitoral", rays, Vector((0, s, 0)), .002, .0008,
                         lambda c, nn, f: COSTAS if f.index % 3 == 1 or f.index >= 6 else PEITORAL))
    return pecas

def franja(body):
    """Dorsal + caudal + anal numa franja so que contorna o rabo, cada vez mais alta para tras."""
    rays = []
    for x, h in [(-.170, .004), (-.050, .010), (.100, .015), (.240, .020), (.340, .025), (.420, .029)]:
        p, n = hit(body, x, 0)
        rays.append((p - n * .004, p + Vector((.014, 0, h))))
    rays.append((Vector((.466, 0, .010)), Vector((.500, 0, .030))))     # ponta do remo, arredondada
    rays.append((Vector((.490, 0, .001)), Vector((.534, 0, .001))))
    rays.append((Vector((.466, 0, -.009)), Vector((.500, 0, -.028))))
    for x, h in [(.420, .027), (.340, .023), (.240, .017), (.100, .011), (-.020, .003)]:
        p, n = hit(body, x, 180)
        rays.append((p - n * .004, p + Vector((.012, 0, -h))))
    def cor(c, n, f):
        k, i = divmod(f.index, 3)
        if i == 1 or f.index >= 3 * (len(rays) - 1):
            return NAD_BORDA
        return NAD
    return fan("franja", rays, (0, 1, 0), .003, .0010, cor, pleat=.0014)

# ---------------------------------------------------------------- corrente
ELO_L, ELO_W, ELO_R = .084, .050, .0098          # elos grossos de corrente de ancora (poucos e legiveis)
PASSO = ELO_L - 4 * ELO_R                        # distancia entre centros de elos encaixados

def _finish_open(name, bm, cores, cima):
    """Fecha a malha aberta (elo deitado, sem a face que encosta na pele) garantindo as normais para +cima."""
    bm.normal_update()
    if sum(f.normal.dot(cima) for f in bm.faces) < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    o = P.H.new_obj(name, P.H.mesh_from_bm(name, bm), "default", "none")
    P.H.paint(o, lambda c, n, f: cores[f.index])
    return o

def elo(name, c, t, m, cor_cima, cor, deitado=False):
    """Elo: argola alongada (hexagono de pontas) de arame com secao triangular.
    c: centro, t: eixo comprido, m: normal do plano do elo. A face de cima do arame aponta para +m.
    deitado: o elo encosta na pele e a face de baixo do arame (que ninguem ve) nao e feita."""
    t, m = t.normalized(), m.normalized()
    v = m.cross(t).normalized()
    a, b = ELO_L / 2 - ELO_R, ELO_W / 2 - ELO_R
    loop = [(a, 0), (a * .55, b), (-a * .55, b), (-a, 0), (-a * .55, -b), (a * .55, -b)]
    bm = bmesh.new()
    rings = []
    for j, (u, w) in enumerate(loop):
        pu, pw = loop[j - 1], loop[(j + 1) % 6]
        o = Vector((pw[1] - pu[1], -(pw[0] - pu[0])))        # normal para fora no plano do elo
        if o.dot(Vector((u, w))) < 0:
            o = -o
        o.normalize()
        center = c + t * u + v * w
        out = t * o.x + v * o.y
        rings.append([bm.verts.new(center + (out * math.cos(f) + m * math.sin(f)) * ELO_R)
                      for f in (math.radians(-30), math.radians(90), math.radians(210))])
    cores = []
    for j in range(6):
        lo, hi = rings[j], rings[(j + 1) % 6]
        for k in range(2 if deitado else 3):
            bm.faces.new((lo[k], lo[(k + 1) % 3], hi[(k + 1) % 3], hi[k]))
            cores.append(cor_cima if k == 0 else cor)        # k=0: entre -30 e 90 graus, para fora e para cima
    if deitado:
        return _finish_open(name, bm, cores, m)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    o = P.H.new_obj(name, P.H.mesh_from_bm(name, bm), "default", "none")
    P.H.paint(o, lambda cc, nn, f: cores[f.index])
    return o

def helice(body, x0, voltas, avanco, th0=0.0):
    """Pontos da helice apertada na pele (raio do corpo naquele x + um pouco menos que o arame)."""
    pts = []
    N = 240
    for j in range(N + 1):
        th = th0 + 2 * math.pi * voltas * j / N
        x = x0 + avanco * voltas * j / N
        p, n = hit(body, x, math.degrees(th))
        pts.append((p + n * ELO_R * .55, n))
    return pts

def pendurar(p, d, n, cores, nome="elo_solto"):
    """Ponta solta: n elos pendurados de p, comecando na direcao d e caindo (e arrastando um pouco para tras)."""
    pecas = []
    for j in range(n):
        p1 = p + d * PASSO
        c = (p + p1) / 2
        m = Vector((0, 1, 0)) if j % 2 == 0 else Vector((1, 0, .35)).normalized()
        pecas.append(elo(nome, c, d, m, cores[j % 2], FERRUGEM_ESC))
        p = p1
        d = (d + Vector((.22, 0, -.05))).normalized()
    return pecas, p

def corrente(body, solta=2):
    """Uma volta inteira: comeca embaixo da barriga, sobe por um lado, cruza o dorso, desce pelo outro e volta a
    barriga, de onde a ponta solta pende. Elos alternam deitado (na pele) e em pe."""
    trilha = helice(body, -.350, 1.0, .300, th0=math.pi)
    nos = [trilha[0]]
    for p, n in trilha[1:]:
        if (p - nos[-1][0]).length >= PASSO:
            nos.append((p, n))
    pecas = []
    for i, ((p0, n0), (p1, n1)) in enumerate(zip(nos, nos[1:])):
        t = p1 - p0
        n = (n0 + n1).normalized()
        c = (p0 + p1) / 2
        deitado = i % 2 == 0
        if deitado:          # plano do elo tangente a pele
            m = n
        else:                # em pe: plano do elo contem a normal; sobe metade da largura
            m = t.cross(n).normalized()
            c = c + n * (ELO_W / 2 - ELO_R * 1.6)
        cor = FERRO if i % 5 == 3 else FERRUGEM_ESC
        pecas.append(elo("elo", c, t, m, FERRUGEM_CLARA if i % 3 == 0 else FERRUGEM, cor, deitado=deitado))
    p, n = nos[-1]
    solto, fim = pendurar(p, Vector((.30, 0, -1)).normalized(), solta, (FERRUGEM, FERRUGEM_CLARA))
    return pecas + solto, len(nos) - 1

# ---------------------------------------------------------------- drip: a enguia e a ancora
ARGOLA_C, ARGOLA_R, ARGOLA_A = Vector((-.524, 0, .028)), .030, .0075    # centro, raio, raio do arame
CEPO_X = -.345

def ferro(c, n, f):
    """Ferro fundido: claro onde a luz bate de cima, escuro por baixo."""
    return ANCORA_CLARA if n.z > .55 else (ANCORA_ESC if n.z < -.35 else ANCORA)

def argola():
    """Argola da ancora no plano XZ, passando pela ponta do focinho (a enguia morde a argola)."""
    rows = []
    for j in range(8):
        a = 2 * math.pi * (j + .5) / 8
        cen = ARGOLA_C + Vector((math.cos(a), 0, math.sin(a))) * ARGOLA_R
        out = Vector((math.cos(a), 0, math.sin(a)))
        rows.append([cen + (out * math.cos(b) + Vector((0, 1, 0)) * math.sin(b)) * ARGOLA_A
                     for b in P.angles(4)])
    bm = bmesh.new()
    R = [[bm.verts.new(p) for p in r] for r in rows]
    for j in range(8):
        lo, hi = R[j], R[(j + 1) % 8]
        for k in range(4):
            bm.faces.new((lo[k], lo[(k + 1) % 4], hi[(k + 1) % 4], hi[k]))
    return P._finish("argola", bm, ferro)

def cepo():
    """Cepo: barra que atravessa o pescoco, grossa no meio e fina nas pontas, com uma bola em cada ponta.
    Fica no mesmo plano dos bracos, como no icone de ancora, para ler de perfil."""
    zs = [(-.130, .005), (-.122, .0125), (-.108, .0080), (.012, .0135),
          (.132, .0080), (.146, .0125), (.154, .005)]
    return P.tube("cepo", [(CEPO_X, 0, z) for z, r in zs], [r for z, r in zs], 5, ferro, up=(1, 0, 0))

def bracos():
    """Coroa no rabo e dois bracos curvos que voltam para a cabeca, cada um com a pata em ponta de flecha."""
    pecas = []
    for s in (1, -1):
        pts = [(.474, 0, s * .002), (.468, 0, s * .040), (.448, 0, s * .075), (.416, 0, s * .100),
               (.378, 0, s * .113)]
        pecas.append(P.tube("braco", pts, [.016, .0145, .013, .0115, .010], 5, ferro, up=(0, 1, 0)))
        tip, prev = Vector(pts[-1]), Vector(pts[-2])
        d = (tip - prev).normalized()
        q = Vector((d.z, 0, -d.x)) * s                     # perpendicular no plano XZ, para fora (+s em z)
        if q.z * s < 0:
            q = -q
        pico = tip + d * .050
        contorno = [pico, tip + q * .040 - d * .016, tip + q * .010 - d * .002,
                    tip - q * .010 - d * .002, tip - q * .036 - d * .022]
        pata = P.fin("pata", [(p.x, p.z) for p in contorno], .012,
                     lambda c, n, f: FERRUGEM_ESC if f.index >= 2 and (f.index - 2) in (0, 4) else
                     (ANCORA_CLARA if n.y > .5 or n.y < -.5 else ANCORA_ESC), axis="y")
        pecas.append(pata)
    # coroa: o no onde os bracos se juntam, na ponta do rabo
    pecas.append(P.tube("coroa", [(.458, 0, 0), (.490, 0, 0)], [(.014, .020), (.011, .014)], 6, ferro))
    return pecas

def drip_extra(body):
    pecas = [argola(), cepo()] + bracos()
    # corrente que desce da argola, por baixo
    base = ARGOLA_C + Vector((-.004, 0, -ARGOLA_R))
    solto, _ = pendurar(base + Vector((0, 0, -PASSO / 2 + ELO_R)), Vector((-.15, 0, -1)).normalized(), 2,
                        (FERRUGEM_CLARA, FERRUGEM), "elo_ancora")
    return pecas + solto

# ---------------------------------------------------------------- montagem
def montar(drip):
    P.clear()
    body = corpo()
    grupos = {"corpo": [body], "cabeca": cabeca(body), "franja": [franja(body)]}
    if drip:
        grupos["ancora"] = drip_extra(body)
        n = 0
    else:
        grupos["corrente"], n = corrente(body)
    print(f"[{ID}] tris por grupo:", {k: tris(v) for k, v in grupos.items()}, "elos na volta", n)
    fid = ID + ("_drip" if drip else "")
    return P.export(fid, [o for v in grupos.values() for o in v], BASE)

montar(False)
montar(True)
P.sheet([ID])
