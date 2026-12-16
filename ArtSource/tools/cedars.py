"""Rebuild decorative clearing in Blender 5.3 --background --factory-startup -P ArtSource/tools/cedars.py.
All geometry and maps are original. Uses forest_arena's 8 m floor, 8.45 m rope and torii layout.
"""
from pathlib import Path
from math import pi, cos, sin, atan2, hypot
import random
import struct
import sys
import bpy
from mathutils import Vector as V
import numpy as np

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / 'ArtSource/tools'))
import forest_arena as f

out = root / 'Assets/ArenaRL/Art/Forest'
r = random.Random(138)
rand = r.uniform
up = V((0, 0, 1))
gen = np.random.default_rng(71)


def save_map(name, pixels):
    h, w, n = pixels.shape
    with open(out / (name + '.tga'), 'wb') as file:
        file.write(struct.pack('<BBB9xHHBB', 0, 0, 2, w, h, n * 8, 8 if n == 4 else 0))
        file.write(np.clip(pixels[:, :, [2, 1, 0] + ([3] if n == 4 else [])], 0, 255).astype('uint8').tobytes())


def field(n, w, h=None):
    # Periodic value noise, optionally stretched along the grain.
    h = h or w
    grid = gen.normal(0, 1, (h, w)).astype(np.float32)

    def expand(x, count):
        t = np.arange(n, dtype=np.float32) * count / n
        i = t.astype(int)
        a = t - i
        a = a * a * (3 - 2 * a)
        return x[:, i] * (1 - a) + x[:, (i + 1) % count] * a
    return expand(expand(grid, w).T, h).T


def stroke(image, a, b, radius, tip, color):
    # Tapered branch, antialiased on the edges.
    h, w = image.shape[:2]
    x, y = a
    dx, dy = b[0] - x, b[1] - y
    margin = max(radius, tip) + 1
    x0, x1 = max(0, int(min(x, b[0]) - margin)), min(w, int(max(x, b[0]) + margin + 1))
    y0, y1 = max(0, int(min(y, b[1]) - margin)), min(h, int(max(y, b[1]) + margin + 1))
    if x0 >= x1 or y0 >= y1:
        return
    v, u = np.ogrid[y0:y1, x0:x1]
    t = np.clip(((u - x) * dx + (v - y) * dy) / max(.1, dx * dx + dy * dy), 0, 1)
    d = np.hypot(u - x - t * dx, v - y - t * dy)
    aa = np.clip(radius + (tip - radius) * t + .5 - d, 0, 1)[:, :, None]
    patch = image[y0:y1, x0:x1]
    patch += (color - patch) * aa


def foliage_map():
    # A curved central bough, opposite sprays and drooping tips. Dark green bleed under alpha.
    img = np.full((512, 512, 4), [47, 66, 47, 0], dtype=np.float32)
    p = (256, 0)
    for i in range(1, 35):
        t = i / 35
        q = (256 + 14 * sin(t * 5), 501 * t)
        stroke(img, p, q, 6 - 5 * t, 5 - 4 * t, [70, 55, 43, 255])
        p = q
        for s in (-1, 1):
            length = min(210, 305 * (1 - t)) * rand(.54, 1.15)
            end = (q[0] + length * s, q[1] + length * rand(.25, .68))
            stroke(img, q, end, 2.9, .6, [55, 64, 42, 255])
            for j in range(1, 15):
                u = j / 15
                a = (q[0] + (end[0] - q[0]) * u, q[1] + (end[1] - q[1]) * u)
                m = rand(12, 65) * (1 - .52 * u) * min(1, (1 - t) * 3)
                b = (a[0] + s * m * .69, a[1] + (1 if j % 2 else -.77) * m)
                tint = rand(.73, 1.33) * (.69 + .54 * u)
                stroke(img, a, b, 3.7, .8, [59 * tint, 87 * tint, 61 * tint, 255])
                for k in range(7):
                    f1 = (k + .5) / 8
                    c = (a[0] + (b[0] - a[0]) * f1, a[1] + (b[1] - a[1]) * f1)
                    d = (c[0] + s * rand(4, 16), c[1] + rand(-7, 13))
                    stroke(img, c, d, 1.85, .4, [83*tint, 111*tint, 70*tint, 255])
    save_map("Bough", img)


def bark_map():
    n = 1024
    ridge = field(n, 66, 7)
    shade = 111 + 17 * field(n, 15, 4) + 12 * field(n, 206, 20) + 10 * field(n, 512, 55)
    shade += 9 * field(n, n) - 48 * np.exp(-6 * (ridge + .5) ** 2)
    rgb = shade[:,:,None] * np.array([.99, .81, .695])
    moss = np.clip(field(n, 19, 12) + .33 * field(n, 167) - 1.28, 0, 1)
    rgb += moss[:,:,None] * np.array([-8, 12, -15])
    save_map("BarkGrain", rgb)


