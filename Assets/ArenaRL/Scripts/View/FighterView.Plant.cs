using UnityEngine;

namespace ArenaRL
{
    public partial class FighterView
    {
        static float Pulse(float phase, float peak)
        {
            float t = phase < peak ? phase / peak : (1f - phase) / (1f - peak);
            return Mathf.SmoothStep(0f, 1f, t);
        }

        Transform neck;
        Vector3 gazeAxis;
        float gazeWeight;
        Mesh contactMesh;

        void BindPoseControls()
        {
            var mesh = kSkin.sharedMesh;
            var bones = kSkin.bones;
            var bind = mesh.bindposes;
            int head = System.Array.IndexOf(bones, kHead);
            if (head >= 0 && kHead != null)
            {
                neck = kHead.parent;
                gazeAxis = bind[head].MultiplyVector(kSkin.transform.InverseTransformDirection(interp.forward)).normalized;
            }
            // Share a single soft stamp between the two feet, just above the level arena plane.
            contactMesh = new Mesh { name = "FootContact" };
            contactMesh.vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(-.5f,0,.5f),
                new Vector3(.5f,0,.5f), new Vector3(.5f,0,-.5f) };
            contactMesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            var c = new Color(0, 0, 0, .32f);
            contactMesh.colors = new[] { c,c,c,c };
            contactMesh.triangles = new[] { 0,1,2,2,3,0 };
            var v = mesh.vertices;
            var weights = mesh.boneWeights;
            left.Bind(this, kFootL, v, weights, bones, bind);
            right.Bind(this, kFootR, v, weights, bones, bind);
        }

        void Gaze(float weight, float dt)
        {
            // Follow the fighter's own facing, retaining the clip's turn and reaction.
            if (neck == null || gazeAxis == Vector3.zero) return;
            gazeWeight = Mathf.MoveTowards(gazeWeight, weight, dt * 12);
            Vector3 aim = kHead.rotation * gazeAxis;
            var delta = Quaternion.FromToRotation(aim, interp.forward - .055f * Vector3.up);
            delta = Quaternion.RotateTowards(Quaternion.identity, delta, 32f);
            neck.rotation = Quaternion.Slerp(Quaternion.identity, delta, .36f * gazeWeight) * neck.rotation;
            kHead.rotation = Quaternion.Slerp(Quaternion.identity, delta, .64f * gazeWeight) * kHead.rotation;
        }

        sealed class Plant
        {
            internal bool locked;
            Vector3 anchor, target, lastStep, kneeAxis;
            Quaternion flat = Quaternion.identity;
            bool wasSupport, stepping, braking, landing, turnContact;
            Vector3 turnAnchor;
            Vector3 marker;
            float side, bendWeight, lastClearance;
            Quaternion landingRotation;
            Transform contact;
            struct Point { public Transform bone; public Vector3 local; }
            readonly Point[] sole = new Point[8];

            // Calibrate the actual sole from the bind mesh once. The ankle is above and
            // behind the ball of the foot, so a fixed ankle height buries the toes on stops.
            internal void Bind(FighterView view, Transform foot, Vector3[] vertices, BoneWeight[] weights,
                Transform[] bones, Matrix4x4[] bind)
            {
                if (foot == null) return;
                var skin = view.kSkin.transform;
                int bone = System.Array.IndexOf(bones, foot);
                if (bone >= 0)
                {
                    var local = bind[bone] * skin.worldToLocalMatrix;
                    flat = Quaternion.Inverse(Quaternion.LookRotation(local.MultiplyVector(view.interp.forward),
                        local.MultiplyVector(Vector3.up)));
                    side = Mathf.Sign(view.interp.InverseTransformPoint(local.inverse.MultiplyPoint3x4(Vector3.zero)).x);
                }
                var best = new float[sole.Length];
                for (int n = 0; n < best.Length; n++) best[n] = float.NegativeInfinity;
                for (int i = 0; i < vertices.Length; i++)
                {
                    int b = weights[i].boneIndex0;
                    if (bones[b] == null || !bones[b].IsChildOf(foot)) continue;
                    var pos = view.root.InverseTransformPoint(skin.TransformPoint(vertices[i]));
                    if (pos.y > .028f) continue;
                    for (int n = 0; n < sole.Length; n++)
                    {
                        float a = Mathf.PI * 2 * n / sole.Length;
                        float score = pos.x * Mathf.Cos(a) + pos.z * Mathf.Sin(a) - 2f * pos.y;
                        if (score <= best[n]) continue;
                        best[n] = score;
                        sole[n] = new Point { bone = bones[b], local = bind[b].MultiplyPoint3x4(vertices[i]) };
                    }
                }
                if (view.contactMaterial == null) return;
                contact = Node("Contact", view.interp, Vector3.zero);
                contact.gameObject.AddComponent<MeshFilter>().sharedMesh = view.contactMesh;
                var r = contact.gameObject.AddComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.sharedMaterial = view.contactMaterial;
            }

