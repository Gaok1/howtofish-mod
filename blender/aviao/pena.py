"""Pena-de-geada. A raque segue o arco de cada fileira de barbas."""
import sys,os
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.dirname(__file__))
from kit import *

def build():
    m=Model('pena_')
    p=m.part('barbas')
    g=m.part('cristais','glow')
    def stem(t):
        return Vector((.07*t*t-.035*t-.008,t*.474-.236,.027*sin(pi*t)-.012))
    ts=[-.06,0,.24,.5,.73,.923,1]
    p.add(sweep([stem(t) for t in ts],[.011,.012,.009,.007,.005,.004,.001],5,BONE))
    for s,_ in sides:
        for i in range(14):
            t=.106+i*.059
            w=.071*sin((i+1)*pi/16)**.57*(1+.063*s)
            color=IRON if i in (2,5,8,11) else SNOW if i%2 else FUR
            a=stem(t)
            b=stem(t+.112)+Vector((s*w,0,-.006))
            if i%4==2:b.x-=s*.011
            p.add(loft([[(v.x,v.y+u*r,v.z+h*r) for u,h in ((1,-.15),(0,.427),(-1,-.15))]
                        for v,r in [(a,.025),(b,.011)]],
                       lambda j,k:color if k!=2 or color==IRON else DOWN))
            if i%3==1:
                g.add(chip(a.lerp(b,.64),b+Vector((s*.013,.021,.016)),.009))
    for s in (-1,0,1):
        g.add(chip(stem(.898),stem(1)+Vector((s*.019,.042-abs(s)*.026,.012)),.012))
    g.add(lathe([(-.278,0,SKY),(-.256,.026,ICE),(-.232,.021,SKY),(-.216,0)],6).mv(*(-.008,0,-.014)))
    p.add(wrap(-.228,-.205,.014,2,(BR,GOLD),5).mv(-.008,0,-.011))
    verts=p.v+g.v
    mid=[(min(v[i] for v in verts)+max(v[i] for v in verts))/-2 for i in range(3)]
    for part in (p,g):part.mv(*mid)
    data=m.export('item_pena_coruja')
    print(data['bounds'])
    assert triangles(data)<=600

if __name__=='__main__':
    build()
