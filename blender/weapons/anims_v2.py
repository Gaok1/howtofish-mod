"""Animacoes proprias das armas v2 do Arquipelago Perdido ("pente fino" anti-reskin).

Uso (Blender headless):
  blender --background --factory-startup --python blender/weapons/anims_v2.py -- [models] [anims] [render] [props] [<arma> ...] [clip=<Nome>]
Sem argumentos faz tudo: (1) re-exporta os weapon_*.htfm que ganharam pecas/ossos novos (canhao, garrucha, arpao),
(2) grava assets/anims/<arma>.anim.json, (3) renderiza as tiras build/previews/anim_<arma>_<clipe>.png,
(4) exporta os projeteis/fx (anims_v2_props.py).
IMPORTANTE: rodar DEPOIS de weapons_v2.py (este script parte dos construtores de la e troca pecas de osso).

Arquivos: animlib.py (rig/skinning/assar chaves, numpy puro), anims_v2_clips.py (as animacoes em si),
anims_v2_render.py (previa Workbench), anims_v2_sheet.py (monta as tiras, PIL no venv), anims_v2_props.py.
"""
import bpy, json, math, os, sys, subprocess
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(ROOT, "blender"))
import htflib as H
import weapons_v2 as WV
import animlib as A
import anims_v2_render as V
import anims_v2_clips as C
import arpao_mag as AM

PREV = os.path.join(ROOT, "build", "previews")
TMP = os.path.join(PREV, "av2")
ANIMS = os.path.join(ROOT, "assets", "anims")
VENV_PY = os.environ.get("HTF_SHEET_PY", "python3")


# ================================================================== 1. modelos: pecas trocadas de osso / pecas novas
def _bbox(geo):
    xs = [p.x for p in geo.v]; ys = [p.y for p in geo.v]; zs = [p.z for p in geo.v]
    return min(xs), max(xs), min(ys), max(ys), min(zs), max(zs)


def rule_canhao(geo, bone, mat, group):
    """Canhao: nada de alavanca de escopeta; pavio vira peca propria (osso Latch); ShellL/ShellR saem (bala e soquete novos)."""
    if bone in ("Latch", "ShellL", "ShellR"):
        return None
    x0, x1, y0, y1, z0, z1 = _bbox(geo)
    if bone == "Barrels" and z0 > -0.005 + 0.030 and 0.015 < y0 and y1 < 0.075 and x0 > -0.03 and x1 < 0.03:
        return geo, "Latch", mat, group                      # ouvido + corda + brasa + faiscas
    return geo, bone, mat, group


def extra_canhao(w):
    ZC = -0.005
    # BALA (ShellL): ferro preto facetado com brilho; casa = dentro da alma do cano
    w.put(WV.gem(0.0205, WV.DARK, 8, 6).mv(0, C.CANHAO["ball_home"][1], ZC), "ShellL")
    w.put(WV.gem(0.0062, WV.STEEL, 5, 3).mv(-0.010, C.CANHAO["ball_home"][1] + 0.008, ZC + 0.013), "ShellL")
    # SOQUETE / vareta (ShellR): cabeca de madeira com cinta de ferro + haste + punho de corda + pomo. Casa = dentro do cano.
    y = C.CANHAO["ram_home"][1]
    w.put(WV.lathe([(y + 0.000, 0.0150, WV.WOOD_L), (y + 0.004, 0.0185, WV.WOOD_L), (y + 0.022, 0.0185, WV.IRON), (y + 0.028, 0.0190, WV.IRON),
                    (y + 0.028, 0.0185, WV.WOOD), (y + 0.036, 0.0150, WV.WOOD), (y + 0.040, 0.0062, WV.WALNUT), (y + 0.170, 0.0058, WV.WALNUT),
                    (y + 0.170, 0.0085, WV.ROPE1), (y + 0.182, 0.0092, WV.ROPE2), (y + 0.194, 0.0085, WV.ROPE1), (y + 0.206, 0.0092, WV.ROPE2),
                    (y + 0.218, 0.0085, WV.BRASS), (y + 0.222, 0.0115, WV.BRASS), (y + 0.232, 0.0115, WV.BRASS), (y + 0.236, 0.0070)], 8, cz=ZC), "ShellR")


