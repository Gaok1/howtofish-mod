"""Blender --background --factory-startup --python blender/props/mesa21_fichas.py"""
import math
import sys
from pathlib import Path

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT/'blender'))
import bpy
import htflib as H

CREAM, RED, INK, GOLD = '#ffe2a2', '#ef3434', '#201a26', '#ffab00'
COLORS = {
    100: (CREAM, RED, '#fff1cc', RED),
    500: (RED, CREAM, '#af2929', CREAM),
    1000: ('#123385', '#67e3ee', '#102756', CREAM),
    5000: ('#008553', CREAM, '#003d2b', GOLD),
    10000: (INK, GOLD, GOLD, INK),
}


def chip(value):
    body, rim, core, star = COLORS[value]
    verts, faces, colors = [], [], []

    def ring(radius, z):
        for i in range(10):
            a = i * math.pi / 5
            verts.append((radius*math.cos(a), radius*math.sin(a), z))

    def face(ids, color):
        faces.append(tuple(ids))
        colors.append(color)

    ring(.022, 0)
    ring(.022, .0045)
    ring(.0135, .0045)
    face(reversed(range(10)), body)
    for i in range(10):
        j = (i+1)%10
        color = rim if i%2 else body
        face((i,j,j+10,i+10),color)
        face((i+10,j+10,j+20,i+20),color)
    # Rosa dos ventos inscrita no miolo, sem faces sobrepostas.
    tips = (0,2,5,7,10)
    for k,(a,b) in enumerate(zip(tips,tips[1:])):
        angle = (a+b)*math.pi/10
        verts.append((.004*math.cos(angle),.004*math.sin(angle),.0045))
        for i in range(a,b):
            face((20+i,20+(i+1)%10,30+k),core)
    face([v for k in range(4) for v in (20+tips[k],30+k)],star)
    name = f'ficha_{value}'
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts,[],faces)
    obj = H.new_obj(name,mesh)
    H.paint(obj,lambda c,n,f: colors[f.index])
    return obj


if __name__=='__main__':
    H.clear_scene()
    for col in sorted({c for colors in COLORS.values() for c in colors}):
        u,v = H.uv_for(col)
        rgb = H.palette()[int(32*(1-v))*32+int(32*u)][2]
        print(col,'->','#%02x%02x%02x' % tuple(round(c*255) for c in rgb))
    parts = [chip(v) for v in COLORS]
    data = H.export_model(str(ROOT/'assets/models/prop_fichas21.htfm'),objects=parts,axis='world')
    for p in data['parts']:
        assert len(p['t']) <= 64*3
        print(p['name'],len(p['t'])//3)
