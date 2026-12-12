"""Despeja a hierarquia de uma cena do How to Fish: GameObjects, componentes e scripts."""
import sys, UnityPy
from collections import defaultdict
data = sys.argv[1]; level = sys.argv[2]
env = UnityPy.load(f"{data}/{level}", f"{data}/globalgamemanagers.assets")
objs = {}
for o in env.objects:
    if o.assets_file.name.endswith(level) or True:
        objs[(o.assets_file.name, o.path_id)] = o
gos = [o for o in env.objects if o.type.name == "GameObject" and o.assets_file.name.endswith(level)]
def comp_name(c):
    try:
        t = c.deref()
        tn = t.type.name
        if tn == "MonoBehaviour":
            mb = t.read(check_read=False)
            try:
                sc = mb.m_Script.read()
                return sc.m_ClassName
            except Exception as e:
                return "MB?"
        return tn
    except Exception as e:
        return f"?{e.__class__.__name__}"
tf_children = {}
roots = []
info = {}
for g in gos:
    go = g.read()
    comps = [comp_name(c.component if hasattr(c,'component') else c[1] if isinstance(c,tuple) else c) for c in go.m_Component]
    tr = None
    for c in go.m_Component:
        cc = c.component if hasattr(c,'component') else c
        try:
            t = cc.deref()
            if t.type.name in ("Transform","RectTransform"):
                tr = t.read()
        except: pass
    info[g.path_id] = (go.m_Name, comps, tr, go.m_IsActive)
# build tree via transforms
tr_to_go = {}
for pid,(n,c,tr,a) in info.items():
    if tr: tr_to_go[tr.object_reader.path_id] = pid
children = defaultdict(list); roots=[]
for pid,(n,c,tr,a) in info.items():
    if not tr: continue
    par = tr.m_Father.path_id if tr.m_Father else 0
    if par and par in tr_to_go: children[tr_to_go[par]].append(pid)
    else: roots.append(pid)
maxd = int(sys.argv[3]) if len(sys.argv)>3 else 99
def show(pid, d):
    n,c,tr,a = info[pid]
    p = tr.m_LocalPosition
    s = tr.m_LocalScale
    comps = [x for x in c if x not in ("Transform",)]
    print("  "*d + f"{n}{'' if a else ' (off)'} [{', '.join(comps)}] pos=({p.x:.1f},{p.y:.1f},{p.z:.1f}) sc=({s.x:.2f},{s.y:.2f},{s.z:.2f})")
    if d < maxd:
        for ch in children[pid]: show(ch, d+1)
    elif children[pid]:
        print("  "*(d+1) + f"... {len(children[pid])} filhos")
for r in roots: show(r, 0)