def loam_map():
    n = 2048
    y, x = np.ogrid[-1:1:n*1j, -1:1:n*1j]
    radius = np.hypot(x, y) * 10
    base = 151 + sum(field(n, k) * amp for k, amp in
                     [(6, 6), (19, 6), (46, 5), (132, 5), (388, 6), (1011, 8), (n, 10)])
    base += 6 * np.sin(35 * radius + field(n, 26) * 3) * np.exp(-.5 * (radius - 6.85)**2)
    rgb = base[:,:,None] * np.array([1.04, .965, .895])
    margin = np.clip((radius - 6.7 + .28 * field(n, 23) + .13 * field(n, 164)) * .52, 0, 1)
    rgb *= (1 - margin[:,:,None] * np.array([.51, .43, .53]))
    for i in range(22000):
        px, py = gen.integers(4, n - 4, 2)
        shade = rand(.52, 1.28)
        size = r.choice([1, 1, 1, 2, 3])
        rgb[py-size:py+1,px:px+size] *= shade
        rgb[py,px:px+size] *= .68
        rgb[py+1,px:px+size] *= 1.13
    for i in range(7800):
        a = rand(0, 2 * pi)
        d = (r.random() ** .32) * 978
        px, py = int(1024 + cos(a) * d), int(1024 + sin(a) * d)
        a = rand(0, 2 * pi)
        size = rand(3, 13)
        shade = rand(.72, 1.25)
        col = r.choice([[108, 81, 56], [181, 128, 66], [82, 74, 63], [128, 105, 69]])
        for j in range(int(size)):
            u, v = int(px + j * cos(a)), int(py + j * sin(a))
            s = int(sin(pi*j/size)*size*.21)
            rgb[v-1-s,u] *= .84
            rgb[v-s:v+s+1,u] = np.array(col)*shade
    save_map("Loam", rgb)

# Mesh builders. UVs on bark follow trunk growth; boughs are folded around each branch axis.
class Patch:
    def __init__(self, name):
        self.name = name
        self.vertices, self.faces, self.uv = [], [], []

    def strip(self, rows, scale=1):
        offset = len(self.vertices)
        n = len(rows[0])
        for i, row in enumerate(rows):
            self.vertices.extend(row)
            if i == 0:
                continue
            for j in range(n - 1):
                a = offset + (i-1)*n + j
                self.faces.append((a, a+1, a+1+n, a+n))
                self.uv.extend([(x / (n-1), y * scale / (len(rows)-1))
                                for x, y in ((j,i-1), (j+1,i-1), (j+1,i), (j,i))])

    def finish(self, smooth=False):
        mesh = bpy.data.meshes.new('Grove_' + self.name)
        mesh.from_pydata(self.vertices, [], self.faces)
        uv = mesh.uv_layers.new(name='UVMap')
        uv.data.foreach_set('uv', np.array(self.uv, dtype=np.float32).ravel())
        for p in mesh.polygons: p.use_smooth = smooth
        obj = bpy.data.objects.new(mesh.name, mesh)
        bpy.data.collections['ForestArena'].objects.link(obj)
        mesh.materials.append(f.material(self.name))
        return obj

trunks = Patch('Bark')
needles = Patch('Cedar')
shrubs = Patch('CedarLight')
lit = Patch('Ember')
f.COLORS['Ember'] = (1, .63, .21)


def branch(mesh, origin, along, wide, droop, bent=True):
    rows = []
    for t in ([0, .58, 1] if bent else [0, 1]):
        mid = origin + along * t - up * droop * t * t
        if bent: rows.append([mid - wide - up*droop*.4, mid, mid + wide - up*droop*.4])
        else: rows.append([mid - wide, mid + wide])
    mesh.strip(rows)


