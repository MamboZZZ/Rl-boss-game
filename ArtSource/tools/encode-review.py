"""Encode the review as a local H.264 MP4 in Blender 5.3's background sequencer.
Run with -- <folder containing the motion directories> <output.mp4>. No retiming or interpolation.
"""
from pathlib import Path
import bpy
import sys
source, dest = (Path(p).resolve() for p in sys.argv[sys.argv.index('--')+1:])
assert not dest.exists()
scene=bpy.context.scene
video=scene.sequence_editor_create()
edit=video.strips
scene.render.resolution_x=960
scene.render.resolution_y=540
scene.render.resolution_percentage=100
scene.render.fps=30
scene.render.fps_base=1.0
scene.render.use_sequencer=True
scene.view_settings.view_transform='Standard'
scene.sequencer_colorspace_settings.name='sRGB'
at=1
for label,frames in [('duel',144),('guard',96),('hit',96),('break',96),('walk',60),('run',60),('dodge',60)]:
    first=source/label/'000.jpg'
    s=edit.new_image(label,str(first),1,at)
    for i in range(1,frames):
        p=source/label/f'{i:03}.jpg'
        assert p.exists(), p
        s.elements.append(p.name)
    s.frame_final_duration=frames
    at+=frames
scene.frame_start=1
scene.frame_end=at-1
scene.render.filepath=str(dest)
settings=scene.render.image_settings
if hasattr(settings,'media_type'):
    settings.media_type='VIDEO'
    if 'FFMPEG' in settings.bl_rna.properties['file_format'].enum_items.keys():
        settings.file_format='FFMPEG'
else:
    settings.file_format='FFMPEG'
codec=scene.render.ffmpeg
codec.format='MPEG4'
codec.codec='H264'
codec.constant_rate_factor='HIGH'
codec.ffmpeg_preset='GOOD'
codec.gopsize=15
codec.audio_codec='NONE'
bpy.ops.render.render(animation=True)
assert dest.exists() and dest.stat().st_size>100000
print('ENCODED', dest, at-1)