            internal float Lowest(Transform foot)
            {
                if (sole[0].bone == null) return foot.position.y - .109f;
                float y = float.MaxValue;
                foreach (var p in sole) y = Mathf.Min(y, p.bone.TransformPoint(p.local).y);
                return y;
            }

            internal void Stamp(Transform foot, float floor)
            {
                if (contact == null || foot == null) return;
                float scale = Mathf.Clamp01(1 - (Lowest(foot) - floor) / .21f);
                var dir = foot.childCount == 0 ? foot.forward : foot.GetChild(0).position - foot.position;
                dir.y = 0;
                dir.Normalize();
                Vector3 p = foot.position + dir * .082f;
                p.y = floor + .006f;
                contact.position = p;
                if (dir != Vector3.zero) contact.rotation = Quaternion.LookRotation(dir);
                contact.localScale = new Vector3(.43f * scale, 1, .83f * scale);
            }

            // Mid-stance moves backwards exactly one metre for each metre travelled by the
            // interpolated root. The shorter support interval of a run leaves two flight phases.
            internal void Target(FighterView v, Transform foot, float floor, bool moving, bool dodge,
                float phase, float cycle, Quaternion heading)
            {
                var basePose = foot.position;
                float run = v.sprintBlend;
                float mix = moving ? v.strideBlend * (1f - v.stepW) : 0;
                float stance = Mathf.Lerp(.539f, .368f, run);
                bool planted = phase <= stance;
                float swing = Mathf.Clamp01((phase - stance) / (1 - stance));
                float arc = Mathf.Sin(swing * Mathf.PI);
                float ahead = (stance * .5f - phase) * cycle;
                if (!planted)
                {
                    // Match the relative foot velocity at both liftoff and heel strike.
                    ahead += cycle * Mathf.SmoothStep(0, 1, swing);
                }
                float roll = planted ? 0 : Mathf.Sin(swing * 2f * Mathf.PI) * (9f + 20f * run) + arc * run * 7;
                bendWeight = mix;
                kneeAxis = heading * Vector3.forward;
                foot.rotation = Quaternion.Slerp(foot.rotation, heading * Quaternion.Euler(roll, 0, 0) * flat, mix);
                if (!moving && stepping && !dodge && v.stopTime < .245f)
                    foot.rotation = Quaternion.Slerp(landingRotation, foot.rotation, Mathf.SmoothStep(0, 1, v.stopTime / .245f));
                Vector3 stride = v.interp.position + heading * new Vector3(side * (.125f - .028f * run), 0, ahead - .047f);
                float clearance = Mathf.Lerp(.078f, .189f, run) * arc * arc;
                target = Vector3.Lerp(basePose, stride, mix);
                float lift = Lowest(foot) - floor;
                target.y = basePose.y - lift + .003f + (dodge ? Mathf.Max(0, lift) : clearance * mix);

                // Hold a planted foot in world coordinates as long as it is within reach.
                if (moving || stepping || dodge || Mathf.Abs(v.pivot)<.045f) turnContact=false;
                if (dodge)
                {
                    // Give the push and landing a distinct support side. Keep the feet off
                    // the plane during the travel portion of the quickstep.
                    Vector3 dir = v.interp.TransformDirection(v.travelDirection);
                    bool lead = Vector3.Dot(basePose-v.interp.position, dir) > -.015f;
                    float u = v.evadePhase;
                    float arcHeight = Mathf.Sin(Mathf.PI*Mathf.InverseLerp(lead ? 0 : .12f,lead ? .9f : 1f,u));
                    float light = Mathf.Max(0,arcHeight) * (lead ? .10f : .072f);
                    target.y = basePose.y - lift + .003f + Mathf.Max(light,Mathf.Max(0,lift-.016f));
                    if (!lead && u<.165f) target -= dir*(.122f*(1-Mathf.SmoothStep(0,1,u/.165f)));
                    lastStep = target;
                    lastClearance = Mathf.Max(0, target.y-(basePose.y-lift+.003f));
                    landingRotation = foot.rotation;
                    wasSupport = lead;
                    landing = true;
                    braking = false;
                    stepping = true;
                    locked = false;
                    return;
                }
                if (moving && planted && mix > .86f)
                {
                    if (!locked || (anchor - target).sqrMagnitude > .018f) anchor = target;
                    locked = true;
                    target.x = anchor.x;
                    target.z = anchor.z;
                }
                else locked = false;

                // Settle one foot then the other. Delaying the support leg lets the hip
                // sink over it, instead of both ankles sliding back to idle together.
                if (moving)
                {
                    lastStep = target;
                    landingRotation = foot.rotation;
                    lastClearance = clearance * mix;
                    // Exactly one foot supports a stop, including a stop during a flight phase.
                    wasSupport = phase < .458f || phase >= .958f;
                    braking = landing = false;
                    stepping = true;
                }
                else if (stepping && !dodge && v.stopTime < .51f && (lastStep - target).sqrMagnitude < 1.73f)
                {
                    if (!braking)
                    {
                        var axis = v.interp.TransformDirection(v.brakeDirection);
                        float extension = Vector3.Dot(lastStep - v.interp.position,axis);
                        marker=lastStep;
                        if (!wasSupport && !landing && v.stopPower>.55f && extension>-.13f)
                            marker += axis * Mathf.Clamp(.401f-extension,-.18f,.36f);
                        braking=true;
                    }
                    float delay = wasSupport ? (landing ? .212f : .202f) : 0;
                    float u = Mathf.Clamp01((v.stopTime - delay) / (.104f + .05f * v.stopPower));
                    float floorY = target.y;
                    float blend = Mathf.SmoothStep(0, 1, u);
                    if (!wasSupport && !landing && (marker-lastStep).sqrMagnitude>.0001f && v.stopPower>.55f)
                    {
                        var check = Vector3.Lerp(lastStep, marker, blend);
                        float reposition = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.317f,.506f,v.stopTime));
                        target = Vector3.Lerp(check, target, reposition);
                        floorY += Mathf.Sin(Mathf.PI*reposition)*.047f;
                    }
                    else target = Vector3.Lerp(lastStep, target, blend);
                    // Resolve the sole plane each frame as the ankle unrolls.
                    target.y = floorY + (wasSupport ? 0 : lastClearance * (1f - blend))
                        + Mathf.Sin(Mathf.PI*u) * (.016f + .039f*v.stopPower);
                }
                else { stepping = braking = landing = false; }
                if (!moving && !dodge && !stepping && Mathf.Abs(v.pivot) > .04f)
                {
                    float step = Mathf.Sin(v.turnPhase * Mathf.PI * 2) * side;
                    float load = Mathf.Abs(v.pivot);
                    target.y += Mathf.Max(0,step) * load * .073f;
                    // Keep a support point stationary through each half pivot and
                    // carry the free foot ahead of the yaw before it lands.
                    if (step <= .02f && load>.16f)
                    {
                        if(!turnContact || (target-turnAnchor).sqrMagnitude>.066f)
                            turnAnchor=target;
                        turnContact=true;
                        target.x=turnAnchor.x;
                        target.z=turnAnchor.z;
                    }
                    else if(step>0 && load>.16f)
                    {
                        if(!turnContact) turnAnchor=target;
                        turnContact=true;
                        float x=Mathf.Repeat(v.turnPhase+(side<0?.5f:0f),1f);
                        float t=Mathf.SmoothStep(0,1,Mathf.Clamp01(x*2.2f));
                        float y=target.y;
                        var lead=target+Vector3.Cross(Vector3.up,target-v.interp.position)*(.30f*v.pivot*step);
                        target=Vector3.Lerp(turnAnchor,lead,t);
                        target.y=y;
                        if (t>.999f) turnAnchor=target;
                    }
                }
            }

            internal float NeedDrop(Transform foot)
            {
                var knee = foot.parent;
                var hip = knee.parent;
                float length = Vector3.Distance(hip.position, knee.position) + Vector3.Distance(knee.position, foot.position);
                var d = hip.position - target;
                float reach = Mathf.Sqrt(Mathf.Max(.015f, length * length - d.x*d.x - d.z*d.z));
                return Mathf.Clamp(d.y - reach + .006f, 0, .105f);
            }

            internal void Solve(Transform foot, Vector3 forward)
            {
                var knee = foot.parent;
                var hip = knee.parent;
                var rot = foot.rotation;
                Vector3 delta = target - hip.position;
                float a = Vector3.Distance(hip.position, knee.position);
                float b = Vector3.Distance(knee.position, foot.position);
                if (a < .01f || b < .01f || delta.sqrMagnitude < .0001f) return;
                float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + .001f, a + b - .0005f);
                Vector3 axis = delta.normalized;
                // Preserve the original knee plane even when strafing.
                var bend = Vector3.ProjectOnPlane(knee.position - hip.position, foot.position - hip.position);
                if (bend.sqrMagnitude < .0001f) bend = Vector3.ProjectOnPlane(forward, axis);
                bend = Vector3.ProjectOnPlane(bend, axis).normalized;
                if (bendWeight > 0)
                {
                    var pole = Vector3.ProjectOnPlane(kneeAxis, axis).normalized;
                    bend = Vector3.Lerp(bend, pole, bendWeight).normalized;
                }
                float along = (a*a + d*d - b*b) / (2*d);
                Vector3 thigh = axis * along + bend * Mathf.Sqrt(Mathf.Max(0, a*a - along*along));
                hip.rotation = Quaternion.FromToRotation(knee.position - hip.position, thigh) * hip.rotation;
                knee.rotation = Quaternion.FromToRotation(foot.position - knee.position, hip.position + d * axis - knee.position) * knee.rotation;
                foot.rotation = rot;
            }
        }
    }
}