def cedar(x, y, h):
    for i in range(4): f.rnd.uniform(.9, 1.1)
    base = V((x,y,f.height(x,y)-.28))
    distance = hypot(x,y)
    near = distance < 26
    h = max(10, h * rand(1.08, 1.51))
    radius = h * rand(.014,.031)
    lean = V((rand(-.035,.035),rand(-.035,.035),0))*h
    def core(t):
        return base + (up*h+lean)*t + V((sin(7*t),sin(4*t),0))*radius*.32
    n = 13 if near else 7
    factors = [rand(.9,1.13) for i in range(n)]
    rows = []
    for t,s in [(.0,1.84),(.045,1.17),(.135,.96),(.33,.84),(.62,.59),(.83,.34),(1,.05)]:
        rows.append([core(t)+V((cos(j*2*pi/n),sin(j*2*pi/n),0))*radius*s*factors[j%n] for j in range(n+1)])
    trunks.strip(rows, 3.0)
    if near:
        for i in range(6):
            d=V((sin(i*1.047),cos(i*1.047),0))
            start=base+d*radius*rand(2.1,3.76)
            joint=core(rand(.033,.051))+d*radius*1.15
            f.cyl('Bark',start,joint,radius*.15,radius*.41,7)
            f.cyl('Bark',joint,core(rand(.081,.135))+d*radius*.58,radius*.43,radius*.23,7)
            f.rock("Moss",(.5*(joint+start)).xy.to_3d()+up*(base.z+.28),radius*.57,8)
    count = 37 if near else 19
    start = rand(.17,.43)
    for i in range(count):
        a = i * 2.4 + rand(-.22,.22)
        d = V((sin(a),cos(a),0))
        t = start + i / count * (1 - start)
        p = core(t)
        length = h * (.19 - .13*t) * rand(.84,1.68)
        if near and i < 14:
            f.cyl('Bark', p, p + d*length*.73, .049*length, .007*length, 5)
        branch(needles, p, d*length+up*length*rand(.12,.45), d.cross(up)*length*rand(.38,.62),
               length*rand(.28,.66),near)
        if near:
            branch(needles, p, d*length-up*.11*length, (up*.62+d.cross(up)*.28)*length*.61,
                   length*rand(.08,.35),False)


def understory():
    # Cutouts as sprays rather than flat polygons for the lower branches, ferns and forest floor.
    for i in range(365):
        angle=rand(0,2*pi)
        radius=8.94+r.random()**1.31*21
        if radius < 14 and abs(sin(angle)) < .17: continue
        p=V((cos(angle)*radius, sin(angle)*radius,0))
        p.z=f.height(p.x,p.y)-.05
        h=rand(.26,1.47) * (.36 if radius<11.7 else 1)
        if radius<13: h*=.65+.41*sin(angle*9)
        for j in range(r.randint(3,8)):
            a=j*2.4+angle
            d=V((sin(a),cos(a),0))
            branch(shrubs,p,d*h*rand(.46,1.1)+up*h*rand(.44,1.32),d.cross(up)*h*rand(.27,.54),h*rand(.32,.61),True)
    for i in range(1050):
        a=rand(0,2*pi)
        d=V((sin(a),cos(a),0))
        p=d*rand(8.18,12.7)
        h=rand(.05,.22)
        for j in range(4):
            q = p+V((rand(-.09,.09),rand(-.09,.09),.003))
            side=d.cross(up)*rand(.009,.021)
            top=q+up*h+d*rand(-.09,.09)
            f.add_geom('GrassDark' if i%2 else 'Moss',[q-side,q+side,top],[(0,1,2)])


def lantern(x,y):
    z=f.height(x,y)
    p=V((x,y,z))
    for a,b,s,t in [(0,.13,.41,.37),(.13,.22,.32,.25),(.22,.83,.172,.133),(.83,.94,.22,.34),(.94,1,.36,.34)]:
        f.cyl("Stone",p+up*a,p+up*b,s,t,8)
    for k in range(4):
        a=k*pi/2
        d=V((sin(a),cos(a),0))
        tangent=d.cross(up)
        q=p+d*.198
        lit.strip([[q-tangent*.2+up*h,q+tangent*.2+up*h] for h in (1,1.42)])
        for side in [-.2,0,.2]:
            f.box('StoneDark',q+tangent*side+up*1.21,(.052,.052,.44))
    for a,b,s,t in [(1.42,1.5,.5,.51),(1.5,1.68,.51,.21),(1.68,1.78,.21,.08),(1.78,1.89,.11,.04)]:
        f.cyl("StoneDark",p+up*a,p+up*b,s,t,8)


def scatter():
    for i in range(14):
        a = (i+.5)*2*pi/14 + rand(-.095,.095)
        if abs(sin(a)) < .25: continue
        d=rand(11.4,14.3)
        cedar(cos(a)*d,sin(a)*d,rand(12,19))
    for i in range(126):
        a=rand(0,2*pi)
        d=rand(15,55)
        if d<22 and abs(sin(a))<.22: continue
        cedar(cos(a)*d,sin(a)*d,rand(10,21))
    understory()
    for i in range(95):
        a=rand(0,2*pi)
        d=rand(9.35,27)
        x,y=cos(a)*d,sin(a)*d
        f.rock('StoneDark' if i%3 else 'Stone',(x,y,f.height(x,y)-.13),rand(.20,.78),11)
    for i in range(8):
        a=(i+.5)*pi/4
        lantern(cos(a)*10.2,sin(a)*10.2)


