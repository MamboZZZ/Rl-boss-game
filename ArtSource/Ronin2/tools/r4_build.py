# Round 4 (art loop, 2026-12-15): changes to the ronin in Ronin2_r4.blend (saved from Ronin2_r3.blend).
#   ns = {}; exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\r4_build.py").read(), ns)
# Executes r3_build.py first (which executes r2_build.py); later definitions override earlier ones.
# Same conventions: rest-pose WORLD coordinates in metres, the ronin faces +Y, his right hand is on +X, floor z = 0.
# Every value marked (proposed) has no published source; the student decides.
import bpy, bmesh, math, os
import numpy as np
from mathutils import Vector, Matrix

TOOLS = r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools"
exec(open(TOOLS + r"\r3_build.py").read())
SCRATCH = r"D:\Unity\Rl boss game\ArtSource\Ronin2\review\r4_work"
R4_FILE = r"D:\Unity\Rl boss game\ArtSource\Ronin2\Ronin2_r4.blend"


def step_save(path=R4_FILE):
    bpy.ops.wm.save_as_mainfile(filepath=path)
    return path


# ---------------------------------------------------------------- working previews
def grid(path, poses, cams, res=360):
    """render every (pose, camera) pair with r2_preview.prev and tile them: one row per pose"""
    os.makedirs(SCRATCH, exist_ok=True)
    g = {}
    exec(open(TOOLS + r"\r2_preview.py").read(), g)
    rows = []
    for pi, pose in enumerate(poses):
        tiles = []
        for ci, cam in enumerate(cams):
            p = os.path.join(SCRATCH, '_t%02d_%02d.png' % (pi, ci))
            kw = dict(cam); kw['pose'] = pose; kw.setdefault('res', (res, res))
            g['prev'](p, **kw)
            im = bpy.data.images.load(p, check_existing=False)
            a = np.array(im.pixels[:], dtype=np.float32).reshape(im.size[1], im.size[0], 4)
            bpy.data.images.remove(im)
            tiles.append(a)
        rows.append(np.concatenate(tiles, axis=1))
    img = np.concatenate(rows[::-1], axis=0)
    out = bpy.data.images.new('_grid', img.shape[1], img.shape[0], alpha=True)
    out.pixels.foreach_set(img.ravel())
    out.filepath_raw = path; out.file_format = 'PNG'; out.save()
    bpy.data.images.remove(out)
    return path


LOW_FRONT = dict(cam=(0, 4.2, 0.7), target=(0, 0, 0.55), lens=50)
LOW_34 = dict(cam=(3.0, 3.0, 0.8), target=(0, 0, 0.55), lens=50)
LOW_SIDE = dict(cam=(4.2, 0, 0.7), target=(0, 0, 0.55), lens=50)
POSE34 = dict(cam=(4.243, 4.243, 1.0), target=(0, 0, 0.95), lens=60)
GAME = dict(cam=(0.9, -5 * math.cos(math.radians(20)), 2.0 + 5 * math.sin(math.radians(20))),
            target=(0.45, 2.5, 2.0), lens=31.2)     # review_renders 'game' camera (fov 60 vertical ~ 31 mm on 36 mm sensor, square crop)

# ---------------------------------------------------------------- 1. hakama rig (r3 critic N1)
# r3 fitted each leg vertex to "hang straight down from the knee, turned only by the pelvis heading", with a strong pull
# to the pelvis. In the clips the knees go out and forward of the ankles (idle: right knee 0.17 m outside its ankle,
# left knee 0.16 m in front of its ankle), so a tube that hangs straight down from the knee leaves the foot at or past
# its side wall, and the pelvis share closes the two legs into one bell.
# r4 target per pose: below the knee, the tube axis runs from the knee to a hem centre placed BETA of the way from the
# knee to the ankle (horizontal), at the hem height above the floor; the cross-section offset is turned by the pelvis
# heading. So each leg falls fairly straight from its knee and its hem sits over its own foot, as in ref 4.
# Above the knee the r3 target is kept (thigh-rigid on the outer half, mean of thigh and pelvis on the inner half).
BETA = 0.7              # (proposed) hem centre 70 % of the way from the knee to the ankle, by eye from ref 4
FIT4_POSES = [('Idle_swordRight', 1), ('Idle_swordRight', 13), ('Idle_swordRight', 26), ('Idle_swordRight', 38),
              ('Katana_StepL', 5), ('Katana_StepL', 10), ('Katana_StepR', 5), ('Katana_StepR', 10),
              ('Katana_StepF', 4), ('Katana_StepF', 8), ('Katana_StepB', 4), ('Katana_StepB', 8),
              ('Walking', 6), ('Walking', 18), ('Run_swordRight', 5), ('Run_swordRight', 13)]
PRIOR4 = (0.50, 0.15, 0.35)     # critic r3 at the hem: thigh / calf / pelvis (proposed by eye)
REG4 = 0.0015


def _leg_rows():
    """rest tube centre (x for the right side, y) by height, from HK3_LEG"""
    zs = [r[0] for r in HK3_LEG][::-1]
    xs = [r[1] for r in HK3_LEG][::-1]
    return zs, xs


def _tube_centre(z, sg):
    zs, xs = _leg_rows()
    return Vector((sg * float(np.interp(z, zs, xs)), HK3_CY, z))


