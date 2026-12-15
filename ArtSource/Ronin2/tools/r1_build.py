# Round 1 (art loop, 2026-12-14): rebuilds parts of the ronin in Ronin2_r1.blend.
# Run inside Ronin2_r1.blend:
#   exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\r1_build.py").read())
#   build_hair(); build_ponytail(); build_headband(); ...   (each function replaces only its own objects)
# Coordinates in this file are rest-pose WORLD coordinates (metres): the rig is turned 180 deg about Z, so the ronin faces
# +Y, his right hand is on +X, the floor is z = 0. Parts are parented to SamuraiRig like the kn_lib.make() parts and
# deformed by an Armature modifier; colours come from the 14-colour palette (kn_lib.PAL, U picks the colour).
import bpy, bmesh, math
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

RIG = bpy.data.objects['SamuraiRig']
TOOLS = r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools"
exec(open(TOOLS + r"\kn_lib.py").read())      # PAL, KEYS, palette_mat, uv_of, col, ...


def to_local(p):
    return RIG.matrix_world.inverted() @ Vector(p)


def bone_seg(name):
    b = RIG.data.bones[name]
    return RIG.matrix_world @ b.head_local, RIG.matrix_world @ b.tail_local


def seg_t(p, a, b):
    d = b - a
    L2 = d.length_squared
    t = 0.0 if L2 == 0 else max(0.0, min(1.0, (p - a).dot(d) / L2))
    return t, (a + d * t - p).length


def new_part(name, key_default='hair'):
    """an empty bmesh and a finish() that turns it into a rigged palette part"""
    old = bpy.data.objects.get(name)
    if old:
        me_old = old.data
        bpy.data.objects.remove(old, do_unlink=True)
        if me_old and me_old.users == 0:
            bpy.data.meshes.remove(me_old)
    return bmesh.new()


def finish(name, bm, weights, keys=None, key_default='hair', smooth=True, solidify=None, mat_extra=None):
    """bm in WORLD rest coords. weights: list (per vertex index) of {bone: w}. keys: per-face palette key or None."""
    for v in bm.verts:
        v.co = to_local(v.co)
    bm.normal_update()
    me = bpy.data.meshes.new(name)
    face_keys = None
    if keys is not None:
        face_keys = [keys.get(f.index, key_default) if isinstance(keys, dict) else keys[f.index] for f in bm.faces]
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    col().objects.link(ob)
    ob.parent = RIG
    ob.matrix_parent_inverse = Matrix.Identity(4)
    mats = palette_mat()
    me.materials.append(mats[0]); me.materials.append(mats[1])
    if mat_extra:
        for m in mat_extra:
            me.materials.append(m)
    me.uv_layers.new(name='UVMap')
    uv = me.uv_layers['UVMap'].data
    for p in me.polygons:
        k = face_keys[p.index] if face_keys else key_default
        if isinstance(k, tuple):          # ('mat', slot index): a non-palette material
            p.material_index = k[1]
            continue
        u = uv_of(k)
        for li in p.loop_indices:
            uv[li].uv = u
        p.use_smooth = smooth
    for p in me.polygons:
        p.use_smooth = smooth
    groups = {}
    for i, wd in enumerate(weights):
        tot = sum(wd.values())
        for bn, w in wd.items():
            if w <= 0:
                continue
            g = groups.get(bn) or ob.vertex_groups.new(name=bn)
            groups[bn] = g
            g.add([i], w / tot, 'REPLACE')
    md = ob.modifiers.new('Armature', 'ARMATURE')
    md.object = RIG
    if solidify:
        s = ob.modifiers.new('Solidify', 'SOLIDIFY')
        s.thickness = solidify; s.offset = 1.0; s.material_offset = 1
    return ob


def frames_along(pts, up_hint):
    """per point: tangent, side (width direction), normal (thickness direction). up_hint(p, i) gives the normal hint"""
    out = []
    n = len(pts)
    for i, p in enumerate(pts):
        a = pts[max(0, i - 1)]; b = pts[min(n - 1, i + 1)]
        t = (b - a).normalized()
        u = up_hint(p, i)
        side = t.cross(u)
        if side.length < 1e-6:
            side = t.orthogonal()
        side.normalize()
        nrm = side.cross(t).normalized()
        out.append((t, side, nrm))
    return out


def lens_tube(bm, pts, widths, thick, up_hint, sides=6, tip=True, root_cap=True, bulge=0.0):
    """a tapered strand: cross-section is an ellipse (width x thickness) with `sides` vertices. Returns rings of BMVerts"""
    fr = frames_along(pts, up_hint)
    rings = []
    for i, (p, (t, s, nrm)) in enumerate(zip(pts, fr)):
        w = widths[i]; th = thick[i]
        if tip and i == len(pts) - 1:
            rings.append([bm.verts.new(p)])
            continue
        ring = []
        for k in range(sides):
            a = 2 * math.pi * k / sides
            ring.append(bm.verts.new(p + s * (math.cos(a) * w * 0.5) + nrm * (math.sin(a) * th * 0.5 + bulge * th)))
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        if len(r1) == 1:
            for k in range(sides):
                bm.faces.new((r0[k], r0[(k + 1) % sides], r1[0]))
        else:
            for k in range(sides):
                bm.faces.new((r0[k], r0[(k + 1) % sides], r1[(k + 1) % sides], r1[k]))
    if root_cap and len(rings[0]) > 2:
        bm.faces.new(list(reversed(rings[0])))
    return rings


def catmull(ctrl, n):
    """n points along a Catmull-Rom spline through ctrl (Vectors)"""
    P = [ctrl[0] + (ctrl[0] - ctrl[1])] + list(ctrl) + [ctrl[-1] + (ctrl[-1] - ctrl[-2])]
    segs = len(ctrl) - 1
    out = []
    for i in range(n):
        u = i / (n - 1) * segs
        k = min(int(u), segs - 1); t = u - k
        p0, p1, p2, p3 = P[k], P[k + 1], P[k + 2], P[k + 3]
        out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t +
                          (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t))
    return out


def bvh_of(obj_names, evaluated=False):
    """BVH of meshes in rest WORLD coords (mesh data, no modifiers)"""
    verts = []; polys = []
    for n in obj_names:
        o = bpy.data.objects[n]
        off = len(verts)
        verts += [o.matrix_world @ v.co for v in o.data.vertices]
        polys += [[off + i for i in p.vertices] for p in o.data.polygons]
    return BVHTree.FromPolygons(verts, polys)


