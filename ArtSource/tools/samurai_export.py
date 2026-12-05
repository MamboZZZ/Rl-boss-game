# Samurai export for Unity (D-028). Run in SamuraiRig.blend after samurai_katana.py has baked the SRK_ clips.
# 1. build_clips(): one action per clip that FighterView plays, named as the knight's clips (FighterView.Knight.cs), so the
#    view code keeps its clip names. A clip is a list of (source action, first frame, last frame) pieces played one after
#    another (None = the whole source). Clip choice: student, 2026-12-05 (D-028); stagger and victory proposed.
# 2. measure(): for each attack clip, the frames where the katana tip moves fastest (the cut), so the game's wind-up /
#    active / recovery can be mapped onto the clip's own phases in FighterView (as for the knight, D-025).
# 3. export(path): Samurai mesh, Katana, Saya and the rig with only the EXPORT clips, 30 fps, constraints baked.
import bpy
from mathutils import Vector

S = bpy.context.scene
rig = bpy.data.objects["SamuraiRig"]
CLIPS = {
    "Idle_swordRight": [("SRK_Sword_Idle", None, None)],      # idle (student: must not look like block)
    "Katana_Hold":     [("SRK_Sword_Idle", None, None)],      # upper body while walking / running
    "Walking":         [("SR1_Walk_Loop", None, None)],
    "Run_swordRight":  [("SR1_Jog_Fwd_Loop", None, None)],
    "Katana_StepF":    [("SRK_Step_F", None, None)],          # samurai_steps.py: one clip per direction
    "Katana_StepB":    [("SRK_Step_B", None, None)],
    "Katana_StepL":    [("SRK_Step_L", None, None)],
    "Katana_StepR":    [("SRK_Step_R", None, None)],
    "Death":           [("SR1_Death01", None, None)],
    "Jump":            [("SR_Yes", None, None)],              # victory (proposed)
    "Katana_N1":       [("SRK_Sword_Regular_A", None, None), ("SRK_Sword_Regular_A_Rec", 2, None)],
    "Katana_N2":       [("SRK_Sword_Regular_B", None, None), ("SRK_Sword_Regular_B_Rec", 2, None)],
    "Katana_N3":       [("SRK_Sword_Regular_C", None, None)],
    "Katana_N4":       [("SRK_Sword_Regular_Combo", 39, None)],   # the combo's last cut, from the pause before it
    "Katana_Heavy":    [("SRK_Sword_Attack", None, None)],
    "Katana_Block":    [("SRK_Sword_Block", 11, 12)],          # the held guard (hand slowest at frame 11)
    "Katana_Stagger":  [("SR1_Hit_Chest", None, None)],       # proposed: Hit_Knockback falls to the ground
}
CHANNELS = (("location", 3), ("rotation_quaternion", 4), ("scale", 3))

def assign(a):
    rig.animation_data_create(); rig.animation_data.action = a
    if a is not None and a.slots: rig.animation_data.action_slot = a.slots[0]

# Clips played on FighterView's upper-body layers (bones from spine_01 up, over the legs of idle / walk / run). Their
# own pelvis is turned up to ~80 deg from the idle pelvis, so over other legs the sword would point elsewhere. reattach()
# rewrites spine_01 so the upper body keeps the clip's own orientation when it sits on the idle pelvis (frame 1);
# FighterView then turns spine_01 by the difference between the current pelvis and that idle pelvis (upperFollowsRefPelvis).
UPPER = ("Katana_Hold", "Katana_N1", "Katana_N2", "Katana_N3", "Katana_N4", "Katana_Heavy", "Katana_Block", "Katana_Stagger")
REF = ("SRK_Sword_Idle", 1)

def sample(pieces, pelvis=None):
    frames = []
    for src, a0, a1 in pieces:
        act = bpy.data.actions[src]; assign(act)
        f0, f1 = [int(round(x)) for x in act.frame_range]
        for f in range(a0 or f0, (a1 or f1) + 1):
            S.frame_set(f)
            frames.append({pb.name: (tuple(pb.location), tuple(pb.rotation_quaternion), tuple(pb.scale)) for pb in rig.pose.bones})
            if pelvis is not None: pelvis.append(rig.pose.bones["pelvis"].matrix.to_quaternion())
    return frames

