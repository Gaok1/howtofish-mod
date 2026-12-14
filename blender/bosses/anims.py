"""Animacoes de ataque dos chefes -> assets/anims/boss_<id>.anim.json

Uso: blender --background --factory-startup --python blender/bosses/anims.py
(precisa do mathutils; tambem e importado pelo storyboard.py para posar os modelos.)

Como o jogo anima (ver docs/boss_fights.md, secao 1):
- Coruja (base Albatross): Animator + 10 ossos comuns -> clipes de OSSO de verdade ("bones": lp/lr locais).
- Jamanta (base Manta) e Megalodon (base Blue Shark): ossos sao Rigidbodies ligados por HingeJoint, movidos por
  motor/mola -> a animacao e PROCEDURAL. Os clipes trazem "hinge" (angulo-alvo da mola por junta, graus) e "root"
  (atitude do corpo: pitch/roll em graus + yawRate em graus/s), alem de "bones" (mesma pose em lp/lr, para um
  cliente que queira posar os ossos direto enquanto o rigidbody esta cinematico).

Convencoes das poses (espaco de malha do Blender = Unity com Y invertido):
  Manta:     cabeca em -X, asa "wing_r" em +Y. flap>0 = asa para CIMA.
  Albatross: cabeca em -Y, asa "wing_r" em -X. flap>0 = asa para CIMA; sweep>0 = asa para TRAS.
  BlueShark: cabeca em -X; "Bone.001" e a metade de tras (cauda). tail>0 = cauda para +Y.
"""
import json, math, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bosslib as B

X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
sin, pi = math.sin, math.pi


def ss(t, a, b):
    """smoothstep 0..1 entre a e b."""
    if b == a:
        return 1.0 if t >= b else 0.0
    x = max(0.0, min(1.0, (t - a) / (b - a)))
    return x * x * (3 - 2 * x)


def kf(t, keys):
    """Interpola (com suavizacao) uma lista [(tempo, valor)]."""
    if t <= keys[0][0]:
        return keys[0][1]
    for (t0, v0), (t1, v1) in zip(keys, keys[1:]):
        if t <= t1:
            return v0 + (v1 - v0) * ss(t, t0, t1)
    return keys[-1][1]


# ------------------------------------------------------------------ poses por rig
def owl(flap_r=0, flap_l=None, flap2=0, sweep=0, sweep2=0, head=0, head_yaw=0, beak=0, tail=0, feet=0, body=0):
    """body: inclinacao do tronco, + = em pe (bico para cima). feet: + = garras para a frente."""
    flap_l = flap_r if flap_l is None else flap_l
    return {
        "body": [(X, -body)],
        "wing_r": [(Z, -sweep), (Y, flap_r)], "wing2_r": [(Z, -sweep2), (Y, flap2)],
        "wing_l": [(Z, sweep), (Y, -flap_l)], "wing2_l": [(Z, sweep2), (Y, -flap2)],
        "head": [(Z, head_yaw), (X, head)], "beak": [(X, beak)],
        "tail": [(X, tail)], "foot_r": [(X, feet)], "foot_l": [(X, feet)],
    }


def manta(up_r=0, up_l=None):
    up_l = up_r if up_l is None else up_l
    return {"wing_r": [(X, up_r)], "wing_l": [(X, -up_l)]}


def shark(tail=0):
    return {"Bone.001": [(Z, tail)]}


