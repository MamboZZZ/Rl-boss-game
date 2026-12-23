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
        Quaternion previousHead;
        bool haveHead;
        readonly Drape[] cloth = new Drape[9];

        // Bind in head space from the rest landmarks. These are visual bones only.
        struct Feature
        {
            public Transform bone;
            public Vector3 rest;
            public void Bind(Transform joint)
            {
                bone = joint;
                if (bone) rest = bone.localPosition;
            }
            public void Pose(Vector3 displacement) => bone.localPosition = rest + displacement;
        }

        struct Eye
        {
            public Feature upper, lower, brow, iris;
            public bool Bind(Func<string,Transform> bone, string suffix)
            {
                upper.Bind(bone("lidU_" + suffix)); lower.Bind(bone("lidD_" + suffix));
                iris.Bind(bone("iris_" + suffix)); brow.Bind(bone("brow_" + suffix));
                return upper.bone && lower.bone && iris.bone && brow.bone;
            }
        }

        Eye eyeL, eyeR;
        Feature chin;
        Vector3 eyeUp, eyeAcross, eyeForward;
        float expressionAge, nextBlink, tension;
        int blinkIndex;
        bool faceBound;

        // An opt-in portrait capture can sample either end of the same idle expression.
        // Negative values restore the live expression immediately.
        float sampleBreath = -1f, sampleBlink = -1f;
        internal void SampleFace(float opening = -1f, float eyelids = -1f)
        {
            sampleBreath = opening;
            sampleBlink = eyelids;
        }

        internal Transform PortraitAnchor => kHead;
        /// Head and hips in world space, with the half width of the body there in w. Used to keep a stroke from hiding a fighter.
        internal void Outline(Vector4[] figures, int first)
        {
            if (!kHead || !kBodyBone) return;
            Vector3 top = kHead.position+kHead.up*.07f, low = kBodyBone.position;
            figures[first] = new Vector4(top.x,top.y,top.z,.17f);
            figures[first+1] = new Vector4(low.x,low.y,low.z,.29f);
        }
        internal Transform SwordBase => kSwordR ? kSwordR.transform : null;

        // Return the sole after the leg solver, including toe roll and the current boot height.
        internal Vector3 Sole(bool port)
        {
            var boot = port ? kFootL : kFootR;
            if (!boot) return transform.position;
            var p = boot.position;
            if (boot.childCount > 0) p = Vector3.Lerp(p,boot.GetChild(0).position,.52f);
            p.y = (port ? left : right).Lowest(boot);
            return p;
        }
        Vector3 portraitEye;
        int portraitFrame = -10;
        internal void PortraitLook(Vector3 eye)
        {
            portraitEye = eye;
            portraitFrame = Time.frameCount;
        }
        void BindExpression(Func<string,Transform> bone)
        {
            faceBound = eyeL.Bind(bone, "l") && eyeR.Bind(bone, "r") && kHead;
            if (!faceBound) return;
            chin.Bind(bone("chin"));
            // 72 and 26 mm are distances between the rest markers on the R10 rig.
            eyeAcross = (eyeR.iris.rest - eyeL.iris.rest) / 72f;
            eyeUp = ((eyeR.brow.rest - eyeR.lower.rest) + (eyeL.brow.rest - eyeL.lower.rest)) / 52f;
            eyeForward = Vector3.Cross(eyeAcross, eyeUp).normalized * eyeUp.magnitude;
            if (Vector3.Dot(kHead.TransformVector(eyeForward), transform.forward) < 0) eyeForward = -eyeForward;
            nextBlink = teamColor.b > teamColor.r ? 1.46f : 2.65f;
            expressionAge = tension = blinkIndex = 0;
        }

        void Expression(float dt, bool dead, bool focused, bool impact, float progress)
        {
            if (!faceBound) return;
            expressionAge += dt;
            float age = expressionAge - nextBlink;
            float shut = age < 0 ? 0 : age < .073f ? Mathf.SmoothStep(0, 1, age / .073f)
                : Mathf.SmoothStep(1, 0, (age - .097f) / .123f);
            if (age >= .22f)
            {
                nextBlink += 3.37f + 1.14f * Mathf.Sin(++blinkIndex * 2.31f);
            }
            if (impact) shut = Mathf.Max(shut, .78f * Mathf.Clamp01(1 - progress * 2.8f));
            if (sampleBlink >= 0f) shut = Mathf.Clamp01(sampleBlink);
            if (dead) shut = 1;
            float offset = expressionAge + (teamColor.b > teamColor.r ? .13f : 1.9f);
            tension = Mathf.Lerp(tension, impact ? 1 : focused ? .63f : 0, 1 - Mathf.Exp(-dt * 12));
            float glance = .42f * (float)Math.Tanh(4f * Mathf.Sin(2.84f * offset)) + .22f * Mathf.Sin(offset * 5.13f);
            float lift = .12f * Mathf.Sin(offset * 3.89f) + tension * .13f;
            // The menu camera is a stationary observer. Turn the neck first, then the eyes.
            // Instant expiry keeps the game camera completely independent of the pose.
            if (Time.frameCount - portraitFrame <= 1 && gazeAxis != Vector3.zero)
            {
                Vector3 dir = (portraitEye - kHead.position - Vector3.up*.094f).normalized;
                Quaternion look = Quaternion.FromToRotation(kHead.rotation*gazeAxis, dir);
                look = Quaternion.RotateTowards(Quaternion.identity, look, 11f);
                kHead.rotation = look * kHead.rotation;
                glance += 1.77f * Vector3.Dot(dir, kHead.TransformVector(eyeAcross).normalized);
                lift += .33f;
            }
            void Animate(Eye e, float side)
            {
                float amount = Mathf.Clamp01(shut + .065f*tension + .02f + .017f*Mathf.Sin(offset*2.25f + side*.22f));
                // The R11 opening is shallower. Follow the corneal arc so the upper
                // lash line clears the lower lid and rolls forward as the lids meet.
                float roll = 2.98f*amount + .67f*Mathf.Sin(amount*Mathf.PI);
                e.upper.Pose(eyeUp * (-7.99f*amount) + eyeForward * roll);
                e.lower.Pose(eyeUp * (1.95f*amount+.23f*tension) + eyeForward * (.57f*amount));
                e.brow.Pose(eyeUp * (-1.47f*tension - shut*.53f + .33f*Mathf.Sin(offset*2.45f+side*.68f))
                    - eyeAcross * (side*tension*.76f));
                e.iris.Pose(eyeAcross * (glance - side*.17f) + eyeUp*lift);
            }
            Animate(eyeL, -1); Animate(eyeR, 1);
            if (chin.bone)
            {
                // Let the lower lip and jaw set on contact. Never rotate the head or move the sword.
                float air = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.39f, .99f, Mathf.Sin(offset * 1.45f - 2f)));
                float inhale = sampleBreath >= 0f ? Mathf.Clamp01(sampleBreath) :
                    air * (1f-.64f*tension) * (dead || impact ? 0 : 1);
                float breath = .27f + .052f*Mathf.Sin(2.27f*offset) - 2.49f*inhale;
                float brace = .11f*tension + (impact ? .16f*shut : 0);
                chin.Pose(eyeUp*(breath+brace) - eyeForward*(.32f*tension+.28f*inhale));
            }
        }

        void BindDrapes(Func<string,Transform> bone)
        {
            gripL = bone("hand_l");
            gripR = bone("hand_r");
            string[] names = { "skirt_l", "skirt_r", "coat_l", "coat_r", "tail_l", "tail_r", "crest", "tress_l", "tress_r" };
            for (int i = 0; i < names.Length; i++)
                cloth[i] = new Drape(bone(names[i]), i < 2 ? 23f : i < 4 ? 18f : i < 7 ? 15f : 21f);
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
            float period = Mathf.Lerp(.24f, .565f, stopPower);
            float phase = Mathf.Clamp01(stopTime / period);
            pPlant.SetTime(phase * Len(pPlant));
            float brake = !moving && !react && stopTime < period
                ? stopPower * (1 - Range(phase,.39f,1)) * (1-dodge) : 0;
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
            PlanPivot(!moving && dodge < .01f && !react && stopTime >= .552f, delta);
            weightPhase=Mathf.Sin((gaitPhase+.04f)*Mathf.PI*2f);
        }

        // Transfer load through the hips and let the sternum trail the change of support.
        Vector3 WeightShift(float time, float loco, float run, float dodge, float settle, float drive, bool heavy)
        {
            float ready=(1-loco)*(1-dodge);
            float cycle=Mathf.Sin(time*1.23f);
            float pulse=Pulse(stopTime / Mathf.Lerp(.23f,.46f,stopPower),.26f)*stopPower;
            float landing = (1 - dodge) * pulse;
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
        // The ponytail is attached to the skull. Measure its rotation after gaze and
        // the body layers so a stationary swing can tug the tie, too.
        Vector3 HairLag(float dt)
        {
            if (!kHead) return Vector3.zero;
            var head = kHead.rotation;
            var change = head * Quaternion.Inverse(haveHead ? previousHead : head);
            previousHead = head;
            haveHead = true;
            if (dt <= .0001f || dt > .15f || Mathf.Abs(change.w) < .91f) return Vector3.zero;
            var spin = new Vector3(change.x, change.y, change.z) * (2f * Mathf.Sign(change.w) / dt);
            var lag = interp.InverseTransformDirection(spin) * -2.8f;
            return Vector3.ClampMagnitude(lag, 13f);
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
            Vector3 lag=HairLag(dt);
            // Use the wind front of the grass and banners, expressed in the actor's frame.
            float d=interp.position.x*1.05f+interp.position.z*.714f;
            float gust=.43f+.57f*Mathf.Sin(Time.time*1.72f-d)+.32f*Mathf.Sin(d*3.63f-Time.time*3.8f);
            var wind=interp.InverseTransformDirection(new Vector3(.87f,0,.49f))*(gust*ArenaPresentation.Current.wind);
            var drift=new Vector3(-wind.z*2.25f,wind.x*1.65f,wind.x*2.84f);
            for(int i=0;i<2;i++)
            {
                float s = i==0 ? -1:1;
                float flap=weightPhase*strideBlend*s;
                cloth[i].Update(interp,new Vector3(-lift*6+flap*5,side*10-s*1.6f,-turn*10),dt);
                cloth[i+2].Update(interp,new Vector3(-lift*15+flap*4,side*13-s*3,-turn*14)+drift*.41f,dt);
                cloth[i+4].Update(interp,new Vector3(-lift*23+flap*6,side*22-turn*12-s*8,-turn*11)+drift,dt);
                float sway = Mathf.Sin(expressionAge*2.43f+s*.42f);
                cloth[i+7].Update(interp,new Vector3(Mathf.Clamp(lift*3.7f+flap*2.5f,-4,5)+.7f*sway,
                    side*3.2f-turn*4.3f, Mathf.Clamp(turn*5-side*3.1f,-5,5)+.74f*sway)+.21f*lag+.34f*drift,dt);
            }
            cloth[6].Update(interp,new Vector3(lift*11,-side*8+turn*16,-turn*9)+lag+drift*1.34f,dt);
        }
    }
}
