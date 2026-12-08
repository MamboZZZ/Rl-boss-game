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
        [Tooltip("D-027 addendum: cel shader with outline for the samurai skin (Art/Shaders/ArenaToon.shader); empty = the imported URP Lit materials.")]
        public Shader toonShader;
        [Tooltip("Sword smear (SwordSmear): painted body layer and bright core, ArenaRL/FxErode. Empty = the old fixed streak and tip trail.")]
        public Material smearBodyMaterial, smearCoreMaterial;
        [Tooltip("Secondary motion on the ponytail and lower haori panels (SpringBones). Samurai rig only.")]
        public bool springBones = true;
        SwordSmear smear;
        SpringBones springs;

        static readonly System.Collections.Generic.Dictionary<Mesh, Mesh> outlineMeshes = new System.Collections.Generic.Dictionary<Mesh, Mesh>();

        /// Copy of the skin mesh whose tangents hold a smoothed normal (the average over vertices at the same position),
        /// so the toon outline does not crack at hard edges. Tangents are skinned with the mesh; the shader uses no normal map.
        static Mesh OutlineMesh(Mesh src)
        {
            if (outlineMeshes.TryGetValue(src, out var done)) return done;
            var m = Object.Instantiate(src); m.name = src.name + "_Outline";
            var v = m.vertices; var n = m.normals;
            var sum = new System.Collections.Generic.Dictionary<Vector3Int, Vector3>();
            Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 10000f);
            for (int i = 0; i < v.Length; i++) { var k = Key(v[i]); sum[k] = (sum.TryGetValue(k, out var s) ? s : Vector3.zero) + n[i]; }
            var t = new Vector4[v.Length];
            for (int i = 0; i < v.Length; i++) { var a = sum[Key(v[i])].normalized; t[i] = new Vector4(a.x, a.y, a.z, 1f); }
            m.tangents = t;
            outlineMeshes[src] = m;
            return m;
        }

        // Two-handed katana clips made in Blender (ArtSource/KnightAnims.blend, built by ArtSource/tools/knight_clips.py;
        // D-025, D-026), 24 fps. The phase ends are the key frames of each clip (wind-up end, end of cut, back to hold):
        // combo N1 diagonal 7/10/17, N2 rising 6/9/16, N3 flat 6/9/17, N4 thrust 10/13/26; heavy 11/14/26.
        // Game timings map onto these phases, so the clips never set the game's timing.
        // D-028: these phase times and the bone names below are fields, so a skin with another rig (the samurai on the UAL
        // skeleton) can bring its own. The defaults are the katana knight's.
        static readonly string[] ComboClips = { "Katana_N1", "Katana_N2", "Katana_N3", "Katana_N4" };
        [Header("Skin rig and clip phases (defaults = katana knight, D-025; samurai, D-028)")]
        public float[] comboWindEnd = { 7f / 24f, 6f / 24f, 6f / 24f, 10f / 24f };
        public float[] comboActiveEnd = { 10f / 24f, 9f / 24f, 9f / 24f, 13f / 24f };
        public float[] comboEnd = { 17f / 24f, 16f / 24f, 17f / 24f, 26f / 24f };
        public float heavyWindEnd = 11f / 24f, heavyActiveEnd = 14f / 24f, heavyEnd = 26f / 24f;
        public float stepDodgeEnd = 6f / 24f, stepEnd = 10f / 24f;
        [Tooltip("Bone that carries the legs (turned toward the direction of travel).")] public string legRootBone = "Body";
        [Tooltip("Bone turned back so the upper body keeps facing forward.")] public string counterBone = "Hips";
        public string footLBone = "Foot.L", footRBone = "Foot.R";
        [Tooltip("Knight rig: the feet are IK bones under the root, so they are turned with the legs by code. UAL rig: no.")]
        public bool feetAreIK = true;
        [Tooltip("How fast (per second) an attack layer fades back to the hold after the attack ends. Knight 16: its clips end in the hold pose. Samurai lower: its clips end in their own stance.")]
        public float attackFadeOut = 16f;
        [Tooltip("Upper-body layers act on bones whose path contains this name (spine, arms, head).")]
        public string upperBodyKey = "Abdomen";
        [Tooltip("Samurai (D-028): its upper-body clips were baked for the idle pelvis (samurai_export.py reattach), so the upper body is turned by how far the current pelvis (walk, run, dash) is from the idle pelvis. Knight: off.")]
        public bool upperFollowsRefPelvis = false;
        [Tooltip("Turn of the imported model about the vertical (degrees). Samurai: 180.")]
        public float modelYaw = 0f;
        Quaternion kRefPelvis = Quaternion.identity;                 // idle pelvis at t = 0, in the model's space
        // Slash streak tilt per combo step (degrees about the forward axis; 0 = flat right-to-left, 35 = from upper right
        // down to lower left, 215 = from lower left up to upper right). N4 is a thrust: no streak, only the tip trail.
        static readonly float[] ComboSlashTilt = { 35f, 215f, 5f, float.NaN };
        // Quickstep clips (D-026): forward, back, left, right; low stance, no roll. The 0.25 s dodge plays frames 0-6
        // (push-off to the low point), then the clip runs on to frame 10 (recovery) while it fades out.
        static readonly string[] StepClips = { "Katana_StepF", "Katana_StepB", "Katana_StepL", "Katana_StepR" };

        bool knight;
        Transform kModel, kBodyBone, kHips, kFootL, kFootR;
        SkinnedMeshRenderer kSkin;
        Renderer kSwordR;
        Material kBladeMat;                          // the material tinted by combat state: "*Blade*" if the sword has one, else the first
        Material[] kMats;
        Color[] kBaseColors;
        bool[] kIsArmor;                             // "Armor*" material: team colour, glow and hit flash; skin and cloth keep theirs
        float[] kArmorShade;                         // 1 = full team colour; "ArmorDark*" (samurai haori) = a dark team colour
        PlayableGraph graph;
        AnimationMixerPlayable baseMix, stepMix, comboMix;
        AnimationLayerMixerPlayable layers;
        AnimationClipPlayable pIdle, pRun, pWalk, pDeath, pJump, pHold, pHeavy, pBlock, pStagger;
        readonly AnimationClipPlayable[] pStep = new AnimationClipPlayable[4], pCombo = new AnimationClipPlayable[4];
        float deadTime, holdW, attackW, heavyW, stepW, blockW, staggerW, gaitPhase, legYaw, stepTime;
        int comboShown;
        readonly float[] comboW = { 1f, 0f, 0f, 0f };    // combo step weights; they cross-fade, since the samurai's clips do not all start in the hold pose
        Vector2 stepDir = new Vector2(0f, -1f);       // last dash direction in the fighter's frame (x right, y forward)

        // Measured from the clips at start-up (BuildKnight), not guessed: how far one loop of the walk and the run carries the
        // body. The values here are only fallbacks.
        float runCycleMeters = 3.3f, walkCycleMeters = 1.6f;

        void BuildKnight()
        {
            knight = true;
            int hide = firstPersonHideLayer >= 0 ? firstPersonHideLayer : gameObject.layer;
            int show = gameObject.layer;
            root = Node("View", interp, new Vector3(0f, -1f, 0f));   // feet

            var go = Instantiate(knightModel, root, false);
            go.name = "Knight";
            kModel = go.transform;
            kModel.localRotation = Quaternion.Euler(0f, modelYaw, 0f);    // samurai 180: its rig faces +Y in Blender, so it imports facing back
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            kSkin = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
            kSkin.updateWhenOffscreen = true;
            kSkin.gameObject.layer = hide;
            float h = Mathf.Max(0.01f, kSkin.bounds.size.y);           // bind pose height
            kModel.localScale = Vector3.one * (knightHeight / h);

            kMats = kSkin.materials;                                    // per-fighter copies, so team colours can differ
            kBaseColors = new Color[kMats.Length];
            kIsArmor = new bool[kMats.Length];
            kArmorShade = new float[kMats.Length];
            for (int i = 0; i < kMats.Length; i++)
            {
                kMats[i].EnableKeyword("_EMISSION");
                kBaseColors[i] = kMats[i].HasProperty("_BaseColor") ? kMats[i].GetColor("_BaseColor") : Color.white;
                kIsArmor[i] = kMats[i].name.StartsWith("Armor");
                kArmorShade[i] = kMats[i].name.StartsWith("ArmorDark") ? 0.3f : 1f;   // D-027: dark haori in a dark team colour
                if (toonShader != null) { kMats[i].shader = toonShader; kMats[i].SetColor("_BaseColor", kBaseColors[i]); }
            }
            if (toonShader != null) kSkin.sharedMesh = OutlineMesh(kSkin.sharedMesh);

            Transform Bone(string n) { foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t; return null; }
            var palmR = Bone("Palm.R");
            // Knight rig: the legs hang from Body (not Hips) and the feet are separate IK bones under the root.
            // UAL rig (samurai): legs and spine hang from pelvis; turn pelvis, turn spine_01 back; the feet follow the legs.
            kBodyBone = Bone(legRootBone); kHips = Bone(counterBone);
            kFootL = Bone(footLBone); kFootR = Bone(footRBone);

            // ---- helmet: parented to the Head bone (pack instructions: "Helmets should be parented to the Head bone"). The helmet mesh sits
            // at the origin, so in the rest pose its bounds centre is moved to the middle of the head bone (Head -> Head_end). ----
            var headBone = Bone("Head");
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

            // ---- animation graph: base layer (idle / run / walk / quickstep / death / victory jump) + upper-body layers:
            // two-handed hold, light combo N1-N4, heavy, block, stagger (katana clips, D-025, D-026) ----
            var anim = go.GetComponent<Animator>(); if (anim == null) anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = null;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create(name + "_Knight");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            baseMix = AnimationMixerPlayable.Create(graph, 6);
            pIdle = Clip(clips, "Idle_swordRight", baseMix, 0);
            pRun = Clip(clips, "Run_swordRight", baseMix, 1);
            stepMix = AnimationMixerPlayable.Create(graph, 4);          // four quickstep directions, blended by dash direction
            for (int i = 0; i < 4; i++) pStep[i] = Clip(clips, StepClips[i], stepMix, i);
            graph.Connect(stepMix, 0, baseMix, 2);
            pDeath = Clip(clips, "Death", baseMix, 3);
            pJump = Clip(clips, "Jump", baseMix, 4);
            pWalk = Clip(clips, "Walking", baseMix, 5);
            layers = AnimationLayerMixerPlayable.Create(graph, 6);
            graph.Connect(baseMix, 0, layers, 0);
            layers.SetInputWeight(0, 1f);
            var upperMask = UpperBodyMask(go.transform, upperBodyKey); // legs keep walking or standing; no jump (D-021)
            void ToLayer(Playable p, int port)
            {
                graph.Connect(p, 0, layers, port);
                layers.SetLayerMaskFromAvatarMask((uint)port, upperMask);
            }
            AnimationClipPlayable Layer(string n, int port)
            {
                var p = AnimationClipPlayable.Create(graph, Find(clips, n) ?? new AnimationClip());
                p.SetSpeed(0);
                ToLayer(p, port);
                return p;
            }
            pHold = Layer("Katana_Hold", 1);
            comboMix = AnimationMixerPlayable.Create(graph, 4);         // one input per combo step; only the current one is on
            for (int i = 0; i < 4; i++)
            {
                pCombo[i] = AnimationClipPlayable.Create(graph, Find(clips, ComboClips[i]) ?? new AnimationClip());
                pCombo[i].SetSpeed(0);
                graph.Connect(pCombo[i], 0, comboMix, i);
            }
            comboMix.SetInputWeight(0, 1f);
            ToLayer(comboMix, 2);
            pHeavy = Layer("Katana_Heavy", 3);
            pBlock = Layer("Katana_Block", 4);
            pStagger = Layer("Katana_Stagger", 5);
            var output = AnimationPlayableOutput.Create(graph, "Out", anim);
            output.SetSourcePlayable(layers);

            // ---- katana: part of the knight model, parented to the right palm in Blender; scabbard on the hips (D-025) ----
            var katana = Bone("Katana");
            var saya = Bone("Saya");
            if (saya != null) foreach (var r in saya.GetComponentsInChildren<Renderer>(true))
            {
                r.gameObject.layer = hide;
                if (toonShader != null) foreach (var m in r.materials) { var c = m.GetColor("_BaseColor"); m.shader = toonShader; m.SetColor("_BaseColor", c); }
            }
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
                if (smearBodyMaterial != null)
                {
                    smear = gameObject.AddComponent<SwordSmear>();
                    smear.tip = tipN; smear.grip = katana;
                    smear.bodyMaterial = smearBodyMaterial; smear.coreMaterial = smearCoreMaterial;
                }
                else if (fxMaterial != null) trail = MakeTrail(tipN.gameObject);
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

            if (showSlash && telegraphMaterial != null && smear == null) BuildSlash();   // angle set per attack in UpdateKnight
            if (springBones)
            {
                // Ponytail: light, swings wide. Lower haori panels: heavier, stiffer, limited so they do not swing into the legs
                // (their upper bones are baked to clear the legs and stay as the clip has them). Values (proposed).
                springs = new SpringBones();
                var hair = Bone("hair_tail_01");
                if (hair != null) springs.AddChain(hair, 1.2f, 0.35f, 0.4f, 50f, 0.12f);
                foreach (var n in new[] { "haori_back_02", "haori_front_l_02", "haori_front_r_02", "haori_side_l_02", "haori_side_r_02" })
                {
                    var b = Bone(n);
                    if (b != null) springs.AddChain(b, 2.0f, 0.45f, 0.3f, 25f, 0.30f * kModel.lossyScale.y);
                }
            }
            all = root.GetComponentsInChildren<Renderer>(true);
            MeasureClips(go, clips);                                    // after the sword grip was set from the rest pose
            var idleClip = Find(clips, "Idle_swordRight");
            if (upperFollowsRefPelvis && idleClip != null && kBodyBone != null)
            {
                idleClip.SampleAnimation(go, 0f);
                kRefPelvis = Quaternion.Inverse(kModel.rotation) * kBodyBone.rotation;
            }
            if (teamColor.b > teamColor.r) Debug.Log($"[ArenaRL] knight clips measured: run cycle {runCycleMeters:0.00} m, walk cycle {walkCycleMeters:0.00} m");
            graph.Evaluate(0f);
        }

        void MeasureClips(GameObject go, AnimationClip[] clips)
        {
            runCycleMeters = CycleMeters(Find(clips, "Run_swordRight"), runCycleMeters, go);
            walkCycleMeters = CycleMeters(Find(clips, "Walking"), walkCycleMeters, go);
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

        static AvatarMask UpperBodyMask(Transform animRoot, string key)
        {
            var ts = animRoot.GetComponentsInChildren<Transform>(true);
            var m = new AvatarMask { transformCount = ts.Length };
            for (int i = 0; i < ts.Length; i++)
            {
                string path = RelPath(ts[i], animRoot);
                m.SetTransformPath(i, path);
                m.SetTransformActive(i, path.Contains(key));            // spine, arms and head; legs keep walking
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
            bool stagger = s == CombatState.Staggered && !dead;
            float k = 1f - Mathf.Exp(-14f * dt);

            // ---- locomotion: walk below about 1.6 m/s, run above about 3 m/s (thresholds proposed); playback speed follows
            // the measured stride, and the legs turn toward the direction of travel (backwards = the cycle in reverse) ----
            deadTime = dead ? deadTime + dt : 0f;
            stepW = Mathf.MoveTowards(stepW, dodge ? 1f : 0f, dt * (dodge ? 25f : 10f));
            float rollW = stepW;                                        // the quickstep takes the base layer like the old roll did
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
            // Quickstep (D-026): the four direction clips are blended by the dash direction in the fighter's own frame
            // (8 directions and everything between). The model keeps facing the opponent; there is no roll.
            if (dodge && speed > 0.1f) stepDir = new Vector2(lv.x, lv.z) / speed;
            float sum = Mathf.Max(1e-4f, Mathf.Abs(stepDir.x) + Mathf.Abs(stepDir.y));
            stepMix.SetInputWeight(0, Mathf.Max(0f, stepDir.y) / sum);
            stepMix.SetInputWeight(1, Mathf.Max(0f, -stepDir.y) / sum);
            stepMix.SetInputWeight(2, Mathf.Max(0f, -stepDir.x) / sum);
            stepMix.SetInputWeight(3, Mathf.Max(0f, stepDir.x) / sum);
            stepTime = dodge ? Mathf.Lerp(0f, stepDodgeEnd, p) : Mathf.Min(stepTime + dt, stepEnd);
            for (int i = 0; i < 4; i++) pStep[i].SetTime(stepTime);
            pDeath.SetTime(Mathf.Min(deadTime * 1.2f, Len(pDeath)));
            pJump.SetTime(Mathf.Repeat(t, Len(pJump)));

            // ---- upper body: two-handed hold under everything except death and the victory jump (it stays on in the
            // quickstep, so the sword stays ready); combo, heavy, block and stagger on top. Weights ease in over about
            // 0.06 s instead of popping. ----
            bool block = s == CombatState.Blocking && !dead;
            holdW = Mathf.MoveTowards(holdW, dead || won ? 0f : 1f, dt * 8f);
            layers.SetInputWeight(1, holdW);
            pHold.SetTime(Mathf.Repeat(t, Len(pHold)));
            // Combo (D-026): the clip of the current step. Each clip starts and ends in the hold pose, so switching steps
            // between attacks does not pop.
            bool light = attack && !f.AttackIsHeavy && !dead;
            if (light) comboShown = Mathf.Clamp(f.ComboStep, 0, 3);
            float wsum = 0f;
            for (int i = 0; i < 4; i++) { comboW[i] = Mathf.MoveTowards(comboW[i], i == comboShown ? 1f : 0f, dt * 12f); wsum += comboW[i]; }
            for (int i = 0; i < 4; i++) comboMix.SetInputWeight(i, comboW[i] / Mathf.Max(1e-4f, wsum));
            if (light) pCombo[comboShown].SetTime(AttackTime(s, p, p, comboWindEnd[comboShown], comboActiveEnd[comboShown], comboEnd[comboShown]));
            attackW = Mathf.MoveTowards(attackW, light ? 1f : 0f, dt * (light ? 16f : attackFadeOut));
            layers.SetInputWeight(2, attackW);
            // Heavy wind-up: the sword goes up fast and is held there (ease-out), so the long wind-up reads as "charging".
            if (heavy) pHeavy.SetTime(AttackTime(s, p, Mathf.Sin(p * Mathf.PI * 0.5f), heavyWindEnd, heavyActiveEnd, heavyEnd));
            heavyW = Mathf.MoveTowards(heavyW, heavy && !dead ? 1f : 0f, dt * (heavy && !dead ? 16f : attackFadeOut));
            layers.SetInputWeight(3, heavyW);
            blockW = Mathf.MoveTowards(blockW, block ? 1f : 0f, dt * 14f);
            pBlock.SetTime(0f);
            layers.SetInputWeight(4, blockW);
            // Guard broken (D-026): the sword is knocked up and out, then comes back over the stagger time.
            staggerW = Mathf.MoveTowards(staggerW, stagger ? 1f : 0f, dt * (stagger ? 30f : 8f));
            if (stagger) pStagger.SetTime(p * Len(pStagger));
            layers.SetInputWeight(5, staggerW);
            graph.Evaluate(0f);

            // ---- samurai: put the upper body back on the idle pelvis it was baked for (only while the hold layer is on) ----
            if (upperFollowsRefPelvis && kBodyBone != null && kHips != null && holdW > 0f)
            {
                Quaternion fix = kModel.rotation * kRefPelvis * Quaternion.Inverse(kBodyBone.rotation);
                kHips.rotation = Quaternion.Slerp(Quaternion.identity, fix, holdW) * kHips.rotation;
            }

            // ---- after the clips: directional legs (turn Body and the IK feet, turn Hips back so the upper body faces forward) ----
            if (kBodyBone != null && Mathf.Abs(legYaw) > 0.5f)
            {
                Quaternion q = Quaternion.AngleAxis(legYaw, interp.up);
                Vector3 pivot = kBodyBone.position;
                kBodyBone.rotation = q * kBodyBone.rotation;
                if (kHips != null) kHips.rotation = Quaternion.Inverse(q) * kHips.rotation;
                if (feetAreIK) foreach (var foot in new[] { kFootL, kFootR })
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
            // Stagger: thrown back at once, then slowly upright again (the clip does the arms and spine).
            float sb = !stagger ? 0f : p < 0.12f ? p / 0.12f : Mathf.Lerp(1f, 0.2f, (p - 0.12f) / 0.88f);
            crouch += 0.06f * sb; lunge -= 0.12f * sb;

            // Hit recoil: lean the whole model away from the attacker.
            Quaternion lean = Quaternion.Euler(-12f * sb, 0f, 0f);
            if (recoil > 0f && !dead) lean *= Quaternion.FromToRotation(Vector3.up, (Vector3.up + recoilDir * 0.35f * recoil).normalized);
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
                Color c = armor ? team * kArmorShade[i] : kBaseColors[i];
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
                float tilt = f.AttackIsHeavy ? 90f : ComboSlashTilt[comboShown];     // heavy: straight down (overhead cut)
                bool on = !dead && !float.IsNaN(tilt) && (s == CombatState.Active || (s == CombatState.Recovery && p < 0.5f));
                slashR.enabled = on;
                if (on)
                {
                    slashR.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
                    UpdateSlash(s == CombatState.Active ? Mathf.Clamp01(0.15f + p) : 1f, s == CombatState.Active ? 1f : 1f - p / 0.5f);
                }
            }
            if (smear != null)
            {
                smear.emitting = !dead && (s == CombatState.Active || (s == CombatState.Windup && p > 0.85f));
                smear.bodyColor = Color.Lerp(teamColor, Color.white, 0.35f);
                smear.coreColor = new Color(1f, 0.97f, 0.9f);
            }
            springs?.Step(dt);
        }

        void OnDestroy()
        {
            UnhookOpponent();
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
