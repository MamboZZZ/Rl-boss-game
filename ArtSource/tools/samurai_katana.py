# Katana pass for the new rig (D-028 draft). Run in SamuraiRig.blend after samurai_rig.py and samurai2.py, with Katana
# and Saya appended from ArtSource/Katana.blend (katana axes: blade +Z from the tsuba at z = 0, cutting edge +X, grip
# from z = -0.02 to -0.26).
# (2026-12-14: samurai2.py and Katana.blend were removed from the working tree in the cleanup; their results are already
# baked into SamuraiRig.blend. To re-run this pass from scratch, restore them from the git history.)
# 1. The katana hangs from the weapon_r bone: blade along the thumb side of the fist, edge on the knuckle side (the
#    handshake grip, rotated with the hand), right palm at z = -0.06 on the grip.
# 2. Two hands on the grip, as in the video's "put the hand on the sword first, then bend the arm": the left target is
#    the right hand reflected through the blade's own plane (blade axis + edge) and slid 0.13 m toward the pommel. The
#    UAL sword clips are one-handed, so the right hand is often too far out for the left arm; bake_clip then slides the
#    katana (and both hand targets) toward the shoulders until both arms reach, keeps its angle, and lets a 2-bone IK
#    bend each arm. The hands copy the targets' rotation; the left fingers copy the right fingers' curl, mirrored.
#    The result is baked into a copy of the clip (SRK_<clip>), so no grip constraint is needed in Unity.
# 3. Saya on the left hip, through the obi, mouth forward and edge up.
# Every number is (proposed), set by eye.
import bpy, math
from mathutils import Matrix, Vector, Quaternion

S = bpy.context.scene
rig = bpy.data.objects["SamuraiRig"]
kat = bpy.data.objects["Katana"]; saya = bpy.data.objects["Saya"]
RIGHT_PALM_Z, LEFT_SLIDE = -0.06, -0.13
KATANA_LEN = 1.40        # total length, pommel to tip (m); student's choice 2026-12-04 (Katana.blend is 1.04 m)
MIN_FRONT = 0.36         # grip centre at least this far in front of the chest bone (m)
MAX_SIDE = 0.10          # and at most this far to either side of the chest centre (m)
LEFT_LOCAL = None        # the character's left in spine_03 bone space
FRONT_LOCAL = None       # the character's front in spine_03 bone space, set in run()
HRk = HLk = None; REACH = {}

def set_grip(on):
    for p in rig.pose.bones:
        for c in p.constraints:
            if c.name.startswith("grip_"): c.mute = not on

def assign(a):
    rig.animation_data_create(); rig.animation_data.action = a
    if a is not None and a.slots: rig.animation_data.action_slot = a.slots[0]

def rest_pose():
    assign(None)
    for pb in rig.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
    set_grip(False)
    bpy.context.view_layer.update()

def place_scabbard_bone():
    ctx_w = bpy.context.window_manager.windows[0]
    area = next(a for a in ctx_w.screen.areas if a.type == 'VIEW_3D')
    for o in bpy.context.view_layer.objects: o.select_set(False)
    bpy.context.view_layer.objects.active = rig; rig.select_set(True)
    with bpy.context.temp_override(window=ctx_w, area=area, screen=ctx_w.screen, active_object=rig, object=rig):
        bpy.ops.object.mode_set(mode='EDIT')
        b = rig.data.edit_bones["scabbard"]
        b.head = (0.135, -0.16, 1.09); b.tail = (0.26, 0.30, 0.83); b.roll = 0.0     # mouth at the front of the left hip, tip back and down
        bpy.ops.object.mode_set(mode='OBJECT')

def mount(obj, bone, local):
    """Parent obj to a bone so that, in the rest pose, its matrix in rig space is `local`."""
    obj.parent = rig; obj.parent_type = 'BONE'; obj.parent_bone = bone
    bpy.context.view_layer.update()
    obj.matrix_world = rig.matrix_world @ local
    bpy.context.view_layer.update()

def FINGERS_L():
    return [b.name for b in rig.data.bones if b.name.endswith("_l") and "leaf" not in b.name
            and any(b.name.startswith(k) for k in ("index", "middle", "ring", "pinky", "thumb"))]

