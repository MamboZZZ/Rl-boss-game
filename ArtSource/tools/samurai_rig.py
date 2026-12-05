# New samurai rig (D-028 draft). Run inside Blender on a file where the Quaternius UAL 2 Standard FBX (Unity version) was
# imported first and UAL 1 Standard second (ArtSource/UAL1, UAL2; CC0). Builds:
#   SamuraiRig  - the UAL humanoid skeleton (same bone names and bone axes) with stylized proportions and extra bones
#   BodyProxy   - the UAL mannequin mesh reshaped to the new proportions (reference body for modelling; not exported)
#   SR_<clip>   - copies of every UAL clip for the new rig, with the pelvis translation scaled to the new leg length
# Bone axes are kept, so a UAL clip's bone rotations give the same pose on the new rig. All proportion numbers are
# (proposed), chosen by eye for an anime adult build (longer legs and neck, smaller head); no published source.
import bpy
from mathutils import Matrix, Vector

# length factor per bone (1 = unchanged); children follow their parent's new tail
SCALE = {
    "thigh_l": 1.10, "thigh_r": 1.10, "calf_l": 1.10, "calf_r": 1.10,   # longer legs
    "spine_03": 1.03,                                                     # a little more chest
    "neck_01": 1.25,                                                      # longer neck
    "clavicle_l": 1.06, "clavicle_r": 1.06,                               # broader shoulders
    "upperarm_l": 1.04, "upperarm_r": 1.04, "lowerarm_l": 1.04, "lowerarm_r": 1.04,
    "hand_l": 0.95, "hand_r": 0.95,
}
HEAD_SCALE = 0.92      # head size on the proxy mesh (the Head bone itself only moves)
LEG_K = 1.10           # pelvis translation in the clips is scaled by this

# extra bones: name, parent, head, tail (rest positions in armature space after reshaping are computed from refs below)
def extra_bones(eb):
    head = eb["Head"]; pel = eb["pelvis"]
    H = head.head; P = pel.head
    out = []
    # ponytail from the back of the head, hanging down (armature space: the character faces -Y, so back is +Y)
    top = H + Vector((0, 0.11, 0.12))
    pts = [top, top + Vector((0, 0.06, -0.10)), top + Vector((0, 0.07, -0.24)), top + Vector((0, 0.06, -0.38))]
    for i in range(3):
        out.append((f"hair_tail_{i+1:02d}", "Head" if i == 0 else f"hair_tail_{i:02d}", pts[i], pts[i + 1], i > 0))
    # haori skirt panels from the waist: back, front-left, front-right (two bones each)
    for nm, off in (("back", Vector((0, 0.14, 0))), ("front_l", Vector((0.12, -0.12, 0))), ("front_r", Vector((-0.12, -0.12, 0))),
                    ("side_l", Vector((0.17, 0.02, 0))), ("side_r", Vector((-0.17, 0.02, 0)))):
        a = Vector((P.x, P.y, P.z + 0.02)) + off
        b = a + Vector((off.x * 0.15, off.y * 0.15, -0.30)); c = b + Vector((off.x * 0.1, off.y * 0.1, -0.30))
        out.append((f"haori_{nm}_01", "pelvis", a, b, False))
        out.append((f"haori_{nm}_02", f"haori_{nm}_01", b, c, True))
    # wide sleeves hanging under each upper arm
    for s in "lr":
        ua = eb[f"upperarm_{s}"]; la = eb[f"lowerarm_{s}"]
        a = (ua.head + ua.tail) * 0.5; b = la.head + Vector((0, 0, -0.18))
        out.append((f"sleeve_{s}", f"upperarm_{s}", a, b, False))
    # sockets: katana in the right hand, scabbard on the left hip
    hr = eb["hand_r"]; d = (hr.tail - hr.head).normalized()
    out.append(("weapon_r", "hand_r", hr.head + d * 0.08, hr.head + d * 0.08 + Vector((0, -0.15, 0)), False))
    out.append(("scabbard", "pelvis", P + Vector((0.16, -0.04, -0.02)), P + Vector((0.16, 0.25, -0.25)), False))
    return out


def fcurves(act):
    out = []
    for l in act.layers:
        for s in l.strips:
            for cb in s.channelbags:
                out += list(cb.fcurves)
    return out


