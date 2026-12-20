"""R10 body, expression and animation pass, Blender 5.3 background.
Load Ronin2_r8.blend, run this script, pass -- <unused output directory> [--r11].
Creates a new fitted armature and actor in a new directory without writing the source file.
"""
from pathlib import Path
import sys
import bpy
edition="r11" if "--r11" in sys.argv else "r10"
import json

home = Path(bpy.data.filepath).parent
assert Path(bpy.data.filepath).name == "Ronin2_r8.blend"
out = Path(sys.argv[sys.argv.index('--') + 1])
out.mkdir(parents=True, exist_ok=False)
sys.path.insert(0, str(home / 'tools'))
sys.path.insert(0, str(Path(__file__).resolve().parent))
import ronin_export as exporter
from r8_motion import Animator, k, READY, GUARD, sample

# The pose solver expects the original pre-bake reference, which is retained in R8.
# Using the already baked ready pose would apply a second rotation to the upper spine.
rig = exporter.rig
rig.data.pose_position = 'POSE'
acts = bpy.data.actions
source, old = acts['Source7_Katana_Hold'], acts['Katana_Hold']
old.name = 'Source8_Katana_Hold'
old.use_fake_user = source.use_fake_user = True
source.name = 'Katana_Hold'
original = Animator(rig)
import r10_portrait
r10_portrait.build(out)
if edition == "r11":
    import r11_props
    r11_props.edge()
anim = Animator(rig)
print('Wrist separation, neutral (m)',(anim.hands[1]-anim.hands[0]).length,(original.hands[1]-original.hands[0]).length)
source.name = 'Source7_Katana_Hold'
report = {}

def take(name, keys):
    if name in acts:
        prior = acts[name]
        prior.name = 'Source8_' + name
        prior.use_fake_user = True
    assert all(x[0]<y[0] for x,y in zip(keys,keys[1:]))
    # Remap the wrist centre to the shorter forearms and lowered shoulder girdle.
    keys=[tuple([a[0],a[1]*.95,a[2]*1.045,a[3]*.865,a[4]*.935,a[5]*.948,a[6]-.029,
                 a[7],a[8],a[9],a[10],a[11]-.6,a[12]*.93]) for a in keys]
    anim.animate(name,keys)
    # Solving each wrist only at 30 Hz allowed a visible separation during fast turns.
    # Project both arms together through the subframes and keep quaternions on one hemisphere.
    anim.last = {}
    for i in range(4 * (keys[-1][0] - 1) + 1):
        f = 1 + i * .25
        pose = anim.pose(sample(keys, f))
        for bone, world in pose.items():
            if bone == 'pelvis':
                continue
            parent = anim.pb[bone].parent.name
            local = anim.rest[bone].inverted() @ anim.rest[parent] @ pose[parent].inverted() @ world
            anim.key(bone, local, f)
    # The trajectories above already ease through poses. A second Bezier ease on each
    # individual quaternion channel makes the wrists separate between adjacent samples.
    a = acts[name]
    for layer in a.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                for curve in bag.fcurves:
                    for pt in curve.keyframe_points:
                        pt.interpolation='LINEAR'
                    curve.update()
    report[name] = dict(frames=keys[-1][0], poses=len(keys), reach_mm=round(1000*anim.limit,2),
                        chain_error_mm=round(1000*anim.maxerr,3))
    assert tuple(acts[name].frame_range)==(1.,float(keys[-1][0]))

# Same body-relative convention as r8_motion. Shoulder, hands and gaze finish on separate beats.
# The main idle and guard have different cycle lengths to keep the held guard distinct from resting.
take('Katana_Hold', [k(1,READY),
    (9,-5,18,-.5,.072,.278,.988,20,21,-3,0,-4,3),
    (21,-3,14,-1.8,.094,.27,1.006,24,20,-4,-1,-3,5),
    (31,-4.5,16,-1,.082,.282,1.028,20,24,-2,-.5,-2,6),
    (39,-6.2,21,.3,.051,.295,1.024,14,26,1,2,-2,5),
    (49,-7,26,2.6,.022,.287,.978,10,15,4,1,-4,4),
    (56,-5,25,2,.035,.283,.966,12,14,3,0,-5,3),
    (65,-4.4,23,1,.044,.294,.993,15,20,2,0,-4,4),k(73,READY)])
