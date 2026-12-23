"""Build the field equipment over Ronin2_r11.blend in Blender 5.3 background.
Run with -- <new export directory>. Author in metres in the actor's rest frame.
All additions use the existing R8_Craft atlas and the fitted skeleton.
"""
import json
from math import sin, cos, pi, copysign
from pathlib import Path
import sys

import bpy
from mathutils import Vector as V, kdtree

source = Path(bpy.data.filepath)
assert source.name == 'Ronin2_r11.blend'
sys.path.insert(0, str(Path(__file__).resolve().parent))
import ronin_export as exporter
import r12_rig

out = Path(sys.argv[sys.argv.index('--') + 1])
out.mkdir(exist_ok=False, parents=True)
rig = exporter.rig
rig.data.pose_position = 'REST'
bpy.context.view_layer.update()
iron, hide, brass, saddle, bone, silk, cord, dark, antler = 0, 1, 2, 3, 4, 5, 7, 9, 10
X, Y, Z = V((1,0,0)), V((0,1,0)), V((0,0,1))


def surface_weights(name):
    obj = bpy.data.objects[name]
    tree = kdtree.KDTree(len(obj.data.vertices))
    for v in obj.data.vertices:
        tree.insert(obj.matrix_world @ v.co, v.index)
    tree.balance()

    def bind(point):
        v = obj.data.vertices[tree.find(point)[1]]
        return {obj.vertex_groups[g.group].name:g.weight for g in v.groups}
    return bind


class Workshop:
    def __init__(self):
        self.points, self.faces, self.uv = [], [], []
        self.bindings = []
        self.skin = {'pelvis':1.}

    def loft(self, rings, band, repeat=1, closed=False):
        # Each ring is a cross section. Split the seam in UVs only.
        n = len(rings[0])
        first = len(self.points)
        for row in rings:
            assert len(row) == n
            for p in row:
                self.points.append(p)
                self.bindings.append(self.skin(p) if callable(self.skin) else self.skin)
        count = len(rings) if closed else len(rings)-1
        for j in range(count):
            a = first + j*n
            b = first + ((j+1) % len(rings))*n
            for k in range(n):
                m = (k+1) % n
                self.faces.append((a+k, a+m, b+m, b+k))
                self.uv.append([(.02 + .96*repeat*u/n, (band+.065+.87*v/count)/12)
                                for u,v in ((k,j),(k+1,j),(k+1,j+1),(k,j+1))])

    def turn(self, center, U, W, section, band, count=14, exponent=1.):
        axis = U.cross(W).normalized()
        def curve(x):
            return copysign(abs(x)**exponent, x)
        self.loft([[center + axis*h + r*(U*curve(cos(a*2*pi/count)) + W*curve(sin(a*2*pi/count)))
                    for a in range(count)] for h,r in section], band)

    def bead(self, center, U, W, depth, band, count=10):
        self.turn(center,U,W,[(-depth,.055),(-.66*depth,.81),(0,1),(.69*depth,.81),(depth,.055)],band,count)

    def line(self, pts, radius, band, sides=6, loop=False):
        rings = []
        guide = None
        for i,p in enumerate(pts):
            tangent = pts[(i+1)%len(pts) if loop else min(i+1,len(pts)-1)] - pts[i-1 if i or loop else 0]
            tangent.normalize()
            if guide is None:
                guide = tangent.orthogonal()
            across = tangent.cross(guide).normalized()
            guide = across.cross(tangent)
            r = radius if isinstance(radius,float) else radius[i]
            rings.append([p + r*(guide*cos(2*pi*j/sides)+across*sin(2*pi*j/sides)) for j in range(sides)])
        self.loft(rings,band,closed=loop)

    def finish(self,name,parent=None,material='R8_Craft'):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.points,[],self.faces)
        mesh.materials.append(bpy.data.materials[material])
        layer = mesh.uv_layers.new(name='UVMap')
        for poly,coords in zip(mesh.polygons,self.uv):
            poly.use_smooth = True
            for j,t in zip(poly.loop_indices,coords):
                layer.data[j].uv = t
        mesh.update()
        assert not mesh.validate()
        obj = bpy.data.objects.new(name,mesh)
        bpy.data.collections['Kenshin'].objects.link(obj)
        if parent:
            obj.matrix_world = parent.matrix_world
            for ob in bpy.context.selected_objects:
                ob.select_set(False)
            parent.select_set(True)
            obj.select_set(True)
            bpy.context.view_layer.objects.active = parent
            bpy.ops.object.join()
        else:
            groups = {}
            for i,weights in enumerate(self.bindings):
                assert abs(sum(weights.values())-1) < .001
                for key,value in weights.items():
                    assert key in rig.data.bones
                    if key not in groups:
                        groups[key] = obj.vertex_groups.new(name=key)
                    groups[key].add([i],value,'REPLACE')
            obj.modifiers.new('Armature','ARMATURE').object = rig
        print(name, len(self.points), 'vertices', len(self.faces)*2, 'triangles')


