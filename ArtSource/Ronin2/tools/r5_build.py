# Round 5 (art loop, 2026-12-15): changes to the ronin in Ronin2_r5.blend (saved from Ronin2_r4.blend).
#   ns = {}; exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\r5_build.py").read(), ns)
# Executes r4_build.py first (which executes r3_build.py and r2_build.py); later definitions override earlier ones.
# Same conventions: rest-pose WORLD coordinates in metres, the ronin faces +Y, his right hand is on +X, floor z = 0.
# Every value marked (proposed) has no published source; the student decides.
import bpy, bmesh, math, os
import numpy as np
from mathutils import Vector

TOOLS = r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools"
exec(open(TOOLS + r"\r4_build.py").read())
R5_FILE = r"D:\Unity\Rl boss game\ArtSource\Ronin2\Ronin2_r5.blend"
WORK5 = r"D:\Unity\Rl boss game\ArtSource\Ronin2\review\r5_work"


def save5():
    bpy.ops.wm.save_as_mainfile(filepath=R5_FILE, copy=False)
    return R5_FILE


# ---------------------------------------------------------------- review-camera face shots (05/06 only)
def face_shots(out_dir, tag, clay=False, only=('05_', '06_')):
    """the review set's 05/06 (same cameras, lights, pose, colour management) and nothing else: render_all with its
    shot() filtered; clay=True puts a neutral clay material over everything (geometry only)"""
    g = {}
    exec(open(TOOLS + r"\review_renders.py").read(), g)
    real = g['shot']
    made = []

    def shot(path, cam, res, mode='color'):
        name = os.path.basename(path)
        if any(name.startswith(o) for o in only):
            p = os.path.join(out_dir, '%s_%s' % (tag, name))
            real(p, cam, res, mode)
            made.append(p)
    g['shot'] = shot
    vl = bpy.context.view_layer
    old = vl.material_override
    if clay:
        m = bpy.data.materials.get('_clay') or bpy.data.materials.new('_clay')
        m.use_nodes = True
        b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        b.inputs['Base Color'].default_value = (0.45, 0.33, 0.27, 1); b.inputs['Roughness'].default_value = 0.6
        vl.material_override = m
    try:
        os.makedirs(out_dir, exist_ok=True)
        g['render_all'](os.path.join(WORK5, '_tmp_log'))
    finally:
        vl.material_override = old
    return made


# ---------------------------------------------------------------- 1. face (r4 critic list 1, N9)
# Face-bug cause (r3 and r4): the features the critics judge (nose length, mouth slit, cheek-to-jaw "crease") are
# carried mostly by the PAINT (face.png, projected from the front in fixed rest x/z and baked into Skin_BaseColor), not
# by the mesh. r3/r4 moved the head mesh (mean 1.2 mm, max 2.3 cm vs r2) but only moved the nostril dots of the paint;
# the r2 lip line (a full-alpha dark slit), the stubble blobs on the jaw sides (whose edge, cut by the paint fade at
# |x| 0.055-0.07 m and the bake's y 0.015-0.035 m mask, reads as a hard line from the cheek to the jaw) and the nose
# shading stayed where r2 painted them. Proof: review\r5_work\diagA (as is) vs diagD (same mesh, flat base colour).
# r5: the mesh changes are larger, and the paint is regenerated from the same numbers as the mesh (MOUTH_Z, NOSE_BASE).
MOUTH_Z = 1.711          # r2-r4 1.7025: the mouth moves up with the shorter nose (philtrum 3.3 cm as before) (proposed)
HEAD_SHAPE.update(
    # nose: nasion (z 1.79) to the lowest nose point 5.5 -> 4.6 cm (-16 %), tip 7.5 mm higher (proposed, ref 3)
    nose_a=(0.0, 0.093, 1.789), nose_b=(0.0, 0.099, 1.762), nose_r=(0.0062, 0.0088),
    nose_tip=((0.0, 0.0995, 1.7575), 0.0108), ala=((0.0150, 0.0905, 1.7535), 0.0094),
    # lips: fuller lower lip (deeper, more forward), shallower mouth carve (no slit) (proposed)
    lip_u=((0.0, 0.0935, MOUTH_Z + 0.0055), (0.0225, 0.0095, 0.0068)),
    lip_l=((0.0, 0.0915, MOUTH_Z - 0.0075), (0.0215, 0.0115, 0.0092)),
    mouth=((0.0, 0.104, MOUTH_Z), (0.024, 0.0045, 0.0013)),
    # jaw: about 10 % wider at the angle and squarer (mandible line further out, broader flat chin) (proposed)
    jaw=((0.0, 0.02, 1.714), (0.067, 0.064, 0.041)),
    jaw_angle=((0.064, -0.010, 1.701), (0.011, 0.017, 0.017)),
    mandible=((0.064, -0.002, 1.698), (0.031, 0.066, 1.672), 0.012),
    chin=((0.0, 0.074, 1.680), (0.039, 0.019, 0.021)),
    # ears 2 cm lower and 1 cm back (critic: 3 cm; see r5-maker.md: the idle clip pitches the head 25 deg down, which
    # lifts the ears in 05/06; 3 cm would put the lobe at mouth level in the A-pose) (proposed)
    ear=((0.081, -0.024, 1.749), (0.012, 0.021, 0.028)),
)
NOSE_BASE = 1.744        # lowest nose point (ala), for the nostril paint
# iteration 2 (clay side view f1_apose_clay_close.png): the lips stood 6 mm in front of the nose-tip-to-chin line (a
# muzzle); lips 3.5 / 3 mm back, chin 3 mm forward (the values above are the final ones)