def run():
    ctx_w = bpy.context.window_manager.windows[0]
    area = next(a for a in ctx_w.screen.areas if a.type == 'VIEW_3D')
    ov = dict(window=ctx_w, area=area, screen=ctx_w.screen, scene=bpy.context.scene, view_layer=bpy.context.scene.view_layers[0])

    # 1. reference objects and clip names
    arms = sorted([o for o in bpy.data.objects if o.type == 'ARMATURE' and o.name.startswith("Armature")], key=lambda o: o.name)
    ref, ual1 = arms[0], arms[1] if len(arms) > 1 else None
    ref.name = "UAL_Ref"
    refmesh = next(o for o in bpy.data.objects if o.type == 'MESH' and o.parent == ref); refmesh.name = "UAL_RefMesh"
    for a in list(bpy.data.actions):
        if not a.name.startswith(("UAL1_", "UAL2_", "SR_")):
            src = a.get("src", "UAL2")
            a.name = f"{src}_{a.name.split('|')[-1]}"
        a.use_fake_user = True
    if ual1:
        for c in list(ual1.children): bpy.data.objects.remove(c)
        bpy.data.objects.remove(ual1)

    # 2. copy of the skeleton
    for n in ("SamuraiRig", "BodyProxy"):
        if n in bpy.data.objects: bpy.data.objects.remove(bpy.data.objects[n])
    rig = ref.copy(); rig.data = ref.data.copy(); rig.name = "SamuraiRig"; rig.data.name = "SamuraiRig"
    rig.animation_data_clear()
    bpy.context.scene.collection.objects.link(rig)
    rig.location = (0, 0, 0)

    old = {b.name: b.matrix_local.copy() for b in rig.data.bones}
    oldlen = {b.name: b.length for b in rig.data.bones}

    # 3. reshape in edit mode: each bone keeps its axes; head = parent's new head + old offset × parent factor
    for o in bpy.context.view_layer.objects: o.select_set(False)
    bpy.context.view_layer.objects.active = rig; rig.select_set(True)
    with bpy.context.temp_override(**ov, active_object=rig, object=rig):
        bpy.ops.object.mode_set(mode='EDIT')
        eb = rig.data.edit_bones
        oh = {b.name: b.head.copy() for b in eb}; ot = {b.name: b.tail.copy() for b in eb}; roll = {b.name: b.roll for b in eb}
        newh = {}
        def place(b):
            p = b.parent
            if p is None:
                newh[b.name] = oh[b.name].copy()
            else:
                newh[b.name] = newh[p.name] + (oh[b.name] - oh[p.name]) * SCALE.get(p.name, 1.0)
            for c in b.children: place(c)
        roots = [b for b in eb if b.parent is None]
        for r in roots: place(r)
        # feet back on the ground: lift everything under the root by what the longer legs pushed the feet down
        lift = oh["foot_l"].z - newh["foot_l"].z
        for b in eb:
            if b.parent is not None: newh[b.name].z += lift
        for b in eb:
            b.use_connect = False
        for b in eb:
            d = ot[b.name] - oh[b.name]
            b.head = newh[b.name]; b.tail = newh[b.name] + d * SCALE.get(b.name, 1.0); b.roll = roll[b.name]
        for b in eb:
            b.use_connect = False
        for nm, par, h, t, con in extra_bones(eb):
            nb = eb.new(nm); nb.head = h; nb.tail = t; nb.parent = eb[par]; nb.use_connect = con; nb.use_deform = True
        bpy.ops.object.mode_set(mode='OBJECT')

    new = {b.name: b.matrix_local.copy() for b in rig.data.bones}

    # 4. proxy body: each vertex follows its bones (keeping thickness, stretching along the bone), head shrunk
    me = refmesh.data.copy(); me.name = "BodyProxy"
    proxy = bpy.data.objects.new("BodyProxy", me)
    bpy.context.scene.collection.objects.link(proxy)
    proxy.parent = rig; proxy.matrix_parent_inverse = Matrix.Identity(4)
    T = {}
    for n, Mo in old.items():
        s = SCALE.get(n, 1.0)
        S = Matrix.Diagonal((1, s, 1, 1))
        if n == "Head": S = Matrix.Diagonal((HEAD_SCALE, HEAD_SCALE, HEAD_SCALE, 1))
        T[n] = new[n] @ S @ Mo.inverted()
    gname = {g.index: g.name for g in refmesh.vertex_groups}
    for v in me.vertices:
        acc = Vector((0, 0, 0)); wsum = 0
        for g in v.groups:
            n = gname.get(g.group)
            if n in T and g.weight > 0:
                acc += (T[n] @ v.co) * g.weight; wsum += g.weight
        if wsum > 0: v.co = acc / wsum
    me.update()
    mod = proxy.modifiers.new("Armature", 'ARMATURE'); mod.object = rig
    for g in refmesh.vertex_groups: proxy.vertex_groups.new(name=g.name)
    # vertex weights are stored on the mesh data, so the copy already has them; only the group names are added

    # 5. clips for the new rig: copy, pelvis translation × LEG_K, object transform channels removed
    for a in [x for x in bpy.data.actions if x.name.startswith(("UAL1_", "UAL2_"))]:
        nm = "SR_" + a.name[5:] if a.name.startswith("UAL2_") else "SR1_" + a.name[5:]
        if nm in bpy.data.actions: bpy.data.actions.remove(bpy.data.actions[nm])
        c = a.copy(); c.name = nm; c.use_fake_user = True
        for l in c.layers:
            for s in l.strips:
                for cb in s.channelbags:
                    for f in list(cb.fcurves):
                        if f.data_path.startswith('pose.bones["pelvis"].location'):
                            for k in f.keyframe_points:
                                k.co[1] *= LEG_K; k.handle_left[1] *= LEG_K; k.handle_right[1] *= LEG_K
                        elif '"' not in f.data_path:
                            cb.fcurves.remove(f)

    ref.hide_set(True); refmesh.hide_set(True)
    return {"bones": len(rig.data.bones), "proxy_dims": tuple(round(x, 3) for x in proxy.dimensions),
            "ref_dims": tuple(round(x, 3) for x in refmesh.dimensions), "lift": round(lift, 4),
            "clips": len([a for a in bpy.data.actions if a.name.startswith("SR")])}