# ------------------------------------------------------------------ clipes
# cada clipe: dict(length, loop, pose=f(t)->rots, hinge=f(t)->{junta: graus}, root=f(t)->(pitch, roll, yawRate),
#                  sounds=[...], events=[(t, nome)])
def _owl_clips():
    c = {}
    # Rasante: 1) aviso pairando  2) passada (loop)  3) saida subindo
    c["RasanteAviso"] = dict(length=1.2, loop=False,
        pose=lambda t: owl(flap_r=kf(t, [(0, 10), (0.5, 48), (1.0, 55), (1.2, 20)]) + 6 * sin(t * 2 * pi * 5) * ss(t, 0.3, 0.6) * (1 - ss(t, 1.0, 1.2)),
                           flap2=kf(t, [(0, 0), (0.5, 22), (1.2, 10)]), sweep=kf(t, [(0, 0), (1.2, 18)]),
                           head=kf(t, [(0, 0), (0.35, 38), (1.2, 30)]), beak=kf(t, [(0, 0), (0.45, 0), (0.6, 24), (1.0, 24), (1.2, 4)]),
                           tail=kf(t, [(0, 0), (0.5, 22), (1.2, 8)]), feet=kf(t, [(0, 0), (1.2, 15)]), body=kf(t, [(0, 0), (0.5, 30), (1.0, 34), (1.2, -12)])),
        sounds=[dict(t=0.45, name="coruja_grito", vol=1.0)], events=[(1.2, "rasante_inicio")])
    c["Rasante"] = dict(length=0.5, loop=True,
        pose=lambda t: owl(flap_r=-6 + 4 * sin(t * 4 * pi), flap2=-8 + 3 * sin(t * 4 * pi + 0.8), sweep=30, sweep2=14,
                           head=22, beak=10, tail=-6 + 3 * sin(t * 4 * pi), feet=62, body=-14),
        sounds=[dict(t=0.0, name="coruja_rasante_vento", vol=0.9)])
    c["RasanteSaida"] = dict(length=1.0, loop=False,
        pose=lambda t: owl(flap_r=kf(t, [(0, -6), (0.18, 52), (0.42, -32), (0.66, 46), (0.9, -20), (1.0, 0)]),
                           flap2=kf(t, [(0, -8), (0.18, 26), (0.42, -22), (0.66, 22), (0.9, -12), (1.0, 0)]),
                           sweep=kf(t, [(0, 30), (0.25, 0)]), sweep2=kf(t, [(0, 14), (0.25, 0)]),
                           head=kf(t, [(0, 22), (0.4, -10), (1.0, 0)]), tail=kf(t, [(0, -6), (0.3, 28), (1.0, 0)]),
                           feet=kf(t, [(0, 62), (0.5, 10), (1.0, 0)]), body=kf(t, [(0, -14), (0.3, 36), (0.8, 20), (1.0, 0)])),
        sounds=[dict(t=0.1, name="coruja_asas", vol=0.9)])
    # Chuva de estalactites: paira em pe, bate as asas para a frente soltando gelo
    def chuva(t):
        b = sin(t * 2 * pi / 0.6)
        return owl(flap_r=10 + 42 * b, flap2=8 + 26 * sin(t * 2 * pi / 0.6 - 0.9), sweep=-14, head=34, beak=6, tail=26 - 8 * b, feet=24, body=52)
    c["ChuvaAviso"] = dict(length=1.0, loop=False,
        pose=lambda t: owl(flap_r=kf(t, [(0, 0), (0.6, 62), (1.0, 56)]), flap2=kf(t, [(0, 0), (0.6, 30), (1.0, 34)]), sweep=kf(t, [(0, 0), (1.0, -14)]),
                           head=kf(t, [(0, 0), (0.5, 34)]), tail=kf(t, [(0, 0), (0.6, 30)]), feet=kf(t, [(0, 0), (1.0, 24)]), body=kf(t, [(0, 0), (0.6, 52)])),
        sounds=[dict(t=0.0, name="coruja_asas", vol=0.8), dict(t=0.55, name="gelo_congela", vol=1.0)], events=[(1.0, "chuva_solta")])
    c["Chuva"] = dict(length=0.6, loop=True, pose=chuva, sounds=[dict(t=0.15, name="gelo_quebra", vol=0.6)], events=[(0.15, "chuva_salva")])
    # Grito gelido: inspira (0-0.8), grita (0.8-1.5), recupera
    c["Grito"] = dict(length=2.0, loop=False,
        pose=lambda t: owl(flap_r=kf(t, [(0, 0), (0.7, -26), (0.8, -30), (0.92, 44), (1.5, 40), (2.0, 0)]) + 3 * sin(t * 2 * pi * 9) * ss(t, 0.9, 1.0) * (1 - ss(t, 1.4, 1.55)),
                           flap2=kf(t, [(0, 0), (0.7, -34), (0.92, 18), (1.5, 16), (2.0, 0)]),
                           sweep=kf(t, [(0, 0), (0.7, 34), (0.92, -16), (1.5, -14), (2.0, 0)]), sweep2=kf(t, [(0, 0), (0.7, 20), (0.92, 0)]),
                           head=kf(t, [(0, 0), (0.7, -34), (0.8, -38), (0.92, 26), (1.5, 22), (2.0, 0)]) + 2.5 * sin(t * 2 * pi * 11) * ss(t, 0.9, 1.0) * (1 - ss(t, 1.4, 1.55)),
                           beak=kf(t, [(0, 0), (0.8, 0), (0.9, 34), (1.5, 34), (1.7, 0)]),
                           tail=kf(t, [(0, 0), (0.7, -14), (0.92, 30), (1.5, 26), (2.0, 0)]), feet=kf(t, [(0, 0), (0.92, 30), (2.0, 0)]),
                           body=kf(t, [(0, 0), (0.7, 46), (0.92, 26), (1.5, 26), (2.0, 0)])),
        sounds=[dict(t=0.0, name="coruja_inspira", vol=0.9), dict(t=0.85, name="coruja_grito", vol=1.3), dict(t=0.9, name="gelo_congela", vol=0.9)],
        events=[(0.9, "grito_golpe")])
    # Garras (fase 2): freia com as asas e joga as garras para a frente
    c["Garras"] = dict(length=1.0, loop=False,
        pose=lambda t: owl(flap_r=kf(t, [(0, -6), (0.25, 58), (0.5, 50), (0.75, -25), (1.0, 0)]), flap2=kf(t, [(0, -8), (0.25, 30), (0.75, -15), (1.0, 0)]),
                           sweep=kf(t, [(0, 30), (0.25, -10), (1.0, 0)]), head=kf(t, [(0, 22), (0.3, 40), (1.0, 0)]),
                           tail=kf(t, [(0, 0), (0.25, 36), (1.0, 0)]), feet=kf(t, [(0, 30), (0.25, 85), (0.55, 85), (1.0, 0)]),
                           body=kf(t, [(0, -14), (0.25, 58), (0.55, 50), (1.0, 0)]), beak=kf(t, [(0, 0), (0.3, 20), (0.6, 0)])),
        sounds=[dict(t=0.2, name="coruja_garras", vol=1.0)], events=[(0.3, "garras_pega"), (0.9, "garras_solta")])
    # Troca de fase: gira subindo e grita (o giro do corpo e procedural: root.roll)
    c["Fase2"] = dict(length=3.0, loop=False,
        pose=lambda t: owl(flap_r=kf(t, [(0, 0), (0.5, -30), (2.2, -34), (2.45, 60), (2.9, 50), (3.0, 0)]), flap2=kf(t, [(0, 0), (0.5, -40), (2.2, -44), (2.45, 30), (3.0, 0)]),
                           sweep=kf(t, [(0, 0), (0.5, 40), (2.2, 44), (2.45, -12), (3.0, 0)]), sweep2=kf(t, [(0, 0), (0.5, 24), (2.2, 24), (2.45, 0)]),
                           head=kf(t, [(0, 0), (0.5, 30), (2.2, 30), (2.45, -30), (3.0, 0)]), beak=kf(t, [(0, 0), (2.3, 0), (2.45, 34), (2.9, 34), (3.0, 0)]),
                           tail=kf(t, [(0, 0), (2.2, -10), (2.45, 34), (3.0, 0)]), feet=kf(t, [(0, 0), (2.45, 40), (3.0, 0)]),
                           body=kf(t, [(0, 0), (0.5, 20), (2.2, 20), (2.45, 50), (3.0, 0)])),
        root=lambda t: (0.0, 720.0 * ss(t, 0.4, 2.2), 0.0),
        sounds=[dict(t=0.0, name="coruja_asas", vol=1.0), dict(t=2.35, name="coruja_grito", vol=1.5), dict(t=2.4, name="gelo_quebra", vol=1.0)],
        events=[(2.45, "fase2_explosao")])
    return c


