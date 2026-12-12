"""Efeitos das lutas de chefe -> assets/models/fx_*.htfm (axis "world", origem no centro, low poly).

Uso: blender --background --factory-startup --python blender/bosses/fx.py -- [--no-export] [--preview]
Convencao: +Y do Blender = frente (+Z do Unity); +Z do Blender = cima (+Y do Unity).
Tamanhos "unitarios" (raio 1 m) sao escalados em jogo; ver docs/boss_fights.md (tabela de fx).
"""
import bpy, math, os, random, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bosslib as B
from bosslib import Fx, V, D, H, Matrix

# cores (viram o pixel mais proximo da paleta)
RED, RED2 = "#ff3b2f", "#ff8a3c"
YEL, YEL2, WHT = "#ffe45c", "#fff6c8", "#ffffff"
CYA, CYA2, ICE, ICE2 = "#7fe9ff", "#c8f6ff", "#9fd8f2", "#e8fbff"
FOAM, FOAM2, SEA = "#f2fbff", "#bfe6f5", "#5fb3d9"
DARK = "#0c1218"
FIN, FIN2, FIN3 = "#4a5661", "#333d47", "#6b7883"


def ring_marks(f, n, r0, r1, w, color, z=0.0, th=0.03):
    """Tracos radiais apontando para o centro."""
    for i in range(n):
        a = 2 * math.pi * i / n
        c, s = math.cos(a), math.sin(a)
        t = V((-s, c, 0)) * (w / 2)
        p0, p1 = V((c * r0, s * r0, z)), V((c * r1, s * r1, z))
        f.prism([p0 - t * 0.2, p0 + t * 0.2, p1 + t, p1 - t], th, color)


def aviso(name, col, col2, glyph):
    """Circulo de aviso (raio externo 1 m, deitado no chao/agua). Anel + anel interno fino + glifo."""
    f = Fx(name)
    f.quad_strip_ring(0.90, 1.00, 0.0, 0.0, 24, col)
    f.quad_strip_ring(0.90, 1.00, 0.045, 0.045, 24, col)
    f.quad_strip_ring(1.00, 1.00, 0.0, 0.045, 24, col2)
    f.quad_strip_ring(0.90, 0.90, 0.045, 0.0, 24, col2)
    f.quad_strip_ring(0.60, 0.635, 0.02, 0.02, 16, col2)
    if glyph == "impacto":       # 4 setas para dentro (onda de choque / queda)
        for i in range(4):
            m = Matrix.Rotation(D(45 + 90 * i), 4, 'Z')
            f.prism([(0.82, -0.13, 0.02), (0.82, 0.13, 0.02), (0.40, 0.0, 0.02)], 0.03, col, m=m)
        ring_marks(f, 4, 0.66, 0.86, 0.05, col2, z=0.02)
        f.prism([(0.12 * math.cos(D(a)), 0.12 * math.sin(D(a)), 0.02) for a in range(0, 360, 60)], 0.03, col2)
    elif glyph == "raio":        # raio em ziguezague no centro
        zz = [(-0.10, 0.50), (0.16, 0.50), (0.02, 0.10), (0.24, 0.10), (-0.14, -0.52), (-0.02, -0.06), (-0.24, -0.06)]
        f.prism([(x, y, 0.025) for x, y in zz[:4]][::-1], 0.035, col2)
        f.prism([(zz[3][0], zz[3][1], 0.025), (zz[4][0], zz[4][1], 0.025), (zz[5][0], zz[5][1], 0.025)], 0.035, col2)
        f.prism([(zz[5][0], zz[5][1], 0.025), (zz[6][0], zz[6][1], 0.025), (zz[2][0], zz[2][1], 0.025), (zz[3][0], zz[3][1], 0.025)], 0.035, col2)
        ring_marks(f, 8, 0.66, 0.86, 0.06, col, z=0.02)
    elif glyph == "gelo":        # floco: 6 bracos com farpas
        for i in range(6):
            m = Matrix.Rotation(D(60 * i), 4, 'Z')
            f.prism([(0.0, -0.025, 0.02), (0.52, -0.025, 0.02), (0.56, 0.0, 0.02), (0.52, 0.025, 0.02), (0.0, 0.025, 0.02)], 0.03, col2, m=m)
            for sgn in (1, -1):
                f.prism([(0.30, 0.0, 0.02), (0.34, 0.0, 0.02), (0.46, sgn * 0.13, 0.02), (0.42, sgn * 0.13, 0.02)][::sgn], 0.03, col2, m=m)
        ring_marks(f, 12, 0.70, 0.86, 0.045, col, z=0.02)
    return f


