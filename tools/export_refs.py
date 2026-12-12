"""Exporta as malhas com ossos (SkinnedMeshRenderer) do jogo para blender/ref/<malha>.json.

Uso: python export_refs.py "<How to Fish_Data>" [filtro_nome ...]
Saida por malha: {name, v, n, uv, t, bw (4 indices + 4 pesos por vertice), bindposes (16 floats, linha a linha),
bones (nomes, na ordem do SkinnedMeshRenderer), root, owner (GameObject do renderer), bounds}
Espaco = espaco da malha no Unity (o mesmo que o jogo usa), sem conversao.
"""
import json, os, sys
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler

data_dir = sys.argv[1]
filters = [f.lower() for f in sys.argv[2:]]
out_dir = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "blender", "ref")
os.makedirs(out_dir, exist_ok=True)

env = UnityPy.load(data_dir)
count = 0
index = {}
for obj in env.objects:
    if obj.type.name != "SkinnedMeshRenderer":
        continue
    try:
        smr = obj.read()
        if not smr.m_Mesh or smr.m_Mesh.path_id == 0:
            continue
        mesh = smr.m_Mesh.read()
        name = mesh.m_Name
        if filters and not any(f in name.lower() for f in filters):
            continue
        go = smr.m_GameObject.read()
        bones = []
        for b in smr.m_Bones:
            try:
                bones.append(b.read().m_GameObject.read().m_Name)
            except Exception:
                bones.append("?")
        root = ""
        try:
            if smr.m_RootBone and smr.m_RootBone.path_id:
                root = smr.m_RootBone.read().m_GameObject.read().m_Name
        except Exception:
            pass
        mh = MeshHandler(mesh)
        mh.process()
        tris = []
        for sub in mh.get_triangles():
            for t in sub:
                tris.extend(t)
        nv = len(mh.m_Vertices)
        if os.environ.get("DBG"): print(name, (mh.m_BoneIndices or [None])[0], (mh.m_BoneWeights or [None])[0], [(c.dimension, c.format) for c in mesh.m_VertexData.m_Channels])
        bw = []
        bi = mh.m_BoneIndices or [(0, 0, 0, 0)] * nv
        ww = mh.m_BoneWeights or [(1, 0, 0, 0)] * nv
        for i in range(nv):
            ii = [int(x) for x in bi[i][:4]]; wv = [round(float(x), 4) for x in ww[i][:4]]
            if len(wv) < len(ii):  # pesos implicitos: o ultimo = 1 - soma
                wv.append(round(1.0 - sum(wv), 4))
            ii += [0] * (4 - len(ii)); wv += [0.0] * (4 - len(wv))
            bw.extend(ii + wv)
        bp = []
        for m in mesh.m_BindPose:
            bp.append([m.e00, m.e01, m.e02, m.e03, m.e10, m.e11, m.e12, m.e13,
                       m.e20, m.e21, m.e22, m.e23, m.e30, m.e31, m.e32, m.e33])
        vs = mh.m_Vertices
        rec = {
            "name": name, "owner": go.m_Name, "root": root, "bones": bones, "bindposes": bp,
            "v": [round(c, 5) for p in vs for c in p[:3]],
            "n": [round(c, 4) for p in (mh.m_Normals or []) for c in p[:3]],
            "uv": [round(c, 5) for p in (mh.m_UV0 or []) for c in p[:2]],
            "t": tris, "bw": bw,
            "bounds": {"min": [min(p[i] for p in vs) for i in range(3)], "max": [max(p[i] for p in vs) for i in range(3)]},
        }
        fn = os.path.join(out_dir, name + ".json")
        with open(fn, "w", encoding="utf-8") as f:
            json.dump(rec, f, separators=(",", ":"))
        index[name] = {"owner": go.m_Name, "verts": nv, "tris": len(tris) // 3, "bones": bones,
                       "size": [round(rec["bounds"]["max"][i] - rec["bounds"]["min"][i], 3) for i in range(3)]}
        count += 1
    except Exception as e:
        print("erro", obj.path_id, e)
with open(os.path.join(out_dir, "_index.json"), "w", encoding="utf-8") as f:
    json.dump(index, f, indent=1)
print("exportadas", count)