def head_world_co(ob=None):
    ob = ob or bpy.data.objects['KN_14_Head']
    mw = RIG.matrix_world
    return np.array([(mw @ v.co)[:] for v in ob.data.vertices])


def update_head5():
    """the r5 SDF sampled with the same rays as r2-r4 (same topology, same vertex order), written into the existing
    KN_14_Head in place: UVs, weights, material and modifiers are kept; rest_pos is refreshed"""
    ob = bpy.data.objects['KN_14_Head']
    old = head_world_co(ob)
    bm = build_head_mesh2()
    P = np.array([v.co[:] for v in bm.verts]); bm.free()
    assert len(P) == len(ob.data.vertices)
    inv = RIG.matrix_world.inverted()
    for v, p in zip(ob.data.vertices, P):
        v.co = inv @ Vector(p)
    ob.data.update()
    set_rest_attr(ob)
    d = np.linalg.norm(P - old, axis=1)
    return {'moved_mean_mm': round(float(d.mean()) * 1000, 2), 'moved_max_mm': round(float(d.max()) * 1000, 1)}


def head_measure(P=None):
    P = head_world_co() if P is None else P
    out = {}
    front = (np.abs(P[:, 0]) < 0.004)
    m = front & (P[:, 2] > 1.73) & (P[:, 2] < 1.78)
    i = np.argmax(np.where(m, P[:, 1], -9)); out['nose_tip'] = P[i].round(4).tolist()
    for z in (1.76, 1.72, 1.70, 1.68):
        s = (np.abs(P[:, 2] - z) < 0.004) & (P[:, 1] > -0.0) & ~((np.abs(P[:, 0]) > 0.07) & (P[:, 1] < 0.01))
        out['half_width_%.2f' % z] = round(float(np.abs(P[s, 0]).max()), 4) if s.any() else None
    e = (np.abs(P[:, 0]) > 0.075) & (P[:, 1] < 0.0)
    out['ear_z'] = [round(float(P[e, 2].min()), 4), round(float(P[e, 2].max()), 4)] if e.any() else None
    return out


SCRATCH = WORK5
FACE5_CAMS = [dict(cam=(0.0, 0.95, 1.80), target=(0.0, 0.0, 1.80), lens=85),
              dict(cam=(0.67, 0.67, 1.80), target=(0.0, 0.0, 1.80), lens=85),
              dict(cam=(0.95, 0.0, 1.80), target=(0.0, 0.0, 1.80), lens=85)]


def face5_preview(path, clay=True, res=520):
    vl = bpy.context.view_layer
    old = vl.material_override
    if clay:
        m = bpy.data.materials.get('_clay') or bpy.data.materials.new('_clay')
        m.use_nodes = True
        b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        b.inputs['Base Color'].default_value = (0.45, 0.33, 0.27, 1); b.inputs['Roughness'].default_value = 0.6
        vl.material_override = m
    try:
        return grid(path, ['apose'], FACE5_CAMS, res=res)
    finally:
        vl.material_override = old


# ---------------------------------------------------------------- face paint, regenerated from the r5 head numbers
NOSTRIL_Z = NOSE_BASE + 0.0015


def _load_paint_face_raw():
    """r2's painter with: lips on MOUTH_Z, a fuller lower-lip tint, a soft lip line that fades at the corners (no
    full-alpha slit), stubble only round the mouth and chin (the jaw-side blobs made the cheek-to-jaw line), weaker
    stubble, nostrils under the r5 nose (all proposed)"""
    src = open(TOOLS + r"\r2_build.py").read()
    i0 = src.index('def paint_face(path=TEX):')
    i1 = src.index('\n\n\n', i0)
    body = src[i0:i1]
    reps = [
        ("beard = (blob(0, 1.705, 0.032, 0.012) + blob(0, 1.678, 0.03, 0.016) + 0.7 * blob(0.05, 1.69, 0.018, 0.03)\n"
         "             + 0.7 * blob(-0.05, 1.69, 0.018, 0.03))",
         "beard = (blob(0, MOUTH_Z + 0.011, 0.026, 0.007) + blob(0, MOUTH_Z - 0.026, 0.026, 0.014))"),
        ("np.clip(0.3 * beard, 0, 0.32)", "np.clip(0.16 * beard, 0, 0.16)"),
        ("0.0085 * np.sqrt", "0.0115 * np.sqrt"),
        ("0.32 * lower", "0.40 * lower"),
        ("_over(img, _lin3('4a2c26'), _soft(dl, 0.0005) * (np.abs(u) < 1.08))",
         "_over(img, _lin3('6a3c34'), 0.55 * _soft(dl, 0.0004) * np.clip(1.25 - np.abs(u), 0, 1))"),
        ('1.7255', 'NOSTRIL_Z'),
        ('1.7025', 'MOUTH_Z'),
    ]
    for a, b in reps:
        assert a in body, a
        body = body.replace(a, b)
    body = body.replace('def paint_face(', 'def _paint_face_raw(')
    exec(body, globals())