def raio():
    """Relampago vertical: 24 m de altura (z -12..12), tronco em ziguezague + 3 galhos. Glow."""
    f = Fx("fx_raio")
    rnd = random.Random(7)
    pts = []
    n = 9
    for i in range(n + 1):
        z = 12 - 24 * i / n
        k = 0.0 if i in (0, n) else 1.0
        pts.append(V((rnd.uniform(-1.1, 1.1) * k, rnd.uniform(-1.1, 1.1) * k, z)))
    radii = [0.42 - 0.2 * abs(i / n - 0.45) for i in range(n + 1)]
    radii[0] = 0.5; radii[-1] = 0.16
    f.tube(pts, radii, 4, YEL2, color2=YEL)
    f.tube(pts, [r * 0.45 for r in radii], 4, WHT, cap=False)   # nucleo (some dentro; garante brilho se o tronco for cortado)
    for bi, sgn in ((3, 1), (5, -1), (7, 1)):
        a = pts[bi]
        d = V((sgn * rnd.uniform(1.6, 2.6), rnd.uniform(-1.5, 1.5), -rnd.uniform(1.8, 3.0)))
        mid = a + d * 0.5 + V((0, 0, rnd.uniform(-0.5, 0.5)))
        f.tube([a, mid, a + d], [0.2, 0.13, 0.02], 3, YEL)
    # clarao na base
    f.spike((0, 0, -12), (0, 0, -10.2), 1.25, 6, YEL2, color2=YEL)
    for i in range(6):
        a = D(60 * i + 30)
        f.spike((math.cos(a) * 0.5, math.sin(a) * 0.5, -12), (math.cos(a) * 2.6, math.sin(a) * 2.6, -11.35), 0.28, 3, YEL)
    return f


def onda_choque():
    """Anel de espuma/onda (raio 1 m, altura 0.22). Escalar X/Z em jogo de 1 ate o raio final; Y so um pouco."""
    f = Fx("fx_onda_choque")
    n = 28
    f.quad_strip_ring(0.80, 0.93, -0.06, 0.16, n, FOAM2, "default")      # rampa interna
    f.quad_strip_ring(0.93, 1.00, 0.16, -0.06, n, FOAM, "default")       # frente da onda
    f.quad_strip_ring(0.80, 1.00, -0.06, -0.06, n, SEA, "default")
    for i in range(n):                                                    # crista serrilhada
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 0.5) / n
        p = lambda a, r, z: (math.cos(a) * r, math.sin(a) * r, z)
        f.add([p(a0, 0.90, 0.15), p(a0 + 2 * math.pi / n, 0.90, 0.15), p(a1, 0.955, 0.30 if i % 2 else 0.24)], [(0, 1, 2)], FOAM, "default")
        f.add([p(a0, 0.96, 0.15), p(a1, 0.955, 0.30 if i % 2 else 0.24), p(a0 + 2 * math.pi / n, 0.96, 0.15)], [(0, 1, 2)], FOAM, "default")
    f.quad_strip_ring(0.985, 1.03, 0.02, 0.02, n, CYA2)                    # fio brilhante na frente
    return f


def onda_eletrica():
    """Descarga em area: redoma de arcos (raio 1 m). Glow. Escala uniforme ate o raio do golpe."""
    f = Fx("fx_descarga")
    rnd = random.Random(3)
    for k in range(7):
        az = D(360 * k / 7 + rnd.uniform(-10, 10))
        pts = []
        for i in range(7):
            el = D(4 + 86 * i / 6)
            j = 0.0 if i in (0, 6) else 0.09
            r = 1.0 + rnd.uniform(-j, j)
            a = az + rnd.uniform(-j, j) * 2.2
            pts.append((math.cos(a) * math.cos(el) * r, math.sin(a) * math.cos(el) * r, math.sin(el) * r))
        f.tube(pts, [0.028, 0.04, 0.035, 0.04, 0.035, 0.03, 0.02], 3, YEL2 if k % 2 else YEL, cap=False)
    f.quad_strip_ring(0.94, 1.0, 0.0, 0.0, 20, YEL)
    f.quad_strip_ring(1.0, 1.0, 0.0, 0.05, 20, YEL2)
    for i in range(10):
        a = D(36 * i + 12)
        f.spike((math.cos(a) * 1.0, math.sin(a) * 1.0, 0.02), (math.cos(a) * 1.22, math.sin(a) * 1.22, 0.10), 0.035, 3, YEL2)
    return f


