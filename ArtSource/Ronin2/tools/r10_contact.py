"""Bimanual grip for the shorter reach. Resample in rig space without changing timing."""
import bpy
from math import sqrt
from mathutils import Vector as V
from r8_motion import at, turn

def bake(rig, anim):
    chains=[tuple(b+'_'+s for b in ('clavicle','upperarm','lowerarm','hand')) for s in ('r','l')]
    def read(f):
        bpy.context.scene.frame_set(int(f),subframe=f-int(f))
        return {n:rig.matrix_world@anim.pb[n].matrix for group in chains for n in group}
    actions=bpy.data.actions
    rig.animation_data.action=actions['Katana_Hold']
    rest=read(1)
    latch=rest['hand_r'].inverted()@rest['hand_l']
    for name in ('Katana_N1','Katana_N2','Katana_N3','Katana_N4','Katana_Heavy'):
        old=actions[name]
        rig.animation_data.action=old
        start,end=map(int,old.frame_range)
        sequence=[(start+j*.25,read(start+j*.25)) for j in range((end-start)*4+1)]
        old.name='Source8_'+name
        old.use_fake_user=True
        action=old.copy()
        action.name=name
        action.use_fake_user=True
        rig.animation_data.action=action
        anim.last={}
        correction=0
        for f,pose in sequence:
            r=pose['hand_r'].copy()
            goals=[r,r@latch]
            lengths=[]
            for _,a,b,h in chains:
                lengths.append(((pose[b].translation-pose[a].translation).length,
                                (pose[h].translation-pose[b].translation).length))
            # Project the pair into both arms' reach envelopes. Preserve the blade axis.
            for k in range(12):
                moved=False
                for (_,a,b,h),goal,(u,v) in zip(chains,goals,lengths):
                    delta=goal.translation-pose[a].translation
                    extra=delta.length-(u+v-.004)
                    if extra>1.e-7:
                        moved=True
                        for target in goals:target.translation-=delta.normalized()*extra
                if not moved:break
            correction=max(correction,(r.translation-pose['hand_r'].translation).length)
            for (clav,a,b,h),goal,(u,v) in zip(chains,goals,lengths):
                root=pose[a].translation
                upper=pose[b].translation-root
                fore=pose[h].translation-pose[b].translation
                axis=goal.translation-root
                d=axis.length
                assert abs(u-v)<d<u+v
                axis.normalize()
                pole=upper-axis*upper.dot(axis)
                if pole.length<.00001:
                    guide=V((.64 if h.endswith('_r') else -.64,-.28,-.73))
                    pole=guide-axis*guide.dot(axis)
                along=(u*u-v*v+d*d)/(2*d)
                mid=root+axis*along+pole.normalized()*sqrt(max(0.,u*u-along*along))
                R=turn(upper,mid-root)
                pose[a]=at(R@pose[a],root)
                pose[b]=at(turn(R.to_3x3()@fore,goal.translation-mid)@R@pose[b],mid)
                pose[h]=goal
                for n in (a,b,h):
                    parent=anim.pb[n].parent.name
                    local=anim.rest[n].inverted()@anim.rest[parent]@pose[parent].inverted()@pose[n]
                    anim.key(n,local,f)
        for layer in action.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    for fc in bag.fcurves:
                        if any('["'+n+'"]' in fc.data_path for chain in chains for n in chain[1:]):
                            for key in fc.keyframe_points:key.interpolation='LINEAR'
                            fc.update()
        print('CONTACT',name,len(sequence),'reach projection max mm',round(correction*1000,2))

