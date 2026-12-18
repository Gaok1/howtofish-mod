"""Desenho vetorial do baralho. Executar com python3 e rsvg-convert."""
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
ATLAS = ROOT/'assets/art/mesa21/cartas.png'
PREV = ROOT/'build/previews/mesa21'
PAPER, BLACK, RED, GOLD, NAVY = '#fff1d1', '#171523', '#c6182e', '#ffbd43', '#173149'
SUITS = (
    'M0 -49 C-11 -31 -48 -12 -46 11 Q-42 44 -8 25 L-19 47 H19 L8 25 Q42 44 46 11 C48 -12 11 -31 0 -49',
    'M0 47 C-9 33 -47 7 -47 -18 C-47 -51 -12 -53 0 -31 C12 -53 47 -51 47 -18 C47 7 9 33 0 47',
    'M0 -50 L40 0 0 50 -40 0Z',
    'M-10 -6 C-39 -19 -23 -48 0 -48 S39 -19 10 -6 C50 -23 62 31 27 32 Q13 33 7 21 L18 47 H-18 L-7 21 Q-13 33 -27 32 C-62 31 -50 -23 -10 -6'
)
RANKS = ['A'] + list(map(str,range(2,11))) + list('JQK')


def path(d, fill, stroke='none', w=2):
    return f'<path d="{d}" fill="{fill}" stroke="{stroke}" stroke-width="{w}" stroke-linejoin="round" stroke-linecap="round"/>'


def box(x,y,w,h,c,r=0,stroke='none',sw=2):
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="{c}" stroke="{stroke}" stroke-width="{sw}"/>'


def dot(x,y,r,c):
    return f'<circle cx="{x}" cy="{y}" r="{r}" fill="{c}"/>'


def group(content, x=0,y=0,k=1,angle=0):
    return f'<g transform="translate({x} {y}) rotate({angle}) scale({k})">{content}</g>'


def pip(i,x,y,size,flip=False,col=None):
    return group(path(SUITS[i],col or (RED if i in (1,2) else BLACK)),x,y,size/100,180 if flip else 0)


def pips(i,n):
    if n == 1:
        return (path('M100 51 L163 140 100 229 37 140Z','none','#d7a156',3)
                + pip(i,100,140,116) + pip(i,100,146,35,col=GOLD))
    ys = [55,225] if n < 6 else [55,140,225] if n < 9 else [55,111,169,225]
    pts = [(x,y) for x in ([100] if n<4 else [73,127]) for y in ys]
    if n in (3,5,9):
        pts.append((100,140))
    if n in (7,8,10):
        pts.append((100,(ys[0]+ys[1])/2))
    if n in (8,10):
        pts.append((100,(ys[-2]+ys[-1])/2))
    return ''.join(pip(i,x,y,41 if n<=6 else 35 if n<10 else 32,y>140) for x,y in pts)


def skull(light,dark):
    s = path('M-33 2 V-13 Q-31 -36 0 -36 T33 -13 V2 L26 11 17 13 17 27 H-17 V13 L-26 11Z',light)
    s += path('M-23 -13 L-5 -7 Q-6 7 -18 4 Q-26 3 -23 -13 M23 -13 L5 -7 Q6 7 18 4 Q26 3 23 -13 M0 2 L-5 11 H5Z',dark)
    return s+box(-7,18,4,10,dark)+box(3,18,4,10,dark)


def portrait(i,rank):
    coat = ['#177c80','#b6283d','#a24723','#435192'][i]
    skin = ['#efa769','#ffc080','#b66a46','#d68b50'][i]
    hair = ['#432538','#a83324','#361e29','#60322f'][i]
    s = group(path('M0 -104 L64 -28 V38 L0 104 -64 38 V-28Z',coat,GOLD,5),100,139)
    s += dot(100,133,68,GOLD) + dot(100,133,62,'#ffdb85')
    s += box(50,98,100,98,hair,29,BLACK,5)
    s += path('M45 187 L86 164 H117 L151 187 V209 L100 240 45 209Z',NAVY,BLACK,5)
    s += path('M46 186 L69 175 100 217 130 175 150 186 100 231Z',GOLD)
    s += box(55,88,90,86,skin,31,BLACK,5)
    s += box(73,121,10,18,BLACK,5)+box(117,121,10,18,BLACK,5)
    s += path('M92 148 Q101 155 109 147','none',BLACK,5)
    for x in (50,150):
        s += dot(x,149,9,BLACK)+dot(x,149,6,GOLD)
    if rank=='J':
        s += path('M53 92 Q60 45 101 48 Q145 47 148 94 L161 120 146 117 139 106 52 105Z',RED,BLACK,5)
        s += path('M52 102 L55 84 Q100 73 145 85 L148 103 Q100 95 52 102Z',RED,BLACK,5)
        s += dot(149,98,11,RED)+path('M69 178 L100 202 131 178','none',PAPER,8)
        for x in (68,79,121,132):
            s += dot(x,91,3,PAPER)
    elif rank=='Q':
        s += path('M50 121 L54 80 98 65 149 83 149 117 Q115 118 103 96 Q90 117 50 121',hair,BLACK,5)
        s += path('M52 50 L80 68 100 36 120 68 148 50 135 91 H65Z',GOLD,BLACK,5)
        s += path('M90 148 H111 Q101 165 90 148',RED)
        for x in (65,135):
            s += dot(x,143,5,'#e7654c')
        s += path('M68 180 Q100 213 132 180','none',PAPER,6)
    else:
        s += path('M55 130 L76 151 100 143 124 151 145 130 V168 L123 186 116 182 100 200 77 182 70 185 55 165Z',hair,BLACK,5)
        s += path('M87 160 Q100 154 113 160 Q100 172 87 160',PAPER)
        s += path('M65 101 L142 132','none',BLACK,6)+dot(121,127,16,BLACK)
        s += path('M57 100 L42 65 69 71 Q100 9 131 71 L158 65 143 100Z',NAVY,BLACK,5)
        s += box(56,92,88,10,RED,3,BLACK,3)+group(skull(PAPER,NAVY),100,71,.51)
    if rank!='K':
        s += pip(i,100,78 if rank=='Q' else 89,24,col=NAVY if rank=='Q' else PAPER)
    return s+dot(100,211,17,GOLD)+pip(i,100,211,25)