def _manta_clips():
    c = {}
    def both(f):
        return dict(pose=lambda t: manta(f(t)), hinge=lambda t: {"wing_r": f(t), "wing_l": f(t)})
    # Mergulho-Trovao: salto (asas batem para baixo e recolhem), queda (V fechado, nariz para baixo), impacto
    c["MergulhoSalto"] = dict(length=0.9, loop=False, **both(lambda t: kf(t, [(0, 0), (0.12, 30), (0.3, -42), (0.6, 12), (0.9, 26)])),
        root=lambda t: (kf(t, [(0, 0), (0.3, 55), (0.9, 35)]), 0.0, 0.0),
        sounds=[dict(t=0.1, name="MantaRayAttack_0#", vol=1.0)])
    c["MergulhoQueda"] = dict(length=0.8, loop=True, **both(lambda t: 52 + 5 * sin(t * 2 * pi * 5)),
        root=lambda t: (-68.0, 0.0, 0.0), sounds=[dict(t=0.0, name="jamanta_mergulho", vol=1.0)])
    c["MergulhoImpacto"] = dict(length=1.2, loop=False, **both(lambda t: kf(t, [(0, 52), (0.1, -28), (0.35, 14), (0.7, -6), (1.2, 0)])),
        root=lambda t: (kf(t, [(0, -68), (0.15, -8), (0.5, 6), (1.2, 0)]), 0.0, 0.0),
        sounds=[dict(t=0.0, name="jamanta_impacto", vol=1.3)], events=[(0.0, "mergulho_explosao")])
    # Tempestade: batidas lentas e largas na superficie enquanto canaliza
    c["Tempestade"] = dict(length=1.4, loop=False, **both(lambda t: 32 * sin(t * 2 * pi / 1.4 * 2) * ss(t, 0, 0.2) + kf(t, [(0, 0), (1.1, 10), (1.3, 44), (1.4, -20)])),
        root=lambda t: (kf(t, [(0, 0), (0.4, 12), (1.4, 12)]), 0.0, 0.0),
        sounds=[dict(t=0.0, name="jamanta_carga", vol=1.0)], events=[(1.4, "tempestade_raios")])
    # Descarga: asas sobem tremendo (aviso 1.0 s) e batem para baixo (golpe)
    c["Descarga"] = dict(length=1.8, loop=False,
        **both(lambda t: kf(t, [(0, 0), (0.8, 40), (1.0, 46), (1.1, -26), (1.4, 8), (1.8, 0)]) + 4 * sin(t * 2 * pi * 12) * ss(t, 0.15, 0.4) * (1 - ss(t, 0.95, 1.05))),
        root=lambda t: (0.0, 0.0, 0.0),
        sounds=[dict(t=0.0, name="jamanta_carga", vol=1.1), dict(t=1.0, name="jamanta_raio", vol=1.3)], events=[(1.0, "descarga_golpe")])
    # Cauda-chicote: inclina (aviso 0.6 s), gira 180 graus em 0.35 s, recupera. Sem osso de cauda: o corpo todo gira.
    def chic_pose(t):
        a = kf(t, [(0, 0), (0.5, 30), (0.6, 34), (0.95, -18), (1.5, 0)])
        return a, -a * 0.55
    c["Chicote"] = dict(length=1.5, loop=False,
        pose=lambda t: manta(*chic_pose(t)), hinge=lambda t: dict(zip(("wing_r", "wing_l"), chic_pose(t))),
        root=lambda t: (0.0, kf(t, [(0, 0), (0.6, 24), (0.95, -10), (1.5, 0)]), 515.0 * ss(t, 0.58, 0.62) * (1 - ss(t, 0.93, 0.97))),
        sounds=[dict(t=0.0, name="MantaRayIdle_0#", vol=1.0), dict(t=0.6, name="jamanta_chicote", vol=1.2)], events=[(0.6, "chicote_inicio"), (0.95, "chicote_fim")])
    # Troca de fase: flutua girando (como a baleia de lava), asas abrem no fim
    c["Fase2"] = dict(length=3.0, loop=False, **both(lambda t: kf(t, [(0, 0), (0.5, -20), (2.3, -24), (2.55, 55), (3.0, 0)]) + 5 * sin(t * 2 * pi * 10) * ss(t, 0.5, 0.8) * (1 - ss(t, 2.2, 2.4))),
        root=lambda t: (kf(t, [(0, 0), (2.3, 20), (2.55, 60), (3.0, 0)]), 0.0, 240.0 * ss(t, 0.3, 0.8) * (1 - ss(t, 2.2, 2.5))),
        sounds=[dict(t=0.0, name="jamanta_carga", vol=1.3), dict(t=2.5, name="jamanta_raio", vol=1.5)], events=[(2.55, "fase2_explosao")])
    return c