def push_out(p, bvh, gap, centre):
    """if p is closer than gap to the surface (or inside it, judged from centre), move it to gap outside"""
    hit = bvh.find_nearest(p)
    if hit[0] is None:
        return p
    q, n, _, d = hit
    if n.dot(q - centre) < 0:
        n = -n
    inside = (p - q).dot(n) < 0
    if inside or d < gap:
        return q + n * gap
    return p


# ---------------------------------------------------------------- hair (r0 defects 5, 8, 11)
HEAD_C = Vector((0.0, 0.005, 1.83))      # centre of the hair cap (rest), from the cap's bounds


def remove_front_locks():
    """the 4 overlapping front locks of KN_01_Hair (islands of 37 verts at the forehead) made the noisy, broken-looking
    pattern (r0 defect 8); they are replaced by build_hair_locks()"""
    o = bpy.data.objects['KN_01_Hair']
    bm = bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
    seen = set(); kill = []
    for v in bm.verts:
        if v.index in seen:
            continue
        comp = []; st = [v]; seen.add(v.index)
        while st:
            x = st.pop(); comp.append(x)
            for e in x.link_edges:
                y = e.other_vert(x)
                if y.index not in seen:
                    seen.add(y.index); st.append(y)
        c = sum(((o.matrix_world @ x.co) for x in comp), Vector()) / len(comp)
        if len(comp) < 60 and c.y > 0.07:
            kill += comp
    bmesh.ops.delete(bm, geom=kill, context='VERTS')
    bm.to_mesh(o.data); bm.free(); o.data.update()
    return len(kill)


# strand = (control points, root width, thickness ratio)
LOCKS = {
    # bangs: parted on his right, the main lock sweeps across the forehead to his left and stops at the outer eye corner
    'bang_main': ([(0.045, 0.02, 1.99), (0.02, 0.105, 1.958), (-0.02, 0.135, 1.91), (-0.052, 0.138, 1.86), (-0.07, 0.128, 1.805)], 0.075, 0.38),
    'bang_mid': ([(0.06, 0.03, 1.985), (0.052, 0.115, 1.945), (0.04, 0.14, 1.895), (0.028, 0.142, 1.85)], 0.055, 0.38),
    'bang_small': ([(-0.01, 0.03, 1.99), (-0.045, 0.11, 1.95), (-0.075, 0.122, 1.90), (-0.092, 0.11, 1.85)], 0.05, 0.4),
    # face-framing side locks in front of the ears
    'side_r': ([(0.075, 0.03, 1.96), (0.104, 0.075, 1.90), (0.108, 0.075, 1.82), (0.1, 0.068, 1.74)], 0.045, 0.45),
    'side_l': ([(-0.075, 0.025, 1.96), (-0.106, 0.07, 1.895), (-0.11, 0.068, 1.81), (-0.102, 0.06, 1.735)], 0.045, 0.45),
    # crown and sides: locks swept back to the tie, so the cap reads as gathered hair, not a helmet
    'crown_c': ([(0.0, 0.10, 1.97), (0.0, 0.02, 2.0), (0.0, -0.07, 1.95), (0.0, -0.105, 1.86)], 0.07, 0.3),
    'crown_r': ([(0.06, 0.09, 1.95), (0.085, 0.0, 1.96), (0.07, -0.08, 1.9), (0.025, -0.108, 1.835)], 0.06, 0.3),
    'crown_l': ([(-0.06, 0.09, 1.95), (-0.085, 0.0, 1.96), (-0.07, -0.08, 1.9), (-0.025, -0.108, 1.835)], 0.06, 0.3),
    'temple_r': ([(0.1, 0.03, 1.88), (0.11, -0.04, 1.86), (0.075, -0.095, 1.82), (0.03, -0.112, 1.805)], 0.05, 0.3),
    'temple_l': ([(-0.1, 0.03, 1.88), (-0.11, -0.04, 1.86), (-0.075, -0.095, 1.82), (-0.03, -0.112, 1.805)], 0.05, 0.3),
    'nape_r': ([(0.085, -0.05, 1.74), (0.06, -0.09, 1.77), (0.02, -0.112, 1.795)], 0.045, 0.3),
    'nape_l': ([(-0.085, -0.05, 1.74), (-0.06, -0.09, 1.77), (-0.02, -0.112, 1.795)], 0.045, 0.3),
}


def build_hair_locks(gap=0.005, n=9, sides=6):
    bvh = bvh_of(['KN_01_Hair', 'KN_00_Base'])
    bm = new_part('KN_01_HairLocks')
    for key, (ctrl, w0, tr) in LOCKS.items():
        pts = catmull([Vector(c) for c in ctrl], n)
        swept = key.startswith(('crown', 'temple', 'nape'))
        # keep every point off the cap and the face; the hanging tips of the bangs stay just in front of the face
        pts = [push_out(p, bvh, gap + (0.002 if not swept else 0.0), HEAD_C) for p in pts]
        if swept:      # a lock lying on the cap tapers at both ends and is flatter
            widths = [w0 * math.sin(math.pi * (0.15 + 0.85 * i / (n - 1))) ** 0.7 for i in range(n)]
        else:
            widths = [w0 * (1 - i / (n - 1)) ** 0.75 * (1 + 0.25 * math.sin(math.pi * i / (n - 1))) for i in range(n)]
        thick = [w * tr for w in widths]
        up = lambda p, i: (p - HEAD_C).normalized()
        lens_tube(bm, pts, widths, thick, up, sides=sides, tip=True, root_cap=True)
        if swept:   # close the far end too
            pass
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    weights = [{'Head': 1.0} for _ in bm.verts]
    return finish('KN_01_HairLocks', bm, weights, key_default='hair')


LOCKS.update({
    'bang_main': ([(0.05, 0.03, 1.99), (0.02, 0.11, 1.955), (-0.02, 0.128, 1.905), (-0.05, 0.125, 1.857), (-0.066, 0.112, 1.815)], 0.095, 0.3),
    'bang_mid': ([(0.065, 0.04, 1.985), (0.058, 0.118, 1.94), (0.045, 0.132, 1.89), (0.032, 0.128, 1.852)], 0.07, 0.3),
    'bang_small': ([(-0.01, 0.04, 1.99), (-0.05, 0.112, 1.948), (-0.078, 0.112, 1.90), (-0.09, 0.098, 1.858)], 0.065, 0.32),
    'side_r': ([(0.075, 0.035, 1.96), (0.103, 0.07, 1.9), (0.106, 0.068, 1.835), (0.098, 0.06, 1.775)], 0.055, 0.35),
    'side_l': ([(-0.075, 0.03, 1.96), (-0.105, 0.066, 1.895), (-0.108, 0.064, 1.83), (-0.1, 0.056, 1.772)], 0.055, 0.35),
})

