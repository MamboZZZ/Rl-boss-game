using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ArenaRL
{
    /// Knight skin (D-019, D-021): the CC0 Quaternius knight, animated from the Fighter's state with a PlayableGraph whose clip
    /// times are set by code every frame. So the animation always matches the game timings exactly; it never drives the game.
    /// The pack has one forward walk and one forward run, so other directions are made in code (D-021): the legs turn toward
    /// the way the fighter moves while the upper body keeps facing forward, and walking backwards plays the cycle in reverse.
    public partial class FighterView
    {
        [Header("Knight skin (optional; empty = primitive character)")]
        public GameObject knightModel;
        public GameObject swordModel;
        public GameObject helmetModel;
        public AnimationClip[] knightClips;          // set by the scene builder, so the clips are included in player builds
        [Tooltip("Knight height in metres (the collision capsule is 2 m).")]
        public float knightHeight = 1.95f;
        [Tooltip("Sword length in metres (D-021: long enough that the blade reaches about the 2 m hit range at full swing). The hit rule decides hits, not the sword.")]
        public float swordLength = 1.5f;
        public Vector3 swordGripEuler = Vector3.zero;

        // Two-handed katana clips made in Blender (ArtSource/KnightAnims.blend, D-025), 24 fps. The phase ends are the key
        // frames of each clip: light 0 hold, 7 wind-up top, 10 end of cut, 17 back to hold; heavy 0, 11 (raised and held),
        // 14 (end of cut), 26. Game timings map onto these phases, so the clips never set the game's timing.
        const float LightWindEnd = 7f / 24f, LightActiveEnd = 10f / 24f, LightEnd = 17f / 24f;
        const float HeavyWindEnd = 11f / 24f, HeavyActiveEnd = 14f / 24f, HeavyEnd = 26f / 24f;

        bool knight;
        Transform kModel, kBodyBone, kHips, kFootL, kFootR, kHead;
        SkinnedMeshRenderer kSkin;
        Renderer kSwordR;
        Material kBladeMat;                          // the material tinted by combat state: "*Blade*" if the sword has one, else the first
        Material[] kMats;
        Color[] kBaseColors;
        bool[] kIsArmor;                             // "Armor" material: team colour, glow and hit flash; skin and boots keep theirs
        PlayableGraph graph;
        AnimationMixerPlayable baseMix;
        AnimationLayerMixerPlayable layers;
        AnimationClipPlayable pIdle, pRun, pWalk, pRoll, pDeath, pJump, pHold, pAttack, pHeavy, pBlock;
        float deadTime, holdW, attackW, heavyW, rollW, blockW, gaitPhase, legYaw, rollTime;
        Quaternion kYaw = Quaternion.identity;

        // Measured from the clips at start-up (BuildKnight), not guessed: how far one loop of the walk and the run carries the
        // body, and the part of the roll where the head is low (the tumble). The values here are only fallbacks; the roll
        // fallback is the head-height range read from Logs/knight_report.txt (Roll_sword: head below 75% of standing 0.40-1.03 s).
        float runCycleMeters = 3.3f, walkCycleMeters = 1.6f, rollStart = 0.40f, rollEnd = 1.02f;
        float rollHeadStand, rollHeadLowest;          // for the start-up log line only

        void BuildKnight()
        {
            knight = true;
            int hide = firstPersonHideLayer >= 0 ? firstPersonHideLayer : gameObject.layer;
            int show = gameObject.layer;
            root = Node("View", interp, new Vector3(0f, -1f, 0f));   // feet

            var go = Instantiate(knightModel, root, false);
            go.name = "Knight";
            kModel = go.transform;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            kSkin = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
            kSkin.updateWhenOffscreen = true;
            kSkin.gameObject.layer = hide;
            float h = Mathf.Max(0.01f, kSkin.bounds.size.y);           // bind pose height
            kModel.localScale = Vector3.one * (knightHeight / h);

            kMats = kSkin.materials;                                    // per-fighter copies, so team colours can differ
            kBaseColors = new Color[kMats.Length];
            kIsArmor = new bool[kMats.Length];
            for (int i = 0; i < kMats.Length; i++)
            {
                kMats[i].EnableKeyword("_EMISSION");
                kBaseColors[i] = kMats[i].HasProperty("_BaseColor") ? kMats[i].GetColor("_BaseColor") : Color.white;
                kIsArmor[i] = kMats[i].name.StartsWith("Armor");
            }

            Transform Bone(string n) { foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t; return null; }
            var palmR = Bone("Palm.R");
            // In this rig the legs hang from Body (not Hips) and the feet are separate IK bones under the root.
            kBodyBone = Bone("Body"); kHips = Bone("Hips");
            kFootL = Bone("Foot.L"); kFootR = Bone("Foot.R");

            // ---- helmet: parented to the Head bone (pack instructions: "Helmets should be parented to the Head bone"). The helmet mesh sits
            // at the origin, so in the rest pose its bounds centre is moved to the middle of the head bone (Head -> Head_end). ----
            var headBone = Bone("Head");
            kHead = headBone;
            if (helmetModel != null && headBone != null)
            {
                var hm = Instantiate(helmetModel, kModel, false);
                hm.name = "Helmet";
                foreach (var c in hm.GetComponentsInChildren<Collider>(true)) Destroy(c);
                var headEnd = Bone("Head_end");
                var hr = hm.GetComponentInChildren<Renderer>(true);
                if (hr != null && headEnd != null)
                    hm.transform.position += Vector3.Lerp(headBone.position, headEnd.position, 0.5f) - hr.bounds.center;
                hm.transform.SetParent(headBone, true);
                foreach (var r in hm.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = hide;
            }

            var clips = KnightClips();

            // ---- animation graph: base layer (idle / run / walk / roll / death / victory jump) + upper-body layers:
            // two-handed hold, light, heavy, block (katana clips, D-025) ----
            var anim = go.GetComponent<Animator>(); if (anim == null) anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = null;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create(name + "_Knight");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            baseMix = AnimationMixerPlayable.Create(graph, 6);
            pIdle = Clip(clips, "Idle_swordRight", baseMix, 0);
            pRun = Clip(clips, "Run_swordRight", baseMix, 1);
            pRoll = Clip(clips, "Roll_sword", baseMix, 2);
            pDeath = Clip(clips, "Death", baseMix, 3);
            pJump = Clip(clips, "Jump", baseMix, 4);
            pWalk = Clip(clips, "Walking", baseMix, 5);
            layers = AnimationLayerMixerPlayable.Create(graph, 5);
            graph.Connect(baseMix, 0, layers, 0);
            layers.SetInputWeight(0, 1f);
            var upperMask = UpperBodyMask(go.transform);               // legs keep walking or standing; no jump (D-021)
            AnimationClipPlayable Layer(string n, int port)
            {
                var p = AnimationClipPlayable.Create(graph, Find(clips, n) ?? new AnimationClip());
                p.SetSpeed(0);
                graph.Connect(p, 0, layers, port);
                layers.SetLayerMaskFromAvatarMask((uint)port, upperMask);
                return p;
            }
            pHold = Layer("Katana_Hold", 1);
            pAttack = Layer("Katana_Light", 2);
            pHeavy = Layer("Katana_Heavy", 3);
            pBlock = Layer("Katana_Block", 4);
            var output = AnimationPlayableOutput.Create(graph, "Out", anim);
            output.SetSourcePlayable(layers);

            // ---- katana: part of the knight model, parented to the right palm in Blender; scabbard on the hips (D-025) ----
            var katana = Bone("Katana");
            var saya = Bone("Saya");
            if (saya != null) foreach (var r in saya.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = hide;
            if (katana != null)
            {
                kSwordR = katana.GetComponent<Renderer>();
                kSwordR.gameObject.layer = show;
                kBladeMat = BladeMaterial(kSwordR);
                var mf = katana.GetComponent<MeshFilter>();
                var tipN = new GameObject("Tip").transform;
                tipN.SetParent(katana, false);
                tipN.localPosition = FarthestAlongLongAxis(mf.sharedMesh);
                SwordTip = tipN;
                if (fxMaterial != null) trail = MakeTrail(tipN.gameObject);
            }
            // ---- older skins: a separate sword model placed in the right hand ----
            else if (swordModel != null && palmR != null)
            {
                var grip = Node("Grip", palmR, Vector3.zero);
                var sw = Instantiate(swordModel, grip, false);
                foreach (var c in sw.GetComponentsInChildren<Collider>(true)) Destroy(c);
                kSwordR = sw.GetComponentInChildren<Renderer>(true);
                kSwordR.gameObject.layer = show;
                kBladeMat = BladeMaterial(kSwordR);
                PlaceSword(sw.transform, palmR);
            }

            // No shield (D-025): the katana blocks. Blocked hits flash the blade instead.
            trimR = new Renderer[0];
            bodyR = new Renderer[0];

            if (showSlash && telegraphMaterial != null) BuildSlash();   // angle set per attack in UpdateKnight
            all = root.GetComponentsInChildren<Renderer>(true);
            MeasureClips(go, clips);                                    // after the sword grip was set from the rest pose
            if (teamColor.b > teamColor.r) Debug.Log($"[ArenaRL] knight clips measured: run cycle {runCycleMeters:0.00} m, walk cycle {walkCycleMeters:0.00} m, roll tumble {rollStart:0.000}-{rollEnd:0.000} s (head height: standing {rollHeadStand:0.00} m, lowest {rollHeadLowest:0.00} m, tumble = below 75% of standing)");
            graph.Evaluate(0f);
        }

        void MeasureClips(GameObject go, AnimationClip[] clips)
        {
            runCycleMeters = CycleMeters(Find(clips, "Run_swordRight"), runCycleMeters, go);
            walkCycleMeters = CycleMeters(Find(clips, "Walking"), walkCycleMeters, go);
            // The tumble is where the HEAD is below 75% of its standing height. The hips were used before (D-021) and gave
            // 0.80-1.00 s, which is only the get-up half: in Logs/knight_report.txt the head is already down from about 0.40 s.
            var roll = Find(clips, "Roll_sword");
            if (roll == null || roll.length <= 0f || kHead == null) return;
            const int N = 50;
            var y = new float[N + 1];
            for (int i = 0; i <= N; i++) { roll.SampleAnimation(go, roll.length * i / N); y[i] = kHead.position.y - kModel.position.y; }
            float stand = Mathf.Max(y[0], y[N]), low = stand * 0.75f, lowest = stand;
            int first = -1, last = -1;
            for (int i = 0; i <= N; i++)
            {
                lowest = Mathf.Min(lowest, y[i]);
                if (y[i] < low) { if (first < 0) first = i; last = i; }
            }
            rollHeadStand = stand; rollHeadLowest = lowest;
            if (first < 0) return;
            rollStart = roll.length * Mathf.Max(0, first - 1) / N;      // one sample (0.025 s) of the dip into the roll
            rollEnd = roll.length * last / N;                           // after the dodge the clip runs on while it fades out
        }

        /// How far the body travels in one loop of an in-place cycle: the planted (lower) foot slides backwards at the body's
        /// speed, so its horizontal movement is summed over the loop. Playback then follows the real speed, so feet do not slide.
        float CycleMeters(AnimationClip c, float fallback, GameObject go)
        {
            if (c == null || c.length <= 0f || kFootL == null || kFootR == null) return fallback;
            const int N = 48;
            float dist = 0f;
            Vector3 pl = Vector3.zero, pr = Vector3.zero;
            for (int i = 0; i <= N; i++)
            {
                c.SampleAnimation(go, c.length * i / N);
                Vector3 l = kFootL.position - kModel.position, r = kFootR.position - kModel.position;
                if (i > 0)
                {
                    Vector3 d = l.y < r.y ? l - pl : r - pr;
                    d.y = 0f;
                    dist += d.magnitude;
                }
                pl = l; pr = r;
            }
            return dist > 0.2f ? dist : fallback;
        }

        /// Per-fighter copy of the material tinted by combat state: the one named "*Blade*" if the sword has one, else the first.
        static Material BladeMaterial(Renderer r)
        {
            var mats = r.materials;
            int bi = System.Array.FindIndex(mats, m => m.name.Contains("Blade"));
            var m = mats[bi < 0 ? 0 : bi];
            m.EnableKeyword("_EMISSION");
            return m;
        }

        /// Tip of a sword mesh: the vertex farthest from the origin (the grip) along the mesh's longest side. A curved blade
        /// bends away from the bounds' centre line, so the bounds corner would miss it. Needs Read/Write on the import.
        static Vector3 FarthestAlongLongAxis(Mesh mesh)
        {
            var b = mesh.bounds;
            int ax = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : b.size.y >= b.size.z ? 1 : 2;
            float sign = Mathf.Abs(b.max[ax]) >= Mathf.Abs(b.min[ax]) ? 1f : -1f;
            Vector3 tip = b.center; tip[ax] = sign > 0f ? b.max[ax] : b.min[ax];
            if (!mesh.isReadable) return tip;
            float best = float.NegativeInfinity;
            foreach (var v in mesh.vertices) if (v[ax] * sign > best) { best = v[ax] * sign; tip = v; }
            return tip;
        }

        void PlaceSword(Transform sw, Transform palm)
        {
            // Blade axis = the longest side of the sword mesh; the end farther from the mesh origin is the tip.
            var mf = sw.GetComponentInChildren<MeshFilter>(true);
            var b = mf.sharedMesh.bounds;
            int ax = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : b.size.y >= b.size.z ? 1 : 2;
            Vector3 axis = Vector3.zero; axis[ax] = Mathf.Abs(b.max[ax]) >= Mathf.Abs(b.min[ax]) ? 1f : -1f;
            float meshLen = b.size[ax];

            // Grip direction in the hand: across the fist, along the thumb (the thumb bone under Palm.R is named "*.L" in this rig).
            Transform fingers = null, thumb = null;
            foreach (var t in palm.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Fingers") && t.name.EndsWith("_end")) fingers = t;
                if (t.name.StartsWith("Thumb2") && t.name.EndsWith("_end")) thumb = t;
            }
            Vector3 fingerDir = fingers != null ? (fingers.position - palm.position).normalized : palm.forward;
            Vector3 bladeDir = thumb != null ? Vector3.ProjectOnPlane(thumb.position - palm.position, fingerDir).normalized : palm.up;

            sw.localPosition = Vector3.zero; sw.localRotation = Quaternion.identity; sw.localScale = Vector3.one;
            Transform meshT = mf.transform;
            sw.rotation = Quaternion.FromToRotation(meshT.TransformDirection(axis), bladeDir) * sw.rotation;
            sw.localRotation = Quaternion.Euler(swordGripEuler) * sw.localRotation;
            float lossy = meshT.lossyScale.x;
            sw.localScale = Vector3.one * (swordLength / Mathf.Max(1e-4f, meshLen * lossy));
            sw.position = palm.position + fingerDir * 0.06f;           // centre of the fist
            var tipN = new GameObject("Tip").transform;
            tipN.SetParent(meshT, false);
            tipN.localPosition = FarthestAlongLongAxis(mf.sharedMesh);
            SwordTip = tipN;
            if (fxMaterial != null) trail = MakeTrail(tipN.gameObject);
        }

        AnimationClip[] KnightClips() => knightClips ?? new AnimationClip[0];

        AnimationClipPlayable Clip(AnimationClip[] clips, string n, AnimationMixerPlayable mix, int port)
        {
            var p = AnimationClipPlayable.Create(graph, Find(clips, n) ?? new AnimationClip());
            p.SetSpeed(0);
            p.SetApplyFootIK(false);
            graph.Connect(p, 0, mix, port);
            return p;
        }

        static AnimationClip Find(AnimationClip[] clips, string n)
        {
            foreach (var c in clips) if (c != null && c.name == n) return c;
            Debug.LogWarning("[ArenaRL] knight clip missing: " + n);
            return null;
        }

        static AvatarMask UpperBodyMask(Transform animRoot)
        {
            var ts = animRoot.GetComponentsInChildren<Transform>(true);
            var m = new AvatarMask { transformCount = ts.Length };
            for (int i = 0; i < ts.Length; i++)
            {
                string path = RelPath(ts[i], animRoot);
                m.SetTransformPath(i, path);
                m.SetTransformActive(i, path.Contains("Abdomen"));      // spine, arms and head; legs keep walking
            }
            return m;
        }

        static string RelPath(Transform t, Transform root)
        {
            if (t == root) return "";
            string p = t.name;
            while (t.parent != null && t.parent != root) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        static float Len(AnimationClipPlayable p) { var c = p.GetAnimationClip(); return c != null ? c.length : 1f; }

        /// Clip time for an attack phase: wind-up, active and recovery map onto the clip's own measured phases.
        static float AttackTime(CombatState s, float p, float windShape, float windEnd, float activeEnd, float end) =>
            s == CombatState.Windup ? Mathf.Lerp(0f, windEnd, windShape)
          : s == CombatState.Active ? Mathf.Lerp(windEnd, activeEnd, p)
          : s == CombatState.Recovery ? Mathf.Lerp(activeEnd, end, p) : end;

        void UpdateKnight(CombatState s, float p, float dt, float t, bool won)
        {
            Vector3 lv = interp.InverseTransformDirection(f.Velocity); lv.y = 0f;
            float speed = lv.magnitude;
            bool dead = f.IsDead, dodge = s == CombatState.Dodging, attack = s == CombatState.Windup || s == CombatState.Active || s == CombatState.Recovery;
            bool heavy = f.AttackIsHeavy && attack;
            float k = 1f - Mathf.Exp(-14f * dt);

            // ---- locomotion: walk below about 1.6 m/s, run above about 3 m/s (thresholds proposed); playback speed follows
            // the measured stride, and the legs turn toward the direction of travel (backwards = the cycle in reverse) ----
            deadTime = dead ? deadTime + dt : 0f;
            rollW = Mathf.MoveTowards(rollW, dodge ? 1f : 0f, dt * (dodge ? 25f : 10f));
            float loco = dead || won || dodge ? 0f : Mathf.Clamp01(speed / 0.8f);
            float runMix = Mathf.Clamp01((speed - 1.6f) / 1.4f);
            bool moving = speed > 0.15f && loco > 0f;
            float ang = moving ? Mathf.Atan2(lv.x, lv.z) * Mathf.Rad2Deg : 0f;
            bool backward = moving && Mathf.Abs(ang) > 100f;
            float legTarget = moving ? Mathf.Clamp(backward ? Mathf.DeltaAngle(0f, ang - 180f) : ang, -80f, 80f) * loco : 0f;
            legYaw = Mathf.LerpAngle(legYaw, legTarget, k);
            float cycle = Mathf.Max(0.1f, Mathf.Lerp(walkCycleMeters, runCycleMeters, runMix));
            gaitPhase = Mathf.Repeat(gaitPhase + (backward ? -1f : 1f) * speed * dt / cycle, 1f);

            float run = loco * runMix * (1f - rollW), walk = loco * (1f - runMix) * (1f - rollW);
            float jump = won ? 1f : 0f, death = dead ? 1f : 0f;
            float idle = Mathf.Max(0f, 1f - run - walk - rollW - jump - death);
            if (dead) { idle = run = walk = 0f; }
            baseMix.SetInputWeight(0, idle); baseMix.SetInputWeight(1, run); baseMix.SetInputWeight(2, dead ? 0f : rollW);
            baseMix.SetInputWeight(3, death); baseMix.SetInputWeight(4, dead ? 0f : jump); baseMix.SetInputWeight(5, walk);

            pIdle.SetTime(Mathf.Repeat(t, Len(pIdle)));
            pRun.SetTime(gaitPhase * Len(pRun));
            pWalk.SetTime(gaitPhase * Len(pWalk));
            // Dodge (0.25 s): only the tumble part of the roll clip is played, then it runs on briefly while it fades out.
            rollTime = dodge ? Mathf.Lerp(rollStart, rollEnd, p) : Mathf.Min(rollTime + dt, Len(pRoll));
            pRoll.SetTime(rollTime);
            pDeath.SetTime(Mathf.Min(deadTime * 1.2f, Len(pDeath)));
            pJump.SetTime(Mathf.Repeat(t, Len(pJump)));

            // ---- upper body: two-handed hold under everything except roll, death and the victory jump; attacks and the
            // block on top. Weights ease in over about 0.06 s instead of popping. ----
            bool block = s == CombatState.Blocking && !dead;
            holdW = Mathf.MoveTowards(holdW, dead || won ? 0f : 1f, dt * 8f);
            layers.SetInputWeight(1, holdW * (1f - rollW));
            pHold.SetTime(Mathf.Repeat(t, Len(pHold)));
            pAttack.SetTime(AttackTime(s, p, p, LightWindEnd, LightActiveEnd, LightEnd));
            attackW = Mathf.MoveTowards(attackW, attack && !f.AttackIsHeavy && !dead ? 1f : 0f, dt * 16f);
            layers.SetInputWeight(2, attackW);
            // Heavy wind-up: the sword goes up fast and is held there (ease-out), so the long wind-up reads as "charging".
            if (heavy) pHeavy.SetTime(AttackTime(s, p, Mathf.Sin(p * Mathf.PI * 0.5f), HeavyWindEnd, HeavyActiveEnd, HeavyEnd));
            heavyW = Mathf.MoveTowards(heavyW, heavy && !dead ? 1f : 0f, dt * 16f);
            layers.SetInputWeight(3, heavyW);
            blockW = Mathf.MoveTowards(blockW, block ? 1f : 0f, dt * 14f);
            pBlock.SetTime(0f);
            layers.SetInputWeight(4, blockW);
            graph.Evaluate(0f);

            // ---- after the clips: directional legs (turn Body and the IK feet, turn Hips back so the upper body faces forward) ----
            if (kBodyBone != null && Mathf.Abs(legYaw) > 0.5f)
            {
                Quaternion q = Quaternion.AngleAxis(legYaw, interp.up);
                Vector3 pivot = kBodyBone.position;
                kBodyBone.rotation = q * kBodyBone.rotation;
                if (kHips != null) kHips.rotation = Quaternion.Inverse(q) * kHips.rotation;
                foreach (var foot in new[] { kFootL, kFootR })
                {
                    if (foot == null) continue;
                    foot.position = pivot + q * (foot.position - pivot);
                    foot.rotation = q * foot.rotation;
                }
            }

            // Heavy: a lean back in the wind-up and a lunge in the swing (the overhead cut itself is in the clip).
            float hp = !heavy ? 0f : s == CombatState.Windup ? Mathf.SmoothStep(0f, 1f, p / 0.5f) : s == CombatState.Active ? 1f : 1f - p;
            float lunge = !heavy ? 0f : s == CombatState.Windup ? -0.08f * hp : s == CombatState.Active ? 0.3f * p : 0.3f * (1f - p);
            float crouch = !heavy ? 0f : s == CombatState.Active ? 0.1f : s == CombatState.Recovery ? 0.1f * (1f - p) : 0.04f * hp;

            // Dodge: the model faces the dash direction while rolling (visual only; the fighter keeps its facing).
            Quaternion yawTarget = dodge && speed > 0.1f ? Quaternion.LookRotation(lv / speed) : Quaternion.identity;
            kYaw = Quaternion.Slerp(kYaw, yawTarget, dodge ? 1f - Mathf.Exp(-40f * dt) : k);
            kModel.localRotation = kYaw;

            // Hit recoil: lean the whole model away from the attacker.
            Quaternion lean = Quaternion.identity;
            if (recoil > 0f && !dead) lean = Quaternion.FromToRotation(Vector3.up, (Vector3.up + recoilDir * 0.35f * recoil).normalized);
            root.localRotation = Quaternion.Slerp(root.localRotation, lean, k);
            root.localPosition = new Vector3(0f, -1f - crouch, lunge) + recoilDir * 0.12f * recoil;

            // Colours: armour in team colour; glow builds in wind-up; darker in recovery. In active only the sword and the
            // slash glow, so the attacker keeps its team colour (review item 6). The hit flash whitens the victim's armour
            // only; skin and boots keep their colours, so the two fighters do not both turn pale at the moment of a hit.
            Color team = teamColor, glow = Color.black;
            Color teamLight = Color.Lerp(teamColor, Color.white, 0.4f);
            if (dead) team = DeadColor;
            else if (s == CombatState.Windup) glow = WindupGlow(teamLight, p);
            else if (s == CombatState.Recovery) team = Color.Lerp(teamColor * 0.45f, teamColor, p);
            bool flash = t < flashUntil;
            for (int i = 0; i < kMats.Length; i++)
            {
                bool armor = kIsArmor[i];
                Color c = armor ? team : kBaseColors[i];
                Color e = armor ? glow : Color.black;
                if (flash && armor) { c = Color.Lerp(c, Color.white, 0.6f); e = Color.white * 0.35f; }
                c.a = 1f;
                kMats[i].SetColor("_BaseColor", c);
                kMats[i].SetColor("_EmissionColor", e);
            }
            if (kSwordR != null)
            {
                // The blade takes over the shield's signals (D-025): pale blue while blocking, white flash on a blocked hit.
                SwordColours(s, p, out var swordCol, out var swordGlow);
                if (block) { swordCol = BlockShieldColor; swordGlow = BlockShieldColor * 0.6f; }
                if (t < shieldFlashUntil) { swordCol = Color.white; swordGlow = Color.white * 2f; }
                kBladeMat.SetColor("_BaseColor", swordCol);
                kBladeMat.SetColor("_EmissionColor", swordGlow);
            }

            if (trail != null) trail.emitting = s == CombatState.Active || (s == CombatState.Windup && p > 0.85f);
            bool visible = !dodgeFlicker || !dodge || Mathf.Repeat(t * 15f, 1f) < 0.6f;
            foreach (var r in all) if (r != slashR) r.enabled = visible;
            if (slashR != null)
            {
                bool on = !dead && (s == CombatState.Active || (s == CombatState.Recovery && p < 0.5f));
                slashR.enabled = on;
                if (on)
                {
                    // Light: diagonal cut from the knight's upper right to lower left. Heavy: straight down (overhead cut).
                    slashR.transform.localRotation = Quaternion.Euler(0f, 0f, f.AttackIsHeavy ? 90f : 35f);
                    UpdateSlash(s == CombatState.Active ? Mathf.Clamp01(0.15f + p) : 1f, s == CombatState.Active ? 1f : 1f - p / 0.5f);
                }
            }
        }

        void OnDestroy()
        {
            UnhookOpponent();
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