# Frame 13 is the end of the raise. Only frames 13-73 are looped by the view.
take('Brace',[k(1,READY),
    (3,-4,25,-1,.135,.314,1.124,-20,44,-10,-1,-3,8),
    (5,2,34,2.5,.164,.315,1.262,-64,56,-16,-2,-6,11),
    (7,1.5,33,2,.155,.277,1.223,-60,54,-12,-3,-5,9),
    (10,-1.5,29,.5,.14,.28,1.213,-57,54,-8,-2,-4,8),k(13,GUARD),
    (25,.3,32,2.2,.158,.295,1.241,-61,53,-9,-1,-3,10),
    (39,-1,30,.5,.138,.282,1.216,-59,57,-11,0,-4,9),
    (51,-2.5,26,-1,.124,.272,1.202,-55,60,-8,-1,-5,7),
    (63,-.5,29,0,.142,.287,1.226,-58,58,-9,-3,-4,8),k(73,GUARD)])
take('Absorb',[k(1,GUARD),
    (2,-4,26,-3,.107,.225,1.26,-67,53,-16,-5,-6,5),
    (3,-10,17,-8,.069,.198,1.288,-76,47,-18,-8,-8,1),
    (5,-9,15,-6,.078,.205,1.263,-77,45,-17,-7,-7,1),
    (7,-1,24,-2,.125,.286,1.203,-63,52,-14,-3,-6,7),
    (9,1,34,2,.157,.304,1.231,-55,59,-7,-1,-3,11),k(11,GUARD)])
take('Flinch',[k(1,READY),
    (2,-12,8,-5,.141,.212,1.033,34,22,-9,7,4,2),
    (4,-19,-9,-10,.236,.115,1.058,65,15,-19,20,3,-4),
    (6,-10,-4,-7,.22,.15,.968,60,5,-14,9,-5,-1),
    (8,5,15,-2,.145,.226,.888,36,3,-8,0,-12,3),
    (10,1,22,1,.063,.293,.953,15,14,0,-2,-7,6),k(13,READY)])
take('Katana_Stagger',[k(1,GUARD),
    (3,-11,16,-8,.205,.151,1.331,-22,83,-9,6,8,1),
    (6,-27,-7,-14,.295,.027,1.416,44,77,21,24,16,-4),
    (9,-30,-18,-15,.352,-.078,1.245,87,47,27,32,12,-7),
    (12,-24,-12,-12,.331,-.063,1.069,96,14,24,23,4,-4),
    (15,-5,8,-9,.277,.079,.874,74,2,13,8,-16,-2),
    (18,14,28,-3,.153,.178,.825,46,0,6,-3,-21,2),
    (21,18,37,4,-.009,.248,.847,18,4,1,-9,-17,4),
    (24,8,36,6,-.046,.263,.889,5,5,-4,-5,-10,5),
    (28,-5,23,2,.034,.264,.985,13,18,-1,0,-5,6),
    (31,-7,19,.4,.062,.271,1.016,17,26,1,1,-3,5),k(33,READY)])
# Stance, crossover, opposite stance. Keep the head tracking the opponent during the weight shift.
run=(4,19,-2,.139,.238,.99,33,16,-7,0,-5,5)
take('Stride',[k(1,run),
    (3,6,10,-6,.188,.209,.936,46,11,-13,1,-7,4),
    (6,8,8,-6,.205,.217,.951,52,12,-16,2,-7,3),
    (9,5,17,-2,.121,.25,1.04,31,20,-6,0,-4,6),
    (12,3,27,3,.052,.277,1.069,14,26,1,-1,-4,7),
    (15,6,35,6,-.013,.269,.998,3,17,5,-2,-7,6),
    (18,8,33,4,-.005,.255,.963,5,9,2,-2,-7,4),
    (21,5,24,1,.08,.242,1.01,21,15,-2,0,-4,5),k(25,run)])
