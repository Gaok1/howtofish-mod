"""Peixe-na-Garrafa (Cemiterio de Navios, se debate). Base do jogo: Bluegill (2 ossos: cabeca e rabo).
Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/peixe_garrafa.py
Saidas: assets/models/fish_peixe_garrafa.htfm, fish_peixe_garrafa_drip.htfm, build/previews/peixes/peixe_garrafa.png
        (folha oficial: o vidro sai opaco) e peixe_garrafa_dentro.png (o mesmo, com o vidro transparente).

Uma garrafa de rum verde, deitada, com rolha, e um peixe-sol (Lepomis, o "bluegill" do jogo) preso dentro. A garrafa
ocupa o mesmo trecho em X do Bluegill (gargalo onde fica a cabeca, fundo onde fica a cauda). Os pesos do vidro sao
amaciados depois da exportacao (garrafa_firme): a garrafa quase nao dobra e o peixe sacode o rabo la dentro.
O peixe olha para a rolha.
Drip: navio na garrafa. O peixe vira o casco, com mastro, duas velas, bandeira pirata e tricornio de capitao,
boiando num mar de massa azul no fundo de uma garrafa mais bojuda.

O que faz um peixe-sol ser peixe-sol, e foi modelado aqui:
1. Corpo alto e achatado de lado, quase um disco (altura ~metade do comprimento); testa ingreme.
2. Boca pequena na ponta, um pouco virada para cima.
3. A "orelha": aba preta no canto de tras do operculo, o traco mais forte da especie.
4. Dorsal continua: a parte da frente baixa e serrilhada (espinhos), a de tras mais alta e redonda; anal espelhando
   a dorsal mole embaixo.
5. Peitoral comprida e pontuda, apontando para cima e para tras; pelvicas pequenas logo abaixo dela.
6. Peito laranja, bochecha azulada e barras verticais escuras e fracas no flanco.
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import bpy, json, math, tempfile
from mathutils import Vector, Matrix

ID, BASE = "peixe_garrafa", "Bluegill"

# Paleta do jogo (conferida em blender/palette.png).
VIDRO, VIDRO_BRILHO, VIDRO_FUNDO = "#3a7f46", "#8ccd99", "#285831"
ROLHA, ROLHA_TOPO, ROTULO, ROTULO_BORDA = "#bc9271", "#876d51", "#ebe3c1", "#a83939"
COSTAS, FLANCO, BARRA, PEITO, BARRIGA = "#2f3c14", "#768852", "#3b4328", "#f09950", "#ffe8a1"   # costas escuras: contraste no vidro verde
BOCHECHA, ORELHA, BOCA = "#3980a8", "#141414", "#2b100e"
NAD, NAD_RAIO, NAD_BORDA = "#688a57", "#515e37", "#3b4328"
OLHO_IRIS, OLHO_ARO = "#1e1e19", "#54321c"
# drip (navio na garrafa)
MASSA, MASSA_FUNDO, MASSA_ESPUMA = "#3980a8", "#285a79", "#ffffff"
CASCO, CASCO_ESC, CONVES, FRISO = "#795328", "#543a1c", "#bc9971", "#f0bb50"
VELA, VELA_SOMBRA, MASTRO = "#ffefca", "#ebdec1", "#54361c"   # lona creme, nao cinza
CHAPEU, CHAPEU_DEBRUM, BANDEIRA, CAVEIRA = "#1e1e19", "#f0bb50", "#141414", "#eeeeee"

# ---------------------------------------------------------------- helpers (os mesmos do baiacu_mina)
def ring(x, zc, w, up, dn, ang, e=2.0):
    pts = []
    for a in ang:
        r = math.radians(a)
        s, c = math.sin(r), math.cos(r)
        y = w * math.copysign(abs(s) ** (2 / e), s)
        z = zc + (up if c >= 0 else dn) * math.copysign(abs(c) ** (2 / e), c)
        pts.append((x, y, z))
    return pts

def basis(n):
    n = Vector(n).normalized()
    a = Vector((1, 0, 0)) if abs(n.x) < .9 else Vector((0, 0, 1))
    t = (a - n * a.dot(n)).normalized()
    return t, n.cross(t).normalized(), n

def hit(body, x, ang, zc=0.0):
    r = math.radians(ang)
    d = Vector((0, -math.sin(r), -math.cos(r)))
    o = Vector((x, 0, zc)) - d * 2.0
    ok, p, n, _ = body.ray_cast(o, d)
    assert ok, f"sem superficie em x={x} ang={ang}"
    return Vector(p), Vector(n).normalized()

def open_mesh(name, rows, color, caps=(False, True)):
    """Como P.section_mesh, escolhendo quais tampas fechar. Faces: k*len(anel) + i, depois as tampas."""
    bm = P.bmesh.new()
    rings = [[bm.verts.new(p) for p in row] for row in rows]
    for lo, hi in zip(rings, rings[1:]):
        for i in range(len(lo)):
            bm.faces.new((lo[i - 1], lo[i], hi[i], hi[i - 1]))
    if caps[0]:
        bm.faces.new(rings[0])
    if caps[1]:
        bm.faces.new(rings[-1])
    return P._finish(name, bm, color)

def stud(name, p, n, prof, sides, color, spin=0.0, caps=(False, True)):
    t, b, n = basis(n)
    rows = []
    for r, h in prof:
        rr = r if isinstance(r, (tuple, list)) else (r, r)
        rows.append([p + t * rr[0] * math.cos(a + spin) + b * rr[1] * math.sin(a + spin) + n * h
                     for a in P.angles(sides)])
    return open_mesh(name, rows, color, caps)

def fan(name, rays, nrm, hb, ht, color, pleat=0.0):
    """Nadadeira em leque: rays = [(base, ponta)]. Cada raio vira 4 pontos (base e ponta dos dois lados); a base
    fica dentro do corpo e nao ganha face. Faces k*3 + (0 lado+, 1 borda, 2 lado-), depois as duas tampas
    (bordo de ataque e de fuga)."""
    nrm = Vector(nrm).normalized()
    bm = P.bmesh.new()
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

def fin_color(base, ray, edge, nr):
    def f(c, n, face):
        k, i = divmod(face.index, 3)
        if face.index >= 3 * (nr - 1) or i == 1:
            return edge
        return base if k % 2 else ray
    return f

def tris(objs):
    return sum(len(pl.vertices) - 2 for o in objs for pl in o.data.polygons)

# ---------------------------------------------------------------- garrafa
GARRAFA = [   # x, raio externo. Fundo com o "pe" empurrado para dentro, ombro curto, gargalo comprido e colar.
    (.182, .036), (.193, .064), (.181, .078), (-.010, .078),            # cilindro reto: um anel so basta
    (-.036, .067), (-.058, .043), (-.076, .026), (-.150, .022), (-.152, .027), (-.168, .027),
]
LADOS = 8

def garrafa(barriga=1.0):
    """barriga: engorda o corpo da garrafa (o gargalo fica igual). O drip usa uma garrafa mais larga."""
    rows = []
    for x, r in GARRAFA:
        r = r * (1 + (barriga - 1) * max(0.0, min(1.0, (r - .026) / (.078 - .026))))
        rows.append([(x, r * math.sin(a), r * math.cos(a)) for a in P.angles(LADOS)])
    corpo = range(2, 4)                      # faixa do cilindro e do comeco do ombro, onde corre o reflexo
    def cor(c, n, f):
        k, i = divmod(f.index, LADOS)
        if f.index >= LADOS * (len(GARRAFA) - 1):
            return VIDRO_FUNDO
        if k < 2:
            return VIDRO_FUNDO
        if k in corpo and i in (1, 7):      # reflexo dos dois lados, no alto
            return VIDRO_BRILHO
        return VIDRO
    return open_mesh("garrafa", rows, cor, caps=(True, True))

def rolha():
    pts = [(-.148, 0, 0), (-.184, 0, 0), (-.199, 0, 0)]
    cork = P.tube("rolha", pts, [.0195, .021, .0195], 6,
                  lambda c, n, f: ROLHA_TOPO if f.index >= 12 or (f.index // 6) == 1 and f.index % 2 else ROLHA)
    # o gargalo vai ate -.168; a rolha entra nele e sobra uns 3 cm para fora
    # rotulo de gargalo: cinta de papel creme com a borda vermelha
    rows = [[(x, r * math.sin(a), r * math.cos(a)) for a in P.angles(LADOS)]
            for x, r in [(-.140, .0242), (-.133, .0242), (-.110, .0242)]]
    cinta = open_mesh("rotulo", rows, lambda c, n, f: ROTULO_BORDA if f.index < LADOS else ROTULO, caps=(False, False))
    return [cork, cinta]

# ---------------------------------------------------------------- peixe-sol
ANG = [0, 40, 80, 120, 180, -120, -80, -40]
NA = len(ANG)
PEIXE = [   # x, centro z, meia largura, cima, baixo (dentro da garrafa: raio interno ~.074)
    (-.036, .002, .003, .005, .004),     # boca
    (-.028, .003, .009, .014, .011),
    (-.012, .004, .014, .031, .025),     # testa ingreme
    (.010, .004, .016, .042, .036),      # olho / fim do operculo
    (.036, .003, .017, .045, .040),
    (.064, .003, .015, .041, .038),
    (.090, .003, .012, .030, .028),
    (.110, .003, .007, .016, .015),
    (.124, .003, .004, .010, .009),      # pedunculo
]
EYE_X, EYE_Z, EYE_R = -.004, .016, .0085

def pele_peixe(c, n, f):
    k, i = divmod(f.index, NA)
    if f.index >= NA * (len(PEIXE) - 1):
        return BOCA if c.x < 0 else FLANCO
    m = (abs(ANG[i - 1]) + abs(ANG[i])) / 2
    if k == 0:
        return BOCA if 40 < m < 140 else FLANCO
    if m < 40:
        return COSTAS
    if m > 120:
        return PEITO if 2 <= k <= 4 else BARRIGA
    if k == 2 and m > 80:
        return BOCHECHA                      # bochecha azulada, embaixo do olho
    if m > 80 and k in (3, 4):
        return PEITO
    return BARRA if k in (4, 6) else FLANCO

def peixe():
    rows = [ring(x, zc, w, up, dn, ANG) for x, zc, w, up, dn in PEIXE]
    body = P.section_mesh("peixe", rows, pele_peixe)
    pecas = [body]
    # olhos escuros de conta, como os peixes do jogo
    eye = P.eye(body, EYE_X, EYE_Z, EYE_R, iris=OLHO_IRIS, white=OLHO_IRIS, rim=OLHO_ARO, look=(.2, .1))
    for o in eye[1::2]:
        P.H.set_color(o, "#ffffff")
    pecas += eye
    # orelha: aba preta no canto de tras do operculo
    for s in (-1, 1):
        p, n = hit(body, .017, s * 70)
        m = p + Vector((.011, 0, -.002)) + n * .0025
        q = p + Vector((.021, 0, -.004)) + n * .003
        pecas.append(P.tube("orelha", [p - n * .002, m, q], [(.0035, .0070), (.0040, .0095), (.0020, .0040)], 4,
                            ORELHA))
    # dorsal: espinhos serrilhados na frente, parte mole alta e redonda atras
    alt = [.010, .015, .008, .016, .021, .025, .022, .008]
    rays = []
    for j, h in enumerate(alt):
        x = .006 + j * .0125
        p, n = hit(body, x, 0)
        rays.append((p - n * .004, p + Vector((.008 + .005 * (j > 3), 0, h))))
    col = fin_color(NAD, NAD_RAIO, NAD_BORDA, len(rays))
    pecas.append(fan("dorsal", rays, (0, 1, 0), .004, .0012, col, pleat=.0012))
    # anal: espelha a dorsal mole, com dois espinhos curtos na frente
    alt = [.008, .018, .022, .017, .007]
    rays = []
    for j, h in enumerate(alt):
        x = .052 + j * .0125
        p, n = hit(body, x, 180)
        rays.append((p - n * .004, p + Vector((.008, 0, -h))))
    pecas.append(fan("anal", rays, (0, 1, 0), .004, .0012, fin_color(NAD, NAD_RAIO, NAD_BORDA, len(rays)), pleat=.0012))
    # caudal: levemente furcada, lobos redondos
    tips = [(.160, .036), (.157, .020), (.148, .003), (.157, -.014), (.160, -.030)]
    rays = []
    for j, (tx, tz) in enumerate(tips):
        zb = .009 - .018 * j / (len(tips) - 1)
        rays.append(((.119, 0, .003 + zb), (tx, 0, tz)))
    pecas.append(fan("caudal", rays, (0, 1, 0), .004, .0012, fin_color(NAD, NAD_RAIO, NAD_BORDA, len(rays)), pleat=.0015))
    # peitorais compridas e pontudas, para cima e para tras; pelvicas pequenas embaixo
    for s in (-1, 1):
        p0, n0 = hit(body, .030, s * 100)
        p1, n1 = hit(body, .034, s * 112)
        rays = [(p0 - n0 * .002, p0 + Vector((.040, s * .006, .016))),
                (p1.lerp(p0, .5) - n0 * .002, p0 + Vector((.050, s * .007, .010))),
                (p1 - n1 * .002, p1 + Vector((.030, s * .006, .002)))]
        pecas.append(fan("peitoral", rays, Vector((0, s, 0)), .002, .0010,
                         fin_color("#a5be72", NAD, NAD, 3), pleat=.001))
    return body, pecas

# ---------------------------------------------------------------- drip: navio na garrafa
# O peixe vira o navio: boia no mar de massa azul do fundo da garrafa, leva mastro e velas nas costas e usa o tricornio
# de capitao. A garrafa do drip e mais larga (como as de navio-na-garrafa), para caber o mastro.
BARRIGA_DRIP = 1.16
ESC, PIVO, LUGAR = .72, Vector((.060, 0, .004)), Vector((.074, 0, -.030))

def lona(name, grade, nrm, h, color):
    """Vela com espessura: grade = linhas x colunas de pontos (ja com o bojo). Faces da frente primeiro
    (linha a linha), depois as de tras, depois a borda."""
    nrm = Vector(nrm).normalized()
    bm = P.bmesh.new()
    F = [[bm.verts.new(Vector(p) + nrm * h) for p in row] for row in grade]
    B = [[bm.verts.new(Vector(p) - nrm * h) for p in row] for row in grade]
    R, C = len(grade), len(grade[0])
    for M, rev in ((F, False), (B, True)):
        for r in range(R - 1):
            for c in range(C - 1):
                q = (M[r][c], M[r][c + 1], M[r + 1][c + 1], M[r + 1][c])
                bm.faces.new(q[::-1] if rev else q)
    borda = [(r, 0) for r in range(R)] + [(R - 1, c) for c in range(1, C)] + \
            [(r, C - 1) for r in range(R - 2, -1, -1)] + [(0, c) for c in range(C - 2, 0, -1)]
    for (r0, c0), (r1, c1) in zip(borda, borda[1:] + borda[:1]):
        bm.faces.new((F[r0][c0], F[r1][c1], B[r1][c1], B[r0][c0]))
    return P._finish(name, bm, color)

def mar():
    """Massa azul no fundo da garrafa (o mar do navio-na-garrafa): tres ondas ao longo do casco, crista branca.
    Secao: tres pontos na superficie (a onda cruza o casco em diagonal) e o fundo redondo encostado no vidro."""
    rin = .078 * BARRIGA_DRIP * math.cos(math.pi / LADOS) - .004   # parede plana do octogono, nao o vertice
    rows = []
    xs = [-.004, .028, .060, .092, .124, .156, .176]
    for j, x in enumerate(xs):
        crista = j % 2 == 1
        top = -.058 + (.008 if crista else -.003)
        yy = math.sqrt(max(rin ** 2 - (top - .006) ** 2, 0))
        row = [(x, -yy, top - .006), (x, 0, top + (.003 if crista else .007)), (x, yy, top - .006)]
        for a in (45, -45):                    # fundo arredondado, encostado no vidro
            r = math.radians(a)
            row.append((x, rin * math.sin(r), -rin * math.cos(r)))
        rows.append(row)
    def cor(c, n, f):
        if n.z < .3:
            return MASSA_FUNDO
        return MASSA_ESPUMA if c.z > -.054 else MASSA
    return P.section_mesh("mar", rows, cor)

def tricornio(p):
    """Chapeu de tres bicos (bico da frente para a rolha): a aba sobe ate a altura da copa nos tres bicos e fica
    baixa entre eles, que e o que faz o tricornio ler como tricornio e nao como chapeu-coco. Debrum dourado na borda."""
    R, z0 = .021, p.z - .002
    ang = [math.radians(a) for a in range(0, 360, 40)]
    def borda(a):
        return R * (1 + .30 * math.cos(3 * (a - math.pi)))
    def alto(a):                                       # 0 entre os bicos, 1 na ponta de cada bico
        return (borda(a) / R - .7) / .6
    rows = [[(p.x + .45 * R * math.cos(a), p.y + .45 * R * math.sin(a), z0) for a in ang],
            [(p.x + borda(a) * math.cos(a), p.y + borda(a) * math.sin(a), z0 + .004 + .011 * alto(a)) for a in ang],
            [(p.x + .93 * borda(a) * math.cos(a), p.y + .93 * borda(a) * math.sin(a), z0 + .007 + .011 * alto(a))
             for a in ang],
            [(p.x + .50 * R * math.cos(a), p.y + .50 * R * math.sin(a), z0 + .005) for a in ang]]
    # faixa 0: aba por fora (preta); faixa 1: a borda (debrum dourado); faixa 2: aba por dentro (preta)
    aba = open_mesh("aba", rows, lambda c, n, f: CHAPEU_DEBRUM if 9 <= f.index < 18 else CHAPEU, caps=(False, False))
    copa = stud("copa", p + Vector((0, 0, .001)), Vector((0, 0, 1)),
                [(.011, 0), (.010, .010), (.006, .014)], 6, CHAPEU)
    return [aba, copa]

def navio(body):
    """Mastro, vergas, duas velas redondas e a bandeira pirata. (A bujarrona saiu: fina demais, lia como pena.)"""
    pecas = []
    p, n = hit(body, .058, 0, zc=-.03)
    topo = Vector((p.x, 0, .081))
    pecas.append(P.tube("mastro", [p - Vector((0, 0, .012)), topo], [.0038, .0026], 5, MASTRO))
    for z, w in ((.073, .033), (.049, .041), (.023, .047)):
        pecas.append(P.tube("verga", [(p.x - .002, -w, z), (p.x - .002, w, z)], [.0022, .0022], 4, MASTRO))
    for (z0, z1, w0, w1) in ((.071, .051, .031, .039), (.047, .025, .039, .045)):
        grade = []
        for z, w in ((z0, w0), ((z0 + z1) / 2, (w0 + w1) / 2), (z1, w1)):
            bojo = .007 if z not in (z0, z1) else .003
            grade.append([(p.x - .006 - (bojo if abs(y) < 1e-6 else bojo * .3), y, z) for y in (-w, 0, w)])
        pecas.append(lona("vela", grade, (1, 0, 0), .0012,
                          lambda c, nn, f: VELA_SOMBRA if f.index in (1, 3, 5, 7) else VELA))
    # bandeira pirata: preta, com a caveira (um quadradinho branco que atravessa os dois lados)
    pecas.append(P.fin("bandeira", [(0, 0), (.026, -.002), (.024, -.016), (0, -.014)], .0016, BANDEIRA, axis="y"))
    pecas[-1].data.transform(Matrix.Translation(topo + Vector((.002, 0, -.001))))
    pecas.append(P.box("caveira", topo + Vector((.014, 0, -.008)), (.006, .0024, .005), CAVEIRA))
    # vergas e velas braceadas 35 graus (navio bordejando): aparecem de lado e de frente
    giro = Matrix.Translation((p.x, 0, 0)) @ Matrix.Rotation(math.radians(35), 4, 'Z') @ Matrix.Translation((-p.x, 0, 0))
    for o in pecas:
        if o.name.startswith(("verga", "vela")):
            o.data.transform(giro)
    return pecas

def drip_extra(body, pecas):
    """Encolhe o peixe e leva para cima do mar; depois poe o navio e o chapeu."""
    M = Matrix.Translation(LUGAR) @ Matrix.Diagonal((ESC, ESC, ESC, 1)) @ Matrix.Translation(-PIVO)
    for o in pecas:
        o.data.transform(M)
        o.data.update()
    cabeca, _ = hit(body, PIVO.x + (.004 - PIVO.x) * ESC + LUGAR.x - PIVO.x, 0, zc=-.03)
    cabeca = Vector((PIVO.x + (.000 - PIVO.x) * ESC + (LUGAR.x - PIVO.x), 0, cabeca.z))
    hc, _ = hit(body, cabeca.x, 0, zc=-.03)
    return {"navio": navio(body), "chapeu": tricornio(hc), "mar": [mar()]}

# ---------------------------------------------------------------- montagem
# A garrafa nao e de borracha: o vidro (e o mar do drip, que encosta no vidro) segue so FIRME do osso do rabo
# (Bone.001) e o resto do osso da cabeca (Bone, a raiz). O peixe la dentro continua com os pesos inteiros, entao
# quando o Bluegill se debate a garrafa quase nao dobra e o peixinho sacode o rabo dentro dela.
# (Os ossos do peixe sao dois corpos fisicos ligados por HingeJoint; garrafa 100% rigida na cabeca deixaria o
# colisor do rabo saindo do vidro, entao fica um meio-termo.)
FIRME = .35

def garrafa_firme(path, nomes):
    with open(path, encoding="utf-8") as f:
        d = json.load(f)
    for p in d["parts"]:
        if p["name"] not in nomes:
            continue
        bw = p["bw"]
        for i in range(0, len(bw), 8):
            rabo = sum(w for b, w in zip(bw[i:i + 4], bw[i + 4:i + 8]) if b == 1) * FIRME
            bw[i:i + 8] = [0, 1, 0, 0, round(1 - rabo, 4), round(rabo, 4), 0.0, 0.0]
    with open(path, "w", encoding="utf-8") as f:
        json.dump(d, f, separators=(",", ":"))

def montar(drip):
    P.clear()
    vidro = [garrafa(BARRIGA_DRIP if drip else 1.0)]
    grupos = {"rolha": rolha()}
    body, grupos["peixe"] = peixe()
    extra = {}
    if drip:
        grupos.update(drip_extra(body, grupos["peixe"]))
        extra = {ID + "_mar": grupos.pop("mar")}       # parte propria so para os pesos (material default)
    print(f"[{ID}] tris por grupo:", {k: tris(v) for k, v in grupos.items()}, "vidro", tris(vidro),
          {k: tris(v) for k, v in extra.items()})
    fid = ID + ("_drip" if drip else "")
    path = P.export(fid, [o for v in grupos.values() for o in v], BASE, glass=vidro, parts=extra)
    garrafa_firme(path, {fid + "_glass", ID + "_mar"})
    return path

def folha_vidro(ids, out):
    """Mesma folha do P.sheet, mas renderizada no EEVEE com o vidro transparente (a previa do kit sai opaca),
    para conferir o peixe dentro da garrafa. So conferencia: o jogo usa o vidro das vitrines."""
    P.sheet(ids, out=out)
    sc = bpy.context.scene
    g = bpy.data.materials["HTF_Palette"].copy()
    g.name = "vidro_previa"
    g.node_tree.nodes.get("Principled BSDF").inputs["Alpha"].default_value = 0.3
    for o in sc.objects:
        if o.type == 'MESH' and "_glass" in o.name:
            o.data.materials.clear()
            o.data.materials.append(g)
    sc.render.engine = 'BLENDER_EEVEE'
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (0.62, 0.68, 0.72, 1)
    sol = bpy.data.lights.new("sol", 'SUN')
    sol.energy = 2.5
    so = bpy.data.objects.new("sol", sol)
    sc.collection.objects.link(so)
    so.rotation_euler = (0.6, 0.2, 0.4)
    bpy.ops.render.render(write_still=True)
    print(f"[{ID}] folha com vidro transparente: {out}")

def folhas():
    P.sheet([ID])
    folha_vidro([ID], os.path.join(P.PREVIEWS, ID + "_dentro.png"))

montar(False)
montar(True)
folhas()
