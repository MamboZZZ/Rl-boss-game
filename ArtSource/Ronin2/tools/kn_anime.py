# Anime-style face for the ORIGINAL character (generic anime drawing conventions only):
# smooth head, V jaw, eyes/brows/mouth as flat decals projected onto the skin.
# Decal shapes are written in pristine head coordinates (x = his left, z = height) and scaled by HEAD_S.
import bpy, bmesh, math
from mathutils import Vector, Matrix
D = r'D:\Unity\Rl boss game\ArtSource\Ronin2\tools'
exec(open(D + r'\kn_round.py').read())   # rebuild, build_hair, neck_collar, build_eri, shots, ...

# ---- head shape: no sculpted nose/lips/cheekbones, only a small nose tip
OPS = [
    ((0, -0.088, 1.734), (0.008, 0.02, 0.008), (0, 0.006, 0), False),   # flatten the old nose tip
    ((0, -0.070, 1.668), (0.012, 0.02, 0.008), (0, -0.005, 0), False),
    ((0.03, -0.09, 1.775), (0.02, 0.02, 0.01), (0, 0.002, 0), True),   # eye line back
]
SMOOTH_IT = 10
POST_SMOOTH = 6
HEAD_S = 1.43
NECK = 1.75
CHIN_MULT = True
HL_Y = 0.01
HL_RUN = 0.05
FACE_SHORT = 0.86
NECK_ROUND = 0.0
ERI_EXT = 0.01
HAIR_X = (-0.045, 0.0, 0.045)
HAIR_R = 0.03
HL_FRONT = 1.838
HL_SIDE = 1.755
HAIR_BUMP = 0.0035
TEMPLE = False
JAW_S = [(1.66, 1.0), (1.666, 1.2), (1.678, 1.65), (1.695, 1.6), (1.715, 1.24), (1.745, 1.0), (1.78, 1.0)]
CHIN_S = [(1.652, 1.0), (1.66, 0.70), (1.675, 0.72), (1.695, 0.86), (1.715, 1.0)]

COLS = {'white': 'efece6', 'iris': '8a5222', 'iris_dk': '4a2a12', 'pupil': '1a0f0a', 'hl': 'ffffff',
        'lash': '1a1210', 'brow': '2b211e', 'mouth': '4a2a24', 'nose': 'c49e88', 'nose_lt': 'd4b39e', 'lip': 'd9a690'}
LAYER = {'white': 0.0006, 'iris_dk': 0.0009, 'iris': 0.0010, 'pupil': 0.0013, 'hl': 0.0017,
         'lash': 0.0015, 'brow': 0.0008, 'mouth': 0.0007, 'nose': 0.0005, 'nose_lt': 0.0004, 'lip': 0.0004}


def P(x, z):
    """pristine (x, z) -> scaled head coordinates"""
    if 1.655 < z < FACE_TOP:
        z = FACE_TOP - (FACE_TOP - z) * FACE_SHORT
    return Vector((x * HEAD_S * HEAD_SX, 0, 1.66 + (z - 1.66) * HEAD_S))


def mat(key):
    name = 'KNF_' + key
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get('Principled BSDF')
    h = COLS[key]
    c = tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))
    c = tuple(x ** 2.2 for x in c) + (1,)   # sRGB hex -> linear
    b.inputs['Base Color'].default_value = c
    b.inputs['Roughness'].default_value = 0.2 if key == 'hl' else (0.9 if key in ('nose', 'nose_lt', 'lip') else 0.45)
    m.diffuse_color = c
    return m


def project(p2):
    """front ray onto the skin; returns (point, normal)"""
    hit, loc, nor, idx = BASE.ray_cast(Vector((p2.x, -0.5, p2.z)), Vector((0, 1, 0)))
    if not hit:
        return None, None
    return loc, nor


