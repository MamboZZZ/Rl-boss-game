"""Build an independent editable R8 from Ronin2_r7.blend, in Blender 5.3 background.
Pass -- <new output directory> after -P. The source and previous runs are never overwritten.
Place the final .blend in ArtSource/Ronin2 and import Ronin_r8.fbx with R8 maps in the Unity project.
"""
from pathlib import Path
import sys, bpy
home=Path(bpy.data.filepath).parent
assert Path(bpy.data.filepath).name=='Ronin2_r7.blend'
target=Path(sys.argv[sys.argv.index('--')+1])
target.mkdir(exist_ok=False,parents=True)
sys.path.insert(0,str(home/'tools'))
import ronin_export as exporter
import r8_fabric, r8_costume, r8_portrait, r8_motion
rig=exporter.rig
rig.data.pose_position='REST'
bpy.context.scene.frame_set(1);bpy.context.view_layer.update()
# Keep the original weighted fingers and attachments. Hide all superseded R6/R7 shells in this file.
for o in bpy.data.collections['Kenshin'].objects:
    if o.type=='MESH' and o.name not in ['KN_00_Base','Katana','Saya']:
        o.hide_render=True;o.hide_set(True)
r8_fabric.build(target)
r8_costume.build()
r8_portrait.build()
for o in bpy.data.collections['Kenshin'].objects:
    if not o.name.startswith('R8_'):continue
    assert all(v.groups and len(v.groups)<=4 for v in o.data.vertices),o.name
    missing=[g.name for g in o.vertex_groups if g.name not in rig.data.bones]
    assert not missing,(o.name,missing)
objects=[o for o in bpy.data.collections['Kenshin'].objects if o.type=='MESH' and not o.hide_render]
print('R8 geometry',len(objects),'parts',sum(len(o.data.vertices) for o in objects),'vertices',sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in objects),'triangles')
rig.data.pose_position='POSE'
exporter.CLIPS+=('Brace','Absorb','Flinch')
r8_motion.build(rig,exporter)
rig.animation_data.action=bpy.data.actions['Katana_Hold']
bpy.context.scene.frame_set(1)
bpy.context.view_layer.update()
bpy.ops.wm.save_as_mainfile(filepath=str(target/'Ronin2_r8.blend'),relative_remap=True)
print('R8 saved',target.name)
print('EXPORTED',exporter.export(str(target/'Ronin_r8.fbx')))

