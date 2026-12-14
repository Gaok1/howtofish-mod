"""Baiacu-Mina (Cemiterio de Navios, assinatura). Base do jogo: Pufferfish (3 ossos: corpo, cauda e frente).
Uso (da raiz do repo): blender --background --factory-startup --python-exit-code 1 --python blender/peixes/baiacu_mina.py
Saidas: assets/models/fish_baiacu_mina.htfm, fish_baiacu_mina_drip.htfm,
        build/previews/peixes/baiacu_mina.png (normal e drip, sem a mina) e baiacu_mina_inflado.png (a mina armada).

O que faz um baiacu (Tetraodontidae, ex.: Takifugu) ser baiacu, e foi modelado aqui:
1. Bico de quatro dentes: uma placa em cima e outra embaixo, cada uma com a sutura no meio, numa boca pequena
   e oval de labios grossos, na ponta do focinho e abaixo da linha do olho.
2. Olho alto e saltado, quase no alto da cabeca; testa larga e chata entre os olhos (secao quase quadrada em cima).
3. Sem nadadeira pelvica. Peitoral pequena em leque, de base curta e quase vertical, logo atras de uma fenda
   branquial curta (nao tem operculo grande).
4. Dorsal e anal pequenas, arredondadas, espelhadas e bem recuadas, quase no pedunculo.
5. Pedunculo curto e cauda em leque de borda arredondada.
6. Corpo de gota gorda: frente rombuda e alta, afinando rapido atras da dorsal; barriga clara, costas escuras
   com selas, e uma faixa amarelada na divisao (como a do baiacu-pintado).
O tema: costas verde-musgo com cracas, e a faixa da divisao vira a costura rebitada de uma mina naval. Os chifres de
contato (chifres de Hertz) ficam na parte "baiacu_mina_mina", que o C# mostra ao inflar.
"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import plib as P
import bpy, json, math, tempfile
from mathutils import Vector, Matrix

ID, BASE = "baiacu_mina", "Pufferfish"
MINA = ID + "_mina"
INFLAR = 1.5            # escala sugerida da mina armada (ver handoff)

# Paleta do jogo (conferida em blender/palette.png).
MUSGO, SELA, SELA_BORDA = "#768852", "#34452c", "#515e37"
FAIXA, BARRIGA, LABIO, LABIO_DENTRO = "#bcad71", "#e8eac0", "#e8eac0", "#875e51"
DENTE, BOCA = "#ebe3c1", "#221414"
IRIS, ARO_OLHO = "#f0d150", "#f0bb50"
CRACA, CRACA_ESC, CRACA_BORDA, FURO = "#ebe3c1", "#bcad71", "#ffffff", "#2a2222"   # craca creme, nao cinza de porca
ALGA = "#768852"
REBITE, REBITE_TOPO = "#794d28", "#a86b39"
FERRO, FERRO_ESC, CHUMBO, CHUMBO_PONTA = "#433b28", "#2f281d", "#888888", "#cccccc"
NAD, NAD_RAIO, NAD_BORDA = "#8a8552", "#768852", "#515e37"
# drip
BOMBA, BOMBA_MEIO, BRILHO, PAVIO, PAVIO_ESC = "#1e1e19", "#323232", "#cccccc", "#bca371", "#877451"
BOCAL, BOCAL_ARO = "#444444", "#666666"
FAISCA, FAISCA_MEIO, FAISCA_PONTA = "#ffcd00", "#ff8a00", "#fff7a1"

# ---------------------------------------------------------------- helpers deste peixe
# Angulos da secao (0 = topo, positivo para +y). Mais densos na divisao costas/faixa/barriga.
HALF = [0, 22, 45, 66, 88, 110, 128, 150, 180]
ANG = HALF + [-a for a in reversed(HALF[1:-1])]
NA = len(ANG)

def face_mid(i):
    """Angulo medio (absoluto) da face i de um anel (face i vai de ANG[i-1] a ANG[i])."""
    return (abs(ANG[i - 1]) + abs(ANG[i])) / 2

def ring(x, zc, w, up, dn, e=2.0):
    pts = []
    for a in ANG:
        r = math.radians(a)
        s, c = math.sin(r), math.cos(r)
        y = w * math.copysign(abs(s) ** (2 / e), s)
        z = zc + (up if c >= 0 else dn) * math.copysign(abs(c) ** (2 / e), c)
        pts.append((x, y, z))
    return pts

def basis(n):
    n = Vector(n).normalized()
    a = Vector((1, 0, 0)) if abs(n.x) < .9 else Vector((0, 0, 1))
    t = (a - n * a.dot(n)).normalized()      # tangente para o rabo (ou para cima)
    return t, n.cross(t).normalized(), n

def hit(body, x, ang, zc=.012, back=0.0):
    """Ponto e normal da superficie do corpo no anel x, angulo ang (graus, 0 = topo)."""
    r = math.radians(ang)
    d = Vector((back, -math.sin(r), -math.cos(r))).normalized()
    o = Vector((x, 0, zc)) - d * 2.0
    ok, p, n, _ = body.ray_cast(o, d)
    assert ok, f"sem superficie em x={x} ang={ang}"
    return Vector(p), Vector(n).normalized()

def open_mesh(name, rows, color):
    """Como P.section_mesh, mas sem a tampa do primeiro anel (que fica escondida dentro do corpo).
    Faces: k*len(anel) + i por faixa, e a tampa do fim por ultimo."""
    bm = P.bmesh.new()
    rings = [[bm.verts.new(p) for p in row] for row in rows]
    for lo, hi in zip(rings, rings[1:]):
        for i in range(len(lo)):
            bm.faces.new((lo[i - 1], lo[i], hi[i], hi[i - 1]))
    bm.faces.new(rings[-1])
    return P._finish(name, bm, color)

def stud(name, p, n, prof, sides, color, spin=0.0):
    """Peca de revolucao assentada na superficie (sem a tampa de baixo): prof = [(raio, altura na normal)]."""
    t, b, n = basis(n)
    rows = []
    for r, h in prof:
        rr = r if isinstance(r, (tuple, list)) else (r, r)
        rows.append([p + t * rr[0] * math.cos(a + spin) + b * rr[1] * math.sin(a + spin) + n * h
                     for a in P.angles(sides)])
    return open_mesh(name, rows, color)

def fan(name, rays, nrm, hb, ht, color, pleat=0.0, mid=None):
    """Nadadeira em leque: rays = [(base, ponta)] em ordem. Cada raio vira um anel (base e ponta dos dois lados,
    e o meio se mid for dado); a membrana entre raios alterna para fora (pregas) e a cor segue o raio.
    Faces por par de raios k (anel de m pontos): k*m + i; i = 0 e a base (dentro do corpo), i = m//2 a borda."""
    nrm = Vector(nrm).normalized()
    rows = []
    for i, (B, T) in enumerate(rays):
        B, T = Vector(B), Vector(T)
        off = nrm * (pleat if i % 2 else -pleat)
        if mid is None:
            rows.append([B + nrm * hb, T + off + nrm * ht, T + off - nrm * ht, B - nrm * hb])
        else:
            M = B.lerp(T, mid) + off * .6
            hm = (hb + ht) / 2
            T = T + off
            rows.append([B + nrm * hb, M + nrm * hm, T + nrm * ht, T - nrm * ht, M - nrm * hm, B - nrm * hb])
    return P.section_mesh(name, rows, color)

