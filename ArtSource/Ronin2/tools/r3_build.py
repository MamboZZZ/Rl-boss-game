# Round 3 (art loop, 2026-12-15): changes to the ronin in Ronin2_r3.blend (saved from Ronin2_r2.blend).
#   ns = {}; exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\r3_build.py").read(), ns)
#   ns['build_hakama3']() ...   (run in a fresh dict each time: r2_build.py re-binds names when it is executed twice)
# Same conventions as r1/r2: rest-pose WORLD coordinates in metres, the ronin faces +Y, his right hand is on +X, the floor
# is z = 0. Every value marked (proposed) has no published source; the student decides.
import bpy, bmesh, math
import numpy as np
from mathutils import Vector, Matrix

TOOLS = r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools"
exec(open(TOOLS + r"\r2_build.py").read())          # every r1/r2 helper (finish2, smooth01, lerp, catmull, ...)


# ---------------------------------------------------------------- hakama (r2 critic defects 1, 2)
# r3: one mesh as in r2 (skirt to the crotch seam, then two leg tubes), with
#  * vertices placed by ARC LENGTH along each section (r2 used an angle, which left the flat front panel of each leg with
#    one or two vertices, so the pleats could only be soft creases);
#  * knife pleats as real steps: at every fold two vertices share a position along the section, one on the panel
#    surface and one 2.5 cm (proposed; critic: 2-3 cm) out, so the fold is a vertical wall with a sharp edge;
#    5 front folds (the centre split + 2 per leg) and 2 back folds (1 per leg), sewn flat for the top 12 cm;
#  * flare below the knee cut to about a third, so the hem is about 15 % narrower (r2 0.60 m -> r3 about 0.51 m);
#  * weights below the knee move towards pelvis + thigh (hem: 45 % thigh, 35 % pelvis, 20 % calf on the inner half,
#    60 % thigh, 40 % pelvis, 0 % calf on the outer half; critic r2, proposed by eye), so the hem hangs from the knee
#    instead of turning with the shin;
#  * an inner panel (gusset) between the legs, front and back, from the crotch seam to mid-thigh (z 0.66).
HK3_TOP, HK3_SPLIT, HK3_HEM = 1.062, 0.80, 0.075
HK3_CY = -0.008
HK3_SKIRT = [(1.062, 0.158, 0.128), (1.02, 0.17, 0.134), (0.97, 0.186, 0.143), (0.92, 0.2, 0.151), (0.86, 0.212, 0.158),
             (0.80, 0.22, 0.163)]
_HK2_LEG = [   # r2 iteration 2 table: z, centre x, half-width outer, half-width inner, half-depth
    (0.80, 0.110, 0.110, 0.110, 0.163), (0.74, 0.112, 0.112, 0.108, 0.166), (0.66, 0.114, 0.114, 0.107, 0.171),
    (0.575, 0.116, 0.116, 0.106, 0.176), (0.49, 0.12, 0.124, 0.108, 0.182), (0.40, 0.125, 0.133, 0.111, 0.188),
    (0.31, 0.13, 0.142, 0.115, 0.195), (0.22, 0.134, 0.150, 0.119, 0.201), (0.14, 0.138, 0.156, 0.122, 0.206),
    (0.075, 0.14, 0.160, 0.125, 0.21)]
HK3_FLARE = 0.34        # share of the r2 below-knee flare that is kept (hem 0.60 m -> about 0.51 m)
KNEE = _HK2_LEG[3]
HK3_LEG = [r if r[0] >= KNEE[0] else (r[0],) + tuple(k + (v - k) * HK3_FLARE for k, v in zip(KNEE[1:], r[1:]))
           for r in _HK2_LEG]
HK3_N = 44              # uniform samples along each half section (front centre -> back centre)
HK3_C = 9               # crotch seam verts between the front and back centre
FOLDS_FRONT = (0.085, 0.17)     # fold positions as a fraction of the half section (0 = front centre, 1 = back centre)
FOLD_BACK = 0.86
FRONT_END = 0.27        # the front panel ends at the front-outer corner (about this fraction)
PLEAT3_D = 0.025        # (proposed) critic: 2-3 cm
EPS = 0.0015
GUSSET_Z = 0.66         # inner panel reaches down to mid-thigh (critic)


def hk3_fracs():
    steps = list(FOLDS_FRONT) + [FOLD_BACK]
    F = [i / HK3_N for i in range(HK3_N + 1)]
    F = [f for f in F if all(abs(f - s) > 0.008 for s in steps)]
    for s in steps:
        F += [s - EPS, s + EPS]
    return sorted(F)


def hk3_pleat(f, z):
    """knife-pleat offset at fraction f: each panel starts at the fold with the full depth and runs flat to zero at the
    next fold, where the surface steps back out"""
    amp = PLEAT3_D * smooth01((HK3_TOP - 0.01 - z) / 0.12)
    edges = (0.0,) + FOLDS_FRONT + (FRONT_END,)
    for a, b in zip(edges, edges[1:]):
        if a <= f < b:
            return amp * (1 - (f - a) / (b - a))
    if f >= FOLD_BACK:
        return 0.8 * amp * (1 - (f - FOLD_BACK) / (1 - FOLD_BACK)) * 0.9
    return 0.0


def arc_points(fn, a0, a1, fracs, n=1500):
    """points and outward 2D normals at the given arc-length fractions of the curve fn(t), t in [a0, a1]"""
    ts = np.linspace(a0, a1, n)
    P = np.array([fn(t) for t in ts])
    seg = np.linalg.norm(np.diff(P, axis=0), axis=1)
    s = np.concatenate([[0], np.cumsum(seg)]); s /= s[-1]
    out = []
    for f in fracs:
        t = np.interp(f, s, ts)
        p = np.array(fn(t)); q = np.array(fn(min(a1, t + 1e-3) if t + 1e-3 <= a1 else t)); r = np.array(fn(max(a0, t - 1e-3)))
        tan = q - r
        out.append((p, tan))
    return out