def resize_katana():
    """Stretch Katana and Saya along their own z so the katana is KATANA_LEN long. Only the length changes (blade,
    grip and saya by one factor; the tsuba, z in [-0.02, 0], keeps its thickness), so the hands still fit the grip.
    The applied factor is stored on each mesh, so running this again is safe."""
    k = (KATANA_LEN - 0.02) / (0.775 + 0.242)           # Katana.blend: tip at z 0.775, pommel at z -0.262
    for o, split in ((kat, True), (saya, False)):
        me = o.data; rel = k / me.get("len_k", 1.0)
        if abs(rel - 1) < 1e-6: continue
        for v in me.vertices:
            z = v.co.z
            if z > 0: v.co.z = z * rel
            elif split and z < -0.02: v.co.z = -0.02 + (z + 0.02) * rel
        me["len_k"] = k; me.update()
    zs = [v.co.z for v in kat.data.vertices]
    return round(max(zs) - min(zs), 3), round(max(zs), 3)

def run():
    global HRk, HLk, REACH, BLADE_Z
    tip = resize_katana()[1]
    BLADE_Z = [0.08 + (tip - 0.09) * i / 12 for i in range(13)]     # 13 test points, tsuba side to tip
    rest_pose(); place_scabbard_bone(); rest_pose()
    pb = rig.pose.bones
    # 1. katana: rig-space axes (rest) x = edge = hand direction (outward), z = blade = thumb side (forward = -Y)
    wr = rig.data.bones["weapon_r"]; hr = rig.data.bones["hand_r"]
    edge = (hr.tail_local - hr.head_local).normalized()
    blade = (wr.tail_local - wr.head_local).normalized()
    edge = (edge - edge.dot(blade) * blade).normalized()
    R = Matrix((edge, blade.cross(edge), blade)).transposed().to_4x4()
    K = Matrix.Translation(wr.head_local) @ R @ Matrix.Translation((0, 0, -RIGHT_PALM_Z))
    mount(kat, "weapon_r", K)
    # 3. saya on the scabbard bone: +Z along the bone (mouth at the head), edge (+X) up
    sb = rig.data.bones["scabbard"]
    z = (sb.tail_local - sb.head_local).normalized(); x = Vector((0, 0, 1)); x = (x - x.dot(z) * z).normalized()
    mount(saya, "scabbard", Matrix.Translation(sb.head_local) @ Matrix((x, z.cross(x), z)).transposed().to_4x4())

    # 2. hand targets (left fixed in katana space), poles, constraints
    MR = rig.data.bones["hand_r"].matrix_local; ML = rig.data.bones["hand_l"].matrix_local
    D = (Matrix.Diagonal((-1, 1, 1, 1)) @ MR).inverted() @ ML        # left = mirror(right) @ D in the rest pose
    HRk = K.inverted() @ MR
    HLk = Matrix.Translation((0, 0, LEFT_SLIDE)) @ Matrix.Diagonal((1, -1, 1, 1)) @ HRk @ D
    global FRONT_LOCAL
    global LEFT_LOCAL
    FRONT_LOCAL = (rig.data.bones["spine_03"].matrix_local.to_3x3().inverted() @ Vector((0, -1, 0))).normalized()
    LEFT_LOCAL = (rig.data.bones["spine_03"].matrix_local.to_3x3().inverted() @ Vector((1, 0, 0))).normalized()
    REACH = {s: rig.data.bones["upperarm_" + s].length + rig.data.bones["lowerarm_" + s].length for s in "lr"}
    gl = bpy.data.objects.get("GripL")
    if gl: bpy.data.objects.remove(gl)
    tgt = {}
    for s, sx in (("l", 1), ("r", -1)):
        t = bpy.data.objects.get(f"Hand{s.upper()}_T") or bpy.data.objects.new(f"Hand{s.upper()}_T", None)
        if t.name not in S.collection.objects: S.collection.objects.link(t)
        t.parent = None; t.empty_display_size = 0.05; t.rotation_mode = 'QUATERNION'; tgt[s] = t
        pole = bpy.data.objects.get(f"Pole{s.upper()}") or bpy.data.objects.new(f"Pole{s.upper()}", None)
        if pole.name not in S.collection.objects: S.collection.objects.link(pole)
        pole.empty_display_size = 0.05
        mount(pole, "spine_03", Matrix.Translation((0.75 * sx, -0.05, 1.0)))     # elbows point out and down, never back into the body
    def con(bone, kind, name):
        p = pb[bone]
        if name in p.constraints: p.constraints.remove(p.constraints[name])
        c = p.constraints.new(kind); c.name = name; return c
    for s in "lr":
        ik = con("lowerarm_" + s, 'IK', "grip_ik"); ik.target = tgt[s]; ik.pole_target = bpy.data.objects[f"Pole{s.upper()}"]
        ik.chain_count = 2; ik.pole_angle = math.radians(-90); ik.use_tail = True
        cr = con("hand_" + s, 'COPY_ROTATION', "grip_rot"); cr.target = tgt[s]; cr.owner_space = cr.target_space = 'WORLD'
    diag = [round(D[i][i], 3) for i in range(3)]
    neg = min(range(3), key=lambda i: diag[i])                     # the mirrored axis keeps its rotation, the other two flip
    inv = [i != neg for i in range(3)]
    for f in FINGERS_L():
        c = con(f, 'COPY_ROTATION', "grip_fingers"); c.target = rig; c.subtarget = f[:-2] + "_r"
        c.owner_space = c.target_space = 'LOCAL'; c.mix_mode = 'REPLACE'
        c.invert_x, c.invert_y, c.invert_z = inv
    set_grip(False)
    return {"D": diag, "reach": {k: round(v, 3) for k, v in REACH.items()}}