def rule_garrucha(geo, bone, mat, group):
    """Garrucha: nada de pente/ferrolho. Mag = vareta (nova); Slide = cartucho de papel (novo); Trigger = fuzil (frizzen);
    Hammer = cao (modelado ARMADO); bolsa do pomo, bloco da culatra e gatilho ficam fixos no Gun."""
    x0, x1, y0, y1, z0, z1 = _bbox(geo)
    if bone == "Mag" or bone == "Trigger":
        return geo, "Gun", mat, group
    if bone == "Slide":
        if y0 > -0.034 and y1 < -0.011 and z0 > 0.040 and z1 > 0.055:
            return geo, "Trigger", mat, group                  # fuzil (a chapa de aco que o cao bate)
        return geo, "Gun", mat, group
    if bone == "Gun" and z0 > -0.0200 and z1 < -0.0100 and y0 > 0.020 and y1 < 0.110 and x0 > -0.006 and x1 < 0.006:
        return None                                            # vareta antiga (curta): entra a nova no osso Mag
    if bone == "Hammer":
        return geo.rot('X', C.GARRUCHA["cock_deg"], (0, C.GARRUCHA["cock_piv"][1], C.GARRUCHA["cock_piv"][2])), bone, mat, group
    return geo, bone, mat, group


def extra_garrucha(w):
    g = C.GARRUCHA
    # VARETA (Mag): haste de nogueira com ponteira de latao, guardada sob o cano (casa visivel)
    zr = g["rod_home"][2]
    w.put(WV.lathe([(0.022, 0.0020, WV.BRASS), (0.026, 0.0030, WV.WALNUT), (0.110, 0.0030, WV.BRASS), (0.112, 0.0046, WV.BRASS),
                    (0.122, 0.0046, WV.GOLD), (0.126, 0.0030)], 6, cz=zr), "Mag")
    w.put(WV.lathe([(0.040, 0.0046, WV.BRASS), (0.048, 0.0046)], 6, cz=zr), "Gun")           # passador da vareta (fixo)
    # CARTUCHO de papel + bala de chumbo (Slide): casa = dentro do cano
    y, zb = g["cart_home"][1], g["cart_home"][2]
    w.put(WV.gem(0.0085, WV.STEEL, 6, 4).mv(0, y - 0.016, zb), "Slide")
    w.put(WV.lathe([(y - 0.014, 0.0078, '#d8c8a0'), (y + 0.016, 0.0078, '#b8a880'), (y + 0.020, 0.0040, '#d8c8a0'), (y + 0.030, 0.0052, '#b8a880'),
                    (y + 0.034, 0.0020)], 6, cz=zb), "Slide")
    w.put(WV.lathe([(y - 0.002, 0.0084, '#b83a30'), (y + 0.003, 0.0084)], 6, cz=zb), "Slide")   # fita vermelha


def rule_arpao(geo, bone, mat, group):
    """Arpao: o ferrolho de rifle vira peca fixa (Gun); o ARPAO passa para o osso Bolt (anima sozinho, sem grupo _harpoon)."""
    if bone == "Bolt":
        return None if _bbox(geo)[1] > 0.02 else (geo, "Gun", mat, group)      # sem alavanca de ferrolho
    if group == "harpoon":
        return geo, "Bolt", mat, ""
    return geo, bone, mat, group


def extra_arpao(w):
    import arpao_gatling
    AM.extra_model(w)
    arpao_gatling.extra_model(w)


RULES = {"canhao_mao": (rule_canhao, extra_canhao), "garrucha": (rule_garrucha, extra_garrucha), "arpao": (rule_arpao, extra_arpao)}