def _se(u):
    return math.copysign(abs(u) ** (1 / 3), u)


def hk3_weights(p, side=None, cx=0.12):
    z = p.z
    if side is None:
        s = smooth01((p.x + 0.08) / 0.16)
        pel = lerp(1.0, 0.3, smooth01((HK3_TOP - 0.06 - z) / (HK3_TOP - 0.06 - HK3_SPLIT)))
        return {'pelvis': pel, 'thigh_l': (1 - pel) * (1 - s), 'thigh_r': (1 - pel) * s}
    th, cf = 'thigh_' + side, 'calf_' + side
    if z > KNEE[0]:
        pel = 0.3 * smooth01((z - 0.66) / (HK3_SPLIT - 0.66))
        return {'pelvis': pel, th: 1 - pel}
    t = smooth01((KNEE[0] - z) / (KNEE[0] - HK3_HEM))
    o = smooth01((abs(p.x) - cx) / 0.08 + 0.5)          # 0 = inner half of the leg, 1 = outer half
    pel = t * lerp(0.35, 0.40, o)
    calf = t * lerp(0.20, 0.0, o)
    return {th: 1 - pel - calf, 'pelvis': pel, cf: calf}


def build_hakama3():
    old = bpy.data.objects.get('KN_10_Hakama')
    if old:
        me_old = old.data
        bpy.data.objects.remove(old, do_unlink=True)
        if me_old.users == 0:
            bpy.data.meshes.remove(me_old)
    F = hk3_fracs(); nF = len(F)
    bm = bmesh.new(); W = {}

    # skirt rings: right half (f 0 -> 1) and left half (mirrored); full ring = R + reversed(L[1:-1])
    skirt = []
    for z, rx, ry in HK3_SKIRT:
        fn = lambda t: (rx * math.sin(t), HK3_CY + ry * math.cos(t))
        pts = arc_points(fn, 0.0, math.pi, F)
        R = []; L = []
        for (p2, tan), f in zip(pts, F):
            n = Vector((tan[1], -tan[0], 0)).normalized()
            if n.dot(Vector((p2[0], p2[1] - HK3_CY, 0))) < 0:
                n = -n
            p = Vector((p2[0], p2[1], z)) + n * hk3_pleat(f, z)
            if abs(p.x) < 1e-7:
                v = bm.verts.new(p); W[v] = hk3_weights(p); R.append(v); L.append(v)
                continue
            v = bm.verts.new(p); W[v] = hk3_weights(p); R.append(v)
            q = Vector((-p.x, p.y, p.z)); u = bm.verts.new(q); W[u] = hk3_weights(q); L.append(u)
        skirt.append((R, L))
    for (R0, L0), (R1, L1) in zip(skirt, skirt[1:]):
        for A0, A1 in ((R0, R1), (L0, L1)):
            for j in range(nF - 1):
                bm.faces.new((A0[j], A0[j + 1], A1[j + 1], A1[j]))
    R, L = skirt[-1]
    fc, bc = R[0], R[-1]
    seam = []
    for j in range(1, HK3_C + 1):
        t = j / (HK3_C + 1)
        p = bc.co.lerp(fc.co, t); p.z = HK3_SPLIT + 0.006 * math.sin(math.pi * t)
        v = bm.verts.new(p); W[v] = {'pelvis': 0.5, 'thigh_l': 0.25, 'thigh_r': 0.25}; seam.append(v)
    legs = {}
    for side, sg, top_half in (('r', 1, R), ('l', -1, L)):
        top = list(top_half) + seam
        n = len(top)
        rings = [top]
        for z, cx, rxo, rxi, ry in HK3_LEG[1:]:
            def fn(phi, cx=cx, rxo=rxo, rxi=rxi, ry=ry):
                s, c = math.sin(phi), math.cos(phi)
                rx = rxo if s > 0 else rxi
                return (cx + rx * _se(s), HK3_CY + ry * _se(c))
            pts = arc_points(fn, math.radians(-60), math.radians(240), F)
            ring = []
            for (p2, tan), f in zip(pts, F):
                nn = Vector((tan[1], -tan[0], 0)).normalized()
                if nn.dot(Vector((p2[0] - cx, p2[1] - HK3_CY, 0))) < 0:
                    nn = -nn
                p = Vector((p2[0], p2[1], z)) + nn * hk3_pleat(f, z)
                if z == HK3_HEM:
                    p.z -= 0.015 * max(0.0, -(p2[1] - HK3_CY) / ry)
                p.x *= sg
                v = bm.verts.new(p); W[v] = hk3_weights(p, side, cx); ring.append(v)
            for j in range(1, HK3_C + 1):        # inner arc, back-inner -> front-inner
                t = j / (HK3_C + 1)
                phi = math.radians(240 + 60 * t)
                p2 = fn(phi)
                p = Vector((sg * p2[0], p2[1], z))
                v = bm.verts.new(p); W[v] = hk3_weights(p, side, cx); ring.append(v)
            rings.append(ring)
        for r0, r1 in zip(rings, rings[1:]):
            for j in range(n):
                bm.faces.new((r0[j], r0[(j + 1) % n], r1[(j + 1) % n], r1[j]))
        legs[side] = rings
    # inner panel (gusset) between the legs, front (index 0) and back (index nF-1), down to GUSSET_Z
    gus = []
    nrows = 1 + sum(1 for r in HK3_LEG[1:] if r[0] >= GUSSET_Z - 1e-6)
    for idx in (0, nF - 1):
        for i in range(1, nrows):
            a0, b0 = legs['r'][i - 1][idx], legs['l'][i - 1][idx]
            a1, b1 = legs['r'][i][idx], legs['l'][i][idx]
            if a0 is b0:
                gus.append(bm.faces.new((a0, a1, b1)))
            else:
                gus.append(bm.faces.new((a0, a1, b1, b0)))
    bm.verts.index_update(); bm.faces.index_update()
    gset = set(gus)
    for f in bm.faces:
        c = f.calc_center_median()
        if f in gset:
            want = Vector((0, 1 if c.y > HK3_CY else -1, 0))
            if f.normal.dot(want) < 0:
                f.normal_flip()
            continue
        if c.z > HK3_SPLIT + 0.001:
            ax = Vector((0, HK3_CY, c.z))
        else:
            ax = Vector((0.12 if c.x > 0 else -0.12, HK3_CY, c.z))
        if f.normal.dot(c - ax) < 0:
            f.normal_flip()
    wl = [W[v] for v in bm.verts]
    wear = lambda p: smooth01((0.30 - p.z) / 0.22)
    ob = finish2('KN_10_Hakama', bm, wl, ['Ronin_Hakama'], solidify=0.006, wear=wear)
    mark_fold_sharp(ob, F)
    return ob


