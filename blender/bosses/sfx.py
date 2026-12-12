"""Folha de SFX das lutas de chefe -> assets/anims/boss_sfx.json (+ validacao dos nomes de som).

Uso: D:\\tools\\htf-venv\\Scripts\\python.exe blender/bosses/sfx.py      (python comum, sem Blender)

- "cues": para cada codigo de evento (docs/boss_fights.md 2.2), os sons que TODO cliente toca ao receber o evento.
  t = atraso em s desde o evento; at = onde tocar ("boss" = no chefe, "point" = no ponto do evento, "local" = 2D no
  jogador local); dist = AudioDistance do jogo; pitch opcional.
- "novos": sons que ainda nao existem em assets/sounds, com a busca sugerida para tools/sons.py e um SUBSTITUTO que
  ja existe (do mod ou do jogo) para a luta nao ficar muda enquanto o arquivo nao chega.
- Nomes terminados em # = clipe aleatorio do jogo (AudioManager.PlayRandomClipAt(base, 1, n)).
Valida: todo nome citado aqui e nos boss_*.anim.json existe (mod, jogo) ou esta em "novos" com substituto valido.
"""
import json, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SOUNDS = os.path.join(ROOT, "assets", "sounds")
ANIMS = os.path.join(ROOT, "assets", "anims")
MISC = os.path.join(ROOT, "decomp", "dump", "misc.txt")


def C(t, name, vol=1.0, at="boss", dist="Long", **kw):
    d = {"t": t, "name": name, "vol": vol, "at": at, "dist": dist}
    d.update(kw)
    return d


NOVOS = [
    # nome, duracao alvo, substituto, busca (ingles, para o Explorar), descricao
    ("jamanta_carga", 1.4, "tridente_raio", "electric charge up rising hum crackle", "zumbido eletrico subindo, estalos; termina seco (o raio vem em seguida)"),
    ("jamanta_mergulho", 0.9, "PunchSwoosh", "large falling whoosh heavy object descending", "assobio grave de queda, cresce ate o impacto"),
    ("jamanta_impacto", 1.6, "WhaleLanding_0#3", "huge water impact splash boom thunder", "pancada na agua + trovao curto"),
    ("jamanta_chicote", 0.6, "espada_swing", "big whip crack whoosh", "chicotada grande, com estalo no fim"),
    ("coruja_rasante_vento", 0.5, "AlbatrossScreamDive_0#2", "fast bird dive wind whoosh pass by", "vento de passada rapida (laco curto)"),
    ("coruja_asas", 0.8, "PunchSwoosh", "large bird wings flapping heavy", "duas ou tres batidas de asa pesadas"),
    ("coruja_inspira", 0.8, "AlbatrossScreamIdle_0#2", "creature deep inhale breath before scream", "inspiracao funda, tom frio"),
    ("coruja_garras", 0.5, "AlbatrossScreamTakeDamage", "bird talons grab snatch", "garras fechando + grasnado curto"),
    ("megalodon_bolhas", 1.3, "BaitInWater", "underwater bubbles rising rumble", "bolhas subindo com ronco grave"),
    ("megalodon_rosnado", 0.9, "WhaleNoise_0#6", "monster low growl underwater", "rosnado grave de aviso"),
    ("megalodon_investida", 0.5, "BaitLeaveWater_V#3", "fast water rush surge wake", "agua cortada em velocidade (laco curto)"),
    ("megalodon_salto_agua", 1.0, "ExplosionUnderwater_V#3", "huge breach water burst out", "estouro de agua na saida do bote"),
    ("megalodon_impacto", 1.6, "WhaleLanding_0#3", "giant belly flop water slam", "barrigada na agua, grave e longa"),
    ("chefe_aviso", 0.25, "RadarPing", "warning beep tick short", "tique do circulo de aviso (repete acelerando)"),
]

