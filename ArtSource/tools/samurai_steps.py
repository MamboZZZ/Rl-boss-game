# Quickstep clips for the samurai (D-028, student asked for a better quickstep, 2026-12-05). Run in SamuraiRig.blend.
# The game moves the fighter (dodge 0.25 s at 9 m/s, ArenaConfig); these clips only shape the legs and hips, in place.
# The upper body comes from the hold layer in FighterView, so only pelvis and legs are made here.
# One clip per direction (F, B, L, R): from the idle stance the hips drop and lean, the lead foot reaches toward the
# step and the trail foot pushes off, the low point is held to frame 9 (0.30 s = end of the dodge), then the feet
# gather back into the stance by frame 14. Feet are placed by a 2-bone IK per leg; the result is baked to plain keys.
# Every number is (proposed), set by eye; no published source.
import bpy, math
from mathutils import Vector, Matrix

S = bpy.context.scene
rig = bpy.data.objects["SamuraiRig"]
DIRS = {"F": Vector((0, -1, 0)), "B": Vector((0, 1, 0)), "L": Vector((1, 0, 0)), "R": Vector((-1, 0, 0))}   # rig space: front = -Y
LEAN = {"F": 14.0, "B": -6.0, "L": 10.0, "R": 10.0}       # degrees into the step (the back-step keeps the weight back)
LEGS = ["pelvis", "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r"]
LENGTH = 14
# (frame, hips down m, lean share, hips shift toward the step m, lead reach, lead lift, trail reach, trail lift)
KEYS = [(0, 0.00, 0.0, 0.00, 0.00, 0.00, 0.00, 0.00),
        (3, 0.08, 0.5, 0.04, 0.22, 0.09, 0.00, 0.00),
        (6, 0.16, 1.0, 0.10, 0.50, 0.00, -0.28, 0.00),
        (9, 0.17, 0.8, 0.10, 0.50, 0.00, -0.12, 0.05),
        (11, 0.10, 0.4, 0.05, 0.32, 0.00, 0.00, 0.03),
        (14, 0.00, 0.0, 0.00, 0.00, 0.00, 0.00, 0.00)]
BASE = ("SRK_Sword_Idle", 1)

def assign(a):
    rig.animation_data_create(); rig.animation_data.action = a
    if a is not None and a.slots: rig.animation_data.action_slot = a.slots[0]

def lerp_keys(f):
    for a, b in zip(KEYS, KEYS[1:]):
        if a[0] <= f <= b[0]:
            t = (f - a[0]) / (b[0] - a[0]); t = t * t * (3 - 2 * t)         # smoothstep between keys
            return [x + (y - x) * t for x, y in zip(a[1:], b[1:])]
    return list(KEYS[-1][1:])

def empty(name):
    o = bpy.data.objects.get(name) or bpy.data.objects.new(name, None)
    if o.name not in S.collection.objects: S.collection.objects.link(o)
    o.parent = None; o.empty_display_size = 0.05; return o

def setup(base):
    """IK on each calf (target + pole empties) and foot rotation from the target. Pole angle chosen so the base pose is kept."""
    pb = rig.pose.bones; W = rig.matrix_world; out = {}
    for s in "lr":
        t = empty(f"StepFoot_{s}"); p = empty(f"StepPole_{s}")
        t.matrix_world = W @ base["M"][f"foot_{s}"]
        knee = base["M"][f"calf_{s}"].translation
        p.matrix_world = W @ Matrix.Translation(knee + Vector((0, -0.6, 0)) + Vector((0.2 if s == "l" else -0.2, 0, 0)))
        for bn, kind in ((f"calf_{s}", 'IK'), (f"foot_{s}", 'COPY_ROTATION')):
            old = pb[bn].constraints.get("step_" + kind)
            if old: pb[bn].constraints.remove(old)
            c = pb[bn].constraints.new(kind); c.name = "step_" + kind; c.target = t
            if kind == 'IK': c.pole_target = p; c.chain_count = 2; c.use_tail = True
        best = None
        for ang in range(-180, 180, 15):
            pb[f"calf_{s}"].constraints["step_IK"].pole_angle = math.radians(ang)
            bpy.context.view_layer.update()
            err = (pb[f"calf_{s}"].matrix.translation - knee).length
            if best is None or err < best[0]: best = (err, ang)
        pb[f"calf_{s}"].constraints["step_IK"].pole_angle = math.radians(best[1]); out[s] = best
    return out

def teardown():
    for pbn in rig.pose.bones:
        for c in list(pbn.constraints):
            if c.name.startswith("step_"): pbn.constraints.remove(c)
    for n in ("StepFoot_l", "StepFoot_r", "StepPole_l", "StepPole_r"):
        o = bpy.data.objects.get(n)
        if o: bpy.data.objects.remove(o)

def read_base():
    assign(bpy.data.actions[BASE[0]]); S.frame_set(BASE[1])
    pb = rig.pose.bones
    basis = {b.name: (tuple(b.location), tuple(b.rotation_quaternion), tuple(b.scale)) for b in pb}
    M = {b.name: b.matrix.copy() for b in pb}
    assign(None)
    return {"basis": basis, "M": M}

def build(write):
    """write(name, frames) is samurai_export.write. Returns the IK pole angles and the largest foot miss (m)."""
    base = read_base()
    pb = rig.pose.bones; W = rig.matrix_world; up = Vector((0, 0, 1))
    def reset():
        for b in pb:
            l, q, s = base["basis"][b.name]; b.location = l; b.rotation_quaternion = q; b.scale = s
    reset(); bpy.context.view_layer.update()
    poles = setup(base); report = {"poles": poles}
    for k, d in DIRS.items():
        lead = "l" if base["M"]["foot_l"].translation.dot(d) >= base["M"]["foot_r"].translation.dot(d) else "r"
        trail = "r" if lead == "l" else "l"
        frames = []; miss = 0.0
        for f in range(LENGTH + 1):
            down, lean, shift, lr, ll, tr, tl = lerp_keys(f)
            reset()
            P = base["M"]["pelvis"].copy()
            ang = math.radians(LEAN[k] * lean)
            R = Matrix.Rotation(ang, 4, up.cross(d)) if abs(ang) > 1e-6 else Matrix.Identity(4)
            pos = P.translation + d * shift - Vector((0, 0, down))
            P = Matrix.Translation(pos) @ R @ Matrix.Translation(-P.translation) @ P
            pb["pelvis"].matrix = P
            for s, reach, lift in ((lead, lr, ll), (trail, tr, tl)):
                F = base["M"][f"foot_{s}"].copy(); F.translation += d * reach + Vector((0, 0, lift))
                bpy.data.objects[f"StepFoot_{s}"].matrix_world = W @ F
            bpy.context.view_layer.update()
            fr = dict(base["basis"])
            for n in LEGS:
                m = rig.convert_space(pose_bone=pb[n], matrix=pb[n].matrix, from_space='POSE', to_space='LOCAL')
                loc, q, sc = m.decompose(); fr[n] = (tuple(loc), tuple(q), tuple(sc))
            for s in "lr":
                want = (W.inverted() @ bpy.data.objects[f"StepFoot_{s}"].matrix_world).translation
                miss = max(miss, (pb[f"foot_{s}"].matrix.translation - want).length)
            frames.append(fr)
        # the baked keys are applied without the IK, so the stored local values must stand alone: parents first (LEGS order)
        write("SRK_Step_" + k, frames)
        report[k] = {"lead": lead, "foot_miss_cm": round(miss * 100, 2)}
    teardown(); reset(); assign(None)
    return report