def _deform4(action, frame):
    g = {}
    exec(open(TOOLS + r"\review_renders.py").read(), g)
    b = g['sample'](action, frame)
    for pb in RIG.pose.bones:
        pb.matrix_basis = b[pb.name]
    bpy.context.view_layer.update()
    mw = RIG.matrix_world
    mats = {pb.name: mw @ pb.matrix @ pb.bone.matrix_local.inverted() @ mw.inverted() for pb in RIG.pose.bones}
    knee = {s: mw @ RIG.pose.bones['calf_' + s].head for s in 'lr'}
    ankle = {s: mw @ RIG.pose.bones['foot_' + s].head for s in 'lr'}
    pel = mw @ RIG.pose.bones['pelvis'].matrix
    return mats, knee, ankle, pel


def leg_side_map(ob):
    """r4 fix: which leg tube each vertex below the crotch belongs to, from the build order (build_hakama3 makes all
    right-leg rings, then all left-leg rings, so the two halves of the sorted index list are the two legs). r3 used the
    sign of x, but the knife-pleat offset pushes the front-inner corner of every ring 1.5 cm across the centre line, so
    one vertex per ring got the OTHER leg's bones: in a stance its faces stretched across the gap between the legs and
    closed the two legs into one bell (r3 critic N1)."""
    mw = ob.matrix_world
    idx = sorted(v.index for v in ob.data.vertices if (mw @ v.co).z < HK3_SPLIT - 0.004)
    h = len(idx) // 2
    a, b = idx[:h], idx[h:]
    if sum((mw @ ob.data.vertices[i].co).x for i in a) < 0:
        a, b = b, a
    return {**{i: 'r' for i in a}, **{i: 'l' for i in b}}


def fit_hakama_weights4(step=0.05, beta=BETA, reg=REG4, poses_list=None):
    ob = bpy.data.objects['KN_10_Hakama']
    sides = leg_side_map(ob)
    saved = {pb.name: pb.matrix_basis.copy() for pb in RIG.pose.bones}
    ad = RIG.animation_data; act = ad.action if ad else None
    poses = [_deform4(a, f) for a, f in (poses_list or FIT4_POSES)]
    for pb in RIG.pose.bones:
        pb.matrix_basis = saved[pb.name]
    if ad:
        ad.action = act
    bpy.context.view_layer.update()
    mw = RIG.matrix_world
    knee0 = {s: mw @ RIG.data.bones['calf_' + s].head_local for s in 'lr'}
    pel0 = mw @ RIG.data.bones['pelvis'].matrix_local
    f0 = pel0.to_3x3() @ Vector((0, 0, 1))
    me = ob.data
    grid_w = [(a * step, b * step) for a in range(int(1 / step) + 1) for b in range(int(1 / step) + 1 - a)]
    gw = np.array([(a, b, 1 - a - b) for a, b in grid_w])
    kz = knee0['r'].z
    res = {}
    for v in me.vertices:
        p = mw @ v.co
        if p.z > HK3_SPLIT - 0.004:
            continue
        s = sides[v.index]; sg = 1 if s == 'r' else -1
        bones = ('thigh_' + s, 'calf_' + s, 'pelvis')
        o_in = smooth01((sg * p.x - 0.12) / 0.08 + 0.5)
        # rest axis below the knee: tube centre line; offset of this vertex from it
        c_rest = _tube_centre(p.z, sg)
        off = p - c_rest
        knee_c0 = _tube_centre(kz, sg); hem_c0 = _tube_centre(HK3_HEM, sg)
        t_k = max(0.0, min(1.0, (kz - p.z) / (kz - HK3_HEM)))
        P = []; T = []
        for mats, knee, ankle, pel in poses:
            cand = [mats[b] @ p for b in bones]
            thigh_r, calf_r, pel_r = cand
            f = pel.to_3x3() @ Vector((0, 0, 1))
            yaw = math.atan2(f.x, f.y) - math.atan2(f0.x, f0.y)
            Ry = Matrix.Rotation(-yaw, 3, 'Z')
            kc = knee[s] + Ry @ (knee_c0 - knee0[s])
            hc = knee[s].lerp(ankle[s], beta)
            hc.z = max(0.03, ankle[s].z - (0.104 - HK3_HEM))
            ax = kc.lerp(hc, t_k)
            hang = ax + Ry @ Vector((off.x, off.y, 0))
            above = lerp(thigh_r, (thigh_r + pel_r) / 2, 1 - o_in)
            t = smooth01((kz - p.z) / 0.08)
            tgt = above.lerp(hang, t)
            tgt.z = max(tgt.z, 0.02)
            P.append([list(c) for c in cand]); T.append(list(tgt))
        P = np.array(P); T = np.array(T)
        D = np.einsum('gb,pbk->gpk', gw, P)
        cost = ((D - T[None]) ** 2).sum(axis=(1, 2))
        tb = smooth01((kz - p.z) / (kz - HK3_HEM))
        prior = np.array([lerp(1.0, PRIOR4[0], tb), lerp(0.0, PRIOR4[1], tb), lerp(0.0, PRIOR4[2], tb)])
        cost = cost + reg * ((gw - prior) ** 2).sum(axis=1) * len(poses)
        res[v.index] = (bones, gw[int(np.argmin(cost))])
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
    summ = {}
    for i, (bones, _) in res.items():
        z = round((mw @ me.vertices[i].co).z, 1)
        summ.setdefault(z, []).append(w[i])
    return {str(z): [round(float(x), 2) for x in np.mean(v, axis=0)] for z, v in sorted(summ.items())}