def lamellar(side):
    # Overlapping horn scutes. Root and tip of each plate inherit one binding
    # from the iron shell so bending the elbow cannot stretch the ivory.
    craft = Workshop()
    attach = surface_weights('R8_20_Lamellae_' + ('l' if side<0 else 'r'))
    for idx in range(3):
        binding = []
        for j in range(5):
            a = (j-2)*.508 + .043*idx
            axis = Z*cos(a)+Y*sin(a)
            tangent = Y*cos(a)-Z*sin(a)
            x = .239+.061*idx
            base = V((x*side,-.053,1.472)) + axis*(.148-.009*idx)
            craft.skin = attach(base)
            span = .052+.003*(2-idx)
            size = (1.0 if side<0 else .92)*(1-.102*idx)*(1-.062*abs(j-2))
            rows, keel = [], []
            for along,width,height in ((-.039,.24,-.015),(-.026,.79,.002),(-.002,1,.021),
                                       (.015,.96,.027),(.044,.75,.033),(.063,.44,.036),(.084,.025,.035)):
                center = base + X*(along*side) + axis*height*size - Y*(.27*max(0,along))
                w = tangent*(span*width*size)
                h = axis*(.016*width+.002)
                rows.append([center + w*u + h*v for u,v in
                             [(-1,-.67),(-.94,.11),(0,1),(.94,.11),(1,-.67),(0,-1.32)]][::(-side)])
                keel.append(center+h)
            craft.loft(rows, antler if side<0 else iron)
            craft.line(keel[1:],[.003,.004,.0036,.0029,.0017,.0006],bone if side<0 else brass,5)
            craft.bead(keel[2]+axis*.001,X*.007,tangent*.007,.004,brass,8)
            binding.append(keel[2])
            craft.line([base-axis*.012,keel[2]], [.012,.008], hide, 7)
            if idx == 0 and side<0 and 0<j<4:
                start = keel[3]
                pts = [start + axis*(.092*u-.047*u*u) + X*(.023*u+.048*u*u) - Y*(.085*u*u)
                       for u in (0,.12,.22,.44,.66,.86,1)]
                craft.line(pts,[.022,.023,.019,.016,.011,.005,.0006],bone,10)
                craft.line(pts[:3],[.024,.025,.021],brass,10)
        craft.skin = attach
        for n in range(4):
            p,q = binding[n:n+2]
            dip = (p+q)*.5 + X*side*.018
            craft.line([p,dip,q],.0045,cord if side < 0 else brass,6)
            craft.line([p,dip-X*side*.029,q],.0038,hide,6)
    craft.finish('R12_Mantle_' + ('l' if side<0 else 'r'))