def fin_color(base, ray, edge, nr, m):
    """Membrana e raio alternados (pregas), borda escura; tampas (bordo de ataque e de fuga) na cor da borda."""
    def f(c, n, face):
        k, i = divmod(face.index, m)
        if face.index >= m * (nr - 1) or i == m // 2:
            return edge
        if m == 6 and i in (2, 4):
            return edge if k % 2 else base
        return base if k % 2 else ray
    return f

def tris(objs):
    return sum(len(pl.vertices) - 2 for o in objs for pl in o.data.polygons)

# ---------------------------------------------------------------- corpo
# x, centro z, meia largura, cima, baixo, quadratura (2 = elipse; >2 = testa larga e chata)
PERFIL = [
    (-.288, -.030, .058, .052, .046, 2.0),     # em volta dos labios
    (-.272, -.016, .112, .104, .088, 2.2),
    (-.244, -.004, .162, .160, .136, 2.4),     # testa rombuda
    (-.204,  .006, .199, .202, .172, 2.5),
    (-.152,  .011, .224, .230, .198, 2.5),     # olho
    (-.092,  .013, .238, .244, .214, 2.4),
    (-.022,  .013, .242, .246, .224, 2.3),     # ponto mais alto/largo
    ( .048,  .013, .228, .232, .214, 2.2),
    ( .112,  .013, .196, .200, .186, 2.1),
    ( .166,  .013, .150, .156, .144, 2.0),     # dorsal e anal
    ( .212,  .013, .100, .110, .100, 2.0),
    ( .252,  .013, .062, .076, .068, 2.0),
    ( .287,  .013, .040, .056, .050, 2.0),     # pedunculo
    ( .322,  .013, .030, .048, .042, 2.0),
]
EYE_X, EYE_R = -.160, .038
# Selas escuras do baiacu-pintado: losangos que cruzam o dorso e morrem no flanco. Faixa k -> angulo maximo
# da sela; a ultima face de cada lado usa o tom de borda, para a sela nao terminar em degrau seco.
# Uma sela na nuca, atras dos olhos (o olho fica fora dela), e outra sob a dorsal.
SELAS = {5: 45, 6: 88, 7: 45, 9: 45, 10: 66}

