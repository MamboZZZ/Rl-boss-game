using UnityEngine;

namespace ArenaRL
{
    /// The visible character (docs/game-plan.md §4, D-017): built from primitives at start-up and animated by code from
    /// the Fighter's state, velocity and HP. It only reads the Fighter, has no colliders and never changes the game.
    /// Off in batch mode. Hits are decided by the game rule (range, cone), not by this sword.
    [RequireComponent(typeof(Fighter))]
    public partial class FighterView : MonoBehaviour
    {
        public Color teamColor = Color.blue;
        public Material partMaterial;        // opaque URP Lit with emission on; colours set per part with property blocks
        public Material telegraphMaterial;   // transparent, vertex colours (Sprites/Default); used for the slash streak
        public Material fxMaterial;          // soft dot for the sword trail
        [Tooltip("Textured sword arc (fx_slash, D-032). Empty = the plain vertex-colour streak on telegraphMaterial.")]
        public Material slashMaterial;
        public bool showSlash = true;
        [Tooltip("Layer for head and body, hidden from this fighter's own first-person camera. -1 = Default.")]
        public int firstPersonHideLayer = -1;
        [Tooltip("Flicker while dodging (invulnerable). AutoShot turns it off so the roll pose can be checked.")]
        public bool dodgeFlicker = true;

        /// Tip of the drawn sword (for the wind-up glint in ArenaEffects). Null in batch mode.
        public Transform SwordTip { get; private set; }

        static readonly Color WindupColor = new Color(1f, 0.85f, 0.1f);
        static readonly Color ActiveColor = new Color(1f, 0.15f, 0.1f);
        static readonly Color SteelColor = new Color(0.8f, 0.82f, 0.86f);
        static readonly Color BlockShieldColor = new Color(0.6f, 0.85f, 1f);
        static readonly Color DeadColor = new Color(0.25f, 0.25f, 0.27f);
        static readonly Color Leather = new Color(0.25f, 0.18f, 0.12f);
        static readonly Color GoldTrim = new Color(0.85f, 0.68f, 0.25f);

        Fighter f;
        Transform interp, root, upper, armR, armL, shield, legL, legR;
        Renderer[] bodyR, trimR;
        Renderer swordR, shieldR, visorR, crestR, beltR;
        Renderer[] all;
        TrailRenderer trail;
        MeshRenderer slashR;
        Mesh slashMesh;
        Color[] slashColors;
        Vector2[] slashUV;
        const int SlashSeg = 28;
        MaterialPropertyBlock mpb;
        float flashUntil, shieldFlashUntil, recoil, walkPhase;
        Fighter hookedTo;                    // the opponent whose HitLanded event we listen to
        bool hitPending, hitPendingBlocked;
        Vector3 recoilDir;
        Vector2 swordPose, shieldArmPose;      // (pitch, yaw) of the shoulder pivots
        float twist;
        Vector3 rootOffset;

        void Awake()
        {
            if (Application.isBatchMode) { enabled = false; return; }
            f = GetComponent<Fighter>();
            mpb = new MaterialPropertyBlock();
            var mr = GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = false;                       // the plain capsule is replaced by the parts below
            var nose = transform.Find("Nose");
            if (nose != null) nose.gameObject.SetActive(false);
            // Everything visible hangs under Interp, which is drawn between the last two physics poses (D-021, [121], [122]).
            interp = Node("Interp", transform, Vector3.zero);
            if (knightModel != null) BuildKnight(); else Build();
        }

