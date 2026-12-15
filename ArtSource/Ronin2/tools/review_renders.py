# Fixed review render set for the maker/critic art loop (docs/art-review/loop.md in the senior_project repo).
# Run inside Ronin2.blend:
#   exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\review_renders.py").read())
#   render_all(r"D:\Unity\Rl boss game\ArtSource\Ronin2\review\r1")
# Everything it adds (cameras, lights, a floor, two worlds) lives in the collection REVIEW_RIG and is deleted at the end;
# every setting it touches (render settings, world, colour management, object hide_render, the rig's action and pose,
# the palette image pixels, the current frame) is saved first and put back in a finally block. Nothing is saved to disk
# except the PNGs and render_log.json.
#
# World axes: the rig is turned 180 deg, so the ronin faces +Y and his right hand is on +X. Floor at z = 0.
# Poses are composed like FighterView.Knight in Unity: the legs/pelvis come from a base clip (Idle_swordRight, or the
# quickstep clip) and every bone at or under "spine_01" (KnightImport.cs: upperBodyKey = "spine_01") from the upper-body
# clip (Katana_Hold, or the attack/block/stagger clip). Bones a clip does not key stay at rest, as in the FBX export.
import bpy, json, math, os
from mathutils import Matrix, Vector

S = bpy.context.scene
RIG = bpy.data.objects['SamuraiRig']
COL = 'REVIEW_RIG'
UPPER_ROOT = 'spine_01'
PAL = {'gi': '843a36', 'gi_in': '360608', 'hair': '141519', 'hakama': '434a5a', 'hakama_dk': '2c313d',
       'white': 'e6e4de', 'tabi': 'dcd8cc', 'wood': '4a3426', 'black': '1c100d', 'steel': 'c9ccd2',
       'gold': 'b08a3c', 'cord': '5a2ea0', 'tasuki': 'd9b25f', 'tie': 'e2e2de'}   # kn_lib.PAL, the texture's order
BLUE_GI = '2c4a7e'      # r2: ref 2 indigo by eye (proposed). r3: red gi = '843a36'; both are the Unity giColor values (r3: the gi
                        # texture is neutral near-white and the material multiplies it by this tint, as Unity does)
GREY = 0.18             # background and floor, linear (about 46 % grey in sRGB)

# Frames (Blender frames, 30 fps, clips start at 1), measured with measure_frames() on r0 (2026-12-14):
#   N2 hit = frame of peak sword-tip speed; Heavy wind-up = slowest tip frame before the peak (top of the wind-up);
#   Heavy hit = peak tip speed; Block = last frame of the 2-frame clip; Stagger = frame of largest head displacement
#   from frame 1; StepL = frame of largest pelvis displacement from frame 1.
#   r0 numbers: N2 tip speed peaks at frame 9 (74 m/s, frames 8-10 = 50/74/47); Heavy tip slowest before the peak at
#   frame 7 (1.6 m/s), peak at frame 15 (36 m/s; a second, smaller swing peaks at frame 27, 21 m/s); Stagger head
#   displacement grows to the last frame 11 (0.225 m); StepL pelvis displacement peaks at frame 10 (0.197 m).
FRAMES = {'n2_hit': 9, 'heavy_windup': 7, 'heavy_hit': 15, 'block': 2, 'stagger': 11, 'stepL': 10}
# head centre in the idle pose (IDLE below), from the Head bone (neck end z 1.43) and the face overlay's bounds
# (x -0.03..0.15, z 1.38..1.62): the head is turned a little to his right in Katana_Hold
HEAD = (0.04, 0.04, 1.58)

IDLE = ('Idle_swordRight', 1, 'Katana_Hold', 1)


def pose_table():
    f = FRAMES
    return {
        'idle': IDLE,
        'n2_hit': ('Idle_swordRight', 1, 'Katana_N2', f['n2_hit']),
        'heavy_windup': ('Idle_swordRight', 1, 'Katana_Heavy', f['heavy_windup']),
        'heavy_hit': ('Idle_swordRight', 1, 'Katana_Heavy', f['heavy_hit']),
        'block': ('Idle_swordRight', 1, 'Katana_Block', f['block']),
        'stagger': ('Idle_swordRight', 1, 'Katana_Stagger', f['stagger']),
        'stepL': ('Katana_StepL', f['stepL'], 'Katana_Hold', 1),
        'apose': ('APOSE', None, None, None),
    }