def mark_fold_sharp(ob, F):
    """mark the fold walls sharp: edges between consecutive section vertices that sit at fold +- EPS"""
    me = ob.data
    attr = me.attributes.get('sharp_edge') or me.attributes.new('sharp_edge', 'BOOLEAN', 'EDGE')
    vals = [False] * len(me.edges)
    # fold-wall edges are the short horizontal edges; mark both long edges of each wall instead: any edge whose two
    # faces meet at more than 50 deg
    bm = bmesh.new(); bm.from_mesh(me); bm.edges.ensure_lookup_table()
    n = 0
    for e in bm.edges:
        if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(50):
            vals[e.index] = True; n += 1
    bm.free()
    attr.data.foreach_set('value', vals)
    me.update()
    return n


# ---------------------------------------------------------------- working previews (not the review set)
SCRATCH = r"D:\Unity\Rl boss game\ArtSource\Ronin2\review\r3_work"


def sheet(path, shots, res=420):
    """render several previews (r2_preview.prev arguments as dicts) and tile them in one PNG"""
    import os
    os.makedirs(SCRATCH, exist_ok=True)
    g = {}
    exec(open(TOOLS + r"\r2_preview.py").read(), g)
    tiles = []
    for i, kw in enumerate(shots):
        p = os.path.join(SCRATCH, '_tile%02d.png' % i)
        kw = dict(kw); kw.setdefault('res', (res, res))
        g['prev'](p, **kw)
        im = bpy.data.images.load(p, check_existing=False)
        a = np.array(im.pixels[:], dtype=np.float32).reshape(im.size[1], im.size[0], 4)
        bpy.data.images.remove(im)
        tiles.append(a)
    h = max(t.shape[0] for t in tiles)
    row = np.concatenate([np.pad(t, ((0, h - t.shape[0]), (0, 0), (0, 0))) for t in tiles], axis=1)
    out = bpy.data.images.new('_sheet', row.shape[1], row.shape[0], alpha=True)
    out.pixels.foreach_set(row.ravel())
    out.filepath_raw = path; out.file_format = 'PNG'; out.save()
    bpy.data.images.remove(out)
    return path


P34 = dict(cam=(4.243, 4.243, 1.0), target=(0, 0, 0.95), lens=60)
FRONT = dict(cam=(0, 5.2, 0.95), target=(0, 0, 0.9), lens=60)


# ---------------------------------------------------------------- hakama weights fitted to the clips (r2 critic defect 1)
# The critic's split (45 % thigh, 35 % pelvis, 20 % calf at the hem) was proposed by eye. Here each leg vertex below the
# crotch gets the mix of {thigh, calf, pelvis} that best matches "cloth hanging straight down from the knee" over a
# set of clip frames (idle squat, quicksteps, walk, run), searched on a 5 % grid and pulled a little towards the
# critic's split (REG). Target per frame: below the knee, the knee's posed position plus the vertex's rest offset from
# the knee, turned only by the pelvis heading (so it hangs vertically); above the knee, the thigh-rigid position on the
# outer half and the mean of pelvis- and thigh-rigid on the inner half; never below the floor (z 0.025).
FIT_POSES = [('Idle_swordRight', 1), ('Katana_StepL', 10), ('Katana_StepR', 10), ('Katana_StepF', 8),
             ('Katana_StepB', 8), ('Walking', 6), ('Walking', 18), ('Run_swordRight', 5), ('Run_swordRight', 13)]
REG = 0.002


def _deform_mats(action, frame):
    g = {}
    exec(open(TOOLS + r"\review_renders.py").read(), g)
    b = g['sample'](action, frame)
    for pb in RIG.pose.bones:
        pb.matrix_basis = b[pb.name]
    bpy.context.view_layer.update()
    mw = RIG.matrix_world
    out = {pb.name: mw @ pb.matrix @ pb.bone.matrix_local.inverted() @ mw.inverted() for pb in RIG.pose.bones}
    knee = {s: mw @ RIG.pose.bones['thigh_' + s].tail for s in 'lr'}
    pel = mw @ RIG.pose.bones['pelvis'].matrix
    return out, knee, pel