# ---------------------------------------------------------------- 3. face, hair and headband (r3 critic list 3, N6)
# Same signed-distance head; eyes, brows and mouth stay where they are (the painted face.png is aligned to them).
#  * nose: bridge flatter and shorter, tip lifted 6 mm (1.741 -> 1.747) and 3 mm less far forward, wider alae
#    (East Asian nose, ref 3): root-to-tip 0.048 -> 0.041 m (about 15 % shorter);
#  * cheeks: larger, more lateral cheek masses with a wider blend, so the front turns into the side in a round curve;
#  * jaw: half width 0.068 -> 0.074 m (+9 %), jaw angle 7 mm further out and 6 mm lower, chin 0.031 -> 0.036 m wide
#    and flatter in front (squarer);
#  * ears: 2 mm thinner, 3 mm lower (top 1.803 -> 1.797) and 2 mm closer to the head, so they sit under the lowered band.
# All (proposed), by eye from ref 3.
HEAD_SHAPE.update(
    face=((0.0, 0.032, 1.752), (0.067, 0.07, 0.082)),
    nose_a=(0.0, 0.093, 1.789), nose_b=(0.0, 0.104, 1.752), nose_r=(0.0062, 0.0088),
    nose_tip=((0.0, 0.103, 1.747), 0.0115), ala=((0.0152, 0.094, 1.742), 0.0098),
    cheek=((0.054, 0.05, 1.757), (0.028, 0.027, 0.022)),
    jaw=((0.0, 0.016, 1.71), (0.074, 0.066, 0.044)),
    jaw_angle=((0.062, -0.004, 1.702), (0.014, 0.02, 0.02)),
    chin=((0.0, 0.072, 1.683), (0.036, 0.019, 0.02)),
    ear=((0.079, -0.012, 1.769), (0.010, 0.021, 0.028)),
)
K_FACE = 0.034          # r3 0.028: wider blend between face, cheek and jaw masses (rounder turn, no crease)
NOSTRIL_Z = 1.7335      # nostril shade in face.png follows the lifted nose (r2: 1.7255)

# headband: about 25 % narrower (4.5 -> 3.4 cm) and lower (lower edge 6 mm lower at the front, 4 mm at the back), so
# the hair shows over its top edge as in ref 3 (proposed)
HB_W = 0.034
HB_Z_FRONT, HB_Z_BACK = 1.818, 1.788

# hair: a smooth cap (r3's 26 cos-ribs made the grooved "pumpkin" dome), 8 broad swept clumps from the band top and the
# nape to one round, loose bun about 8 cm across at the back of the crown (r3: two stacked coils = "chimney").
BUN_C = Vector((0.0, -0.078, 1.906))
BUN_R = (0.041, 0.036, 0.030)       # half sizes: 8.2 cm across (critic: about 8 cm)


def hair_offset(p):
    above = p.z - hairline_z(p)
    top = band_low(p) + HB_W
    return 0.0012 + 0.0014 * smooth01(above / 0.01) + 0.0042 * smooth01((p.z - top) / 0.025)


def build_bun(bm):
    """one round, slightly lumpy bun (low-frequency displacement, fixed seed) tilted back with the crown"""
    import random
    rnd = random.Random(11)
    m = (Matrix.Translation(BUN_C) @ Matrix.Rotation(math.radians(-30), 4, 'X') @
         Matrix.Diagonal((BUN_R[0], BUN_R[1], BUN_R[2], 1)))
    res = bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0, matrix=m)
    lumps = [Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-0.3, 1))).normalized() for _ in range(7)]
    for v in res['verts']:
        d = (v.co - BUN_C)
        n = d.normalized()
        bump = sum(max(0.0, n.dot(l)) ** 6 for l in lumps)
        v.co = v.co + n * (0.0035 * bump - 0.0015)


N_CLUMPS4 = 8


def build_clumps(cap_bvh):
    """8 broad, flat clumps swept from the band top (front and sides) or the nape (back) to the bun; widths and lift
    vary a little (fixed seed) so they overlap like combed locks, not regular ribs; plus the lock wound round the bun"""
    import random
    rnd = random.Random(5)
    bm = bmesh.new()
    tgt = BUN_C + Vector((0, 0.01, -0.012))
    angles = [-160, -112, -66, -22, 22, 66, 112, 160]
    for i, deg in enumerate(angles):
        th = math.radians(deg + rnd.uniform(-6, 6))
        d = Vector((math.sin(th), math.cos(th), 0))
        if abs(deg) < 125:
            z0 = band_low(Vector((d.x, d.y, 0))) + HB_W + 0.004
        else:
            z0 = 1.715
        c = Vector((0, -0.012, z0))
        h = cap_bvh.ray_cast(c + d * 0.2, -d, 0.2)
        if h[0] is None:
            continue
        start = h[0]
        a0 = (start - HEAD_C2).normalized(); a1 = (tgt - HEAD_C2).normalized()
        n = 11
        pts = []
        for k in range(n):
            t = k / (n - 1)
            dirv = a0.slerp(a1, t) if a0.dot(a1) > -0.99 else a0
            q = HEAD_C2 + dirv * 0.2
            hit = cap_bvh.ray_cast(q, -dirv, 0.2)
            base = hit[0] if hit[0] is not None else cap_bvh.find_nearest(q)[0]
            nrm = (base - HEAD_C2).normalized()
            lift = 0.0022 + (0.0026 + rnd.uniform(0, 0.0012)) * math.sin(math.pi * t)
            pts.append(base + nrm * lift)
        w0 = rnd.uniform(0.058, 0.072) * (0.8 if abs(deg) > 125 else 1.0)
        ws = [w0 * (0.7 + 0.3 * math.sin(math.pi * min(1, 0.2 + 0.8 * k / (n - 1)))) * (1 - 0.6 * k / (n - 1))
              for k in range(n)]
        th_ = [0.0065 * (0.6 + 0.4 * math.sin(math.pi * min(1, 0.15 + k / (n - 1)))) for k in range(n)]
        lens_tube(bm, pts, ws, th_, lambda p, k: (p - HEAD_C2).normalized(), sides=8, tip=True, root_cap=True)
    bun_coil(bm)
    return bm


