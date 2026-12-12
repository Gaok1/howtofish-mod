"""Projeteis e fx das armas v2 (modelos estaticos, axis "world", origem no centro, voo em +Z do Unity = +Y do Blender).
  proj_bala_canhao  bala de ferro (r 10 cm) com rastro de fumaca atras
  proj_arpao        arpao farpado de 0,9 m + pedaco de corda atras
  proj_gelo         estilhaco de gelo (glow) com lascas
  fx_fumaca         nuvem de fumaca low-poly de ~1 m (o C# escala 0,3x..1,4x)
Uso: chamado por anims_v2.py (passo "props") ou sozinho:
  blender --background --factory-startup --python blender/weapons/anims_v2_props.py
Previa: build/previews/projeteis.png"""
import bpy, bmesh, json, math, os, sys, random, subprocess
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(ROOT, "blender"))
import htflib as H
import weapons_v2 as WV
from weapons_v2 import Geo, lathe, sweep, slab, gem, ball, shard

OUT = os.path.join(ROOT, "assets", "models")
PREV = os.path.join(ROOT, "build", "previews")
TMP = os.path.join(PREV, "av2")
VENV_PY = r"D:\tools\htf-venv\Scripts\python.exe"
SMOKE = ['#f0ece4', '#d8d4cc', '#b8b4ac', '#989490']


def objs_from(parts):
    """parts: [(nome, material, Geo)] -> objetos Blender pintados."""
    H.clear_scene()
    out = []
    for name, mat, g in parts:
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(p) for p in g.v], [], g.f)
        me.update()
        bm = bmesh.new(); bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        bm.to_mesh(me); bm.free()
        o = H.new_obj(name, me, mat, "none")
        cols = g.c
        H.paint(o, lambda c, n, f: cols[f.index])
        out.append(o)
    return out


def puff(r, col, seed, squash=1.0):
    g = ball(r, col, 1).jit(r * 0.13, seed)
    rnd = random.Random(seed)
    g.c = [col if rnd.random() > 0.35 else SMOKE[min(3, SMOKE.index(col) + 1)] for _ in g.f]
    return g.sc(1, 1, squash)


def bala_canhao():
    iron = gem(0.10, WV.DARK, 8, 6)
    rnd = random.Random(3)
    iron.c = [WV.DARK if rnd.random() > 0.25 else WV.IRON for _ in iron.f]
    iron.add(gem(0.030, WV.STEEL, 5, 3).mv(-0.045, 0.040, 0.062))                 # brilho
    iron.add(lathe([(-0.004, 0.101, WV.INK), (0.004, 0.101)], 8).rot('Z', 90))     # costura da fundicao
    smoke = Geo()
    for i, (y, r, c, dx, dz) in enumerate(((-0.17, 0.085, 3, 0.02, 0.01), (-0.30, 0.070, 2, -0.03, 0.03), (-0.42, 0.058, 1, 0.02, -0.02),
                                           (-0.53, 0.044, 0, -0.01, 0.03), (-0.62, 0.030, 0, 0.02, 0.0))):
        smoke.add(puff(r, SMOKE[c], 10 + i).mv(dx, y, dz))
    spark = Geo()
    for i, (dx, dy, dz) in enumerate(((.5, -1, .4), (-.6, -1, .2), (.1, -1, -.7), (-.3, -1, .8))):
        spark.add(shard(0.07, 0.012, '#ffb040', 3, 20 + i).aim((dx, dy, dz)).mv(dx * 0.07, -0.085, dz * 0.07))
    return [("proj_bala_canhao", "default", iron), ("proj_bala_canhao_fumaca", "default", smoke), ("proj_bala_canhao_glow", "glow", spark)]


def arpao():
    g = Geo()
    g.add(lathe([(-0.42, 0.012, WV.STEEL), (-0.40, 0.016, WV.STEEL), (0.26, 0.016, WV.LSTEEL), (0.29, 0.024, WV.LSTEEL), (0.32, 0.018)], 6))
    head = [(0.30, 0.000), (0.33, 0.030), (0.27, 0.085), (0.38, 0.050), (0.52, 0.000), (0.38, -0.050), (0.27, -0.085), (0.33, -0.030)]
    g.add(slab(head, 0.020, 0.009, WV.LSTEEL))
    g.add(slab([(0.31, 0.000), (0.36, 0.036), (0.48, 0.000), (0.36, -0.036)], 0.020, 0.009, WV.STEEL).rot('Y', 90))
    g.add(lathe([(-0.02, 0.026, WV.BRASS), (0.01, 0.026)], 6))                     # argola
    g.add(lathe([(-0.43, 0.022, WV.BRASS), (-0.40, 0.022)], 6))                    # culote
    rope = sweep([(0, -0.005, -0.022), (0.012, -0.10, -0.060), (-0.010, -0.26, -0.075), (0.014, -0.44, -0.050), (-0.008, -0.62, -0.060), (0.0, -0.80, -0.040)],
                 [0.011, 0.011, 0.011, 0.011, 0.010, 0.008], 5, [WV.ROPE1, WV.ROPE2, WV.ROPE1, WV.ROPE2, WV.ROPE1])
    for p in g.v:
        p.y += 0.15
    for p in rope.v:
        p.y += 0.15
    return [("proj_arpao", "default", g), ("proj_arpao_corda", "default", rope)]


