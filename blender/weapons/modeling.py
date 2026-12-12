"""Low-poly meshes shared by the arsenal and pirate outfit. All distances are metres."""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
sys.path.insert(0, str(HERE.parent))
import htflib as H

BRASS = '#f0bb50'
GOLD = '#ffe8a1'
BRONZE = '#a88439'
IRON = '#374f5e'
RIM = '#616f76'
DARK = '#1d282f'
INK = '#111416'
WOOD = '#a85739'
WALNUT = '#794d28'
ROPE = '#ebd4c1'
IVORY = '#ebdec1'
ICE = '#a1e5ff'
MINT = '#a1fffc'


class Part:
    def __init__(self, name, material='default'):
        self.name, self.material = name, material
        self.verts, self.faces, self.colors = [], [], []

    def face(self, indices, color):
        self.faces.append(indices)
        self.colors.append(color)

    def patch(self, points, color):
        start = len(self.verts)
        self.verts.extend(points)
        self.face(tuple(range(start, len(self.verts))), color)

    def loft(self, rows, color, caps=True):
        """Rows wind counterclockwise looking back along the loft."""
        start = len(self.verts)
        n = len(rows[0])
        for row in rows:
            self.verts.extend(row)
        shade = color if callable(color) else lambda k, j: color
        if caps:
            self.face(tuple(start+i for i in reversed(range(n))), shade(-1, 0))
        for k in range(len(rows)-1):
            for j in range(n):
                a, b = start+k*n+j, start+k*n+(j+1)%n
                self.face((a, b, b+n, a+n), shade(k, j))
        if caps:
            end = start+(len(rows)-1)*n
            self.face(tuple(end+i for i in range(n)), shade(len(rows)-1, 0))

    def build(self):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.verts, [], self.faces)
        mesh.update()
        obj = H.new_obj(self.name, mesh, self.material, 'none')
        H.paint(obj, lambda c, n, f: self.colors[f.index])
        return obj


def tube(part, points, radii, color, sides=8, phase=0):
    """Transport a polygonal section along a path, including tapered and bent tips."""
    points = list(map(Vector, points))
    first = (points[1]-points[0]).normalized()
    guide = Vector((1, 0, 0)) if abs(first.x)<.85 else Vector((0, 1, 0))
    rows = []
    for i, (p, r) in enumerate(zip(points, radii)):
        tangent = (points[min(i+1, len(points)-1)]-points[max(0, i-1)]).normalized()
        u = (guide - tangent*guide.dot(tangent)).normalized()
        v = tangent.cross(u)
        rx, ry = (r,r) if isinstance(r, (float,int)) else r
        rows.append([p + rx*math.cos(a)*u + ry*math.sin(a)*v
                     for a in [phase+2*math.pi*j/sides for j in range(sides)]])
        guide = u
    part.loft(rows, color)


def bar(part, a, b, radius, color, sides=8, end=None):
    tube(part, [a,b], [radius, radius if end is None else end], color, sides)


def barrel(part, x, z, sections, colors, sides=10):
    """Turned external silhouette, muzzle lip, inset mouth and capped dark recess."""
    rows = [[(x+r*math.cos(a), y, z-r*math.sin(a))
             for a in [math.tau*j/sides+math.pi/sides for j in range(sides)]]
            for y,r in sections]
    part.loft(rows, lambda k,j: colors[min(max(k,0),len(colors)-1)])


def relief(part, outline, width, color, x=0, bevel=.10):
    """Chamfered silhouette in the longitudinal YZ plane."""
    if sum(a*d-b*c for (a,b),(c,d) in zip(outline,outline[1:]+outline[:1])) < 0:
        outline = outline[::-1]
    cy = sum(y for y,z in outline)/len(outline)
    cz = sum(z for y,z in outline)/len(outline)
    rows = [[(x+offset*width/2, cy+(y-cy)*scale, cz+(z-cz)*scale)
             for y,z in outline] for offset,scale in [(-1,1-bevel),(-.69,1),(.69,1),(1,1-bevel)]]
    part.loft(rows, color)


def gem(part, center, radius, color, sides=8):
    x,y,z=center
    rx,ry,rz=radius
    rows=[]
    for h,r,turn in [(-.94,.32,0),(-.42,.9,.24),(.23,1,0),(.79,.68,.24),(1,.27,0)]:
        rows.append([(x+rx*r*math.cos(a+turn),y+ry*r*math.sin(a+turn),z+h*rz)
                     for a in [j*math.tau/sides for j in range(sides)]])
    part.loft(rows,color)


def skull(draw, bone=IVORY, eye=INK, crossed=True):
    """Graphic in a local square. Draw receives 2D contour, pigment and relief depth."""
    if crossed:
        for s in [-1,1]:
            contour=[(-.92,-.63),(-.99,-.53),(-.91,-.45),(-.82,-.47),(.75,-.94),
                     (.89,-.91),(.96,-1),(.88,-1.09),(.77,-1.06),(.72,-1.12),
                     (.62,-1.06),(.63,-.98),(-.77,-.58),(-.83,-.66)]
            draw([(u*s,v) for u,v in contour],bone,0)
    draw([(-.30,-.59),(.30,-.59),(.34,-.38),(.56,-.29),(.69,.04),(.59,.39),
          (.34,.56),(-.26,.59),(-.56,.43),(-.68,.14),(-.60,-.23),(-.36,-.37)],bone,1)
    for s in [-1,1]:
        draw([(s*u,v) for u,v in [(.09,.08),(.40,.19),(.44,-.02),(.33,-.16),(.14,-.12)]],eye,2)
    draw([(-.09,-.28),(0,-.12),(.09,-.28)],eye,2)
    for u in [-.12,.09]:
        draw([(u,-.59),(u+.045,-.59),(u+.027,-.42)],eye,2)


def export(name, parts, axis='world'):
    objects=[p.build() for p in parts]
    bpy.context.view_layer.update()
    data=H.export_model(str(ROOT/'assets/models'/f'{name}.htfm'),objects=objects,axis=axis)
    print('[marcadores]', name, ', '.join(data['markers']) or 'nenhum')
    return objects, data