def reattach(frames, pelvis, ref_q):
    """spine_01 basis such that, under the reference pelvis, spine_01 has the armature-space rotation it had in the clip."""
    from mathutils import Quaternion
    b = rig.data.bones
    Rq = (b["pelvis"].matrix_local.inverted() @ b["spine_01"].matrix_local).to_quaternion()
    for fr, pq in zip(frames, pelvis):
        loc, q, sc = fr["spine_01"]
        new = Rq.inverted() @ ref_q.inverted() @ pq @ Rq @ Quaternion(q)
        fr["spine_01"] = (loc, tuple(new), sc)

def write(name, frames):
    old = bpy.data.actions.get(name)
    if old: bpy.data.actions.remove(old)
    act = bpy.data.actions.new(name); act.use_fake_user = True
    slot = act.slots.new(id_type='OBJECT', name=rig.name)
    strip = act.layers.new("Layer").strips.new(type='KEYFRAME')
    bag = strip.channelbag(slot, ensure=True)
    n = len(frames)
    for pb in rig.pose.bones:
        for ci, (path, k) in enumerate(CHANNELS):
            for i in range(k):
                fc = bag.fcurves.new(f'pose.bones["{pb.name}"].{path}', index=i, group_name=pb.name)
                fc.keyframe_points.add(n)
                co = []
                for f, fr in enumerate(frames): co += [f + 1, fr[pb.name][ci][i]]
                fc.keyframe_points.foreach_set("co", co)
                fc.update()
    return act

def build_clips():
    out = {}
    assign(bpy.data.actions[REF[0]]); S.frame_set(REF[1]); ref_q = rig.pose.bones["pelvis"].matrix.to_quaternion()
    for name, pieces in CLIPS.items():
        pel = [] if name in UPPER else None
        fr = sample(pieces, pel)
        if pel is not None: reattach(fr, pel, ref_q)
        write(name, fr); out[name] = len(fr)
    assign(None)
    return out

def measure(names=("Katana_N1", "Katana_N2", "Katana_N3", "Katana_N4", "Katana_Heavy")):
    """Tip speed per frame (m/s at 30 fps). Cut = the frames around the fastest one where the speed stays above half of it;
    wind end = first cut frame, active end = last cut frame, end = first frame after the cut where the tip is slow
    (< 1.5 m/s) for good, else the last frame. Times in seconds from the clip start."""
    K = bpy.data.objects["Katana"]; tipz = max(v.co.z for v in K.data.vertices) - 0.01
    res = {}
    for nm in names:
        act = bpy.data.actions[nm]; assign(act)
        f0, f1 = [int(round(x)) for x in act.frame_range]; P = []
        for f in range(f0, f1 + 1):
            S.frame_set(f); P.append((K.matrix_world @ Vector((0, 0, tipz))).copy())
        sp = [(P[i + 1] - P[i]).length * 30 for i in range(len(P) - 1)]
        pk = max(range(len(sp)), key=lambda i: sp[i])
        a = pk
        while a > 0 and sp[a - 1] > sp[pk] * 0.5: a -= 1
        b = pk
        while b < len(sp) - 1 and sp[b + 1] > sp[pk] * 0.5: b += 1
        e = len(sp)
        for i in range(len(sp) - 1, b, -1):
            if sp[i] >= 1.5: e = i + 1; break
        res[nm] = dict(frames=len(P), peak_ms=round(sp[pk], 1), wind_end=round(a / 30, 3), active_end=round((b + 1) / 30, 3),
                       end=round(min(e + 1, len(P) - 1) / 30, 3), length=round((len(P) - 1) / 30, 3))
    assign(None)
    return res

def export(path):
    """Export with only the CLIPS actions (the file is reverted afterwards by the caller, so nothing else is lost)."""
    keep = set(CLIPS)
    for a in list(bpy.data.actions):
        if a.name not in keep: bpy.data.actions.remove(a)
    assign(None)
    for pb in rig.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.scale = (1, 1, 1)
        for c in pb.constraints:
            if c.name.startswith("grip_"): c.mute = True
    objs = [rig, bpy.data.objects["Samurai"], bpy.data.objects["Katana"], bpy.data.objects["Saya"]]
    for o in bpy.context.view_layer.objects: o.select_set(False)
    for o in objs: o.hide_set(False); o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    S.render.fps = 30; S.render.fps_base = 1.0
    w = bpy.context.window_manager.windows[0]
    with bpy.context.temp_override(window=w, screen=w.screen, scene=S, view_layer=bpy.context.view_layer,
                                   active_object=rig, selected_objects=objs):
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'},
                                 add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True,
                                 bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
                                 bake_anim_simplify_factor=0.0)
    return path