def filaments():
    # Break up the blunt perimeter of the tied hair. Narrow tapered locks cross
    # over the larger guides. Their tips blend into the two independent cord bones.
    from random import Random
    rng = Random(21212)
    gold = Workshop()
    locks = Workshop()
    ease = r12_rig.ease

    def spline(points, u):
        q = points[:]
        while len(q)>1:
            q = [a.lerp(b,u) for a,b in zip(q,q[1:])]
        return q[0]

    def weights(t, side, independent):
        a, b, c = ease(0,.27,t), ease(.2,.59,t), ease(.57,.92,t)
        strength = independent*ease(.45,.94,t)
        result = {k:v*(1-strength) for k,v in zip(
            ('Head','hair_tail_01','hair_tail_02','hair_tail_03'), (1-a,a-b,b-c,c))}
        result['tail_'+side] = strength
        return {k:v for k,v in result.items() if v>.000001}

    def track(nodes, thickness, axis, side, independent, phase):
        n = 16
        rows = []
        for i in range(n+1):
            u = i/n
            point = spline(nodes,u)
            direction = (spline(nodes,u+.001)-spline(nodes,u-.001)).normalized()
            normal = direction.cross(axis).normalized()
            span = normal.cross(direction)
            bank = u*.58*sin(phase+.4)
            width = thickness*(.54+.57*sin(u*pi))*(1-.97*u**4)
            along = span*cos(bank)+normal*sin(bank)
            depth = -span*sin(bank)+normal*cos(bank)
            v = weights(u,side,independent)
            rows.append([point + width*(along*cos(a*pi/3) + depth*.34*sin(a*pi/3)) for a in range(6)])
            for p in rows[-1]:
                assigned[id(p)] = v
        start = len(locks.faces)
        locks.loft(rows,0)
        low = rng.random()*.93
        for uv in locks.uv[start:]:
            for i,(u,v) in enumerate(uv):
                uv[i] = (low + .043*u, .05 + (v*12-.065))

    assigned = {}
    locks.skin = lambda p: assigned[id(p)]
    for j in range(32):
        a = j*2*pi/32
        side = 'l' if cos(a)<0 else 'r'
        axis = -X*sin(a)+Z*cos(a)
        d = X*cos(a)+Z*sin(a)
        turn = rng.uniform(-.022,.022)
        end = V((-.026+turn,-.315+rng.uniform(-.024,.014),1.5+rng.uniform(-.058,.035)))
        nodes = [V((0,-.149,1.673))+d*.021, V((.002,-.195,1.703))+d*.053,
            V((.018,-.227,1.65))+d*.061, V((-.02,-.271,1.583))+d*.059+axis*turn,
            V((-.027,-.306,1.538))+d*.039-axis*turn, end+d*.023+axis*turn]
        track(nodes,rng.uniform(.0018,.0046) if j%3 else rng.uniform(.00038,.001),
              axis,side,rng.uniform(.06,.18),a)
    # Dyed ties follow the same head anchor but lag independently of the tail.
    for side,hand in (('l',-1),('r',1)):
        knots = [V((hand*x,y,z)) for x,y,z in
            ((.029,-.166,1.677),(.063,-.209,1.671),(.056,-.26,1.62),(.05,-.287,1.57),(.025,-.32,1.526))]
        strand = [spline(knots,j/17) for j in range(18)]
        gold.skin = lambda p: weights(ease(-.16,-.32,p.y),side,.32)
        gold.line(strand,.00255,cord,6)
        tip = strand[-1]
        gold.bead(tip,X*.0055,Y*.0055,.01,brass)
        gold.line([tip+Z*.007,tip+Z*.013],.0053,brass,8)
        gold.line([tip-Z*.006,tip-Z*.019,tip-Z*.042-X*.006*hand],[.003,.006,.00046],hide,7)
    gold.finish('R12_Braid')
    locks.finish('R12_Flyaways',material='R10_Mane')


def badge(w,p,U,W,r):
    normal = U.cross(W)
    w.turn(p,U*r,W*r,[(-.016,.78),(-.006,1),(.003,1),(.006,.93),(.006,.03)],iron,24)
    for frac,thick in ((.95,.0033),(.41,.0018)):
        w.line([p+(U*cos(a*pi/16)+W*sin(a*pi/16))*r*frac+normal*.006
                for a in range(32)],thick,brass,6,True)
    for i in range(6):
        a = pi*i/3
        u,v = U*cos(a)+W*sin(a), W*cos(a)-U*sin(a)
        pivot = p+normal*.008
        petal = [pivot+r*(u*x+v*y) for x,y in ((.25,0),(.56,.17),(.85,0),(.51,-.12))]
        w.line(petal,.0029,brass,5,True)
    w.bead(p+normal*.009,U*r*.29,W*r*.29,.009,cord,12)