        void Build()
        {
            int hide = firstPersonHideLayer >= 0 ? firstPersonHideLayer : gameObject.layer;
            int show = gameObject.layer;
            root = Node("View", interp, new Vector3(0f, -1f, 0f));     // at the feet, so a fall pivots on the ground

            // Legs hang from hip pivots, so they can swing when walking.
            legL = Node("HipL", root, new Vector3(-0.17f, 0.84f, 0f));
            legR = Node("HipR", root, new Vector3(0.17f, 0.84f, 0f));
            var legLm = Part("LegL", PrimitiveType.Cylinder, legL, new Vector3(0f, -0.42f, 0f), new Vector3(0.22f, 0.42f, 0.22f), hide);
            var legRm = Part("LegR", PrimitiveType.Cylinder, legR, new Vector3(0f, -0.42f, 0f), new Vector3(0.22f, 0.42f, 0.22f), hide);
            var bootL = Part("BootL", PrimitiveType.Cube, legL, new Vector3(0f, -0.8f, 0.06f), new Vector3(0.24f, 0.1f, 0.34f), hide);
            var bootR = Part("BootR", PrimitiveType.Cube, legR, new Vector3(0f, -0.8f, 0.06f), new Vector3(0.24f, 0.1f, 0.34f), hide);

            upper = Node("Upper", root, new Vector3(0f, 0.85f, 0f));
            var torso = Part("Torso", PrimitiveType.Capsule, upper, new Vector3(0f, 0.38f, 0f), new Vector3(0.62f, 0.42f, 0.42f), hide);
            beltR = Part("Belt", PrimitiveType.Cylinder, upper, new Vector3(0f, 0.08f, 0f), new Vector3(0.6f, 0.05f, 0.44f), hide);
            var head = Part("Head", PrimitiveType.Sphere, upper, new Vector3(0f, 1.0f, 0f), Vector3.one * 0.42f, hide);
            visorR = Part("Visor", PrimitiveType.Cube, upper, new Vector3(0f, 1.02f, 0.17f), new Vector3(0.32f, 0.07f, 0.12f), hide);
            crestR = Part("Crest", PrimitiveType.Cube, upper, new Vector3(0f, 1.24f, -0.02f), new Vector3(0.06f, 0.14f, 0.42f), hide);
            var padL = Part("PadL", PrimitiveType.Sphere, upper, new Vector3(-0.36f, 0.7f, 0f), new Vector3(0.3f, 0.16f, 0.3f), hide);
            var padR = Part("PadR", PrimitiveType.Sphere, upper, new Vector3(0.36f, 0.7f, 0f), new Vector3(0.3f, 0.16f, 0.3f), hide);

            // Right arm + sword: one straight lever from the shoulder (arm 0.6 m, blade 1.1 m), so the tip reaches about
            // 1.7 m in front of the centre when held level, inside the 2 m attack range at which a hit counts.
            armR = Node("ShoulderR", upper, new Vector3(0.4f, 0.68f, 0f));
            var armRm = Part("ArmR", PrimitiveType.Cylinder, armR, new Vector3(0f, -0.3f, 0f), new Vector3(0.13f, 0.3f, 0.13f), show);
            var hilt = Part("Hilt", PrimitiveType.Cube, armR, new Vector3(0f, -0.62f, 0f), new Vector3(0.25f, 0.05f, 0.08f), show);
            swordR = Part("Sword", PrimitiveType.Cube, armR, new Vector3(0f, -1.15f, 0f), new Vector3(0.07f, 1.1f, 0.14f), show);
            var tip = Node("Tip", armR, new Vector3(0f, -1.68f, 0f));
            SwordTip = tip;
            if (fxMaterial != null) trail = MakeTrail(tip.gameObject);

            armL = Node("ShoulderL", upper, new Vector3(-0.4f, 0.68f, 0f));
            var armLm = Part("ArmL", PrimitiveType.Cylinder, armL, new Vector3(0f, -0.3f, 0f), new Vector3(0.13f, 0.3f, 0.13f), show);
            shield = Node("Shield", upper, new Vector3(-0.5f, 0.35f, 0.05f));
            shieldR = Part("ShieldPlate", PrimitiveType.Cube, shield, Vector3.zero, new Vector3(0.7f, 0.85f, 0.08f), show);
            var boss = Part("ShieldBoss", PrimitiveType.Sphere, shield, new Vector3(0f, 0f, 0.05f), new Vector3(0.2f, 0.2f, 0.1f), show);

            bodyR = new[] { legLm, legRm, torso, head, armRm, armLm };
            trimR = new[] { padL, padR, boss, hilt };
            foreach (var r in new[] { bootL, bootR }) Tint(r, Leather, Color.black);
            if (showSlash && telegraphMaterial != null) BuildSlash();
            all = root.GetComponentsInChildren<Renderer>(true);       // parts only, not the hidden plain capsule
            swordPose = new Vector2(-30f, 15f); shieldArmPose = new Vector2(-15f, -10f);
        }

