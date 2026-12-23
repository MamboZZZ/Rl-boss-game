using UnityEngine;

namespace ArenaRL
{
    public partial class FighterView
    {
        // Only the near mesh uses these joints. Hands, fingers and the katana stay
        // on the authored pose. A sleeve near the eye would otherwise obscure the
        // target as the elbows come up. Preserve both lengths and the cuff swing.
        sealed class CameraArm
        {
            readonly Transform upper, elbow, wrist, cuff, collar;
            readonly Transform high, low, cloth, seam;
            readonly float side;

            static Transform CopyJoint(Transform source, Transform[] bindings)
            {
                if (!source) return null;
                int index = System.Array.IndexOf(bindings,source);
                if (index < 0) return null;
                var copy = new GameObject("View "+source.name).transform;
                copy.SetParent(source.parent,false);
                copy.localScale = source.localScale;
                bindings[index] = copy;
                return copy;
            }

            public CameraArm(System.Func<string,Transform> bone, Transform[] bindings, string suffix, float side)
            {
                this.side = side;
                wrist = bone("hand_"+suffix);
                elbow = bone("lowerarm_"+suffix);
                upper = bone("upperarm_"+suffix);
                cuff = bone("sleeve_"+suffix);
                collar = bone("clavicle_"+suffix);
                high = CopyJoint(upper,bindings);
                low = CopyJoint(elbow,bindings);
                cloth = CopyJoint(cuff,bindings);
                seam = CopyJoint(collar,bindings);
            }

            public void Fit(Transform actor)
            {
                if (!low || !high || !wrist) return;
                var aim = actor.TransformPoint(new Vector3(side*.35f,-.103f,-.165f));
                var forearm = elbow.position - wrist.position;
                var bend = Quaternion.FromToRotation(forearm,aim-wrist.position);
                var hinge = wrist.position + bend*forearm;
                low.SetPositionAndRotation(hinge,bend*elbow.rotation);

                var socket = actor.TransformPoint(new Vector3(side*.32f,.067f,-.17f));
                var sweep = Quaternion.FromToRotation(upper.position-elbow.position,socket-hinge);
                void Place(Transform target,Transform joint)
                {
                    if (target) target.SetPositionAndRotation(hinge+sweep*(joint.position-elbow.position),sweep*joint.rotation);
                }
                Place(high,upper);
                Place(cloth,cuff);
                Place(seam,collar);
            }
        }

        CameraArm nearLeft, nearRight;
        Transform nearBack;

        void FitSleeves()
        {
            if (!wrists || !wrists.enabled) return;
            nearLeft.Fit(interp);
            nearRight.Fit(interp);
            if (nearBack) nearBack.SetPositionAndRotation(kSpine3.position-Vector3.up*.35f-interp.forward*.12f,kSpine3.rotation);
        }

        void BindSleeves(System.Func<string,Transform> bone)
        {
            if (!wrists) return;
            var bindings = wrists.bones;
            nearLeft = new CameraArm(bone,bindings,"l",-1);
            nearRight = new CameraArm(bone,bindings,"r",1);
            int back = System.Array.IndexOf(bindings,kSpine3);
            if (back>=0 && kSpine3)
            {
                nearBack = new GameObject("View shoulder seam").transform;
                nearBack.SetParent(kSpine3.parent,false);
                nearBack.localScale = kSpine3.localScale;
                bindings[back] = nearBack;
            }
            wrists.bones = bindings;
            wrists.updateWhenOffscreen = true;
        }
    }
}