def face(i,rank):
    ink = RED if i in (1,2) else BLACK
    s = box(0,0,200,280,PAPER) + box(6,6,188,268,'none',10,'#d9b679',2)
    s += group(portrait(i,rank),22,12,'.78 .92') if rank in 'JQK' else pips(i, RANKS.index(rank)+1)
    k = .455 if rank=='10' else .72
    index = (f'<text transform="translate(34 58) scale({k} 1)" text-anchor="middle" font-family="DejaVu Sans" font-size="56" font-weight="bold" fill="{ink}">{rank}</text>'
             +pip(i,34,88 if rank in 'JQ' else 80,33))
    if rank=='J':
        index = path('M23 17 H48 V46 Q48 63 19 58 V49 Q38 53 38 45 V26 H23Z',ink)+pip(i,34,82,33)
    return s+index+group(index,200,280,1,180)


def back(i):
    base,mid,trim,light = [('#68182c','#b41f35',GOLD,PAPER),('#153068','#337fb9','#9eefff','#ffffff'),
                           ('#071425','#0c3b40','#4ae3a8','#c5ffcd')][i]
    s = box(0,0,200,280,PAPER)+box(6,6,188,268,base,12)+box(14,14,172,252,mid,6,trim,3)
    for x in (34,67,100,133,166):
        for y in range(38,250,34):
            s += group(path('M0 -13 L13 0 0 13 -13 0Z',base),x,y)
    for a in (0,180):
        motif = path('M-73 -80 V-110 H-39 M73 -80 V-110 H39 M-24 -107 H24', 'none',trim,4)
        for x in (-59,0,59):
            motif += group(path('M0 -10 L3 -3 10 0 3 3 0 10 -3 3 -10 0 -3 -3Z',light),x,-96)
        s += group(motif,100,140,1,a)
    s += path('M100 46 L172 112 V168 L100 234 28 168 V112Z',base,trim,5)
    if i==0:
        bone=box(-53,-5,106,10,light)
        for x in (-51,51):
            bone+=dot(x,-5,7,light)+dot(x,5,7,light)
        s += group(bone,100,143,1.23,42)+group(bone,100,143,1.23,-42)
        s += dot(100,134,39,base)+group(skull(light,base),100,138,1.16)
        s += path('M60 119 Q64 88 101 88 T140 119Z',mid,trim,4)+dot(100,104,6,trim)
    elif i==1:
        s += path('M43 94 L100 114 157 94 139 165 100 204 61 165Z',trim)
        for x in (76,124):
            s += dot(x,134,24,light)+dot(x,134,16,base)+dot(x-4,130,6,light)
        s += path('M88 154 L100 146 112 154 100 170Z',base)
        for y in (84,186):
            s += pip(2,100,y,28,col=light)
    else:
        s += path('M100 81 V162 M54 101 H144','none',trim,6)
        s += path('M62 106 H138 L150 147 Q100 134 50 147Z',light)
        s += group(skull(base,light),100,123,.47)
        s += path('M43 150 L100 161 157 150 136 176 H64Z',trim)
        s += path('M52 179 Q64 167 76 179 T100 179 T124 179 T148 179','none',light,7)
    return s


def render(file,w,h,s):
    converter = shutil.which('rsvg-convert') or next(Path('/nix/store').glob('*-librsvg-*/bin/rsvg-convert'))
    svg = f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}">{s}</svg>'
    file.parent.mkdir(parents=True,exist_ok=True)
    subprocess.run([converter,'-o',file],input=svg.encode(),check=True)


if __name__=='__main__':
    cards = [face(i,r) for i in range(4) for r in RANKS]+[back(i) for i in range(3)]
    cards += [''.join(box(0,y,200,4,PAPER)+box(0,y+4,200,1,'#9b968e') for y in range(0,280,5))]
    sheet = box(0,0,2600,1400,NAVY)+box(2400,1120,200,280,'black')
    sheet += ''.join(group(c,200*(j%13),280*(j//13)) for j,c in enumerate(cards))
    render(ATLAS,2600,1400,sheet)
    preview = box(0,0,1560,788,'#102431')+group(sheet,24,44,.5)
    for j,c in enumerate((22,0,45,29,24,51)):
        preview += group(cards[c],1400,44+j*120,100/280)
    render(PREV/'cartas_folha.png',1560,788,preview)