def bun_coil(bm):
    """one flat lock wound once round the base of the bun"""
    A = (BUN_C - HEAD_C2).normalized()
    u = A.cross(Vector((1, 0, 0))).normalized(); w = A.cross(u)
    pts = []
    for i in range(17):
        a = 2 * math.pi * 1.05 * i / 16
        r = 0.04 - 0.006 * i / 16
        pts.append(BUN_C - A * 0.012 + A * (0.008 * i / 16) + u * (r * math.cos(a)) + w * (r * math.sin(a)))
    ws = [0.016 * (1 - 0.4 * i / 16) for i in range(17)]
    lens_tube(bm, pts, ws, [0.006] * 17, lambda p, i: (p - (BUN_C - A * 0.01)).normalized(), sides=6, tip=True,
              root_cap=True)


def _load_paint_face_raw():
    """r2's paint_face body with the nostril shade moved to NOSTRIL_Z (everything else as painted in r2)"""
    src = open(TOOLS + r"\r2_build.py").read()
    i0 = src.index('def paint_face(path=TEX):')
    i1 = src.index('\n\n\n', i0)
    body = src[i0:i1]
    assert body.count('1.7255') == 1
    body = body.replace('1.7255', 'NOSTRIL_Z').replace('def paint_face(', 'def _paint_face_raw(')
    exec(body, globals())


def build_face_r4():
    _load_paint_face_raw()
    paint_face(TEX)                    # r2 wrapper (alpha fade at the overlay edge) around the new _paint_face_raw
    build_head2()
    build_facetex2()
    build_hair3()
    build_headband3()
    fx = bpy.data.objects.get('KN_13_FaceTex')
    if fx:
        fx.hide_render = True; fx.hide_set(True)
    return {n: sum(len(p.vertices) - 2 for p in bpy.data.objects[n].data.polygons)
            for n in ('KN_14_Head', 'KN_01_Hair', 'KN_01_HairClumps', 'KN_03_Hachimaki') if n in bpy.data.objects}


# r4 face iteration 2: the first try (K_FACE 0.034, cheek 0.028 x 0.027 x 0.022, jaw 0.074) read puffy and wide in a
# neutral grey render; pulled back half-way
HEAD_SHAPE.update(
    cheek=((0.052, 0.054, 1.758), (0.025, 0.023, 0.019)),
    jaw=((0.0, 0.016, 1.71), (0.072, 0.066, 0.043)),
    jaw_angle=((0.06, -0.005, 1.704), (0.013, 0.019, 0.019)),
    face=((0.0, 0.032, 1.752), (0.065, 0.07, 0.082)),
)
K_FACE = 0.030
FACE_CAMS = [dict(cam=(0.0, 1.35, 1.78), target=(0.0, 0.0, 1.78), lens=85),
             dict(cam=(0.95, 0.95, 1.78), target=(0.0, 0.0, 1.78), lens=85),
             dict(cam=(1.35, 0.0, 1.78), target=(0.0, 0.0, 1.78), lens=85),
             dict(cam=(-0.6, -1.25, 1.86), target=(0.0, -0.02, 1.8), lens=85)]


def face_preview(path, engine='WORKBENCH'):
    cams = [dict(c, engine=engine) for c in FACE_CAMS]
    return grid(path, ['apose'], cams, res=420)


def face_preview(path, engine='EEVEE', grey=True):
    """EEVEE with a neutral clay override (the r4 head has no UVs/bake yet, so its textures are meaningless)"""
    vl = bpy.context.view_layer
    m = bpy.data.materials.get('_clay') or bpy.data.materials.new('_clay')
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    b.inputs['Base Color'].default_value = (0.45, 0.33, 0.27, 1); b.inputs['Roughness'].default_value = 0.6
    old = vl.material_override
    if grey:
        vl.material_override = m
    try:
        return grid(path, ['apose'], [dict(c) for c in FACE_CAMS], res=420)
    finally:
        vl.material_override = old


# r4 face iteration 3 (clay previews face2.png): the jaw and jaw angle made jowls (lower face wider than the cheekbones);
# back to r3's jaw width with a higher, further-back jaw angle (defines the corner instead of bulging), the cheekbone
# higher and further out, the chin squarer. Hair: the clump tips stood up round the bun like a crown, so the clumps
# now end at the bun's base and lie flatter.
HEAD_SHAPE.update(
    cheek=((0.055, 0.05, 1.764), (0.024, 0.022, 0.018)),
    jaw=((0.0, 0.016, 1.712), (0.068, 0.066, 0.042)),
    jaw_angle=((0.062, -0.012, 1.712), (0.011, 0.018, 0.018)),
    chin=((0.0, 0.072, 1.683), (0.034, 0.019, 0.02)),
    face=((0.0, 0.032, 1.752), (0.065, 0.07, 0.082)),
)
K_FACE = 0.028
CLUMP_LIFT = 0.0018