def estalactite():
    """Estalactite de gelo (projetil): 1.7 m, ponta para +Y (frente). Nucleo glow."""
    f = Fx("fx_estalactite")
    n = 6
    def ringp(y, r, tw=0.0, sq=1.0):
        return [(math.cos(2 * math.pi * i / n + tw) * r, y, math.sin(2 * math.pi * i / n + tw) * r * sq) for i in range(n)]
    rings = [ringp(-0.85, 0.10), ringp(-0.70, 0.21, 0.15), ringp(-0.25, 0.17, 0.35), ringp(0.30, 0.10, 0.5)]
    cols = [ICE, ICE2, "#6fb9e0"]
    for a, b in zip(rings, rings[1:]):
        for i in range(n):
            f.add([a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]], [(0, 1, 2), (0, 2, 3)], cols[i % 3], "default")
    tip = (0, 0.85, 0)
    for i in range(n):
        f.add([rings[-1][i], rings[-1][(i + 1) % n], tip], [(0, 1, 2)], cols[(i + 1) % 3], "default")
    f.add(rings[0], [tuple(range(n))], "#6fb9e0", "default")
    # lascas na base
    for i, (ang, ln) in enumerate(((0.4, 0.34), (2.3, 0.28), (4.4, 0.38))):
        c = (math.cos(ang) * 0.15, -0.62, math.sin(ang) * 0.15)
        f.spike(c, (math.cos(ang) * 0.34, -0.62 + ln, math.sin(ang) * 0.34), 0.06, 3, ICE2, "default")
    # veio brilhante
    f.spike((0, -0.7, 0), (0, 0.72, 0), 0.05, 3, CYA)
    f.spike((0, 0.60, 0), (0, 0.88, 0), 0.035, 3, CYA2)
    return f


def pena_gelo():
    """Pena de gelo (projetil leve): 1.0 m, ponta para +Y. Lamina chata com farpas; raque glow."""
    f = Fx("fx_pena_gelo")
    th = 0.035
    outline = [(-0.02, -0.50), (0.10, -0.30), (0.17, -0.05), (0.15, 0.20), (0.07, 0.40), (0.0, 0.50),
               (-0.07, 0.40), (-0.15, 0.20), (-0.17, -0.05), (-0.10, -0.30)]
    right = [(0, -0.5)] + outline[1:6]
    left = [(0, 0.5)] + outline[6:] + [(0, -0.5)]
    f.prism([(x, y, 0.0) for x, y in [(0, -0.5), (0.10, -0.30), (0.17, -0.05), (0.0, -0.05)]], th, ICE2, "default")
    f.prism([(x, y, 0.0) for x, y in [(0.0, -0.05), (0.17, -0.05), (0.15, 0.20), (0.0, 0.22)]], th, ICE, "default")
    f.prism([(x, y, 0.0) for x, y in [(0.0, 0.22), (0.15, 0.20), (0.07, 0.40), (0.0, 0.50)]], th, ICE2, "default")
    f.prism([(x, y, 0.0) for x, y in [(0, -0.5), (0.0, -0.05), (-0.17, -0.05), (-0.10, -0.30)]], th, ICE, "default")
    f.prism([(x, y, 0.0) for x, y in [(0.0, -0.05), (0.0, 0.22), (-0.15, 0.20), (-0.17, -0.05)]], th, ICE2, "default")
    f.prism([(x, y, 0.0) for x, y in [(0.0, 0.22), (0.0, 0.50), (-0.07, 0.40), (-0.15, 0.20)]], th, ICE, "default")
    for y, sgn in ((-0.18, 1), (0.08, -1), (0.30, 1)):       # farpas soltas
        f.prism([(sgn * 0.15, y, 0), (sgn * 0.25, y - 0.10, 0), (sgn * 0.16, y - 0.10, 0)][::sgn], th, "#6fb9e0", "default")
    f.tube([(0, -0.62, 0), (0, 0.0, 0), (0, 0.54, 0)], [0.022, 0.03, 0.012], 3, CYA)
    return f