CUES = {
    # ---------------- Jamanta 204
    1010: [C(0.0, "MantaRayAttack_0#4", 1.0), C(0.0, "BaitLeaveWater_V#3", 1.2), C(0.3, "jamanta_mergulho", 1.0),
           C(0.0, "chefe_aviso", 0.7, at="point", dist="Medium", repeat="aviso")],
    1011: [C(0.0, "jamanta_impacto", 1.3), C(0.0, "ExplosionUnderwater_V#3", 0.8, at="point"), C(0.25, "ItemHitWaterHeavy_V#3", 1.0, at="point", dist="Medium")],
    1020: [C(0.0, "jamanta_carga", 0.9), C(0.0, "chefe_aviso", 0.6, at="point", dist="Medium", repeat="aviso"),
           C("aviso", "jamanta_raio", 1.2, at="point"), C("aviso+0.08", "gelo_quebra", 0.5, at="point", dist="Medium")],
    1030: [C(0.0, "jamanta_carga", 1.1), C(0.0, "MantaRayIdle_0#4", 0.8), C(1.0, "jamanta_raio", 1.4), C(1.0, "tridente_raio", 0.8)],
    1040: [C(0.0, "MantaRayIdle_0#4", 1.0), C(0.6, "jamanta_chicote", 1.2), C(0.7, "ItemHitWaterHeavy_V#3", 0.9, dist="Medium")],
    1050: [C(0.0, "MantaRayHurt_0#2", 1.5), C(0.0, "jamanta_carga", 1.3), C(2.5, "jamanta_raio", 1.5), C(2.5, "MantaRayAttack_0#4", 1.2)],
    # ---------------- Coruja 214
    2010: [C(0.45, "coruja_grito", 1.0), C(0.0, "coruja_asas", 0.8), C(0.0, "chefe_aviso", 0.6, at="point", dist="Medium", repeat="aviso"),
           C(1.2, "coruja_rasante_vento", 1.0), C(1.2, "AlbatrossScreamDive_0#2", 0.9), C(2.4, "coruja_asas", 0.9)],
    2020: [C(0.0, "coruja_asas", 0.8), C(0.0, "gelo_congela", 0.9, at="point", dist="Medium"), C(0.0, "chefe_aviso", 0.6, at="point", dist="Medium", repeat="aviso"),
           C("impacto", "gelo_quebra", 1.0, at="point", dist="Medium")],
    2030: [C(0.0, "coruja_inspira", 1.0), C(0.85, "coruja_grito", 1.4), C(0.9, "gelo_congela", 0.9, at="local", dist=None, when="atingido")],
    2040: [C(0.0, "AlbatrossScreamDive_0#2", 1.1), C("pega", "coruja_garras", 1.0), C("pega", "FishBite_V#3", 0.6, dist="Medium"),
           C("cancelado", "AlbatrossScreamTakeDamage", 1.2)],
    2050: [C(0.0, "coruja_asas", 1.0), C(2.35, "coruja_grito", 1.5), C(2.4, "gelo_quebra", 1.0)],
    # ---------------- Megalodon 225
    3010: [C(0.0, "megalodon_bolhas", 1.0, at="point"), C(0.0, "chefe_aviso", 0.7, at="point", dist="Medium", repeat="aviso"),
           C(1.3, "megalodon_rugido", 1.2), C(1.3, "megalodon_salto_agua", 1.1, at="point")],
    3011: [C(0.0, "megalodon_impacto", 1.3), C(0.0, "ExplosionUnderwater_V#3", 0.8, at="point"), C(0.3, "ItemHitWaterHeavy_V#3", 1.0, at="point", dist="Medium")],
    3020: [C(0.0, "megalodon_rosnado", 1.1), C(0.9, "megalodon_investida", 1.0), C(0.9, "BaitLeaveWater_V#3", 1.0)],
    3021: [C(0.0, "FishBite_V#3", 1.3), C(0.4, "FishBite_V#3", 1.0), C(0.8, "FishBite_V#3", 1.0), C(1.05, "ItemHitWaterMedium_V#3", 0.9, dist="Medium")],
    3030: [C(0.0, "BaitHitWater_V#3", 0.8, dist="Medium")],
    3040: [C(0.0, "BaitLeaveWater_V#3", 1.0), C(0.55, "megalodon_rugido", 1.5), C(0.9, "PiranhaVomit_V#3", 1.0, dist="Medium")],
    3050: [C(0.0, "megalodon_rosnado", 1.3), C(0.3, "ItemHitWaterHeavy_V#3", 1.2), C(1.2, "ItemHitWaterHeavy_V#3", 1.2), C(2.5, "megalodon_rugido", 1.6)],
    # ---------------- Minichefes (faixa 4000)
    4010: [C(0.0, "espada_investida", 0.8, dist="Medium"), C(0.5, "BaitLeaveWater_V#3", 1.0, dist="Medium")],            # barracuda: flecha
    4020: [C(0.0, "gelo_congela", 0.8, dist="Medium"), C(0.7, "BaitLeaveWater_V#3", 1.0, dist="Medium"), C(0.8, "escopeta_gelo_tiro", 0.7, dist="Medium")],   # narval
    4030: [C(0.0, "WhaleNoise_0#6", 0.8, dist="Medium"), C(0.7, "ItemHitWaterHeavy_V#3", 1.2, dist="Medium"), C(0.7, "canhao_agua", 0.9, dist="Medium")],     # orca: rabada
    4040: [C(0.0, "LavaWhaleNoise_0#4", 0.7, dist="Medium", pitch=1.4), C(0.6, "gelo_congela", 0.6, at="local", dist=None, when="atingido")],                # fantasma: lamento
    4041: [C(0.5, "FishBite_V#3", 1.2, dist="Medium"), C(0.5, "BaitLeaveWater_V#3", 0.9, dist="Medium")],                                                # fantasma: emboscada
}

