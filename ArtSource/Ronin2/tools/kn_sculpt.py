import bpy, bmesh, math
from mathutils import Vector

BASE = bpy.data.objects['KN_00_Base']
SMOOTH_IT = 2
FACE_SHORT = 1.0
CHIN_MULT = False
NECK_ROUND = 0.0
HEAD_SX = 1.0   # extra head width scale (1 = unchanged)
FACE_TOP = 1.76


def pristine():
    m = bpy.data.meshes.get('KN_Base_Pristine')
    if not m:
        m = BASE.data.copy()
        m.name = 'KN_Base_Pristine'
        m.use_fake_user = True
    return m


def is_head(co):
    return co.z > 1.625 and abs(co.x) < 0.16


def g(p, c, r):
    # anisotropic gaussian, r = (rx, ry, rz)
    d = p - c
    return math.exp(-0.5 * ((d.x / r[0]) ** 2 + (d.y / r[1]) ** 2 + (d.z / r[2]) ** 2))


def rebuild(ops, neck=1.35, subdiv=True):
    """ops: list of (center, radius(rx,ry,rz), displacement, mirror)"""
    src = pristine()
    me = src.copy()
    bm = bmesh.new()
    bm.from_mesh(me)
    skin = [i for i, m in enumerate(me.materials) if m.name == 'Skin'][0]
    hv = list({v for f in bm.faces if f.material_index == skin for v in f.verts if is_head(v.co) or v.co.z > 1.55})
    bmesh.ops.remove_doubles(bm, verts=hv, dist=0.0008)
    # topology cleanup: duplicate faces (same verts) and inward-facing head skin faces
    seen = {}; dup = []
    for f in bm.faces:
        if f.material_index != skin:
            continue
        k = frozenset(v.index for v in f.verts) if False else frozenset(id(v) for v in f.verts)
        if k in seen:
            dup.append(f)
        else:
            seen[k] = f
    bmesh.ops.delete(bm, geom=dup, context='FACES_ONLY')
    HC = Vector((0, 0, 1.78))
    flip = [f for f in bm.faces if f.material_index == skin and f.calc_center_median().z > 1.66
            and abs(f.calc_center_median().x) < 0.15 and f.normal.dot(f.calc_center_median() - HC) < 0]
    bmesh.ops.reverse_faces(bm, faces=flip)
    if subdiv:
        faces = [f for f in bm.faces if f.material_index == skin and all(abs(v.co.x) < 0.16 for v in f.verts) and any(v.co.z > 1.60 for v in f.verts) and all(v.co.z > 1.50 for v in f.verts)]
        edges = list({e for f in faces for e in f.edges})
        bmesh.ops.subdivide_edges(bm, edges=edges, cuts=1, use_grid_fill=True, smooth=0.5)
    # relax creases on the face front (skin only; eyes, brows and mouth are separate islands)
    fv = list({v for f in bm.faces if f.material_index == skin for v in f.verts
               if is_head(v.co) and v.co.y < 0.03 and 1.665 < v.co.z < 1.86})
    for _ in range(SMOOTH_IT):
        bmesh.ops.smooth_vert(bm, verts=fv, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    for v in bm.verts:
        p = v.co.copy()
        if not is_head(p) and not (1.50 < p.z <= 1.625 and abs(p.x) < 0.08):
            continue
        dsum = Vector((0, 0, 0))
        for c, r, d, mirror in ops:
            c = Vector(c); d = Vector(d)
            dsum += d * g(p, c, r)
            if mirror and abs(c.x) > 1e-6:
                cm = Vector((-c.x, c.y, c.z)); dm = Vector((-d.x, d.y, d.z))
                dsum += dm * g(p, cm, r)
        v.co = p + dsum
        # thicker neck
        if 1.54 < p.z < 1.655 and abs(p.x) < 0.07:
            w = min(1, (p.z - 1.54) / 0.05) * min(1, (1.655 - p.z) / 0.015)
            w = max(0, w)
            s = 1 + (neck - 1) * w
            v.co.x *= s
            v.co.y = 0.0 + (v.co.y - 0.0) * s
    # round neck cross-section: pull each neck vertex to the mean radius of its height band
    if NECK_ROUND > 0:
        nv = [v for v in bm.verts if 1.55 < v.co.z < 1.65 and abs(v.co.x) < 0.11 and abs(v.co.y) < 0.11]
        for v in nv:
            band = [u for u in nv if abs(u.co.z - v.co.z) < 0.006]
            rm = sum(math.hypot(u.co.x, u.co.y) for u in band) / len(band)
            rv = math.hypot(v.co.x, v.co.y)
            if rv > 1e-5:
                k = 1 + (rm / rv - 1) * NECK_ROUND
                v.co.x *= k; v.co.y *= k
    # relax cheek creases after the ops (skin only)
    cv = [v for v in fv if v.is_valid and 0.025 < abs(v.co.x) < 0.095 and 1.68 < v.co.z < 1.77]
    for _ in range(POST_SMOOTH):
        bmesh.ops.smooth_vert(bm, verts=cv, factor=0.4, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    # lower face: remap width per height so the jaw has an angle and the chin is a block
    def interp(tab, z):
        if z <= tab[0][0] or z >= tab[-1][0]:
            return 1.0
        for (z0, s0), (z1, s1) in zip(tab, tab[1:]):
            if z0 <= z <= z1:
                return s0 + (s1 - s0) * (z - z0) / (z1 - z0)
    for v in bm.verts:
        p = v.co
        if not (1.64 < p.z < 1.76 and abs(p.x) < 0.12):
            continue
        wy = min(1, max(0, (p.y + 0.07) / 0.05)) * min(1, max(0, (0.05 - p.y) / 0.03))
        sj = 1 + (interp(JAW_S, p.z) - 1) * wy
        wc = min(1, max(0, (-p.y - 0.03) / 0.02))
        sc = 1 + (interp(CHIN_S, p.z) - 1) * wc
        p.x *= (sj * sc) if CHIN_MULT else max(sj, sc)
    # shorten the lower face (below the eyes)
    for v in bm.verts:
        if 1.655 < v.co.z < FACE_TOP and abs(v.co.x) < 0.12:
            v.co.z = FACE_TOP - (FACE_TOP - v.co.z) * FACE_SHORT
    # whole-head scale (neck stays)
    for v in bm.verts:
        z = v.co.z
        if z > 1.64 and abs(v.co.x) < 0.16:
            k = min(1, (z - 1.64) / 0.03)
            s = 1 + (HEAD_S - 1) * k
            sx = s * (1 + (HEAD_SX - 1) * k)
            v.co = Vector((v.co.x * sx, v.co.y * s, 1.66 + (z - 1.66) * s if z > 1.66 else z))
    bm.to_mesh(me)
    bm.free()
    old = BASE.data
    BASE.data = me
    me.name = 'KN_00_Base'
    if old.users == 0 and old.name != 'KN_Base_Pristine':
        bpy.data.meshes.remove(old)
    return me