def sombra_rasante():
    """Sombra da coruja no chao (envergadura 1 m; escalar para ~7). Frente = +Y. Chapa escura."""
    f = Fx("fx_sombra_rasante")
    th = 0.02
    half = [(0.0, 0.20), (0.05, 0.16), (0.10, 0.10), (0.22, 0.14), (0.36, 0.12), (0.50, 0.02),
            (0.44, -0.02), (0.40, -0.07), (0.33, -0.04), (0.29, -0.10), (0.22, -0.06), (0.17, -0.12), (0.10, -0.07),
            (0.07, -0.20), (0.0, -0.24)]
    def fan(pts, col):
        c = (sum(p[0] for p in pts) / len(pts), sum(p[1] for p in pts) / len(pts))
        for i in range(len(pts) - 1):
            a, b = pts[i], pts[i + 1]
            tri = [(c[0], c[1], 0), (a[0], a[1], 0), (b[0], b[1], 0)]
            f.prism(tri if (a[0] - c[0]) * (b[1] - c[1]) - (a[1] - c[1]) * (b[0] - c[0]) > 0 else tri[::-1], th, col, "default")
    wing = half[2:13]
    body = half[:3] + half[12:]
    fan(wing + [wing[0]], DARK)
    fan(body + [body[0]], DARK)
    fan([(-x, y) for x, y in wing] + [(-wing[0][0], wing[0][1])], DARK)
    fan([(-x, y) for x, y in body] + [(-body[0][0], body[0][1])], DARK)
    return f


def faixa_rasante():
    """Faixa de aviso do rasante: 1 m de comprimento (Y) x 1 m de largura (X); escalar p/ (largura, 1, comprimento).
    Bordas + 3 divisas apontando para +Y. Glow ciano."""
    f = Fx("fx_faixa_rasante")
    th = 0.03
    for x in (-0.5, 0.5):
        s = 1 if x > 0 else -1
        f.prism([(x, -0.5, 0), (x, 0.5, 0), (x - s * 0.05, 0.5, 0), (x - s * 0.05, -0.5, 0)][::s], th, CYA)
    for y in (-0.36, -0.03, 0.30):
        f.prism([(-0.36, y - 0.07, 0), (0.0, y + 0.05, 0), (0.0, y + 0.12, 0), (-0.36, y, 0)][::-1], th, CYA2)
        f.prism([(0.36, y - 0.07, 0), (0.36, y, 0), (0.0, y + 0.12, 0), (0.0, y + 0.05, 0)][::-1], th, CYA2)
    return f


