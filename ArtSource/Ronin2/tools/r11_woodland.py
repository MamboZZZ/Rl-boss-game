"""Build the forest prop library from the Poly Haven files listed in woodland-sources.json.
Blender 5.3: -b --factory-startup --disable-autoexec -P r11_woodland.py -- <inputs> <new output>
Only local, verified data files are opened. This does not run a third-party blend file.
"""
from pathlib import Path
import hashlib,sys,json,shutil
import bpy
import numpy as np
from mathutils import Matrix,Vector

root,out=map(Path,sys.argv[sys.argv.index('--')+1:])
files=json.loads(Path(__file__).with_name('woodland-sources.json').read_text(encoding='utf-8'))
for entry in files:
    p=root/entry['file']
    with p.open('rb') as f:
        if hashlib.sha256(f.read()).hexdigest()!=entry['sha256']:
            raise ValueError('Source mismatch '+p.name)
out.mkdir(parents=True,exist_ok=False)

def pixels(name):
    image=bpy.data.images.load(str(root/name))
    image.colorspace_settings.name='Non-Color'
    w,h=image.size
    rgba=np.empty((h,w,4),dtype='float32')
    image.pixels.foreach_get(rgba.ravel())
    bpy.data.images.remove(image)
    return rgba

def packed(name,data):
    h,w,_=data.shape
    img=bpy.data.images.new(name,width=w,height=h,alpha=True,float_buffer=False)
    img.colorspace_settings.name='Non-Color'
    img.alpha_mode='CHANNEL_PACKED'
    img.pixels.foreach_set(data.ravel())
    img.filepath_raw=str(out/(name+'.png'))
    img.file_format='PNG'
    img.save()
    bpy.data.images.remove(img)

def pack_mask(src,surface):
    # ARM is AO, perceptual roughness, metal. Unity Lit uses R=metal, G=AO, A=smoothness.
    tex=pixels(src)
    result=tex[:,:,[2,0,3,1]].copy(order='C')
    result[:,:,2]=0
    result[:,:,3]=1-tex[:,:,1]
    packed(surface+'_Surface',result)

bpy.ops.wm.read_factory_settings(use_empty=True)
models=[]
for name,label,limit in [
    ('fern_02','Brake',0),('rock_moss_set_01','Boulder',1580),
    ('tree_stump_02','Stump',3640),('dead_tree_trunk','Trunk',3690)]:
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.wm.fbx_import(filepath=str(root/(name+'_2k.fbx')))
    props=sorted([ob for ob in bpy.context.selected_objects if ob.type=='MESH'],key=lambda ob:ob.name)
    assert props
    for idx,ob in enumerate(props):
        ob.name=label+str(idx)
        ob.data.name=ob.name
        ob.data.materials.clear()
        # Keep the vertical origin. The artist has put the floor on the correct cutting plane.
        mesh=ob.data
        matrix=ob.matrix_world.copy()
        box=[matrix@Vector(c)for c in ob.bound_box]
        centre=Vector([.5*(min(c[i]for c in box)+max(c[i]for c in box))for i in (0,1)]+[0])
        ob.parent=None
        mesh.transform(Matrix.Translation(-centre)@matrix)
        ob.matrix_world=Matrix.Identity(4)
        if limit and len(mesh.polygons)>limit:
            d=ob.modifiers.new('Silhouette','DECIMATE')
            d.ratio=limit/len(mesh.polygons)
            d.use_collapse_triangulate=True
            bpy.context.view_layer.objects.active=ob
            bpy.ops.object.modifier_apply(modifier=d.name)
        assert ob.data.uv_layers
        models.append(ob)
        print('LIBRARY',ob.name,len(ob.data.polygons),[round(v,3) for v in ob.dimensions])
    if label=='Brake':
        leaf=pixels(name+'_diff_2k.jpg')
        leaf[:,:,3]=pixels(name+'_alpha_2k.png')[:,:,0]
        packed(label+'_Color',leaf)
    else:
        shutil.copyfile(root/(name+'_diff_2k.jpg'),out/(label+'_Color.jpg'))
    shutil.copyfile(root/(name+'_nor_gl_2k.jpg'),out/(label+'_Normal.jpg'))
    pack_mask(name+'_arm_2k.jpg',label)
pack_mask('bark_brown_02_arm.jpg','Bark')
bpy.ops.object.select_all(action='DESELECT')
for ob in models:ob.select_set(True)
bpy.context.view_layer.objects.active=models[0]
bpy.ops.export_scene.fbx(filepath=str(out/'Woodland.fbx'),use_selection=True,
                         object_types={'MESH'},add_leaf_bones=False,bake_anim=False,
                         axis_forward='-Z',axis_up='Y',use_mesh_modifiers=True)
print('LIBRARY',len(models),'variants')
