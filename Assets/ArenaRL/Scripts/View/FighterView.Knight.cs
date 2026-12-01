using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ArenaRL
{
    /// Knight skin (D-019): the CC0 Quaternius knight, animated from the Fighter's state with a PlayableGraph whose clip
    /// times are set by code every frame. So the animation always matches the game timings exactly; it never drives the game.
    public partial class FighterView
    {
        [Header("Knight skin (optional; empty = primitive character)")]
        public GameObject knightModel;
        public GameObject swordModel;
        public GameObject helmetModel;
        public AnimationClip[] knightClips;          // set by the scene builder, so the clips are included in player builds
        [Tooltip("Knight height in metres (the collision capsule is 2 m).")]
        public float knightHeight = 1.95f;
        [Tooltip("Sword length in metres. The hit rule (2 m range, 90° cone) decides hits, not the sword.")]
        public float swordLength = 1.15f;
        public Vector3 swordGripEuler = Vector3.zero;

        // Phases of the Run_swordAttack clip, measured from the sword hand's speed (Editor/KnightImport report, 2026-11-30):
        // the hand rises until 0.24 s, swings fastest 0.24-0.354 s (peak 0.31 s), and is back at rest at 0.833 s.
        const float AtkWindEnd = 0.24f, AtkActiveEnd = 0.354f, AtkEnd = 0.833f;
        // Heavy attack (D-020) uses swordAttackJump, measured the same way: the sword is raised overhead until 0.408 s,
        // slams down fastest 0.408-0.583 s, and recovers until 1.167 s. It plays on the whole body (crouch and hop).
        const float HvWindEnd = 0.408f, HvActiveEnd = 0.583f, HvEnd = 1.167f;
        AnimationClipPlayable pHeavy;
        float heavyW;

        bool knight;
        Transform kModel, kUpperArmL, kLowerArmL, kPalmL, kShield;
        SkinnedMeshRenderer kBody;
        Renderer kSwordR;
        Material[] kMats;
        Color[] kBaseColors;
        PlayableGraph graph;
        AnimationMixerPlayable baseMix;
        AnimationLayerMixerPlayable layers;
        AnimationClipPlayable pIdle, pRun, pRoll, pDeath, pJump, pAttack;
        float runTime, deadTime, attackW, rollW, blockW;
        Quaternion kYaw = Quaternion.identity;

        void BuildKnight()
        {
            knight = true;
            int hide = firstPersonHideLayer >= 0 ? firstPersonHideLayer : gameObject.layer;
            int show = gameObject.layer;
            root = Node("View", transform, new Vector3(0f, -1f, 0f));   // feet

            var go = Instantiate(knightModel, root, false);
            go.name = "Knight";
            kModel = go.transform;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            kBody = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
            kBody.updateWhenOffscreen = true;
            kBody.gameObject.layer = hide;
            float h = Mathf.Max(0.01f, kBody.bounds.size.y);           // bind pose height
            kModel.localScale = Vector3.one * (knightHeight / h);

            kMats = kBody.materials;                                    // per-fighter copies, so team colours can differ
            kBaseColors = new Color[kMats.Length];
            for (int i = 0; i < kMats.Length; i++)
            {
                kMats[i].EnableKeyword("_EMISSION");
                kBaseColors[i] = kMats[i].HasProperty("_BaseColor") ? kMats[i].GetColor("_BaseColor") : Color.white;
            }

            Transform Bone(string n) { foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t; return null; }
            var palmR = Bone("Palm.R");
            kPalmL = Bone("Palm.L"); kUpperArmL = Bone("UpperArm.L"); kLowerArmL = Bone("LowerArm.L");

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

            // ---- animation graph: base layer (idle / run / roll / death / victory jump) + upper-body attack layer ----
            var anim = go.GetComponent<Animator>(); if (anim == null) anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = null;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create(name + "_Knight");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var clips = KnightClips();
            baseMix = AnimationMixerPlayable.Create(graph, 5);
            pIdle = Clip(clips, "Idle_swordRight", baseMix, 0);
            pRun = Clip(clips, "Run_swordRight", baseMix, 1);
            pRoll = Clip(clips, "Roll_sword", baseMix, 2);
            pDeath = Clip(clips, "Death", baseMix, 3);
            pJump = Clip(clips, "Jump", baseMix, 4);
            layers = AnimationLayerMixerPlayable.Create(graph, 3);
            graph.Connect(baseMix, 0, layers, 0);
            pAttack = AnimationClipPlayable.Create(graph, Find(clips, "Run_swordAttack"));
            pAttack.SetSpeed(0);
            graph.Connect(pAttack, 0, layers, 1);
            pHeavy = AnimationClipPlayable.Create(graph, Find(clips, "swordAttackJump"));
            pHeavy.SetSpeed(0);
            graph.Connect(pHeavy, 0, layers, 2);                         // layer 2 has no mask: whole body
            layers.SetInputWeight(0, 1f);
            layers.SetLayerMaskFromAvatarMask(1, UpperBodyMask(go.transform));
            var output = AnimationPlayableOutput.Create(graph, "Out", anim);
            output.SetSourcePlayable(layers);

            // ---- sword in the right hand ----
            if (swordModel != null && palmR != null)
            {
                var grip = Node("Grip", palmR, Vector3.zero);
                var sw = Instantiate(swordModel, grip, false);
                foreach (var c in sw.GetComponentsInChildren<Collider>(true)) Destroy(c);
                kSwordR = sw.GetComponentInChildren<Renderer>(true);
                kSwordR.gameObject.layer = show;
                kSwordR.material.EnableKeyword("_EMISSION");
                PlaceSword(sw.transform, palmR);
            }

            // ---- shield on the left forearm (primitive, team-coloured) ----
            kShield = Node("Shield", root, Vector3.zero);
            shield = kShield;
            shieldR = Part("ShieldPlate", PrimitiveType.Cube, kShield, Vector3.zero, new Vector3(0.6f, 0.75f, 0.07f), show);
            var boss = Part("ShieldBoss", PrimitiveType.Sphere, kShield, new Vector3(0f, 0f, 0.05f), new Vector3(0.18f, 0.18f, 0.09f), show);
            trimR = new[] { boss };
            bodyR = new Renderer[0];

            if (showSlash && telegraphMaterial != null)
            {
                BuildSlash();
                // The knight's clip swings from upper left to lower right, so the streak is mirrored to match it.
                slashR.transform.localScale = new Vector3(-1f, 1f, 1f);
                slashR.transform.localRotation = Quaternion.Euler(0f, 0f, 18f);
            }
            all = root.GetComponentsInChildren<Renderer>(true);
            graph.Evaluate(0f);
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
            tipN.localPosition = Vector3.Scale(axis, b.max[ax] * axis[ax] >= 0 ? b.max : b.min);
            if (fxMaterial != null) trail = MakeTrail(tipN.gameObject);
        }

        AnimationClip[] KnightClips() => knightClips ?? new AnimationClip[0];

        AnimationClipPlayable Clip(AnimationClip[] clips, string n, AnimationMixerPlayable mix, int port)
        {
            var p = AnimationClipPlayable.Create(graph, Find(clips, n));
            p.SetSpeed(0);
            p.SetApplyFootIK(false);
            graph.Connect(p, 0, mix, port);
            return p;
        }

        AnimationClip Find(AnimationClip[] clips, string n)
        {
            foreach (var c in clips) if (c != null && c.name == n) return c;
            Debug.LogWarning("[ArenaRL] knight clip missing: " + n);
            return new AnimationClip();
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

        void UpdateKnight(CombatState s, float p, float dt, float t, bool won)
        {
            Vector3 lv = transform.InverseTransformDirection(f.Velocity); lv.y = 0f;
            float speed = lv.magnitude;
            bool dead = f.IsDead, dodge = s == CombatState.Dodging, attack = s == CombatState.Windup || s == CombatState.Active || s == CombatState.Recovery;
            float k = 1f - Mathf.Exp(-14f * dt);

            // Base layer weights.
            deadTime = dead ? deadTime + dt : 0f;
            rollW = Mathf.MoveTowards(rollW, dodge ? 1f : 0f, dt * 12f);
            float run = dead || won ? 0f : Mathf.Clamp01(speed / 3f) * (1f - rollW);
            float jump = won ? 1f : 0f, death = dead ? 1f : 0f;
            float idle = Mathf.Max(0f, 1f - run - rollW - jump - death);
            if (dead) { idle = 0f; run = 0f; }
            baseMix.SetInputWeight(0, idle); baseMix.SetInputWeight(1, run); baseMix.SetInputWeight(2, dead ? 0f : rollW);
            baseMix.SetInputWeight(3, death); baseMix.SetInputWeight(4, dead ? 0f : jump);

            runTime += dt * Mathf.Max(speed, 0.5f) / 4f;
            pIdle.SetTime(Mathf.Repeat(t, pIdle.GetAnimationClip().length));
            pRun.SetTime(Mathf.Repeat(runTime * pRun.GetAnimationClip().length * 1.6f, pRun.GetAnimationClip().length));
            pRoll.SetTime(dodge ? p * pRoll.GetAnimationClip().length : 0f);       // the whole roll fits the 0.25 s dodge
            pDeath.SetTime(Mathf.Min(deadTime * 1.2f, pDeath.GetAnimationClip().length));
            pJump.SetTime(Mathf.Repeat(t, pJump.GetAnimationClip().length));

            // Attack layer: clip phases mapped onto wind-up / active / recovery.
            float ct = s == CombatState.Windup ? Mathf.Lerp(0f, AtkWindEnd, p)
                     : s == CombatState.Active ? Mathf.Lerp(AtkWindEnd, AtkActiveEnd, p)
                     : s == CombatState.Recovery ? Mathf.Lerp(AtkActiveEnd, AtkEnd, p) : AtkEnd;
            pAttack.SetTime(ct);
            bool heavy = f.AttackIsHeavy;
            attackW = attack && !heavy && !dead ? 1f : Mathf.MoveTowards(attackW, 0f, dt * 8f);
            layers.SetInputWeight(1, attackW);
            float ht = s == CombatState.Windup ? Mathf.Lerp(0f, HvWindEnd, p)
                     : s == CombatState.Active ? Mathf.Lerp(HvWindEnd, HvActiveEnd, p)
                     : s == CombatState.Recovery ? Mathf.Lerp(HvActiveEnd, HvEnd, p) : HvEnd;
            if (heavy) pHeavy.SetTime(ht);
            heavyW = attack && heavy && !dead ? 1f : Mathf.MoveTowards(heavyW, 0f, dt * 8f);
            layers.SetInputWeight(2, heavyW);
            graph.Evaluate(0f);

            // Dodge: the model faces the dash direction while rolling (visual only; the fighter keeps its facing).
            Quaternion yawTarget = dodge && speed > 0.1f ? Quaternion.LookRotation(lv / speed) : Quaternion.identity;
            kYaw = Quaternion.Slerp(kYaw, yawTarget, dodge ? 1f - Mathf.Exp(-40f * dt) : k);
            kModel.localRotation = kYaw;

            // Block: aim the left arm at a guard point in front of the chest; shield follows the left hand.
            bool block = s == CombatState.Blocking && !dead;
            blockW = Mathf.MoveTowards(blockW, block ? 1f : 0f, dt * 14f);
            if (blockW > 0f && kUpperArmL != null && kLowerArmL != null && kPalmL != null)
            {
                Vector3 guard = transform.TransformPoint(new Vector3(-0.05f, 0.35f, 0.55f));
                Aim(kUpperArmL, kLowerArmL, guard, blockW);
                Aim(kLowerArmL, kPalmL, guard, blockW);
            }
            if (kPalmL != null)
            {
                Quaternion side = transform.rotation * Quaternion.Euler(0f, -80f, 0f), front = transform.rotation;
                kShield.position = kPalmL.position + transform.rotation * Vector3.Lerp(new Vector3(-0.08f, 0f, 0f), new Vector3(0f, 0f, 0.12f), blockW);
                kShield.rotation = Quaternion.Slerp(side, front, blockW);
            }

            // Hit recoil: lean the whole model away from the attacker.
            Quaternion lean = Quaternion.identity;
            if (recoil > 0f && !dead) lean = Quaternion.FromToRotation(Vector3.up, (Vector3.up + recoilDir * 0.35f * recoil).normalized);
            root.localRotation = Quaternion.Slerp(root.localRotation, lean, k);
            root.localPosition = new Vector3(0f, -1f, 0f) + recoilDir * 0.12f * recoil;

            // Colours: armour in team colour; glow builds in wind-up and peaks in active; darker in recovery; white flash on hit.
            Color team = teamColor, glow = Color.black;
            Color teamLight = Color.Lerp(teamColor, Color.white, 0.4f);
            if (dead) team = DeadColor;
            else if (s == CombatState.Windup) glow = WindupGlow(teamLight, p);
            else if (s == CombatState.Active) glow = teamLight * 0.8f;
            else if (s == CombatState.Recovery) team = Color.Lerp(teamColor * 0.45f, teamColor, p);
            bool flash = t < flashUntil;
            for (int i = 0; i < kMats.Length; i++)
            {
                bool armor = kMats[i].name.StartsWith("Armor");
                Color c = armor ? team : kBaseColors[i];
                Color e = armor ? glow : Color.black;
                if (flash) { c = Color.Lerp(c, Color.white, 0.6f); e = Color.white * 0.35f; }
                c.a = 1f;
                kMats[i].SetColor("_BaseColor", c);
                kMats[i].SetColor("_EmissionColor", e);
            }
            if (kSwordR != null)
            {
                SwordColours(s, p, out var swordCol, out var swordGlow);
                kSwordR.material.SetColor("_BaseColor", swordCol);
                kSwordR.material.SetColor("_EmissionColor", swordGlow);
            }
            bool shFlash = t < shieldFlashUntil;
            Color dark = teamColor * 0.55f; dark.a = 1f;
            Tint(shieldR, shFlash ? Color.white : block ? BlockShieldColor : dark, shFlash ? Color.white * 2f : block ? BlockShieldColor * 0.6f : Color.black);
            foreach (var r in trimR) Tint(r, dead ? DeadColor : GoldTrim, Color.black);

            if (trail != null) trail.emitting = s == CombatState.Active || (s == CombatState.Windup && p > 0.85f);
            bool visible = !dodge || Mathf.Repeat(t * 15f, 1f) < 0.6f;
            foreach (var r in all) if (r != slashR) r.enabled = visible;
            if (slashR != null)
            {
                bool on = !dead && (s == CombatState.Active || (s == CombatState.Recovery && p < 0.5f));
                slashR.enabled = on;
                if (on) UpdateSlash(s == CombatState.Active ? Mathf.Clamp01(0.15f + p) : 1f, s == CombatState.Active ? 1f : 1f - p / 0.5f);
            }
        }

        static void Aim(Transform bone, Transform child, Vector3 target, float w)
        {
            Vector3 cur = child.position - bone.position, want = target - bone.position;
            if (cur.sqrMagnitude < 1e-8f || want.sqrMagnitude < 1e-8f) return;
            Quaternion full = Quaternion.FromToRotation(cur, want) * bone.rotation;
            bone.rotation = Quaternion.Slerp(bone.rotation, full, w);
        }

        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }
    }
}
