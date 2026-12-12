"""Storyboards das lutas -> build/previews/boss_fights_<chefe>.png

Uso: blender --background --factory-startup --python blender/bosses/storyboard.py -- [jamanta coruja megalodon minis]
Cada linha = um ataque; colunas = AVISO (telegrafia) -> GOLPE -> RECUPERACAO. Chefes na escala do jogo, humano 1,8 m.
"""
import bpy, math, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bosslib as B
import fx as FX
import anims as A
from bosslib import H, V, D, Matrix, Fx

SCALE = {"jamanta": 4.6, "coruja": 1.42, "megalodon": 8.64}
FWD = {"jamanta": 180.0, "megalodon": 180.0, "coruja": 90.0}     # gira o modelo para +X = frente
IDS = {"jamanta": 204, "coruja": 214, "megalodon": 225}
_rigs, _clips = {}, {}

SEA = (0.06, 0.24, 0.40)
SNOW = (0.62, 0.72, 0.80)


def boss(key, clip=None, t=0.0, loc=(0, 0, 0), yaw=0.0, pitch=0.0, roll=0.0, scale=None):
    info = A.BOSSES[IDS[key]]
    if key not in _rigs:
        _rigs[key] = B.Rig(info["base"]); _clips[key] = info["clips"]()
    rig = _rigs[key]
    rots = _clips[key][clip]["pose"](t) if clip else {}
    xf = B.xform(loc, yaw, pitch, roll) @ Matrix.Rotation(D(FWD[key]), 4, 'Z')
    return B.load_htfm(info["model"], rig, rig.fk(rots), scale=scale or SCALE[key], xf=xf, suffix="_sb")


def model(name, loc=(0, 0, 0), yaw=0.0, pitch=0.0, roll=0.0, scale=1.0):
    return B.load_htfm(name, scale=scale, xf=B.xform(loc, yaw, pitch, roll) @ Matrix.Rotation(D(180), 4, 'Z'), suffix="_sb")


def fx(name, loc=(0, 0, 0), scale=1.0, yaw=0.0, tilt=0.0, sc3=None):
    f = FX.BUILDERS[name]()
    if sc3:
        f = f.scaled(*sc3)
    xf = Matrix.Translation(V(loc)) @ Matrix.Rotation(D(yaw), 4, 'Z') @ Matrix.Rotation(D(tilt), 4, 'X')
    return f.build(xf=xf, scale=scale, suffix="_sb")


def sector(loc, r0, r1, a0, a1, color="#ff3b2f", yaw=0.0):
    f = Fx("_setor")
    f.quad_strip_ring(r0, r1, 0.06, 0.06, 16, color, a0=a0, a1=a1)
    f.quad_strip_ring(r1 - 0.25, r1, 0.09, 0.09, 16, "#ff8a3c", a0=a0, a1=a1)
    f.build(xf=Matrix.Translation(V(loc)) @ Matrix.Rotation(D(yaw), 4, 'Z'), suffix="_sb")


def strip(a, b, width, color="#ff3b2f"):
    a, b = V(a), V(b)
    d = (b - a).normalized(); n = V((-d.y, d.x, 0)) * width / 2
    f = Fx("_faixa")
    f.prism([a - n, b - n, b + n, a + n], 0.05, color)
    f.build(suffix="_sb")