take('Footwork',[k(1,READY),
    (5,-2,16,-2,.083,.264,.969,24,17,-4,1,-4,4),
    (9,-1,12,-3,.097,.251,.983,29,16,-5,1,-4,4),
    (13,-4,16,-2,.078,.271,1.019,22,25,-3,0,-3,6),
    (17,-5,24,2,.026,.285,1.011,10,25,2,-1,-3,6),
    (22,-1,29,3,.009,.278,.966,4,13,2,-2,-6,3),
    (26,-3,25,2,.034,.282,.985,12,17,1,-1,-5,4),k(31,READY)])
take('Plant',[k(1,run),
    (3,9,11,-6,.18,.283,.956,48,8,-12,0,-8,6),
    (6,13,16,-6,.157,.31,.913,42,7,-10,-1,-10,8),
    (8,10,25,-1,.082,.326,.931,24,11,-5,0,-7,8),
    (11,0,30,4,.002,.278,.986,7,17,2,1,-5,6),
    (14,-8,23,2,.028,.267,1.031,12,29,3,1,-1,5),
    (16,-7,19,.4,.062,.275,1.026,19,27,1,1,-2,4),k(18,READY)])
take('Slip',[k(1,READY),
    (3,5,11,-5,.178,.225,.954,52,9,-11,1,-7,3),
    (5,11,4,-8,.244,.103,.869,79,4,-18,2,-10,1),
    (8,10,9,-7,.229,.142,.884,72,6,-14,2,-9,2),
    (10,8,14,-5,.197,.223,.896,56,8,-10,1,-8,5),
    (13,1,26,2,.074,.264,.974,24,14,0,-1,-5,7),
    (15,-4.5,23,2,.046,.284,1.013,13,23,2,0,-3,4),k(16,READY)])


import r10_contact
r10_contact.bake(rig, anim)

exporter.CLIPS+=('Brace','Absorb','Flinch','Stride','Footwork','Plant','Slip')
assert all(name in acts for name in exporter.CLIPS)
rig.animation_data.action=acts['Katana_Hold']
bpy.context.scene.frame_set(1)
bpy.context.view_layer.update()

# Keep the fitted result self-contained. The R8 source retains the old outfits
# and the original animation library for future edits and rebuilds.
if edition == 'r11':
    for ob in list(bpy.data.collections['Kenshin'].objects):
        if ob.type == 'MESH' and (ob.hide_render or ob.name in exporter.HIDDEN):
            mesh = ob.data
            bpy.data.objects.remove(ob, do_unlink=True)
            if not mesh.users:
                bpy.data.meshes.remove(mesh)
    for action in list(acts):
        if action.name not in exporter.CLIPS:
            acts.remove(action)
    for material in list(bpy.data.materials):
        if material.users == 0:
            bpy.data.materials.remove(material)
    for image in list(bpy.data.images):
        if image.users == 0 and image.source == 'FILE':
            bpy.data.images.remove(image)
    for name in exporter.CLIPS:
        acts[name].use_fake_user = True

# The retained body and prop textures are shipped by the Unity project.
tex = home.parents[1] / 'Assets/ArenaRL/Art/Ronin/Textures'
for image in bpy.data.images:
    if image.source != 'FILE':
        continue
    name = Path(image.filepath).name
    if not image.packed_file:
        file = tex / name
        if file.is_file():
            image.filepath = str(file)
            image.reload()
            image.pack()
        elif edition == 'r11':
            raise FileNotFoundError(f'{image.name} requires {file}')
    if edition == 'r11':
        # Keep local export paths out of the editable file.
        image.filepath_raw = '//Textures/' + name
        for packed in image.packed_files:
            packed.filepath = image.filepath_raw

bpy.ops.wm.save_as_mainfile(filepath=str(out/f'Ronin2_{edition}.blend'),relative_remap=edition!='r11',compress=True)
(out/'animation.json').write_text(json.dumps(report,indent=1))
print(edition,"export",exporter.export(str(out/f'Ronin_{edition}.fbx'), sample_step=.5))