class Decal:
    def __init__(self):
        self.bm = bmesh.new(); self.keys = []

    def _v(self, p2, key):
        loc, nor = project(p2)
        if loc is None:
            loc, nor = Vector((p2.x, -0.12, p2.z)), Vector((0, -1, 0))
        return self.bm.verts.new(loc + nor * LAYER[key])

    def _face(self, vs, key):
        f = self.bm.faces.new(vs)
        if key not in self.keys:
            self.keys.append(key)
        f.material_index = self.keys.index(key)

    def fill(self, outline, key, rings=3):
        """star-convex outline (pristine 2D points) filled from its centroid"""
        pts = [P(x, z) for x, z in outline]
        c = sum(pts, Vector()) / len(pts)
        rs = [[self._v(c.lerp(p, (r + 1) / rings), key) for p in pts] for r in range(rings)]
        cv = self._v(c, key); n = len(pts)
        for i in range(n):
            self._face((cv, rs[0][i], rs[0][(i + 1) % n]), key)
        for a, b in zip(rs, rs[1:]):
            for i in range(n):
                j = (i + 1) % n
                self._face((a[i], b[i], b[j], a[j]), key)

    def band(self, line, th, key, up=0.0):
        """strip along a polyline; th(t) = thickness below the line, up = thickness above"""
        L = len(line); top = []; bot = []
        for i, (x, z) in enumerate(line):
            t = i / (L - 1)
            top.append(self._v(P(x, z + up), key)); bot.append(self._v(P(x, z - th(t)), key))
        for i in range(L - 1):
            self._face((top[i], top[i + 1], bot[i + 1], bot[i]), key)

    def finish(self, name):
        ob = bpy.data.objects.get(name)
        if ob:
            bpy.data.objects.remove(ob, do_unlink=True)
        me = bpy.data.meshes.new(name)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces[:])
        self.bm.to_mesh(me); self.bm.free()
        ob = bpy.data.objects.new(name, me)
        col().objects.link(ob)
        ob.parent = RIG; ob.matrix_parent_inverse = Matrix.Identity(4)
        for k in self.keys:
            me.materials.append(mat(k))
        for p in me.polygons:
            p.use_smooth = True
        setw(ob, lambda co: {'Head': 1.0})
        return ob


def ellipse2(cx, cz, rx, rz, n=16):
    return [(cx + rx * math.cos(2 * math.pi * i / n), cz + rz * math.sin(2 * math.pi * i / n)) for i in range(n)]


def curve(pts, n):
    """Catmull-Rom through pts, n samples"""
    out = []
    P_ = [pts[0]] + pts + [pts[-1]]
    segs = len(pts) - 1
    for k in range(n):
        u = k / (n - 1) * segs; i = min(int(u), segs - 1); t = u - i
        p0, p1, p2, p3 = P_[i], P_[i + 1], P_[i + 2], P_[i + 3]
        out.append(tuple(0.5 * ((2 * p1[j]) + (-p0[j] + p2[j]) * t + (2 * p0[j] - 5 * p1[j] + 4 * p2[j] - p3[j]) * t * t
                                + (-p0[j] + 3 * p1[j] - 3 * p2[j] + p3[j]) * t ** 3) for j in (0, 1)))
    return out


# ---- face design (pristine coordinates, his left side; mirrored for the right)
EYE = dict(inner=(0.0125, 1.7735), peak=(0.029, 1.7845), outer=(0.0505, 1.7818),
           low_out=(0.048, 1.7718), low_mid=(0.0295, 1.7648), low_in=(0.014, 1.7698))
IRIS = dict(c=(0.0295, 1.7738), rx=0.0068, rz=0.0088)
LASH_TH = 0.0036
BROW = dict(a=(0.009, 1.7868), b=(0.03, 1.7935), c=(0.051, 1.7965), th0=0.006, th1=0.0024)
MOUTH = dict(z=1.6985, half=0.012, th=0.0018, droop=0.0009)