def equipment():
    w = Workshop()
    # Rear cartridge roll, buckled satchel and stopper flask.
    for theta, width in ((.89,.090),(-.32,.110)):
        U = X*cos(theta) + Y*sin(theta)
        N = U.cross(Z)
        p = N*.241+Z*1.012
        def at(x,y,h):
            return p+U*x+N*y+Z*h
        w.turn(p,U*width,N*(-.058),[(-.09,.12),(-.088,.8),(-.076,.96),(-.045,1),
               (.022,1),(.053,.91),(.062,.76),(.062,.06)], saddle,16,.42)
        w.turn(p,U*width,N*(-.063),[(-.017,.91),(-.016,1.04),(-.009,1.06),(.036,1.02),
               (.059,.92),(.072,.7),(.073,.03)],hide,16,.38)
        w.line([at(x*width,.063-.015*x**4,-.01+.011*x*x) for x in (-.96,-.8,-.5,0,.5,.8,.96)],.003,cord)
        for x in (-.58,.58):
            q = at(x*width,.061,0)
            w.turn(q,U*.014,N*(-.009),[(-.065,.5),(-.06,1),(.047,1),(.072,.79)],dark,8,.47)
            w.line([q + U*u+Z*z+N*.009 for u,z in ((-.016,-.031),(.016,-.031),(.016,.001),(-.016,.001))],.0036,brass,6,True)
            for z in (-.048,.01):
                w.bead(q+N*.009+Z*z,U*.0045,Z*.0045,.0035,brass,8)
        if theta<0:
            c = at(0,.005,.117)
            w.turn(c,Z*.055,N*(-.057),[(-.146,.1),(-.14,.88),(-.126,1),(.126,1),(.14,.88),(.146,.1)],silk,16)
            for i in (-1,1):
                q = c+U*.141*i
                w.line([q + (Z*cos(j*.42)+N*sin(j*.42))*(.006+.0015*j) for j in range(30)],.004,cord,5)
                for start, span, band in ((.082,.014,hide),(.069,.002,brass),(.095,.002,brass)):
                    mid = c+U*start*i
                    w.turn(mid,Z*.06,N*(-.061),[(-span,.95),(-span*.8,1),(span*.8,1),(span,.95)],band,14)
    p = V((.238,.006,1.005))
    w.turn(p,X*.057,Y*.044,[(-.102,.06),(-.094,.69),(-.062,.96),(-.033,1),(.018,.91),
           (.04,.55),(.047,.36),(.067,.36),(.067,.02)],iron,14)
    for h,r in ((-.075,.95),(-.012,1.06),(.054,.47),(.068,.51)):
        w.turn(p+Z*h,X*.057,Y*.044,[(-.007,r*.92),(-.005,r),(.005,r),(.007,r*.92)],brass,14)
    w.bead(p+Z*.077,X*.02,Y*.017,.019,saddle)
    w.line([p+V((.023,.012,.045)),p+V((.05,.003,.016)),p+V((.059,0,-.035)),
            p+V((.046,0,-.079)),p+V((.006,0,-.099))],.008,hide)
    w.skin = {'spine_02':.58,'spine_03':.42}
    badge(w,V((0,-.195,1.318)),X,Z,.077)
    for side in (-1,1):
        arch = [V((x*side,y,z))for x,y,z in ((.124,-.118,1.429),(.094,-.153,1.368),
                (.067,-.17,1.311),(.083,-.162,1.257),(.123,-.133,1.221),(.156,-.094,1.235))]
        p = arch[0]
        q = arch[-1]
        arch = [p+Y*.051]+arch+[q+Y*.047]
        for i in range(2):
            w.line([p-Z*.015*i-Y*.005*i for p in arch],.0045,cord if i==0 else brass)
        for pt in (p,q):
            w.bead(pt,X*.01,Z*.01,.013,brass,8)
    badge(w,V((-.115,.231,1.342)),-X,Z,.043)
    for i in range(3):
        q = V((-.152+.035*i,.235,1.313-abs(i-1)*.013))
        w.line([q+Z*.025,q,q-Y*.01-Z*.03,q+X*.009-Y*.029-Z*.065,q+X*.015-Y*.047-Z*.086],
               [.006,.014,.012,.006,.0005],bone,8)
        w.line([q,q-Z*.009],.015,brass,8)
    w.finish('R12_FieldKit')