def shot(path, cap, ground, target, dist, elev, azim, lens=40, size=(900, 560)):
    B.flat("_chao", 900, (target[0], target[1], 0), ground)
    B.setup_render()
    sc = bpy.context.scene
    cd = bpy.data.cameras.new("_cam"); cd.lens = lens; cd.clip_start = 0.05; cd.clip_end = 5000
    cam = bpy.data.objects.new("_cam", cd); sc.collection.objects.link(cam)
    a, e = D(azim), D(elev); tv = V(target)
    cam.location = tv + V((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e))) * dist
    cam.rotation_euler = (tv - cam.location).to_track_quat('-Z', 'Y').to_euler()
    # legenda presa na camera
    cu = bpy.data.curves.new("_txt", 'FONT'); cu.body = cap; cu.size = 0.026; cu.extrude = 0.0
    tx = bpy.data.objects.new("_txt", cu); sc.collection.objects.link(tx)
    tx.parent = cam
    hw = 0.5 * 36.0 / lens
    tx.location = (-hw + 0.02, -hw * size[1] / size[0] + 0.02, -1.0)
    m = bpy.data.materials.new("_txtm"); m.use_nodes = True
    img = bpy.data.images.new("_txtc", 4, 4); img.pixels = [1.0] * 64
    tex = m.node_tree.nodes.new("ShaderNodeTexImage"); tex.image = img
    m.node_tree.links.new(tex.outputs["Color"], m.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
    cu.materials.append(m)
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def board(key, panels, cols=3):
    files = []
    for i, (cap, ground, cam, fn) in enumerate(panels):
        H.clear_scene()
        for c in list(bpy.data.curves):
            bpy.data.curves.remove(c)
        fn()
        p = os.path.join(B.PREV, f"_tmp_sb_{key}_{i:02d}.png")
        shot(p, cap, ground, *cam)
        files.append(p)
    B.stack(os.path.join(B.PREV, f"boss_fights_{key}.png"), files, cols=cols)


# ================================================================== JAMANTA
def jamanta():
    P = []
    cam = ((0, 0, 4), 62, 24, -62)
    def a1():
        boss("jamanta", "MergulhoSalto", 0.85, (-13, 5, 10.5), yaw=-20, pitch=30)
        fx("fx_aviso_impacto", (0, 0, 0.1), 9); B.boat((0, 0, 0.2), 20); B.human((0.3, 0, 0.75)); fx("fx_respingo", (-20, 8, 3.2), 3.4)
    def a2():
        boss("jamanta", "MergulhoQueda", 0.2, (-2.5, 1, 9), yaw=-20, pitch=-62)
        fx("fx_aviso_impacto", (0, 0, 0.1), 9); B.boat((11, -6, 0.2), 60); B.human((11, -6, 0.75))
    def a3():
        boss("jamanta", "MergulhoImpacto", 0.12, (0, 0, 0.6), yaw=-20, pitch=-6)
        fx("fx_onda_choque", (0, 0, 0.2), sc3=(13, 13, 5)); fx("fx_respingo", (-5, 4, 4.2), 4.5); B.boat((15, -8, 0.9), 75); B.human((15, -8, 1.5))
    P += [("1A  MERGULHO-TROVAO  aviso: salta, circulo vermelho trava no alvo (0,9 s)", SEA, cam, a1),
          ("1B  queda em V fechado  (55 dano, raio 9 m)", SEA, cam, a2),
          ("1C  impacto: onda de choque + respingo; 1,2 s parada na superficie", SEA, cam, a3)]
    cam = ((2, 0, 5), 66, 26, -70)
    pts = [(10, -6), (16, 2), (6, 6), (20, -10)]
    def b1():
        boss("jamanta", "Tempestade", 0.5, (-14, 4, 0.4), yaw=-15, pitch=10)
        for p in pts: fx("fx_aviso_raio", (p[0], p[1], 0.1), 3.0)
        B.boat((10, -6, 0.2), 30); B.human((10, -6, 0.75))
    def b2():
        boss("jamanta", "Tempestade", 1.38, (-14, 4, 0.4), yaw=-15, pitch=12)
        for p in pts: fx("fx_aviso_raio", (p[0], p[1], 0.1), 3.0); fx("fx_raio", (p[0], p[1], 12), 1.0, yaw=p[0] * 40)
        B.boat((13.5, -1.5, 0.2), 50); B.human((13.5, -1.5, 0.75))
    def b3():
        boss("jamanta", None, 0, (-10, 6, -0.3), yaw=20)
        for p in pts: fx("fx_respingo", (p[0], p[1], 1.2), 1.3)
        B.boat((15, 0, 0.2), 60); B.human((15, 0, 0.75))
    P += [("2A  TEMPESTADE  aviso: canaliza, circulos amarelos 1,4 s (fase 2: 1,0 s)", SEA, cam, b1),
          ("2B  raios caem nos circulos  (35 dano, raio 3 m)", SEA, cam, b2),
          ("2C  volta a nadar em circulo; proxima em 9 s", SEA, cam, b3)]
    cam = ((0, 0, 3), 52, 28, -60)
    def c1():
        boss("jamanta", "Descarga", 0.85, (0, 0, 1.2)); fx("fx_aviso_raio", (0, 0, 0.1), 11); B.human((-3, -8.5, 0), color="#ff6a00"); B.human((6, -7, 0), color="#3aa0ff")
    def c2():
        boss("jamanta", "Descarga", 1.1, (0, 0, 1.0)); fx("fx_descarga", (0, 0, 0.1), 11); B.human((-3.4, -9.5, 1.2)); B.human((9, -11, 0), color="#3aa0ff")
    def c3():
        boss("jamanta", "Descarga", 1.5, (0, 0, 0.8)); B.human((-5, -15, 0)); B.human((10, -13, 0), color="#3aa0ff")
    P += [("3A  DESCARGA  aviso: asas sobem tremendo, brilho pisca 1,0 s", SEA, cam, c1),
          ("3B  redoma eletrica  (30 dano + empurrao, raio 11 m)", SEA, cam, c2),
          ("3C  recuperacao 0,8 s; recarga 9 s", SEA, cam, c3)]
    cam = ((2, 0, 2), 56, 50, -90)
    def d1():
        boss("jamanta", "Chicote", 0.55, (0, 0, 1.0), roll=20); sector((0, 0, 0), 5, 15, -65, 65, yaw=180); B.human((-11, 3, 0))
    def d2():
        boss("jamanta", "Chicote", 0.78, (0, 0, 1.0), yaw=95, roll=10); sector((0, 0, 0), 5, 15, -65, 65, yaw=180); B.human((-11, 3, 1.6))
    def d3():
        boss("jamanta", "Chicote", 1.2, (0, 0, 1.0), yaw=180, roll=-6); B.human((-17, 6, 0))
    P += [("4A  CAUDA-CHICOTE  aviso: inclina 0,6 s, setor atras (alvo nas costas)", SEA, cam, d1),
          ("4B  giro de 180 graus em 0,35 s  (28 dano, 15 m; pular desvia)", SEA, cam, d2),
          ("4C  termina de frente para quem estava atras", SEA, cam, d3)]
    board("jamanta", P)


# ================================================================== CORUJA
def coruja():
    P = []
    cam = ((1, 0, 3.5), 29, 20, -60)
    def a1():
        boss("coruja", "RasanteAviso", 0.9, (-10, 0, 8), pitch=-10)
        fx("fx_faixa_rasante", (3, 0, 0.06), yaw=-90, sc3=(6, 40, 1)); fx("fx_sombra_rasante", (-10, 0, 0.12), 7, yaw=-90); B.human((4, 0, 0))
    def a2():
        boss("coruja", "Rasante", 0.1, (2, 0, 2.4))
        fx("fx_faixa_rasante", (3, 0, 0.06), yaw=-90, sc3=(6, 40, 1)); fx("fx_sombra_rasante", (2, 0, 0.12), 7, yaw=-90); B.human((5, -4.6, 0))
    def a3():
        boss("coruja", "RasanteSaida", 0.2, (11, 0, 5.5), pitch=30); B.human((5, -4.6, 0))
    P += [("1A  RASANTE  aviso: grito + faixa e sombra no chao 1,2 s", SNOW, cam, a1),
          ("1B  passada reta de 40 m a 34 m/s  (40 dano, faixa de 6 m)", SNOW, cam, a2),
          ("1C  sobe devagar 2 s: janela de dano", SNOW, cam, a3)]
    cam = ((0, 1, 7.5), 29, 12, -65)
    pts = [(0, 0), (4.5, -3), (-4, -2.5), (2, 4.5), (-5, 4)]
    def b1():
        boss("coruja", "ChuvaAviso", 0.9, (0, 3, 13), yaw=-80)
        for p in pts: fx("fx_aviso_gelo", (p[0], p[1], 0.06), 2.2)
        B.human((0, 0, 0))
    def b2():
        boss("coruja", "Chuva", 0.15, (0, 3, 13), yaw=-80)
        for i, p in enumerate(pts):
            fx("fx_aviso_gelo", (p[0], p[1], 0.06), 2.2); fx("fx_estalactite", (p[0], p[1], 3.0 + 2.2 * i), 1.6, tilt=-90)
            fx("fx_pena_gelo", (p[0] + 1.2, p[1] + 0.8, 9 + i), 1.4, tilt=-80, yaw=40 * i)
        B.human((2.2, -0.6, 0))
    def b3():
        boss("coruja", None, 0, (6, 6, 12), yaw=30)
        for i, p in enumerate(pts): fx("fx_estalactite", (p[0], p[1], 0.75), 1.6, tilt=-90 + 12 * (i - 2), yaw=70 * i)
        B.human((2.4, -1.2, 0))
    P += [("2A  CHUVA DE ESTALACTITES  aviso: paira em pe, circulos 1,0 s", SNOW, cam, b1),
          ("2B  gelo cai nos circulos  (22 dano cada; 5, fase 2: 9)", SNOW, cam, b2),
          ("2C  estalactites ficam cravadas 6 s (cobertura contra o grito)", SNOW, cam, b3)]
    cam = ((0, 0, 4), 27, 16, -68)
    def c1():
        boss("coruja", "Grito", 0.75, (-7, 0, 7), pitch=-8); fx("fx_aviso_gelo", (-7, 0, 0.06), 16); B.human((5, -1, 0)); B.human((7, 4, 0), color="#3aa0ff")
    def c2():
        boss("coruja", "Grito", 1.0, (-7, 0, 7), pitch=-12)
        for i, s in enumerate((2.2, 4.0, 6.0)): fx("fx_grito", (-4.2 + 3.6 * i, 0, 6.2 - 1.6 * i), s, yaw=-90, tilt=-18)
        fx("fx_aviso_gelo", (-7, 0, 0.06), 16); B.human((5, -1, 0), color="#9fe8ff"); B.human((7, 4, 0), color="#9fe8ff")
    def c3():
        boss("coruja", "Grito", 1.8, (-7, 0, 7.5)); B.human((5.5, -1.4, 0), color="#9fe8ff"); B.human((8, 5, 0), color="#9fe8ff")
    P += [("3A  GRITO GELIDO  aviso: inspira 0,8 s, circulo de 16 m", SNOW, cam, c1),
          ("3B  grito: lento 50% por 3,5 s (quem tem linha de visao)", SNOW, cam, c2),
          ("3C  recupera 0,5 s e emenda rasante na fase 2", SNOW, cam, c3)]
    cam = ((0, 0, 5.5), 25, 12, -70)
    def d1():
        boss("coruja", "Rasante", 0.1, (-10, 0, 9), pitch=-38); fx("fx_aviso_impacto", (0, 0, 0.06), 2.5); B.human((0, 0, 0))
    def d2():
        boss("coruja", "Garras", 0.3, (-1.6, 0, 3.6), pitch=10); B.human((0.4, 0, 1.2))
    def d3():
        boss("coruja", "RasanteSaida", 0.66, (6, 0, 11), pitch=25); B.human((2, 0, 7.5)); fx("fx_aviso_impacto", (3, 0, 0.06), 2.0)
    P += [("4A  GARRAS (fase 2)  mergulho no alvo, circulo vermelho 1,0 s", SNOW, cam, d1),
          ("4B  agarra: 15 dano e arremessa para cima", SNOW, cam, d2),
          ("4C  solta: jogador cai (queda controlada); atirar cancela", SNOW, cam, d3)]
    board("coruja", P)


# ================================================================== MEGALODON
def megalodon():
    P = []
    cam = ((0, 0, 6), 70, 20, -65)
    def a1():
        fx("fx_aviso_impacto", (0, 0, 0.1), 8); B.boat((0, 0, 0.2), 20); B.human((0.3, 0, 0.75))
        fx("fx_barbatana", (-11, 7, 0.3), 2.2, yaw=-120, tilt=0); fx("fx_respingo", (0, 0, 0.6), 0.8); fx("fx_respingo", (3, 2, 0.5), 0.6); fx("fx_respingo", (-2.5, -2, 0.5), 0.7)
    def a2():
        boss("megalodon", "Bote", 0.3, (0, 0, 7), yaw=-20, pitch=62, roll=8); fx("fx_respingo", (-3, 1, 5.5), 6.0)
        fx("fx_aviso_impacto", (0, 0, 0.1), 8); B.boat((12, -7, 0.2), 60); B.human((12, -7, 0.75))
    def a3():
        boss("megalodon", "BoteQueda", 0.4, (6, -2, 1.0), yaw=-20, roll=40)
        fx("fx_onda_choque", (6, -2, 0.2), sc3=(13, 13, 5)); fx("fx_respingo", (6, -2, 5.0), 5.5); B.boat((17, -10, 0.9), 70); B.human((17, -10, 1.5))
    P += [("1A  BOTE  aviso: barbatana afunda, bolhas e circulo 1,3 s", SEA, cam, a1),
          ("1B  salta de baixo do alvo  (contato 45)", SEA, cam, a2),
          ("1C  cai de barriga: explosao  (60 dano, raio 8 m); 1,5 s parado", SEA, cam, a3)]
    cam = ((2, 0, 4), 62, 22, -75)
    def b1():
        boss("megalodon", "MordidaAviso", 0.75, (-18, 0, -1.5), yaw=0, pitch=6); strip((-8, 0, 0.08), (22, 0, 0.08), 0.5); B.human((14, 0, 0)); fx("fx_respingo", (-24, 0, 1.2), 1.4)
    def b2():
        boss("megalodon", "Mordida", 0.06, (2, 0, -1.2), pitch=4); fx("fx_respingo", (-9, 2.5, 2.2), 2.4); fx("fx_respingo", (-9, -2.5, 2.2), 2.4); B.human((14, -5.5, 0))
        strip((-8, 0, 0.08), (22, 0, 0.08), 0.5)
    def b3():
        boss("megalodon", "Arrasto", 0.5, (16, 3, -1.0), yaw=25, pitch=8); B.human((24.2, 7.0, 1.3)); fx("fx_respingo", (22, 6, 1.6), 1.8)
    P += [("2A  MORDIDA QUE ARRASTA  aviso: enrola a cauda e rosna 0,9 s", SEA, cam, b1),
          ("2B  investida reta de 30 m  (nao corrige nos ultimos 60%)", SEA, cam, b2),
          ("2C  se pegar: 35 + 3x8 de dano arrastando 1,2 s, depois solta", SEA, cam, b3)]
    cam = ((0, 0, 0), 58, 30, -80)
    def ring(n, sink=0.0):
        B.boat((0, 0, 0.2), 15); B.human((0.3, 0, 0.75))
        for i in range(n):
            a = D(200 + i * 360 / n)
            fx("fx_barbatana", (math.cos(a) * 18, math.sin(a) * 18, 2.2 - (sink if i == 0 else 0)), 2.4, yaw=math.degrees(a) + 180)
    P += [("3A  CERCO  barbatana circula a 22 m (estado neutro, 4-7 s)", SEA, cam, lambda: ring(1)),
          ("3B  fase 2: +2 barbatanas falsas (so a real tem a cicatriz clara)", SEA, cam, lambda: ring(3)),
          ("3C  a real afunda = proximo ataque em 1 s", SEA, cam, lambda: ring(3, 2.6))]
    cam = ((0, 0, 5), 66, 18, -70)
    def d1():
        boss("megalodon", "Rugido", 1.0, (0, 0, 1.5), pitch=40); fx("fx_grito", (-9, 0, 9.5), 5, yaw=90, tilt=35); B.boat((-24, -6, 0.2), 10); B.human((-24, -6, 0.75))
    def d2():
        boss("megalodon", "Rugido", 1.8, (0, 0, -0.5), pitch=8)
        for i, (x, y) in enumerate(((-12, -9), (-15, 3), (-9, 10), (-18, -3))):
            model("fish_esqueleto", (x, y, 1.0 + 0.5 * (i % 2)), yaw=180 + 20 * i, pitch=25, scale=3.0); fx("fx_respingo", (x + 1.5, y, 1.0), 1.1)
        B.boat((-24, -6, 0.2), 10); B.human((-24, -6, 0.75))
    def d3():
        boss("megalodon", "Furia", 1.1, (0, 0, 2.5), yaw=40, pitch=25, roll=35); fx("fx_respingo", (2, 4, 4.5), 5.0); fx("fx_respingo", (-6, -5, 3.5), 4.0)
        fx("fx_onda_choque", (0, 0, 0.2), sc3=(16, 16, 5))
    P += [("4A  RUGIDO  cabeca fora d'agua 0,9 s", SEA, cam, d1),
          ("4B  chama piranhas-esqueleto (4; fase 2: 6; maximo 8 vivas)", SEA, cam, d2),
          ("4C  FURIA (50% de vida): imortal 3 s, debate-se; depois tudo 30% mais rapido", SEA, cam, d3)]
    board("megalodon", P)


# ================================================================== MINICHEFES
def minis():
    P = []
    cam = ((0, 0, 1.5), 17, 20, -70)
    def m(name, sc, loc=(0, 0, 0.6), yaw=0, pitch=0, roll=0):
        return model(name, loc, yaw, pitch, roll, sc)
    def ba1():
        m("fish_barracuda", 1.6, (-5, 0, 0.3), roll=8); strip((-3, 0, 0.05), (7, 0, 0.05), 0.25); B.human((5, 0, 0))
    def ba2():
        m("fish_barracuda", 1.6, (3.5, 0, 0.9), pitch=6); fx("fx_respingo", (-1, 0, 0.7), 0.8); B.human((5, -1.8, 0))
    P += [("BARRACUDA-REI  Flecha: treme 0,5 s mirando", SEA, cam, ba1), ("dispara 18 m em linha reta (22 dano); fase 2: 3 seguidas", SEA, cam, ba2)]
    def na1():
        m("fish_narval", 1.6, (-4, 0, 0.2), pitch=20); fx("fx_aviso_gelo", (3, 0, 0.05), 1.6); B.human((3, 0, 0))
    def na2():
        m("fish_narval", 1.6, (1.5, 0, 2.2), pitch=-25)
        for i in (-1, 0, 1): model("proj_gelo", (4.5, i * 1.3, 1.6 - 0.2 * abs(i)), yaw=i * 18, scale=2.2)
        B.human((6, -2.2, 0))
    P += [("NARVAL BRAVO  Estocada: chifre para fora, circulo 0,7 s", SEA, cam, na1), ("salto em arco (30 dano) + leque de 3 lancas de gelo", SEA, cam, na2)]
    def or1():
        m("fish_orca", 1.6, (-2, 0, 0.9), yaw=180, pitch=-30); fx("fx_aviso_impacto", (0.5, 0, 0.05), 5); B.human((3.5, 1, 0))
    def or2():
        m("fish_orca", 1.6, (-2, 0, 0.2), yaw=180, pitch=10); fx("fx_onda_choque", (0.5, 0, 0.1), sc3=(5, 5, 3)); fx("fx_respingo", (0.5, 0, 1.6), 1.8); B.human((5.5, 1.6, 0.9))
    P += [("ORCA-MIRIM  Rabada: levanta a cauda 0,7 s", SEA, cam, or1), ("bate na agua: onda (25 dano, 5 m, empurra o barco)", SEA, cam, or2)]
    def fa1():
        m("fish_fantasma", 1.6, (-4, 0, 0.7)); fx("fx_grito", (-1.5, 0, 0.9), 1.6, yaw=-90); B.human((3, 0, 0))
    def fa2():
        fx("fx_respingo", (-4, 0, 0.5), 0.6); m("fish_fantasma", 1.6, (5.4, 0, 0.9), yaw=180, pitch=10); fx("fx_aviso_impacto", (3, 0, 0.05), 1.4); B.human((3, 0, 0))
    P += [("TUBARAO-FANTASMA  Lamento: lento 30% por 2 s (8 m), fica invisivel", SEA, cam, fa1), ("reaparece ATRAS do alvo apos 2,5 s e morde (28 dano)", SEA, cam, fa2)]
    board("minis", P, cols=2)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    todo = args or ["jamanta", "coruja", "megalodon", "minis"]
    for k in todo:
        {"jamanta": jamanta, "coruja": coruja, "megalodon": megalodon, "minis": minis}[k]()