# ---------------------------------------------------------------- pose composition

def upper_bones():
    return {b.name for b in RIG.data.bones
            if b.name == UPPER_ROOT or any(p.name == UPPER_ROOT for p in b.parent_recursive)}


def sample(action_name, frame):
    """local bone transforms of one clip at one frame, with unkeyed bones at rest"""
    ad = RIG.animation_data or RIG.animation_data_create()
    for pb in RIG.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    ad.action = bpy.data.actions[action_name]
    if ad.action_slot is None and ad.action.slots:
        ad.action_slot = ad.action.slots[0]
    S.frame_set(int(frame))
    out = {pb.name: pb.matrix_basis.copy() for pb in RIG.pose.bones}
    ad.action = None
    return out


APOSE_DEG = 50     # r1: A-pose = the rest pose (a T-pose) with both upper arms lowered 50 deg


def set_apose():
    """rest pose with the arms lowered, for a straight-on proportion check (17/18, added in r1)"""
    ad = RIG.animation_data or RIG.animation_data_create()
    ad.action = None
    for pb in RIG.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    bpy.context.view_layer.update()
    for side in ('l', 'r'):
        pb = RIG.pose.bones['upperarm_' + side]
        # armature space: rotate the arm about the front-back axis through the shoulder joint so the hand goes down
        head = pb.head.copy()
        sgn = 1 if pb.tail.x > head.x else -1
        rot = Matrix.Translation(head) @ Matrix.Rotation(sgn * math.radians(APOSE_DEG), 4, 'Y') @ Matrix.Translation(-head)
        pb.matrix = rot @ pb.matrix
        bpy.context.view_layer.update()


def set_pose(base, bframe=None, layer=None, lframe=None):
    if base == 'APOSE':
        set_apose()
        return
    up = upper_bones()
    b = sample(base, bframe)
    l = sample(layer, lframe)
    for pb in RIG.pose.bones:
        pb.matrix_basis = l[pb.name] if pb.name in up else b[pb.name]
    bpy.context.view_layer.update()


def tip_local():
    """the katana vertex farthest from its origin along the long (z) axis, like FarthestAlongLongAxis in Unity"""
    me = bpy.data.objects['Katana'].data
    v = max(me.vertices, key=lambda v: abs(v.co.z))
    return v.co.copy()


def measure_frames():
    """measure the fixed frames; returns the table and the per-frame numbers it was taken from"""
    k = bpy.data.objects['Katana']; tl = tip_local()
    up_tip = {}
    for clip in ('Katana_N2', 'Katana_Heavy'):
        a = bpy.data.actions[clip]; f0, f1 = (int(x) for x in a.frame_range)
        pts = []
        for f in range(f0, f1 + 1):
            set_pose('Idle_swordRight', 1, clip, f)
            pts.append((k.matrix_world @ tl).copy())
        sp = [0.0] + [(pts[i] - pts[i - 1]).length * 30 for i in range(1, len(pts))]   # m/s, backward difference
        up_tip[clip] = {'first': f0, 'speed': [round(x, 2) for x in sp]}
    n2 = up_tip['Katana_N2']; hv = up_tip['Katana_Heavy']
    n2_hit = n2['first'] + max(range(len(n2['speed'])), key=lambda i: n2['speed'][i])
    ih = max(range(len(hv['speed'])), key=lambda i: hv['speed'][i])
    heavy_hit = hv['first'] + ih
    # top of the wind-up: the slowest frame (after the first two) before the peak
    iw = min(range(2, ih), key=lambda i: hv['speed'][i]) if ih > 2 else 1
    heavy_windup = hv['first'] + iw

    def max_disp(clip, bone, as_base):
        a = bpy.data.actions[clip]; f0, f1 = (int(x) for x in a.frame_range)
        vals = []
        for f in range(f0, f1 + 1):
            if as_base:
                set_pose(clip, f, 'Katana_Hold', 1)
            else:
                set_pose('Idle_swordRight', 1, clip, f)
            vals.append((RIG.matrix_world @ RIG.pose.bones[bone].head).copy())
        d = [(v - vals[0]).length for v in vals]
        return f0 + max(range(len(d)), key=lambda i: d[i]), [round(x, 3) for x in d]

    stagger, st_d = max_disp('Katana_Stagger', 'Head', False)
    stepL, sl_d = max_disp('Katana_StepL', 'pelvis', True)
    block = int(bpy.data.actions['Katana_Block'].frame_range[1])
    table = {'n2_hit': n2_hit, 'heavy_windup': heavy_windup, 'heavy_hit': heavy_hit, 'block': block,
             'stagger': stagger, 'stepL': stepL}
    return table, {'tip_speed': up_tip, 'stagger_head_disp': st_d, 'stepL_pelvis_disp': sl_d}