        TrailRenderer MakeTrail(GameObject go)
        {
            var t = go.AddComponent<TrailRenderer>();
            t.sharedMaterial = fxMaterial;
            t.time = 0.14f; t.minVertexDistance = 0.02f; t.emitting = false;
            t.widthCurve = AnimationCurve.EaseInOut(0f, 0.28f, 1f, 0f);
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var g = new Gradient();
            Color light = Color.Lerp(teamColor, Color.white, 0.5f);
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(light, 0.4f), new GradientColorKey(teamColor, 1f) },
                      new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            t.colorGradient = g;
            return t;
        }

        void BuildSlash()
        {
            // A curved streak at chest height that follows the sword's sweep (right to left across the attack cone) and fades
            // out early in recovery. It is only a picture: hits still use the game rule. Inner edge transparent, outer edge bright.
            var go = new GameObject("Slash");
            go.transform.SetParent(interp, false);
            go.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            go.transform.localRotation = Quaternion.Euler(0f, 0f, -10f);     // a slight diagonal cut
            // Wider than the cone on purpose (D-021): the streak exaggerates the swing ([119]); the outer edge marks the 2 m hit range.
            float rIn = 0.45f, rOut = f.config.attackRange + 0.1f, half = f.config.attackConeDegrees * 0.5f + 20f;
            var v = new Vector3[(SlashSeg + 1) * 2]; var tri = new int[SlashSeg * 6];
            for (int i = 0; i <= SlashSeg; i++)
            {
                float a = Mathf.Deg2Rad * Mathf.Lerp(half, -half, i / (float)SlashSeg);   // i = 0 at the start of the swing (right side)
                var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                v[i * 2] = d * rIn; v[i * 2 + 1] = d * rOut;
            }
            for (int i = 0; i < SlashSeg; i++)
            {
                int b = i * 2, o = i * 6;
                tri[o] = b; tri[o + 1] = b + 1; tri[o + 2] = b + 2;
                tri[o + 3] = b + 2; tri[o + 4] = b + 1; tri[o + 5] = b + 3;
            }
            slashMesh = new Mesh { vertices = v, triangles = tri };
            slashColors = new Color[v.Length];
            slashUV = new Vector2[v.Length];
            slashMesh.colors = slashColors;
            slashMesh.uv = slashUV;
            go.AddComponent<MeshFilter>().sharedMesh = slashMesh;
            slashR = go.AddComponent<MeshRenderer>();
            slashR.sharedMaterial = slashMaterial != null ? slashMaterial : telegraphMaterial;
            slashR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            slashR.enabled = false;
        }

        /// sweep: how far the streak has been drawn (0..1); fade: overall alpha.
        void UpdateSlash(float sweep, float fade)
        {
            Color head = Color.Lerp(Color.white, teamColor, 0.25f);
            bool tex = slashMaterial != null;
            for (int i = 0; i <= SlashSeg; i++)
            {
                float u = i / (float)SlashSeg;
                float a = u > sweep ? 0f : Mathf.Clamp01(1f - (sweep - u) * 1.6f) * fade;   // brightest at the leading edge
                // Textured arc: the texture holds the inner-to-outer profile (v) and the streaks, stretched from the tail
                // (u = 0) to the leading edge (u = 1) of the part drawn so far; vertex alpha still fades the tail.
                slashColors[i * 2] = new Color(head.r, head.g, head.b, tex ? 0.9f * a : 0f);
                slashColors[i * 2 + 1] = new Color(head.r, head.g, head.b, (tex ? 0.9f : 0.85f) * a);
                float uu = sweep > 0.01f ? Mathf.Clamp01(u / sweep) : 0f;
                slashUV[i * 2] = new Vector2(uu, 0f); slashUV[i * 2 + 1] = new Vector2(uu, 1f);
            }
            slashMesh.colors = slashColors;
            if (tex) slashMesh.uv = slashUV;
        }