def build_clumps(cap_bvh):
    import random
    rnd = random.Random(5)
    bm = bmesh.new()
    A = (BUN_C - HEAD_C2).normalized()
    tgt = BUN_C - A * 0.026
    angles = [-160, -112, -66, -22, 22, 66, 112, 160]
    for i, deg in enumerate(angles):
        th = math.radians(deg + rnd.uniform(-6, 6))
        d = Vector((math.sin(th), math.cos(th), 0))
        z0 = band_low(Vector((d.x, d.y, 0))) + HB_W + 0.004 if abs(deg) < 125 else 1.715
        c = Vector((0, -0.012, z0))
        h = cap_bvh.ray_cast(c + d * 0.2, -d, 0.2)
        if h[0] is None:
            continue
        a0 = (h[0] - HEAD_C2).normalized(); a1 = (tgt - HEAD_C2).normalized()
        n = 11
        pts = []
        for k in range(n):
            t = k / (n - 1)
            dirv = a0.slerp(a1, t) if a0.dot(a1) > -0.99 else a0
            q = HEAD_C2 + dirv * 0.2
            hit = cap_bvh.ray_cast(q, -dirv, 0.2)
            base = hit[0] if hit[0] is not None else cap_bvh.find_nearest(q)[0]
            nrm = (base - HEAD_C2).normalized()
            lift = 0.0016 + (CLUMP_LIFT + rnd.uniform(0, 0.0008)) * math.sin(math.pi * t) * (1 - 0.6 * t)
            pts.append(base + nrm * lift)
        w0 = rnd.uniform(0.058, 0.072) * (0.8 if abs(deg) > 125 else 1.0)
        ws = [w0 * (0.7 + 0.3 * math.sin(math.pi * min(1, 0.2 + 0.8 * k / (n - 1)))) * (1 - 0.55 * k / (n - 1))
              for k in range(n)]
        th_ = [0.0045 * (0.6 + 0.4 * math.sin(math.pi * min(1, 0.15 + k / (n - 1)))) for k in range(n)]
        lens_tube(bm, pts, ws, th_, lambda p, k: (p - HEAD_C2).normalized(), sides=8, tip=True, root_cap=True)
    bun_coil(bm)
    return bm


# r4 face iteration 4: measured r3 vs r4 widths showed the changes above moved the surface by only 2-5 mm (the face
# and cranium blends dominate), which is why r3 "looked unchanged". The jaw now gets an explicit mandible line: a
# capsule each side from the jaw corner (x 0.058, 1.700) to the chin corner (x 0.026, 1.676), which squares the lower
# face from the front; the round jaw mass is narrower at the back (no jowls); the chin is broad and flat in front.
# The nose tip is lifted further (1.750) and pulled back, so the shorter nose reads at the review distance.
HEAD_SHAPE.update(
    jaw=((0.0, 0.02, 1.714), (0.062, 0.062, 0.04)),
    jaw_angle=((0.058, -0.008, 1.704), (0.010, 0.016, 0.016)),
    chin=((0.0, 0.071, 1.682), (0.036, 0.019, 0.021)),
    nose_a=(0.0, 0.092, 1.789), nose_b=(0.0, 0.1, 1.755), nose_r=(0.0062, 0.0088),
    nose_tip=((0.0, 0.101, 1.750), 0.0112), ala=((0.0152, 0.092, 1.745), 0.0098),
    mandible=((0.058, 0.0, 1.700), (0.027, 0.066, 1.675), 0.0115),
)
NOSTRIL_Z = 1.7365
_head_sdf_r3 = head_sdf


def head_sdf(p):
    d = _head_sdf_r3(p)
    a, b, r = HEAD_SHAPE['mandible']
    for sg in (1, -1):
        d = _smin(d, _cap(p, (sg * a[0], a[1], a[2]), (sg * b[0], b[1], b[2]), r), 0.014)
    return d


# r4 hair iteration: the separate flat clumps read as armour plates (step edges at their roots and sides) in the clay
# close-ups (face4c.png). The locks are now part of the cap surface: 7 broad locks with rounded tops and narrow V
# grooves between them, swept (twisted a little) towards the bun, 4 mm high, above the band only (no regular ribs: the
# lock widths are jittered, fixed seed). KN_01_HairClumps keeps only the lock wound round the bun.
# Hairline at the ears raised so the hair stops above the ear (critic: ears visible below the band).
N_LOCKS = 7
LOCK_H = 0.004
_LOCK_EDGES = None


def _lock_edges():
    global _LOCK_EDGES
    if _LOCK_EDGES is None:
        import random
        rnd = random.Random(3)
        w = [rnd.uniform(0.8, 1.25) for _ in range(N_LOCKS)]
        s = sum(w); acc = 0.0; e = []
        for x in w:
            e.append(acc / s * 2 * math.pi); acc += x
        _LOCK_EDGES = e + [2 * math.pi]
    return _LOCK_EDGES