def gelo():
    core = lathe([(-0.16, 0.0, WV.GLOW_B), (-0.10, 0.040, WV.GLOW_C), (0.02, 0.052, WV.GLOW_C), (0.20, 0.0)], 5, sx=1.0, sz=0.75).jit(0.004, 5)
    shell = Geo()
    for i, (L, r, d, o) in enumerate(((0.16, 0.022, (0.45, 0.7, 0.5), (0.02, -0.04, 0.02)), (0.14, 0.020, (-0.5, 0.7, 0.35), (-0.02, -0.02, 0.01)),
                                      (0.12, 0.018, (0.1, 0.6, -0.75), (0.0, -0.05, -0.02)), (0.10, 0.016, (-0.3, -0.8, 0.5), (-0.01, -0.09, 0.02)),
                                      (0.09, 0.015, (0.4, -0.8, -0.3), (0.02, -0.10, -0.01)))):
        shell.add(shard(L, r, WV.ICE if i % 2 else WV.ICE2, 4, 30 + i, WV.FROST).aim(d).mv(*o))
    return [("proj_gelo_glow", "glow", core), ("proj_gelo", "default", shell)]


def fumaca():
    g = Geo()
    for i, (x, y, z, r, c) in enumerate(((0.0, 0.0, 0.0, 0.30, 1), (0.22, 0.05, 0.10, 0.22, 0), (-0.20, 0.02, 0.12, 0.23, 0), (0.05, 0.10, 0.26, 0.20, 0),
                                         (-0.08, -0.06, -0.20, 0.22, 2), (0.20, -0.04, -0.14, 0.18, 2), (-0.24, 0.0, -0.10, 0.17, 3), (0.0, 0.24, 0.0, 0.19, 1),
                                         (0.02, -0.24, 0.04, 0.18, 1))):
        g.add(puff(r, SMOKE[c], 40 + i, 0.92).mv(x, y, z))
    return [("fx_fumaca", "default", g)]


PROPS = [("proj_bala_canhao", bala_canhao, "Bala de canhão + rastro"), ("proj_arpao", arpao, "Arpão farpado + corda"),
         ("proj_gelo", gelo, "Estilhaço de gelo (glow)"), ("fx_fumaca", fumaca, "Nuvem de fumaça (~1 m)")]


def render(objs, path, azim, elev, size=(700, 520)):
    sc = bpy.context.scene
    mat = H.palette_material()
    pts = []
    for o in objs:
        o.data.materials.clear(); o.data.materials.append(mat)
        pts += [o.matrix_world @ v.co for v in o.data.vertices]
    mn = Vector([min(p[i] for p in pts) for i in range(3)]); mx = Vector([max(p[i] for p in pts) for i in range(3)])
    cen = (mn + mx) / 2
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_shadows = False
    sh.show_cavity = True; sh.cavity_type = 'BOTH'; sh.show_object_outline = True
    sc.display.render_aa = '8'
    sc.render.film_transparent = True
    sc.view_settings.view_transform = 'Standard'
    cd = bpy.data.cameras.new("_cam"); cd.type = 'ORTHO'; cd.clip_end = 100; cd.clip_start = 0.001
    cam = bpy.data.objects.new("_cam", cd); sc.collection.objects.link(cam)
    a, e = math.radians(azim), math.radians(elev)
    d = Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
    cam.location = cen + d * 5
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.view_layer.update()
    inv = cam.matrix_world.inverted()
    cp = [inv @ p for p in pts]
    wdt = max(p.x for p in cp) - min(p.x for p in cp); hgt = max(p.y for p in cp) - min(p.y for p in cp)
    cd.ortho_scale = max(wdt, hgt * size[0] / size[1]) * 1.15
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)


def main():
    os.makedirs(TMP, exist_ok=True)
    rows = [{"label": "3/4 (voo para a direita/fundo = +Z do Unity)", "cells": []}, {"label": "de lado", "cells": []}]
    for name, fn, title in PROPS:
        objs = objs_from(fn())
        d = H.export_model(os.path.join(OUT, name + ".htfm"), objects=objs, axis="world")
        b = d["bounds"]
        dims = [round(b["max"][i] - b["min"][i], 2) for i in range(3)]
        tris = sum(len(p["t"]) // 3 for p in d["parts"])
        for r, (az, el) in enumerate(((-58, 22), (0, 4))):
            p = os.path.join(TMP, f"prop_{name}_{r}.png")
            render(objs, p, az, el)
            rows[r]["cells"].append({"img": p, "cap": f"{name} — {title} · {tris} tris · {dims[0]}×{dims[1]}×{dims[2]} m (x,y,z Unity)" if r == 0 else ""})
    man = os.path.join(TMP, "man_props.json")
    json.dump({"out": os.path.join(PREV, "projeteis.png"), "title": "Projéteis e fx das armas v2", "subtitle": "Origem no centro, +Z (Unity) = direção de voo; escala 1 = metros.",
               "rows": rows, "cell": [700, 520]}, open(man, "w", encoding="utf-8"))
    subprocess.run([VENV_PY, os.path.join(HERE, "anims_v2_sheet.py"), man], check=False)


if __name__ == "__main__":
    main()
