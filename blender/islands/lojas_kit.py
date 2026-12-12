"""Pontos de venda no padrao do jogo (balcao de iscas, armaria, mercadinho, doca de motores, cassino,
churrasqueira), compartilhados por recife.py, geleira.py e cemiterio.py.

Uso (dentro do script da ilha, ANTES do export):
    import lojas_kit
    K = lojas_kit.Kit(floor_fn, lojas_kit.THEMES["recife"])
    K.bait_stall(x, y, yaw); K.armory(...); K.store(...); K.motor_dock(...); K.casino(...); K.grill(...)
    K.finish()
e, depois do export, K.preview(path, target, dist, elev, azim) para a previa com os marcadores.

Convencao de cada ponto: frame local com x para a direita e a frente (onde o comprador fica) em -y.
yaw = rotacao do frame em graus (0 = frente virada para o sul, -y do mundo). Os itens "olham" para o
comprador: rot do marcador = yaw + 180 (mesma convencao de shop_* / npc_2 das ilhas).
"""
import math
import bpy
from mathutils import Vector
import htflib as H

V = Vector
sin, cos, pi, tau = math.sin, math.cos, math.pi, math.tau

THEMES = {
    "recife": dict(
        style="recife", stilts=True,
        planks=["#a87539", "#bc9271", "#bc9971", "#a86b39"], skirt="#795328",
        post="#fdc587", band="#795328", top=["#bc9971", "#bc9271"],
        base=["#f0bb50", "#fdc587"], accent="#29795a", accent2="#ffe8a1",
        roof=["#29795a", "#3baa7e", "#3a7f46", "#66ab40"], roof_under="#795328", ridge="#fdc587",
        board="#29795a", icon="#ffe8a1", mat="#f0bb50",
        glow="#ffab00", glow2="#fff7a1", metal="#795328",
        cloth=["#f0508c", "#ffe8a1", "#39ab98", "#f07b50"],
        iron="#5e4337", coal="#f07b50", stone=["#bc8571", "#ebcdc1"],
    ),
    "geleira": dict(
        style="geleira",
        planks=["#875c51", "#5e4337", "#a08069", "#875c51", "#5e4337"], skirt="#37485e",
        post="#5e4337", band="#bc8971", top=["#bc8971", "#a08069"],
        base=["#a1e7ff", "#71adbc", "#a1d9ff"], accent="#792d28", accent2="#ffefca",
        roof=["#ffffff", "#efefef", "#ffffff", "#c1e3eb"], roof_under="#5e4337", ridge="#875c51",
        board="#37485e", icon="#ffefca", mat="#ffefca",
        glow="#ffb854", glow2="#ffefca", metal="#37485e",
        cloth=["#d0594f", "#ffefca", "#71adbc", "#d0594f"],
        iron="#283443", coal="#ffb854", stone=["#516787", "#c1e3eb"],
        pad=dict(planks=["#ffffff", "#efefef", "#ffffff", "#c1e3eb", "#efefef"], skirt="#71adbc"),
    ),
    "cemiterio": dict(
        style="cemiterio",
        planks=["#794d28", "#875e51", "#a86b39", "#926c5a", "#876851"], skirt="#47322b",
        post="#794d28", band="#36434a", top=["#bc9271", "#a86b39"],
        base=["#875e51", "#926c5a", "#876851"], accent="#235456", accent2="#c88741",
        roof=["#528880", "#52858a", "#ebcdc1", "#528880", "#a85739"], roof_under="#47322b", ridge="#bc9271",
        board="#47322b", icon="#f0bb50", mat="#ebcdc1",
        glow="#72fb8d", glow2="#e8ffa1", metal="#36434a",
        cloth=["#29313b", "#ebdec1", "#a85739", "#528880"],
        iron="#36434a", coal="#72fb8d", stone=["#434752", "#616576"],
    ),
}

ICONS = {
    # (tipo, pontos (x,z) em unidades da placa, largura do traco, camada, "icon"|"board")
    "hook": [("stroke", [(.11, .25), (.11, -.07), (.06, -.2), (-.05, -.26), (-.16, -.2), (-.2, -.06)], .075, 0, "icon"),
             ("stroke", [(-.2, -.04), (-.1, -.12)], .06, 0, "icon"),
             ("ngon", (.11, .29, .085, 6), 0, 0, "icon"), ("ngon", (.11, .29, .035, 6), 0, 1, "board")],
    "gun": [("poly", [(-.32, .05), (.34, .05), (.34, .2), (-.32, .2)], 0, 0, "icon"),
            ("poly", [(-.32, .08), (-.13, .08), (-.2, -.25), (-.38, -.25)], 0, 0, "icon"),
            ("stroke", [(-.13, .05), (-.07, -.07), (.03, -.07), (.06, .05)], .04, 0, "icon"),
            ("poly", [(.25, .2), (.31, .2), (.31, .26), (.25, .26)], 0, 0, "icon")],
    "bag": [("poly", [(-.27, -.28), (.27, -.28), (.21, .07), (-.21, .07)], 0, 0, "icon"),
            ("stroke", [(-.11, .07), (-.11, .24), (.11, .24), (.11, .07)], .055, 0, "icon"),
            ("ngon", (0, -.1, .07, 4), 0, 1, "board")],
    "prop": [("blade", 0, 0, 0, "icon"), ("blade", 1, 0, 0, "icon"), ("blade", 2, 0, 0, "icon"),
             ("ngon", (0, 0, .09, 6), 0, 1, "icon"), ("ngon", (0, 0, .04, 6), 0, 2, "board")],
    "dice": [("die", (-.1, -.05, .19, 12, 5), 0, 0, "icon"), ("die", (.2, .14, .12, -16, 1), 0, 2, "icon")],
    "fire": [("poly", [(0, .32), (.1, .12), (.22, -.02), (.24, -.16), (.14, -.27), (-.14, -.27), (-.24, -.16), (-.2, 0),
                       (-.1, .06), (-.06, .2)], 0, 0, "icon"),
             ("poly", [(0, .08), (.1, -.08), (.08, -.2), (-.08, -.2), (-.1, -.08)], 0, 1, "board")],
}

MARK_COLORS = {"bait": "#f0508c", "gun": "#d0594f", "att": "#f07b50", "upg": "#fff7a1", "store": "#50b6f0",
               "rod": "#72fb8d", "dock": "#50f0d8", "roulette": "#dca1ff", "npc": "#dca1ff", "grill": "#ffab00"}


class Frame:
    def __init__(self, origin, yaw=0.0):
        self.o = V(origin)
        self.yaw = yaw
        a = math.radians(yaw)
        self.c, self.s = cos(a), sin(a)

    def __call__(self, p):
        x, y, z = p
        return V((self.o.x + x * self.c - y * self.s, self.o.y + x * self.s + y * self.c, self.o.z + z))

    def xy(self, x, y):
        p = self((x, y, 0))
        return p.x, p.y