def fit_hakama_weights(ob=None, step=0.05):
    ob = ob or bpy.data.objects['KN_10_Hakama']
    saved = {pb.name: pb.matrix_basis.copy() for pb in RIG.pose.bones}
    ad = RIG.animation_data; act = ad.action if ad else None
    poses = [_deform_mats(a, f) for a, f in FIT_POSES]
    for pb in RIG.pose.bones:
        pb.matrix_basis = saved[pb.name]
    if ad:
        ad.action = act
    bpy.context.view_layer.update()
    mw = RIG.matrix_world
    knee_rest = {s: mw @ RIG.data.bones['thigh_' + s].tail_local for s in 'lr'}
    pel_rest = mw @ RIG.data.bones['pelvis'].matrix_local
    me = ob.data
    grid = [(a * step, b * step) for a in range(int(1 / step) + 1) for b in range(int(1 / step) + 1 - a)]
    gw = np.array([(a, b, 1 - a - b) for a, b in grid])          # thigh, calf, pelvis
    res = {}
    for v in me.vertices:
        p = mw @ v.co
        if p.z > HK3_SPLIT - 0.004:
            continue
        s = 'r' if p.x > 0 else 'l'
        bones = ('thigh_' + s, 'calf_' + s, 'pelvis')
        kz = knee_rest[s].z
        o = smooth01((abs(p.x) - 0.12) / 0.08 + 0.5)
        P = []; T = []
        for mats, knee, pel in poses:
            cand = [mats[b] @ p for b in bones]
            thigh_r, calf_r, pel_r = cand
            # pelvis heading only
            f = pel.to_3x3() @ Vector((0, 0, 1)); f0 = pel_rest.to_3x3() @ Vector((0, 0, 1))
            yaw = math.atan2(f.x, f.y) - math.atan2(f0.x, f0.y)
            Ry = Matrix.Rotation(-yaw, 3, 'Z')
            hang = knee[s] + Ry @ (p - knee_rest[s])
            above = lerp(thigh_r, (thigh_r + pel_r) / 2, 1 - o)
            t = smooth01((kz - p.z) / 0.08)
            tgt = above.lerp(hang, t)
            tgt.z = max(tgt.z, 0.025)
            P.append([list(c) for c in cand]); T.append(list(tgt))
        P = np.array(P); T = np.array(T)                      # (poses, 3 bones, 3), (poses, 3)
        D = np.einsum('gb,pbk->gpk', gw, P)                     # (grid, poses, 3)
        cost = ((D - T[None]) ** 2).sum(axis=(1, 2))
        # prior: the critic's split below the knee, the r2-like split above it
        tb = smooth01((kz - p.z) / (kz - HK3_HEM))
        prior = np.array([lerp(1.0, lerp(0.45, 0.6, o), tb), lerp(0.0, lerp(0.2, 0.0, o), tb), lerp(0.0, lerp(0.35, 0.4, o), tb)])
        cost = cost + REG * ((gw - prior) ** 2).sum(axis=1) * len(FIT_POSES)
        res[v.index] = (bones, gw[int(np.argmin(cost))])
    # two smoothing passes over the mesh neighbours (same side)
    nb = {i: [] for i in res}
    for e in me.edges:
        a, b = e.vertices
        if a in res and b in res and res[a][0] == res[b][0]:
            nb[a].append(b); nb[b].append(a)
    w = {i: r[1].copy() for i, r in res.items()}
    for _ in range(2):
        w = {i: (w[i] + sum((w[j] for j in nb[i]), np.zeros(3))) / (1 + len(nb[i])) for i in w}
    for i, (bones, _) in res.items():
        for g in ob.vertex_groups:
            g.remove([i])
        for bn, x in zip(bones, w[i]):
            if x > 0.005:
                g = ob.vertex_groups.get(bn) or ob.vertex_groups.new(name=bn)
                g.add([i], float(x), 'REPLACE')
    # summary by height band
    summ = {}
    for i, (bones, _) in res.items():
        z = round((mw @ me.vertices[i].co).z, 1)
        summ.setdefault(z, []).append(w[i])
    return {str(z): [round(float(x), 2) for x in np.mean(v, axis=0)] for z, v in sorted(summ.items())}


# ---------------------------------------------------------------- head and face (r2 critic defect 4; ref 3)
# Same signed-distance head as r2, with: the nose bridge about 15 % shorter (0.054 -> 0.046 m) and the tip 5 mm
# higher and 4 mm less far forward; the jaw about 6 % wider (0.064 -> 0.068 m half width) and the jaw angle 3 mm further
# out, with a broader, flatter chin (0.027 -> 0.031 m); larger ears set a little further out. The cheek-to-jaw crease
# is removed by extra smoothing of the cheek/jaw area after the ray sampling (soften_cheeks); a first try with wider
# blends (k 0.045) made the cheeks puffy. All (proposed), by eye from ref 3.
HEAD_SHAPE.update(
    nose_a=(0.0, 0.096, 1.789), nose_b=(0.0, 0.108, 1.745), nose_r=(0.0066, 0.009),
    nose_tip=((0.0, 0.106, 1.741), 0.0118), ala=((0.0138, 0.097, 1.736), 0.0096),
    jaw=((0.0, 0.016, 1.712), (0.068, 0.066, 0.042)),
    jaw_angle=((0.055, -0.006, 1.708), (0.011, 0.018, 0.017)),
    chin=((0.0, 0.073, 1.682), (0.031, 0.019, 0.019)),
    ear=((0.081, -0.012, 1.772), (0.012, 0.022, 0.031)),
)
K_FACE = 0.028
_build_head_mesh2_r2 = build_head_mesh2