def _shark_clips():
    c = {}
    def tl(f):
        return dict(pose=lambda t: shark(f(t)), hinge=lambda t: {"Bone.001": f(t)})
    c["Despertar"] = dict(length=2.05, loop=False, **tl(lambda t: 12*sin(t*2*pi/1.38)),
        root=lambda t: (kf(t, [(0,0),(.58,28),(1.13,22),(1.46,14),(1.86,-13),(2.05,0)]),
                        kf(t, [(0,0),(.64,-7),(1.41,4),(2.05,0)]),0))
    c["Cerco"] = dict(length=2.4, loop=True, **tl(lambda t: 16 * sin(t * 2 * pi / 1.2)),
        root=lambda t: (1.6 * sin(t * 2 * pi / 2.4), 3.2 * sin(t * 2 * pi / 1.2 - .6), 0.0))
    # Bote: afunda parado (aviso), sobe batendo a cauda, cai de barriga
    c["BoteAviso"] = dict(length=1.3, loop=False, **tl(lambda t: kf(t, [(0,0),(.34,13),(.82,-15),(1.23,26),(1.3,20)])),
        root=lambda t: (kf(t, [(0,0),(.45,-14),(.88,6),(1.3,49)]), 0.0, 0.0),
        sounds=[dict(t=0.0, name="megalodon_bolhas", vol=1.0)], events=[(1.3, "bote_salto")])
    c["Bote"] = dict(length=1.4, loop=False, **tl(lambda t: 24 * math.cos(2*pi*t*1.65)*(1-.83*ss(t,.18,1.3))),
        root=lambda t: (kf(t, [(0,49),(.23,57),(.8,31),(1.4,1)]), kf(t, [(0,0),(.72,9),(1.4,21)]), 0.0),
        sounds=[dict(t=0.0, name="megalodon_rugido", vol=1.2), dict(t=0.05, name="megalodon_salto_agua", vol=1.0)])
    c["BoteQueda"] = dict(length=2.4, loop=False, **tl(lambda t: kf(t, [(0,0),(.42,-16),(.92,12),(1.42,-11),(2.4,0)])),
        root=lambda t: (kf(t, [(0,1),(.66,-30),(1.24,-4),(2.4,0)]), kf(t, [(0,21),(.88,49),(1.36,28),(2.4,0)]), 0.0),
        sounds=[dict(t=0.88, name="megalodon_impacto", vol=1.3)], events=[(0.88, "bote_explosao")])
    # Mordida que arrasta: enrola a cauda mirando (aviso 0.9 s), dispara, sacode a presa
    c["MordidaAviso"] = dict(length=.9, loop=False, **tl(lambda t: kf(t, [(0,0),(.37,-9),(.73,30),(.9,0)])),
        root=lambda t: (kf(t, [(0,0),(.57,9),(.9,4)]), -8*sin(t*pi/.9), 0.0),
        sounds=[dict(t=0.0, name="megalodon_rosnado", vol=1.1)], events=[(0.9, "mordida_disparo")])
    c["Mordida"] = dict(length=0.65, loop=True, **tl(lambda t: -22 * sin(t * 2 * pi / .65)), root=lambda t: (4.0, 0.0, 0.0),
        sounds=[dict(t=0.0, name="megalodon_investida", vol=1.0)])
    c["Arrasto"] = dict(length=1.2, loop=False, **tl(lambda t: 21 * sin(t * 2 * pi * 1.9 + pi) * (1 - ss(t, 0.9, 1.2))),
        root=lambda t: (kf(t, [(0, 4), (0.9, 10), (1.05, 30), (1.2, 0)]), 0.0, 78.0 * math.cos(t * 2 * pi * 1.9) * (1 - ss(t, 0.9, 1.1))),
        sounds=[dict(t=0.0, name="FishBite_V#", vol=1.2), dict(t=0.4, name="FishBite_V#", vol=1.0), dict(t=0.8, name="FishBite_V#", vol=1.0)],
        events=[(0.0, "arrasto_tick"), (0.4, "arrasto_tick"), (0.8, "arrasto_tick"), (1.05, "arrasto_solta")])
    # Rugido: cabeca fora d'agua, cauda lenta
    c["Rugido"] = dict(length=2.0, loop=False, **tl(lambda t: 12 * sin(t * pi) * (1 - ss(t, 1.45, 2))),
        root=lambda t: (kf(t, [(0, 0), (0.6, 38), (1.5, 42), (2.0, 0)]), 0.0, 0.0),
        sounds=[dict(t=0.55, name="megalodon_rugido", vol=1.5)], events=[(0.9, "rugido_invoca")])
    # Furia (troca de fase): debate-se girando
    c["Furia"] = dict(length=3.0, loop=False, **tl(lambda t: 28 * sin(t * 2 * pi * 1.8) * ss(t, 0, 0.3) * (1 - ss(t, 2.6, 3.0))),
        root=lambda t: (kf(t, [(0, 0), (0.4, 25), (2.4, 25), (2.6, 55), (3.0, 0)]), 19 * sin(t * 2 * pi), 148.0 * ss(t, 0.2, 0.6) * (1 - ss(t, 2.2, 2.6))),
        sounds=[dict(t=0.0, name="megalodon_rosnado", vol=1.3), dict(t=2.5, name="megalodon_rugido", vol=1.6)], events=[(2.6, "fase2_explosao")])
    return c