def pele(drip):
    def f(c, n, face):
        k, i = divmod(face.index, NA)
        if face.index >= NA * (len(PERFIL) - 1):          # tampas
            return BOMBA if drip else (LABIO if c.x < 0 else MUSGO)
        m = face_mid(i)
        if drip:
            # bomba de desenho: preta, com o reflexo no alto da frente do domo (longe do olho, sem cruzar o topo)
            if (k, int(m)) in {(1, 33), (1, 55), (2, 33)}:
                return BRILHO
            if (k, int(m)) in {(2, 55), (0, 33), (0, 55), (3, 33)}:
                return BOMBA_MEIO
            return BOMBA
        if m > 128:
            return BARRIGA
        if m > 110:
            return FAIXA
        if k in SELAS and m <= SELAS[k]:
            return SELA if m < SELAS[k] - 22 else SELA_BORDA
        return MUSGO
    return f

def ruido(k, i):
    v = math.sin(k * 12.9898 + i * 78.233) * 43758.5453
    return 2 * (v - math.floor(v)) - 1

def corpo(drip):
    rows = [ring(*r) for r in PERFIL]
    # Facetado irregular de brinquedo (como as malhas do jogo): cada vertice sai ou entra ate 3%, so na direcao
    # radial, entao as divisoes de cor continuam em cima das arestas.
    for k in range(1, len(rows) - 1):
        zc = PERFIL[k][1]
        rows[k] = [(x, y * (1 + .03 * ruido(k, i)), zc + (z - zc) * (1 + .03 * ruido(k, i)))
                   for i, (x, y, z) in enumerate(rows[k])]
    return P.section_mesh("corpo", rows, pele(drip))