def channelbags(act):
    return [cb for l in act.layers for st in l.strips for cb in st.channelbags]

def bake_clip(src_name, out_name, reach_k=0.95, fix_blade=True):
    """Two-handed copy of a one-handed clip (header, step 2). Per frame:
    a) katana on the clip's right hand, left target on the grip;
    b) grip moved toward the body's centre line (at most MAX_SIDE to either side), at least MIN_FRONT in front of the
       chest, and within reach of both shoulders (reach wins);
    c) with the IK on: if an arm's centre line is inside the body, try small extra moves of the grip (forward, toward
       the left, down) and keep the smallest that clears it;
    d) blade out of the body: turn katana and hands about the right palm by the smallest angle that clears it."""
    src = bpy.data.actions[src_name]
    W = rig.matrix_world
    f0, f1 = [int(round(x)) for x in src.frame_range]
    base = {}; frames = {}
    st = dict(shifted=0, arm_pushed=0, arm_still_inside=0, blade_in_body=0, not_fixed=0)
    set_grip(False); assign(src)
    for f in range(f0, f1 + 1):                                   # a) and b), from the clip's own pose
        S.frame_set(f)
        pbs = rig.pose.bones
        MRw = W @ pbs["hand_r"].matrix
        L = MRw @ HRk.inverted() @ HLk; Rm = MRw.copy()
        ch = W @ pbs["spine_03"].matrix
        fw = (ch.to_3x3() @ FRONT_LOCAL).normalized(); lat = (ch.to_3x3() @ LEFT_LOCAL).normalized(); cpt = ch.translation
        sh = {s: W @ pbs["upperarm_" + s].head for s in "lr"}
        v = Vector()
        def reach():
            nonlocal v
            for s, T in (("l", L), ("r", Rm)):
                d = (T.translation + v) - sh[s]
                over = d.length - reach_k * REACH[s]
                if over > 0: v -= d.normalized() * over
        for _ in range(4):
            reach()
            gc = (L.translation + Rm.translation) * 0.5 + v - cpt
            side = gc.dot(lat)
            if abs(side) > MAX_SIDE: v -= lat * (side - math.copysign(MAX_SIDE, side))
            depth = gc.dot(fw)
            if depth < MIN_FRONT: v += fw * (MIN_FRONT - depth)
        reach()
        if v.length > 1e-4: st["shifted"] += 1
        L, Rm = Matrix.Translation(v) @ L, Matrix.Translation(v) @ Rm
        if fix_blade:
            tree = body_tree(); K0 = Rm @ HRk.inverted()
            if blade_hits(tree, K0):
                st["blade_in_body"] += 1
                c = K0 @ Vector((0, 0, RIGHT_PALM_Z)); bl = (K0.to_3x3() @ Vector((0, 0, 1))).normalized()
                axes = [Vector((0, 0, 1)), bl.cross(Vector((0, 0, 1))).normalized()]
                rot = None
                for deg in range(5, 95, 5):
                    for ax in axes:
                        for sgn in (1, -1):
                            Rt = Matrix.Translation(c) @ Matrix.Rotation(math.radians(sgn * deg), 4, ax) @ Matrix.Translation(-c)
                            if not blade_hits(tree, Rt @ K0): rot = Rt; break
                        if rot: break
                    if rot: break
                if rot: L, Rm = rot @ L, rot @ Rm
                else: st["not_fixed"] += 1
        # the blade turn can move a target out of reach again: slide both back toward the shoulders
        for _ in range(3):
            for s_, T in (("l", L), ("r", Rm)):
                d = T.translation - sh[s_]
                over = d.length - reach_k * REACH[s_]
                if over > 0:
                    mv = Matrix.Translation(-d.normalized() * over); L, Rm = mv @ L, mv @ Rm
        base[f] = (L, Rm)
        frames[f] = (fw, lat)
    # c) and d), with the IK on
    tL, tR = bpy.data.objects["HandL_T"], bpy.data.objects["HandR_T"]
    moves = sorted({(a, b, c) for a in (0, 0.04, 0.08, 0.12, 0.16, 0.2, 0.24) for b in (-0.1, -0.05, 0, 0.05, 0.1)
                    for c in (-0.05, 0, 0.05, 0.1)}, key=lambda m: abs(m[0]) + abs(m[1]) + abs(m[2]))
    # if moving the grip is not enough: turn the chest about the spine and raise the shoulder(s) forward (clavicles)
    body = sorted([(t, cl, cr) for t in (0, 15, -15, 30, -30, 40, -40) for cl in (0, 15, 30) for cr in (0, 15, 30)],
                  key=lambda x: abs(x[0]) / 10 + x[1] / 10 + x[2] / 10)
    cands = [((0, 0, 0), m) for m in moves] + [(bd, m) for bd in body[1:] for m in ((0, 0, 0), (0.08, 0, 0))]
    TW = ("spine_02", "spine_03"); CL = ("clavicle_l", "clavicle_r")
    bones = ["upperarm_l", "lowerarm_l", "hand_l", "upperarm_r", "lowerarm_r", "hand_r", *TW, *CL] + FINGERS_L()
    set_grip(True)
    out = {}
    for f in range(f0, f1 + 1):
        L0, R0 = base[f]; fw, lat = frames[f]
        S.frame_set(f); bpy.context.view_layer.update()
        q0 = {b: rig.pose.bones[b].rotation_quaternion.copy() for b in TW + CL}
        def twist(bd):                                     # chest turn split over two spine bones; clavicles about their x
            t, cl, cr = bd
            for b in TW: rig.pose.bones[b].rotation_quaternion = q0[b] @ Quaternion((0, 1, 0), math.radians(t / 2))
            for b, d in zip(CL, (cl, cr)): rig.pose.bones[b].rotation_quaternion = q0[b] @ Quaternion((1, 0, 0), math.radians(d))
            bpy.context.view_layer.update()
        best = None; cur_t = None
        for k, (t, (a, b, c)) in enumerate(cands):
            if t != cur_t:
                twist(t)
                if cur_t is None or t[0] != cur_t[0]: tree = body_tree()
                cur_t = t
            off = Matrix.Translation(fw * a + lat * b - Vector((0, 0, c)))
            tL.matrix_world = off @ L0; tR.matrix_world = off @ R0; bpy.context.view_layer.update()
            n = arm_inside(tree)
            # the left hand must still reach its grip (a grip move can put it out of reach)
            hl = W @ rig.pose.bones["hand_l"].head
            if (hl - tL.matrix_world.translation).length > 0.01: n += 100
            hr_ = W @ rig.pose.bones["hand_r"].head        # and the right hand its own target (the katana hangs from it)
            if (hr_ - tR.matrix_world.translation).length > 0.01: n += 100
            if blade_hits(tree, kat.matrix_world): n += 50
            if best is None or n < best[0]: best = (n, off, k, t)
            if n == 0: break
        if best[2] > 0: st["arm_pushed"] += 1
        if best[0] > 0: st["arm_still_inside"] += 1
        L, Rm = best[1] @ L0, best[1] @ R0
        twist(best[3])
        tL.matrix_world = L; tR.matrix_world = Rm; bpy.context.view_layer.update()
        out[f] = {b: rig.convert_space(pose_bone=rig.pose.bones[b], matrix=rig.pose.bones[b].matrix, from_space='POSE', to_space='LOCAL') for b in bones}
    set_grip(False)
    if out_name in bpy.data.actions: bpy.data.actions.remove(bpy.data.actions[out_name])
    act = src.copy(); act.name = out_name; act.use_fake_user = True
    for cb in channelbags(act):
        for fc in list(cb.fcurves):
            if any(fc.data_path.startswith(f'pose.bones["{b}"]') for b in bones): cb.fcurves.remove(fc)
        for b in bones:
            curves = {(p, i): cb.fcurves.new(f'pose.bones["{b}"].{p}', index=i)
                      for p, n in (("location", 3), ("rotation_quaternion", 4), ("scale", 3)) for i in range(n)}
            prev = None
            for f in range(f0, f1 + 1):
                loc, q, sc = out[f][b].decompose()
                if prev is not None and prev.dot(q) < 0: q.negate()      # keep quaternions on one side so they blend smoothly
                prev = q
                vals = {"location": loc, "rotation_quaternion": q, "scale": sc}
                for (p, i), fc in curves.items(): fc.keyframe_points.insert(f, vals[p][i], options={'FAST'})
            for fc in curves.values(): fc.update()
    assign(act)
    bpy.data.objects["BodyProxy"].hide_set(True)
    return dict(clip=out_name, frames=f1 - f0 + 1, **st)

