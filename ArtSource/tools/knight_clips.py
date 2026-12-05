# Builds the katana clips in KnightAnims.blend (D-025, D-026). Run inside Blender with this file open:
#   exec(open(r"D:\Unity\Rl boss game\ArtSource\tools\knight_clips.py").read())
# Every pose value below is (proposed): picked by eye, no published source.
# Blender space here: the knight faces -Y, its right is -X, up is +Z; 5.6 Blender units = 1.95 m in Unity.
import bpy, math
from mathutils import Vector, Matrix, Quaternion

sc = bpy.context.scene; vl = bpy.context.view_layer
arm = bpy.data.objects["HumanArmature"]; PB = arm.pose.bones
ctl = bpy.data.objects["SwordCtl"]; tR = bpy.data.objects["HandR_T"]; tL = bpy.data.objects["HandL_T"]
FPS = 24

def under(pb, name):
    while pb:
        if pb.name == name: return True
        pb = pb.parent
    return False

ORDER = list(PB)                                   # Blender lists pose bones parents first
UPPER = [pb for pb in ORDER if under(pb, "Abdomen")]
LEFT_HAND = [pb.name for pb in ORDER if under(pb, "Palm.L") or (pb.name.startswith("Thumb") and under(pb, "LowerArm.L"))]

def read_basis(action, frame):
    arm.animation_data.action = bpy.data.actions[action]; sc.frame_set(frame); vl.update()
    return {pb.name: (pb.location.copy(), pb.rotation_quaternion.copy(), pb.scale.copy()) for pb in ORDER}

BASE = read_basis("HumanArmature|HumanArmature|Idle_swordRight", 1)
LB = read_basis("HumanArmature|HumanArmature|Idle_swordLeft", 1)
for n in LEFT_HAND: BASE[n] = LB[n]

def apply_base(src=None):
    src = src or BASE
    for pb in ORDER:
        l, r, s = src[pb.name]; pb.location, pb.rotation_quaternion, pb.scale = l, r, s

# ---------- constraints: sword IK on the hands, leg IK on the lower legs (muted unless baking) ----------
def ensure_leg_ik():
    for side in ("L", "R"):
        pb = PB["LowerLeg." + side]
        c = pb.constraints.get("IK_leg") or pb.constraints.new('IK')
        c.name = "IK_leg"; c.target = arm; c.subtarget = "Foot." + side; c.chain_count = 2
        c.pole_target = arm; c.pole_subtarget = "PoleTarget." + side; c.pole_angle = math.radians(-90); c.mute = True
ensure_leg_ik()

def mute(sword, legs):
    for n in ("Palm.R", "Palm.L"): PB[n].constraints["IK_sword"].mute = not sword
    for n in ("LowerLeg.L", "LowerLeg.R"): PB[n].constraints["IK_leg"].mute = not legs

# ---------- key helpers ----------
def sword(frame, grip, b, d):
    b = Vector(b).normalized(); d = Vector(d); e = (d - d.dot(b) * b).normalized(); y = b.cross(e)
    m = Matrix((e, y, b)).transposed().to_4x4(); m.translation = Vector(grip)
    ctl.matrix_world = m
    ctl.keyframe_insert("location", frame=frame); ctl.keyframe_insert("rotation_quaternion", frame=frame)

def world_rot(pb, R, pivot_head=True):
    """Rotate a pose bone by R (armature space) about its head."""
    M = pb.matrix.copy(); h = M.translation.copy()
    pb.matrix = Matrix.Translation(h) @ R.to_4x4() @ Matrix.Translation(-h) @ M
    vl.update()

def spine(frame, twist=0.0, fwd=0.0, side=0.0):
    # twist + = turn to the knight's left; fwd + = lean forward; split over Abdomen and Torso
    R = (Matrix.Rotation(math.radians(twist), 3, 'Z') @ Matrix.Rotation(math.radians(fwd), 3, 'X') @ Matrix.Rotation(math.radians(side), 3, 'Y'))
    half = Quaternion().slerp(R.to_quaternion(), 0.5).to_matrix()
    for n in ("Abdomen", "Torso"):
        l, r, s = BASE[n]; PB[n].rotation_quaternion = r; vl.update()
        world_rot(PB[n], half)
        PB[n].keyframe_insert("rotation_quaternion", frame=frame)