def build_models(ids):
    os.makedirs(WV.TMP, exist_ok=True)
    orig_put = WV.Weapon.put
    for wid in ids:
        if wid not in RULES:
            continue
        rule, extra = RULES[wid]

        def put(self, geo, bone, mat="default", group="", _rule=rule):
            r = _rule(geo, bone, mat, group)
            if r is None:
                return geo
            return orig_put(self, *r)
        WV.Weapon.put = put
        try:
            w = WV.BUILDERS[wid]()
        finally:
            WV.Weapon.put = orig_put
        if extra:
            extra(w)
        objs = WV.build_objects(w)
        WV.export_weapon(w, objs)
        if wid == "arpao":
            AM.split_closed_barrel(os.path.join(WV.OUT_MODELS, "weapon_arpao.htfm"))
            AM.export_workshop_prop(w)


# ================================================================== 2/3. assar + previas
def export_anims(wid):
    ctx = C.make(wid)
    out = {"weapon": wid, "base": ctx.base, "fps": 30, "interp": "linear",
           "clips": {}, "hide": ctx.hide, "notes": ctx.notes}
    for name, cl in ctx.clips.items():
        bones, poses, times = A.bake(ctx.rig, cl["length"], cl["pose"], ctx.bones, ctx.B, scale_bones=ctx.scale_bones)
        for b, chans in cl.get("skip", {}).items():
            for ch in chans:
                bones.get(b, {}).pop(ch, None)
            if b in bones and not bones[b]:
                del bones[b]
        out["clips"][name] = {"length": round(cl["length"], 4), "loop": bool(cl.get("loop", False)), "bones": bones,
                              "sounds": cl.get("sounds", [])}
        if "events" in cl:
            out["clips"][name]["events"] = cl["events"]
    if ctx.melee:
        out["melee"] = ctx.melee
    if ctx.hands:
        out["hands"] = ctx.hands
    os.makedirs(ANIMS, exist_ok=True)
    p = os.path.join(ANIMS, wid + ".anim.json")
    if wid == "arpao" and os.path.isfile(p):
        # NumPy/BLAS pode trocar o sinal de um zero. Conserve a serialização publicada
        # se o bake já provou igualdade de todas as curvas e sons do clipe original.
        try:
            with open(p, encoding="utf-8") as f:
                published = json.load(f)["clips"]
        except (ValueError, KeyError, TypeError):
            published = {}
        for name in ("Idle", "Inspect", "Reload", "ReloadLast", "FireLast"):
            if published.get(name) == out["clips"][name]:
                out["clips"][name] = published[name]
    with open(p, "w", encoding="utf-8") as f:
        json.dump(out, f, separators=(",", ":"), ensure_ascii=False)
    print(f"[anims] {wid}: " + "; ".join(f"{n} {c['length']}s {len(c['bones'])} ossos {sum(len(b.get('lp', [])) + len(b.get('lr', [])) for b in c['bones'].values())} chaves" for n, c in out["clips"].items())
          + f" | {os.path.getsize(p) // 1024} KB")
    return ctx


def render_clip(ctx, wid, name, n=7, cell=(400, 330)):
    cl = ctx.clips[name]
    skins, _ = A.load_weapon_skins(os.path.join(ROOT, "assets", "models", f"weapon_{wid}.htfm"))
    st = V.Stage(skins)
    V.setup_render(cell)
    L = cl["length"]
    ts = cl.get("shots") or [L * k / (n - 1) for k in range(n)]
    views = cl.get("views") or ctx.views
    per = cl.get("per_row", 7)
    rows = []
    for k, t in enumerate(ts):
        if k % per == 0:
            rows += [dict({"label": v["label"], "cells": []}, **({"h": int(cell[0] * 9 / 16)} if v.get("game") else {})) for v in views]
        pose = cl["pose"](t)
        st.pose(pose)
        if wid == "arpao":
            enabled = AM.visible_groups(cl["events"], t, 3 if name in ("Fire", "InspectMag") else 0) if "events" in cl else set()
            mag_visibility(st, enabled)
        for r, v in enumerate(views):
            frame = pose.world(ctx.gun) @ A.inv(ctx.B.world(ctx.gun)) @ ctx.PH if v.get("gun") else ctx.PH
            eye, tgt = A.pt(frame, v["eye"]), A.pt(frame, v["tgt"])
            if v.get("game"):        # camera real: 16:9, eixo +Z da raiz, sem inclinacao
                V.setup_render((cell[0], int(cell[0] * 9 / 16)))
                V.camera(eye, tgt, v["fov"], up=(0, 1, 0))
                bpy.context.scene.camera.data.clip_start = 0.005
            else:
                V.setup_render(cell)
                V.camera(eye, tgt, v.get("fov", 40), ortho=v["ortho"]*ctx.s if "ortho" in v else None, up=(0, 1, 0) if ctx.base == "Knife" else A.vec(frame, (0, 0, 1)))
            p = os.path.join(TMP, f"{wid}_{name}_{r}_{k}.png")
            V.render(p)
            snd = [s["name"] for s in cl.get("sounds", []) if (ts[k - 1] if k else -1) < s["t"] <= t]
            rows[len(rows) - len(views) + r]["cells"].append({"img": p, "cap": f"t={t:.2f}s" + (("  ♪ " + ", ".join(snd)) if snd and r == 0 else "")})
    tag = name.lower()
    man = os.path.join(TMP, f"man_{wid}_{name}.json")
    json.dump({"out": os.path.join(PREV, f"anim_{wid}_{tag}.png"), "title": f"{ctx.title} — {name} ({L:.2f}s)",
               "subtitle": cl.get("desc", ""), "rows": rows, "cell": list(cell)}, open(man, "w", encoding="utf-8"))
    subprocess.run([VENV_PY, os.path.join(HERE, "anims_v2_sheet.py"), man], check=True)