def boca(drip):
    """Labios grossos em bico de chaleira (de cima na cor das costas, de baixo na da barriga), abertura oval mais
    larga que alta, e o bico de quatro dentes: uma placa branca em cima e outra embaixo, cada uma com o entalhe
    da sutura no meio, e o escuro da boca entre elas."""
    zc = -.030
    rows = []
    for x, ry, rz in [(-.280, .060, .050), (-.298, .058, .046), (-.312, .050, .038), (-.318, .040, .026),
                      (-.313, .032, .017), (-.296, .028, .013)]:
        rows.append([(x, ry * math.sin(a), zc + rz * math.cos(a)) for a in P.angles(8)])
    def cor(c, n, f):
        k = f.index // 8
        if f.index >= 40 or k >= 3:
            return BOCA
        if drip:
            return BOMBA_MEIO if k < 2 else BOMBA
        return (MUSGO if k < 2 else SELA_BORDA) if c.z > zc + .010 else LABIO
    pecas = [open_mesh("labios", rows, cor)]
    for up in (1, -1):
        st = []
        for a in (-66, -33, 0, 33, 66):
            r = math.radians(a)
            dentro = .52 if a else .70                                    # entalhe da sutura no meio
            xf = -.316 + .005 * (1 - math.cos(r))                         # a ponta do bico avanca no meio
            st.append([(x, .031 * f * math.sin(r), zc + up * .0165 * f * math.cos(r))
                       for x, f in ((xf, 1.0), (xf, dentro), (xf + .014, dentro), (xf + .014, 1.0))])
        pecas.append(P.section_mesh("bico", st, DENTE))
    return pecas

def olhos(body, drip):
    pecas = []
    for s in (-1, 1):
        p, n = hit(body, EYE_X, s * 60)
        # orbita saltada: o olho do baiacu fica numa bossa
        sock = stud("orbita", p, n, [(EYE_R * 1.35, -.012), (EYE_R * 1.25, .008), (EYE_R * 1.06, .016)], 6,
                    BOMBA if drip else MUSGO)
        c = sum((Vector(v.co) for v in sock.data.vertices[-6:]), Vector()) / 6
        pecas.append(sock)
        if drip:   # olho de desenho, olhando para o pavio
            pecas += P.eye(sock, c.x, c.z, EYE_R * 1.1, sides=(s,), look=(.3, 1.0))
        else:      # iris dourada e pupila grande, como no baiacu de verdade
            eye = P.eye(sock, c.x, c.z, EYE_R, sides=(s,), white=IRIS, rim=ARO_OLHO, look=(.2, 0.0))
            P.H.set_color(eye[1], "#ffffff")
            pecas += eye
        # sobrancelha brava: o canto da frente desce sobre o olho
        t, b, nn = basis(n)
        if b.z < 0:
            b = -b
        r = EYE_R * (1.1 if drip else 1.0)
        pts = [c - t * r * 1.20 + b * r * .25 + nn * .014,
               c - t * r * .25 + b * r * .85 + nn * .020,
               c + t * r * 1.05 + b * r * 1.15 + nn * .008]
        pecas.append(P.tube("sobrancelha", pts, [(.013, .010), (.018, .013), (.011, .007)], 4,
                            BOMBA_MEIO if drip else SELA))
    return pecas

def nadadeiras(body, drip):
    base, ray, edge = (BOMBA_MEIO, BOMBA, BOMBA) if drip else (NAD, NAD_RAIO, NAD_BORDA)
    pecas = []
    # caudal: leque de borda arredondada saindo do pedunculo
    rays = []
    for j in range(7):
        t = j / 6
        zb = .036 - .072 * t
        a = math.radians(38 - 76 * t)
        rr = .190 + .014 * math.cos((t - .5) * math.pi)           # borda convexa
        rays.append(((.300, 0, .013 + zb), (.320 + rr * math.cos(a), 0, .013 + rr * math.sin(a))))
    pecas.append(fan("caudal", rays, (0, 1, 0), .011, .003, fin_color(base, ray, edge, 7, 6), pleat=.004, mid=.45))
    # dorsal e anal: pequenas, arredondadas, espelhadas e recuadas
    for up in (1, -1):
        rays = []
        x0 = .150 if up > 0 else .160
        for j in range(5):
            t = j / 4
            xb = x0 + .066 * t
            p, n = hit(body, xb, 0 if up > 0 else 180)
            h = .066 * math.sin(math.pi * (.25 + .68 * t)) + .016
            rays.append((p - n * .012, p + Vector((.040 + .032 * t, 0, up * h))))
        pecas.append(fan("dorsal" if up > 0 else "anal", rays, (0, 1, 0), .010, .003,
                         fin_color(base, ray, edge, 5, 4), pleat=.003))
    # peitorais: leque curto e redondo atras da fenda branquial, aberto para tras e para fora
    for s in (-1, 1):
        rays = []
        for j in range(5):
            t = j / 4
            z = .070 - .075 * t
            ang = math.degrees(math.acos(max(-1, min(1, (z - .013) / .24))))
            p, n = hit(body, -.045, s * ang)
            sw = math.sin(math.pi * t)
            tip = p + Vector((.060 + .022 * sw, s * (.050 + .012 * sw), (.5 - t) * .085))
            rays.append((p - n * .008, tip))
        nrm = Vector((-.55, s * .80, 0)).normalized()
        pecas.append(fan("peitoral", rays, nrm, .007, .003, fin_color(base, ray, edge, 5, 4), pleat=.004))
        # fenda branquial: risco escuro logo na frente da peitoral
        pts = []
        for z in (.085, .040, .000):
            p, n = hit(body, -.064, s * math.degrees(math.acos((z - .013) / .245)))
            pts.append(p - n * .002)
        pecas.append(P.tube("fenda", pts, [(.005, .006)] * 3, 4, BOMBA_MEIO if drip else BOCA))
    return pecas