class Kit:
    GROUPS = {"solid": ("Lojas - moveis e pisos", "default", "mesh"),
              "deco": ("Lojas - telhados, placas e miudezas", "default", "none"),
              "glow": ("Lojas - lanternas e brasas", "glow", "none"),
              "cloth": ("Lojas - panos e bandeirolas", "windy", "none")}

    def __init__(self, floor, theme):
        self.floor = floor
        self.T = theme
        self.style = theme["style"]
        self.g = {k: ([], [], []) for k in self.GROUPS}
        self.markers = []      # (nome, pos mundo, rot)
        self.labels = []       # (texto, pos mundo) so para a previa
        self.proxies = []      # (tipo, Frame) so para a previa
        self._k = 0
        self.stations = []

    # ------------------------------------------------------------ geometria basica
    def add(self, g, verts, faces, colors):
        vs, fs, cs = self.g.setdefault(g, ([], [], []))
        o = len(vs)
        vs.extend(tuple(v) for v in verts)
        for i, f in enumerate(faces):
            fs.append(tuple(o + j for j in f))
            cs.append(colors if isinstance(colors, str) else colors[i])

    def face(self, g, F, pts, color, toward=None, double=False):
        """Poligono plano em coordenadas locais; 'toward' = vetor local para onde a face deve olhar."""
        pts = [V(p) for p in pts]
        n = V((0, 0, 0))
        for i in range(len(pts)):
            a, b = pts[i], pts[(i + 1) % len(pts)]
            n += V(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
        if toward is not None and n.dot(V(toward)) < 0:
            pts.reverse()
        w = [F(p) for p in pts]
        idx = tuple(range(len(w)))
        self.add(g, w, [idx, idx[::-1]] if double else [idx], color)

    def box(self, g, F, c, size, color, bevel=0.0, yaw=0.0, top=None):
        x, y, z = c
        w, d, h = size[0] / 2, size[1] / 2, size[2] / 2
        a = math.radians(yaw)
        ca, sa = cos(a), sin(a)

        def ring(zz, inset=0.0):
            return [F((x + (u * (w - inset)) * ca - (v * (d - inset)) * sa,
                       y + (u * (w - inset)) * sa + (v * (d - inset)) * ca, zz))
                    for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        b = min(bevel, w * .5, d * .5, h)
        rings = [ring(z - h), ring(z + h - b), ring(z + h, b)] if b > 0 else [ring(z - h), ring(z + h)]
        verts = [p for r in rings for p in r]
        faces = [(3, 2, 1, 0)]
        cols = [color]
        for k in range(len(rings) - 1):
            for i in range(4):
                j = (i + 1) % 4
                faces.append((k * 4 + i, k * 4 + j, k * 4 + 4 + j, k * 4 + 4 + i))
                cols.append(color if not (top and k == 1) else top)
        o = (len(rings) - 1) * 4
        faces.append((o, o + 1, o + 2, o + 3))
        cols.append(top or color)
        self.add(g, verts, faces, cols)

    def cyl(self, g, F, a, b, r, color, r2=None, n=6, top=None, caps="bt"):
        a, b = V(a), V(b)
        ax = (b - a).normalized()
        u = ax.cross(V((0, 1, 0)) if abs(ax.y) < .9 else V((1, 0, 0))).normalized()
        v = ax.cross(u)
        r2 = r if r2 is None else r2
        verts = [F(a + (u * cos(tau * i / n) + v * sin(tau * i / n)) * r) for i in range(n)]
        verts += [F(b + (u * cos(tau * i / n) + v * sin(tau * i / n)) * r2) for i in range(n)]
        faces = [(i, (i + 1) % n, (i + 1) % n + n, i + n) for i in range(n)]
        cols = [color] * n
        if "b" in caps:
            faces.append(tuple(reversed(range(n))))
            cols.append(color)
        if "t" in caps and r2 > .02:
            faces.append(tuple(range(n, 2 * n)))
            cols.append(top or color)
        self.add(g, verts, faces, cols)

    def extrude_x(self, g, F, x0, x1, prof, colors, cap=None):
        """Perfil (y,z) fechado extrudado ao longo de x local. colors: uma cor ou uma por aresta."""
        n = len(prof)
        area = sum(prof[i][0] * prof[(i + 1) % n][1] - prof[(i + 1) % n][0] * prof[i][1] for i in range(n))
        cols = [colors] * n if isinstance(colors, str) else list(colors)
        if area < 0:
            prof = prof[::-1]
            cols = [cols[(n - 2 - k) % n] for k in range(n)]
        verts = [F((x0, y, z)) for y, z in prof] + [F((x1, y, z)) for y, z in prof]
        faces = [(i, (i + 1) % n, (i + 1) % n + n, i + n) for i in range(n)]
        faces += [tuple(reversed(range(n))), tuple(range(n, 2 * n))]
        self.add(g, verts, faces, cols + [cap or cols[0]] * 2)

    def marker(self, name, F, p, rot_off=180.0):
        w = F(p)
        rot = (F.yaw + rot_off + 180.0) % 360.0 - 180.0
        H.marker(name, tuple(w), rot)
        self.markers.append((name, w, rot))

    # ------------------------------------------------------------ pecas tematicas
    def post(self, F, x, y, z0, z1, r=None):
        T, st = self.T, self.style
        if st == "geleira":
            self.box("solid", F, (x, y, (z0 + z1) / 2), (.2, .2, z1 - z0), T["post"])
        elif st == "recife":
            self.cyl("solid", F, (x, y, z0), (x, y, z1), r or .085, T["post"], n=5, caps="t")
            for t in (.3, .88):
                zz = z0 + (z1 - z0) * t
                self.cyl("deco", F, (x, y, zz), (x, y, zz + .08), (r or .085) + .022, T["band"], n=5, caps="t")
        else:
            self.cyl("solid", F, (x, y, z0), (x + .05, y, z1), r or .11, T["post"], r2=(r or .11) * .8, n=6, caps="t")
            zz = z0 + (z1 - z0) * .8
            self.cyl("deco", F, (x + .04, y, zz), (x + .04, y, zz + .09), (r or .11) + .015, T["band"], n=6, caps="t")

    def lantern(self, F, x, y, z):
        """Lanterna pendurada: z = topo (ponto do gancho)."""
        T = self.T
        self.cyl("deco", F, (x, y, z - .22), (x, y, z), .15, T["metal"], r2=.015, n=5, caps="")
        self.cyl("glow", F, (x, y, z - .5), (x, y, z - .22), .09, T["glow"], r2=.13, top=T["glow2"], n=5)

    def roof(self, F, x0, x1, y0, y1, ze, rise):
        T, st = self.T, self.style
        ym, zr = (y0 + y1) / 2, ze + rise
        if st == "geleira":
            for sgn, ye in ((1, y0), (-1, y1)):
                run = abs(ym - ye)
                def P(t, dz):
                    return (ye + sgn * run * t, ze + rise * t + dz)
                wood = [P(0, 0), P(1, 0), P(1, .1), P(0, .1)]
                self.extrude_x("deco", F, x0 + .1, x1 - .1, wood, T["roof_under"])
                snow = [(P(-.07, 0)[0], ze + .05), P(1, .1), P(1, .34), P(.22, .36), (P(-.07, 0)[0], ze + .26)]
                cols = [T["roof"][1], T["roof"][0], T["roof"][0], T["roof"][0], T["roof"][3]]
                self.extrude_x("deco", F, x0, x1, snow, cols, cap=T["roof"][1])
            n = max(3, round((x1 - x0) / .9))
            for i in range(n):
                xx = x0 + (x1 - x0) * (i + .5 + .2 * sin(i * 2.3)) / n
                ln = .22 + .12 * abs(sin(i * 1.7))
                self.cyl("deco", F, (xx, y0 - .02, ze + .08), (xx, y0 - .02, ze + .08 - ln), .05, "#a1e7ff", r2=.005, n=4)
            return
        n = max(3, round((x1 - x0) / .6))
        cloth = st == "cemiterio"
        g = "cloth" if cloth else "deco"
        for sgn, ye in ((1, y0), (-1, y1)):
            for i in range(n):
                if cloth and sgn == -1 and i == n // 2:
                    continue  # rasgo na vela
                xa, xb = x0 + (x1 - x0) * i / n, x0 + (x1 - x0) * (i + 1) / n
                k = (i * 3 + (0 if sgn == 1 else 2))
                dz = .03 + .03 * sin(k * 1.9)
                hem = (.16 + .1 * abs(sin(k * 2.7))) * (1.6 if cloth else 1)
                pts = [(xa + .01, ye, ze + dz), ((xa + xb) / 2, ye - sgn * .1, ze - hem), (xb - .01, ye, ze - dz),
                       (xb - .01, ym, zr + (.0 if not cloth else -.03 * abs(sin(i)))),
                       (xa + .01, ym, zr + (.0 if not cloth else -.03 * abs(sin(i + 1))))]
                col = T["roof"][k % len(T["roof"])]
                self.face(g, F, [pts[0], pts[2], pts[3], pts[4]], col, toward=(0, -sgn, 1.5), double=cloth)
                self.face(g, F, pts[:3], col, toward=(0, -sgn, 1.5), double=cloth)
            if not cloth:
                tt = .3 / abs(ym - ye)
                self.face("deco", F, [(x0 + .05, ye + sgn * .3, ze + rise * tt - .1), (x1 - .05, ye + sgn * .3, ze + rise * tt - .1),
                                      (x1 - .05, ym, zr - .1), (x0 + .05, ym, zr - .1)], T["roof_under"],
                          toward=(0, sgn, -1.5))
        self.cyl("deco", F, (x0 - .15, ym, zr + .02), (x1 + .15, ym, zr + .02), .075, T["ridge"], n=5)
        if cloth:
            for ye in (y0, y1):
                self.cyl("deco", F, (x0 - .1, ye, ze), (x1 + .1, ye, ze + .02), .05, T["ridge"], n=5)

    def icon(self, F, x, y, z, name, s, col_icon, col_board):
        def put(pts, layer, col):
            yy = y - .012 * (layer + 1)
            self.face("deco", F, [(x + px * s, yy, z + pz * s) for px, pz in pts], col, toward=(0, -1, 0))
        for kind, data, wd, layer, ck in ICONS[name]:
            col = col_icon if ck == "icon" else col_board
            if kind == "poly":
                put(data, layer, col)
            elif kind == "ngon":
                cx, cz, r, n = data
                put([(cx + r * cos(tau * i / n + pi / n), cz + r * sin(tau * i / n + pi / n)) for i in range(n)], layer, col)
            elif kind == "stroke":
                for a, b in zip(data, data[1:]):
                    d = V((b[0] - a[0], b[1] - a[1]))
                    e = d.normalized() * wd * .45
                    nrm = V((-d.y, d.x)).normalized() * wd / 2
                    put([(a[0] - e.x - nrm.x, a[1] - e.y - nrm.y), (b[0] + e.x - nrm.x, b[1] + e.y - nrm.y),
                         (b[0] + e.x + nrm.x, b[1] + e.y + nrm.y), (a[0] - e.x + nrm.x, a[1] - e.y + nrm.y)], layer, col)
            elif kind == "blade":
                a = pi / 2 + data * tau / 3
                put([(r * cos(a + da), r * sin(a + da)) for r, da in ((.05, -.7), (.24, -.42), (.34, .02), (.2, .34))], layer, col)
            elif kind == "die":
                cx, cz, hs, ang, pips = data
                ca, sa = cos(math.radians(ang)), sin(math.radians(ang))
                rot = lambda u, v: (cx + u * ca - v * sa, cz + u * sa + v * ca)
                put([rot(-hs, -hs), rot(hs, -hs), rot(hs, hs), rot(-hs, hs)], layer, col)
                spots = [(0, 0)] if pips == 1 else [(-.5, -.5), (.5, .5), (-.5, .5), (.5, -.5), (0, 0)]
                for u, v in spots:
                    q = hs * .16
                    put([rot(u * hs - q, v * hs - q), rot(u * hs + q, v * hs - q), rot(u * hs + q, v * hs + q),
                         rot(u * hs - q, v * hs + q)], layer + 1, col_board)

    def sign(self, F, x, y, z, name, w=1.0, h=.8, eave=False):
        """Placa (tabua com icone) virada para -y local. z = centro da tabua."""
        T = self.T
        if eave and self.style == "geleira":
            y -= .22
            z += .08
        self.box("deco", F, (x, y, z), (w, .09, h), T["board"])
        for zz in (z - h / 2 + .04, z + h / 2 - .04):
            self.box("deco", F, (x, y - .01, zz), (w + .08, .11, .07), T["ridge"])
        if self.style == "geleira":
            self.box("deco", F, (x, y, z + h / 2 + .1), (w + .16, .2, .13), "#ffffff", bevel=.04)
        self.icon(F, x, y - .055, z, name, min(w, h * 1.25) * 1.05, T["icon"], T["board"])

    def prop(self, F, x, y, z, s=1.0, kind=None):
        T, st = self.T, kind or self.style
        if st == "recife":       # cesto de palha
            self.cyl("solid", F, (x, y, z), (x, y, z + .5 * s), .24 * s, "#f0bb50", r2=.34 * s, n=7, top="#795328", caps="t")
            self.cyl("deco", F, (x, y, z + .2 * s), (x, y, z + .27 * s), .3 * s, "#a87539", r2=.31 * s, n=7, caps="")
        elif st == "geleira":    # bloco de gelo com neve
            self.box("solid", F, (x, y, z + .3 * s), (.75 * s, .6 * s, .6 * s), "#71adbc", bevel=.07, yaw=12, top="#a1e7ff")
            self.box("deco", F, (x, y, z + .64 * s), (.66 * s, .5 * s, .1 * s), "#ffffff", bevel=.04, yaw=12)
        elif st == "shell":      # concha
            self.cyl("solid", F, (x, y, z), (x, y, z + .16 * s), .3 * s, "#ffa1c8", r2=.12 * s, n=7, top="#ffe8a1")
        elif st == "crate":
            self.box("solid", F, (x, y, z + .3 * s), (.6 * s, .6 * s, .6 * s), T["planks"][1], yaw=17)
            for zz in (.07, .53):
                self.box("deco", F, (x, y, z + zz * s), (.64 * s, .64 * s, .08 * s), T["top"][0], yaw=17)
        else:                    # barril
            self.cyl("solid", F, (x, y, z), (x, y, z + .4 * s), .25 * s, T["planks"][0], r2=.31 * s, n=7, caps="")
            self.cyl("solid", F, (x, y, z + .4 * s), (x, y, z + .8 * s), .31 * s, T["planks"][1], r2=.25 * s, n=7, caps="t", top=T["top"][0])
            for t in (.14, .8):
                self.cyl("deco", F, (x, y, z + .8 * s * t), (x, y, z + .8 * s * t + .06), .285 * s, T["metal"], n=7, caps="")

    def counter(self, F, xc, yf, w, d1=.44, h1=.80, d2=.46, h2=1.12):
        """Bancada de 2 niveis; frente em y=yf. Devolve (y,z) do centro de cada nivel."""
        T, st = self.T, self.style
        tiers = [(yf, d1, h1), (yf + d1, d2, h2)]
        for ti, (y0, d, h) in enumerate(tiers):
            yc = y0 + d / 2
            nb = max(2, round(w / .75))
            if st == "geleira":
                for i in range(nb):
                    bw = w / nb
                    self.box("solid", F, (xc - w / 2 + bw * (i + .5), yc, (h - .08) / 2), (bw - .02, d - .02, h - .08),
                             T["base"][(i + ti) % 3], bevel=.05)
            else:
                self.box("solid", F, (xc, yc, (h - .08) / 2), (w - .06, d - .04, h - .08), T["skirt"])
                if ti == 0 or True:
                    y_face = y0 - .0 if ti == 0 else y0
                    z0 = 0 if ti == 0 else h1
                    ns = max(4, round(w / (.2 if st == "recife" else .31)))
                    for i in range(ns):
                        xa = xc - w / 2 + .03 + (w - .06) * i / ns
                        xb = xa + (w - .06) / ns - (.012 if st == "recife" else .03)
                        col = T["base"][i % len(T["base"])]
                        self.face("deco", F, [(xa, y_face + .012, z0 + .03), (xb, y_face + .012, z0 + .03),
                                              (xb, y_face + .012, h - .09), (xa, y_face + .012, h - .09)], col, toward=(0, -1, 0))
            for k in range(2):
                self.box("solid", F, (xc, y0 + d * (.25 + .5 * k), h - .04), (w + .1, d / 2 - (.0 if k else .008), .08),
                         T["top"][(k + ti) % 2])
        if st == "recife":
            for sx in (-1, 1):
                self.cyl("deco", F, (xc + sx * (w / 2 + .0), yf - .02, 0), (xc + sx * (w / 2), yf - .02, h1 - .08), .05, T["post"])
            for i in range(max(2, round(w / .7))):
                xx = xc - w / 2 + w * (i + .5) / max(2, round(w / .7))
                self.face("deco", F, [(xx - .13, yf - .0, .38), (xx, yf - .0, .25), (xx + .13, yf - .0, .38), (xx, yf - .0, .51)],
                          T["accent"], toward=(0, -1, 0))
        elif st == "cemiterio":
            self.box("deco", F, (xc, yf + .0, h1 - .16), (w + .02, .05, .09), T["metal"])
            self.box("deco", F, (xc, yf + .0, .1), (w + .02, .05, .09), T["metal"])
        else:
            self.box("deco", F, (xc, yf + d1 / 2, h1 + .0), (w + .16, d1 + .1, .0 + .02), T["top"][0])
        return [(y0 + d / 2, h) for y0, d, h in tiers]

    # ------------------------------------------------------------ piso
    def site(self, cx, cy, yaw, w, d, ramps="FLR", z=None, look=None, apron=0.0):
        """ramps: string de lados (F,B,L,R) ou dict lado -> (t0,t1) fracao da borda que recebe rampa.
        apron: metros de piso a mais na FRENTE (-y local), na mesma altura, para o comprador ficar parado
        diante do balcao sem degrau nem rampa encostados (use o bastante para dar >= 3 m livres)."""
        T = dict(self.T, **look) if look else self.T
        if isinstance(ramps, str):
            ramps = {k: (0, 1) for k in ramps}
        F0 = Frame((cx, cy, 0), yaw)
        yf, dd, yc = -d / 2 - apron, d + apron, -apron / 2     # borda da frente, fundo total, centro em y
        zs = [self.floor(*F0.xy(u * w / 2, yc + v * dd / 2)) for u in (-1, -.5, 0, .5, 1) for v in (-1, -.5, 0, .5, 1)]
        top = (max(zs) + .10) if z is None else z
        low = min(zs) - .35 - top
        F = Frame((cx, cy, top), yaw)
        if T.get("stilts"):
            self.box("solid", F, (0, yc, -.17), (w - .16, dd - .16, .2), T["skirt"])
            nx, ny = max(2, round(w / 2.4) + 1), max(2, round(dd / 2.4) + 1)
            for i in range(nx):
                for j in range(ny):
                    if 0 < i < nx - 1 and 0 < j < ny - 1:
                        continue
                    x, y = (-w / 2 + .22) + (w - .44) * i / (nx - 1), (yf + .22) + (dd - .44) * j / (ny - 1)
                    zb = self.floor(*F.xy(x, y)) - top - .4
                    if zb < -.3:
                        self.cyl("solid", F, (x, y, zb), (x, y, -.07), .1, T["skirt"], n=5, caps="")
        else:
            self.box("solid", F, (0, yc, (low - .07) / 2), (w - .1, dd - .1, -.07 - low), T["skirt"])
        n = max(2, round(dd / .52))
        bd = dd / n
        for i in range(n):
            self.box("solid", F, (.03 * sin(i * 2.1), yf + bd * (i + .5), -.035), (w + .06 * cos(i * 1.3), bd - .014, .07),
                     T["planks"][(i * 3) % len(T["planks"])])
        edges = {"F": ((-w / 2, yf), (w / 2, yf), (0, -1)), "B": ((w / 2, d / 2), (-w / 2, d / 2), (0, 1)),
                 "L": ((-w / 2, d / 2), (-w / 2, yf), (-1, 0)), "R": ((w / 2, yf), (w / 2, d / 2), (1, 0))}
        for side, (t0, t1) in ramps.items():
            a, b, nrm = edges[side]
            a, b = (a[0] + (b[0] - a[0]) * t0, a[1] + (b[1] - a[1]) * t0), (a[0] + (b[0] - a[0]) * t1, a[1] + (b[1] - a[1]) * t1)

            def fl(dist):
                return min(self.floor(*F.xy(a[0] + (b[0] - a[0]) * t + nrm[0] * dist, a[1] + (b[1] - a[1]) * t + nrm[1] * dist))
                           for t in (0, .25, .5, .75, 1)) - top
            if fl(.3) > -.16:
                continue        # ja esta rente ao chao
            run = .4
            while run < 3.4 and -.4 * run > fl(run) - .03:
                run += .2
            run += .25
            zo = -.4 * run
            A, B = (a[0], a[1], -.004), (b[0], b[1], -.004)
            C, D = (b[0] + nrm[0] * run, b[1] + nrm[1] * run, zo), (a[0] + nrm[0] * run, a[1] + nrm[1] * run, zo)
            A2, B2 = (a[0], a[1], zo), (b[0], b[1], zo)
            e = (b[0] - a[0], b[1] - a[1], 0)
            lerp = lambda p, q, t: tuple(p[i] + (q[i] - p[i]) * t for i in range(3))
            m = max(2, round(run / .45))
            for k in range(m):
                t0, t1 = k / m, (k + 1) / m
                self.face("solid", F, [lerp(A, D, t0), lerp(B, C, t0), lerp(B, C, t1), lerp(A, D, t1)],
                          T["planks"][(k + 1) % len(T["planks"])], toward=(0, 0, 1))
            self.face("solid", F, [A, D, A2], T["skirt"], toward=(-e[0], -e[1], 0))
            self.face("solid", F, [B, B2, C], T["skirt"], toward=e)
        return F

    # ------------------------------------------------------------ pontos de venda
    def _canopy(self, F, x0, x1, y0, y1, ze, rise, mid=()):
        for x in (x0 + .3, x1 - .3) + tuple(mid):
            for y in (y0 + .32, y1 - .3):
                self.post(F, x, y, 0, ze + (.06 if self.style != "geleira" else .12))
        self.roof(F, x0, x1, y0, y1, ze, rise)

    def pad(self, name, cx, cy, yaw, w, d, margin=.1, **kw):
        """Piso plano e livre (w x d) para um predio do jogo clonado pelo plugin; marcador no centro, no chao."""
        T = self.T
        F = self.site(cx, cy, yaw, w + 2 * margin, d + 2 * margin, look=T.get("pad"), **kw)
        for sx in (-1, 1):
            for sy in (-1, 1):
                x, y = sx * w / 2, sy * d / 2
                self.face("deco", F, [(x, y, .005), (x - sx * .9, y, .005), (x - sx * .9, y - sy * .12, .005), (x - sx * .12, y - sy * .12, .005),
                                      (x - sx * .12, y - sy * .9, .005), (x, y - sy * .9, .005)], T["accent"], toward=(0, 0, 1))
        self.marker(name, F, (0, 0, 0))
        self.proxies.append(("bld", F, w, d))
        self._note(F, (f"{name}\n{w:g} x {d:g} m", F((0, 0, 4.6))))
        return F

    def bait_stall(self, cx, cy, yaw, **kw):
        T = self.T
        F = self.site(cx, cy, yaw, 3.9, 2.7, **kw)
        lv = self.counter(F, 0, -.78, 2.95)
        for i in range(6):
            self.marker(f"bait_{i + 1}", F, ((i - 2.5) * .47, lv[0][0], lv[0][1]))
            self.marker(f"bait_{i + 7}", F, ((i - 2.5) * .47, lv[1][0], lv[1][1]))
        self._canopy(F, -1.95, 1.95, -1.42, 1.3, 2.3, .7)
        self.box("solid", F, (0, .98, .55), (3.2, .08, 1.0), T["planks"][0])
        self.box("deco", F, (0, .96, 1.07), (3.3, .12, .08), T["ridge"])
        self.sign(F, 0, -1.44, 2.62, "hook", eave=True)
        self.lantern(F, 1.45, -1.3, 2.25)
        self.prop(F, 1.62, .35, 0, .9)
        self.prop(F, -1.6, .45, 0, .75, kind="shell" if self.style == "recife" else None)
        # vara de pescar encostada + boia
        self.cyl("deco", F, (-1.75, .8, 0), (-1.55, .92, 2.2), .028, T["band"], n=4)
        self._note(F, ("bait_1..12", F((0, 0, 3.9))))
        return F

    def armory(self, cx, cy, yaw, **kw):
        """Armaria em L: expositor em degraus (armas deitadas, de lado para o comprador) + balcao lateral."""
        T = self.T
        F = self.site(cx, cy, yaw, 5.4, 4.2, **kw)
        xr, hw = -.75, 1.78
        y0, run, rise, h0 = -.75, .45, .33, .40
        prof, cols = [(y0, 0)], []
        for k in range(5):
            prof += [(y0 + run * k, h0 + rise * k), (y0 + run * (k + 1), h0 + rise * k)]
            cols += [T["planks"][k % len(T["planks"])], T["mat"]]
        prof.append((y0 + run * 5, 0))
        cols += [T["skirt"], T["skirt"]]
        self.extrude_x("solid", F, xr - hw, xr + hw, prof, cols, cap=T["skirt"])
        for sx in (-1, 1):   # laterais do expositor
            xs = xr + sx * (hw + .05)
            self.extrude_x("solid", F, xs - .05, xs + .05, [(y0 - .06, 0), (y0 - .06, h0 + .2), (y0 + run * 4.6, h0 + rise * 5 + .25),
                                                           (y0 + run * 5 + .08, h0 + rise * 5 + .25), (y0 + run * 5 + .08, 0)], T["planks"][0])
        for k in range(5):   # friso na quina de cada degrau
            self.box("deco", F, (xr, y0 + run * k, h0 + rise * k - .02), (hw * 2, .05, .06), T["ridge"])
        for k in range(5):
            yy, zz = y0 + run * (k + .5), h0 + rise * k
            self.marker(f"gun_{k + 1}", F, (xr - .89, yy, zz))
            self.marker(f"gun_{k + 6}", F, (xr + .89, yy, zz))
        for i in range(4):   # parede dos fundos
            self.box("solid", F, (0, 1.72, .33 + i * .66), (5.0 + .1 * (i % 2), .1, .65), T["planks"][(i * 2 + 1) % len(T["planks"])])
        # balcao de acessorios + upgrades, de lado (olha para -x)
        S = Frame(F((2.02, -.82, 0)), F.yaw - 90)
        lv = self.counter(S, 0, -.45, 2.25)
        for i in range(4):
            self.marker(f"att_{i + 1}", S, ((i - 1.5) * .47, lv[0][0], lv[0][1]))
        for name, dx in (("att_5", -.8), ("att_6", -.36), ("upg_sharp", .2), ("upg_ammo", .76)):
            self.marker(name, S, (dx, lv[1][0], lv[1][1]))
        for dx in (.2, .76):  # tapetinho marcando os upgrades
            self.face("deco", S, [(dx - .2, lv[1][0] - .17, lv[1][1] + .004), (dx + .2, lv[1][0] - .17, lv[1][1] + .004),
                                  (dx + .2, lv[1][0] + .17, lv[1][1] + .004), (dx - .2, lv[1][0] + .17, lv[1][1] + .004)],
                      T["accent"], toward=(0, 0, 1))
        # alvo na parede dos fundos
        for r, col, lay in ((.5, T["accent2"], 0), (.34, T["accent"], 1), (.17, T["accent2"], 2)):
            self.face("deco", F, [(1.95 + r * cos(tau * i / 8), 1.66 - .008 * lay, 1.75 + r * sin(tau * i / 8)) for i in range(8)],
                      col, toward=(0, -1, 0))
        self._canopy(F, -2.85, 2.85, -2.08, 2.05, 2.75, .85)
        self.sign(F, xr, -2.1, 3.12, "gun", 1.2, .85, eave=True)
        self.lantern(F, -2.3, -1.9, 2.7)
        self.prop(F, 2.05, 1.0, 0, 1.0, kind="crate" if self.style == "cemiterio" else None)
        self._note(F, ("gun_1..10\natt_1..6  upg_*", F((0, 0, 5.2))))
        return F

    def store(self, cx, cy, yaw, **kw):
        T = self.T
        F = self.site(cx, cy, yaw, 5.2, 2.7, **kw)
        xc = -.95
        lv = self.counter(F, xc, -.78, 2.25)
        for i in range(4):
            self.marker(f"store_{i + 1}", F, (xc + (i - 1.5) * .47, lv[0][0], lv[0][1]))
            self.marker(f"store_{i + 5}", F, (xc + (i - 1.5) * .47, lv[1][0], lv[1][1]))
        self._canopy(F, -2.55, .65, -1.42, 1.3, 2.3, .7)
        self.box("solid", F, (xc, .98, .55), (2.5, .08, 1.0), T["planks"][0])
        self.box("deco", F, (xc, .96, 1.07), (2.6, .12, .08), T["ridge"])
        self.sign(F, xc, -1.44, 2.62, "bag", eave=True)
        self.lantern(F, -2.1, -1.3, 2.25)
        # suporte de varas (ceu aberto: 2 m livres acima)
        xs, ys = 1.7, .35
        self.box("solid", F, (xs, ys, .15), (1.25, .5, .3), T["planks"][2], bevel=.04, top=T["top"][0])
        for sx in (-1, 1):
            self.post(F, xs + sx * .55, ys + .42, 0, 1.55)
        self.box("deco", F, (xs, ys + .42, 1.3), (1.3, .08, .1), T["ridge"])
        for rx in (-.26, .26):
            for sx in (-1, 1):
                self.box("deco", F, (xs + rx + sx * .09, ys + .3, 1.3), (.05, .2, .06), T["band"])
        self.marker("rod_1", F, (xs - .26, ys, .30))
        self.marker("rod_2", F, (xs + .26, ys, .30))
        self.prop(F, .1, .55, 0, .85, kind="crate" if self.style == "cemiterio" else None)
        self._note(F, ("store_1..8\nrod_1..2", F((0, 0, 4.1))))
        return F

    def motor_dock(self, cx, cy, yaw, z, w=5.8, d=2.4):
        """Deque sobre estacas colado ao pier; a frente (-y local) encosta no pier."""
        T = self.T
        F = Frame((cx, cy, z), yaw)
        n = round(w / .5)
        for i in range(n):
            self.box("solid", F, (-w / 2 + w / n * (i + .5), .02 * sin(i * 1.7), -.1), (w / n - .012, d + .05 * cos(i * 2.3), .2),
                     T["planks"][(i * 3) % len(T["planks"])])
        for y in (-d / 2 + .2, d / 2 - .2):
            self.box("solid", F, (0, y, -.3), (w - .1, .2, .22), T["skirt"])
        for x in (-w / 2 + .12, 0, w / 2 - .12):
            fx, fy = F.xy(x, d / 2 - .1)
            zb = min(self.floor(fx, fy), z - .5) - .4 - z
            top = .45 if x else -.2
            self.cyl("solid", F, (x, d / 2 - .05, zb), (x, d / 2 - .05, top), .15, T["post"] if self.style != "recife" else T["skirt"], n=6, caps="t")
        for a, b in ((-w / 2 + .12, 0), (0, w / 2 - .12)):   # corda
            pts = [(a + (b - a) * t, d / 2 - .05, .36 - .5 * t * (1 - t) - (.56 * t if b == 0 else .56 * (1 - t))) for t in (0, .25, .5, .75, 1)]
            for p, q in zip(pts, pts[1:]):
                self.cyl("deco", F, p, q, .03, T["top"][0], n=3, caps="")
        for i, x in enumerate((-1.9, -.5, .9)):      # cavaletes
            yb = .38
            self.box("solid", F, (x, yb, .72), (.62, .2, .16), T["top"][i % 2])
            for sx in (-1, 1):
                for sy in (-1, 1):
                    self.cyl("solid", F, (x + sx * .34, yb + sy * .3, 0), (x + sx * .24, yb + sy * .05, .66), .05, T["planks"][0], n=4, caps="")
            self.box("deco", F, (x, yb, .32), (.6, .07, .07), T["planks"][0])
            self.marker(f"dock_{i + 1}", F, (x, yb, .80))
        self.prop(F, 2.25, .4, 0, .95, kind="barrel" if self.style != "geleira" else "crate")
        hz = .76 if self.style != "geleira" else .57 + .04
        self.marker("dock_radar", F, (2.25, .4, hz))
        px = -w / 2 + .12
        self.cyl("solid", F, (px, d / 2 - .05, .4), (px, d / 2 - .05, 2.75), .075, T["post"], n=6)
        self.sign(F, px + .62, d / 2 - .1, 2.35, "prop", .95, .8)
        self.lantern(F, w / 2 - .12, d / 2 - .05, .97)
        self._note(F, ("dock_1..3\ndock_radar", F((0, 0, 3.8))))
        return F

    def casino(self, cx, cy, yaw, **kw):
        T = self.T
        w, d = 6.6, 5.4
        F = self.site(cx, cy, yaw, w, d, **kw)
        for a, b in (((-2.5, -2), (2.5, -1.88)), ((-2.5, 1.88), (2.5, 2)), ((-2.5, -2), (-2.38, 2)), ((2.38, -2), (2.5, 2))):
            self.face("deco", F, [(a[0], a[1], .004), (b[0], a[1], .004), (b[0], b[1], .004), (a[0], b[1], .004)], T["accent"], toward=(0, 0, 1))
        for sx in (-1, 1):
            for sy in (-1, 1):
                self.face("deco", F, [(sx * 2.44 + u, sy * 1.94 + v, .006) for u, v in ((-.2, 0), (0, -.2), (.2, 0), (0, .2))],
                          T["accent2"], toward=(0, 0, 1))
        corners = [(-3.05, -2.45), (3.05, -2.45), (3.05, 2.45), (-3.05, 2.45)]
        for x, y in corners:
            self.post(F, x, y, 0, 2.9 if y > 0 else 2.3)
        for x, y in corners[:2]:
            self.cyl("glow", F, (x, y, 2.32), (x, y, 2.58), .11, T["glow"], r2=.13, top=T["glow2"])
            self.cyl("deco", F, (x, y, 2.58), (x, y, 2.7), .15, T["metal"], r2=.03)
        # painel de fundo com os dados
        self.box("solid", F, (0, 2.5, 2.15), (2.5, .1, 1.3), T["planks"][0])
        for x in (-1.1, 1.1):
            self.post(F, x, 2.56, 0, 2.8)
        self.sign(F, 0, 2.44, 2.15, "dice", 1.7, 1.15)
        # bandeirolas
        lines = [(corners[3], corners[0], 2.85, 2.25), (corners[2], corners[1], 2.85, 2.25), ((-1.1, 2.5), (-3.05, 2.45), 2.75, 2.85),
                 ((1.1, 2.5), (3.05, 2.45), 2.75, 2.85)]
        k = 0
        for a, b, za, zb in lines:
            m = 6 if abs(a[1] - b[1]) > 1 else 3
            pts = [(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, za + (zb - za) * t - .9 * t * (1 - t)) for t in [i / m for i in range(m + 1)]]
            for p, q in zip(pts, pts[1:]):
                self.cyl("deco", F, p, q, .018, T["band"], n=3, caps="")
                mid = ((p[0] + q[0]) / 2, (p[1] + q[1]) / 2, (p[2] + q[2]) / 2 - .34)
                self.face("cloth", F, [p, q, mid], T["cloth"][k % len(T["cloth"])], toward=(-1, 0, 0), double=True)
                k += 1
        self.marker("roulette", F, (0, 0, 0))
        self.marker("npc_3", F, (0, 1.55, 0))
        self.proxies.append(("roulette", F, 0, 0))
        self._note(F, ("roulette\nnpc_3", F((0, 0, 4.6))))
        return F

    def grill(self, x, y, yaw):
        T, st = self.T, self.style
        z = min(self.floor(x, y), self.floor(*Frame((x, y, 0), yaw).xy(0, .95)))
        F = Frame((x, y, self.floor(x, y)), yaw)
        if st == "recife":      # fogao de pedra de coral
            self.box("solid", F, (0, 0, .2), (1.45, .9, .6), T["stone"][0], bevel=.08, top=T["stone"][1])
            self.box("solid", F, (0, 0, .62), (1.25, .72, .36), T["stone"][1], bevel=.06, top=T["iron"])
            self.face("deco", F, [(-.3, -.365, .12), (.3, -.365, .12), (.3, -.365, .4), (0, -.365, .52), (-.3, -.365, .4)], T["iron"], toward=(0, -1, 0))
            self.face("glow", F, [(-.18, -.37, .12), (.18, -.37, .12), (.1, -.37, .26), (0, -.37, .38), (-.1, -.37, .26)], T["coal"], toward=(0, -1, 0))
        elif st == "geleira":   # tambor de ferro sobre pes
            self.extrude_x("solid", F, -.65, .65, [(-.36, .78), (-.3, .5), (-.12, .4), (.12, .4), (.3, .5), (.36, .78)], T["iron"], cap=T["metal"])
            for sx in (-1, 1):
                for sy in (-1, 1):
                    self.cyl("solid", F, (sx * .58, sy * .34, -.15), (sx * .5, sy * .22, .52), .045, T["post"], n=4)
            self.cyl("solid", F, (.55, .3, .7), (.55, .3, 1.75), .075, T["iron"], n=6)
            self.cyl("deco", F, (.55, .3, 1.75), (.55, .3, 1.9), .13, T["iron"], r2=.04, n=6)
        else:                   # meio barril com aros
            self.extrude_x("solid", F, -.62, .62, [(-.38, .78), (-.33, .52), (-.14, .4), (.14, .4), (.33, .52), (.38, .78)],
                           [T["planks"][i % 3] for i in range(6)], cap=T["planks"][1])
            for xx in (-.45, .45):
                self.extrude_x("deco", F, xx - .04, xx + .04, [(-.4, .8), (-.35, .5), (-.15, .38), (.15, .38), (.35, .5), (.4, .8)], T["metal"])
                for sy in (-1, 1):
                    self.box("solid", F, (xx, sy * .3, .18), (.14, .14, .56), T["planks"][0])
        self.face("glow", F, [(-.52, -.26, .825), (.52, -.26, .825), (.52, .26, .825), (-.52, .26, .825)], T["coal"], toward=(0, 0, 1))
        for i in range(6):
            self.box("deco", F, (-.5 + i * .2, 0, .855), (.05, .66, .03), T["iron"])
        for sy in (-1, 1):
            self.box("deco", F, (0, sy * .33, .855), (1.16, .05, .04), T["iron"])
        self.marker("grill", F, (0, 0, .875))
        nx, ny = F.xy(0, .95)
        Fn = Frame((nx, ny, self.floor(nx, ny)), yaw)
        self.marker("npc_grill", Fn, (0, 0, 0))
        # mesinha lateral + placa
        self.box("solid", F, (-1.15, .1, .62), (.7, .6, .08), T["top"][0])
        for sx in (-1, 1):
            for sy in (-1, 1):
                self.cyl("solid", F, (-1.15 + sx * .28, .1 + sy * .22, -.15), (-1.15 + sx * .28, .1 + sy * .22, .6), .04, T["post"], n=4, caps="")
        self.cyl("solid", F, (1.2, .45, -.2), (1.2, .45, 1.9), .07, T["post"], n=5, caps="t")
        self.sign(F, 1.2, .37, 1.62, "fire", .75, .65)
        self._note(F, ("grill\nnpc_grill", F((0, 0, 3.2))))
        return F

    def stepping(self, pts, r=.42):
        """Lajotas/tabuas rasas marcando o caminho entre os pontos (sem colisao, rente ao chao)."""
        T = self.T
        for i, (x, y) in enumerate(pts):
            z = self.floor(x, y)
            F = Frame((x, y, z), i * 37.0)
            rr = r * (1 + .18 * sin(i * 2.3))
            ring = [(rr * cos(tau * k / 6) * 1.25, rr * sin(tau * k / 6) * .8) for k in range(6)]
            hs = [self.floor(*F.xy(u, v)) - z + .035 for u, v in ring]
            col = T["stone"][i % 2] if self.style != "cemiterio" else T["planks"][i % 5]
            self.add("deco", [F((u, v, h)) for (u, v), h in zip(ring, hs)] + [F((0, 0, .09))],
                     [(k, (k + 1) % 6, 6) for k in range(6)], col)

    def _note(self, F, label):
        tris = sum(len(f) - 2 for vs, fs, cs in self.g.values() for f in fs)
        print(f"[lojas] {label[0].split()[0]:12s} {tris - self._k:5d} tri")
        self._k = tris
        self.labels.append(label)
        self.stations.append((label[0].split()[0].split("_")[0], F))

    def closeups(self, folder, prefix, size=(1100, 720)):
        """Fotos de perto de cada ponto (so para conferir a modelagem)."""
        for o in [o for o in bpy.data.objects if o.name.startswith("_dbg_label")]:
            bpy.data.objects.remove(o, do_unlink=True)
        for name, F in self.stations:
            a = math.degrees(math.atan2(-F.c, F.s)) + (-32 if name == "gun" else 28)
            t = F((0, 0, 1.2))
            dist = {"gun": 13, "roulette": 15, "grill": 8, "dock": 12, "bld": 26}.get(name, 10.5)
            H.render_preview(f"{folder}/{prefix}_{name}.png", tuple(t), dist, 30, a, size=size, lens=35, water=False)

    # ------------------------------------------------------------ saida
    def finish(self):
        self.objs = []
        for key, (vs, fs, cs) in self.g.items():
            if not fs:
                continue
            name, mat, col = self.GROUPS[key]
            me = bpy.data.meshes.new(name)
            me.from_pydata(vs, [], fs)
            me.update()
            o = H.new_obj(name, me, mat, col)
            H.paint(o, lambda p, n, f, cs=cs: cs[f.index])
            self.objs.append(o)
        self.tris = sum(len(f) - 2 for vs, fs, cs in self.g.values() for f in fs)
        print(f"[lojas] {self.tris} triangulos novos, {len(self.objs)} objetos, {len(self.markers)} marcadores")
        for name, p, rot in self.markers:
            print(f"[lojas] M {name:11s} pos=({p.x:7.2f},{p.y:7.2f},{p.z:5.2f}) rot={rot:7.1f}")
        return self.objs

    def _dbg(self, name, build):
        saved = self.g
        self.g = {"d": ([], [], [])}
        build()
        vs, fs, cs = self.g["d"]
        self.g = saved
        me = bpy.data.meshes.new(name)
        me.from_pydata(vs, [], fs)
        me.update()
        o = H.new_obj(name, me, "default", "none")
        H.paint(o, lambda p, n, f: cs[f.index])
        return o

    def preview(self, path, target, dist, elev, azim, lens=40, size=(1600, 1000), label_size=.62):
        W = Frame((0, 0, 0))
        for o in [o for o in bpy.data.objects if o.name.startswith("_dbg_l")]:
            bpy.data.objects.remove(o, do_unlink=True)

        def balls():
            for name, p, rot in self.markers:
                key = name.split("_")[0]
                col = MARK_COLORS.get(key, "#ffffff")
                a = math.radians(rot)
                fx, fy = -sin(a), cos(a)
                if key == "npc":
                    self.cyl("d", W, p + V((0, 0, .05)), p + V((0, 0, 1.2)), .26, col, r2=.2, n=7)
                    self.box("d", W, tuple(p + V((0, 0, 1.42))), (.4, .4, .4), "#fdc587", yaw=rot)
                    self.box("d", W, tuple(p + V((fx * .21, fy * .21, 1.45))), (.12, .12, .1), "#29313b", yaw=rot)
                    continue
                if key == "rod":
                    self.cyl("d", W, p, p + V((0, 0, 2.0)), .03, col, n=4)
                r = .2 if key in ("dock", "grill", "roulette") else .1
                self.cyl("d", W, p + V((0, 0, .0)), p + V((0, 0, r)), .01, col, r2=r, n=4)
                self.cyl("d", W, p + V((0, 0, r)), p + V((0, 0, 2 * r)), r, col, r2=.01, n=4)
                # setinha para onde o item olha
                self.cyl("d", W, p + V((0, 0, r)), p + V((fx * r * 2.4, fy * r * 2.4, r)), r * .35, "#ffffff", r2=.005, n=4)
            for kind, F, pw, pd in self.proxies:
                if kind == "bld":           # gabarito do predio: so as arestas
                    c = [(-pw / 2, -pd / 2), (pw / 2, -pd / 2), (pw / 2, pd / 2), (-pw / 2, pd / 2)]
                    for (ax, ay), (bx, by) in zip(c, c[1:] + c[:1]):
                        self.cyl("d", F, (ax, ay, 0), (ax, ay, 3.2), .05, "#fff7a1", n=4)
                        for zz in (.06, 3.2):
                            self.cyl("d", F, (ax, ay, zz), (bx, by, zz), .05, "#fff7a1", n=4)
                    self.cyl("d", F, (0, -pd / 2, .1), (0, -pd / 2 - 1.6, .1), .35, "#d0594f", r2=.01, n=4)   # frente
                    continue
                self.box("d", F, (0, 0, .78), (3.0, 2.0, .12), "#29795a", top="#3baa7e")
                self.cyl("d", F, (-.8, 0, .84), (-.8, 0, .93), .6, "#795328", n=10, top="#d0594f")
                for sx in (-1, 1):
                    for sy in (-1, 1):
                        self.box("d", F, (sx * 1.3, sy * .8, .36), (.16, .16, .72), "#795328")
        self._dbg("_dbg_lojas_marcadores", balls)
        a, e = math.radians(azim), math.radians(elev)
        tv = V(target)
        cam = tv + V((cos(a) * cos(e), sin(a) * cos(e), sin(e))) * dist
        quat = (tv - cam).to_track_quat('-Z', 'Y')
        for text, pos in self.labels:
            cu = bpy.data.curves.new("_dbg_txt", "FONT")
            cu.body = text
            cu.align_x = "CENTER"
            cu.align_y = "CENTER"
            cu.space_line = .85
            cu.size = label_size
            tmp = bpy.data.objects.new("_dbg_tmp", cu)
            bpy.context.scene.collection.objects.link(tmp)
            bpy.context.view_layer.update()
            me = bpy.data.meshes.new_from_object(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()))
            bpy.data.objects.remove(tmp, do_unlink=True)
            o = H.new_obj("_dbg_label", me, "default", "none")
            o.rotation_euler = quat.to_euler()
            o.location = pos
            H.set_color(o, "#ffffff")
            xs = [v.co.x for v in me.vertices]
            ys = [v.co.y for v in me.vertices]
            x0, x1, y0, y1 = min(xs) - .2, max(xs) + .2, min(ys) - .16, max(ys) + .16
            bm = bpy.data.meshes.new("_dbg_plate")
            bm.from_pydata([(x0, y0, -.03), (x1, y0, -.03), (x1, y1, -.03), (x0, y1, -.03)], [], [(0, 1, 2, 3)])
            bm.update()
            b = H.new_obj("_dbg_label_bg", bm, "default", "none")
            b.rotation_euler = quat.to_euler()
            b.location = pos
            H.set_color(b, "#29313b")
        bpy.context.view_layer.update()
        H.render_preview(path, target, dist, elev, azim, size=size, lens=lens, water=False)

    def plan(self, path, center=(0, -12), span=48):
        """Vista de cima com grade de 5 m (so para planejar)."""
        W = Frame((0, 0, 0))

        def grid():
            for i in range(-7, 8):
                c = "#d0594f" if i == 0 else ("#ffffff" if i % 2 == 0 else "#29313b")
                self.box("d", W, (i * 5, 0, 22), (.07, 80, .02), c)
                self.box("d", W, (0, i * 5, 22), (80, .07, .02), c)
        self._dbg("_dbg_grid", grid)
        for i in range(-6, 7):
            for txt, pos in ((str(i * 5), (i * 5 + .2, center[1] - span * .29, 22.1)), (str(i * 5), (center[0] - span * .48, i * 5 + .2, 22.1))):
                cu = bpy.data.curves.new("_dbg_txt", "FONT")
                cu.body = txt
                cu.size = 1.0
                tmp = bpy.data.objects.new("_dbg_tmp", cu)
                bpy.context.scene.collection.objects.link(tmp)
                bpy.context.view_layer.update()
                me = bpy.data.meshes.new_from_object(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()))
                bpy.data.objects.remove(tmp, do_unlink=True)
                o = H.new_obj("_dbg_gl", me, "default", "none")
                o.location = pos
                H.set_color(o, "#fff7a1")
        dist = 300
        lens = 36 * dist / span
        H.render_preview(path, (center[0], center[1], 0), dist, 89.9, -90, size=(1600, 1000), lens=lens, water=False)


def ascii_map(floor, x0=-22, x1=22, y0=-24, y1=4):
    """Mapa de alturas (dm) em texto, para planejar onde cabem as construcoes."""
    print("[map]      " + "".join(f"{x:4d}" for x in range(x0, x1 + 1, 2)))
    for y in range(y1, y0 - 1, -1):
        row = "".join(f"{round(floor(x, y) * 10):4d}" for x in range(x0, x1 + 1, 2))
        print(f"[map] {y:4d} {row}")