BOSSES = {
    204: dict(key="jamanta", base="Manta", model="boss_jamanta", mode="hinge", clips=_manta_clips),
    214: dict(key="coruja", base="Albatross", model="boss_coruja", mode="bones", clips=_owl_clips),
    225: dict(key="megalodon", base="BlueShark", model="fish_megalodon", mode="hinge", clips=_shark_clips),
}
FPS = 20


def r5(x):
    return round(x, 5)


def export(bid):
    info = BOSSES[bid]
    rig = B.Rig(info["base"])
    clips = info["clips"]()
    rest = rig.local_unity(rig.fk({}))
    out = {"boss": info["key"], "id": bid, "base": info["base"], "mode": info["mode"], "fps": FPS, "interp": "linear",
           "parents": rig.parent,
           "rest": {b: {"lp": [r5(c) for c in rest[b][0]], "lr": [r5(c) for c in rest[b][1]]} for b in rig.bones},
           "notes": ("bones: pose local (lp/lr) calculada pelas bindposes do base; aplicar como "
                     "final = restDoPrefab * inverse(rest.lr) * lr (ver docs/boss_fights.md 5.2). "
                     "hinge: angulo-alvo em graus por junta (asa: + = para cima; cauda: sinal a calibrar no jogo, so importa a alternancia); "
                     "root: [t, pitch, roll, yawRate] (graus, graus, graus/s; pitch + = nariz para cima). "
                     "Nomes de som com # = clipe aleatorio do jogo (sufixo numerico)."),
           "clips": {}}
    for name, c in clips.items():
        n = max(1, int(round(c["length"] * FPS)))
        ts = [c["length"] * i / n for i in range(n + 1)]
        bones = {}
        prev = {}
        for t in ts:
            loc = rig.local_unity(rig.fk(c["pose"](t)))
            for b in rig.bones:
                if info["mode"] == "bones" or rig.parent[b] is not None:
                    p, q = loc[b]
                    if b in prev and sum(a * bb for a, bb in zip(prev[b], q)) < 0:
                        q = tuple(-x for x in q)
                    prev[b] = q
                    e = bones.setdefault(b, {"lp": [], "lr": []})
                    e["lp"].append([round(t, 4)] + [r5(x) for x in p])
                    e["lr"].append([round(t, 4)] + [r5(x) for x in q])
        for b, e in bones.items():       # posicao local constante: guarda so 2 chaves
            first = e["lp"][0][1:]
            if all(max(abs(a - bb) for a, bb in zip(k[1:], first)) < 1e-4 for k in e["lp"]):
                e["lp"] = [e["lp"][0], e["lp"][-1]]
        jc = {"length": c["length"], "loop": c["loop"], "bones": bones, "sounds": c.get("sounds", []),
              "events": [{"t": t, "name": nm} for t, nm in c.get("events", [])]}
        if "hinge" in c:
            jc["hinge"] = {}
            for t in ts:
                for j, v in c["hinge"](t).items():
                    jc["hinge"].setdefault(j, []).append([round(t, 4), round(v, 2)])
        if "root" in c:
            jc["root"] = [[round(t, 4)] + [round(v, 2) for v in c["root"](t)] for t in ts]
        out["clips"][name] = jc
    path = os.path.join(B.ANIMS, f"boss_{bid}.anim.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(out, f, separators=(",", ":"), ensure_ascii=False)
    print(f"[anim] {os.path.basename(path)}: {len(out['clips'])} clipes ({', '.join(out['clips'])}), {os.path.getsize(path) // 1024} KB")


if __name__ == "__main__":
    for bid in BOSSES:
        export(bid)