def build_head_mesh2(n_lon=64):
    """r2 mesh + 6 extra smoothing passes on the cheek and jaw sides only (not the ears, eyes, nose or lips)"""
    bm = _build_head_mesh2_r2(n_lon)
    sel = [v for v in bm.verts if 0.032 < abs(v.co.x) and 1.685 < v.co.z < 1.772 and -0.03 < v.co.y < 0.085
           and not (abs(v.co.x) > 0.064 and v.co.y < 0.01)]
    for _ in range(6):
        bmesh.ops.smooth_vert(bm, verts=sel, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    return bm


def head_sdf(p):
    S = HEAD_SHAPE
    d = _ell(p, *S['cranium'])
    d = _smin(d, _ell(p, *S['face']), K_FACE)
    d = _smin(d, _ell(p, *S['jaw']), K_FACE)
    d = _smin(d, _ell(p, *S['chin']), 0.022)
    for sg in (1, -1):
        c, r = S['cheek']; d = _smin(d, _ell(p, (sg * c[0], c[1], c[2]), r), K_FACE)
        c, r = S['jaw_angle']; d = _smin(d, _ell(p, (sg * c[0], c[1], c[2]), r), K_FACE)
    for sg in (1, -1):
        c, r = S['ear']; d = _smin(d, _ell(p, (sg * c[0], c[1], c[2]), r), 0.006)
    (bx, by, bz), br = S['brow']
    d = _smin(d, _cap(p, (-bx, by, bz), (bx, by, bz), br), 0.02)
    for sg in (1, -1):
        c, r = S['socket']; d = _smax(d, -_ell(p, (sg * c[0], c[1], c[2]), r), 0.008)
    for sg in (1, -1):
        c, r = S['eye']; d = _smin(d, np.linalg.norm(p - np.array((sg * c[0], c[1], c[2])), axis=-1) - r, 0.004)
    d = _smin(d, _cap(p, S['nose_a'], S['nose_b'], S['nose_r']), 0.012)
    c, r = S['nose_tip']; d = _smin(d, np.linalg.norm(p - np.array(c), axis=-1) - r, 0.008)
    for sg in (1, -1):
        c, r = S['ala']; d = _smin(d, np.linalg.norm(p - np.array((sg * c[0], c[1], c[2])), axis=-1) - r, 0.006)
    d = _smin(d, _ell(p, *S['lip_u']), 0.008)
    d = _smin(d, _ell(p, *S['lip_l']), 0.008)
    d = _smax(d, -_ell(p, *S['mouth']), 0.002)
    return d


# ---------------------------------------------------------------- hair (r2 critic defect 4, minor 6; ref 3)
# Cap: thin (1.5 mm) under the headband so the band lies on the head (r2: 8-14 mm of hair under it, so it stood off like
# a hat brim), 6-8 mm above it. On top of the cap, 26 flat strand clumps (KN_01_HairClumps) run from just above the band
# (front and sides) or from the nape (back) to the bun, so the hair reads as combed locks, not a smooth helmet.
# Bun: two coils and a wrapped base, no loose spiky ends. Temple strands start under the band's lower edge.
HAIRLINE[:] = [(0, 1.862), (30, 1.857), (45, 1.842), (60, 1.818), (70, 1.786), (80, 1.786), (90, 1.81), (110, 1.815),
               (125, 1.76), (150, 1.70), (180, 1.685)]


def band_low(p):
    th = math.atan2(p.x, p.y)
    return lerp(HB_Z_BACK, HB_Z_FRONT, 0.5 + 0.5 * math.cos(th))


def hair_offset(p):
    above = p.z - hairline_z(p)
    top = band_low(p) + HB_W
    base = 0.0012 + 0.0014 * smooth01(above / 0.01) + 0.0048 * smooth01((p.z - top) / 0.025)
    A = (BUN_C - HEAD_C2).normalized()
    v = p - HEAD_C2; v = v - A * v.dot(A)
    if v.length < 1e-6:
        return base
    ref = A.cross(Vector((1, 0, 0))).normalized()
    psi = math.atan2(v.normalized().dot(A.cross(ref)), v.normalized().dot(ref))
    return base + 0.0012 * (0.5 + 0.5 * math.cos(psi * 26)) * smooth01((p.z - top) / 0.02)


def build_bun(bm):
    """two coils and a gathered base; no loose ends (critic r2: spikes)"""
    lobes = [((0.0, 0.0, 0.012), (0.034, 0.03, 0.024), 0, -25), ((0.006, -0.004, 0.028), (0.026, 0.023, 0.018), 35, -15)]
    for (dx, dy, dz), (rx, ry, rz), rz_, rx_ in lobes:
        m = (Matrix.Translation(BUN_C + Vector((dx, dy, dz))) @ Matrix.Rotation(math.radians(rz_), 4, 'Z') @
             Matrix.Rotation(math.radians(rx_), 4, 'X') @ Matrix.Diagonal((rx, ry, rz, 1)))
        bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0, matrix=m)
    base = Matrix.Translation(BUN_C + Vector((0, 0.01, -0.012))) @ Matrix.Rotation(math.radians(-25), 4, 'X') @ \
        Matrix.Diagonal((0.03, 0.028, 0.014, 1))
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0, matrix=base)


def bun_coil(bm):
    """one flat lock wound once round the bun (reads as twisted hair, not a ball)"""
    A = (BUN_C - HEAD_C2).normalized()
    u = A.cross(Vector((1, 0, 0))).normalized(); w = A.cross(u)
    pts = []
    for i in range(15):
        a = 2 * math.pi * 1.1 * i / 14
        r = 0.031 - 0.012 * i / 14
        pts.append(BUN_C + A * (0.004 + 0.022 * i / 14) + u * (r * math.cos(a)) + w * (r * math.sin(a)))
    ws = [0.018 * (1 - 0.5 * i / 14) for i in range(15)]
    lens_tube(bm, pts, ws, [0.007] * 15, lambda p, i: (p - (BUN_C + A * 0.012)).normalized(), sides=6, tip=True,
              root_cap=True)


N_CLUMPS = 26