def sword():
    w = Workshop()
    for offset, thick, radius, band in ((-.317,.008,.019,brass),(.094,.005,.048,iron),
            (.098,.002,.0485,brass),(.089,.002,.048,brass),(.113,.011,.023,brass),(.129,.004,.021,iron)):
        w.turn(Z*offset,X*radius,Y*radius*.79,[(-thick,.53),(-thick,.92),(-thick*.65,1),
               (thick*.65,1),(thick,.9),(thick,.56)],band,24)
    for i in range(8):
        a = i*pi/4
        p = X*cos(a)*.037+Y*sin(a)*.029+Z*.098
        w.bead(p,X*.0045,Y*.0045,.004,brass,8)
    w.finish('R12_Guard',bpy.data.objects['Katana'])
    w = Workshop()
    sheath = bpy.data.objects['Saya']
    # Follow the curvature of the original saya. Reuse its rings to avoid a floating ferrule.
    rings = {}
    for v in sheath.data.vertices:
        if v.index<14*24:
            rings.setdefault(round(v.co.z,4),[]).append(v.co)
    for d,pts in sorted(rings.items()):
        if len(pts)<14 or d<.31 or d>.95 or .45<d<.87:
            continue
        x = (min(v.x for v in pts)+max(v.x for v in pts))*.5
        U = X*(max(v.x for v in pts)-x+.0023)
        W = Y*(max(v.y for v in pts)+.0018)
        h = .017 if d<.5 or d>.9 else .004
        w.turn(V((x,0,d)),U,W,[(-h,.87),(-h,.97),(-h*.68,1),(h*.68,1),(h,.97),(h,.87)],
               hide if d<.5 else brass,14)
        if d<.5 or d>.9:
            w.turn(V((x,0,d)),U,W,[(-.004,1),(-.003,1.07),(.003,1.07),(.004,1)],brass,14)
    # Two crossed cords fit the changing oval of the saya. The finish of the
    # underlying lacquer remains visible through the lozenges between them.
    def loop_point(d, angle, height):
        row = min(21, max(2, int(2 + (d-.02442)/.041757)))
        def oval(k):
            vv = [v.co for v in sheath.data.vertices[k*14:(k+1)*14]]
            xl, xr = min(v.x for v in vv), max(v.x for v in vv)
            return V(((xl+xr)/2 + ((xr-xl)/2+height)*cos(angle),
                      (max(v.y for v in vv)+height)*sin(angle), vv[0].z))
        p, q = oval(row), oval(row+1)
        return p.lerp(q, (d-p.z)/(q.z-p.z))
    for d in (.48,.704,.819,.85):
        w.line([loop_point(d,i*pi/12,.0023) for i in range(24)],.003,brass,6,True)
    for direction in (-1,1):
        def braid(t):
            a=t*5*pi*direction
            return loop_point(.48+.224*t,a,.0023+.0015*direction*cos(2*a))
        w.line([braid(i/68) for i in range(69)],.0042,cord if direction>0 else saddle,7)
    for side in (-1,1):
        angle=side*pi/2
        w.line([loop_point(d,angle+u,.0015) for d,u in
                ((.709,0),(.762,-.61),(.814,0),(.762,.61))],.002,brass,5,True)
        p=loop_point(.762,angle,.0014)
        w.bead(p,X*.007,Z*.012,.003,brass,10)
    w.finish('R12_Ferrules',sheath)


weights = r12_rig.fit(rig)
filaments()
lamellar(-1)
lamellar(1)
equipment()
sword()
exporter.CLIPS += ('Brace','Absorb','Flinch','Stride','Footwork','Plant','Slip')
assert set(exporter.CLIPS) == set(bpy.data.actions.keys())
rig.data.pose_position = 'POSE'
rig.animation_data.action = bpy.data.actions['Katana_Hold']
bpy.context.scene.frame_set(1)
bpy.context.view_layer.update()
bpy.ops.wm.save_as_mainfile(filepath=str(out/'Ronin2_r12.blend'),relative_remap=False,compress=True)
# Make one export-only view of the gloves and bracers. Keep the editable parts
# in the actor and reuse their exact weights, UVs, rig and action tracks.
def first_person():
    rig.data.pose_position = 'REST'
    for obj in bpy.context.selected_objects:
        obj.select_set(False)
    objects = []
    for key in ('KN_00_Base', 'R10_22_WristBinding', 'R8_21_Bracers_l', 'R8_21_Bracers_r',
                'R8_02_Sleeves_l', 'R8_02_Sleeves_r'):
        part = bpy.data.objects[key]
        ob = part.copy()
        ob.data = part.data.copy()
        bpy.context.scene.collection.objects.link(ob)
        ob.hide_set(False)
        ob.select_set(True)
        objects.append(ob)
    base = objects[0]
    bpy.context.view_layer.objects.active = base
    bpy.context.view_layer.update()
    bpy.ops.object.join()
    base.name = base.data.name = 'WristView'
    assert base.data.materials[0].name=='R8_Craft'
    return base


wrists = first_person()
report = exporter.export(str(out/'Ronin_r12.fbx'), sample_step=.5, extra_meshes=(wrists,))
report['wrist_vertices'] = len(wrists.data.vertices)
report['weights'] = weights
(out/'outfit.json').write_text(json.dumps(report,indent=2))
print(report)

