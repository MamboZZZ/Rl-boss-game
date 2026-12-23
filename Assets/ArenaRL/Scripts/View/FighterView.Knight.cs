using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ArenaRL
{
    /// Skin (D-019, D-021, D-028): the ronin on the samurai rig (UAL skeleton), animated from the Fighter's state with a
    /// PlayableGraph whose clip times are set by code every frame. So the animation always matches the game timings exactly;
    /// it never drives the game. Other walk directions are made in code (D-021): the legs turn toward the way the fighter
    /// moves while the upper body keeps facing forward, and walking backwards plays the cycle in reverse.
    /// The fields keep their "knight" names (the first skin) so the serialized scene links stay valid.
    public partial class FighterView
    {
        [Header("Skin (ronin, set by RoninImport.AssignRonin; empty = plain capsule)")]
        public GameObject knightModel;
        public AnimationClip[] knightClips;          // set by the scene tools, so the clips are included in player builds
        [Tooltip("Character height in metres (the collision capsule is 2 m).")]
        public float knightHeight = 1.95f;
        [Tooltip("Gi colour of this fighter (sRGB, multiplies the gi's base map). Alpha 0 = use teamColor. Set by RoninImport.AssignRonin.")]
        public Color giColor = new Color(0f, 0f, 0f, 0f);
        [Tooltip("Hit-stun cue (D-039): outline and rim material (Art/Shaders/ArenaHitOutline.shader), drawn by a second skinned renderer only during hit-stun. Empty = no cue.")]
        public Material hitOutlineMaterial;
        [Tooltip("Sword smear (SwordSmear): painted body layer and bright core, ArenaRL/FxErode. Empty = the old fixed streak and tip trail.")]
        public Material smearBodyMaterial, smearCoreMaterial;
        [Tooltip("Secondary motion on the ponytail and lower haori panels (SpringBones). Samurai rig only.")]
        public bool springBones = true;
        SwordSmear smear;
        SpringBones springs;

        static readonly System.Collections.Generic.Dictionary<Mesh, Mesh> outlineMeshes = new System.Collections.Generic.Dictionary<Mesh, Mesh>();

        /// Copy of the skin mesh for the hit-stun outline only (the body keeps its own mesh, so its tangents stay valid for
        /// normal maps): the tangents hold a smoothed normal (the average over vertices at the same position), so the
        /// outline does not crack at hard edges (tangents are skinned with the mesh), and every submesh except the drawn
        /// face overlay (skipFace) is merged into one, so one material draws it. Built once per source mesh.
        static Mesh OutlineMesh(Mesh src, int skipFace)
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
            var tris = new System.Collections.Generic.List<int>();
            for (int s = 0; s < src.subMeshCount; s++) if (s != skipFace) tris.AddRange(src.GetTriangles(s));
            m.subMeshCount = 1;
            m.SetTriangles(tris, 0);
            outlineMeshes[src] = m;
            return m;
        }

        static readonly int IdBaseColor = Shader.PropertyToID("_BaseColor"), IdEmission = Shader.PropertyToID("_EmissionColor"),
            IdOutlineColor = Shader.PropertyToID("_OutlineColor"), IdOutlineWidth = Shader.PropertyToID("_OutlineWidth"),
            IdRimStrength = Shader.PropertyToID("_RimStrength");

        // Katana clips on the samurai rig (D-028; ArtSource/SamuraiRig.blend, samurai_katana.py, samurai_steps.py,
        // samurai_export.py), 30 fps. The phase ends (wind-up end, end of cut, back to hold, in seconds) were measured in
        // Blender (samurai_export.measure: the frames where the katana tip moves fastest) and are set by RoninImport.AssignRonin.
        // Game timings map onto these phases, so the clips never set the game's timing. The defaults below are the same values.
        static readonly string[] ComboClips = { "Katana_N1", "Katana_N2", "Katana_N3", "Katana_N4" };
        [Header("Skin rig and clip phases (samurai rig, D-028)")]
        public float[] comboWindEnd = { 0.200f, 0.200f, 0.567f, 0.200f };
        public float[] comboActiveEnd = { 0.300f, 0.300f, 0.700f, 0.333f };
        public float[] comboEnd = { 0.800f, 0.800f, 1.200f, 0.833f };
        public float heavyWindEnd = 0.333f, heavyActiveEnd = 0.500f, heavyEnd = 1.367f;
        public float stepDodgeEnd = 0.30f, stepEnd = 0.467f;
        [Tooltip("Bone that carries the legs (turned toward the direction of travel).")] public string legRootBone = "pelvis";
        [Tooltip("Bone turned back so the upper body keeps facing forward.")] public string counterBone = "spine_01";
        public string footLBone = "foot_l", footRBone = "foot_r";
        [Tooltip("How fast (per second) an attack layer fades back to the hold after the attack ends (low: the clips end in their own stance).")]
        public float attackFadeOut = 5f;
        [Tooltip("Upper-body layers act on bones whose path contains this name (spine, arms, head).")]
        public string upperBodyKey = "spine_01";
        [Tooltip("D-028: the upper-body clips were baked for the idle pelvis (samurai_export.py reattach), so the upper body is turned by how far the current pelvis (walk, run, dash) is from the idle pelvis.")]
        public bool upperFollowsRefPelvis = true;
        [Tooltip("Turn of the imported model about the vertical (degrees): 180, the rig faces +Y in Blender.")]
        public float modelYaw = 180f;
        Quaternion kRefPelvis = Quaternion.identity;                 // idle pelvis at t = 0, in the model's space
        // Quickstep clips (D-026, samurai_steps.py): forward, back, left, right; low stance, no roll. The dodge plays the clip
        // up to stepDodgeEnd (push-off to the low point), then it runs on to stepEnd (back in the stance) while it fades out.
        static readonly string[] StepClips = { "Katana_StepF", "Katana_StepB", "Katana_StepL", "Katana_StepR" };

        Transform kModel, kBodyBone, kHips, kFootL, kFootR, kSpine3, kHead;
        // Hit-stun cue (D-039): a second skinned renderer on the same bones with the outline/rim material; on only in hit-stun.
        SkinnedMeshRenderer kOutlineR;
        [Tooltip("Foot occlusion on the level ground. Set by RoninImport.")]
        public Material contactMaterial;
        Vector3 lastRenderPosition;
        bool trackedMotion;
        Material kOutlineMat;
        Vector3 localContact = new Vector3(0,.3f,.18f);
        static readonly int ContactWS = Shader.PropertyToID("_ContactWS");
        internal void ContactAt(Vector3 point)
        {
            if (!kOutlineMat || !interp) return;
            localContact = interp.InverseTransformPoint(point);
            kOutlineMat.SetVector(ContactWS,point);
        }
        SkinnedMeshRenderer kSkin;
        SkinnedMeshRenderer wrists;
        internal SkinnedMeshRenderer ActorSkin => kSkin;
        internal Vector3 HipPosition => kBodyBone ? kBodyBone.position : transform.position;
        internal float FallAge => deadTime;

        internal void ShowHands(bool visible)
        {
            if (wrists) wrists.enabled = visible;
            if (visible) FitSleeves();
        }
        Renderer kSwordR;
        Transform scabbard;
        Vector3 scabbardEnd;
        Quaternion scabbardRest;
        Material kBladeMat;                          // the material tinted by combat state: "*Blade*" if the sword has one, else the first
        Material[] kMats;
        Color[] kBaseColors;
        bool[] kIsArmor;                             // "Armor*" material: team colour, glow and hit flash; skin and cloth keep theirs
        float[] kArmorShade;                         // 1 = full team colour; "ArmorDark*" (samurai haori) = a dark team colour
        PlayableGraph graph;
        AnimationMixerPlayable baseMix, stepMix, comboMix;
        AnimationLayerMixerPlayable layers;
        AnimationClipPlayable pIdle, pRun, pWalk, pDeath, pHold, pHeavy, pBlock, pStagger, pAbsorb, pFlinch;
        float evadePhase, guardTime, absorbTime = 1f, travel, strideBlend, sprintBlend, stopTime = 1f, stopPower;
        bool wasDodge;
        Vector3 travelDirection, brakeDirection;
        readonly Plant left = new Plant(), right = new Plant();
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
            f.HitLanded += OnStrike;
            int hide = firstPersonHideLayer >= 0 ? firstPersonHideLayer : gameObject.layer;
            int show = gameObject.layer;
            root = Node("View", interp, new Vector3(0f, -1f, 0f));   // feet

            var go = Instantiate(knightModel, root, false);
            go.name = "Knight";
            kModel = go.transform;
            kModel.localRotation = Quaternion.Euler(0f, modelYaw, 0f);    // samurai 180: its rig faces +Y in Blender, so it imports facing back
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            var skins = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            kSkin = System.Array.Find(skins, skin => skin.name != "WristView");
            wrists = System.Array.Find(skins, skin => skin.name == "WristView");
            if (wrists)
            {
                // This view shares the body's animated bones. Draw it only for the
                // camera that culls this body. The katana is already on the visible layer.
                wrists.enabled = false;
                wrists.gameObject.layer = show;
                wrists.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            kSkin.updateWhenOffscreen = true;
            kSkin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            kSkin.gameObject.layer = hide;
            // The imported animated bounds grow with the new pauldrons. Keep the measured
            // R11 scale on this skeleton so accessories cannot change strides or the grip.
            const float hanaeHeight = 1.95f / 1.1053f;
            bool hanae = knightModel.name == "Ronin_r12" || knightModel.name == "Ronin_r11";
            float h = hanae ? hanaeHeight : Mathf.Max(.01f, kSkin.bounds.size.y);
            kModel.localScale = Vector3.one * (knightHeight / h);

            // Per-fighter copies of the URP Lit materials (made once here; the colours below are set on them without
            // allocating). Copies rather than a MaterialPropertyBlock, so the SRP Batcher still batches them.
            kMats = kSkin.materials;
            if (wrists)
            {
                var slots = wrists.sharedMaterials;
                for (int i=0; i<slots.Length; ++i)
                {
                    string surface = slots[i].name + " (Instance)";
                    var match = System.Array.Find(kMats, m => m.name == surface);
                    if (match) slots[i] = match;
                }
                wrists.sharedMaterials = slots;
            }
            kBaseColors = new Color[kMats.Length];
            kIsArmor = new bool[kMats.Length];
            kArmorShade = new float[kMats.Length];
            int faceSub = -1;
            for (int i = 0; i < kMats.Length; i++)
            {
                kMats[i].EnableKeyword("_EMISSION");
                kBaseColors[i] = kMats[i].HasProperty(IdBaseColor) ? kMats[i].GetColor(IdBaseColor) : Color.white;
                kIsArmor[i] = kMats[i].name.StartsWith("Armor");
                kArmorShade[i] = kMats[i].name.StartsWith("ArmorDark") ? 0.3f : 1f;   // D-027: dark haori in a dark team colour
                if (kMats[i].name.Contains("Face")) faceSub = i;
            }
            if (hitOutlineMaterial != null)
            {
                // Same bones as the body, so it follows every pose; off (and not skinned) except during hit-stun.
                var og = new GameObject("HitOutline");
                og.transform.SetParent(kSkin.transform.parent, false);
                og.transform.SetLocalPositionAndRotation(kSkin.transform.localPosition, kSkin.transform.localRotation);
                og.transform.localScale = kSkin.transform.localScale;
                og.layer = hide;
                kOutlineR = og.AddComponent<SkinnedMeshRenderer>();
                kOutlineR.sharedMesh = OutlineMesh(kSkin.sharedMesh, faceSub);
                kOutlineR.bones = kSkin.bones;
                kOutlineR.rootBone = kSkin.rootBone;
                kOutlineR.updateWhenOffscreen = true;
                kOutlineR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                kOutlineR.receiveShadows = false;
                kOutlineMat = new Material(hitOutlineMaterial);
                kOutlineR.sharedMaterial = kOutlineMat;
                kOutlineR.enabled = false;
            }

            Transform Bone(string n) { foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t; return null; }
            // UAL rig: legs and spine hang from pelvis; turn pelvis, turn spine_01 back; the feet follow the legs.
            kBodyBone = Bone(legRootBone); kHips = Bone(counterBone);
            kFootL = Bone(footLBone); kFootR = Bone(footRBone);
            kSpine3 = Bone("spine_03"); kHead = Bone("Head");
            if (springBones && Bone("sleeve_l")) BindLooseParts(Bone);

            var clips = KnightClips();

            // ---- animation graph: base layer (idle / run / walk / quickstep / death) + upper-body layers:
            // two-handed hold, light combo N1-N4, heavy, block, stagger (katana clips, D-025, D-026) ----
            var anim = go.GetComponent<Animator>(); if (anim == null) anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = null;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create(name + "_Knight");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            baseMix = AnimationMixerPlayable.Create(graph, 5);
            pIdle = Clip(clips, "Idle_swordRight", baseMix, 0);
            pRun = Clip(clips, "Run_swordRight", baseMix, 1);
            stepMix = AnimationMixerPlayable.Create(graph, 4);          // four quickstep directions, blended by dash direction
            for (int i = 0; i < 4; i++) pStep[i] = Clip(clips, StepClips[i], stepMix, i);
            graph.Connect(stepMix, 0, baseMix, 2);
            pDeath = Clip(clips, "Death", baseMix, 3);
            pWalk = Clip(clips, "Walking", baseMix, 4);
            layers = AnimationLayerMixerPlayable.Create(graph, 8);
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
            carry = AnimationMixerPlayable.Create(graph, 5);
            pHold = Clip(clips, "Katana_Hold", carry, 0);
            pStride = Clip(clips, "Stride", carry, 1);
            pFootwork = Clip(clips, "Footwork", carry, 2);
            pPlant = Clip(clips, "Plant", carry, 3);
            pSlip = Clip(clips, "Slip", carry, 4);
            carry.SetInputWeight(0, 1f);
            ToLayer(carry, 1);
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
            pBlock = Layer("Brace", 4);
            pAbsorb = Layer("Absorb", 6);
            pFlinch = Layer("Flinch", 7);
            pStagger = Layer("Katana_Stagger", 5);
            var output = AnimationPlayableOutput.Create(graph, "Out", anim);
            output.SetSourcePlayable(layers);

            // ---- katana: part of the model, on the weapon_r bone in Blender (samurai_katana.py); scabbard on the hip ----
            var katana = Bone("Katana");
            var saya = Bone("Saya");
            if (saya && saya.TryGetComponent<MeshFilter>(out var cover))
            {
                scabbard = saya;
                scabbardEnd = FarthestAlongLongAxis(cover.sharedMesh);
                scabbardRest = saya.localRotation;
            }
            if (saya != null) foreach (var r in saya.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = hide;
            if (katana != null)
            {
                kSwordR = katana.GetComponent<Renderer>();
                kSwordR.gameObject.layer = show;
                var mf = katana.GetComponent<MeshFilter>();
                kBladeMat = BladeMaterial(kSwordR, mf);
                // A textured blade carries its own steel colour, so at rest it is not tinted.
                bladeRest = kBladeMat.HasProperty("_BaseMap") && kBladeMat.GetTexture("_BaseMap") != null ? Color.white : SteelColor;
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
            // No shield (D-025): the katana blocks. Blocked hits flash the blade instead.

            if (showSlash && telegraphMaterial != null && smear == null) BuildSlash();   // angle set per attack in UpdateKnight
            if (springBones && loose == null)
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
            BindPoseControls();
            BindDrapes(Bone);
            BindExpression(Bone);
            all = root.GetComponentsInChildren<Renderer>(true);
            MeasureClips(go, clips);                                    // after the sword tip was found from the rest pose
            BindSleeves(Bone);
            BindCarry(go, clips);
            CalibrateEdge();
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

        /// Per-fighter copy of the material tinted by combat state (wind-up, cut, block, blocked hit): the one named "*Blade*"
        /// if the sword has one. A sword with one atlas material for everything (round 3, "Ronin_Props") gets its blade split
        /// off into a second submesh with its own copy of that material, so the grip and guard are not tinted.
        static Material BladeMaterial(Renderer r, MeshFilter mf)
        {
            var mats = r.materials;
            int bi = System.Array.FindIndex(mats, m => m.name.Contains("Blade"));
            if (bi < 0 && mf != null && mats.Length == 1 && mf.sharedMesh.isReadable)
            {
                mf.sharedMesh = SplitBlade(mf.sharedMesh);
                var blade = new Material(mats[0]) { name = mats[0].name + "_Blade" };
                r.materials = new[] { mats[0], blade };
                mats = r.materials;
                bi = 1;
            }
            var m = mats[bi < 0 ? 0 : bi];
            m.EnableKeyword("_EMISSION");
            return m;
        }

        static readonly System.Collections.Generic.Dictionary<Mesh, Mesh> bladeMeshes = new System.Collections.Generic.Dictionary<Mesh, Mesh>();

        /// Copy of a sword mesh with two submeshes: 0 = grip, guard and collar, 1 = blade. The guard (tsuba) is the widest
        /// cross-section along the sword's long axis (measured in 48 slices; the width is the extent across the slice, so the
        /// blade's curve does not count); the blade is every triangle wholly on the tip's side of it. Built once per mesh.
        static Mesh SplitBlade(Mesh src)
        {
            if (bladeMeshes.TryGetValue(src, out var done)) return done;
            var v = src.vertices; var b = src.bounds;
            int ax = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : b.size.y >= b.size.z ? 1 : 2;
            int a1 = (ax + 1) % 3, a2 = (ax + 2) % 3;
            float sign = Mathf.Abs(b.max[ax]) >= Mathf.Abs(b.min[ax]) ? 1f : -1f;     // the tip is the far end from the grip (origin)
            const int N = 48;
            float lo = b.min[ax], len = Mathf.Max(1e-6f, b.size[ax]);
            var mn = new Vector2[N]; var mx = new Vector2[N];
            for (int i = 0; i < N; i++) { mn[i] = Vector2.positiveInfinity; mx[i] = Vector2.negativeInfinity; }
            foreach (var p in v)
            {
                int i = Mathf.Clamp((int)((p[ax] - lo) / len * N), 0, N - 1);
                var q = new Vector2(p[a1], p[a2]);
                mn[i] = Vector2.Min(mn[i], q); mx[i] = Vector2.Max(mx[i], q);
            }
            int widest = 0; float wBest = -1f;
            for (int i = 0; i < N; i++)
            {
                if (mx[i].x < mn[i].x) continue;
                float w = Mathf.Max(mx[i].x - mn[i].x, mx[i].y - mn[i].y);
                if (w > wBest) { wBest = w; widest = i; }
            }
            float cut = lo + (sign > 0f ? widest + 1 : widest) * len / N;          // tip-side edge of the guard's slice
            var tris = src.triangles;
            var rest = new System.Collections.Generic.List<int>(); var blade = new System.Collections.Generic.List<int>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                bool isBlade = (v[tris[t]][ax] - cut) * sign > 0f && (v[tris[t + 1]][ax] - cut) * sign > 0f && (v[tris[t + 2]][ax] - cut) * sign > 0f;
                (isBlade ? blade : rest).AddRange(new[] { tris[t], tris[t + 1], tris[t + 2] });
            }
            var m = Object.Instantiate(src); m.name = src.name + "_BladeSplit";
            m.subMeshCount = 2;
            m.SetTriangles(rest, 0); m.SetTriangles(blade, 1);
            bladeMeshes[src] = m;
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

        // The first active tick can immediately enter hit stop. Freeze on the crossing,
        // measured at the tip of each R11 take, instead of freezing at the top of the lift.
        static readonly float[] crossing = { .38f, .355f, .35f, .425f };
        static float AttackTime(CombatState state, float p, int cut, float liftEnd, float sweepEnd, float end)
        {
            bool heavy = cut < 0;
            float contact = Mathf.Lerp(liftEnd, sweepEnd, heavy ? .535f : crossing[cut]);
            if (state == CombatState.Windup)
            {
                float release = ReleasePoint(cut);
                if (p < release)
                {
                    float rise = p / release;
                    return liftEnd * Mathf.SmoothStep(0,1,rise);
                }
                float arc = Mathf.InverseLerp(release, 1, p);
                return Mathf.Lerp(liftEnd, contact, arc*arc*(2-arc));
            }
            if (state == CombatState.Active)
                return Mathf.Lerp(contact, sweepEnd, p*(1.39f-.39f*p));
            // A fast follow-through bleeds into a slower return to guard.
            return Mathf.Lerp(sweepEnd, end, p + .13f*p*(1-p)*(1-2*p));
        }

        // The edge arrives before a full flinch or stagger can play. Let the chest
        // yield first and the head trail it, including while combat is in hit stop.
        void FollowImpact()
        {
            if (!kSpine3 || contactAge >= .47f) return;
            Vector3 right = interp.right;
            if (!hitPendingBlocked)
            {
                YieldTorso(right);
                return;
            }
            float span = .187f;
            float stop = Pulse(contactAge/span,.19f);
            float settle = Pulse((contactAge-span*.48f)/(.47f-span*.48f),.42f);
            float spring = stop-.22f*settle;
            float tilt = .32f;
            float yaw = 12.2f*strikeSide + 4.3f*recoilDir.x;
            kSpine3.rotation = Quaternion.AngleAxis(tilt*spring*yaw,interp.up)
                * Quaternion.AngleAxis(tilt*spring*(7.4f*recoilDir.z-8.3f*strikeLift),right)
                * Quaternion.AngleAxis(-tilt*spring*strikeSide*7f,interp.forward) * kSpine3.rotation;
            if (!neck) return;
            float delayed = Pulse((contactAge-.024f)/span,.29f);
            float nod = tilt*(5.1f*stop-(8.5f+strikeLift*4.7f)*delayed+1.63f*settle);
            neck.rotation = Quaternion.AngleAxis(nod,right)
                * Quaternion.AngleAxis(tilt*strikeSide*(7.2f*delayed-5.7f*stop),interp.up)*neck.rotation;
        }

        // An unguarded blow turns the trunk with the cut: waist first, then the chest, and the head whips after them.
        // The body holds the twist while the blade is stuck (hit stop), then swings back once past the stance and settles.
        // Everything here is a view pose. Values are (proposed), judged on frames.
        void YieldTorso(Vector3 right)
        {
            float hold = hitHeavy ? .152f : .112f;                      // matches the hit stop of the match loop
            float reach = 1-Mathf.Exp(-contactAge*46f);
            float free = Mathf.Max(0,contactAge-hold);
            float back = Mathf.Exp(-free*8.4f)*Mathf.Cos(free*9.7f)*(1-Range(contactAge,.36f,.47f));
            float bend = reach*back*strikeForce;
            float yaw = 22f*strikeSide+6f*recoilDir.x;
            float pitch = 12f*recoilDir.z-14f*strikeLift;
            float roll = -15f*strikeSide;
            var lower = Quaternion.AngleAxis(.38f*bend*yaw,interp.up)*Quaternion.AngleAxis(.46f*bend*pitch,right)
                * Quaternion.AngleAxis(.4f*bend*roll,interp.forward);
            if (kHips) kHips.rotation = lower*kHips.rotation;
            kSpine3.rotation = Quaternion.AngleAxis(.62f*bend*yaw,interp.up)*Quaternion.AngleAxis(.54f*bend*pitch,right)
                * Quaternion.AngleAxis(.6f*bend*roll,interp.forward)*kSpine3.rotation;
            if (!neck) return;
            // The skull lags behind the shoulders for a few frames, then overshoots them.
            float late = Mathf.Max(0,contactAge-.043f);
            float whip = (1-Mathf.Exp(-late*31f))*Mathf.Exp(-late*7.3f)*(1-Range(contactAge,.36f,.47f))*strikeForce;
            float lag = reach*Mathf.Exp(-contactAge*19f)*strikeForce;
            neck.rotation = Quaternion.AngleAxis(15f*whip*strikeSide-13f*lag*strikeSide,interp.up)
                * Quaternion.AngleAxis(-(7f+9f*strikeLift)*whip+6f*lag,right)
                * Quaternion.AngleAxis(-8f*whip*strikeSide,interp.forward)*neck.rotation;
        }

        // During hit stop the struck body shivers along the cut and dies away. The feet keep their contacts because
        // the legs are solved after this offset.
        Vector3 Shiver()
        {
            float hold = hitHeavy ? .16f : .12f;
            if (hitPendingBlocked || contactAge >= hold) return Vector3.zero;
            float fade = 1-contactAge/hold;
            float wave = Mathf.Sin(contactAge*2*Mathf.PI*27f)*.0145f*strikeForce*fade;
            return new Vector3(strikeSide,.25f*strikeLift,0)*wave + recoilDir*(.4f*wave);
        }

        static void RestEdge(Transform pivot, Vector3 tip, float floor, float weight)
        {
            Vector3 edge = tip-pivot.position;
            float y = Mathf.Lerp(Mathf.Max(tip.y,floor),floor,weight)-pivot.position.y;
            if (Mathf.Abs(y-edge.y)<.0001f || Mathf.Abs(y)>=edge.magnitude) return;
            var across = new Vector3(edge.x,0,edge.z).normalized;
            if (across == Vector3.zero) return;
            var aim = across*Mathf.Sqrt(edge.sqrMagnitude-y*y)+Vector3.up*y;
            pivot.rotation = Quaternion.FromToRotation(edge,aim)*pivot.rotation;
        }

        // Death was authored without the hip roll or the shoulder plates. Keep
        // the captured knee/ankle trajectory while shifting the spine onto the kit.
        void LandOnKit(float floor)
        {
            float authored = kBodyBone.position.y - floor;
            float prone = Range(deadTime,.86f,1.08f);
            float cushion = Window(deadTime,.845f,.94f,.96f,1.12f);
            // The rolled coat takes the first load before the shoulders settle.
            float roll = Window(deadTime,.43f,.49f,.635f,.745f);
            float lift = Mathf.Max(0, .345f+.009f*roll+.017f*cushion-.02f*prone-authored);
            Vector3 leftGoal = left.Support(kFootL,floor);
            Vector3 rightGoal = right.Support(kFootR,floor);
            kBodyBone.position += Vector3.up*lift;
            // Preserve the skull's settling arc. Let the back arch over the bag.
            if (lift > 0 && kHips && kHead)
            {
                var span = kHead.position-kHips.position;
                float drop = Mathf.Min(lift*.82f,Mathf.Max(0,kHead.position.y-floor-.311f-.012f*roll));
                var aim = span - Vector3.up*drop;
                Quaternion q = Quaternion.FromToRotation(span,aim);
                kHips.rotation = Quaternion.RotateTowards(Quaternion.identity,q,17)*kHips.rotation;
            }
            left.Place(kFootL, leftGoal, interp.forward);
            right.Place(kFootR, rightGoal, interp.forward);
            if (scabbard) RestEdge(scabbard,scabbard.TransformPoint(scabbardEnd),floor+.035f,0);
            if (gripBound && SwordTip && lift > 0)
            {
                // The final pose opens the left hand. Brace the right wrist and
                // keep the edge resting against the floor during the recoil.
                Vector3 hand = gripR.position;
                hand.y = Mathf.Lerp(hand.y,Mathf.Max(floor+.135f,hand.y-lift*.53f),prone);
                BendArm(gripR,Reach(gripR,hand),gripR.rotation);
                RestEdge(gripR,SwordTip.position,floor+.028f,Range(deadTime,1,1.31f));
            }
        }

        float finishAge, resistanceAge=1;
        Vector3 fallOrigin;
        bool turnedAside;
        void OnStrike(Fighter victim, float damage, bool blocked)
        {
            if (!MatchManager.Seeking) { turnedAside = blocked; hadContact = true; resistanceAge=0; }
        }

        void UpdateKnight(CombatState s, float p, float dt, float t, bool won)
        {
            // The match step stops at a KO. Complete only the visible arc and
            // settle back into the two-handed stance on the render clock.
            if ((s!=CombatState.Active && s!=CombatState.Recovery) || MatchManager.Seeking)
            {
                hadContact=false;
                resistanceAge=1;
            }
            else resistanceAge+=dt;
            if (!won && !f.IsDead) p=BladeClock(s,p);
            finishAge = won ? finishAge+dt : 0;
            if (won && s == CombatState.Active)
            {
                if (finishAge < .183f) p = Mathf.InverseLerp(.067f,.183f,finishAge);
                else if (finishAge < .73f) { s = CombatState.Recovery; p = Mathf.InverseLerp(.183f,.73f,finishAge); }
                else s = CombatState.Idle;
            }
            else if (won && s != CombatState.Idle) s = CombatState.Idle;
            if (f.IsDead) s = CombatState.Idle;
            if (s != CombatState.Active && s != CombatState.Recovery || MatchManager.Seeking) turnedAside = false;
            Vector3 lv = won ? Vector3.zero : interp.InverseTransformDirection(f.Velocity); lv.y = 0f;
            float speed = lv.magnitude;
            bool dead = f.IsDead, dodge = s == CombatState.Dodging, attack = s == CombatState.Windup || s == CombatState.Active || s == CombatState.Recovery;
            bool heavy = f.AttackIsHeavy && attack;
            bool stagger = s == CombatState.Staggered && !dead;
            bool stun = s == CombatState.Hitstun && !dead;
            float k = 1f - Mathf.Exp(-14f * dt);

            // ---- locomotion: walk below about 1.6 m/s, run above about 3 m/s (thresholds proposed); playback speed follows
            // the measured stride, and the legs turn toward the direction of travel (backwards = the cycle in reverse) ----
            if (dead && deadTime <= 0 && kBodyBone) fallOrigin = interp.InverseTransformPoint(kBodyBone.position);
            deadTime = dead ? deadTime + dt : 0f;
            stepW = Mathf.MoveTowards(stepW, dodge ? 1f : 0f, dt * (dodge ? 25f : 6f));
            float rollW = stepW;                                        // the quickstep takes the base layer like the old roll did
            float loco = dead || won || dodge ? 0f : Mathf.Clamp01(speed / 0.8f);
            float runMix = Mathf.Clamp01((speed - 1.6f) / 1.4f);
            bool moving = speed > 0.15f && loco > 0f;
            // Retain the last stride through braking, with more compression after a sprint or quickstep.
            evadeStart = !wasDodge && dodge;
            if ((wasDodge && !dodge) || (!moving && travel > .15f && !dodge))
            {
                stopTime = 0f;
                stopPower = wasDodge ? 1f : Mathf.Lerp(.28f, .85f, Mathf.InverseLerp(1.8f, 4f, travel));
                brakeDirection = travelDirection;
            }
            if (moving || dodge) travelDirection = lv.normalized;
            travel = moving ? speed : 0f;
            wasDodge = dodge;
            stopTime += dt;
            float duration = .19f + .27f * stopPower;
            float settle = stopPower * Pulse(stopTime / duration, .29f);
            if (moving || dodge || dead || won || stagger || stun) { settle = 0; stopTime = 1f; }
            strideBlend = Mathf.MoveTowards(strideBlend, loco, dt * (moving ? 12f : 7f));
            sprintBlend = moving && !trackedMotion ? runMix : Mathf.MoveTowards(sprintBlend, moving ? runMix : sprintBlend, dt * 10f);
            runMix = sprintBlend;
            loco = won || dead ? 0f : strideBlend;
            float ang = moving ? Mathf.Atan2(lv.x, lv.z) * Mathf.Rad2Deg : 0f;
            bool backward = moving && Mathf.Abs(ang) > 100f;
            float legTarget = moving ? Mathf.Clamp(backward ? Mathf.DeltaAngle(0f, ang - 180f) : ang, -80f, 80f) * loco : 0f;
            legYaw = Mathf.LerpAngle(legYaw, legTarget, k);
            float cycle = Mathf.Max(0.1f, Mathf.Lerp(walkCycleMeters, runCycleMeters, runMix));
            AdvanceFeet(dt, lv, moving, backward, cycle, dodge, dead);
            float run = loco * runMix * (1f - rollW), walk = loco * (1f - runMix) * (1f - rollW);
            float death = dead ? Range(deadTime,0,.174f) : 0f;
            float idle = Mathf.Max(0f, 1f - run - walk - rollW - death);
            if (dead) { idle = 1f - death; run = walk = 0f; }
            baseMix.SetInputWeight(0, idle); baseMix.SetInputWeight(1, run); baseMix.SetInputWeight(2, dead ? 0f : rollW);
            baseMix.SetInputWeight(3, death); baseMix.SetInputWeight(4, walk);

            pIdle.SetTime(Mathf.Repeat(t, Len(pIdle)));
            pRun.SetTime(gaitPhase * Len(pRun));
            pWalk.SetTime(gaitPhase * Len(pWalk));
            // Quickstep (D-026): the four direction clips are blended by the dash direction in the fighter's own frame
            // (8 directions and everything between). The model keeps facing the opponent; there is no roll.
            evadePhase = dodge ? Mathf.Clamp01(p) : 0f;
            if (dodge && speed > 0.1f) stepDir = new Vector2(lv.x, lv.z) / speed;
            float sum = Mathf.Max(1e-4f, Mathf.Abs(stepDir.x) + Mathf.Abs(stepDir.y));
            stepMix.SetInputWeight(0, Mathf.Max(0f, stepDir.y) / sum);
            stepMix.SetInputWeight(1, Mathf.Max(0f, -stepDir.y) / sum);
            stepMix.SetInputWeight(2, Mathf.Max(0f, -stepDir.x) / sum);
            stepMix.SetInputWeight(3, Mathf.Max(0f, stepDir.x) / sum);
            stepTime = dodge ? Mathf.Lerp(0f, stepDodgeEnd, p) : Mathf.Min(stepTime + dt, stepEnd);
            for (int i = 0; i < 4; i++) pStep[i].SetTime(stepTime);
            // Compress the upright pause before the knees buckle. Keep the
            // authored speed for the rapid descent, landing and rebound.
            float fallTime = deadTime * 1.2f + .41f * Range(deadTime,.05f,.68f);
            pDeath.SetTime(Mathf.Min(fallTime, Len(pDeath)));

            // ---- upper body: two-handed hold under everything except the fall (it stays on in the
            // quickstep, so the sword stays ready); combo, heavy, block and stagger on top. Weights ease in over about
            // 0.06 s instead of popping. ----
            bool block = s == CombatState.Blocking && !dead;
            holdW = Mathf.MoveTowards(holdW, dead ? 0f : 1f, dt * (stun ? 25f : 8f));
            layers.SetInputWeight(1, holdW);
            CarryTime(dt, t, walk, run, rollW, moving, dead || won || stun || stagger);
            // Combo (D-026): the clip of the current step. Each clip starts and ends in the hold pose, so switching steps
            // between attacks does not pop.
            bool light = attack && !f.AttackIsHeavy && !dead;
            if (light) comboShown = Mathf.Clamp(f.ComboStep, 0, 3);
            PlanCut(s,p,heavy,dt);
            float wsum = 0f;
            for (int i = 0; i < 4; i++) { comboW[i] = Mathf.MoveTowards(comboW[i], i == comboShown ? 1f : 0f, dt * 12f); wsum += comboW[i]; }
            for (int i = 0; i < 4; i++) comboMix.SetInputWeight(i, comboW[i] / Mathf.Max(1e-4f, wsum));
            if (light)
            {
                float lift = comboWindEnd[comboShown], sweep = comboActiveEnd[comboShown];
                float sample = AttackTime(s,p,comboShown,lift,sweep,comboEnd[comboShown]);
                if (turnedAside)
                {
                    // Stop on the crossed blades. Rebound a few degrees along the
                    // same arc, then dissolve into guard without cutting through it.
                    float spring = s == CombatState.Active ? .032f*Pulse(p,.21f)-.13f*Range(p,.24f,1)
                        : -.13f-.026f*Pulse(p,.23f);
                    sample = Mathf.Lerp(lift,sweep,crossing[comboShown]+spring);
                }
                pCombo[comboShown].SetTime(sample);
            }
            attackW = Mathf.MoveTowards(attackW, light ? 1f : 0f, dt * (light ? 16f : stun ? 30f : attackFadeOut));
            float release = turnedAside && s == CombatState.Recovery ? 1-Range(p,0,.78f) : 1;
            layers.SetInputWeight(2, attackW*release);
            if (turnedAside && s == CombatState.Recovery) attackW = Mathf.Min(attackW,release);
            // Heavy wind-up: the sword goes up fast and is held there (ease-out), so the long wind-up reads as "charging".
            if (heavy) pHeavy.SetTime(AttackTime(s, p, -1, heavyWindEnd, heavyActiveEnd, heavyEnd));
            heavyW = Mathf.MoveTowards(heavyW, heavy && !dead ? 1f : 0f, dt * (heavy && !dead ? 16f : stun ? 30f : attackFadeOut));
            layers.SetInputWeight(3, heavyW);
            guardTime = block ? guardTime + dt : 0f;
            blockW = Mathf.MoveTowards(blockW, block ? 1f : 0f, dt * (block ? 11f : 7.5f));
            if (block)
            {
                const float entry = 12f / 30f;
                float span = Len(pBlock) - entry;
                pBlock.SetTime(guardTime <= entry || span < .3f ? Mathf.Min(guardTime, Len(pBlock))
                    : entry + Mathf.Repeat(guardTime - entry, span));
            }
            layers.SetInputWeight(4, Mathf.SmoothStep(0, 1, blockW));
            absorbTime += dt;
            float absorb = block ? Pulse(absorbTime / .33f, .22f) : 0f;
            pAbsorb.SetTime(Mathf.Min(absorbTime, Len(pAbsorb)));
            layers.SetInputWeight(6, block ? Mathf.Clamp01((.34f - absorbTime) * 18f) : 0f);
            pFlinch.SetTime(stun ? p * Len(pFlinch) : 0f);
            layers.SetInputWeight(7, stun ? Mathf.Clamp01((1f - p) * 8f) : 0f);
            // Guard broken (D-026): the sword is knocked up and out, then comes back over the stagger time.
            staggerW = Mathf.MoveTowards(staggerW, stagger ? 1f : 0f, dt * (stagger ? 30f : 8f));
            if (stagger) pStagger.SetTime(p * Len(pStagger));
            layers.SetInputWeight(5, staggerW);
            graph.Evaluate(0f);
            if (scabbard) scabbard.localRotation = scabbardRest;

            // ---- samurai: put the upper body back on the idle pelvis it was baked for (only while the hold layer is on) ----
            if (upperFollowsRefPelvis && kBodyBone != null && kHips != null && holdW > 0f)
            {
                Quaternion fix = kModel.rotation * kRefPelvis * Quaternion.Inverse(kBodyBone.rotation);
                kHips.rotation = Quaternion.Slerp(Quaternion.identity, fix, holdW) * kHips.rotation;
            }

            // ---- after the clips: directional legs (turn the pelvis, turn spine_01 back so the upper body faces forward;
            // the feet follow the legs) ----
            if (kBodyBone != null && Mathf.Abs(legYaw) > 0.5f)
            {
                Quaternion q = Quaternion.AngleAxis(legYaw, interp.up);
                kBodyBone.rotation = q * kBodyBone.rotation;
                if (kHips != null) kHips.rotation = Quaternion.Inverse(q) * kHips.rotation;
            }

            // Move the pelvis under the chest, then solve knees to the pre-offset ankle targets.
            // No changes to the Fighter transform or root motion.
            root.localPosition = Vector3.down;
            root.localRotation = Quaternion.identity;
            if (!dead && kBodyBone != null && kFootL != null && kFootR != null)
            {
                Gesture(s, p, heavy, !moving && !dodge && pivotFoot == 0 && stopTime > .26f);
                float impact = stun ? Pulse(p, .19f) : 0f;
                float broken = stagger ? Pulse(p, .21f) : 0f;
                // The hips start the cut. The wrists arrive later and carry through the target.
                float coil = s == CombatState.Windup ? Window(p,0,.42f,.49f,.88f) : 0f;
                float drive = !attack ? 0f : s == CombatState.Windup ? -.51f*coil + .81f*Range(p,.46f,1)
                    : s == CombatState.Active ? .81f+.19f*Range(p,0,.63f) : 1-Range(p,.065f,.91f);
                float push = drive * (heavy ? .257f : comboShown==3 ? .221f : .174f);
                float load = moving ? Window(travelAge,0,.052f,.06f,.19f) : 0;
                float blow = stun ? strikeForce : 1;
                float sink = .029f * load + .033f * blockW + .052f * absorb + .081f * blow * impact + .115f * broken
                    + .091f * settle + Mathf.Abs(push) * .48f + .021f * strideBlend + coil*(heavy ? .055f : .023f);
                var shift = brakeDirection * (.071f * settle) + Vector3.forward * (push - .058f * absorb
                    - .077f * impact - .121f * broken) + recoilDir * (.039f * recoil + .058f * blow * impact) + Shiver();
                shift += WeightShift(t,loco,runMix,rollW,settle,drive,heavy);
                if (attack)
                {
                    var line=Quaternion.AngleAxis(cutBearing,Vector3.up)*Vector3.forward;
                    shift+=(line-Vector3.forward)*push+line*(.85f*reachBias*Mathf.Max(0,drive));
                }
                // The planted shoulder loads along the same line as the grip.
                // A guard pushes the body back.
                float press=Pulse(resistanceAge/(turnedAside ? .13f : heavy ? .21f : .163f),.38f);
                shift+=Quaternion.AngleAxis(cutBearing,Vector3.up)*Vector3.forward
                    *(press*(turnedAside ? -.035f : heavy ? .056f : .034f));
                sink+=press*(heavy ? .036f : .019f);
                float give = Pulse(contactAge/.385f,.27f) * (hitPendingBlocked ? .21f : 1.12f*strikeForce);
                shift.x += .096f*SweepSide+(hitPendingBlocked ? .084f : .108f)*give*strikeSide;
                sink -= .069f*give*strikeLift;
                sink += cutWeight*(strokeIndex==2 ? .073f : heavy ? .046f : .022f);
                shift.x += (firstSupportLeft ? -.034f : .034f) * load + .042f * broken;
                shift.z += -.035f * broken + .022f * strikeFoot.z;
                // A short check step stays upright. After a sprint or dodge, the hips
                // brake before the shoulder line catches up and then rolls back.
                float weight = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.33f,.91f,stopPower));
                float brace = weight * Pulse(stopTime/.53f,.305f);
                // The hips keep braking during a cut, but the torso has already
                // committed to the sword. Do not pitch its first contact into the dirt.
                float torsoBrake = attack ? (s == CombatState.Windup ? 1-.86f*Range(p,.04f,.61f) : .14f) : 1f;
                float returnArc = weight * Pulse((stopTime-.33f)/.285f,.47f);
                float dive = dodge ? Mathf.SmoothStep(0,1,p*2.65f) : 1-Mathf.SmoothStep(0,1,stopTime/.235f);
                dive *= dodge || stopPower>.98f ? 1 : 0;
                var direction = dodge ? travelDirection : brakeDirection;
                shift += direction * (.062f*dive + .066f*brace - .021f*returnArc);
                shift.y += .043f * (dodge ? Mathf.Sin(Mathf.PI*p) : 0) - .022f*brace;
                float floor = interp.position.y - 1f;
                // Use the measured gait period, with short, explicit support and swing arcs.
                var heading = interp.rotation * Quaternion.Euler(0, legYaw, 0);
                float phase = Mathf.Repeat(gaitPhase, .5f);
                float bob = -Mathf.Cos((phase - .196f) * Mathf.PI * 4f);
                float desired = floor + Mathf.Lerp(.876f, .882f, runMix) + bob * Mathf.Lerp(.015f, .028f, runMix);
                float ground = Mathf.Lerp(kBodyBone.position.y, desired, loco * (1 - rollW));
                if (!moving)
                {
                    float low = Mathf.Min(left.Lowest(kFootL), right.Lowest(kFootR)) - floor;
                    float air = dodge ? .007f + .018f * Mathf.Sin(p * Mathf.PI) : .006f;
                    ground -= Mathf.Clamp(low - air, -.038f, .15f);
                }
                // Ground the pelvis independently of the lower-body clip while the boots move between supports.
                // This avoids a one-frame drop when the dodge layer returns to the idle legs.
                if (dodge) ground = floor + .809f + .043f * Mathf.Sin(p * Mathf.PI) - .083f * Range(p,.48f,1);
                else if (stopTime < .22f && stopPower > .98f)
                    ground = Mathf.Lerp(floor + .743f,ground,Range(stopTime,0,.205f));
                kBodyBone.position += Vector3.up * (ground - kBodyBone.position.y);
                left.Target(this, kFootL, floor, moving, dodge, gaitPhase, cycle, heading);
                right.Target(this, kFootR, floor, moving, dodge, Mathf.Repeat(gaitPhase + .5f, 1f), cycle, heading);
                kBodyBone.position += interp.TransformDirection(shift) - Vector3.up * sink;
                TurnPelvis();
                float bodyY = StabilizeHeight(kBodyBone.position.y,floor,moving,dodge);
                kBodyBone.position += Vector3.up * (bodyY - kBodyBone.position.y);
                float drop = Mathf.Max(left.NeedDrop(kFootL), right.NeedDrop(kFootR));
                kBodyBone.position -= Vector3.up * drop;
                // Feed back the solved height. A transient reach limit must not snap back on the next sample.
                hipHeight -= drop;
                if (drop > .001f) hipVelocity = Mathf.Min(0, hipVelocity);
                if (kHips != null)
                {
                    var axis = interp.right * direction.z - interp.forward * direction.x;
                    float bend = (6f * settle + 25f * brace - 3.7f * returnArc)*torsoBrake + 17f*dive;
                    // Rearward evasions use a shorter back arch. Keep the gaze on the arena.
                    if (direction.z < -.1f) bend *= .49f;
                    float side = strikes[strokeIndex].side;
                    float follow = s == CombatState.Recovery ? Pulse(p/.68f,.25f) : 0;
                    float twist = side*((heavy ? 7 : 5)*coil - 4*follow) + give*strikeSide*6;
                    float breath = Mathf.Sin(expressionAge*1.45f-2f)*(1-loco)*(attack || dodge || stun || stagger ? 0 : 1);
                    float strike = s == CombatState.Windup ? Range(p,.46f,.99f)
                        : s == CombatState.Active ? 1-Range(p,.05f,.93f) : 0;
                    float liftCut = heavy ? 2.5f : comboShown==0 ? 7f : comboShown==1 ? 5f : comboShown==2 ? 3f : 2f;
                    kHips.rotation = Quaternion.AngleAxis(twist,interp.up)
                        * Quaternion.AngleAxis(-1.25f*breath - 3.3f*coil + 3*follow - liftCut*strike,interp.right)
                        * Quaternion.AngleAxis(bend, axis)
                        * Quaternion.AngleAxis(19f * push - 4f * broken + 9.5f * runMix * loco, interp.right)
                            * Quaternion.AngleAxis(-5.5f * pivot, interp.up) * kHips.rotation;
                }
                left.Solve(kFootL, interp.forward);
                right.Solve(kFootR, interp.forward);
                CoilTrunk();
                if (neck && !stagger && !stun)
                    neck.rotation = Quaternion.AngleAxis(-10f*dive-14f*brace*torsoBrake-4f*runMix*loco
                        + (attack ? 7f*drive : 0), interp.right) * neck.rotation;
                Gaze(stagger || stun ? 0 : attack ? .34f : dodge ? .72f : .54f, dt);
                FollowImpact();
                GuideKatana();
                SaveWrist();
                Fabric(dt, lv, drive, broken, recoil);
            }
            else
            {
                left.locked = right.locked = false;
                if (dead && kBodyBone)
                {
                    kBodyBone.position = Vector3.Lerp(interp.TransformPoint(fallOrigin),kBodyBone.position,Range(deadTime,0,.26f));
                    float buckle = Window(deadTime,0,.105f,.145f,.42f);
                    kBodyBone.position += interp.TransformDirection(.062f*recoilDir+.031f*Vector3.down)*buckle;
                    FollowImpact();
                    if (kFootL && kFootR && loose != null) LandOnKit(interp.position.y-1);
                }
            }
            Expression(dt, dead, attack || block, stun || stagger, p);
            left.Stamp(kFootL, interp.position.y - 1);
            right.Stamp(kFootR, interp.position.y - 1);
            CastBodyShade(interp.position.y - 1);

            // Colours: armour in team colour; glow builds in wind-up; darker in recovery. In active only the sword and the
            // slash glow, so the attacker keeps its team colour (review item 6).
            // The gi uses giColor (a cloth colour); the effects keep the brighter teamColor.
            Color gi = giColor.a > 0f ? giColor : teamColor;
            Color team = gi, glow = Color.black;
            Color teamLight = Color.Lerp(teamColor, Color.white, 0.4f);
            if (dead) team = Color.Lerp(gi,Color.Lerp(gi,DeadColor,.54f),Range(deadTime,.19f,1.1f));
            else if (s == CombatState.Windup) glow = WindupGlow(teamLight, p);
            else if (s == CombatState.Recovery) team = Color.Lerp(gi * 0.74f, gi, p);
            bool flash = t < flashUntil;
            // Preserve the two pulses during stun. The warm edge now follows the local hit.
            float cue = !stun ? 0f : (p < 0.8f ? 1f : (1f - p) / 0.2f) * (0.75f + 0.25f * Mathf.Cos(p * Mathf.PI * 4f));
            if (kOutlineMat != null && cue > 0f)
            {
                kOutlineMat.SetVector(ContactWS,interp.TransformPoint(localContact));
                kOutlineMat.SetColor(IdOutlineColor, new Color(.69f,.434f,.23f)*cue);
                kOutlineMat.SetFloat(IdOutlineWidth, 1.31f * cue);
                kOutlineMat.SetFloat(IdRimStrength, .47f * cue);
            }
            for (int i = 0; i < kMats.Length; i++)
            {
                bool armor = kIsArmor[i];
                Color c = armor ? team * kArmorShade[i] : kBaseColors[i];
                Color e = armor ? glow : Color.black;
                if (flash && armor)
                {
                    float heat = Range(flashUntil-t,0,.115f);
                    c = Color.Lerp(c, new Color(1,.82f,.56f), .05f*heat);
                    e = new Color(1,.62f,.34f)*(.31f*heat);
                }
                c.a = 1f;
                kMats[i].SetColor(IdBaseColor, c);
                kMats[i].SetColor(IdEmission, e);
            }
            if (kSwordR != null)
            {
                // The blade takes over the shield's signals (D-025): pale blue while blocking, white flash on a blocked hit.
                SwordColours(s, p, out var swordCol, out var swordGlow);
                if (block) { swordCol = BlockShieldColor; swordGlow = BlockShieldColor * 0.6f; }
                if (t < shieldFlashUntil) { swordCol = Color.white; swordGlow = Color.white * 2f; }
                kBladeMat.SetColor(IdBaseColor, swordCol);
                kBladeMat.SetColor(IdEmission, swordGlow);
            }

            if (trail != null) trail.emitting = s == CombatState.Active || (s == CombatState.Windup && p > 0.85f);
            bool visible = !dodgeFlicker || !dodge || Mathf.Repeat(t * 15f, 1f) < 0.6f;
            foreach (var r in all) if (r != slashR && r != wrists) r.enabled = visible;
            if (kOutlineR != null) kOutlineR.enabled = visible && cue > 0f;
            if (slashR != null)
            {
                var cut = strikes[strokeIndex];
                float tilt = cut.side>0 ? cut.slope : 180-cut.slope;
                bool on = !dead && (s == CombatState.Active || (s == CombatState.Recovery && p < 0.5f));
                slashR.enabled = on;
                if (on)
                {
                    slashR.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
                    UpdateSlash(s == CombatState.Active ? Mathf.Clamp01(0.15f + p) : 1f, s == CombatState.Active ? 1f : 1f - p / 0.5f);
                }
            }
            if (smear != null)
            {
                smear.emitting = !dead && (s == CombatState.Active || (s == CombatState.Windup && p > ReleasePoint(heavy ? -1 : comboShown))
                    || (s == CombatState.Recovery && !turnedAside && p < .22f));
                smear.resisted = hadContact && s == CombatState.Active && p <= .001f && contactClock>0;
                bool finisher = !heavy && comboShown==3;
                smear.life = heavy ? .225f : finisher ? .205f : .176f;
                smear.coreLife = heavy ? .124f : finisher ? .112f : .094f;
                smear.bodyColor = heavy ? new Color(1,.73f,.46f) : Color.Lerp(teamColor, Color.white, .72f);
                smear.coreColor = heavy ? new Color(1,.7f,.36f) : new Color(.86f,.94f,1);
            }
            springs?.Step(dt);
            LooseMotion(dt);
            FitSleeves();
        }

        void OnDestroy()
        {
            if (f) f.HitLanded -= OnStrike;
            UnhookOpponent();
            if (contactMesh != null) Destroy(contactMesh);
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