TAIL_BONES = ('hair_tail_01', 'hair_tail_02', 'hair_tail_03')
TAIL = {
    # high-set tail out of the tie, three clumps that splay a little, plus a short tuft that flares up out of the tie
    'main': ([(0.0, -0.095, 1.83), (0.0, -0.15, 1.765), (0.0, -0.178, 1.64), (0.0, -0.182, 1.52), (0.0, -0.172, 1.40), (0.0, -0.158, 1.30)], 0.08, 0.8),
    'left': ([(-0.012, -0.1, 1.825), (-0.032, -0.152, 1.75), (-0.048, -0.168, 1.62), (-0.055, -0.162, 1.50), (-0.06, -0.148, 1.40)], 0.055, 0.75),
    'right': ([(0.012, -0.1, 1.825), (0.03, -0.152, 1.75), (0.045, -0.17, 1.63), (0.05, -0.166, 1.53), (0.052, -0.152, 1.44)], 0.05, 0.75),
    'tuft': ([(0.0, -0.095, 1.83), (0.0, -0.135, 1.865), (0.0, -0.18, 1.875), (0.0, -0.215, 1.855)], 0.05, 0.6),
}


def chain_weights(p, bones, root='Head', blend=0.3):
    segs = [bone_seg(b) for b in bones]
    best = min(range(len(segs)), key=lambda k: seg_t(p, *segs[k])[1])
    t, _ = seg_t(p, *segs[best])
    names = [root] + list(bones)
    k = best + 1
    if t < blend:
        a = 0.5 + 0.5 * t / blend
        return {names[k]: a, names[k - 1]: 1 - a}
    if t > 1 - blend and k < len(names) - 1:
        a = 0.5 + 0.5 * (1 - t) / blend
        return {names[k]: a, names[k + 1]: 1 - a}
    return {names[k]: 1.0}