def body(frame, down=0.0, lean_dir=(0, -1, 0), lean=0.0, feet=None):
    """Lower body for the quickstep: Body down and leaning toward lean_dir; feet moved by offsets (armature space)."""
    for n in ("Body", "Foot.L", "Foot.R"):
        l, r, s = BASE[n]; PB[n].location, PB[n].rotation_quaternion = l, r
    vl.update()
    b = PB["Body"]
    M = b.matrix.copy(); M.translation.z -= down; b.matrix = M; vl.update()
    d = Vector(lean_dir); axis = Vector((0, 0, 1)).cross(d)
    if lean and axis.length > 1e-6: world_rot(b, Matrix.Rotation(math.radians(lean), 3, axis.normalized()))
    for side, off in (feet or {}).items():
        f = PB["Foot." + side]; M = f.matrix.copy(); M.translation += Vector(off); f.matrix = M; vl.update()
    for n in ("Body", "Foot.L", "Foot.R"):
        PB[n].keyframe_insert("location", frame=frame); PB[n].keyframe_insert("rotation_quaternion", frame=frame)

def bake(name, length, keys_fn, sword_ik=True, leg_ik=False, base=None, loop=False):
    """Key controls with keys_fn, evaluate with IK every frame, then store plain bone keys (no constraints) in `name`."""
    mute(sword_ik, leg_ik)
    work = bpy.data.actions.new("Work_" + name); arm.animation_data.action = work
    apply_base(base)
    if ctl.animation_data is None: ctl.animation_data_create()
    old = bpy.data.actions.get("Ctl_" + name)
    if old: bpy.data.actions.remove(old)
    ctl.animation_data.action = bpy.data.actions.new("Ctl_" + name)
    keys_fn()
    cap, err = [], 0.0
    for f in range(length + 1):
        sc.frame_set(f); vl.update()
        cap.append({pb.name: pb.matrix.copy() for pb in ORDER})
        if sword_ik:
            for pb, t in ((PB["Palm.R"], tR), (PB["Palm.L"], tL)):
                err = max(err, ((arm.matrix_world @ pb.tail) - t.matrix_world.translation).length)
    mute(False, False)
    old = bpy.data.actions.get(name)
    if old: bpy.data.actions.remove(old)
    act = bpy.data.actions.new(name); act.use_fake_user = True
    arm.animation_data.action = act
    for f in range(length + 1):
        apply_base(base); vl.update()
        for pb in ORDER:
            pb.matrix = cap[f][pb.name]; vl.update()
            pb.keyframe_insert("location", frame=f); pb.keyframe_insert("rotation_quaternion", frame=f)
    bpy.data.actions.remove(work)
    act.frame_range = (0, max(1, length))
    return round(err, 4)

# ---------- poses ----------
CH = ((-0.30, -1.65, 2.65), (0.08, -0.92, 0.38), (0, 0, -1))      # middle guard: grip, blade direction, edge hint
results = {}

def n1():   # N1: diagonal cut from the right shoulder down to the lower left (was Katana_Light)
    sword(0, *CH)
    sword(7, (-0.85, -0.90, 3.75), (-0.25, 0.45, 0.85), (0.5, -1.0, 0.6))
    sword(8, (-0.45, -1.75, 3.30), (0.55, -0.80, 0.25), (0.6, -0.2, -0.8))
    sword(10, (0.35, -1.45, 2.30), (0.55, -0.45, -0.70), (0.7, 0.0, -0.7))
    sword(17, *CH)
    spine(0); spine(7, -25, -3); spine(10, 20, 10); spine(17)
def n2():   # N2: rising cut from the lower left up to the upper right
    sword(0, *CH)
    sword(6, (0.45, -1.10, 2.25), (0.45, 0.30, -0.85), (-0.6, -0.2, 0.8))
    sword(7, (0.05, -1.50, 2.95), (-0.30, -0.90, 0.30), (-0.7, 0.0, 0.7))
    sword(9, (-0.70, -1.35, 3.80), (-0.55, -0.35, 0.75), (-0.6, 0.3, 0.7))
    sword(12, (-0.45, -1.50, 3.20), (-0.20, -0.80, 0.55), (-0.9, 0.0, -0.4))
    sword(14, (-0.33, -1.61, 2.80), (0.00, -0.85, 0.50), (-0.4, -0.2, -0.9))   # mid-roll key: the edge turns over the side, keeps the left hand on the grip
    sword(16, *CH)
    spine(0); spine(6, 22, 6); spine(9, -22, -4); spine(16)