def build_clumps(cap_bvh):
    """two layers: 26 clumps all round, then 12 wider, higher clumps over the top and front, offset by half a
    step and jittered (fixed seed), so the surface is uneven like combed locks rather than regular ribs"""
    import random
    rnd = random.Random(7)
    bm = bmesh.new()
    tgt = BUN_C + Vector((0, 0.012, -0.01))
    jobs = [(math.radians(-170 + 340 * (i + 0.5) / N_CLUMPS) + 0.05 * math.sin(i * 2.3), 1.0, 0.0) for i in range(N_CLUMPS)]
    jobs += [(math.radians(-100 + 200 * (i + 0.5) / 12) + rnd.uniform(-0.06, 0.06), rnd.uniform(1.15, 1.45),
              rnd.uniform(0.0025, 0.004)) for i in range(12)]
    for i, (th, wscale, extra) in enumerate(jobs):
        d = Vector((math.sin(th), math.cos(th), 0))
        if abs(math.degrees(th)) < 125:
            z0 = band_low(Vector((d.x, d.y, 0))) + HB_W + 0.006
        else:
            z0 = 1.71
        c = Vector((0, -0.012, z0))
        h = cap_bvh.ray_cast(c + d * 0.2, -d, 0.2)
        if h[0] is None:
            continue
        start = h[0]
        a0 = (start - HEAD_C2).normalized(); a1 = (tgt - HEAD_C2).normalized()
        pts = []
        n = 10
        for k in range(n):
            t = k / (n - 1)
            dirv = a0.slerp(a1, t) if a0.dot(a1) > -0.99 else a0
            q = HEAD_C2 + dirv * 0.2
            hit = cap_bvh.ray_cast(q, -dirv, 0.2)
            base = hit[0] if hit[0] is not None else cap_bvh.find_nearest(q)[0]
            nrm = (base - HEAD_C2).normalized()
            lift = 0.0028 + (0.0018 + extra) * math.sin(math.pi * t) + 0.0012 * math.sin(i * 1.7 + t * 5)
            pts.append(base + nrm * lift)
        w0 = (0.024 + 0.006 * math.sin(i * 3.1)) * wscale
        ws = [w0 * (0.55 + 0.45 * math.sin(math.pi * min(1, 0.15 + k / (n - 1) * 0.85))) * (1 - 0.45 * k / (n - 1))
              for k in range(n)]
        th_ = [0.0055 * (0.6 + 0.4 * math.sin(math.pi * min(1, 0.15 + k / (n - 1)))) for k in range(n)]
        lens_tube(bm, pts, ws, th_, lambda p, k: (p - HEAD_C2).normalized(), sides=6, tip=True, root_cap=True)
    bun_coil(bm)
    return bm


STRANDS = {   # r3: rooted under the band's lower edge, so they never cross the band
    'temple_r1': ([(0.072, 0.05, 1.806), (0.08, 0.052, 1.785), (0.082, 0.046, 1.762), (0.08, 0.042, 1.745)], 0.006),
    'temple_l1': ([(-0.072, 0.05, 1.806), (-0.081, 0.051, 1.783), (-0.083, 0.045, 1.76), (-0.081, 0.04, 1.742)], 0.006),
    'temple_l2': ([(-0.078, 0.036, 1.80), (-0.086, 0.036, 1.778), (-0.087, 0.03, 1.758)], 0.005),
}
# r3 iteration: in the working renders the thin temple strands still read as dark slashes across the cheek (like a
# scar, which the brief rules out), so they are left out; the hair edge in front of the ears does the job.
STRANDS = {}


def build_hair3():
    for nme in ('KN_01_Hair', 'KN_01_HairStrands', 'KN_01_HairClumps'):
        o = bpy.data.objects.get(nme)
        if o:
            me = o.data; bpy.data.objects.remove(o, do_unlink=True)
            if me.users == 0:
                bpy.data.meshes.remove(me)
    bm = build_hair_cap()
    build_bun(bm)
    cap_bvh = BVHTree.FromBMesh(bm)
    ob = finish2('KN_01_Hair', bm, [{'Head': 1.0} for _ in bm.verts], ['Ronin_Hair'])
    cb = build_clumps(cap_bvh)
    cl = finish2('KN_01_HairClumps', cb, [{'Head': 1.0} for _ in cb.verts], ['Ronin_Hair'])
    if not STRANDS:
        return ob, cl, None
    head = bpy.data.objects['KN_14_Head']
    mw = RIG.matrix_world
    bvh = BVHTree.FromPolygons([mw @ v.co for v in head.data.vertices], [list(p.vertices) for p in head.data.polygons])
    bm = bmesh.new()
    build_strands(bm, bvh)
    st = finish2('KN_01_HairStrands', bm, [{'Head': 1.0} for _ in bm.verts], ['Ronin_Hair'])
    st.visible_shadow = False
    return ob, cl, st


def build_face_r3():
    """head, overlay (kept for the face paint projection), hair, headband: in this order"""
    build_head2()
    build_facetex2()
    build_hair3()
    build_headband3()
    hide = bpy.data.objects.get('KN_13_FaceTex')
    return {n: sum(len(p.vertices) - 2 for p in bpy.data.objects[n].data.polygons)
            for n in ('KN_14_Head', 'KN_01_Hair', 'KN_01_HairClumps', 'KN_03_Hachimaki') if n in bpy.data.objects}


# ---------------------------------------------------------------- triangle budget
# The torso, legs and upper arms of KN_00_Base were already deleted in r1/r2 (the body under the clothes is gone; only
# the two hands remain: 9,782 tris). r3 frees triangles by reducing the hands with a Collapse decimate (ratio 0.4,
# proposed), which keeps the finger shapes at the review and game distances: 9,782 -> 3,912 tris.
def decimate_hands(ratio=0.4):
    o = bpy.data.objects['KN_00_Base']
    t0 = sum(len(p.vertices) - 2 for p in o.data.polygons)
    md = o.modifiers.new('Dec', 'DECIMATE'); md.ratio = ratio; md.use_collapse_triangulate = False
    with bpy.context.temp_override(object=o, active_object=o):
        bpy.ops.object.modifier_move_to_index(modifier='Dec', index=0)
        bpy.ops.object.modifier_apply(modifier='Dec')
    return t0, sum(len(p.vertices) - 2 for p in o.data.polygons)


def step_save(path=r"D:\Unity\Rl boss game\ArtSource\Ronin2\Ronin2_r3.blend"):
    bpy.ops.wm.save_as_mainfile(filepath=path)
    return path


# ---------------------------------------------------------------- build and sleeves (r1 critic 10, 11; r2 critic list 4)
# Sleeves: another 8 cm shorter (cuff end 0.48 -> 0.40 m along the T-pose arm; ref 2: rolled to mid upper arm), with a
# rolled cuff (a 3 cm band that stands 0.8-0.9 cm proud of the sleeve), less bell at the end, and 8 % more width over
# the deltoid (rows 0.17-0.29 m). Arms: one skin tube from inside the sleeve (0.36 m) to the wrist: upper arm/biceps
# where the shorter sleeve now shows it, forearm 15 % thicker than r2 (rows up to 0.64 m, fading to 5 % at the wrist),
# off-white wrist wrap as before. All (proposed), by eye from ref 2.
SLEEVE3 = [(0.115, 0.098, 0.084, 0.0), (0.17, 0.094 * 1.08, 0.083 * 1.08, 0.004), (0.23, 0.090 * 1.08, 0.081 * 1.08, 0.01),
           (0.29, 0.086 * 1.05, 0.078 * 1.05, 0.012), (0.335, 0.079, 0.073, 0.008), (0.36, 0.074, 0.069, 0.004),
           (0.368, 0.080, 0.075, 0.0), (0.38, 0.083, 0.078, 0.0), (0.395, 0.082, 0.077, 0.0), (0.402, 0.073, 0.068, 0.0)]
