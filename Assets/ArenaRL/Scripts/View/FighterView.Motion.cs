using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ArenaRL
{
    public partial class FighterView
    {
        // A pose-only layer. All inputs below are sampled from rendered transforms.
        // The fighter transform, velocity, combat state and decision clock are never written.
        AnimationMixerPlayable carry;
        AnimationClipPlayable pStride, pFootwork, pPlant, pSlip;
        Transform gripL, gripR;
        Vector3 gripSpan;
        Quaternion gripTwist;
        float weightPhase, pivot, yawSpeed, inertia, overshoot, turnPhase;
        bool haveHeading, gripBound;
        Vector3 lastHeading, lastTravel;
        readonly Drape[] cloth = new Drape[7];

        void BindDrapes(Func<string,Transform> bone)
        {
            gripL = bone("hand_l");
            gripR = bone("hand_r");
            string[] names = { "skirt_l", "skirt_r", "coat_l", "coat_r", "tail_l", "tail_r", "crest" };
            for (int i = 0; i < names.Length; i++)
                cloth[i] = new Drape(bone(names[i]), i < 2 ? 23f : i < 4 ? 18f : 15f);
        }

        // Sample the artist's paired grip once. During layer transitions a normal quaternion blend
        // between two valid poses can still pull the palms apart.
        void BindCarry(GameObject model, AnimationClip[] clips)
        {
            var hold = Find(clips, "Katana_Hold");
            if (!hold || !gripL || !gripR || cloth[6].joint == null) return;
            hold.SampleAnimation(model, 0);
            var inv = Quaternion.Inverse(gripR.rotation);
            gripSpan = inv * (gripL.position - gripR.position);
            gripTwist = inv * gripL.rotation;
            gripBound = gripSpan.magnitude > .045f && gripSpan.magnitude < .23f;
        }

        void CarryTime(float dt, float t, float walk, float run, float dodge, bool moving, bool react)
        {
            pHold.SetTime(Mathf.Repeat(t, Len(pHold)));
            pStride.SetTime(gaitPhase * Len(pStride));
            pFootwork.SetTime(gaitPhase * Len(pFootwork));
            pSlip.SetTime(Mathf.Clamp01(stepTime / Mathf.Max(.05f,stepEnd)) * Len(pSlip));
            float period = Mathf.Lerp(.24f,.51f,stopPower);
            float phase = Mathf.Clamp01(stopTime / period);
            pPlant.SetTime(phase * Len(pPlant));
            float brake = !moving && !react && stopTime < period
                ? stopPower * (1 - Mathf.SmoothStep(0,1,phase)) * (1-dodge) : 0;
            float room = 1 - brake;
            run *= room;
            walk *= room;
            carry.SetInputWeight(0, Mathf.Max(0,1 - walk - run - brake - dodge));
            carry.SetInputWeight(1,run);
            carry.SetInputWeight(2,walk);
            carry.SetInputWeight(3,brake);
            carry.SetInputWeight(4,dodge);
            float delta = haveHeading ? Vector3.SignedAngle(lastHeading,interp.forward,Vector3.up) : 0;
            lastHeading=interp.forward;
            haveHeading=true;
            if (Mathf.Abs(delta)>70f || dt>.2f) { delta=0; yawSpeed=0; }
            yawSpeed=Mathf.Lerp(yawSpeed,Mathf.Clamp(delta/Mathf.Max(.003f,dt),-320,320),1-Mathf.Exp(-14*dt));
            pivot=Mathf.Clamp(yawSpeed/200f,-1,1) * (1 - Mathf.Clamp01(walk+run+dodge));
            if (Mathf.Abs(delta) > .015f) turnPhase=Mathf.Repeat(turnPhase+Mathf.Abs(delta)/79f,1);
            weightPhase=Mathf.Sin((gaitPhase+.04f)*Mathf.PI*2f);
        }

        // Transfer load through the hips and let the sternum trail the change of support.
        Vector3 WeightShift(float time, float loco, float run, float dodge, float settle, float drive, bool heavy)
        {
            float ready=(1-loco)*(1-dodge);
            float cycle=Mathf.Sin(time*1.23f);
            float pulse=Pulse(stopTime / Mathf.Lerp(.23f,.46f,stopPower),.26f)*stopPower;
            float landing=(1-dodge) * pulse;
            float plantSide = Mathf.Cos((gaitPhase-.19f)*Mathf.PI*2f)>0 ? -1:1;
            float step = Mathf.Sin(turnPhase*Mathf.PI*2);
            float sideways = -.041f*weightPhase*loco + .014f*ready*cycle
                         + .033f*plantSide*landing + .032f*step*Mathf.Abs(pivot);
            return new Vector3(sideways + (heavy ? -.059f : -.029f)*drive,
                -.014f*ready*(.5f+.5f*cycle) - .031f*landing - .024f*Mathf.Abs(pivot),
                .027f*loco*run + .026f*ready*Mathf.Sin(time*.7f) - .024f*settle);
        }

        static Vector3 Reach(Transform wrist, Vector3 target)
        {
            var elbow=wrist.parent;
            var upper=elbow.parent;
            float length=(elbow.position-upper.position).magnitude+(wrist.position-elbow.position).magnitude-.0025f;
            return upper.position+Vector3.ClampMagnitude(target-upper.position,length);
        }

        static void BendArm(Transform wrist,Vector3 target,Quaternion rotation)
        {
            var elbow=wrist.parent;
            var arm=elbow.parent;
            Vector3 upper=elbow.position-arm.position,lower=wrist.position-elbow.position;
            Vector3 axis=target-arm.position;
            float d=axis.magnitude;
            if (d<.025f || lower.sqrMagnitude<.001f) return;
            axis/=d;
            var bend=Vector3.ProjectOnPlane(upper,axis);
            if (bend.sqrMagnitude<1e-7f) return;
            float length=(upper.sqrMagnitude-lower.sqrMagnitude+d*d)/(2*d);
            var newArm=axis*length+bend.normalized*Mathf.Sqrt(Mathf.Max(0,upper.sqrMagnitude-length*length));
            arm.rotation=Quaternion.FromToRotation(upper,newArm)*arm.rotation;
            elbow.rotation=Quaternion.FromToRotation(wrist.position-elbow.position,target-elbow.position)*elbow.rotation;
            wrist.rotation=rotation;
        }
        void KeepGrip()
        {
            if(!gripBound) return;
            var rot=gripR.rotation;
            var span=rot*gripSpan;
            var rightGoal=gripR.position;
            if ((gripL.position-rightGoal-span).sqrMagnitude<.00000025f) return;
            for(int i=0;i<3;i++)
            {
                rightGoal=Reach(gripL,rightGoal+span)-span;
                rightGoal=Reach(gripR,rightGoal);
            }
            BendArm(gripR,rightGoal,rot);
            BendArm(gripL,rightGoal+span,rot*gripTwist);
        }

        sealed class Drape
        {
            public readonly Transform joint;
            readonly Quaternion rest;
            readonly float frequency;
            Vector3 position, velocity;
            public Drape(Transform t,float f)
            {
                joint=t;frequency=f;
                if (t) rest=t.localRotation;
            }
            public void Update(Transform frame, Vector3 target,float dt)
            {
                if (!joint) return;
                // Exact critically damped response over a frame, independent of wall-clock speed.
                var d=position-target;
                var v=velocity+frequency*d;
                float f=Mathf.Exp(-frequency*dt);
                position=target+(d+v*dt)*f;
                velocity=(velocity-frequency*dt*v)*f;
                joint.localRotation=rest;
                var q=frame.rotation;
                joint.rotation=q*Quaternion.Euler(position)*Quaternion.Inverse(q)*joint.rotation;
            }
        }
        void Fabric(float dt, Vector3 movement, float drive, float breakPose, float recoilAmount)
        {
            float forward=Mathf.Clamp(movement.z*.25f,-1.3f,1.3f);
            float side=Mathf.Clamp(movement.x*.25f,-1.3f,1.3f);
            float acceleration=Mathf.Clamp((movement.z-lastTravel.z)/Mathf.Max(.01f,dt)*.013f,-1,1);
            lastTravel=movement;
            inertia=Mathf.Lerp(inertia,acceleration,1-Mathf.Exp(-21f*dt));
            overshoot=Mathf.Lerp(overshoot,drive-.95f*breakPose+recoilAmount,1-Mathf.Exp(-15f*dt));
            float turn=Mathf.Clamp(yawSpeed*.005f,-1,1);
            float lift=forward+inertia*.9f+overshoot*.74f;
            for(int i=0;i<2;i++)
            {
                float s = i==0 ? -1:1;
                float flap=weightPhase*strideBlend*s;
                cloth[i].Update(interp,new Vector3(-lift*6+flap*5,side*10-s*1.6f,-turn*10),dt);
                cloth[i+2].Update(interp,new Vector3(-lift*15+flap*4,side*13-s*3,-turn*14),dt);
                cloth[i+4].Update(interp,new Vector3(-lift*23+flap*6,side*22-turn*12-s*8,-turn*11),dt);
            }
            cloth[6].Update(interp,new Vector3(lift*11,-side*8+turn*16,-turn*9),dt);
        }
    }
}