def mag_visibility(stage, enabled):
    prefix = "weapon_arpao_"
    for skin, obj in stage.items:
        if skin.name.startswith(prefix + "mag_"):
            obj.hide_render = skin.name[len(prefix):] not in enabled
        elif skin.name == prefix + "cano":              # cano fechado do arpao comum: some com a culatra aberta
            obj.hide_render = "mag_cano" in enabled


def render_arpao_models(ctx):
    skins, _ = A.load_weapon_skins(os.path.join(ROOT, "assets", "models", "weapon_arpao.htfm"))
    st = V.Stage(skins)
    pose = ctx.clips["Idle"]["pose"](0)
    st.pose(pose)
    frame = pose.world(ctx.gun) @ A.inv(ctx.B.world(ctx.gun)) @ ctx.PH
    for upgraded, tag in [(False, "base"), (True, "mag")]:
        mag_visibility(st, AM.visible_groups() if upgraded else set())
        for side in (True, False):
            V.setup_render((1280, 640) if side else (1280, 720))
            for sk, o in st.items:
                if sk not in skins:
                    o.hide_render = side
            if side:
                V.camera(A.pt(frame, (-2,-.08,.18)), A.pt(frame,(0,.206,-.04)),
                         ortho=.73*ctx.s, up=A.vec(frame,(0,0,1)))
            else:
                game = ctx.views[1]
                V.camera(A.pt(ctx.PH, game["eye"]), A.pt(ctx.PH, game["tgt"]), game["fov"])
                bpy.context.scene.camera.data.clip_start = .005
            view = "perfil" if side else "fp"
            V.render(os.path.join(PREV, f"model_arpao_{tag}_{view}.png"))


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    steps = [a for a in args if a in ("models", "anims", "render", "props")] or ["models", "anims", "render", "props"]
    ids = [a for a in args if a in C.ORDER] or C.ORDER
    only = [a.split("=")[1] for a in args if a.startswith("clip=")]
    os.makedirs(TMP, exist_ok=True)
    if "models" in steps:
        build_models(ids)
    if "anims" in steps or "render" in steps:
        for wid in ids:
            if wid not in C.MAKERS:
                continue
            ctx = export_anims(wid)
            if "render" in steps:
                if wid == "arpao":
                    render_arpao_models(ctx)
                for name in ctx.clips:
                    if (only and name not in only) or (not only and name not in ctx.preview):
                        continue
                    if wid == "arpao" and "events" in ctx.clips[name]:
                        render_clip(ctx, wid, name, cell=(560, 280))
                    else:
                        render_clip(ctx, wid, name)
    if "props" in steps:
        import anims_v2_props as PR
        PR.main()


if __name__ == "__main__":
    main()