def build_face():
    for n in ('KN_13_Face',):
        o = bpy.data.objects.get(n)
        if o:
            bpy.data.objects.remove(o, do_unlink=True)
    RIG.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    d = Decal()
    for s in (1, -1):
        m = lambda p: (s * p[0], p[1])
        E = {k: m(v) for k, v in EYE.items()}
        upper = curve([E['inner'], E['peak'], E['outer']], 12)
        lower = curve([E['outer'], E['low_out'], E['low_mid'], E['low_in'], E['inner']], 12)
        white = upper[:-1] + lower[:-1]
        if s < 0:
            white = white[::-1]
        d.fill(white, 'white')
        ic = m(IRIS['c'])
        d.fill(ellipse2(ic[0], ic[1], IRIS['rx'], IRIS['rz']), 'iris_dk')
        d.fill(ellipse2(ic[0], ic[1] - 0.0012, IRIS['rx'] * 0.82, IRIS['rz'] * 0.72), 'iris')
        d.fill(ellipse2(ic[0], ic[1] + 0.0005, IRIS['rx'] * 0.45, IRIS['rz'] * 0.55), 'pupil')
        d.fill(ellipse2(ic[0] + s * 0.003, ic[1] + 0.0042, 0.0018, 0.0018, 10), 'hl')
        # heavy upper lash line with a short wing past the outer corner
        wing = upper + [(s * 0.0555, 1.7838)]
        d.band(wing, lambda t: LASH_TH * (0.45 + 0.55 * math.sin(math.pi * min(1, t * 1.1))), 'lash', up=0.0007)
        # thin lower lash on the outer half
        lo = curve([E['outer'], E['low_out'], E['low_mid']], 8)
        d.band(lo, lambda t: 0.0008 * (1 - t) + 0.0002, 'lash')
        # brow: thick at the nose, tapering out, inner end lower (stern)
        B = curve([m(BROW['a']), m(BROW['b']), m(BROW['c'])], 10)
        d.band(B, lambda t: BROW['th0'] + (BROW['th1'] - BROW['th0']) * t, 'brow', up=0.0)
    # mouth: short line, ends drooping slightly
    mz = MOUTH['z']; h = MOUTH['half']
    ml = [(-h, mz - MOUTH['droop']), (-h * 0.5, mz), (0, mz + 0.0002), (h * 0.5, mz), (h, mz - MOUTH['droop'])]
    d.band(curve(ml, 9), lambda t: MOUTH['th'] * (0.5 + 0.5 * math.sin(math.pi * t)), 'mouth')
    # lower-lip shadow
    d.band(curve([(-0.006, mz - 0.0042), (0, mz - 0.0046), (0.006, mz - 0.0042)], 7), lambda t: 0.0013 * math.sin(math.pi * t) + 0.0002, 'lip')
    # nose: a soft triangle shadow under the tip
    d.fill(ellipse2(0.0005, 1.7355, 0.0042, 0.0028, 12), 'nose_lt', rings=2)
    d.fill(ellipse2(0.0008, 1.7362, 0.0028, 0.0016, 12), 'nose', rings=2)
    ob = d.finish('KN_13_Face')
    RIG.data.pose_position = 'POSE'
    return ob


NOSE = dict(top=(0, 1.756), bl=(-0.0042, 1.7385), br=(0.0042, 1.7385), tip=(0, 1.7395), out=0.0085)


def build_nose():
    """small flat-shaded wedge: one lit plane, one shadow plane, a tiny tip in profile"""
    RIG.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    bm = bmesh.new()
    def on(p2, sink=0.0015):
        loc, nor = project(P(*p2))
        return bm.verts.new(loc - nor * sink)
    top, bl, br = on(NOSE['top']), on(NOSE['bl']), on(NOSE['br'])
    loc, nor = project(P(*NOSE['tip']))
    tip = bm.verts.new(loc + Vector((0, -1, -0.25)).normalized() * NOSE['out'] * HEAD_S)
    for f in ((top, bl, tip), (top, tip, br), (bl, br, tip)):
        bm.faces.new(f)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    o = bpy.data.objects.get('KN_13_Nose')
    if o:
        bpy.data.objects.remove(o, do_unlink=True)
    me = bpy.data.meshes.new('KN_13_Nose'); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new('KN_13_Nose', me); col().objects.link(ob)
    ob.parent = RIG; ob.matrix_parent_inverse = Matrix.Identity(4)
    me.materials.append(bpy.data.materials['Skin'])
    for p in me.polygons:
        p.use_smooth = False
    setw(ob, lambda co: {'Head': 1.0})
    RIG.data.pose_position = 'POSE'


TEMPLE_PTS = [(0.079, -0.05, 1.80), (0.085, -0.022, 1.792), (0.083, -0.044, 1.772)]