# ---------------------------------------------------------------- rig (cameras, lights, floor, worlds)

def rig_collection():
    c = bpy.data.collections.get(COL)
    if not c:
        c = bpy.data.collections.new(COL)
        S.collection.children.link(c)
    return c


def look_at(ob, target):
    d = Vector(target) - ob.location
    ob.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()


def camera(name, loc, target, lens=None, fov=None, ortho=None):
    cd = bpy.data.cameras.new(name)
    ob = bpy.data.objects.new(name, cd)
    rig_collection().objects.link(ob)
    if fov is not None:
        cd.sensor_fit = 'VERTICAL'; cd.angle_y = math.radians(fov)
    else:
        cd.sensor_fit = 'AUTO'; cd.sensor_width = 36; cd.lens = lens
    cd.clip_start = 0.05; cd.clip_end = 100
    ob.location = loc
    look_at(ob, target)
    return ob


def light(name, kind, loc, target, energy, size=1.0):
    ld = bpy.data.lights.new(name, kind)
    ld.energy = energy
    if kind == 'AREA':
        ld.size = size
    if kind == 'SUN':
        ld.angle = math.radians(3)
    ob = bpy.data.objects.new(name, ld)
    rig_collection().objects.link(ob)
    ob.location = loc
    look_at(ob, target)
    return ob