def n3():   # N3: flat cut from right to left at chest height
    sword(0, *CH)
    sword(6, (-1.00, -0.80, 3.05), (-0.75, 0.65, 0.05), (0.3, -1.0, 0.0))
    sword(7, (-0.35, -1.50, 3.05), (0.10, -0.99, 0.02), (1.0, 0.0, 0.0))
    sword(9, (0.60, -1.00, 3.00), (0.80, 0.55, 0.00), (0.3, 1.0, 0.0))
    sword(17, *CH)
    spine(0); spine(6, -35, 0); spine(9, 35, 4); spine(17)
def n4():   # N4 finisher: pull back, then a lunging thrust
    sword(0, *CH)
    sword(10, (-0.55, -0.35, 2.85), (0.05, -0.99, 0.08), (0, 0, -1))
    sword(11, (-0.25, -1.70, 3.00), (0.05, -0.99, 0.05), (0, 0, -1))
    sword(13, (-0.20, -1.90, 3.00), (0.04, -0.99, 0.04), (0, 0, -1))
    sword(26, *CH)
    spine(0); spine(10, -15, -6); spine(13, 5, 28); spine(26)
def heavy():
    sword(0, *CH)
    sword(8, (-0.15, -0.70, 4.90), (0, 0.55, 0.83), (0, -1.0, 0.4))
    sword(11, (-0.15, -0.50, 5.00), (0, 0.80, 0.60), (0, -0.5, 1.0))
    sword(12, (-0.15, -1.40, 4.50), (0, -0.55, 0.83), (0, -1.0, -0.3))
    sword(14, (-0.15, -1.70, 2.40), (0, -0.75, -0.66), (0, 0.0, -1.0))
    sword(26, *CH)
    spine(0); spine(8, 0, -8); spine(11, 0, -12); spine(12); spine(14, 0, 20); spine(26)
def hold():
    sword(0, *CH); sword(40, (-0.30, -1.65, 2.60), (0.08, -0.93, 0.33), (0, 0, -1)); sword(80, *CH)
    spine(0); spine(40, 0, 2); spine(80)
def block():
    for f in (0, 1): sword(f, (0.05, -1.50, 3.00), (-0.35, -0.30, 0.89), (0, -1, 0)); spine(f, -10)
def stagger():  # guard broken: sword knocked up and out to the right, body thrown back, slow return
    sword(0, *CH)
    sword(4, (-0.95, -0.55, 3.90), (-0.45, 0.35, 0.82), (-0.3, -1.0, 0.2))
    sword(20, (-0.80, -0.75, 3.55), (-0.35, 0.10, 0.93), (-0.3, -1.0, 0.0))
    sword(29, *CH)
    spine(0); spine(4, -15, -22, 6); spine(20, -10, -14, 4); spine(29)

DIRS = {"F": (0, -1, 0), "B": (0, 1, 0), "L": (1, 0, 0), "R": (-1, 0, 0)}
def quickstep(k):
    d = Vector(DIRS[k])
    lead, trail = {"F": ("R", "L"), "B": ("L", "R"), "L": ("L", "R"), "R": ("R", "L")}[k]
    lean = {"F": 16, "B": -8, "L": 12, "R": 12}[k]          # backstep leans away (weight back), not into the move
    def keys():
        hold_pose()
        body(0)
        body(2, 0.35, d, lean * 0.6)
        body(6, 0.50, d, lean, {lead: d * 0.55, trail: -d * 0.35})
        body(8, 0.40, d, lean * 0.5, {lead: d * 0.30, trail: -d * 0.15})
        body(10)
    return keys
def hold_pose():
    sword(0, *CH); spine(0)

results["Katana_N1"] = bake("Katana_N1", 17, n1)
results["Katana_N2"] = bake("Katana_N2", 16, n2)
results["Katana_N3"] = bake("Katana_N3", 17, n3)
results["Katana_N4"] = bake("Katana_N4", 26, n4)
results["Katana_Heavy"] = bake("Katana_Heavy", 26, heavy)
results["Katana_Hold"] = bake("Katana_Hold", 80, hold)
results["Katana_Block"] = bake("Katana_Block", 1, block)
results["Katana_Stagger"] = bake("Katana_Stagger", 29, stagger)
for k in "FBLR":
    results["Katana_Step" + k] = bake("Katana_Step" + k, 10, quickstep(k), sword_ik=True, leg_ik=True)
for n in ("Katana_Light", "Ctl_Katana_Light"):
    a = bpy.data.actions.get(n)
    if a: bpy.data.actions.remove(a)
mute(False, False)
arm.animation_data.action = bpy.data.actions["Katana_Hold"]; sc.frame_set(0)
