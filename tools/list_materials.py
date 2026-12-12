import sys, UnityPy, collections
data = sys.argv[1]
env = UnityPy.load(*[f"{data}/{f}" for f in sys.argv[2:]])
shaders = collections.Counter(); mats=[]
for o in env.objects:
    if o.type.name == "Material":
        try:
            m = o.read()
            sh = m.m_Shader.read() if m.m_Shader else None
            sn = sh.m_ParsedForm.m_Name if sh and hasattr(sh,'m_ParsedForm') and sh.m_ParsedForm else (sh.m_Name if sh else '?')
        except Exception as e:
            sn = f"?{e}"
        shaders[sn]+=1
        texs = []
        try:
            for k,v in m.m_SavedProperties.m_TexEnvs:
                if v.m_Texture and v.m_Texture.path_id: texs.append(k)
        except: pass
        cols = {}
        try:
            for k,v in m.m_SavedProperties.m_Colors:
                if k in ("_BaseColor","_Color"): cols[k]=(round(v.r,2),round(v.g,2),round(v.b,2))
        except: pass
        mats.append((m.m_Name, sn, texs, cols))
for s,c in shaders.most_common(): print(c, s)
print("----")
for m in mats[:400]: print(m)