def build_rig():
    c = rig_collection()
    # full body: 60 mm lens, 5.2 m away, aimed at 0.9 m (3.1 m wide at the character: the idle sword reaches 1.1 m out)
    D, Z, T = 5.2, 0.95, (0, 0, 0.9)
    cams = {}
    for key, deg in (('full_front', 0), ('full_34', 45), ('full_side', 90), ('full_back', 180)):
        a = math.radians(deg)    # 0 = in front (+Y); +45 = front and to his right (sword side)
        cams[key] = camera('REV_' + key, (D * math.sin(a), D * math.cos(a), Z), T, lens=60)
    # face: 85 mm lens, 1.35 m from the head centre (HEAD measured in the idle pose): 0.57 m square, hair included
    H = Vector(HEAD)
    for key, deg in (('face_front', 0), ('face_34', 45)):
        a = math.radians(deg)
        cams[key] = camera('REV_' + key, H + Vector((1.35 * math.sin(a), 1.35 * math.cos(a), 0.0)), H, lens=85)
    # gameplay: CameraRig.cs AI-vs-AI follow camera, fighter at the origin facing +Y, opponent straight ahead.
    # Fighter.transform.position is the capsule centre (y = 1 m), pivot = +followHeight 1.0 -> 2.0 m;
    # camera = pivot + Euler(pitch 20, yaw) * (0, 0, -followDistance 5) + right * shoulderOffset 0.9;
    # it looks at pivot + forward * 2.5 + right * 0.45; vertical FOV 60.
    piv = Vector((0, 0, 2.0)); p = math.radians(20)
    cam_g = piv + Vector((0.9, -5 * math.cos(p), 5 * math.sin(p)))
    cams['game'] = camera('REV_game', cam_g, piv + Vector((0.45, 2.5, 0)), fov=60)
    # silhouettes at gameplay distance: the same 5 m boom, 20 deg pitch and 60 deg FOV, from the front and the 3/4,
    # aimed at the body centre (0.9 m) so the figure is centred
    for key, deg in (('sil_front', 0), ('sil_34', 45)):
        a = math.radians(deg)
        loc = piv + Vector((5 * math.cos(p) * math.sin(a), 5 * math.cos(p) * math.cos(a), 5 * math.sin(p)))
        cams[key] = camera('REV_' + key, loc, (0, 0, 0.9), fov=60)
    # action poses: 3/4 from the sword side, 60 mm lens (3.6 m wide at the character: the heavy hit reaches 1.5 m out)
    cams['pose_34'] = camera('REV_pose_34', (6.0 * math.sin(math.radians(45)), 6.0 * math.cos(math.radians(45)), 1.0),
                             (0, 0, 0.95), lens=60)
    # lights: key sun from front-left above, rim sun from behind-right, the grey world as fill
    light('REV_Key', 'SUN', (-3, 4, 5), (0, 0, 1), 3.0)
    light('REV_Rim', 'SUN', (3, -4, 4), (0, 0, 1), 2.0)
    # floor: a 200 m plane in the background grey, for contact shadows
    me = bpy.data.meshes.new('REV_Floor')
    s = 100
    me.from_pydata([(-s, -s, 0), (s, -s, 0), (s, s, 0), (-s, s, 0)], [], [(0, 1, 2, 3)])
    mat = bpy.data.materials.new('REV_FloorMat'); mat.use_nodes = True
    b = mat.node_tree.nodes.get('Principled BSDF')
    b.inputs['Base Color'].default_value = (GREY, GREY, GREY, 1); b.inputs['Roughness'].default_value = 1.0
    me.materials.append(mat)
    floor = bpy.data.objects.new('REV_Floor', me)
    c.objects.link(floor)
    # worlds
    wg = bpy.data.worlds.new('REV_WorldGrey'); wg.use_nodes = True
    bg = wg.node_tree.nodes.get('Background')
    bg.inputs['Color'].default_value = (GREY, GREY, GREY, 1); bg.inputs['Strength'].default_value = 1.0
    wg.color = (GREY, GREY, GREY)
    ww = bpy.data.worlds.new('REV_WorldWhite'); ww.color = (1, 1, 1)
    return cams, floor, wg, ww


def delete_rig():
    c = bpy.data.collections.get(COL)
    if c:
        for ob in list(c.objects):
            data = ob.data
            bpy.data.objects.remove(ob, do_unlink=True)
            if data is not None and data.users == 0:
                if isinstance(data, bpy.types.Camera):
                    bpy.data.cameras.remove(data)
                elif isinstance(data, bpy.types.Light):
                    bpy.data.lights.remove(data)
                elif isinstance(data, bpy.types.Mesh):
                    bpy.data.meshes.remove(data)
        bpy.data.collections.remove(c)
    for n in ('REV_FloorMat',):
        m = bpy.data.materials.get(n)
        if m and m.users == 0:
            bpy.data.materials.remove(m)
    for n in ('REV_WorldGrey', 'REV_WorldWhite'):
        w = bpy.data.worlds.get(n)
        if w:
            bpy.data.worlds.remove(w)


# ---------------------------------------------------------------- render

def character_objects():
    obs = [o for o in bpy.data.collections['Kenshin'].objects if o.type == 'MESH' and not o.hide_render]
    return obs + [bpy.data.objects['Katana'], bpy.data.objects['Saya']]


def save_channels(pb):
    """the bone's own channels, so the pose comes back bit-exact (a matrix round trip changes the last digits)"""
    return (pb.rotation_mode, tuple(pb.location), tuple(pb.rotation_quaternion), tuple(pb.rotation_euler),
            tuple(pb.rotation_axis_angle), tuple(pb.scale))


def load_channels(pb, c):
    pb.rotation_mode = c[0]; pb.location = c[1]; pb.rotation_quaternion = c[2]; pb.rotation_euler = c[3]
    pb.rotation_axis_angle = c[4]; pb.scale = c[5]