# ---------- blade-in-body check (video step 3): test points along the blade against the reference body ----------
from mathutils.bvhtree import BVHTree
BLADE_Z = [0.08 + 0.69 * i / 9 for i in range(10)]     # tsuba side to tip, katana space
_mask = None

def body_tree():
    """BVH of the reference body (BodyProxy) in world space for the current frame, arms and hands left out (they hold
    the katana, so they are expected to touch it)."""
    global _mask
    px = bpy.data.objects["BodyProxy"]; px.hide_set(False)
    dg = bpy.context.evaluated_depsgraph_get(); ev = px.evaluated_get(dg); me = ev.to_mesh()
    if _mask is None:
        gi = {g.index: g.name for g in px.vertex_groups}
        armish = ("clavicle", "upperarm", "lowerarm", "hand", "index", "middle", "ring", "pinky", "thumb")
        dom = []
        for v in px.data.vertices:
            n = gi.get(max(v.groups, key=lambda g: g.weight).group) if v.groups else ""
            dom.append(n.startswith(armish))
        _mask = [list(p.vertices) for p in px.data.polygons if not any(dom[i] for i in p.vertices)]
    M = px.matrix_world
    verts = [M @ v.co for v in me.vertices]
    ev.to_mesh_clear()
    return BVHTree.FromPolygons(verts, _mask)