def hair_offset(p):
    above = p.z - hairline_z(p)
    top = band_low(p) + HB_W
    base = 0.0012 + 0.0014 * smooth01(above / 0.01) + 0.0036 * smooth01((p.z - top) / 0.025)
    A = (BUN_C - HEAD_C2).normalized()
    v = p - HEAD_C2
    along = v.dot(A)
    v = v - A * along
    if v.length < 1e-6:
        return base
    ref = A.cross(Vector((1, 0, 0))).normalized()
    psi = math.atan2(v.normalized().dot(A.cross(ref)), v.normalized().dot(ref))
    psi = (psi + 0.35 * along / 0.1) % (2 * math.pi)          # sweep: the locks twist a little towards the bun
    E = _lock_edges()
    for a, b in zip(E, E[1:]):
        if a <= psi < b:
            u = (psi - a) / (b - a)
            break
    else:
        u = 0.5
    prof = math.sin(math.pi * u) ** 0.35                          # broad rounded top, narrow groove at the edges
    fade = smooth01((p.z - top) / 0.02) * (1 - smooth01((p - BUN_C).length / 0.02 - 1.0) * 0)
    return base + LOCK_H * (prof - 1.0) * fade


def build_clumps(cap_bvh):
    bm = bmesh.new()
    bun_coil(bm)
    return bm


HAIRLINE[:] = [(0, 1.862), (30, 1.857), (45, 1.842), (60, 1.818), (70, 1.792), (80, 1.80), (90, 1.804), (105, 1.806),
               (125, 1.76), (150, 1.70), (180, 1.685)]


# r4 face iteration 5: in the clay 3/4 (face5.png) a hollow sat between the cheekbone and the ear, so the front of the
# face met the side in a step. A side-of-face mass each side (cheek-to-ear, under the zygomatic arch) fills it, so the
# front turns into the side in one round curve (critic r3 list 3). Locks 4 -> 6 mm (barely visible at 4 mm).
HEAD_SHAPE.update(side=((0.057, 0.018, 1.745), (0.021, 0.036, 0.04)))
LOCK_H = 0.006
_head_sdf_r4a = head_sdf


def head_sdf(p):
    d = _head_sdf_r4a(p)
    c, r = HEAD_SHAPE['side']
    for sg in (1, -1):
        d = _smin(d, _ell(p, (sg * c[0], c[1], c[2]), r), 0.02)
    return d


# r4 face iteration 6: the side mass swallowed the ear (face6.png side view); it moves forward and in, and the ear
# goes back to r3's thickness, 2 mm further out, so it stands off the head below the band.
HEAD_SHAPE.update(side=((0.053, 0.03, 1.745), (0.02, 0.032, 0.038)),
                  ear=((0.081, -0.014, 1.769), (0.012, 0.021, 0.028)))


# ---------------------------------------------------------------- 4. build (r3 critic list 4; r2/r1 critic 11, r1 9)
# Forearms another +15 % on top of r3 (rows 0.50-0.64 m; 0.70 m +10 %, 0.75 m +5 %, the wrist row unchanged so the hand
# still fits), deltoid rows +8 % in half-height and depth (r3 had depth only), all (proposed: critic r2/r3 by eye).
ARM4 = [(x, ry * f, rz * f) for (x, ry, rz), f in zip(ARM3, (1.0, 1.0, 1.03, 1.06, 1.15, 1.15, 1.15, 1.10, 1.05, 1.0))]
SLEEVE4 = [(0.115, 0.098, 0.084, 0.0), (0.17, 0.094 * 1.08, 0.083 * 1.08, 0.004), (0.23, 0.090 * 1.08, 0.081 * 1.08, 0.01),
           (0.29, 0.086 * 1.05, 0.078 * 1.05, 0.012), (0.335, 0.079, 0.073, 0.008), (0.36, 0.074, 0.069, 0.004),
           (0.368, 0.080, 0.075, 0.0), (0.38, 0.083, 0.078, 0.0), (0.395, 0.082, 0.077, 0.0), (0.402, 0.073, 0.068, 0.0)]
# Shoulder hump (heavy hit, `13`): with the arm raised or crossed, the top of the sleeve root follows the upper arm and
# rises above the shoulder line beside the head. r4: on the rows up to 0.29 m, the TOP half of each ring (above the arm
# axis) moves part of its upper-arm weight to the clavicle and spine_03: up to HUMP_K of it at the top centre line,
# fading to 0 at the ring's sides and at 0.29 m. The bottom half still follows the arm (no stretching under the arm).
HUMP_K = 0.55           # (proposed) tuned on the heavy hit / windup / N2 frames


def hump_weights(ob, sd, k=HUMP_K):
    sg = 1 if sd == 'r' else -1
    mw = RIG.matrix_world
    cl, ua, sp = 'clavicle_' + sd, 'upperarm_' + sd, 'spine_03'
    for n in (cl, ua, sp):
        if n not in ob.vertex_groups:
            ob.vertex_groups.new(name=n)
    gi = {g.index: g.name for g in ob.vertex_groups}
    n_changed = 0
    for v in ob.data.vertices:
        p = mw @ v.co
        x = sg * p.x
        if x > 0.29:
            continue
        t = (x - SLEEVE[0][0]) / (SLEEVE[-1][0] - SLEEVE[0][0])
        cz = lerp(ARM_Z0, ARM_Z1, t)
        up = (p.z - cz) / 0.09
        if up <= 0:
            continue
        f = k * min(1.0, up) ** 1.5 * (1 - smooth01((x - 0.2) / 0.09))
        w = {gi[g.group]: g.weight for g in v.groups}
        tot = sum(w.values())
        w = {a: b / tot for a, b in w.items()}
        moved = w.get(ua, 0.0) * f
        if moved <= 0:
            continue
        w[ua] -= moved
        w[cl] = w.get(cl, 0.0) + 0.6 * moved
        w[sp] = w.get(sp, 0.0) + 0.4 * moved
        for name, val in w.items():
            ob.vertex_groups[name].add([v.index], val, 'REPLACE')
        n_changed += 1
    return n_changed