def cracas(body):
    """Cracas em grupos: cone de placas com a boca larga e escura, borda serrilhada. Alga clara na base."""
    pecas = []
    for x, ang, r in [(-.222, 8, .031), (-.196, -18, .020), (-.238, -6, .015),
                      (-.070, -14, .034), (-.036, -34, .021),
                      (.045, 40, .027)]:
        p, n = hit(body, x, ang)
        prof = [(r * 1.25, -.006), (r * 1.15, r * .10), (r * .62, r * .90), (r * .40, r * .58)]   # vulcao: base larga, boca estreita
        def cor(c, nn, f):
            k, i = divmod(f.index, 5)
            if f.index >= 15:
                return FURO
            if k == 0:
                return ALGA
            if k == 2:
                return CRACA_BORDA if i % 2 else CRACA_ESC
            return CRACA if i % 2 else CRACA_ESC
        pecas.append(stud("craca", p, n, prof, 5, cor, spin=ang * .1 + x * 9))
    return pecas

def rebites(body):
    """Costura de mina: rebites na faixa amarelada da divisao (angulo 119)."""
    pecas = []
    for s in (-1, 1):
        for x in (-.205, -.150, -.095, .010, .068):
            p, n = hit(body, x, s * 119)
            prof = [(.011, -.004), (.008, .008)]
            pecas.append(stud("rebite", p, n, prof, 5,
                              lambda c, nn, f: REBITE_TOPO if f.index >= 5 else REBITE))
    return pecas

def chifres(body, drip):
    """Chifres de contato (Hertz) da mina: colar de ferro e chifre de chumbo de ponta clara.
    Ficam longe dos olhos, da boca e das nadadeiras."""
    pecas = []
    # Nove chifres: topo, coroa da frente (na testa, acima dos olhos), coroa de tras, equador atras da peitoral
    # e dois embaixo na frente. A cara (olhos, boca) e a peitoral ficam livres.
    lugares = [(-.040, 0), (-.180, 30), (-.180, -30), (.080, 38), (.080, -38),
               (.100, 104), (.100, -104), (-.060, 140), (-.060, -140)]
    for x, ang in lugares:
        p, n = hit(body, x, ang)
        # colar de ferro (2 aneis), chifre de chumbo que afina e a ponta clara (o "detonador")
        prof = [(.033, -.010), (.033, .014), (.019, .021), (.015, .078), (.005, .094)]
        def cor(c, nn, f):
            k = f.index // 5
            if f.index >= 20:
                return CHUMBO_PONTA
            if drip:
                return BOMBA_MEIO if k < 2 else (BOMBA if k < 3 else BRILHO)
            if k < 2:
                return FERRO if k == 0 else FERRO_ESC
            return CHUMBO if k < 3 else CHUMBO_PONTA
        pecas.append(stud("chifre", p, n, prof, 5, cor))
    return pecas