# The original shrine entrance layout is unchanged. Use turned collars, a swept roof,
# a hanging tablet and fabric with slight folds instead of featureless cubes.
def gate(angle, radius, cloth, name):
    from mathutils import Matrix
    saved=f.BM
    f.BM={}
    for s in (-1,1):
        x=1.7*s
        f.cyl("Vermilion",(x,0,-.04),(x*.932,0,4.15),.232,.184,14)
        for z,h,rad,mat in [(0,.25,.324,"StoneDark"),(.23,.32,.269,"Black"),(.55,.065,.252,"Wood"),
                            (3.55,.043,.206,"Black"),(3.69,.105,.252,"Black")]:
            a=x*(1-.068*z/4.15)
            f.cyl(mat,(a,0,z),(a,0,z+h),rad,rad*.96,12)
        pole=x+1.04*s
        f.cyl("Wood",(pole,.4,0),(pole,.4,4.82),.063,.049,9)
        f.cyl("Wood",(pole-.08*s,.4,4.43),(pole+.82*s,.4,4.43),.036,.036,7)
        # Shallow zigzag at the hem lets the fabric read in silhouette.
        for j in range(9):
            def pos(i,t):
                return V((pole+s*(.067+i*.075+.037*sin(t*6)),.4+.046*sin(1.74*i+t*2),4.4-t*(2.52+.025*sin(i))))
            line=[pos(j,t/5) for t in range(6)]+[pos(j+1,t/5) for t in range(6)]
            f.add_geom(cloth,line,[(i,i+6,i+7,i+1) for i in range(5)])
        for z in (2.1,2.17,4.18):
            f.box("Rope",(pole+s*.396,.34,z),(.64,.018,.021))
        # Woven diamond and split pine crest.
        center=V((pole+s*.402,.324,3.66))
        for j in range(4):
            a=pi*j*.5
            f.cyl("Rope",center+V((.222*cos(a),0,.265*sin(a))),
                  center+V((-.222*sin(a),0,.265*cos(a))),.016,.016,4)
        f.cyl("Rope",center-V((0,.02,0)),center+V((0,.02,0)),.084,.084,10)
    f.box("Vermilion",(0,0,3.15),(4.49,.29,.227))
    f.box("Black",(0,0,3.302),(4.53,.315,.083))
    f.box("Wood",(0,-.16,3.612),(.51,.12,.945))
    f.box("Black",(0,-.238,3.60),(.398,.055,.83))
    f.cyl("Rope",(0,-.29,3.60),(0,-.266,3.60),.113,.113,9)
    for z,h,w,b,mat in [(3.93,.232,2.62,.24,"Vermilion"),(4.16,.102,2.8,.32,"Wood"),(4.25,.169,2.94,.381,"Black")]:
        rows=[]
        for j in range(17):
            u=j/8-1
            center=V((w*u,0,z+.303*u**4))
            rows.extend([center+V((0,d,v)) for d,v in [(-b,0),(b,0),(b,h),(-b,h)]])
        faces=[(4*j+k,4*j+(k+1)%4,4*j+4+(k+1)%4,4*j+4+k) for j in range(16) for k in range(4)]
        f.add_geom(mat,rows,faces+[(0,1,2,3),(64,65,66,67)])
    objs=f.flush(name)
    transform=Matrix.Rotation(angle,4,'Z') @ Matrix.Translation((radius,0,0)) @ Matrix.Rotation(pi/2,4,'Z')
    for obj in objs: obj.matrix_world=transform
    f.BM=saved
    return objs

f.torii=gate

f.scatter=scatter
f.build()
for o in bpy.data.collections['ForestArena'].objects:
    m=o.data
    uv=m.uv_layers.new(name='UVMap')
    ground=o.name.endswith(('Earth','EarthDark'))
    for loop in m.loops:
        p=m.vertices[loop.vertex_index].co
        uv.data[loop.index].uv=(.5+p.x/20,.5+p.y/20) if ground else ((p.x+p.y)/2,(p.z+p.y*.34)/3.5)
for mesh in [trunks,needles,shrubs,lit]: mesh.finish(mesh==trunks)
bpy.ops.wm.save_as_mainfile(filepath=str(root/'ArtSource/Cedars.blend'))
f.export(str(out/'Cedars.fbx'))
loam_map()
foliage_map()
bark_map()