ARM3 = [   # x, half-depth (y), half-height (z)
    (0.36, 0.049, 0.052), (0.40, 0.050, 0.054), (0.44, 0.048, 0.051), (0.48, 0.047, 0.048), (0.50, 0.046 * 1.15, 0.042 * 1.15),
    (0.58, 0.045 * 1.15, 0.040 * 1.15), (0.64, 0.042 * 1.15, 0.036 * 1.15), (0.70, 0.039 * 1.1, 0.032 * 1.1),
    (0.75, 0.037 * 1.06, 0.029 * 1.06), (0.79, 0.036 * 1.05, 0.028 * 1.05)]
WRAP3 = 0.655


def build_sleeves3():
    global SLEEVE
    SLEEVE = SLEEVE3
    out = []
    for sd in ('r', 'l'):
        ob = build_sleeve(sd)
        palette_to_final(ob)
        out.append(ob)
    return out


def arm_weights(x, sd):
    ua, la, hd = 'upperarm_' + sd, 'lowerarm_' + sd, 'hand_' + sd
    if x > 0.765:
        return {la: 0.5, hd: 0.5}
    a = smooth01((x - 0.45) / 0.08)
    return {ua: 1 - a, la: a}


def build_arm3(sd, n=16):
    sg = 1 if sd == 'r' else -1
    name = 'KN_08_Forearm' + sd.upper()
    old = bpy.data.objects.get(name)
    if old:
        me = old.data; bpy.data.objects.remove(old, do_unlink=True)
        if me.users == 0:
            bpy.data.meshes.remove(me)
    rows = []
    for x, ry, rz in ARM3:
        rows.append((x, ry, rz, False))
        if abs(x - 0.64) < 1e-6:
            rows.append((WRAP3, ry * 0.985, rz * 0.985, False))
            rows.append((WRAP3 + 0.004, ry * 0.985 + 0.004, rz * 0.985 + 0.004, True))
    rows.sort()
    bm = bmesh.new(); W = []; rings = []
    for x, ry, rz, _ in rows:
        if x > WRAP3 + 0.003:
            ry, rz = ry + 0.004, rz + 0.004
        ring = []
        for k in range(n):
            a = 2 * math.pi * k / n
            # biceps on the front-top of the upper arm, a little flatter underneath
            bul = 1.0 + (0.06 * max(0.0, math.sin(a)) if x < 0.47 else 0.0)
            ring.append(bm.verts.new(Vector((sg * x, -0.072 + ry * math.cos(a), 1.527 + rz * math.sin(a) * bul))))
            W.append(arm_weights(x, sd))
        rings.append((ring, x))
    fm = []
    for (r0, x0), (r1, x1) in zip(rings, rings[1:]):
        for k in range(n):
            bm.faces.new((r0[k], r0[(k + 1) % n], r1[(k + 1) % n], r1[k]))
            fm.append(1 if x0 >= WRAP3 - 1e-4 else 0)
    bm.faces.new(list(reversed(rings[0][0]))); fm.append(0)
    bm.faces.new(rings[-1][0]); fm.append(1)
    for f in bm.faces:
        c = f.calc_center_median()
        if len(f.verts) == 4 and f.normal.dot(c - Vector((c.x, -0.072, 1.527))) < 0:
            f.normal_flip()
    bm.faces.index_update()
    return finish2(name, bm, W, ['Skin', 'Ronin_Cloth'], face_mat=fm)


def build_arms_r3():
    out = build_sleeves3()
    out += [build_arm3('r'), build_arm3('l')]
    return {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in out}


# r3 iteration (r1 critic 9, the lump behind the shoulder in the heavy hit): the sleeve top near the root followed the
# upper arm up to 65 % at 0.17 m, so a raised arm lifted the deltoid cloth above the shoulder line. Now the clavicle
# keeps 50 % at 0.17 m and 20 % at 0.25 m (proposed), and the upper half of the two root rows follows the spine more.
def sleeve_weights(x, sd):
    cl, ua, la, sp = 'clavicle_' + sd, 'upperarm_' + sd, 'lowerarm_' + sd, 'spine_03'
    if x < 0.17:
        a = smooth01((x - 0.115) / 0.055)
        return {sp: 0.45 * (1 - a), cl: 0.55 * (1 - a) + 0.5 * a, ua: 0.5 * a}
    if x < 0.27:
        a = smooth01((x - 0.17) / 0.10)
        return {cl: 0.5 - 0.3 * a, ua: 0.5 + 0.3 * a}
    if x < 0.33:
        a = smooth01((x - 0.27) / 0.06)
        return {cl: 0.2 * (1 - a), ua: 0.8 + 0.2 * a}
    return {ua: 1.0}
# r3 iteration: the far sleeve still rose as a red bulb beside the head in the heavy hit; the half-height of the top
# rows goes back to the r2 values; the 8 % stays on the front-to-back depth only (so "deltoid +8 %" is partial).
SLEEVE3 = [(0.115, 0.098, 0.084, 0.0), (0.17, 0.094, 0.083 * 1.08, 0.004), (0.23, 0.090, 0.081 * 1.08, 0.01),
           (0.29, 0.086, 0.078 * 1.05, 0.012), (0.335, 0.079, 0.073, 0.008), (0.36, 0.074, 0.069, 0.004),
           (0.368, 0.080, 0.075, 0.0), (0.38, 0.083, 0.078, 0.0), (0.395, 0.082, 0.077, 0.0), (0.402, 0.073, 0.068, 0.0)]