def barbatana():
    """Barbatana dorsal do megalodon (2.6 m de altura, 2.4 m de base), frente = +Y, com entalhe de mordida e
    esteira de espuma em V na base. Origem no centro; a linha d'agua fica em z = -0.9 (ver doc)."""
    f = Fx("fx_barbatana")
    prof = [(-1.2, -1.3), (1.2, -1.3), (0.95, -0.55), (0.55, 0.25), (0.05, 0.85), (-0.45, 1.22), (-0.80, 1.30),
            (-0.72, 0.95), (-0.80, 0.55), (-0.62, 0.42), (-0.86, 0.22), (-0.98, -0.45)]   # (y, z); frente +Y
    def th(z):
        return 0.20 * (1 - (z + 1.3) / 2.7) + 0.02
    cy = sum(p[0] for p in prof) / len(prof); cz = sum(p[1] for p in prof) / len(prof)
    n = len(prof)
    for side in (1, -1):
        for i in range(n):
            a, b = prof[i], prof[(i + 1) % n]
            tri = [(side * th(cz) * 1.25, cy, cz), (side * th(a[1]) * 0.25, a[0], a[1]), (side * th(b[1]) * 0.25, b[0], b[1])]
            col = FIN if (i % 3) else FIN3
            if a[1] > 0.8 or b[1] > 0.8:
                col = FIN2
            f.add(tri if side > 0 else tri[::-1], [(0, 1, 2)], col, "default")
    for i in range(n):
        a, b = prof[i], prof[(i + 1) % n]
        f.add([(th(a[1]) * 0.25, a[0], a[1]), (-th(a[1]) * 0.25, a[0], a[1]), (-th(b[1]) * 0.25, b[0], b[1]), (th(b[1]) * 0.25, b[0], b[1])],
              [(0, 1, 2, 3)], FIN2, "default")
    # cicatrizes claras
    for (y0, z0, y1, z1) in ((0.35, -0.5, -0.25, 0.1), (0.55, -0.9, 0.05, -0.45)):
        for side in (1, -1):
            x = side * (th((z0 + z1) / 2) * 1.0 + 0.03)
            f.prism([(x, y0, z0), (x, y0 + 0.05, z0 + 0.05), (x, y1 + 0.03, z1 + 0.04), (x, y1, z1)][::side], 0.02, "#b9a7a2", "default", axis=(1, 0, 0))
    # esteira em V (espuma) na linha d'agua z=-0.9
    for side in (1, -1):
        f.prism([(side * 0.10, 1.25, -0.9), (side * 0.28, 0.6, -0.9), (side * 1.25, -2.0, -0.9), (side * 0.95, -2.0, -0.9), (side * 0.22, 0.2, -0.9)][::side],
                0.07, FOAM, "default")
        f.prism([(side * 0.22, 0.2, -0.86), (side * 0.6, -0.9, -0.86), (side * 0.42, -0.9, -0.86)][::side], 0.09, FOAM2, "default")
    return f


def respingo():
    """Respingo grande (raio 1 m, altura ~1.9 m): coroa de 10 linguas + coluna central + gotas. Escalar uniforme."""
    f = Fx("fx_respingo")
    rnd = random.Random(11)
    n = 10
    f.quad_strip_ring(0.55, 1.0, -0.95, -0.95, 20, FOAM2, "default")
    f.quad_strip_ring(1.0, 1.08, -0.95, -0.99, 20, SEA, "default")
    for i in range(n):
        a = 2 * math.pi * i / n + rnd.uniform(-0.1, 0.1)
        h = rnd.uniform(0.9, 1.5)
        r = 0.74 + rnd.uniform(-0.05, 0.05)
        c = V((math.cos(a) * r, math.sin(a) * r, -0.95))
        out = V((math.cos(a), math.sin(a), 0))
        f.spike(c, c + out * (0.32 + 0.2 * rnd.random()) + V((0, 0, h)), 0.2, 4, FOAM, "default", color2=FOAM2)
    for i in range(5):
        a = 2 * math.pi * i / 5 + 0.3
        c = V((math.cos(a) * 0.3, math.sin(a) * 0.3, -0.95))
        f.spike(c, c * 1.25 + V((0, 0, 1.55 + 0.25 * (i % 2))), 0.24, 4, FOAM, "default", color2=WHT)
    f.spike((0, 0, -0.95), (0, 0, 0.95), 0.3, 5, WHT, "default", color2=FOAM)
    for i in range(9):
        a = rnd.uniform(0, 2 * math.pi); r = rnd.uniform(0.5, 1.15); z = rnd.uniform(0.2, 0.9)
        c = V((math.cos(a) * r, math.sin(a) * r, z)); s = rnd.uniform(0.05, 0.09)
        f.spike(c - V((0, 0, s)), c + V((0, 0, s * 1.6)), s, 3, FOAM2, "default")
    return f


def grito():
    """Grito gelido: 3 arcos concentricos abertos para +Y (cone de som), raio externo 1 m. Glow ciano."""
    f = Fx("fx_grito")
    for k, (r, w, col) in enumerate(((0.45, 0.05, CYA2), (0.72, 0.06, CYA), (1.0, 0.07, CYA2))):
        m = Matrix.Rotation(D(90), 4, 'X')    # anel no plano XZ, viajando em +Y
        mm = Matrix.Translation(V((0, -0.35 + 0.35 * k, 0))) @ m
        f.quad_strip_ring(r - w, r, 0.0, 0.0, 14, col, m=mm)
        f.quad_strip_ring(r, r, -0.02, 0.02, 14, col, m=mm)
        for i in range(7):
            a = D(360 * i / 7 + 20 * k)
            p = V((math.cos(a) * r, math.sin(a) * r, 0))
            f.spike(p, p * 1.16 + V((0, 0, 0)), 0.03, 3, col, m=mm)
    return f


