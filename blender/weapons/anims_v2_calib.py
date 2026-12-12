"""Calibracao da camera real: renderiza um quadro de um clipe com um olho/FOV dados (espaco holder) e sobrepoe na
foto tirada no jogo (build/fotos/anims). Uso:
  blender --background --factory-startup --python blender/weapons/anims_v2_calib.py -- <saida.png> <ex> <ey> <ez> <fov> [pitch] -- <arma>:<Clipe>:<t>:<foto> ...
"""
import bpy, json, math, os, sys, subprocess
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(ROOT, "blender"))
import animlib as A, anims_v2_render as V, anims_v2_clips as C

TMP = os.path.join(ROOT, "build", "previews", "av2")
VENV_PY = r"D:\tools\htf-venv\Scripts\python.exe"


def main():
    a = sys.argv[sys.argv.index("--") + 1:]
    i = a.index("--")
    out, ex, ey, ez, fov = a[0], float(a[1]), float(a[2]), float(a[3]), float(a[4])
    pitch = float(a[5]) if i > 5 else 0.0
    jobs = [j.split(":") for j in a[i + 1:]]
    cells = []
    ctxs = {}
    for k, (wid, clip, t, foto) in enumerate(jobs):
        if wid not in ctxs:
            ctxs[wid] = C.make(wid)
        ctx = ctxs[wid]
        skins, _ = A.load_weapon_skins(os.path.join(ROOT, "assets", "models", f"weapon_{wid}.htfm"))
        st = V.Stage(skins)
        V.setup_render((1280, 720))
        st.pose(ctx.clips[clip]["pose"](float(t)))
        eye = np.array([ex, ey, ez])
        d = np.array([0, math.sin(math.radians(pitch)), math.cos(math.radians(pitch))])
        V.camera(eye, eye + d, fov)
        bpy.context.scene.camera.data.clip_start = 0.005
        p = os.path.join(TMP, f"calib_{k}.png")
        V.render(p)
        cells.append((p, os.path.join(ROOT, "build", "fotos", "anims", foto), f"{wid} {clip} t={t}"))
    code = r'''
import sys, json
from PIL import Image, ImageDraw
cells = json.loads(sys.argv[1]); out = sys.argv[2]
W, H = 1280, 720
S = Image.new("RGB", (W * 2, H * len(cells)))
for k, (r, f, cap) in enumerate(cells):
    ph = Image.open(f).convert("RGB").resize((W, H))
    rr = Image.open(r).convert("RGBA")
    al = rr.getchannel("A")
    rr = Image.merge("RGBA", [q.point(lambda v: int(255 * (v / 255) ** 0.62)) for q in rr.split()[:3]] + [al])
    ov = ph.copy()
    edge = Image.new("RGBA", (W, H), (255, 0, 255, 0))
    half = rr.copy(); half.putalpha(al.point(lambda v: int(v * 0.55)))
    ov.paste(half, (0, 0), half)
    S.paste(ph, (0, k * H)); S.paste(ov, (W, k * H))
    ImageDraw.Draw(S).text((W + 10, k * H + 100), cap, fill=(255, 255, 0))
S.save(out)
'''
    subprocess.run([VENV_PY, "-c", code, json.dumps(cells), out], check=False)
    print("[calib]", out)


if __name__ == "__main__":
    main()
