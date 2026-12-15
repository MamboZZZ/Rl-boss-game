# Round 2 working previews (not the review set): quick renders from any camera, the rig posed like review_renders.py.
#   exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\r2_preview.py").read())
#   prev(r"...\x.png", cam=(0, 3, 1.8), target=(0, 0, 1.8), lens=85, pose='apose', hide=('KN_01_Hair',))
import bpy, os
from mathutils import Vector
exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\review_renders.py").read())


def prev(path, cam=(0, 5.2, 0.95), target=(0, 0, 0.9), lens=60, pose='apose', hide=(), res=(640, 640), engine='EEVEE'):
    r = S.render
    ad = RIG.animation_data or RIG.animation_data_create()
    saved = dict(engine=r.engine, x=r.resolution_x, y=r.resolution_y, cam=S.camera, world=S.world, path=r.filepath,
                 vt=S.view_settings.view_transform, action=ad.action, slot=ad.action_slot, frame=S.frame_current,
                 pose={pb.name: save_channels(pb) for pb in RIG.pose.bones},
                 hide={o.name: o.hide_render for o in S.objects})
    try:
        cams, floor, wg, ww = build_rig()
        keep = {o.name for o in character_objects()} | {RIG.name} | {o.name for o in bpy.data.collections[COL].objects}
        for o in S.objects:
            if o.name not in keep or o.name in hide:
                o.hide_render = True
        c = camera('REV_prev', Vector(cam), Vector(target), lens=lens)
        S.view_settings.view_transform = 'Standard'
        r.engine = 'BLENDER_EEVEE' if engine == 'EEVEE' else 'BLENDER_WORKBENCH'
        S.world = wg
        skin_linear(True)
        pt = pose_table()
        if pose in pt:
            set_pose(*pt[pose])
        else:
            set_pose(*pose)
        r.resolution_x, r.resolution_y = res
        S.camera = c; r.filepath = path
        bpy.ops.render.render(write_still=True)
    finally:
        skin_linear(False)
        delete_rig()
        r.engine = saved['engine']; r.resolution_x = saved['x']; r.resolution_y = saved['y']; r.filepath = saved['path']
        S.camera = saved['cam']; S.world = saved['world']; S.view_settings.view_transform = saved['vt']
        for n, h in saved['hide'].items():
            if n in S.objects:
                S.objects[n].hide_render = h
        ad.action = saved['action']
        if saved['action'] is not None:
            ad.action_slot = saved['slot']
        S.frame_set(saved['frame'])
        for pb in RIG.pose.bones:
            load_channels(pb, saved['pose'][pb.name])
        bpy.context.view_layer.update()
    return path