def blade_hits(tree, K):
    n = 0
    for z in BLADE_Z:
        p = K @ Vector((0, 0, z))
        co, nrm, _, d = tree.find_nearest(p)
        if co is not None and (p - co).dot(nrm) < 0: n += 1
    return n

def check_clip(name):
    """Frames of a clip where any blade point is inside the body (katana as mounted on the right hand)."""
    assign(bpy.data.actions[name]); f0, f1 = [int(round(x)) for x in bpy.data.actions[name].frame_range]
    bad = []
    for f in range(f0, f1 + 1):
        S.frame_set(f); bpy.context.view_layer.update()
        if blade_hits(body_tree(), kat.matrix_world): bad.append(f)
    bpy.data.objects["BodyProxy"].hide_set(True)
    return bad

# ---------- arm-in-body check: points along each arm's centre line, against the body without the arms ----------
ARM_R = 0.045            # about the forearm/upper-arm radius of the reference body (m)

def arm_points(side):
    pbs = rig.pose.bones; W = rig.matrix_world; pts = []
    for bn, t0 in (("upperarm_" + side, 0.35), ("lowerarm_" + side, 0.0)):
        p = pbs[bn]; a, b = W @ p.head, W @ p.tail
        for i in range(6):
            t = t0 + (1 - t0) * i / 5
            pts.append(a.lerp(b, t))
    return pts

def arm_hits(tree, sides="lr"):
    n = 0
    for s in sides:
        for p in arm_points(s):
            co, nrm, _, d = tree.find_nearest(p)
            if co is None: continue
            signed = (p - co).dot(nrm)
            if signed < ARM_R: n += 1           # centre line inside the body, or closer to it than the arm is thick
    return n

def check_arms(name):
    assign(bpy.data.actions[name]); f0, f1 = [int(round(x)) for x in bpy.data.actions[name].frame_range]
    bad = []
    for f in range(f0, f1 + 1):
        S.frame_set(f); bpy.context.view_layer.update()
        if arm_hits(body_tree()): bad.append(f)
    bpy.data.objects["BodyProxy"].hide_set(True)
    return bad

def arm_inside(tree, margin=0.0):
    """Number of arm centre-line points inside the body (both arms)."""
    n = 0
    for s in "lr":
        for p in arm_points(s):
            co, nrm, _, d = tree.find_nearest(p)
            if co is not None and (p - co).dot(nrm) < margin: n += 1
    return n