def build_temples():
    """two small pointed hair pieces at the temples, lying on the skin"""
    RIG.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    bm = bmesh.new()
    for s in (1, -1):
        ring = []
        for k in range(3):
            a = Vector(TEMPLE_PTS[k]); b = Vector(TEMPLE_PTS[(k + 1) % 3])
            for i in range(4):
                p = a.lerp(b, i / 4)
                ring.append(Vector((s * p.x * HEAD_S, p.y * HEAD_S, 1.66 + (p.z - 1.66) * HEAD_S)))
        c = sum(ring, Vector()) / len(ring)
        def on(p):
            ok, cp, cn, _ = BASE.closest_point_on_mesh(p)
            return bm.verts.new(cp + cn * 0.0015)
        cv = on(c); vs = [on(p) for p in ring]; n = len(vs)
        for i in range(n):
            f = (cv, vs[i], vs[(i + 1) % n]) if s > 0 else (cv, vs[(i + 1) % n], vs[i])
            bm.faces.new(f)
    ob = make('KN_01_Temples', bm, 'hair', smooth=True)
    solidify(ob, 0.003, inner=False, offset=1.0)
    setw(ob, lambda co: {'Head': 1.0})
    RIG.data.pose_position = 'POSE'


def strip_old_features():
    me = BASE.data
    M = {m.name: i for i, m in enumerate(me.materials)}
    bm = bmesh.new(); bm.from_mesh(me)
    kill = [f for f in bm.faces if f.material_index in (M['Eyes'], M['EyeWhite'], M['Iris'])
            and f.calc_center_median().z > 1.66]
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    # the old nose is a separate small skin piece floating in front of the face: remove it
    seen = set(); extra = []
    for f in bm.faces:
        if f in seen:
            continue
        st = [f]; seen.add(f); comp = []
        while st:
            g_ = st.pop(); comp.append(g_)
            for e in g_.edges:
                for h in e.link_faces:
                    if h not in seen:
                        seen.add(h); st.append(h)
        c = sum((x.calc_center_median() for x in comp), Vector()) / len(comp)
        if len(comp) < 400 and c.z > 1.70 and abs(c.x) < 0.02 and c.y < -0.08:
            extra += comp
    bmesh.ops.delete(bm, geom=extra, context='FACES')
    bm.to_mesh(me); bm.free(); me.update()


SCAR = dict(x=-0.036, z=1.7935, ang=-15, length=0.026)


def place_scar2():
    return None   # r1 (2026-12-14): the brief says no scar, so this is disabled
    RIG.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    c = P(SCAR['x'], SCAR['z'])
    hit, loc, nor, idx = BASE.ray_cast(Vector((c.x, -0.4, c.z)), Vector((0, 1, 0)))
    bm = bmesh.new()
    if hit:
        q = nor.to_track_quat('Z', 'Y').to_matrix()
        rot = q @ Matrix.Rotation(math.radians(SCAR['ang']), 3, 'Z')
        ax = rot @ Vector((0, 1, 0)); sd = rot @ Vector((1, 0, 0))
        rows = []
        for i in range(9):
            t = i / 8 - 0.5; w = 0.0021 * (1 - (2 * t) ** 2) + 0.0005
            row = []
            for k in (-1, 0, 1):
                p = loc + ax * (t * SCAR['length'] * HEAD_S) + sd * (k * w)
                ok, cp, cn, _ = BASE.closest_point_on_mesh(p)
                row.append(bm.verts.new(cp + cn * 0.0011))
            rows.append(row)
        for a, b in zip(rows, rows[1:]):
            for k in range(2):
                bm.faces.new((a[k], a[k + 1], b[k + 1], b[k]))
    ob = make('KN_03_Scar', bm, 'scar', smooth=False)
    setw(ob, lambda co: {'Head': 1.0})
    RIG.data.pose_position = 'POSE'


def run_anime(tag):
    rebuild(OPS, NECK)
    strip_old_features()
    build_face()
    build_nose()
    place_scar2()
    build_hair()
    # build_temples()   # A4: landed as dark triangles on the face sides; removed
    neck_collar(); build_eri()
    j = bpy.data.objects.get('KN_04_Juban')
    if j:
        j.hide_render = True; j.hide_viewport = True
    shots(tag)
    bpy.ops.wm.save_mainfile()