        void LateUpdate()
        {
            if (f == null || f.config == null) return;
            interp.SetPositionAndRotation(f.RenderPosition, f.RenderRotation);
            var s = f.State;
            float p = f.RenderProgress, dt = Time.deltaTime, t = Time.time;
            float k = 1f - Mathf.Exp(-18f * dt);
            bool won = !f.IsDead && f.Opponent != null && f.Opponent.IsDead;

            // Hit feedback from the game's own hit result (HitLanded's "blocked" flag), not from this fighter's state:
            // a heavy that breaks guard, or a hit from outside the block cone, lands on a fighter who is still "Blocking".
            // Blocked: shield flash and a small recoil. Unblocked: body flash and a full recoil away from the attacker.
            HookOpponent();
            if (hitPending)
            {
                hitPending = false;
                if (hitPendingBlocked) { shieldFlashUntil = t + 0.12f; recoil = Mathf.Max(recoil, 0.35f); }
                else { flashUntil = t + 0.12f; recoil = 1f; }
                Vector3 away = f.Opponent != null ? transform.InverseTransformDirection(transform.position - f.Opponent.transform.position) : Vector3.back;
                away.y = 0f; recoilDir = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.back;
            }
            recoil = Mathf.MoveTowards(recoil, 0f, dt * 4f);
            if (knight) { UpdateKnight(s, p, dt, t, won); return; }

            // ---- walking: legs swing with the planar velocity (local frame), body bobs ----
            Vector3 lv = interp.InverseTransformDirection(f.Velocity); lv.y = 0f;
            float speed = lv.magnitude;
            bool canWalk = (s == CombatState.Idle || s == CombatState.Blocking || s == CombatState.Windup || s == CombatState.Recovery) && !f.IsDead;
            float walk = canWalk ? Mathf.Clamp01(speed / 3f) : 0f;
            walkPhase += dt * speed * 2.8f;
            float swing = Mathf.Sin(walkPhase) * 34f * walk;
            Vector3 dir = speed > 0.05f ? lv / speed : Vector3.forward;
            legL.localRotation = Quaternion.Slerp(legL.localRotation, Quaternion.Euler(swing * dir.z, 0f, -swing * dir.x), k);
            legR.localRotation = Quaternion.Slerp(legR.localRotation, Quaternion.Euler(-swing * dir.z, 0f, swing * dir.x), k);

            // ---- arm poses (pitch, yaw of the shoulder pivot; the arm hangs along -Y, pitch -90 = held level forward) ----
            Vector2 sword, shieldArm = new Vector2(-15f + Mathf.Sin(walkPhase) * 14f * walk, -10f);
            float twistTarget = 0f, leanPitch = 0f, crouch = 0f, lunge = 0f;
            bool block = s == CombatState.Blocking;
            bool heavy = f.AttackIsHeavy;
            switch (s)
            {
                case CombatState.Windup when heavy:       // heavy: sword raised overhead, deep crouch
                    float eh = 1f - (1f - p) * (1f - p);
                    sword = Vector2.Lerp(new Vector2(-30f, 15f), new Vector2(-185f, 5f), eh);
                    leanPitch = -12f * eh; crouch = 0.14f * eh; break;
                case CombatState.Active when heavy:       // overhead chop straight down
                    sword = Vector2.Lerp(new Vector2(-185f, 5f), new Vector2(-55f, 0f), p);
                    leanPitch = Mathf.Lerp(-12f, 22f, p); crouch = 0.1f; lunge = 0.25f; break;
                case CombatState.Recovery when heavy:
                    sword = Vector2.Lerp(new Vector2(-55f, 0f), new Vector2(-30f, 15f), p);
                    leanPitch = Mathf.Lerp(22f, 0f, p); crouch = Mathf.Lerp(0.1f, 0f, p); lunge = Mathf.Lerp(0.22f, 0f, p); break;
                case CombatState.Windup:
                    float e = 1f - (1f - p) * (1f - p);
                    sword = Vector2.Lerp(new Vector2(-30f, 15f), new Vector2(-110f, 80f), e);
                    twistTarget = 25f * e; leanPitch = -8f * e; crouch = 0.06f * e; break;
                case CombatState.Active:
                    sword = Vector2.Lerp(new Vector2(-95f, 55f), new Vector2(-95f, -50f), p);   // sweeps across the 90° cone
                    twistTarget = Mathf.Lerp(25f, -25f, p); leanPitch = 12f; crouch = 0.04f; lunge = 0.18f; break;
                case CombatState.Recovery:
                    sword = Vector2.Lerp(new Vector2(-95f, -50f), new Vector2(-30f, 15f), p);
                    twistTarget = Mathf.Lerp(-25f, 0f, p); leanPitch = Mathf.Lerp(10f, 0f, p); lunge = Mathf.Lerp(0.15f, 0f, p); break;
                case CombatState.Blocking:
                    sword = new Vector2(-30f, 25f); shieldArm = new Vector2(-75f, 40f); crouch = 0.09f; leanPitch = 6f; break;
                default:
                    sword = new Vector2(-30f - Mathf.Sin(walkPhase) * 12f * walk, 15f); break;
            }
            if (won) { sword = new Vector2(-170f, 10f); shieldArm = new Vector2(-40f, -20f); }   // victory: sword raised

            bool snap = s == CombatState.Windup || s == CombatState.Active || s == CombatState.Recovery;
            swordPose = snap ? sword : Vector2.Lerp(swordPose, sword, k);
            shieldArmPose = Vector2.Lerp(shieldArmPose, shieldArm, k);
            twist = snap ? twistTarget : Mathf.Lerp(twist, twistTarget, k);
            armR.localRotation = Quaternion.Euler(swordPose.x, swordPose.y, 0f);
            armL.localRotation = Quaternion.Euler(shieldArmPose.x, shieldArmPose.y, 0f);
            float breathe = 0.012f * Mathf.Sin(t * 2.2f);
            upper.localPosition = new Vector3(0f, 0.85f + breathe, 0f);
            upper.localRotation = Quaternion.Euler(leanPitch, twist, 0f);

            shield.localPosition = Vector3.Lerp(shield.localPosition, block ? new Vector3(-0.05f, 0.45f, 0.5f) : new Vector3(-0.5f, 0.35f, 0.05f), k);
            shield.localRotation = Quaternion.Slerp(shield.localRotation, block ? Quaternion.identity : Quaternion.Euler(0f, -75f, 0f), k);

            // ---- whole body: dodge lean, hit recoil, knock-out fall, victory hop ----
            Quaternion lean = Quaternion.identity;
            if (f.IsDead) lean = Quaternion.Euler(-80f, 0f, 0f);
            else if (s == CombatState.Dodging && speed > 0.1f)
                lean = Quaternion.FromToRotation(Vector3.up, (Vector3.up + dir * 0.4f).normalized);
            else if (s == CombatState.Staggered) lean = Quaternion.Euler(-15f * (1f - 0.7f * p), 0f, 0f);   // guard broken (D-026)
            if (recoil > 0f && !f.IsDead)
                lean *= Quaternion.FromToRotation(Vector3.up, (Vector3.up + recoilDir * 0.35f * recoil).normalized);
            root.localRotation = Quaternion.Slerp(root.localRotation, lean, f.IsDead ? 1f - Mathf.Exp(-6f * dt) : k);

            float bob = Mathf.Abs(Mathf.Cos(walkPhase)) * 0.045f * walk;
            float hop = won ? Mathf.Abs(Mathf.Sin(t * 5f)) * 0.14f : 0f;
            Vector3 targetOffset = new Vector3(0f, bob + hop - crouch, lunge) + recoilDir * 0.12f * recoil;
            rootOffset = snap ? targetOffset : Vector3.Lerp(rootOffset, targetOffset, k);
            root.localPosition = new Vector3(0f, -1f, 0f) + rootOffset;

            // ---- colours and glow (emission > 1 feeds the bloom) ----
            // The body keeps its team colour in every state (so blue never looks red); state shows as a glow that builds up
            // in wind-up, a dimmer body in recovery (the punishable window), plus the sword and slash. In active the body does
            // not glow (D-021 review item 6), so the attacker keeps its team colour and only the victim flashes white.
            Color body = teamColor, bodyGlow = Color.black;
            Color teamLight = Color.Lerp(teamColor, Color.white, 0.4f);
            if (f.IsDead) body = DeadColor;
            else if (s == CombatState.Windup) bodyGlow = WindupGlow(teamLight, p);
            else if (s == CombatState.Recovery) body = Color.Lerp(teamColor * 0.45f, teamColor, p);
            body.a = 1f;
            if (t < flashUntil) { body = Color.Lerp(body, Color.white, 0.6f); bodyGlow = Color.white * 0.35f; }
            foreach (var r in bodyR) Tint(r, body, bodyGlow);
            Color dark = teamColor * 0.55f; dark.a = 1f;
            Tint(beltR, Leather, Color.black);
            Tint(crestR, f.IsDead ? DeadColor : dark, Color.black);
            foreach (var r in trimR) Tint(r, f.IsDead ? DeadColor : GoldTrim, Color.black);
            Tint(visorR, f.IsDead ? DeadColor : Color.white, f.IsDead ? Color.black : Color.Lerp(Color.white, teamColor, 0.4f) * 2f);
            SwordColours(s, p, out var swordCol, out var swordGlow);
            Tint(swordR, swordCol, swordGlow);
            bool shFlash = t < shieldFlashUntil;
            Tint(shieldR, shFlash ? Color.white : block ? BlockShieldColor : dark, shFlash ? Color.white * 2f : block ? BlockShieldColor * 0.6f : Color.black);

            if (trail != null) trail.emitting = s == CombatState.Active || (s == CombatState.Windup && p > 0.85f);

            // Dodge = invulnerable: flicker (about 15 Hz).
            bool visible = !dodgeFlicker || s != CombatState.Dodging || Mathf.Repeat(t * 15f, 1f) < 0.6f;
            foreach (var r in all) if (r != slashR) r.enabled = visible;

            if (slashR != null)
            {
                bool on = !f.IsDead && (s == CombatState.Active || (s == CombatState.Recovery && p < 0.5f));
                slashR.enabled = on;
                if (on) UpdateSlash(s == CombatState.Active ? Mathf.Clamp01(0.15f + p) : 1f, s == CombatState.Active ? 1f : 1f - p / 0.5f);
            }
        }