def build_arms_r4(k=HUMP_K):
    global SLEEVE3, ARM3
    SLEEVE3 = SLEEVE4; ARM3 = ARM4
    out = build_sleeves3()
    out += [build_arm3('r'), build_arm3('l')]
    fix_left_normals()
    n = {sd: hump_weights(bpy.data.objects['KN_06_SleeveR' if sd == 'r' else 'KN_07_SleeveL'], sd, k) for sd in 'rl'}
    return {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in out}, n


def sleeve_top(pose):
    """highest point of each sleeve above its clavicle head, in a pose (m)"""
    g = {}
    exec(open(TOOLS + r"\review_renders.py").read(), g)
    pt = g['pose_table']()
    g['set_pose'](*pt[pose]) if pose in pt else g['set_pose'](*pose)
    dg = bpy.context.evaluated_depsgraph_get()
    out = {}
    for n, sd in (('KN_06_SleeveR', 'r'), ('KN_07_SleeveL', 'l')):
        o = bpy.data.objects[n]
        e = o.evaluated_get(dg); me = e.to_mesh()
        zmax = max((o.matrix_world @ v.co).z for v in me.vertices)
        e.to_mesh_clear()
        neck = (RIG.matrix_world @ RIG.pose.bones['neck_01'].head).z
        out[sd] = round(zmax - neck, 3)
    for pb in RIG.pose.bones:
        pb.matrix_basis.identity()
    if RIG.animation_data:
        RIG.animation_data.action = None
    bpy.context.view_layer.update()
    return out


# r4 hump iteration: measured in the heavy hit, the left shoulder JOINT itself is lifted 11 cm above the neck base by
# the clip (clavicle shrug), and the sleeve's highest rows (0.17-0.23 m) peak 7 cm above that joint. Moving weight from
# the upper arm to the clavicle did nothing (the clavicle is what rises), so the top half of the root rows now moves
# part of BOTH the upper-arm and clavicle weight to spine_03 (which does not shrug).
def hump_weights(ob, sd, k=HUMP_K):
    sg = 1 if sd == 'r' else -1
    mw = RIG.matrix_world
    cl, ua, sp = 'clavicle_' + sd, 'upperarm_' + sd, 'spine_03'
    for n in (cl, ua, sp):
        if n not in ob.vertex_groups:
            ob.vertex_groups.new(name=n)
    gi = {g.index: g.name for g in ob.vertex_groups}
    n_changed = 0
    for v in ob.data.vertices:
        p = mw @ v.co
        x = sg * p.x
        if x > 0.31:
            continue
        t = (x - SLEEVE[0][0]) / (SLEEVE[-1][0] - SLEEVE[0][0])
        cz = lerp(ARM_Z0, ARM_Z1, t)
        up = (p.z - cz) / 0.09
        if up <= 0:
            continue
        f = k * min(1.0, up) ** 1.2 * (1 - smooth01((x - 0.21) / 0.10))
        w = {gi[g.group]: g.weight for g in v.groups}
        tot = sum(w.values())
        w = {a: b / tot for a, b in w.items()}
        moved = (w.get(ua, 0.0) + w.get(cl, 0.0)) * f
        if moved <= 0:
            continue
        if ua in w: w[ua] *= (1 - f)
        if cl in w: w[cl] *= (1 - f)
        w[sp] = w.get(sp, 0.0) + moved
        for name, val in w.items():
            ob.vertex_groups[name].add([v.index], val, 'REPLACE')
        n_changed += 1
    return n_changed


def sleeve_rows(pose, sd='l'):
    g = {}
    exec(open(TOOLS + r"\review_renders.py").read(), g)
    pt = g['pose_table']()
    g['set_pose'](*pt[pose])
    dg = bpy.context.evaluated_depsgraph_get()
    o = bpy.data.objects['KN_07_SleeveL' if sd == 'l' else 'KN_06_SleeveR']; mw = o.matrix_world
    e = o.evaluated_get(dg); me = e.to_mesh()
    rows = {}
    sg = 1 if sd == 'r' else -1
    for v, ve in zip(o.data.vertices, me.vertices):
        x = round(sg * (mw @ v.co).x, 3)
        rows[x] = max(rows.get(x, -9), (mw @ ve.co).z)
    e.to_mesh_clear()
    sh = (RIG.matrix_world @ RIG.pose.bones['upperarm_' + sd].head).z
    for pb in RIG.pose.bones:
        pb.matrix_basis.identity()
    RIG.animation_data.action = None
    bpy.context.view_layer.update()
    return {k: round(v - sh, 3) for k, v in sorted(rows.items()) if k < 0.3}


# r4 hump iteration 2: moving weight to spine_03 lowered the heavy-hit peak by 1.4 cm at 0.17 m but raised the same rows
# in the idle and N2 (up to +2.6 cm), so it is not used (HUMP_K = 0, r3 weights kept). Instead the top of the deltoid rows
# is flattened: above the arm axis, z - axis is scaled by up to 0.78 at 0.19 m, back to 1 at the root (0.115 m, where
# the sleeve meets the gi) and at 0.29 m, so the shoulder line slopes as in ref 2 and the shrugged heavy-hit shoulder
# rises less beside the head. The +8 % deltoid stays in depth and below the axis (proposed).
HUMP_K = 0.0
TOP_FLAT = 0.34   # value used for the saved r4 file (0.22 first try)


