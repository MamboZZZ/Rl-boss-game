# Ronin export for Unity. Run inside KenshinPractice.blend (the ronin character on the SamuraiRig, same 17 clips as
# samurai_export.CLIPS), then revert the file: this script applies modifiers, joins meshes and deletes actions.
#   exec(open(r"D:\Unity\Rl boss game\ArtSource\tools\ronin_export.py").read()); export(r"...\Ronin.fbx")
# FighterView reads one SkinnedMeshRenderer and one colour per material (ArenaToon has no colour texture for the body),
# so the parts are joined into one mesh "Ronin" and the 14-colour palette texture is turned into one material per colour.
# Material names follow FighterView: "Armor*" = team colour (the gi), "ArmorDark*" = dark team colour (gi lining).
# The face overlay keeps its own material (KN_FaceTex). Unity no longer remaps it: Ronin_Face.mat was removed on 2026-12-19.
import bpy, bmesh

S = bpy.context.scene
rig = bpy.data.objects["SamuraiRig"]
CLIPS = ("Idle_swordRight", "Katana_Hold", "Walking", "Run_swordRight", "Katana_StepF", "Katana_StepB", "Katana_StepL",
         "Katana_StepR", "Death", "Jump", "Katana_N1", "Katana_N2", "Katana_N3", "Katana_N4", "Katana_Heavy",
         "Katana_Block", "Katana_Stagger")
PAL = {'gi': '8e1f26', 'gi_in': '360608', 'hair': '141519', 'hakama': '434a5a', 'hakama_dk': '2c313d',
       'white': 'e6e4de', 'tabi': 'dcd8cc', 'wood': '4a3426', 'black': '1c100d', 'steel': 'c9ccd2',
       'gold': 'b08a3c', 'cord': '5a2ea0', 'tasuki': 'd9b25f', 'tie': 'e2e2de'}   # kn_lib.PAL, same order as the texture
KEYS = list(PAL)
NAMES = {'gi': 'Armor_Gi', 'gi_in': 'ArmorDark_GiLining'}
HIDDEN = {"KN_13_Face", "KN_13_Nose", "KN_04_Juban"}      # replaced by the drawn face / not shown
FACE_LIFT = 0.0012                                      # extra lift of the face overlay off the skin (m), against z-fighting


def srgb(h):
    """Unity's FBX import reads the Blender base colour as an sRGB colour (as for the samurai's materials), so the
    palette's hex values go in unchanged. Blender's own render of these materials is lighter; only Unity matters here."""
    return (int(h[0:2], 16) / 255, int(h[2:4], 16) / 255, int(h[4:6], 16) / 255, 1.0)


INNER = 0.73   # KN_PaletteInner multiplies by 0.5 in linear light = about 0.73 on sRGB values


def flat_mat(name, rgba):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree; nt.nodes.clear()
    o = nt.nodes.new('ShaderNodeOutputMaterial'); b = nt.nodes.new('ShaderNodeBsdfPrincipled')
    b.inputs['Base Color'].default_value = rgba; b.inputs['Roughness'].default_value = 0.65
    nt.links.new(b.outputs['BSDF'], o.inputs['Surface'])
    m.diffuse_color = rgba
    return m


def apply_mods(o):
    """apply every modifier except the armature, on the rest-pose mesh"""
    for md in list(o.modifiers):
        if md.type == 'ARMATURE':
            continue
        with bpy.context.temp_override(object=o, active_object=o):
            bpy.ops.object.modifier_move_to_index(modifier=md.name, index=0)
            bpy.ops.object.modifier_apply(modifier=md.name)


def palette_to_mats(o):
    me = o.data
    uv = me.uv_layers.get('UVMap')
    slot = {m.name: i for i, m in enumerate(me.materials) if m}
    pal, inner = slot.get('KN_Palette'), slot.get('KN_PaletteInner')
    cache = {}
    for p in me.polygons:
        if p.material_index not in (pal, inner):
            continue
        u = sum(uv.data[li].uv[0] for li in p.loop_indices) / len(p.loop_indices)
        k = KEYS[min(len(KEYS) - 1, max(0, int(u * len(KEYS))))]
        dark = p.material_index == inner
        key = (k, dark)
        if key not in cache:
            name = NAMES.get(k, 'Ronin_' + k.capitalize())
            rgba = srgb(PAL[k])
            if dark:
                name = 'ArmorDark_GiLining' if k == 'gi' else name + '_In'
                rgba = tuple(c * INNER for c in rgba[:3]) + (1.0,)
            m = flat_mat(name, rgba)
            if m.name not in [x.name for x in me.materials if x]:
                me.materials.append(m)
            cache[key] = [x.name for x in me.materials].index(m.name)
        p.material_index = cache[key]
    # drop slots no face uses (the palette slots, the base body's old eye and clothing slots)
    used = {p.material_index for p in me.polygons}
    for i in reversed(range(len(me.materials))):
        if i not in used:
            me.materials.pop(index=i)          # Blender shifts the higher face indices down itself


def build():
    rig.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    parts = [o for o in bpy.data.collections['Kenshin'].objects
             if o.type == 'MESH' and o.name not in HIDDEN and not o.hide_render]
    for o in parts:
        o.hide_set(False)
        if o.data.users > 1:
            o.data = o.data.copy()
        apply_mods(o)
    face = bpy.data.objects['KN_13_FaceTex']
    for v in face.data.vertices:
        v.co += v.normal * FACE_LIFT
    base = bpy.data.objects['KN_00_Base']
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    for o in parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = base
    with bpy.context.temp_override(active_object=base, selected_editable_objects=parts, selected_objects=parts):
        bpy.ops.object.join()
    base.name = 'Ronin'; base.data.name = 'Ronin'
    palette_to_mats(base)
    rig.data.pose_position = 'POSE'
    return base


def export(path, sample_step=1.0):
    ronin = build()
    for a in list(bpy.data.actions):
        if a.name not in CLIPS:
            bpy.data.actions.remove(a)
    rig.animation_data_create(); rig.animation_data.action = None
    for pb in rig.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.scale = (1, 1, 1)
        for c in pb.constraints:
            if c.name.startswith("grip_"):
                c.mute = True
    objs = [rig, ronin, bpy.data.objects["Katana"], bpy.data.objects["Saya"]]
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    for o in objs:
        o.hide_set(False); o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    S.render.fps = 30; S.render.fps_base = 1.0
    w = bpy.context.window_manager.windows[0]
    with bpy.context.temp_override(window=w, screen=w.screen, scene=S, view_layer=bpy.context.view_layer,
                                   active_object=rig, selected_objects=objs):
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'},
                                 add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True,
                                 bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
                                 bake_anim_step=sample_step, bake_anim_simplify_factor=0.0)
    me = ronin.data
    return {'path': path, 'faces': len(me.polygons), 'tris': sum(len(p.vertices) - 2 for p in me.polygons),
            'mats': [m.name for m in me.materials], 'actions': sorted(a.name for a in bpy.data.actions)}