def paint_face5():
    import shutil
    if not os.path.exists(TOOLS + r"\face_r4.png"):
        shutil.copyfile(TEX, TOOLS + r"\face_r4.png")
    _load_paint_face_raw()
    return paint_face(TEX)      # r2 wrapper: alpha fade of the soft paint at the overlay edge


def with_live_skin(fn):
    """run fn() with KN_14_Head on the live procedural bake source (face.png paint included), so face work can be
    checked before a re-bake; the final Skin material is put back after"""
    bk = {}
    exec(open(TOOLS + r"\r4_bake.py").read(), bk)
    src = bk['make_source4']('Skin')
    ob = bpy.data.objects['KN_14_Head']
    old = [m for m in ob.data.materials]
    ob.data.materials[0] = src
    try:
        return fn()
    finally:
        ob.data.materials[0] = old[0]
        bpy.data.materials.remove(src)


# face iteration 3 (f2_live_05, crop_f2_05.png): a faint line still ran from the cheek to the chin along the mandible
# capsule's front edge. 4 more smoothing passes over the lower cheek and the jaw line (z 1.655-1.75, |x| > 0.03, the
# ears, lips and chin centre left out) (proposed).
_build_head_mesh2_r4 = build_head_mesh2


def build_head_mesh2(n_lon=64):
    bm = _build_head_mesh2_r4(n_lon)
    sel = [v for v in bm.verts if 0.03 < abs(v.co.x) and 1.655 < v.co.z < 1.75 and -0.03 < v.co.y < 0.09
           and not (abs(v.co.x) > 0.066 and v.co.y < 0.004)]
    for _ in range(4):
        bmesh.ops.smooth_vert(bm, verts=sel, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    return bm


# face iteration 4 (f3_apose_live.png): in the A-pose front a vertical light/dark edge ran down each side of the face
# (x about 0.06 m, z 1.69-1.77) where the face ellipsoid meets the cheek and side masses. The lower-cheek pass now
# reaches z 1.772 (r3's upper limit, under the eyes) for |x| > 0.04, 8 passes (proposed).
def build_head_mesh2(n_lon=64):
    bm = _build_head_mesh2_r4(n_lon)
    sel = [v for v in bm.verts if 0.03 < abs(v.co.x) and 1.655 < v.co.z < 1.75 and -0.03 < v.co.y < 0.09
           and not (abs(v.co.x) > 0.066 and v.co.y < 0.004)]
    for _ in range(4):
        bmesh.ops.smooth_vert(bm, verts=sel, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    sel = [v for v in bm.verts if 0.04 < abs(v.co.x) and 1.68 < v.co.z < 1.772 and -0.005 < v.co.y < 0.085
           and not (abs(v.co.x) > 0.066 and v.co.y < 0.004)]
    for _ in range(8):
        bmesh.ops.smooth_vert(bm, verts=sel, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    return bm


# ---------------------------------------------------------------- 2. hakama shape (r4 critic N7)
# (a) Outer side panels: the rest outline is bowed (half-width 0.17 m at the himo z 1.02, 0.22 at 0.80, 0.228 at 0.66,
# 0.255 at the hem), and in the poses the thigh turns that bow outward (jodhpurs). The outermost vertices are moved in
# to a straight line from the himo (1.02, 0.17) to the hem (0.075, 0.255), plus HK_EXTRA at upper-thigh height, so
# the outer edge falls straight; the pull fades to zero towards the front/back centre of each section. Weights kept.
# (b) Inner edges: a gusset web (machi) is added to KN_10_Hakama between the two inner walls: per height its vertices
# are the straight line between the right and the left inner-wall vertex (position and weights interpolated), so when
# the legs part the gap gets straight diagonal sides from an apex at the crotch (an inverted V) instead of a round
# arch; it stops at z 0.64 in the middle and reaches 0.49 at the walls, and carries 3 soft vertical folds that open
# towards the bottom. In the closed rest/A-pose it lies between the touching inner walls (hidden). (proposed)
HK_EXTRA = 0.012          # extra pull at z 0.70-0.82 (critic: 4-5 cm in total at upper-thigh height; proposed)
HK_LEG_C = 0.124          # leg tube centre x (rest)
HK_TOP_C = 0.09
GUSSET_K = 12             # columns across the gap
GUSSET_M = 7              # samples down each column
GUSSET_FOLD = 0.016       # fold depth at the bottom (proposed)


def _hk_line(z):
    return 0.17 + 0.09 * (1.02 - z)


def _hk_extra(z):
    return HK_EXTRA * smooth01((z - 0.55) / 0.15) * (1 - smooth01((z - 0.84) / 0.08))


def hakama_outer5():
    ob = bpy.data.objects['KN_10_Hakama']
    mw = RIG.matrix_world; inv = mw.inverted()
    P = head_world_co(ob)
    n0 = 1634                                    # the r4 vertices (top 0-589, right leg 590-1111, left 1112-1633)
    moved = []
    for part, rng, c in (('top', range(0, 590), HK_TOP_C), ('R', range(590, 1112), HK_LEG_C),
                         ('L', range(1112, 1634), HK_LEG_C)):
        idx = np.array(list(rng))
        zs = P[idx, 2].round(3)
        for z in np.unique(zs):
            if z > 1.0:
                continue
            row = idx[zs == z]
            ax = np.abs(P[row, 0])
            xmax = ax.max()
            pull = max(0.0, xmax - _hk_line(z)) + _hk_extra(z)
            if pull <= 0 or xmax <= c:
                continue
            for i in row:
                x = P[i, 0]
                if part == 'R' and x <= c or part == 'L' and x >= -c or part == 'top' and abs(x) <= c:
                    continue
                t = min(1.0, (abs(x) - c) / (xmax - c))
                P[i, 0] = x - math.copysign(pull * t, x)
            moved.append((float(z), round(float(xmax), 3), round(float(pull), 3)))
    for i, v in enumerate(ob.data.vertices[:n0]):
        v.co = inv @ Vector(P[i])
    ob.data.update(); set_rest_keep_wear(ob)
    return moved


def _wall(P, ob, rng, z_rows):
    """inner-wall vertex (x nearest 0 on the y = -0.008 line) per leg row, with its weights"""
    names = {g.index: g.name for g in ob.vertex_groups}
    idx = np.array(list(rng)); out = []
    for z in z_rows:
        s = idx[np.abs(P[idx, 2] - z) < 0.002]
        s = s[np.abs(P[s, 0]) < 0.05]
        j = s[np.argmin(np.abs(P[s, 1] + 0.008))]
        out.append((z, P[j].copy(), {names[g.group]: g.weight for g in ob.data.vertices[j].groups}))
    return out


def _interp(rows, z):
    """position and weights on the wall at height z (linear between rows; above the top row, towards the crotch apex)"""
    apex = (0.80, np.array([0.0, -0.008, 0.80]), {'pelvis': 0.5, 'thigh_r': 0.25, 'thigh_l': 0.25})
    rr = sorted(rows + [apex], key=lambda r: r[0])
    for (z0, p0, w0), (z1, p1, w1) in zip(rr, rr[1:]):
        if z0 <= z <= z1:
            t = (z - z0) / (z1 - z0)
            w = {k: (1 - t) * w0.get(k, 0) + t * w1.get(k, 0) for k in set(w0) | set(w1)}
            return (1 - t) * p0 + t * p1, w
    raise ValueError(z)


def hakama_gusset5():
    ob = bpy.data.objects['KN_10_Hakama']
    me = ob.data
    assert len(me.vertices) == 1634, 'gusset already added'
    P = head_world_co(ob)
    rows_z = (0.49, 0.575, 0.66, 0.74)
    wr = _wall(P, ob, range(590, 1112), rows_z); wl = _wall(P, ob, range(1112, 1634), rows_z)
    bm = bmesh.new(); bm.from_mesh(me)
    defl = bm.verts.layers.deform.verify()
    gid = {g.name: g.index for g in ob.vertex_groups}
    inv = RIG.matrix_world.inverted()
    top_z = 0.775
    grid = []
    for ci in range(GUSSET_K + 1):
        c = ci / GUSSET_K
        zb = 0.49 + (0.64 - 0.49) * (1 - abs(2 * c - 1))
        col = []
        for j in range(GUSSET_M):
            s = j / (GUSSET_M - 1)
            z = top_z - (top_z - zb) * s
            pr, w_r = _interp(wr, z); pl, w_l = _interp(wl, z)
            p = (1 - c) * pr + c * pl
            p[1] += GUSSET_FOLD * s ** 0.8 * math.sin(3 * math.pi * c)
            v = bm.verts.new(inv @ Vector(p))
            w = {k: (1 - c) * w_r.get(k, 0) + c * w_l.get(k, 0) for k in set(w_r) | set(w_l)}
            tot = sum(w.values())
            for k, val in w.items():
                if val > 1e-4:
                    v[defl][gid[k]] = val / tot
            col.append(v)
        grid.append(col)
    faces = []
    for a, b in zip(grid, grid[1:]):
        for j in range(GUSSET_M - 1):
            faces.append(bm.faces.new((a[j], b[j], b[j + 1], a[j + 1])))
    bm.normal_update()
    if faces[len(faces) // 2].normal.y > 0:       # face the front (+Y in world = -Y local): only for a consistent side
        pass
    bm.to_mesh(me); bm.free(); me.update()
    for p in me.polygons[-len(faces):]:
        p.use_smooth = True
    set_rest_keep_wear(ob)
    return {'verts': len(me.vertices), 'gusset_faces': len(faces)}


def set_rest_keep_wear(ob):
    """rest_pos refreshed for every vertex; the existing 'wear' values kept (set_rest_attr would zero them), new
    vertices get 0"""
    me = ob.data
    a = me.attributes.get('wear')
    old = None
    if a is not None:
        old = np.zeros(len(a.data)); a.data.foreach_get('value', old)
    rp = me.attributes.get(REST_ATTR) or me.attributes.new(REST_ATTR, 'FLOAT_VECTOR', 'POINT')
    mw = RIG.matrix_world
    rp.data.foreach_set('vector', [c for v in me.vertices for c in (mw @ v.co)])
    if old is not None:
        a = me.attributes['wear']
        new = np.zeros(len(a.data)); new[:min(len(old), len(new))] = old[:len(new)]
        a.data.foreach_set('value', new)


# hakama iteration 2 (hk1_c.png): a web at mid depth (y -0.008) sat behind the front panels, so the front view still
# showed the panels' round arch with a dark web far behind it. The web now joins the FRONT inner corners of the two
# legs (and a second one the back corners), so the opening seen from the front/back is framed by the web's straight
# diagonals; its folds go inwards only (sin^2), so nothing stands out of the panel surface.
def _wall_corner(P, ob, rng, z_rows, front=True):
    names = {g.index: g.name for g in ob.vertex_groups}
    idx = np.array(list(rng)); out = []
    for z in z_rows:
        s = idx[np.abs(P[idx, 2] - z) < 0.002]
        s = s[np.abs(P[s, 0]) < 0.05]
        j = s[np.argmax(P[s, 1])] if front else s[np.argmin(P[s, 1])]
        out.append((z, P[j].copy(), {names[g.group]: g.weight for g in ob.data.vertices[j].groups}))
    return out


def _interp2(rows, z, apex_y):
    apex = (0.80, np.array([0.0, apex_y, 0.80]), {'pelvis': 0.5, 'thigh_r': 0.25, 'thigh_l': 0.25})
    rr = sorted(rows + [apex], key=lambda r: r[0])
    for (z0, p0, w0), (z1, p1, w1) in zip(rr, rr[1:]):
        if z0 <= z <= z1:
            t = (z - z0) / (z1 - z0)
            return (1 - t) * p0 + t * p1, {k: (1 - t) * w0.get(k, 0) + t * w1.get(k, 0) for k in set(w0) | set(w1)}
    raise ValueError(z)


def hakama_gusset5(n_old=1634):
    ob = bpy.data.objects['KN_10_Hakama']
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    extra = [v for v in bm.verts if v.index >= n_old]
    if extra:
        bmesh.ops.delete(bm, geom=extra, context='VERTS')
    bm.to_mesh(me); bm.free(); me.update()
    P = head_world_co(ob)
    rows_z = (0.49, 0.575, 0.66, 0.74)
    bm = bmesh.new(); bm.from_mesh(me)
    defl = bm.verts.layers.deform.verify()
    gid = {g.name: g.index for g in ob.vertex_groups}
    inv = RIG.matrix_world.inverted()
    nf = 0
    for front in (True, False):
        wr = _wall_corner(P, ob, range(590, 1112), rows_z, front)
        wl = _wall_corner(P, ob, range(1112, 1634), rows_z, front)
        apex_y = 0.5 * (wr[-1][1][1] + wl[-1][1][1])
        sgn = -1.0 if front else 1.0                     # folds go into the hakama
        top_z = 0.775
        grid = []
        for ci in range(GUSSET_K + 1):
            c = ci / GUSSET_K
            zb = 0.49 + (0.64 - 0.49) * (1 - abs(2 * c - 1))
            col = []
            for j in range(GUSSET_M):
                s = j / (GUSSET_M - 1)
                z = top_z - (top_z - zb) * s
                pr, w_r = _interp2(wr, z, apex_y); pl, w_l = _interp2(wl, z, apex_y)
                p = (1 - c) * pr + c * pl
                p[1] += sgn * GUSSET_FOLD * s ** 0.8 * math.sin(3 * math.pi * c) ** 2
                v = bm.verts.new(inv @ Vector(p))
                w = {k: (1 - c) * w_r.get(k, 0) + c * w_l.get(k, 0) for k in set(w_r) | set(w_l)}
                tot = sum(w.values())
                for k, val in w.items():
                    if val > 1e-4:
                        v[defl][gid[k]] = val / tot
                col.append(v)
            grid.append(col)
        for a, b in zip(grid, grid[1:]):
            for j in range(GUSSET_M - 1):
                f = bm.faces.new((a[j], b[j], b[j + 1], a[j + 1]) if front else (a[j], a[j + 1], b[j + 1], b[j]))
                f.smooth = True
                nf += 1
    bm.normal_update()
    bm.to_mesh(me); bm.free(); me.update()
    set_rest_keep_wear(ob)
    return {'verts': len(me.vertices), 'gusset_faces': nf}


# ---------------------------------------------------------------- 3. arms and shoulders (r4 critic list 3, r1-9, r1-11)
# Forearm: r4's skin part (0.50-0.64 m) was a near-constant tube (half-width 0.061 -> 0.056). r5 puts the muscle belly
# 4 cm below the elbow (0.54 m, half-width 0.0625) and tapers to the wrist (0.64: 0.052, 0.70: 0.0445, 0.75: 0.0405),
# and flattens it towards the wrist (height/width 0.89 at the belly -> 0.78 at the wrist); the wrist row is unchanged
# so the hand still fits (proposed, by eye from ref 2/4).
ARM5 = [(0.36, 0.049, 0.052), (0.40, 0.05, 0.054), (0.44, 0.0494, 0.0525), (0.48, 0.0498, 0.0509),
        (0.50, 0.057, 0.053), (0.54, 0.0625, 0.0555), (0.58, 0.060, 0.051), (0.64, 0.052, 0.0435),
        (0.70, 0.0445, 0.0365), (0.75, 0.0405, 0.032), (0.79, 0.0378, 0.0294)]
# Shoulder: the round ball came from r4's +8 % deltoid HEIGHT on rows 0.17/0.23 plus the clip's shrug. Height back to
# r3 (depth +8 % kept), and the top of the root rows flattened more (TOP_FLAT 0.34 -> 0.50), so the shoulder line
# slopes from the collar to the arm as in ref 2 and the shrugged heavy-hit sleeve rises less beside the head (proposed).
SLEEVE5 = [(0.115, 0.098, 0.084, 0.0), (0.17, 0.094 * 1.08, 0.083, 0.004), (0.23, 0.090 * 1.08, 0.081, 0.01),
           (0.29, 0.086 * 1.05, 0.078, 0.012), (0.335, 0.079, 0.073, 0.008), (0.36, 0.074, 0.069, 0.004),
           (0.368, 0.080, 0.075, 0.0), (0.38, 0.083, 0.078, 0.0), (0.395, 0.082, 0.077, 0.0), (0.402, 0.073, 0.068, 0.0)]
TOP_FLAT5 = 0.50


def build_arms_r5(flat=TOP_FLAT5):
    global SLEEVE4, ARM4
    SLEEVE4 = SLEEVE5; ARM4 = ARM5
    return build_arms_r4(0.0, flat)


# ---------------------------------------------------------------- 4. hair (r4 critic list 4, N6)
# 7 front strands that leave the hair above the band, fall over its top edge and lie on the band (3 of them hang past
# its lower edge onto the forehead), and one side lock each side in front of the ear, from under the band to about
# ear-lobe height. Strands are 7-10 mm wide at the root (side locks 14 mm), 2.5-3 mm thick, tapering to a point, and
# follow the surface 2.5-5 mm off it (ray cast on the band, hair cap and head). Added to KN_01_HairClumps (Ronin_Hair,
# weight Head 1.0). No thin strands at the temples (they read as scars in r3). All (proposed), by eye from ref 3.
FRONT_STRANDS = [   # (angle deg from the front, +x = his right; drop below the band top in m; width; sweep deg)
    (-50, 0.024, 0.0085, -6), (-32, 0.040, 0.0095, -4), (-15, 0.030, 0.008, 3), (3, 0.050, 0.010, 5),
    (19, 0.028, 0.0085, -3), (35, 0.045, 0.0095, 6), (52, 0.022, 0.008, 4)]
SIDE_LOCKS = [(82, 1.742), (-82, 1.742)]      # (angle at the root, lowest z)


def _surf(bvh, theta, z, off, c=Vector((0.0, -0.012, 0.0))):
    d = Vector((math.sin(theta), math.cos(theta), 0.0))
    o = Vector((c.x, c.y, z)) + d * 0.35
    hit = bvh.ray_cast(o, -d, 0.35)
    if hit[0] is None:
        return None
    return hit[0] + d * off


def build_strands5():
    from mathutils.bvhtree import BVHTree
    bvh = bvh_of(['KN_03_Hachimaki', 'KN_01_Hair', 'KN_14_Head'])
    bm = bmesh.new(); made = 0
    for deg, drop, w, sw in FRONT_STRANDS:
        th0 = math.radians(deg)
        zt = band_low(Vector((math.sin(th0), math.cos(th0), 0))) + HB_W      # band top at this angle
        ctrl = []
        for k, (dz, off) in enumerate(((0.030, 0.0025), (0.012, 0.004), (0.004, 0.005), (-0.010, 0.0045),
                                       (-drop * 0.6, 0.004), (-drop, 0.0035))):
            th = th0 + math.radians(sw) * k / 5
            p = _surf(bvh, th, zt + dz, off)
            if p is not None:
                ctrl.append(p)
        if len(ctrl) < 4:
            continue
        pts = catmull(ctrl, 12)
        n = len(pts)
        ws = [w * (1 - 0.75 * (i / (n - 1)) ** 1.3) for i in range(n)]
        ths = [0.0028 * (1 - 0.5 * i / (n - 1)) for i in range(n)]
        lens_tube(bm, pts, ws, ths, lambda p, i: (p - Vector((0, -0.012, p.z))).normalized(), sides=6, tip=True,
                  root_cap=True)
        made += 1
    for deg, zlow in SIDE_LOCKS:
        th0 = math.radians(deg)
        zb = band_low(Vector((math.sin(th0), math.cos(th0), 0)))
        ctrl = []
        for k, z in enumerate(np.linspace(zb + 0.008, zlow, 6)):
            th = th0 - math.copysign(math.radians(6), deg) * k / 5      # curls a little forward towards the cheek
            p = _surf(bvh, th, float(z), 0.0035 + 0.0015 * k / 5)
            if p is not None:
                ctrl.append(p)
        pts = catmull(ctrl, 12)
        n = len(pts)
        ws = [0.014 * (1 - 0.7 * (i / (n - 1)) ** 1.2) for i in range(n)]
        ths = [0.003 * (1 - 0.4 * i / (n - 1)) for i in range(n)]
        lens_tube(bm, pts, ws, ths, lambda p, i: (p - Vector((0, -0.012, p.z))).normalized(), sides=6, tip=True,
                  root_cap=True)
        made += 1
    bm.normal_update()
    # outward normals (strand cross-sections are closed tubes)
    for f in bm.faces:
        c = f.calc_center_median()
        if f.normal.dot(c - Vector((0, -0.012, 1.80))) < 0:
            f.normal_flip()
    return bm, made


def add_strands5():
    ob = bpy.data.objects['KN_01_HairClumps']
    me = ob.data
    if 'r5_n0' not in me:
        me['r5_n0'] = len(me.vertices)
    n0 = me['r5_n0']
    bm = bmesh.new(); bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    extra = [v for v in bm.verts if v.index >= n0]
    if extra:
        bmesh.ops.delete(bm, geom=extra, context='VERTS')
    sb, made = build_strands5()
    inv = RIG.matrix_world.inverted()
    defl = bm.verts.layers.deform.verify()
    gi = ob.vertex_groups['Head'].index
    vmap = {}
    for v in sb.verts:
        nv = bm.verts.new(inv @ v.co); nv[defl][gi] = 1.0; vmap[v] = nv
    nf = 0
    for f in sb.faces:
        nf_ = bm.faces.new([vmap[v] for v in f.verts]); nf_.smooth = True; nf_.material_index = 0; nf += 1
    sb.free()
    bm.to_mesh(me); bm.free(); me.update()
    set_rest_keep_wear(ob)
    return {'strands': made, 'faces_added': nf, 'tris_total': sum(len(p.vertices) - 2 for p in me.polygons)}


# hair iteration 2 (hair1_apose.png): thin pointed strands read as black drips on the white band, and the 14 mm side
# lock as a dark slash. Strands now 13-17 mm wide and 2 mm thick, rooted 4 cm up in the hair mass, blunt ends (35 %
# width, no point), fewer (6), stronger sideways sweep; only two pass the band's lower edge, by about 6 mm. Side locks
# 20 mm wide at the root, end higher (z 1.752), and lie 2.5 mm off the skin.
FRONT_STRANDS = [(-46, 0.022, 0.014, -10), (-28, 0.036, 0.016, -7), (-10, 0.026, 0.013, -4), (8, 0.040, 0.017, 6),
                 (26, 0.024, 0.014, 8), (44, 0.030, 0.015, 10)]
SIDE_LOCKS = [(82, 1.752), (-82, 1.752)]


def build_strands5():
    bvh = bvh_of(['KN_03_Hachimaki', 'KN_01_Hair', 'KN_14_Head'])
    bm = bmesh.new(); made = 0
    up = lambda p, i: (p - Vector((0, -0.012, p.z))).normalized()
    for deg, drop, w, sw in FRONT_STRANDS:
        th0 = math.radians(deg)
        zt = band_low(Vector((math.sin(th0), math.cos(th0), 0))) + HB_W
        ctrl = []
        for k, (dz, off) in enumerate(((0.040, 0.0015), (0.020, 0.0025), (0.006, 0.0035), (-0.008, 0.0035),
                                       (-drop * 0.6, 0.003), (-drop, 0.003))):
            p = _surf(bvh, th0 + math.radians(sw) * (k / 5) ** 1.5, zt + dz, off)
            if p is not None:
                ctrl.append(p)
        if len(ctrl) < 4:
            continue
        pts = catmull(ctrl, 12); n = len(pts)
        ws = [w * (0.75 + 0.25 * math.sin(math.pi * min(1, 0.3 + i / (n - 1)))) * (1 - 0.65 * i / (n - 1)) for i in range(n)]
        ths = [0.002] * n
        lens_tube(bm, pts, ws, ths, up, sides=6, tip=False, root_cap=True)
        made += 1
    for deg, zlow in SIDE_LOCKS:
        th0 = math.radians(deg)
        zb = band_low(Vector((math.sin(th0), math.cos(th0), 0)))
        ctrl = []
        for k, z in enumerate(np.linspace(zb + 0.010, zlow, 6)):
            th = th0 - math.copysign(math.radians(5), deg) * k / 5
            p = _surf(bvh, th, float(z), 0.0025)
            if p is not None:
                ctrl.append(p)
        pts = catmull(ctrl, 12); n = len(pts)
        ws = [0.020 * (1 - 0.7 * (i / (n - 1)) ** 1.1) for i in range(n)]
        ths = [0.0025] * n
        lens_tube(bm, pts, ws, ths, up, sides=6, tip=True, root_cap=True)
        made += 1
    bm.normal_update()
    for f in bm.faces:
        c = f.calc_center_median()
        if f.normal.dot(c - Vector((0, -0.012, 1.80))) < 0:
            f.normal_flip()
    return bm, made


_build_strands5_raw = build_strands5


def build_strands5():
    """the flip-by-centre test above turns the inner side of a flat ribbon inside out; recalc_face_normals instead"""
    bm, made = _build_strands5_raw()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm, made


# hair iteration 3 (review\r5_work\baked1_05_face_front.png): six evenly spaced strands of one length read as a row of
# black teeth on the band in 05 (the head is pitched down, so the band is seen from above). Now irregular, as in ref 3:
# two loose clusters off-centre (more on his left), different lengths and widths, swept sideways more.
FRONT_STRANDS = [(-40, 0.032, 0.013, -16), (-29, 0.016, 0.009, -12), (-8, 0.022, 0.010, -6),
                 (14, 0.044, 0.016, 12), (23, 0.026, 0.011, 17), (33, 0.012, 0.008, 20)]


# shoulder iteration 2 (review\r5_work\hump_sheet.png, hump_k70_sheet.png): hiding KN_07_SleeveL removes the lump in
# the heavy hit, so it is the sleeve root; flattening its top (TOP_FLAT up to 0.70) does not remove it, because in the
# heavy hit the arm swings forward across the chest and the BACK half of the root ring is what rises beside the neck.
# The back half of the root rows (behind the arm axis) is now pulled towards the axis by up to SLEEVE_BACK (at 0.2 m,
# fading to 0 at the gi seam 0.115 m and at 0.29 m) (proposed).
SLEEVE_BACK = 0.40
ARM_Y0 = -0.072


def flatten_sleeve_back(ob, sd, k=SLEEVE_BACK):
    sg = 1 if sd == 'r' else -1
    mw = RIG.matrix_world; mi = mw.inverted()
    n = 0
    for v in ob.data.vertices:
        p = mw @ v.co
        x = sg * p.x
        if not (0.115 < x < 0.29) or p.y >= ARM_Y0:
            continue
        b = math.sin(math.pi * (x - 0.115) / (0.29 - 0.115)) ** 1.2
        p.y = ARM_Y0 + (p.y - ARM_Y0) * (1 - k * b)
        v.co = mi @ p
        n += 1
    ob.data.update()
    set_rest_attr(ob)
    return n


def build_arms_r5(flat=TOP_FLAT5, back=SLEEVE_BACK):
    global SLEEVE4, ARM4
    SLEEVE4 = SLEEVE5; ARM4 = ARM5
    out = build_arms_r4(0.0, flat)
    for sd in 'rl':
        flatten_sleeve_back(bpy.data.objects['KN_06_SleeveR' if sd == 'r' else 'KN_07_SleeveL'], sd, back)
    return out
# shoulder iteration 3 (hump_b40_sheet.png -> hump_b65_sheet.png): back 0.40 halved the heavy-hit lump; back 0.65 with
# top 0.60 leaves only a thin edge behind the neck; the A-pose back view shows no tear. Values used for the saved file:
TOP_FLAT5 = 0.60
SLEEVE_BACK = 0.65


def build_arms_r5(flat=None, back=None):
    global SLEEVE4, ARM4
    flat = TOP_FLAT5 if flat is None else flat
    back = SLEEVE_BACK if back is None else back
    SLEEVE4 = SLEEVE5; ARM4 = ARM5
    out = build_arms_r4(0.0, flat)
    for sd in 'rl':
        flatten_sleeve_back(bpy.data.objects['KN_06_SleeveR' if sd == 'r' else 'KN_07_SleeveL'], sd, back)
    return out