# ---------------------------------------------------------------- saya (r2 critic: vertical stick in StepL, 16)
# Measured in r3 before the change: idle 30 deg below horizontal, StepL f10 36 deg, pointing 54 deg out from straight
# back (world), so from the 3/4 review camera it is foreshortened and its screen angle is about 75 deg (reads vertical).
# r3: 10 deg out from the pelvis' straight back and 28 deg below horizontal in the idle (ref 2 side view: back and a
# little down; proposed). The hakama now hangs as a closed skirt, so the tip no longer shows between the legs.
SAYA_PITCH, SAYA_YAW = 28.0, 10.0


def fix_saya_r3():
    g = {}
    exec(open(TOOLS + r"\review_renders.py").read(), g)
    z = fix_saya_idle(g['set_pose'], g['pose_table']()['idle'])
    s = bpy.data.objects['Saya']
    cam_r = Vector((0.7071, -0.7071, 0))
    out = {}
    pt = g['pose_table']()
    for k in ('idle', 'stepL'):
        g['set_pose'](*pt[k])
        d = (s.matrix_world.to_3x3() @ Vector((0, 0, 1))).normalized()
        out[k] = {'below_horizontal': round(math.degrees(math.asin(-d.z)), 1),
                  'screen_angle_34cam': round(math.degrees(math.atan2(-d.z, abs(d.dot(cam_r)))), 1)}
    for pb in RIG.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    bpy.context.view_layer.update()
    return out
# r3 iteration: measured screen angle in the 3/4 review camera for yaw +10/0/-10/-20/-30 deg (+ = outward): idle
# 70.7/56.4/46.1/39.2/34.5 deg; StepL f10 68.2/55/44.8/37.3/31.8 deg. -10 (the tip 10 deg in towards the back centre,
# still 0.7 m behind the hips) is the smallest turn that brings it under 45 deg in StepL (proposed).
SAYA_YAW = -10.0


# r3 fix: lens_tube builds its rings without a fixed winding, so about half of the clump faces pointed into the head
# (found by the AO bake; Unity culls back faces, so they would have been invisible in game). Each clump is a closed
# tube (tip + root cap), so recalculating the normals per piece makes them all point out.
_build_clumps_raw = build_clumps


def build_clumps(cap_bvh):
    bm = _build_clumps_raw(cap_bvh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def fix_clump_normals():
    o = bpy.data.objects['KN_01_HairClumps']
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(o.data); bm.free(); o.data.update()
    c = Vector((0, -0.01, 1.80)); mw = RIG.matrix_world
    return sum(1 for p in o.data.polygons if (mw.to_3x3() @ p.normal).dot((mw @ p.center) - c) > 0), len(o.data.polygons)


# r3 fix: the mirrored (left) sleeve and arm come out of build_sleeve/build_arm3 with every face pointing inwards
# (signed volume negative; r2's left sleeve had the same). Both are closed or capped tubes, so recalculating is safe.
def fix_left_normals():
    out = {}
    for n in ('KN_07_SleeveL', 'KN_08_ForearmL'):
        o = bpy.data.objects[n]
        bm = bmesh.new(); bm.from_mesh(o.data)
        v0 = bm.calc_volume(signed=True)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if bm.calc_volume(signed=True) < 0:
            bmesh.ops.reverse_faces(bm, faces=bm.faces)
        v1 = bm.calc_volume(signed=True)
        bm.to_mesh(o.data); bm.free(); o.data.update()
        out[n] = (round(v0 * 1e6, 1), round(v1 * 1e6, 1))
    return out


# r3 iteration: in the idle stance (hips turned about 30 deg) the inner front of one hakama leg passed through the
# other (a jagged dark patch in 13). Vertices near the centre line now share their leg weights with the other leg:
# at x = 0 half of each thigh/calf weight moves to the opposite bone, fading out by |x| = 0.07 m (proposed), so the two
# inner edges move together like one front panel.
def share_centre_weights(width=0.07):
    ob = bpy.data.objects['KN_10_Hakama']
    me = ob.data; mw = RIG.matrix_world
    gi = {g.name: g.index for g in ob.vertex_groups}
    for n in ('thigh_l', 'thigh_r', 'calf_l', 'calf_r', 'pelvis'):
        if n not in gi:
            gi[n] = ob.vertex_groups.new(name=n).index
    groups = {g.index: g for g in ob.vertex_groups}
    other = {'thigh_l': 'thigh_r', 'thigh_r': 'thigh_l', 'calf_l': 'calf_r', 'calf_r': 'calf_l'}
    n_changed = 0
    for v in me.vertices:
        p = mw @ v.co
        if p.z > HK3_SPLIT - 0.004 or abs(p.x) > width:
            continue
        s = 0.5 * (1 - smooth01(abs(p.x) / width))
        w = {groups[e.group].name: e.weight for e in v.groups}
        new = dict(w)
        for a, b in other.items():
            if a in w:
                moved = w[a] * s
                new[a] = new.get(a, 0) + 0 - moved
                new[b] = new.get(b, 0) + moved
        for name, x in new.items():
            if x > 0.002:
                ob.vertex_groups[name].add([v.index], x, 'REPLACE')
            elif name in w:
                ob.vertex_groups[name].remove([v.index])
        n_changed += 1
    return n_changed
# r3 final: -10 deg made the saya point at the game camera (screen angle 67 deg in 08). Screen angles (3/4 review
# camera, game camera) measured for idle / StepL f10: yaw -10: 46/67, 44/73; yaw 0 pitch 28: 56/57, 55/63;
# yaw 0 pitch 24: 51/54, 51/60; yaw +5 pitch 20: 53/45, 54/52. Chosen: straight back of the hips (yaw 0, as in
# ref 2's side view) and 24 deg below horizontal in the idle (27 deg in StepL), (proposed).
SAYA_PITCH, SAYA_YAW = 24.0, 0.0