def flatten_sleeve_top(ob, sd, k=TOP_FLAT):
    sg = 1 if sd == 'r' else -1
    mw = RIG.matrix_world; mi = mw.inverted()
    n = 0
    for v in ob.data.vertices:
        p = mw @ v.co
        x = sg * p.x
        if not (0.115 < x < 0.29):
            continue
        t = (x - SLEEVE[0][0]) / (SLEEVE[-1][0] - SLEEVE[0][0])
        cz = lerp(ARM_Z0, ARM_Z1, t)
        if p.z <= cz:
            continue
        b = math.sin(math.pi * (x - 0.115) / (0.29 - 0.115)) ** 1.2
        p.z = cz + (p.z - cz) * (1 - k * b)
        v.co = mi @ p
        n += 1
    ob.data.update()
    set_rest_attr(ob)
    return n


def build_arms_r4(k=HUMP_K, flat=TOP_FLAT):
    global SLEEVE3, ARM3
    SLEEVE3 = SLEEVE4; ARM3 = ARM4
    out = build_sleeves3()
    out += [build_arm3('r'), build_arm3('l')]
    fix_left_normals()
    for sd in 'rl':
        ob = bpy.data.objects['KN_06_SleeveR' if sd == 'r' else 'KN_07_SleeveL']
        if k > 0:
            hump_weights(ob, sd, k)
        flatten_sleeve_top(ob, sd, flat)
    return {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in out}


# ---------------------------------------------------------------- 5. clean-ups (r3 critic list 5)
# Saya (N5): from the fixed front-right 3/4 camera the saya (left hip, pointing back) is behind the body whatever its
# angle (tried yaw -8..+20 deg, pitch 12..24 deg; review\r4_work\saya*.png). Flatter, so the end clears the hakama's
# rear higher up in the side, back and game views: 15 deg below horizontal in the idle (r3: 24), straight back (yaw 0)
# (proposed). Measured screen angle in the 3/4 review camera: idle 37 deg, StepL 40 deg (r3: 51/51).
SAYA_PITCH, SAYA_YAW = 15.0, 0.0

# Feet (r2 critic 8, r3 list 5): waraji rope straps 8 x 7 mm -> 12 x 10 mm (proposed) so they read as sandal straps at
# game distance; the tabi colour is set in r4_bake.py (darker).
STRAP_W, STRAP_T = 0.012, 0.010


def _se_r2(u, k=3.0):
    return math.copysign(abs(u) ** (2 / k), u)      # r2's superellipse (r3 re-bound _se to a cube root)


def build_feet_r4():
    src = open(TOOLS + r"\r2_build.py").read()
    i0 = src.index('def build_feet2():')
    i1 = src.index('\n\n\n', i0)
    body = src[i0:i1]
    assert body.count('[0.008] * len(pts), [0.007] * len(pts)') == 1
    body = body.replace('[0.008] * len(pts), [0.007] * len(pts)', '[STRAP_W] * len(pts), [STRAP_T] * len(pts)')
    body = body.replace('def build_feet2(', 'def _build_feet_r4_raw(').replace('_se(', '_se_r2(')
    exec(body, globals())
    _build_feet_r4_raw()
    for n in ('KN_12_WarajiR', 'KN_12_WarajiL', 'KN_12_TabiR', 'KN_12_TabiL'):
        me = bpy.data.objects[n].data
        me.materials[0] = bpy.data.materials['Ronin_Cloth']
    return {n: sum(len(p.vertices) - 2 for p in bpy.data.objects[n].data.polygons)
            for n in ('KN_12_WarajiR', 'KN_12_TabiR')}


# r4 hair iteration after the first bake (review\r4_work\set3): (a) the lowered band left a strip of forehead skin
# between the band top (1.852 at the front) and the r3 hairline (1.862), so the front hairline goes under the band;
# (b) the 6 mm locks barely read in 05/06: 10 mm, with narrower grooves.
HAIRLINE[:] = [(0, 1.836), (30, 1.834), (45, 1.828), (60, 1.814), (70, 1.792), (80, 1.80), (90, 1.804), (105, 1.806),
               (125, 1.76), (150, 1.70), (180, 1.685)]
LOCK_H = 0.010
_hair_offset_r4a = hair_offset


def hair_offset(p):
    """same as above with a sharper groove profile (sin^0.25)"""
    above = p.z - hairline_z(p)
    top = band_low(p) + HB_W
    base = 0.0012 + 0.0014 * smooth01(above / 0.01) + 0.0036 * smooth01((p.z - top) / 0.025)
    A = (BUN_C - HEAD_C2).normalized()
    v = p - HEAD_C2
    along = v.dot(A)
    v = v - A * along
    if v.length < 1e-6:
        return base
    ref = A.cross(Vector((1, 0, 0))).normalized()
    psi = math.atan2(v.normalized().dot(A.cross(ref)), v.normalized().dot(ref))
    psi = (psi + 0.35 * along / 0.1) % (2 * math.pi)
    E = _lock_edges()
    u = 0.5
    for a, b in zip(E, E[1:]):
        if a <= psi < b:
            u = (psi - a) / (b - a)
            break
    prof = math.sin(math.pi * u) ** 0.25
    return base + LOCK_H * (prof - 1.0) * smooth01((p.z - top) / 0.02) + 0.004 * smooth01((p.z - top) / 0.02)


def build_hair_r4():
    r = build_hair3()
    fix_clump_normals()
    return {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in r if o}