def estrela(name, c, raios, plano, color):
    """Estrela de desenho com espessura (contorno concavo), no plano 'xz' ou 'yz'."""
    pts = []
    for j, rr in enumerate(raios):
        a = math.radians(90 + 360 * j / len(raios))
        pts.append((rr * math.cos(a), rr * math.sin(a)))
    o = P.fin(name, pts, .008, color, axis="y")
    m = Matrix.Translation(c) @ (Matrix.Rotation(math.radians(90), 4, 'Z') if plano == "yz" else Matrix())
    o.data.transform(m)
    return o

def bomba(body):
    """Drip: bocal de bomba de desenho no alto das costas, pavio torto e a faisca acesa (glow)."""
    p, n = hit(body, -.060, 0)
    n = Vector((-.20, 0, 1)).normalized()
    bocal = stud("bocal", p, n, [(.066, -.025), (.066, .022), (.074, .028), (.074, .044), (.060, .050),
                                 (.034, .052)], 8,
                 lambda c, nn, f: BOCAL_ARO if 16 <= f.index < 32 else BOCAL)
    top = p + n * .050
    pts = [top + Vector(v) for v in [(0, 0, -.02), (-.004, 0, .045), (.020, 0, .090), (.062, 0, .108),
                                    (.098, 0, .092), (.104, 0, .060)]]
    pavio = P.tube("pavio", pts, [.014, .014, .013, .012, .012, .011], 5,
                   lambda c, nn, f: PAVIO_ESC if (f.index // 5) % 2 else PAVIO)
    tip = pts[-1] + Vector((0, 0, -.004))
    faisca = [estrela("faisca", tip, [.070, .028] * 4, "xz", FAISCA),
              estrela("faisca", tip, [.055, .024] * 4, "yz", FAISCA_MEIO),
              stud("faisca_miolo", tip - Vector((0, .018, 0)), Vector((0, 1, 0)),
                   [(.022, 0), (.022, .036), (.010, .040)], 6, FAISCA_PONTA)]
    return [bocal, pavio], faisca

# ---------------------------------------------------------------- montagem
def montar(drip):
    P.clear()
    body = corpo(drip)
    grupos = {"corpo": [body], "boca": boca(drip), "olhos": olhos(body, drip), "nadadeiras": nadadeiras(body, drip)}
    glow = []
    if drip:
        grupos["bomba"], glow = bomba(body)
    else:
        grupos["cracas"], grupos["rebites"] = cracas(body), rebites(body)
    mina = chifres(body, drip)
    print(f"[{ID}] tris por grupo:", {k: tris(v) for k, v in grupos.items()}, "glow", tris(glow), "mina", tris(mina))
    fid = ID + ("_drip" if drip else "")
    return P.export(fid, [o for v in grupos.values() for o in v], BASE, glow=glow, parts={MINA: mina})

def folhas():
    """Folha oficial sem a mina (o peixe como aparece fisgado) e a folha da mina armada (INFLAR x)."""
    real = P.MODELS
    with tempfile.TemporaryDirectory() as tmp:
        for modo in ("normal", "inflado"):
            d_out = os.path.join(tmp, modo)
            os.makedirs(d_out)
            for suf in ("", "_drip"):
                d = json.load(open(os.path.join(real, f"fish_{ID}{suf}.htfm"), encoding="utf-8"))
                if modo == "normal":
                    d["parts"] = [p for p in d["parts"] if p["name"] != MINA]
                else:
                    for p in d["parts"]:
                        p["v"] = [round(c * INFLAR, 5) for c in p["v"]]
                    d["length"] = round(d["length"] * INFLAR, 4)
                json.dump(d, open(os.path.join(d_out, f"fish_{ID}{suf}.htfm"), "w"))
            P.MODELS = d_out
            nome = ID if modo == "normal" else ID + "_inflado"
            P.sheet([ID], out=os.path.join(P.PREVIEWS, nome + ".png"))
    P.MODELS = real

montar(False)
montar(True)
folhas()