def set_palette(gi_hex):
    img = bpy.data.images['KN_Palette']
    px = []
    for k, h in PAL.items():
        if k == 'gi':
            h = gi_hex
        px += [int(h[0:2], 16) / 255, int(h[2:4], 16) / 255, int(h[4:6], 16) / 255, 1.0]
    img.pixels[:] = px
    img.update()


_SKIN_STORED = None
# r2: every material that stores the Unity (sRGB) numbers. Their colour sits on an RGB node named 'BASE' (r2_build.MAT
# materials) or on the Principled base colour ('Skin').
SRGB_MATS = ('Skin', 'Armor_Gi', 'Ronin_Hakama', 'Ronin_Cloth', 'Ronin_Hair', 'Ronin_Straw')


def _lin(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def _colour_socket(m):
    if not m or not m.node_tree:
        return None
    n = m.node_tree.nodes.get('BASE')
    if n is not None:
        return n.outputs[0]
    b = next((n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    return b.inputs['Base Color'] if b is not None else None


def skin_linear(on):
    """r1: the material 'Skin' stores the colour Unity shows (Unity's FBX import reads the base colour as sRGB, as the
    palette's hex values in ronin_export.py), while Blender reads the same numbers as linear and renders them paler.
    While rendering, the stored numbers are converted sRGB -> linear so the render shows the Unity colour; put back after.
    r2: the same for every material in SRGB_MATS."""
    global _SKIN_STORED
    if on:
        _SKIN_STORED = {}
        for name in SRGB_MATS:
            s = _colour_socket(bpy.data.materials.get(name))
            if s is None:
                continue
            _SKIN_STORED[name] = tuple(s.default_value)
            s.default_value = tuple(_lin(c) for c in _SKIN_STORED[name][:3]) + (_SKIN_STORED[name][3],)
    elif _SKIN_STORED is not None:
        for name, v in _SKIN_STORED.items():
            s = _colour_socket(bpy.data.materials.get(name))
            if s is not None:
                s.default_value = v
        _SKIN_STORED = None


def set_gi(gi_hex):
    """r2: the gi is the material Armor_Gi (no palette); set its render colour (linear) for the team-colour shots"""
    s = _colour_socket(bpy.data.materials.get('Armor_Gi'))
    if s is not None:
        s.default_value = tuple(_lin(int(gi_hex[i:i + 2], 16) / 255) for i in (0, 2, 4)) + (1.0,)


def shot(path, cam, res, mode='color'):
    r = S.render
    r.resolution_x, r.resolution_y = res
    S.camera = cam
    r.filepath = path
    bpy.ops.render.render(write_still=True)


def render_all(out_dir, frames=None):
    """render the fixed set into out_dir; frames=None uses FRAMES (measure_frames() can re-measure them)"""
    os.makedirs(out_dir, exist_ok=True)
    r = S.render; vs = S.view_settings; sh = S.display.shading
    ad = RIG.animation_data or RIG.animation_data_create()
    img = bpy.data.images['KN_Palette']
    saved = dict(engine=r.engine, x=r.resolution_x, y=r.resolution_y, pct=r.resolution_percentage,
                 film=r.film_transparent, path=r.filepath, cam=S.camera, world=S.world, frame=S.frame_current,
                 vt=vs.view_transform, look=vs.look, expo=vs.exposure, gamma=vs.gamma,
                 light=sh.light, ctype=sh.color_type, scol=tuple(sh.single_color),
                 action=ad.action, slot=ad.action_slot,
                 pose={pb.name: save_channels(pb) for pb in RIG.pose.bones},
                 hide={o.name: o.hide_render for o in S.objects},
                 pixels=list(img.pixels[:]), fmt=r.image_settings.file_format)
    log = {'out_dir': out_dir, 'frames': dict(frames or FRAMES), 'files': []}
    try:
        cams, floor, wg, ww = build_rig()
        keep = {o.name for o in character_objects()} | {RIG.name} | {o.name for o in bpy.data.collections[COL].objects}
        for o in S.objects:
            if o.name not in keep:
                o.hide_render = True
        r.resolution_percentage = 100; r.film_transparent = False; r.image_settings.file_format = 'PNG'
        vs.view_transform = 'Standard'; vs.look = 'None'; vs.exposure = 0.0; vs.gamma = 1.0
        if frames:
            FRAMES.update(frames)
        poses = pose_table()

        def color_pass():
            r.engine = 'BLENDER_EEVEE'; S.world = wg; floor.hide_render = False
            for n in ('REV_Key', 'REV_Rim'):
                S.objects[n].hide_render = False

        def sil_pass():
            r.engine = 'BLENDER_WORKBENCH'; S.world = ww; floor.hide_render = True
            sh.light = 'FLAT'; sh.color_type = 'SINGLE'; sh.single_color = (0, 0, 0)

        def out(name):
            p = os.path.join(out_dir, name)
            log['files'].append(name)
            return p

        skin_linear(True)
        set_palette(PAL['gi']); set_gi(PAL['gi'])
        set_pose(*poses['idle'])
        color_pass()
        for i, key in enumerate(('full_front', 'full_34', 'full_side', 'full_back'), 1):
            shot(out('%02d_%s.png' % (i, key)), cams[key], (1024, 1024))
        shot(out('05_face_front.png'), cams['face_front'], (768, 768))
        shot(out('06_face_34.png'), cams['face_34'], (768, 768))
        shot(out('07_game_red.png'), cams['game'], (1280, 720))
        set_palette(BLUE_GI); set_gi(BLUE_GI)
        shot(out('08_game_blue.png'), cams['game'], (1280, 720))
        set_palette(PAL['gi']); set_gi(PAL['gi'])
        sil_pass()
        shot(out('09_sil_front.png'), cams['sil_front'], (1280, 720))
        shot(out('10_sil_34.png'), cams['sil_34'], (1280, 720))
        color_pass()
        n = 11
        for key, label in (('n2_hit', 'pose_n2_hit'), ('heavy_windup', 'pose_heavy_windup'),
                           ('heavy_hit', 'pose_heavy_hit'), ('block', 'pose_block'),
                           ('stagger', 'pose_stagger'), ('stepL', 'pose_stepL')):
            set_pose(*poses[key])
            shot(out('%02d_%s.png' % (n, label)), cams['pose_34'], (1024, 1024))
            n += 1
        # r1: straight-on A-pose front and back (the idle stance is turned about 30 deg, so 01 never shows the costume
        # straight on); the same cameras as 01 and 04
        set_pose(*poses['apose'])
        shot(out('17_apose_front.png'), cams['full_front'], (1024, 1024))
        shot(out('18_apose_back.png'), cams['full_back'], (1024, 1024))
        log['poses'] = {k: list(v) for k, v in poses.items()}
        log['blender'] = bpy.app.version_string
    finally:
        r.engine = saved['engine']; r.resolution_x = saved['x']; r.resolution_y = saved['y']
        r.resolution_percentage = saved['pct']; r.film_transparent = saved['film']; r.filepath = saved['path']
        r.image_settings.file_format = saved['fmt']
        S.camera = saved['cam']; S.world = saved['world']
        vs.view_transform = saved['vt']; vs.look = saved['look']; vs.exposure = saved['expo']; vs.gamma = saved['gamma']
        sh.light = saved['light']; sh.color_type = saved['ctype']; sh.single_color = saved['scol']
        skin_linear(False)
        delete_rig()
        for nme, h in saved['hide'].items():
            if nme in S.objects:
                S.objects[nme].hide_render = h
        ad.action = saved['action']
        if saved['action'] is not None:
            ad.action_slot = saved['slot']
        S.frame_set(saved['frame'])
        for pb in RIG.pose.bones:             # after frame_set, which re-applies an action if one was assigned
            load_channels(pb, saved['pose'][pb.name])
        img.pixels[:] = saved['pixels']; img.update()
        bpy.context.view_layer.update()
    with open(os.path.join(out_dir, 'render_log.json'), 'w') as fh:
        json.dump(log, fh, indent=1)
    return log