        // Light attack: yellow wind-up, red hit. Heavy attack (D-020): a stronger orange glow, so it reads differently at a glance.
        static readonly Color HeavyColor = new Color(1f, 0.42f, 0.05f);

        Color WindupGlow(Color teamLight, float p) => f.AttackIsHeavy
            ? Color.Lerp(teamLight, HeavyColor, 0.7f) * (0.3f + 1.1f * p)
            : teamLight * (0.15f + 0.45f * p);

        void SwordColours(CombatState s, float p, out Color col, out Color glow)
        {
            Color wind = f.AttackIsHeavy ? HeavyColor : WindupColor;
            col = s == CombatState.Windup ? Color.Lerp(SteelColor, wind, p) : s == CombatState.Active ? ActiveColor : SteelColor;
            glow = s == CombatState.Windup ? wind * (f.AttackIsHeavy ? 0.8f + 3.5f * p : 0.3f + 2.2f * p)
                 : s == CombatState.Active ? ActiveColor * (f.AttackIsHeavy ? 6f : 4f) : Color.black;
        }

        /// Listen to the opponent's HitLanded. Opponent is set by the MatchManager after Awake, so this is done lazily.
        void HookOpponent()
        {
            if (hookedTo == f.Opponent) return;
            if (hookedTo != null) hookedTo.HitLanded -= OnOpponentHit;
            hookedTo = f.Opponent;
            if (hookedTo != null) hookedTo.HitLanded += OnOpponentHit;
        }

