import sys, os, UnityPy
data = sys.argv[1]; out = sys.argv[2]; os.makedirs(out, exist_ok=True)
env = UnityPy.load(*[f"{data}/{f}" for f in sys.argv[3:]])
seen=set()
for o in env.objects:
    if o.type.name != "Material": continue
    try: m = o.read(); sh = m.m_Shader.read(); sn = sh.m_ParsedForm.m_Name
    except Exception: continue
    if not sn.startswith("Shader Graphs/"): continue
    for k,v in m.m_SavedProperties.m_TexEnvs:
        if v.m_Texture and v.m_Texture.path_id and k in ("_Colors","_Texture","_Normal_Map"):
            try:
                t = v.m_Texture.read()
                key=(t.m_Name,t.m_Width,t.m_Height)
                print(m.m_Name, sn, k, t.m_Name, t.m_Width, t.m_Height)
                if key in seen: continue
                seen.add(key)
                t.image.save(f"{out}/{t.m_Name}_{t.m_Width}x{t.m_Height}.png")
            except Exception as e: print("err", e)
