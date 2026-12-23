using UnityEngine;

namespace ArenaRL
{
    /// The visible character (docs/game-plan.md §4, D-017): the ronin skin (FighterView.Knight.cs), animated by code from
    /// the Fighter's state, velocity and HP. It only reads the Fighter, has no colliders and never changes the game.
    /// Off in batch mode (training and headless runs see only the capsule). Hits are decided by the game rule (range,
    /// cone), not by this sword. With no skin assigned the plain capsule stays visible.
    [RequireComponent(typeof(Fighter))]
    public partial class FighterView : MonoBehaviour
    {
        public Color teamColor = Color.blue;
        public Material telegraphMaterial;   // transparent, vertex colours (Sprites/Default); used for the slash streak
        public Material fxMaterial;          // soft dot for the sword trail
        [Tooltip("Textured sword arc (fx_slash, D-032). Empty = the plain vertex-colour streak on telegraphMaterial.")]
        public Material slashMaterial;
        public bool showSlash = true;
        [Tooltip("Layer for head and body, hidden from this fighter's own first-person camera. -1 = Default.")]
        public int firstPersonHideLayer = -1;
        [Tooltip("Flicker while dodging (invulnerable). AutoShot turns it off so the roll pose can be checked.")]
        public bool dodgeFlicker = false;

        /// Tip of the drawn sword (for the wind-up glint in ArenaEffects). Null in batch mode.
        public Transform SwordTip { get; private set; }

        static readonly Color WindupColor = new Color(1f, 0.85f, 0.1f);
        static readonly Color ActiveColor = new Color(1f, .65f, .29f);
        static readonly Color SteelColor = new Color(0.8f, 0.82f, 0.86f);
        Color bladeRest = SteelColor;        // blade colour at rest: steel, or white if the blade has its own texture (FighterView.Knight)
        static readonly Color BlockShieldColor = new Color(0.6f, 0.85f, 1f);
        static readonly Color DeadColor = new Color(0.25f, 0.25f, 0.27f);

        Fighter f;
        Transform interp, root;
        Renderer[] all;
        TrailRenderer trail;
        MeshRenderer slashR;
        Mesh slashMesh;
        Color[] slashColors;
        Vector2[] slashUV;
        const int SlashSeg = 28;
        float flashUntil, shieldFlashUntil, recoil;
        Fighter hookedTo;                    // the opponent whose HitLanded event we listen to
        bool hitPending, hitPendingBlocked, hitHeavy;
        float strikeSide, strikeLift;
        float strikeForce = 1;               // 1 = an opening cut, more for the last cut of a combo and a heavy (view only, proposed)
        float contactAge = 1;
        Vector3 recoilDir;

        void Awake()
        {
            if (Application.isBatchMode || knightModel == null) { enabled = false; return; }
            f = GetComponent<Fighter>();
            var mr = GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = false;                       // the plain capsule is replaced by the skin
            var nose = transform.Find("Nose");
            if (nose != null) nose.gameObject.SetActive(false);
            // Everything visible hangs under Interp, which is drawn between the last two physics poses (D-021, [121], [122]).
            interp = Node("Interp", transform, Vector3.zero);
            BuildKnight();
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
            bool won = !f.IsDead && f.Opponent != null && f.Opponent.IsDead;

            // Hit feedback from the game's own hit result (HitLanded's "blocked" flag), not from this fighter's state:
            // a heavy that breaks guard, or a hit from outside the block cone, lands on a fighter who is still "Blocking".
            // Blocked: blade flash and a small recoil. Unblocked: body flash and a full recoil away from the attacker.
            HookOpponent();
            contactAge += dt;
            if (MatchManager.Seeking) { contactAge = 1; hitPending = false; recoil = 0; }
            if (hitPending)
            {
                contactAge = .012f;
                hitPending = false;
                if (hitPendingBlocked) { absorbTime = 0f; shieldFlashUntil = t + 0.12f; recoil = Mathf.Max(recoil, 0.35f); }
                else { flashUntil = t + 0.12f; recoil = 1f; }
                Vector3 away = f.Opponent != null ? transform.InverseTransformDirection(transform.position - f.Opponent.transform.position) : Vector3.back;
                away.y = 0f; recoilDir = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.back;
                clothKick = interp.TransformDirection(-recoilDir + .74f*strikeSide*Vector3.right + (.43f+.28f*strikeLift)*Vector3.up)
                    * (hitPendingBlocked ? 6 : 16*strikeForce);
            }
            recoil = Mathf.MoveTowards(recoil, 0f, dt * 4f);
            UpdateKnight(s, p, dt, t, won);
        }

        // Light attack: yellow wind-up, red hit. Heavy attack (D-020): a stronger orange glow, so it reads differently at a glance.
        static readonly Color HeavyColor = new Color(1f, 0.42f, 0.05f);

        Color WindupGlow(Color teamLight, float p) => f.AttackIsHeavy
            ? Color.Lerp(teamLight, HeavyColor, .83f) * (.057f + .38f * p * p)
            : teamLight * (.035f + .20f * p * p);

        void SwordColours(CombatState s, float p, out Color col, out Color glow)
        {
            Color wind = f.AttackIsHeavy ? HeavyColor : WindupColor;
            // The blade stays steel. The cue burns along the edge and at the tip (ArenaRL/FoldedSteel), so it still
            // reads from across the arena without painting the whole sword in one flat colour.
            col = s == CombatState.Windup ? Color.Lerp(bladeRest, wind, p*.19f) : s == CombatState.Active ? Color.Lerp(bladeRest,ActiveColor,.27f) : bladeRest;
            glow = s == CombatState.Windup ? wind * (f.AttackIsHeavy ? 0.8f + 3.5f * p : 0.3f + 2.2f * p)
                 : s == CombatState.Active ? ActiveColor * (f.AttackIsHeavy ? 5f : 3.4f) : Color.black;
        }

        /// Listen to the opponent's HitLanded. Opponent is set by the MatchManager after Awake, so this is done lazily.
        void HookOpponent()
        {
            if (hookedTo == f.Opponent) return;
            if (hookedTo != null) hookedTo.HitLanded -= OnOpponentHit;
            hookedTo = f.Opponent;
            if (hookedTo != null) hookedTo.HitLanded += OnOpponentHit;
        }

        // Runs inside the physics step (Fighter.ApplyHit), so it only sets flags; LateUpdate does the work.
        void OnOpponentHit(Fighter target, float damage, bool blocked)
        {
            if (target != f || MatchManager.Seeking) return;
            hitPending = true;
            hitPendingBlocked = blocked;
            hitHeavy = hookedTo && hookedTo.AttackIsHeavy;
            strikeForce = hitHeavy ? 1.55f : hookedTo && hookedTo.ComboStep==3 ? 1.3f : 1;
            var through = hookedTo ? transform.InverseTransformDirection(CuttingDirection(hookedTo)) : Vector3.right;
            strikeSide = through.x;
            strikeLift = through.y;
        }

        void UnhookOpponent()
        {
            if (hookedTo != null) hookedTo.HitLanded -= OnOpponentHit;
            hookedTo = null;
        }

        static Transform Node(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }
    }
}