BUILDERS = {
    "fx_aviso_impacto": lambda: aviso("fx_aviso_impacto", RED, RED2, "impacto"),
    "fx_aviso_raio": lambda: aviso("fx_aviso_raio", YEL, YEL2, "raio"),
    "fx_aviso_gelo": lambda: aviso("fx_aviso_gelo", CYA, CYA2, "gelo"),
    "fx_raio": raio,
    "fx_onda_choque": onda_choque,
    "fx_descarga": onda_eletrica,
    "fx_estalactite": estalactite,
    "fx_pena_gelo": pena_gelo,
    "fx_sombra_rasante": sombra_rasante,
    "fx_faixa_rasante": faixa_rasante,
    "fx_barbatana": barbatana,
    "fx_respingo": respingo,
    "fx_grito": grito,
}


def export_all():
    for name, fn in BUILDERS.items():
        H.clear_scene()
        f = fn()
        objs = f.build()
        H.export_model(os.path.join(B.MODELS, name + ".htfm"), objects=objs, axis="world")
        print(f"[fx] {name}: {f.ntris()} tris")


def preview():
    """Folha: cada fx em tamanho de jogo, com humano de 1,8 m."""
    files = []
    shots = [
        ("avisos", [("fx_aviso_impacto", (-8, 0, 0.05), 3.5), ("fx_aviso_raio", (0, 0, 0.05), 3.0), ("fx_aviso_gelo", (7, 0, 0.05), 2.2)], (0, 0, 0), 26, 42, -90, (-4, -5, 0)),
        ("raio", [("fx_raio", (0, 0, 12), 1.0), ("fx_aviso_raio", (0, 0, 0.05), 3.0), ("fx_descarga", (16, 0, 0), 11.0)], (7, 0, 8), 62, 10, -90, (5, -4, 0)),
        ("ondas", [("fx_onda_choque", (-7, 0, 0.1), 6.0), ("fx_respingo", (-7, 0, 5.0), 5.0), ("fx_respingo", (9, 0, 2.2), 2.2), ("fx_onda_choque", (9, 0, 0.1), 3.0)], (0, 0, 2.5), 40, 22, -90, (2, -5, 0)),
        ("gelo", [("fx_estalactite", (-2.2, 0, 1.2), 1.0), ("fx_pena_gelo", (0, 0, 1.2), 1.0), ("fx_grito", (3.2, 0, 1.3), 1.6)], (0.6, 0, 1.1), 9.5, 14, -55, (-0.4, 1.2, 0)),
        ("rasante", [("fx_faixa_rasante", (0, 0, 0.05), (6, 30, 1)), ("fx_sombra_rasante", (0, -4, 0.12), 7.0)], (0, 0, 0), 46, 48, -62, (4.5, -8, 0)),
        ("barbatana", [("fx_barbatana", (0, 0, 0.9), 1.0), ("fx_barbatana", (-5, 3, 0.9), 1.0)], (-1.5, 1, 0.6), 13, 14, -150, (2.4, -1.5, 0)),
    ]
    for tag, items, tgt, dist, el, az, hpos in shots:
        H.clear_scene()
        for name, loc, sc in items:
            f = BUILDERS[name]()
            if isinstance(sc, tuple):
                f = f.scaled(*sc); sc = 1.0
            xf = Matrix.Translation(V(loc))
            if name in ("fx_estalactite", "fx_pena_gelo"):
                xf = xf @ Matrix.Rotation(D(-35), 4, 'X')
            f.build(xf=xf, scale=sc, suffix="_" + tag)
        B.human(hpos)
        B.flat("_agua", 400, (0, 0, 0), (0.07, 0.25, 0.40))
        B.setup_render()
        p = os.path.join(B.PREV, f"_tmp_fx_{tag}.png")
        B.render(p, tgt, dist, el, az, size=(1000, 640), lens=45)
        files.append(p)
    B.stack(os.path.join(B.PREV, "fx_boss.png"), files, cols=2)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if "--no-export" not in args:
        export_all()
    if "--preview" in args:
        preview()
