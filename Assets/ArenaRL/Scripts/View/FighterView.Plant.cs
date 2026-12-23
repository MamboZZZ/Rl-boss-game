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

        // The cedar canopy often puts both players in existing directional shadow. Project a
        // broader, diffuse occlusion from the final skinned pose alongside the narrow sole contacts.
        Renderer bodyShade;
        MaterialPropertyBlock shadePose;
        static readonly int CastEnds = Shader.PropertyToID("_CastEnds");
        static readonly int CastLegs = Shader.PropertyToID("_CastLegs");
        static readonly int CastArms = Shader.PropertyToID("_CastArms");
        static readonly int CastWeight = Shader.PropertyToID("_CastWeight");

        void BindBodyShade()
        {
            if (!contactMaterial || !kBodyBone || !kFootL || !kFootR || !kHead) return;
            var surface = Node("Diffuse shade", interp, Vector3.zero);
            surface.gameObject.AddComponent<MeshFilter>().sharedMesh = contactMesh;
            bodyShade = surface.gameObject.AddComponent<MeshRenderer>();
            bodyShade.sharedMaterial = contactMaterial;
            bodyShade.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bodyShade.receiveShadows = false;
            shadePose = new MaterialPropertyBlock();
        }

        void CastBodyShade(float floor)
        {
            if (!bodyShade) return;
            var sun = RenderSettings.sun;
            var axis = sun ? sun.transform.forward : new Vector3(-.64f, -.68f, -.3f);
            // Blend the high, wide sky with the sun. No projection onto vertical scenery.
            float down = f.IsDead ? Range(.59f-kBodyBone.position.y+floor,0,.23f) : 0;
            Vector3 slope = new Vector3(axis.x, 0, axis.z) * ((.52f-.42f*down) / Mathf.Max(.58f,-axis.y));
            Vector3 Cast(Vector3 joint)
            {
                var p = joint + slope * Mathf.Max(0,joint.y-floor);
                p.y = floor + .004f;
                return p;
            }
            var hip = Cast(kBodyBone.position);
            var head = Cast(kHead.position);
            var pL = Cast(kFootL.position);
            var pR = Cast(kFootR.position);
            var shoulder = Vector3.Lerp(hip,head,.69f);
            var span = interp.right * .227f;
            var centre = (hip + head + pL + pR)*.25f;
            bodyShade.transform.SetPositionAndRotation(centre,Quaternion.identity);
            bodyShade.transform.localScale = new Vector3(3.95f,1,3.95f);
            Vector4 Pair(Vector3 a,Vector3 b) => new Vector4(a.x,a.z,b.x,b.z);
            float lift = Mathf.Max(0, Mathf.Min(kFootL.position.y,kFootR.position.y)-floor-.112f);
            shadePose.SetVector(CastEnds,Pair(hip,head));
            shadePose.SetVector(CastLegs,Pair(pL,pR));
            shadePose.SetVector(CastArms,Pair(shoulder-span,shoulder+span));
            shadePose.SetFloat(CastWeight,Mathf.Lerp(.42f / (1 + 3.5f*lift),.84f,down));
            bodyShade.SetPropertyBlock(shadePose);
        }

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
            BindBodyShade();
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

        // View-space footwork only. Anchors use the interpolated transform and never move the Fighter.
        Vector3 strideDirection;
        bool launch, firstSupportLeft, resetFeet;
        float travelAge, dtView, hipHeight, hipVelocity;
        bool hipReady;
        int pivotFoot, settlingSteps;
        float pivotAge, pivotDuration;
        Vector3 strikeFoot, catchFoot;
        bool evadeStart;

        static float Range(float t, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
        static float Window(float t, float a, float b, float c, float d) => Range(t, a, b) * (1 - Range(t, c, d));
        static float Lift(float u)
        {
            float s = Mathf.Sin(Mathf.PI * Mathf.Clamp01(u));
            return s * s;
        }

        // Start each change of direction on the foot that is already furthest along the new path.
        // Pick a phase close to mid-support. Starting at phase zero made both boots jump into a new pose.
        void AdvanceFeet(float dt, Vector3 local, bool moving, bool backward, float cycle, bool dodge, bool disabled)
        {
            dtView = Mathf.Min(dt, .083f);
            var delta = interp.position - lastRenderPosition;
            resetFeet = disabled || delta.sqrMagnitude > 1.44f || dt > .22f;
            if (resetFeet)
            {
                left.Reset(); right.Reset();
                hipReady = trackedMotion = false;
                pivotFoot = settlingSteps = 0;
                hipVelocity = 0;
                strikeFoot = catchFoot = Vector3.zero;
            }
            lastRenderPosition = interp.position;
            Vector3 dir = interp.TransformDirection(local.normalized);
            launch = moving && (!trackedMotion || Vector3.Dot(dir, strideDirection) < .35f);
            if (launch)
            {
                float projection = Vector3.Dot(left.Previous - right.Previous, dir);
                firstSupportLeft = left.Ready && Mathf.Abs(projection) > .04f ? projection > 0 : !backward;
                float phase = backward ? Mathf.Lerp(.372f, .285f, sprintBlend) : Mathf.Lerp(.187f, .145f, sprintBlend);
                if (trackedMotion && left.Ready && right.Ready)
                {
                    // A sharp cut can start with the near leg already reaching across the old path.
                    // Shorten its first support interval instead of lowering the pelvis until it fits.
                    var origin = (firstSupportLeft ? left.Previous : right.Previous) - interp.position;
                    origin.y = 0;
                    float arc = Vector3.ProjectOnPlane(origin,dir).magnitude;
                    float late = Mathf.Clamp((.115f - Vector3.Dot(origin,dir) + .75f * Mathf.Max(0,arc-.16f)) / cycle, 0, .144f);
                    phase += (backward ? -1 : 1) * late;
                }
                gaitPhase = Mathf.Repeat(phase + (firstSupportLeft ? 0 : .5f), 1);
                travelAge = 0;
            }
            else if (moving)
            {
                float distance = Mathf.Max(0, Vector3.Dot(delta, dir));
                gaitPhase = Mathf.Repeat(gaitPhase + (backward ? -1 : 1) * distance / cycle, 1);
            }
            if (moving || dodge) strideDirection = dir;
            travelAge = moving ? travelAge + dtView : 0;
            trackedMotion = moving;
        }

        // A turn has one support foot. Finish its partner's swing even if input stops mid-step.
        void PlanPivot(bool free, float delta)
        {
            if (!free || resetFeet)
            {
                pivotFoot = settlingSteps = 0;
                return;
            }
            bool yawing = Mathf.Abs(delta) > .12f;
            if (yawing) settlingSteps = 2;
            if (pivotFoot == 0 && yawing)
            {
                pivotFoot = delta > 0 ? 1 : -1;
                pivotAge = 0;
                pivotDuration = .158f;
            }
            if (pivotFoot == 0) return;
            pivotAge += dtView;
            if (pivotAge >= pivotDuration)
            {
                pivotAge -= pivotDuration;
                pivotFoot = -pivotFoot;
                if (!yawing && --settlingSteps < 0) pivotFoot = 0;
                pivotDuration = Mathf.Lerp(.198f, .142f, Mathf.Clamp01(Mathf.Abs(yawSpeed) / 260));
            }
            turnPhase = Mathf.Repeat((pivotFoot < 0 ? .5f : 0) + .5f * pivotAge / pivotDuration, 1);
        }

        // In-place gestures. A checked blow rocks back over planted feet. A broken guard needs a
        // rear catch step, then a short second step. The advance follows the existing action clock.
        bool wasWindingUp, useStrikeStep;
        void Gesture(CombatState state, float phase, bool heavy, bool available)
        {
            // If the strike starts while braking, the check step already carries the body
            // forward. Do not lift the front boot a second time over a returning rear boot.
            bool windingUp = state == CombatState.Windup;
            bool attack = windingUp || state == CombatState.Active || state == CombatState.Recovery;
            if (windingUp && !wasWindingUp) useStrikeStep = available && stopTime >= .552f;
            if (!attack || !available) useStrikeStep = false;
            wasWindingUp = windingUp;
            Vector3 front = Vector3.zero, rear = Vector3.zero;
            if (available && state == CombatState.Staggered)
            {
                float s = Window(phase, .012f, .23f, .71f, .897f);
                rear = new Vector3(.074f * s, .087f * Lift((phase - .012f) / .218f)
                    + .053f * Lift((phase - .71f) / .187f), -.192f * s);
                s = Window(phase, .236f, .417f, .53f, .722f);
                front = new Vector3(-.035f * s, .063f * Lift((phase - .236f) / .181f)
                    + .044f * Lift((phase - .53f) / .192f), -.137f * s);
            }
            else if (available && state==CombatState.Hitstun)
            {
                // A light cut rocks the opposite shoulder before the stance catches it.
                // Delay the supporting step until after hit stop.
                float t=Window(phase,0,.34f,.55f,.96f);
                float rise=.047f*Lift(phase/.34f)+.032f*Lift((phase-.55f)/.41f);
                var brace=new Vector3(.09f*strikeSide*t,rise,-.096f*t)*Mathf.Lerp(1,strikeForce,.6f);
                if (strikeSide>=0) rear=brace;
                else front=brace;
            }
            else if (useStrikeStep)
            {
                var stroke = strikes[strokeIndex];
                float t = state == CombatState.Windup ? Mathf.InverseLerp(heavy ? .32f : .16f,.91f,phase)
                    : state == CombatState.Recovery ? 1-Mathf.InverseLerp(.34f,.93f,phase) : 1;
                float step = Range(t,0,1);
                // Set the boot heading at push-off so the foot does not slide
                // after it has planted, even when the opponent crosses the blade.
                front = Quaternion.AngleAxis(.55f*launchBearing,Vector3.up)
                    *new Vector3((-.047f-.055f*stroke.side)*step,(heavy ? .098f : .076f)*Lift(t),(stroke.stance+.43f*launchReach)*step);
                float follow = state==CombatState.Active ? phase : state==CombatState.Recovery ? 1-Range(phase,.14f,.48f) : 0;
                rear = new Vector3(.046f*follow,.036f*Lift(follow),.066f*follow);
            }
            float k = 1 - Mathf.Exp(-62 * dtView);
            strikeFoot = Vector3.Lerp(strikeFoot, front, k);
            catchFoot = Vector3.Lerp(catchFoot, rear, k);
        }

        float StabilizeHeight(float desired, float floor, bool moving, bool airborne)
        {
            float y = desired - floor;
            if (!hipReady) { hipReady = true; hipHeight = y; }
            float time = moving ? .043f : airborne ? .064f : .055f;
            hipHeight = Mathf.SmoothDamp(hipHeight, y, ref hipVelocity, time, 2.4f, dtView);
            return floor + hipHeight;
        }

        sealed class Plant
        {
            internal bool locked;
            Vector3 anchor, target, lastStep, kneeAxis;
            Quaternion flat = Quaternion.identity;
            bool wasSupport, stepping, braking, landing;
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

            // Previous is the solved world pose, so the next pivot can begin from the actual heel,
            // including an interrupted swing or the last few centimetres of an evasive movement.
            internal Vector3 Previous { get; private set; }
            internal bool Ready { get; private set; }
            Quaternion previousRotation, pivotRotation, startRotation, supportRotation;
            Vector3 start, idleLocal, dropPoint, takeoffOffset;
            Quaternion idleLocalRotation;
            bool knowIdle, pivoting, swinging, lead;
            float currentClearance;

            internal void Reset()
            {
                locked = pivoting = swinging = stepping = braking = landing = Ready = false;
            }

            static Vector3 OnPlane(Vector3 v) { v.y = 0; return v; }

            void StepTurn(FighterView v, Transform foot, Vector3 rest)
            {
                int leg = this == v.left ? -1 : 1;
                if (!pivoting)
                {
                    pivoting = true;
                    swinging = false;
                    turnAnchor = Previous;
                    pivotRotation = previousRotation;
                }
                if (leg == v.pivotFoot)
                {
                    if (!swinging)
                    {
                        start = turnAnchor;
                        startRotation = pivotRotation;
                        swinging = true;
                    }
                    float x = Mathf.Clamp01(v.pivotAge / v.pivotDuration);
                    float u = Range(x, .025f, .94f);
                    float look = Mathf.Clamp(v.yawSpeed * (.075f * (1 - u) + .025f), -20f, 20f);
                    if (v.settlingSteps < 2) look = 0;
                    var yaw = Quaternion.AngleAxis(look, Vector3.up);
                    Vector3 goal = v.interp.position + yaw * (rest - v.interp.position);
                    float reach = OnPlane(goal - start).magnitude;
                    float lift = Mathf.Clamp01(reach / .11f);
                    currentClearance = (.035f + .052f * Mathf.Clamp01(reach / .32f)) * lift * Lift(x);
                    turnAnchor = Vector3.Lerp(start, goal, u);
                    pivotRotation = Quaternion.Slerp(startRotation, yaw * foot.rotation, u);
                }
                else swinging = false;
                target = turnAnchor;
                foot.rotation = pivotRotation;
            }

            void Travel(FighterView v, Transform foot, float phase, float cycle, Quaternion heading)
            {
                float run = v.sprintBlend;
                float stance = Mathf.Lerp(.54f, .353f, run);
                bool support = phase <= stance;
                float swing = Mathf.InverseLerp(stance, 1, phase);
                float arc = Lift(swing);
                // Begin the leg recovery at toe-off rather than leaving the heel behind the pelvis.
                float flight = Range(swing, 0, 1);
                float toeOff = Range(Mathf.Min(swing, 1-swing), 0, .17f);
                flight += run * .47f * swing * (1 - swing) * (1 - 2 * swing) * toeOff;
                float ahead = (stance * .5f - phase + flight) * cycle;
                var route = v.strideDirection;
                if (Vector3.Dot(route, heading * Vector3.forward) < -.4f) route = -route;
                if (route.sqrMagnitude > .1f) heading = Quaternion.LookRotation(route);
                kneeAxis = heading * Vector3.forward;
                bendWeight = Range(v.travelAge, 0, .148f);
                if (v.launch)
                {
                    locked = false;
                    start = Ready ? Previous : foot.position;
                    startRotation = Ready ? previousRotation : foot.rotation;
                    if ((this == v.left) == v.firstSupportLeft)
                    {
                        anchor = start;
                        supportRotation = startRotation;
                        locked = true;
                    }
                }
                Vector3 point = v.interp.position + heading * new Vector3(side * (.128f - .029f * run), 0, ahead - .051f);
                float roll = Mathf.Sin(swing * Mathf.PI * 2) * (8 + run * 17) + arc * run * 9;
                Quaternion soleRotation = heading * Quaternion.Euler(roll, side * 3, 0) * flat;
                float incoming = Range(v.travelAge, .003f, Mathf.Lerp(.224f, .2f, run));
                if (v.launch) takeoffOffset = OnPlane(start-point);
                if (support)
                {
                    if (!locked)
                    {
                        anchor = point;
                        supportRotation = soleRotation;
                        locked = true;
                    }
                    target = anchor;
                    // Finish the support interval on the ball of the foot. On a retreat,
                    // the heel bears the load and the toes lift first.
                    float trailing = Vector3.Dot(v.interp.position - anchor, v.strideDirection);
                    float press = Range(trailing, Mathf.Lerp(.105f,.235f,run), Mathf.Lerp(.31f,.515f,run));
                    bool retreat = Vector3.Dot(kneeAxis,v.strideDirection) < 0;
                    float pitch = press * (retreat ? -14f : Mathf.Lerp(12f,25f,run));
                    foot.rotation = Quaternion.AngleAxis(pitch, heading * Vector3.right) * supportRotation;
                }
                else
                {
                    if (locked)
                    {
                        // Continue from the rolled toe, not the flat orientation at initial contact.
                        start = Ready ? Previous : anchor;
                        startRotation = Ready ? previousRotation : supportRotation;
                        locked = false;
                    }
                    float departure = Range(Mathf.Min(swing, 1 - swing), 0, .166f);
                    float blend = Mathf.Min(incoming, swing < .5f ? departure : 1f);
                    if (Vector3.Dot(v.strideDirection, kneeAxis) < 0)
                        blend = Mathf.Min(incoming, swing > .5f ? departure : 1f);
                    target = Vector3.Lerp(start, point, blend);
                    if (incoming < 1 && (this == v.left) != v.firstSupportLeft)
                        target = point + takeoffOffset * (1 - incoming);
                    foot.rotation = Quaternion.Slerp(startRotation, soleRotation, blend);
                    float release = Vector3.Dot(v.strideDirection,kneeAxis) < 0 ? 1 - swing : swing;
                    currentClearance = Mathf.Lerp(.077f, .162f, run) * arc
                        + run * .067f * Lift(release/.38f);
                    if (incoming < 1)
                        currentClearance = Mathf.Max(currentClearance * Mathf.Sqrt(incoming), .076f * Lift(v.travelAge/.16f));
                }
                wasSupport = phase < .44f || phase >= .94f;
                braking = landing = false;
                stepping = true;
            }

            void Evade(FighterView v, Transform foot, Vector3 rest)
            {
                var dir = v.strideDirection;
                if (v.evadeStart || !landing)
                {
                    var separation = v.left.Previous - v.right.Previous;
                    bool leftFirst = Vector3.Dot(separation, dir) > 0;
                    lead = (this == v.left) == leftFirst;
                    start = Ready ? Previous : rest;
                    startRotation = Ready ? previousRotation : foot.rotation;
                    anchor = OnPlane(rest - v.interp.position);
                    float projected = Vector3.Dot(anchor, dir);
                    float reach = lead ? .365f : -.45f;
                    dropPoint = anchor + dir * (reach - projected);
                    takeoffOffset = OnPlane(start-rest);
                }
                float u = v.evadePhase;
                float air = lead ? Mathf.InverseLerp(0, .96f, u) : Mathf.InverseLerp(.04f, 1, u);
                Vector3 moving = v.interp.position + Vector3.Lerp(anchor, dropPoint, Range(u,0,.82f));
                // Decay the initial lag over the flight. Blending to an already moving world
                // target here would add a second velocity peak just after takeoff.
                target = moving + takeoffOffset * (1 - Range(u,.15f,.98f));
                currentClearance = (lead ? .126f : .103f) * Mathf.Sin(air * Mathf.PI);
                currentClearance += (lead ? 0 : .043f) * Range(u,.63f,1);
                var facing = Quaternion.LookRotation(v.interp.forward);
                var roll = Quaternion.Euler((lead ? -9 : 22) * Mathf.Sin(air*Mathf.PI), side*6,0);
                foot.rotation = Quaternion.Slerp(startRotation,facing * roll * flat, Range(u,0,.68f));
                wasSupport = lead;
                landing = stepping = true;
                braking = locked = false;
            }

            void Brake(FighterView v, Transform foot, Vector3 rest)
            {
                float power = v.stopPower;
                float time = v.stopTime;
                if (!braking)
                {
                    Vector3 path = v.strideDirection;
                    float distance = Vector3.Dot(lastStep - v.interp.position, path);
                    marker = lastStep;
                    if (landing)
                    {
                        // The simulation can finish its last displacement between two rendered frames.
                        // Carry the airborne boot to the true landing site before keeping contact.
                        marker = v.interp.position + dropPoint;
                        lastStep = marker;
                    }
                    else if (!wasSupport && power > .52f)
                    {
                        float check = Mathf.Clamp(.345f - distance, -.14f, .37f);
                        marker += path * check;
                    }
                    braking = true;
                }
                float t = Mathf.Clamp01(time / (.104f + .055f * power));
                // The lead foot arrives first. Let the trailing leg continue its recovery arc.
                float early = landing && wasSupport ? Range(time, 0, .042f) : Range(t, 0, 1);
                float delay = wasSupport ? (landing ? .22f : Mathf.Lerp(.112f,.19f,power)) : 0;
                float u = Mathf.InverseLerp(delay,delay+.116f+.066f*power,time);
                if (!wasSupport && !landing && power > .52f)
                {
                    Vector3 point = Vector3.Lerp(lastStep, marker, early);
                    float end = Mathf.InverseLerp(.342f,.545f,time);
                    target = Vector3.Lerp(point, rest, Range(end,.11f,.89f));
                    currentClearance = lastClearance * (1-early) + .053f * Lift(end) + .036f * Lift(t);
                    foot.rotation = Quaternion.Slerp(landingRotation,foot.rotation,Range(t,0,1));
                }
                else
                {
                    target = Vector3.Lerp(lastStep, rest, Range(u,.13f,.87f));
                    float height = (.048f + .035f*power) * Mathf.Clamp01(OnPlane(rest-lastStep).magnitude/.125f);
                    currentClearance = lastClearance * (1-early) + height * Lift(u);
                    foot.rotation = Quaternion.Slerp(landingRotation,foot.rotation,Range(u,.09f,.91f));
                }
            }

            internal void Target(FighterView v, Transform foot, float floor, bool moving, bool dodge,
                float phase, float cycle, Quaternion heading)
            {
                var basePose = foot.position;
                target = basePose;
                currentClearance = 0;
                bendWeight = 0;
                bool stopping = !moving && !dodge && stepping && v.stopTime < .552f;
                if (!moving && !dodge && !stopping && v.strideBlend < .01f && v.stepW < .01f)
                {
                    idleLocal = v.interp.InverseTransformPoint(basePose);
                    idleLocalRotation = Quaternion.Inverse(v.interp.rotation) * foot.rotation;
                    knowIdle = true;
                }
                var rest = knowIdle ? v.interp.TransformPoint(idleLocal) : basePose;
                if (stopping && knowIdle) foot.rotation = v.interp.rotation * idleLocalRotation;
                if (v.pivotFoot == 0 || moving || dodge || stopping) pivoting = false;
                if (moving) Travel(v, foot, phase, cycle, heading);
                else if (dodge) Evade(v, foot, rest);
                else
                {
                    locked = false;
                    if (stopping) Brake(v, foot, rest);
                    else
                    {
                        stepping = braking = landing = false;
                        if (v.pivotFoot != 0 && Ready) StepTurn(v, foot, rest);
                    }
                    var gesture = this == v.left ? v.strikeFoot : v.catchFoot;
                    target += v.interp.TransformDirection(gesture);
                    currentClearance += gesture.y;
                }
                if (moving && Ready && !v.launch && currentClearance < .022f && lastClearance < .022f)
                {
                    // Match the velocity of the heel/toe contact patch while the ankle rolls.
                    var corrected = Vector3.zero;
                    float total = 0;
                    float bottom = Lowest(foot);
                    Quaternion reverseRoll = previousRotation * Quaternion.Inverse(foot.rotation);
                    foreach (var p in sole)
                    {
                        if (!p.bone) continue;
                        Vector3 offset = p.bone.TransformPoint(p.local) - basePose;
                        var old = reverseRoll * offset;
                        float gap = Mathf.Max(Previous.y + old.y - floor, basePose.y + offset.y - bottom);
                        float w = 1 - Range(gap, .005f, .029f);
                        corrected += (Previous + old - offset) * w;
                        total += w;
                    }
                    if (total > .001f)
                    {
                        var d = OnPlane(corrected / total - target);
                        float touch = 1 - Range(Mathf.Max(lastClearance,currentClearance), .012f, .022f);
                        target += Vector3.ClampMagnitude(d, .052f) * touch;
                        if (locked) anchor = target;
                    }
                }
                float ground = basePose.y - (Lowest(foot) - floor) + .003f;
                target.y = ground + currentClearance;
                if (moving || dodge)
                {
                    lastStep = target;
                    lastClearance = currentClearance;
                    landingRotation = foot.rotation;
                }
            }

            internal float NeedDrop(Transform foot)
            {
                var knee = foot.parent;
                var hip = knee.parent;
                float length = Vector3.Distance(hip.position, knee.position) + Vector3.Distance(knee.position, foot.position);
                var d = hip.position - target;
                float reach = Mathf.Sqrt(Mathf.Max(.015f, length * length - d.x*d.x - d.z*d.z));
                // A swing foot follows the reachable arc. It must not pull the pelvis down
                // to reach the plane on its first airborne sample.
                if (!locked && stepping && !braking && !landing) return 0;
                float load = 1 - Range(currentClearance, .003f, .042f);
                return load * Mathf.Clamp(d.y - reach + .006f, 0, .105f);
            }

            internal Vector3 Support(Transform foot, float floor)
            {
                return foot.position+Vector3.up*Mathf.Max(0,floor+.004f-Lowest(foot));
            }

            internal void Place(Transform foot, Vector3 goal, Vector3 forward)
            {
                target = goal;
                bendWeight = 0;
                Solve(foot,forward);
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
                Previous = foot.position;
                previousRotation = rot;
                Ready = true;
            }
        }
    }
}