        // Runs inside the physics step (Fighter.ResolveHits), so it only sets flags; LateUpdate does the work.
        void OnOpponentHit(Fighter target, float damage, bool blocked)
        {
            if (target != f || MatchManager.Seeking) return;
            hitPending = true;
            hitPendingBlocked = blocked;
        }

        void UnhookOpponent()
        {
            if (hookedTo != null) hookedTo.HitLanded -= OnOpponentHit;
            hookedTo = null;
        }

        void Tint(Renderer r, Color c, Color emission)
        {
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_Color", c);
            mpb.SetColor("_EmissionColor", emission);
            r.SetPropertyBlock(mpb);
        }

        static Transform Node(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        Renderer Part(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, int layer)
        {
            var go = new GameObject(name);           // mesh only: a primitive's collider would get in the CharacterController's way
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = PrimitiveMesh(type);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = partMaterial;
            return r;
        }

        static readonly Mesh[] meshes = new Mesh[6];
        static Mesh PrimitiveMesh(PrimitiveType t)
        {
            int i = (int)t;
            if (meshes[i] != null) return meshes[i];
            var tmp = GameObject.CreatePrimitive(t);
            meshes[i] = tmp.GetComponent<MeshFilter>().sharedMesh;
            DestroyImmediate(tmp);
            return meshes[i];
        }
    }
}