def build_ponytail(n=11, sides=8):
    bm = new_part('KN_02_Ponytail')
    for key, (ctrl, w0, tr) in TAIL.items():
        pts = catmull([Vector(c) for c in ctrl], n)
        widths = []
        for i in range(n):
            u = i / (n - 1)
            # out of the tie it swells to full width by 15 %, then tapers to a point
            widths.append(w0 * (0.55 + 0.45 * min(1, u / 0.15)) * (1 - u) ** 0.65 if u < 1 else 0)
        thick = [w * tr for w in widths]
        up = lambda p, i: Vector((0, -1, 0.3)).normalized()
        lens_tube(bm, pts, widths, thick, up, sides=sides, tip=True, root_cap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    weights = []
    for v in bm.verts:
        p = v.co
        if p.z > 1.80 and p.y > -0.13:
            weights.append({'Head': 1.0})
        else:
            weights.append(chain_weights(p, TAIL_BONES))
    return finish('KN_02_Ponytail', bm, weights, key_default='hair')


# ---------------------------------------------------------------- headband (hachimaki): r0 defect 10 (identity)
def ribbon(bm, pts, widths, thick, up_hint, closed=False):
    """a flat band with a rectangular section (width along up_hint, thickness across)"""
    fr = frames_along(pts, up_hint)
    rings = []
    for p, (t, s, nrm), w, th in zip(pts, fr, widths, thick):
        # here the 'width' runs along nrm (the up hint), the thickness along s
        rings.append([bm.verts.new(p + nrm * (sw * w * 0.5) + s * (st * th * 0.5))
                      for sw, st in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    pairs = list(zip(rings, rings[1:]))
    if closed:
        pairs.append((rings[-1], rings[0]))
    for r0, r1 in pairs:
        for k in range(4):
            bm.faces.new((r0[k], r0[(k + 1) % 4], r1[(k + 1) % 4], r1[k]))
    if not closed:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    return rings


def build_headband(n=40):
    bvh = bvh_of(['KN_01_Hair', 'KN_01_HairLocks', 'KN_00_Base'])
    bm = new_part('KN_03_Hachimaki')
    ring = []
    for i in range(n):
        th = 2 * math.pi * i / n
        z = 1.925 + 0.035 * math.cos(th)            # front 1.96, back 1.89
        d = Vector((math.sin(th), math.cos(th), 0.0))
        o = Vector((0.0, 0.0, z)) + d * 0.4
        hit = bvh.ray_cast(o, -d, 0.5)
        p = (hit[0] + d * 0.005) if hit[0] is not None else Vector((0, 0, z)) + d * 0.12
        ring.append(p)
    # smooth the ring (locks make the hit points bumpy)
    for _ in range(3):
        ring = [(ring[i - 1] + ring[i] * 2 + ring[(i + 1) % n]) / 4 for i in range(n)]
    up = lambda p, i: Vector((0, 0, 1))
    ribbon(bm, ring, [0.032] * n, [0.008] * n, lambda p, i: Vector((0, 0, 1)), closed=True)
    back = ring[n // 2]
    # knot at the back of the band
    kn = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.022,
                                    matrix=Matrix.Translation(back + Vector((0, -0.01, 0))) @ Matrix.Diagonal((1.3, 0.7, 0.9, 1)))
    # two tails that hang beside the ponytail (weighted to the tail chain, so they swing with its spring bones)
    for sx, L in ((1, 0.25), (-1, 0.19)):
        ctrl = [back + Vector((0.012 * sx, -0.015, -0.005)), back + Vector((0.035 * sx, -0.05, -0.07)),
                back + Vector((0.05 * sx, -0.07, -0.07 - L * 0.55)), back + Vector((0.06 * sx, -0.075, -0.07 - L))]
        pts = catmull(ctrl, 8)
        ws = [0.03 - 0.006 * i / 7 for i in range(8)]
        ribbon(bm, pts, ws, [0.005] * 8, lambda p, i: Vector((sx, 0.15, 0)).normalized())
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    weights = []
    for v in bm.verts:
        p = v.co
        if p.z > back.z - 0.03:
            weights.append({'Head': 1.0})
        else:
            w = chain_weights(p, TAIL_BONES)
            weights.append(w)
    return finish('KN_03_Hachimaki', bm, weights, key_default='tie')


def build_headband2(n=48, z_front=1.898, z_back=1.866, gap=0.011, width=0.025, thick=0.006):
    """r1 final: the band hugs the hair cap on the forehead above the brows; the bangs and side locks fall over it
    (radius = the largest cap hit of the neighbouring angles + gap)"""
    bvh = bvh_of(['KN_01_Hair', 'KN_00_Base'])   # the cap only: the bangs and side locks fall over the band
    bm = new_part('KN_03_Hachimaki')
    zc = (z_front + z_back) / 2; za = (z_front - z_back) / 2
    rad = []; dirs = []; zs = []
    for i in range(n):
        th = 2 * math.pi * i / n
        z = zc + za * math.cos(th)
        d = Vector((math.sin(th), math.cos(th), 0.0))
        best = 0.0
        for dz in (-width / 2, 0.0, width / 2):   # check the top, middle and bottom of the band
            o = Vector((0.0, 0.0, z + dz)) + d * 0.4
            hit = bvh.ray_cast(o, -d, 0.5)
            if hit[0] is not None:
                best = max(best, (hit[0] - Vector((0, 0, z + dz))).length)
        rad.append(best + gap); dirs.append(d); zs.append(z)
    rad = [max(rad[(i + k) % n] for k in (-1, 0, 1)) for i in range(n)]
    rad = [(rad[i - 1] + 2 * rad[i] + rad[(i + 1) % n]) / 4 for i in range(n)]
    ring = [Vector((0, 0, zs[i])) + dirs[i] * rad[i] for i in range(n)]
    ribbon(bm, ring, [width] * n, [thick] * n, lambda p, i: Vector((0, 0, 1)), closed=True)
    back = ring[n // 2]
    bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.022,
                               matrix=Matrix.Translation(back + Vector((0, -0.012, 0))) @ Matrix.Diagonal((1.3, 0.7, 0.9, 1)))
    for sx, L in ((1, 0.25), (-1, 0.19)):
        ctrl = [back + Vector((0.012 * sx, -0.018, -0.005)), back + Vector((0.035 * sx, -0.05, -0.06)),
                back + Vector((0.05 * sx, -0.07, -0.06 - L * 0.55)), back + Vector((0.06 * sx, -0.075, -0.06 - L))]
        pts = catmull(ctrl, 8)
        ws = [0.03 - 0.006 * i / 7 for i in range(8)]
        ribbon(bm, pts, ws, [0.005] * 8, lambda p, i: Vector((sx, 0.15, 0)).normalized())
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    weights = [({'Head': 1.0} if v.co.z > back.z - 0.03 else chain_weights(v.co, TAIL_BONES)) for v in bm.verts]
    return finish('KN_03_Hachimaki', bm, weights, key_default='tie')


# ---------------------------------------------------------------- hakama (r0 defects 2, 4)
def smooth01(x):
    x = max(0.0, min(1.0, x))
    return x * x * (3 - 2 * x)


def lerp(a, b, t):
    return a + (b - a) * t


def table(z, rows):
    """linear interpolation in a table of (z, values...) sorted by z descending"""
    if z >= rows[0][0]:
        return rows[0][1:]
    for r0, r1 in zip(rows, rows[1:]):
        if r1[0] <= z <= r0[0]:
            t = (r0[0] - z) / (r0[0] - r1[0])
            return tuple(lerp(a, b, t) for a, b in zip(r0[1:], r1[1:]))
    return rows[-1][1:]


def pleat(theta, z, front_n=5, back_n=2, depth=0.012, z_top=1.0, z_full=0.6):
    """outward offset that makes vertical pleats: front_n ridges across the front, back_n across the back"""
    amp = depth * smooth01((z_top - z) / (z_top - z_full))
    th = math.atan2(math.sin(theta), math.cos(theta))            # -pi..pi, 0 = front
    if abs(th) < math.radians(65):
        u = (th + math.radians(65)) / math.radians(130) * front_n
    elif abs(th) > math.radians(130):
        a = th if th > 0 else th + 2 * math.pi                    # 130..230 deg
        u = (a - math.radians(130)) / math.radians(100) * back_n
    else:
        return 0.0
    f = u - math.floor(u)
    return amp * (1 - abs(2 * f - 1))                             # triangle wave: knife pleats


SKIRT = [   # z, rx, ry (ellipse half-axes, m): waist to mid-thigh
    (1.055, 0.156, 0.126), (1.02, 0.166, 0.132), (0.98, 0.18, 0.14), (0.92, 0.196, 0.15), (0.86, 0.21, 0.16),
    (0.80, 0.222, 0.168), (0.74, 0.232, 0.174), (0.69, 0.238, 0.178)]
LEG = [     # z, centre x (from the body's middle), outer rx, inner rx, ry
    (0.90, 0.098, 0.065, 0.05, 0.09), (0.82, 0.102, 0.082, 0.062, 0.112), (0.72, 0.106, 0.096, 0.072, 0.128),
    (0.62, 0.11, 0.108, 0.08, 0.14), (0.52, 0.113, 0.118, 0.086, 0.15), (0.42, 0.116, 0.126, 0.09, 0.158),
    (0.33, 0.118, 0.132, 0.094, 0.164), (0.25, 0.12, 0.137, 0.097, 0.168), (0.20, 0.121, 0.139, 0.098, 0.17),
    (0.17, 0.122, 0.14, 0.098, 0.171)]
HAKAMA_CY = -0.008
SKIRT_PELVIS_HEM = 0.5     # pelvis share at the skirt's hem (the rest follows the thighs)
GUSSET_Z = 0.55
GUSSET_KEY = 'hakama_dk'


def hakama_weights(p, leg_side=None):
    """pelvis at the waist, then the thighs; below the knee the calf takes 50 % at the knee and 70 % at the hem, the thigh
    the rest, so each half follows its leg but the hem does not snap with every shin bend (r0 critic, defect 2c)"""
    z = p.z
    if leg_side is None:                       # skirt
        s = smooth01((p.x + 0.07) / 0.14)      # 0 = his left (x < 0), 1 = his right
        pel = lerp(1.0, SKIRT_PELVIS_HEM, smooth01((0.98 - z) / (0.98 - 0.69)))
        rest = 1 - pel
        return {'pelvis': pel, 'thigh_l': rest * (1 - s), 'thigh_r': rest * s}
    sd = leg_side
    th, cf = 'thigh_' + sd, 'calf_' + sd
    if z > 0.82:
        a = smooth01((z - 0.82) / 0.08)
        return {'pelvis': 0.35 * a + 0.1, th: 1 - (0.35 * a + 0.1)}
    if z > 0.62:
        return {th: 1.0}
    k = smooth01((0.62 - z) / (0.62 - 0.50))          # thigh -> calf around the knee
    calf = lerp(0.0, 0.5, k) + 0.25 * smooth01((0.50 - z) / (0.50 - 0.19))
    return {th: 1 - calf, cf: calf}


def build_hakama(n_skirt=48, n_leg=32):
    bm = new_part('KN_10_Hakama')
    weights = {}
    # skirt (one tube, waist to mid-thigh; pleats on the front and the back)
    rings = []
    for z, rx, ry in SKIRT:
        ring = []
        for k in range(n_skirt):
            th = 2 * math.pi * k / n_skirt
            r = 1.0
            x, y = rx * math.sin(th), ry * math.cos(th) + HAKAMA_CY
            d = Vector((math.sin(th) * ry, math.cos(th) * rx, 0)).normalized()
            pl = pleat(th, z, depth=0.024, z_top=1.0, z_full=0.75)
            v = bm.verts.new(Vector((x, y, z)) + d * pl)
            weights[v] = hakama_weights(v.co)
            ring.append(v)
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(n_skirt):
            bm.faces.new((r0[k], r1[k], r1[(k + 1) % n_skirt], r0[(k + 1) % n_skirt]))
    # crotch gusset: the skirt's bottom is closed by cloth that dips between the legs, so a wide stance shows cloth
    # hanging between the knees instead of the inside of the skirt
    last = rings[-1]
    mid_ring = []
    for v in last:
        c = Vector((0, HAKAMA_CY, GUSSET_Z))
        p = v.co.lerp(c, 0.55); p.z = lerp(v.co.z, GUSSET_Z + 0.04, 0.7)
        w = bm.verts.new(p)
        weights[w] = {'pelvis': 0.3, 'thigh_l': 0.35 * (1 if p.x < 0.02 else 0.4), 'thigh_r': 0.35 * (1 if p.x > -0.02 else 0.4)}
        mid_ring.append(w)
    ctr = bm.verts.new(Vector((0, HAKAMA_CY, GUSSET_Z)))
    weights[ctr] = {'pelvis': 0.3, 'thigh_l': 0.35, 'thigh_r': 0.35}
    for k in range(n_skirt):
        bm.faces.new((last[(k + 1) % n_skirt], mid_ring[(k + 1) % n_skirt], mid_ring[k], last[k]))
        bm.faces.new((mid_ring[(k + 1) % n_skirt], ctr, mid_ring[k]))
    # two leg tubes (umanori: a divided hakama), each wider on its outer side
    for sd, sg in (('l', -1), ('r', 1)):
        rings = []
        for z, cx, rxo, rxi, ry in LEG:
            ring = []
            for k in range(n_leg):
                th = 2 * math.pi * k / n_leg
                s = math.sin(th)
                rx = rxo if s * sg > 0 else rxi
                x = sg * cx + rx * s
                y = ry * math.cos(th) + HAKAMA_CY
                d = Vector((s * ry, math.cos(th) * rx, 0)).normalized()
                pl = pleat(th, z, front_n=3, back_n=1, depth=0.021, z_top=0.9, z_full=0.55)
                v = bm.verts.new(Vector((x, y, z)) + d * pl)
                weights[v] = hakama_weights(v.co, sd)
                ring.append(v)
            rings.append(ring)
        for r0, r1 in zip(rings, rings[1:]):
            for k in range(n_leg):
                bm.faces.new((r0[k], r1[k], r1[(k + 1) % n_leg], r0[(k + 1) % n_leg]))
    bm.verts.index_update()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # outward normals: recalc on an open tube can flip; force them to face away from the leg / body axis
    gus = set(mid_ring) | {ctr}
    for f in bm.faces:
        c = f.calc_center_median()
        if any(v in gus for v in f.verts):
            if f.normal.z > 0:
                f.normal_flip()
            continue
        ax = Vector((0 if c.z > 0.69 else (0.11 if c.x > 0 else -0.11), HAKAMA_CY, c.z))
        if f.normal.dot(c - ax) < 0:
            f.normal_flip()
    wl = [weights[v] for v in bm.verts]
    bm.faces.index_update()
    keys = {f.index: GUSSET_KEY for f in bm.faces if any(v in gus for v in f.verts)}
    return finish('KN_10_Hakama', bm, wl, keys=keys, key_default='hakama', solidify=0.008)


SKIRT = [
    (1.055, 0.156, 0.126), (1.02, 0.166, 0.132), (0.98, 0.178, 0.14), (0.92, 0.19, 0.148), (0.86, 0.199, 0.154),
    (0.80, 0.206, 0.159), (0.74, 0.211, 0.163), (0.69, 0.214, 0.166)]
LEG = [
    (0.90, 0.098, 0.06, 0.05, 0.09), (0.82, 0.102, 0.078, 0.06, 0.11), (0.72, 0.106, 0.092, 0.07, 0.126),
    (0.62, 0.11, 0.106, 0.078, 0.14), (0.52, 0.114, 0.12, 0.086, 0.153), (0.42, 0.118, 0.133, 0.093, 0.165),
    (0.33, 0.121, 0.144, 0.099, 0.175), (0.25, 0.124, 0.153, 0.104, 0.183), (0.20, 0.126, 0.158, 0.106, 0.187),
    (0.17, 0.127, 0.16, 0.107, 0.189)]


# ---------------------------------------------------------------- sleeves tied up with a tasuki (r0 defects 1, 3, 15)
# The long hanging sleeve bags (rigid plates in every attack) are gone: the sleeves are tied back, so each sleeve is a
# gathered tube that ends just past the elbow with a rolled cuff, and the forearm shows (skin + a dark wrist wrap).
# Rows: x along the T-pose arm (m from the body's middle), half-height rz, half-depth ry, extra sag on the underside.
SLEEVE = [(0.115, 0.098, 0.084, 0.0), (0.17, 0.094, 0.083, 0.004), (0.23, 0.09, 0.081, 0.012), (0.30, 0.087, 0.079, 0.018),
          (0.37, 0.083, 0.076, 0.018), (0.43, 0.077, 0.072, 0.012), (0.48, 0.07, 0.066, 0.006), (0.515, 0.066, 0.063, 0.0),
          (0.535, 0.069, 0.066, 0.0), (0.55, 0.066, 0.063, 0.0), (0.56, 0.06, 0.058, 0.0)]
ARM_Y0, ARM_Y1, ARM_Z0, ARM_Z1 = -0.045, -0.073, 1.512, 1.527


def sleeve_weights(x, sd):
    cl, ua, la, sp = 'clavicle_' + sd, 'upperarm_' + sd, 'lowerarm_' + sd, 'spine_03'
    if x < 0.17:
        a = smooth01((x - 0.115) / 0.055)
        return {sp: 0.45 * (1 - a), cl: 0.55 * (1 - a) + 0.35 * a, ua: 0.65 * a}
    if x < 0.25:
        a = smooth01((x - 0.17) / 0.08)
        return {cl: 0.35 * (1 - a), ua: 0.65 + 0.35 * a}
    if x < 0.43:
        return {ua: 1.0}
    a = smooth01((x - 0.43) / 0.1)
    return {ua: 1 - 0.8 * a, la: 0.8 * a}


def build_sleeve(sd, n=24):
    sg = 1 if sd == 'r' else -1
    name = 'KN_06_SleeveR' if sd == 'r' else 'KN_07_SleeveL'
    bm = new_part(name)
    rings = []; wts = []
    for i, (x, rz, ry, sag) in enumerate(SLEEVE):
        t = (x - SLEEVE[0][0]) / (SLEEVE[-1][0] - SLEEVE[0][0])
        cy, cz = lerp(ARM_Y0, ARM_Y1, t), lerp(ARM_Z0, ARM_Z1, t)
        ring = []
        for k in range(n):
            a = 2 * math.pi * k / n
            # gathered cloth: shallow folds around the tube that drift along it (compression folds)
            fold = 1 + 0.07 * math.sin(5 * a + 7 * x) * math.sin(math.pi * min(1, t / 0.85))
            y = cy + ry * math.cos(a) * fold
            z = cz + rz * math.sin(a) * fold
            if math.sin(a) < 0:
                z += sag * math.sin(a)          # the underside hangs a little lower (the tied-up bag)
            v = bm.verts.new(Vector((sg * x, y, z)))
            ring.append(v); wts.append(sleeve_weights(x, sd))
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(n):
            bm.faces.new((r0[k], r0[(k + 1) % n], r1[(k + 1) % n], r1[k]))
    for f in bm.faces:
        c = f.calc_center_median()
        ax = Vector((c.x, lerp(ARM_Y0, ARM_Y1, 0.5), lerp(ARM_Z0, ARM_Z1, 0.5)))
        if f.normal.dot(c - ax) < 0:
            f.normal_flip()
    return finish(name, bm, wts, key_default='gi', solidify=0.006)


FOREARM = [(0.50, 0.046, 0.042), (0.58, 0.045, 0.04), (0.64, 0.042, 0.036), (0.70, 0.039, 0.032), (0.75, 0.037, 0.029),
           (0.79, 0.036, 0.028)]
WRAP_X = 0.655          # the wrist wrap starts here (to the hand)


def build_forearm(sd, n=14):
    sg = 1 if sd == 'r' else -1
    name = 'KN_08_Forearm' + sd.upper()
    bm = new_part(name)
    ua, la, hd = 'upperarm_' + sd, 'lowerarm_' + sd, 'hand_' + sd
    rings = []; wts = []
    rows = []
    for x, ry, rz in FOREARM:
        rows.append((x, ry, rz, 0.0))
        if abs(x - 0.64) < 1e-6:
            rows.append((WRAP_X, ry - 0.0005, rz - 0.0005, 0.0))
            rows.append((WRAP_X + 0.004, ry + 0.004, rz + 0.004, 1.0))
    rows = sorted(rows)
    for x, ry, rz, wrap in rows:
        if x > WRAP_X + 0.003:
            ry, rz = ry + 0.004, rz + 0.004
        ring = []
        for k in range(n):
            a = 2 * math.pi * k / n
            v = bm.verts.new(Vector((sg * x, -0.071 + ry * math.cos(a), 1.527 + rz * math.sin(a))))
            ring.append(v)
            if x < 0.53:
                w = {ua: 0.3, la: 0.7}
            elif x > 0.765:
                w = {la: 0.5, hd: 0.5}
            else:
                w = {la: 1.0}
            wts.append(w)
        rings.append((ring, x))
    keys = {}
    for (r0, x0), (r1, x1) in zip(rings, rings[1:]):
        for k in range(n):
            f = bm.faces.new((r0[k], r0[(k + 1) % n], r1[(k + 1) % n], r1[k]))
            keys[f] = 'hakama_dk' if x0 >= WRAP_X + 0.003 or (x0 >= WRAP_X - 1e-4) else ('mat', 2)
    bm.faces.new(list(reversed(rings[0][0]))); bm.faces.new(rings[-1][0])
    for f in bm.faces:
        c = f.calc_center_median()
        if f.normal.dot(c - Vector((c.x, -0.071, 1.527))) < 0 and len(f.verts) == 4:
            f.normal_flip()
    bm.faces.index_update()
    fk = {f.index: keys.get(f, ('mat', 2)) for f in bm.faces}
    return finish(name, bm, wts, keys=fk, key_default='hakama_dk', mat_extra=[bpy.data.materials['Skin']])


# ---------------------------------------------------------------- tasuki: the cord that ties the sleeves back (r0 defects 9, 10)
# One cord in a figure eight: an X across the back, and a loop over each shoulder and under each armpit.
def tasuki_pts(sg):
    return {'top': Vector((0.15 * sg, -0.04, 1.63)), 'front': Vector((0.16 * sg, 0.065, 1.555)),
            'afront': Vector((0.165 * sg, 0.05, 1.425)), 'under': Vector((0.175 * sg, -0.06, 1.385)),
            'aback': Vector((0.155 * sg, -0.16, 1.43))}


def tasuki_weights(p):
    sd = 'r' if p.x > 0 else 'l'
    ax = abs(p.x)
    side = smooth01((ax - 0.06) / 0.1)            # 0 on the spine, 1 at the shoulder
    up = smooth01((p.z - 1.40) / 0.18)
    spine = {'spine_03': up, 'spine_02': 1 - up}
    w = {k: v * (1 - side) for k, v in spine.items()}
    w['spine_03'] = w.get('spine_03', 0) + side * 0.45
    w['clavicle_' + sd] = side * 0.4
    w['upperarm_' + sd] = side * 0.15
    return w


def build_tasuki(r=0.0105, sides=8, n_per=34, gap=0.012, key="tasuki"):
    bvh = bvh_of(['KN_05_Gi', 'KN_06_SleeveR', 'KN_07_SleeveL', 'KN_05_Eri'])
    bm = new_part('KN_04_Tasuki')
    centre = Vector((0.0, -0.185, 1.51))
    R, L = tasuki_pts(1), tasuki_pts(-1)
    strands = [[R['top'], centre, L['aback'], L['under'], L['afront'], L['front'], L['top']],
               [L['top'], centre + Vector((0, -0.012, 0)), R['aback'], R['under'], R['afront'], R['front'], R['top']]]
    body_c = Vector((0, -0.02, 1.5))
    for ctrl in strands:
        pts = catmull(ctrl, n_per)
        # keep the cord on the cloth: push it out of the gi and the sleeves (the axis of the push is the body / arm)
        out = []
        for p in pts:
            c = Vector((0, -0.02, p.z)) if abs(p.x) < 0.14 else Vector((p.x, -0.06, 1.515))
            out.append(snap_to(p, bvh, gap + r, c))
        for _ in range(2):
            out = [out[0]] + [(out[i - 1] + 2 * out[i] + out[i + 1]) / 4 for i in range(1, len(out) - 1)] + [out[-1]]
        lens_tube(bm, out, [2 * r] * len(out), [2 * r] * len(out),
                  lambda p, i: (p - body_c).normalized(), sides=sides, tip=False, root_cap=False)
    # the crossing knot and the joins on the shoulders
    for p, rad in ((centre + Vector((0, -0.016, 0)), 0.022), (R['top'], r * 1.15), (L['top'], r * 1.15)):
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=rad, matrix=Matrix.Translation(p))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    wts = [tasuki_weights(v.co) for v in bm.verts]
    return finish('KN_04_Tasuki', bm, wts, key_default=key)


# ---------------------------------------------------------------- collar (r0 defect 12)
# One continuous band (eri, team colour) that lies on the chest along the over-lapping (wearer's left) panel, stands
# around the back of the neck and comes down the right side under the left panel; the white under-collar (EriW) is the
# same path, a little narrower, set under the red band and shifted to its inner (neck-opening) edge, so an even 1 cm
# white line shows all along the inside of the collar.
COLLAR = [(0.15, 0.06, 1.09), (0.122, 0.104, 1.26), (0.072, 0.13, 1.37), (0.028, 0.137, 1.45), (-0.012, 0.136, 1.51),
          (-0.042, 0.118, 1.572), (-0.064, 0.072, 1.618), (-0.072, 0.01, 1.638), (-0.052, -0.055, 1.648),
          (0.0, -0.08, 1.652), (0.052, -0.055, 1.648), (0.072, 0.01, 1.638), (0.064, 0.072, 1.618),
          (0.042, 0.112, 1.575), (0.016, 0.13, 1.53), (0.002, 0.133, 1.505)]


def collar_weights(p):
    z = p.z
    if z > 1.61:
        return {'spine_03': 0.65, 'neck_01': 0.35}
    if z > 1.45:
        return {'spine_03': 1.0}
    if z > 1.25:
        a = smooth01((1.45 - z) / 0.2)
        return {'spine_03': 1 - a, 'spine_02': a}
    a = smooth01((1.25 - z) / 0.15)
    return {'spine_02': 1 - a, 'spine_01': a}


def collar_frames(pts):
    out = []
    n = len(pts)
    for i, p in enumerate(pts):
        t = (pts[min(n - 1, i + 1)] - pts[max(0, i - 1)]).normalized()
        nrm = Vector((p.x, p.y - (0.0 if p.z > 1.6 else -0.02), 0.0))
        if p.z < 1.6:
            nrm = nrm.lerp(Vector((0, 1, 0)), 0.6)
        nrm.normalize()
        w = t.cross(nrm).normalized()
        if w.dot(Vector((0, 0.01, p.z + 0.12)) - p) < 0:       # width direction points to the neck opening
            w = -w
        nrm = w.cross(t).normalized()
        if nrm.dot(Vector((p.x, p.y + 0.02, 0))) < 0:
            nrm = -nrm
        out.append((t, w, nrm))
    return out


def band(bm, pts, frames, width, thick, shift=0.0, lift=0.0):
    rings = []
    for p, (t, w, nrm) in zip(pts, frames):
        c = p + w * shift + nrm * lift
        rings.append([bm.verts.new(c + w * (sw * width * 0.5) + nrm * (st * thick * 0.5))
                      for sw, st in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(4):
            bm.faces.new((r0[k], r0[(k + 1) % 4], r1[(k + 1) % 4], r1[k]))
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])


def build_collar(n=64, width=0.04, thick=0.007):
    pts = catmull([Vector(c) for c in COLLAR], n)
    fr = collar_frames(pts)
    bm = new_part('KN_05_Eri')
    band(bm, pts, fr, width, thick, lift=0.006)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    finish('KN_05_Eri', bm, [collar_weights(v.co) for v in bm.verts], key_default='gi')
    bm = new_part('KN_05_EriW')
    band(bm, pts, fr, width * 0.7, thick * 0.8, shift=width * 0.5 - width * 0.7 * 0.5 + 0.011, lift=0.002)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return finish('KN_05_EriW', bm, [collar_weights(v.co) for v in bm.verts], key_default='white')


def snap_to(p, bvh, gap, centre):
    """put p on the nearest surface, gap outside it (outside = away from centre)"""
    q, n, _, d = bvh.find_nearest(p)
    if q is None:
        return p
    if n.dot(q - centre) < 0:
        n = -n
    return q + n * gap


def build_collar2(n=64, width=0.04, thick=0.007, gap=0.013):
    """build_collar with the front of the path snapped onto the gi and lapels (their Solidify adds 6-10 mm outward)"""
    bvh = bvh_of(['KN_05_Gi', 'KN_05_LapelOver', 'KN_05_LapelUnder'])
    pts = catmull([Vector(c) for c in COLLAR], n)
    pts = [snap_to(p, bvh, gap, Vector((0, -0.02, p.z))) if p.z < 1.6 else p for p in pts]
    for _ in range(2):
        pts = [pts[0]] + [(pts[i - 1] + 2 * pts[i] + pts[i + 1]) / 4 for i in range(1, len(pts) - 1)] + [pts[-1]]
    fr = collar_frames(pts)
    bm = new_part('KN_05_Eri')
    band(bm, pts, fr, width, thick, lift=0.0)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    finish('KN_05_Eri', bm, [collar_weights(v.co) for v in bm.verts], key_default='gi')
    bm = new_part('KN_05_EriW')
    band(bm, pts, fr, width * 0.7, thick * 0.8, shift=width * 0.15 + 0.011, lift=-0.002)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return finish('KN_05_EriW', bm, [collar_weights(v.co) for v in bm.verts], key_default='white')


# ---------------------------------------------------------------- small parts
def build_koshiita(nx=6, nz=4):
    """the stiff back board of the hakama: a trapezoid curved to the back (r0 showed a flat black rectangle)"""
    bm = new_part('KN_11_KoshiIta')
    grid = []
    for j in range(nz + 1):
        v = j / nz
        z = lerp(0.99, 1.128, v)
        half = lerp(0.108, 0.072, v)
        row = []
        for i in range(nx + 1):
            u = i / nx * 2 - 1
            x = u * half
            # rounded top corners, and the board follows the curve of the back
            if v > 0.75 and abs(u) > 0.7:
                z -= 0.0
            y = -0.138 - 0.012 * v + 0.03 * u * u * 0.5
            row.append(bm.verts.new(Vector((x, y, z - (0.012 if (j == nz and abs(u) > 0.99) else 0.0)))))
        grid.append(row)
    for j in range(nz):
        for i in range(nx):
            bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
    for f in bm.faces:
        if f.normal.y > 0:
            f.normal_flip()
    return finish('KN_11_KoshiIta', bm, [{'pelvis': 1.0} for _ in bm.verts], key_default='hakama', solidify=0.014)


def rekey_zori_straps(key='black'):
    """zori straps used the tabi colour; with white tabi they would vanish, so they get their own dark colour"""
    o = bpy.data.objects['KN_12_Zori']; me = o.data
    uv = me.uv_layers.active.data
    ti = KEYS.index('tabi'); n = 0
    for p in me.polygons:
        u = sum(uv[l].uv[0] for l in p.loop_indices) / len(p.loop_indices)
        if int(u * len(KEYS)) == ti:
            for l in p.loop_indices:
                uv[l].uv = uv_of(key)
            n += 1
    return n


def write_palette():
    """fill KN_Palette from PAL, save it as tools/KN_Palette.png and pack it (r0 defect 19: it opened black)"""
    img = bpy.data.images['KN_Palette']
    px = []
    for k in KEYS:
        h = PAL[k]
        px += [int(h[0:2], 16) / 255, int(h[2:4], 16) / 255, int(h[4:6], 16) / 255, 1.0]
    if img.packed_file:
        img.unpack(method='REMOVE')
    p = TOOLS + r"\KN_Palette.png"
    img.source = 'GENERATED'; img.generated_width = len(KEYS); img.generated_height = 1
    img.pixels[:] = px; img.update()
    img.filepath_raw = p; img.file_format = 'PNG'; img.save()
    img.source = 'FILE'; img.filepath = p; img.reload(); img.pack()
    return list(img.pixels[:8])


# r1 iteration: the leg tubes sit closer to the leg bone and end 2 cm higher, so in a wide step the outer side of the
# tube does not fold over the foot (StepL hid the foot)
LEG = [
    (0.90, 0.096, 0.06, 0.05, 0.09), (0.82, 0.098, 0.078, 0.06, 0.11), (0.72, 0.10, 0.092, 0.07, 0.126),
    (0.62, 0.102, 0.104, 0.078, 0.138), (0.52, 0.104, 0.115, 0.085, 0.148), (0.42, 0.105, 0.124, 0.091, 0.157),
    (0.33, 0.106, 0.131, 0.096, 0.164), (0.26, 0.106, 0.136, 0.10, 0.169), (0.215, 0.106, 0.138, 0.102, 0.171),
    (0.19, 0.106, 0.139, 0.103, 0.172)]


# r1 iteration: flatter crown locks (the head read top-heavy), thinner band that sits closer
for _k in ('crown_c', 'crown_r', 'crown_l', 'temple_r', 'temple_l', 'nape_r', 'nape_l'):
    _c, _w, _t = LOCKS[_k]
    LOCKS[_k] = (_c, _w * 0.9, 0.2)


SKIN_UNITY = (216 / 255, 170 / 255, 138 / 255, 1.0)   # #D8AA8A (proposed), the colour Unity shows (stored as sRGB numbers)


def build_all():
    """everything r1 changed on the mesh side, in order (face.png was edited once, see r1-maker.md; face_r0.png = before)"""
    img = bpy.data.images['face.png']
    img.filepath = TOOLS + r"\face.png"; img.reload()
    m = bpy.data.materials['Skin']
    b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    b.inputs['Base Color'].default_value = SKIN_UNITY; m.diffuse_color = SKIN_UNITY
    remove_front_locks()
    build_hair_locks(); build_ponytail(); build_headband2()
    build_hakama(); build_koshiita()
    for sd in ('r', 'l'):
        build_sleeve(sd); build_forearm(sd)
    g = bpy.data.objects['KN_05_Gi']
    if 'Subdivision' not in g.modifiers:
        s = g.modifiers.new('Subdivision', 'SUBSURF'); s.levels = 1; s.render_levels = 1
        with bpy.context.temp_override(object=g):
            bpy.ops.object.modifier_move_to_index(modifier='Subdivision', index=1)
    build_collar2(); build_tasuki()
    rekey_zori_straps()
    o = bpy.data.objects['KN_11_KoshiIta']
    for l in o.data.uv_layers['UVMap'].data:
        l.uv = uv_of('hakama')
    write_palette()


# r1 iteration: the skirt's hem is brought in to the leg tubes' outer edge, so the front view reads as one garment,
# not a short skirt over trousers
SKIRT = [
    (1.055, 0.156, 0.126), (1.02, 0.166, 0.132), (0.98, 0.178, 0.14), (0.92, 0.19, 0.148), (0.86, 0.198, 0.154),
    (0.80, 0.203, 0.159), (0.74, 0.205, 0.163), (0.69, 0.206, 0.166)]