# sons continuos (laco enquanto o estado durar; AudioSource proprio preso ao chefe, como Manta._waterSource)
LOOPS = {
    "jamanta_tempestade": {"name": "jamanta_carga", "vol": 0.5, "while": "aviso da Tempestade ativo"},
    "coruja_rasante": {"name": "coruja_rasante_vento", "vol": 0.9, "while": "passada do Rasante"},
    "megalodon_cerco": {"name": "MantaRayWaterLoop", "vol": 0.6, "while": "barbatana na superficie (Cerco)"},
    "megalodon_mordida": {"name": "megalodon_investida", "vol": 1.0, "while": "investida da Mordida"},
}


def game_clips():
    txt = open(MISC, encoding="utf-8", errors="ignore").read()
    i = txt.index("Sons (ClipsInPath):")
    names = set()
    for line in txt[i:].splitlines()[1:]:
        m = re.match(r"\s+(\S+)\s+[\d,]+s\s", line)
        if m:
            names.add(m.group(1))
        elif line.strip() and not line.startswith(" "):
            break
    return names


def main():
    game = game_clips()
    mod = {os.path.splitext(f)[0] for f in os.listdir(SOUNDS)}
    novos = {n[0]: n for n in NOVOS}
    problems = []

    def ok(name, allow_new=True):
        if name in mod or name in game:
            return True
        m = re.match(r"(.+)#(\d*)$", name)
        if m:
            base, n = m.group(1), int(m.group(2) or 1)
            return all((base + str(k)) in game for k in range(1, n + 1))
        return allow_new and name in novos

    for n, dur, sub, busca, desc in NOVOS:
        if n in mod:
            print(f"[sfx] '{n}' ja existe em assets/sounds (pode sair de 'novos')")
        if not ok(sub, allow_new=False):
            problems.append(f"substituto invalido de {n}: {sub}")
    used = set()
    for code, cues in CUES.items():
        for c in cues:
            used.add(c["name"])
            if not ok(c["name"]):
                problems.append(f"evento {code}: som desconhecido {c['name']}")
    for l in LOOPS.values():
        used.add(l["name"])
        if not ok(l["name"]):
            problems.append(f"laco: som desconhecido {l['name']}")
    for f in sorted(os.listdir(ANIMS)):
        if not f.startswith("boss_") or not f.endswith(".anim.json"):
            continue
        j = json.load(open(os.path.join(ANIMS, f), encoding="utf-8"))
        for cn, c in j["clips"].items():
            for s in c.get("sounds", []):
                nm = s["name"]
                if nm.endswith("#"):          # nos clipes o # vem sem contagem: aceita se existir a variacao 1
                    nm += "1"
                used.add(s["name"])
                if not ok(nm):
                    problems.append(f"{f}:{cn}: som desconhecido {s['name']}")
    out = {
        "notes": ("cues[codigo] = sons que cada cliente toca ao receber o evento do chefe. t em segundos desde o evento; "
                  "t simbolico: 'aviso' = fim do aviso do proprio evento, 'impacto' = quando o projetil cai, "
                  "'pega'/'cancelado' = desfecho das Garras. repeat='aviso' = repetir durante o aviso, intervalo 0.45 s "
                  "caindo para 0.15 s no ultimo terco. at: boss | point | local. when='atingido' = so se o jogador local "
                  "foi pego. Nomes do mod tocam com ModSounds.PlayAt (prefixo Arq_ automatico); nomes do jogo com "
                  "AudioManager.PlayClipAt / PlayRandomClipAt(base, 1, n) quando terminam em #n."),
        "cues": {str(k): v for k, v in CUES.items()},
        "loops": LOOPS,
        "novos": [{"name": n, "dur": dur, "substituto": sub, "busca": busca, "desc": desc, "existe": n in mod} for n, dur, sub, busca, desc in NOVOS],
    }
    path = os.path.join(ANIMS, "boss_sfx.json")
    with open(path, "w", encoding="utf-8") as fh:
        json.dump(out, fh, ensure_ascii=False, indent=1)
    print(f"[sfx] {path}: {len(CUES)} eventos, {sum(len(v) for v in CUES.values())} cues, {len(LOOPS)} lacos, {len(NOVOS)} sons novos pedidos")
    print(f"[sfx] sons usados: {len(used)} ({len([u for u in used if u in mod])} do mod, {len([u for u in used if u in novos and u not in mod])} novos, resto do jogo)")
    for p in problems:
        print("[sfx] PROBLEMA:", p)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
