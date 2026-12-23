using UnityEngine;

namespace ArenaRL
{
    /// Hit sparks, block sparks, impact flash, dodge and knock-out dust, camera shake (D-017) and sound (D-021). It only listens
    /// to the fighters and never changes them. Off in batch mode, so headless runs do no extra work.
    /// Sources and mix recipe are in Art/Audio/Field/SOURCES.txt. Sound and movement use independent variation.
    // Runs its LateUpdate after FighterView's (default order 0), so the sword tip it follows is already in this frame's pose.
    [DefaultExecutionOrder(100)]
    public partial class ArenaEffects : MonoBehaviour
    {
        public MatchManager match;
        public CameraRig rig;
        public Material fxMaterial;          // soft dot, Sprites/Default, tint > 1 for bloom
        [Tooltip("Soft dot with tint 1 (no bloom), so sand dust stays sand-coloured. Empty = a copy of fxMaterial with tint 1.")]
        public Material dustMaterial;

        [Header("Sound (set by the scene builder)")]
        public AudioClip[] hitClips, heavyHitClips, blockClips, swingClips, dodgeClips, stepClips, koClips;
        [Tooltip("Wind-up onset 'tink'. Empty = the block clips at a higher pitch.")]
        public AudioClip[] windupClips;
        [Range(0f, 1f)] public float volume = 0.8f;
        [Tooltip("Metres walked between footstep sounds (proposed).")]
        public float stepDistance = 1.3f;
        [Tooltip("Looping background (D-033: forest wind and birds), played only when the forest scenery is on. Empty = none.")]
        public AudioClip ambientLoop;
        [Range(0f, 1f)] public float ambientVolume = 0.35f;

        [Header("Wind-up onset cue (proposed values; no source for onset timing)")]
        [Tooltip("Glint lifetime in seconds at the sword tip on the first wind-up frame.")]
        public float glintLife = 0.14f;
        [Tooltip("Glint size in metres.")]
        public float glintSize = 0.7f;
        [Range(0f, 1f)] public float windupVolume = 0.35f;
        public float windupPitch = 1.7f;

        [Header("Textured effects (D-032; textures from ArtSource/tools/vfx_textures.py). Empty = the old soft dots.")]
        public Material starMaterial;        // impact star, tint > 1
        public Material sparkMaterial;       // hot dot, drawn stretched along its velocity
        public Material ringMaterial;        // shockwave ring
        public Material puffMaterial;        // Loam for lit dust or the older 2x2 sheet
        public Material shardMaterial;       // guard-break shards
        public Material leafMaterial;        // 2x2 leaves, ambient fall when the forest scenery is on (D-031)
        [Tooltip("4x2 flipbook of an anime impact (fx_hit_sheet, D-034): plays once on clean hits instead of the static star.")]
        public Material hitSheetMaterial;

        ParticleSystem sparks, flash, dust, glintA, glintB, stars, rings, puffs, shards, leaves, loose, hitBursts;
        FighterView viewA, viewB;
        CombatState lastA, lastB;
        bool deadA, deadB;
        AudioSource[] voices;
        int nextVoice;
        float walkA, walkB;
        Vector3 lastPosA, lastPosB;
        bool fieldEffects;

        void Awake()
        {
            if (Application.isBatchMode) { enabled = false; return; }
            if (dustMaterial == null && fxMaterial != null) dustMaterial = new Material(fxMaterial) { name = "FxDust (runtime)", color = Color.white };
            sparks = MakeSystem("Sparks", 0.08f, 0.16f, 0.22f, 0.4f, 3f, 9f, 2.2f, 0.25f, fxMaterial);
            flash = MakeSystem("Flash", 0.9f, 1.3f, 0.08f, 0.12f, 0f, 0f, 0f, 0f, fxMaterial);
            dust = MakeSystem("Dust", 0.35f, 0.7f, 0.5f, 0.9f, 0.6f, 1.8f, -0.1f, 0.6f, dustMaterial);
            glintA = MakeGlint("GlintA");
            glintB = MakeGlint("GlintB");
            fieldEffects = puffMaterial && puffMaterial.shader.name == "ArenaRL/Loam";
            MakeTextured();
            if (fieldEffects) PrepareField();
            voices = new AudioSource[16];
            for (int i = 0; i < voices.Length; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false; src.spatialBlend = 0f;
                voices[i] = src;
            }
        }

        void Start()
        {
            if (!enabled || match == null) return;
            MakeLeaves();
            if (ambientLoop != null && GameObject.Find("ForestArena") != null)
            {
                var amb = ambience = gameObject.AddComponent<AudioSource>();
                amb.clip = ambientLoop; amb.loop = true; amb.spatialBlend = 0f; amb.volume = ambientVolume * volume;
                amb.time = Random.Range(0f, ambientLoop.length * 0.9f);     // not the same bird at every start
                amb.Play();
            }
            viewA = match.fighterA.GetComponent<FighterView>();
            viewB = match.fighterB.GetComponent<FighterView>();
            match.fighterA.HitLanded += StrikeA;
            match.fighterB.HitLanded += StrikeB;
            match.fighterA.GuardBroken += BreakA;
            match.fighterB.GuardBroken += BreakB;
        }

        void OnDestroy()
        {
            if (fieldEffects) ClearField(disposing:true);
            if (!match || !match.fighterA || !match.fighterB) return;
            match.fighterA.HitLanded -= StrikeA;
            match.fighterB.HitLanded -= StrikeB;
            match.fighterA.GuardBroken -= BreakA;
            match.fighterB.GuardBroken -= BreakB;
        }

        void LateUpdate()
        {
            if (match == null || match.fighterA == null) return;
            UpdateField();
            Hush(Time.deltaTime);
            // The glints live in local space and are moved to the sword tips every frame, so a glint stays on the tip while
            // the wind-up pose blends in and the sword rises (QA, v22: a one-off world-space burst stayed ~90 px below it).
            FollowTip(glintA, match.fighterA, viewA);
            FollowTip(glintB, match.fighterB, viewB);
            Watch(match.fighterA, ref lastA, ref deadA, ref walkA, ref lastPosA);
            Watch(match.fighterB, ref lastB, ref deadB, ref walkB, ref lastPosB);
        }

        static void FollowTip(ParticleSystem glint, Fighter f, FighterView view)
        {
            glint.transform.position = view != null && view.SwordTip != null
                ? view.SwordTip.position
                : f.RenderPosition + f.RenderRotation * new Vector3(0f, 0.5f, 1.2f);
        }

        void Watch(Fighter f, ref CombatState last, ref bool wasDead, ref float walked, ref Vector3 lastPos)
        {
            bool isA = f == match.fighterA;
            var view = isA ? viewA : viewB;
            Vector3 feet = f.RenderPosition + Vector3.down * .95f;
            BladeAndLanding(f,view,last,isA ? 0 : 1);
            if (f.State == CombatState.Windup && last != CombatState.Windup) OnWindupStart(f);
            if (f.State == CombatState.Dodging && last != CombatState.Dodging)
            {
                if (fieldEffects) Scuff(feet, -f.Velocity.normalized, 1f);
                else if (puffs != null) Burst(puffs, feet, -f.Velocity.normalized, 5, DustColor);
                else Burst(dust, feet, -f.Velocity.normalized, 10, new Color(0.85f, 0.75f, 0.6f, 0.6f));
                SoundAt(dodgeClips,feet,.47f);
                SoundAt(gravelClips,feet,.54f);
                Gear(f,.44f);
            }
            if (f.IsDead && !wasDead)
            {
                Gear(f,.56f);
                if (rig) rig.AddShake(.24f,Vector3.down);
            }
            // Keep the distance fallback for capsule previews and the plain effects option.
            Vector3 p = f.transform.position; p.y = 0f;
            float moved = Vector3.Distance(p, lastPos); lastPos = p;
            if (moved > 1f) moved = 0f;                                       // a respawn teleport, not a step
            if (fieldEffects && view && view.ActorSkin) TrackFeet(f,view,isA ? 0 : 2);
            else if (f.State != CombatState.Dodging && !f.IsDead) walked += moved;
            if (walked >= stepDistance) { walked = 0f; SoundAt(stepClips,feet,.25f); }
            last = f.State; wasDead = f.IsDead;
        }

        /// Wind-up onset cue: a bright glint at the sword tip and a short metallic "tink" on the first rendered wind-up frame.
        /// The body glow ramps up over the wind-up and starts faint, so this marks the start itself (review item 3).
        /// Yellow for a light attack, orange for a heavy one, matching the sword colours in FighterView. Values are (proposed).
        void OnWindupStart(Fighter f)
        {
            var glint = f == match.fighterA ? glintA : glintB;
            // A narrow reflection on the moving steel. Keep both telegraph
            // colours and the onset frame readable without covering the blade.
            var colour = f.AttackIsHeavy ? new Color(1f, .56f, .19f, 1f) : new Color(1f, .93f, .57f, 1f);
            float size = glintSize * (f.AttackIsHeavy ? .82f : .6f);
            var ray = new ParticleSystem.EmitParams {
                startSize3D = new Vector3(size*1.36f,size*.13f,size*.13f),
                startColor = colour, rotation = f.AttackIsHeavy ? 74 : 23
            };
            glint.Emit(ray,1);
            ray.startSize3D = new Vector3(size*.13f,size*.83f,size*.13f);
            glint.Emit(ray,1);
            ray.startSize = size*.4f;
            ray.startColor = Color.Lerp(colour,Color.white,.61f);
            glint.Emit(ray,1);
            var clips = windupClips != null && windupClips.Length > 0 ? windupClips : blockClips;
            SoundAt(clips,f.RenderPosition,windupVolume,f.AttackIsHeavy ? windupPitch*.8f : windupPitch);
        }

        static readonly Color DustColor = new Color(0.72f, 0.62f, 0.5f, 0.85f);

        /// One camera-facing sprite (star or ring) of the given size (m), random roll, popped at pos.
        static void Pop(ParticleSystem ps, Vector3 pos, float size, Color color)
        {
            if (ps == null) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = pos, applyShapeToPosition = false, velocity = Vector3.zero,
                startSize = size * Random.Range(0.9f, 1.1f), startColor = color, rotation = Random.Range(0f, 360f)
            };
            ps.Emit(ep, 1);
        }

        /// Textured systems (D-032). Sizes, lifetimes and speeds are (proposed), set by eye.
        void MakeTextured()
        {
            if (sparkMaterial != null)
            {
                // Streak sparks: small hot dots stretched along their velocity, faster and with more drag than the old dots.
                var r = sparks.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = sparkMaterial;
                r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.045f; r.lengthScale = 1.2f;
                var m = sparks.main;
                m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.09f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(4f, 11f);
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
                var lv = sparks.limitVelocityOverLifetime; lv.enabled = true; lv.drag = 3f; lv.multiplyDragByParticleSize = false;
            }
            if (!fieldEffects && starMaterial != null)
            {
                stars = MakeSystem("Stars", 1f, 1f, 0.12f, 0.16f, 0f, 0f, 0f, 0f, starMaterial);
                var sol = stars.sizeOverLifetime;          // quick pop: grows to full size, then shrinks
                sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0.15f)));
            }
            if (!fieldEffects && hitSheetMaterial != null)
            {
                // D-034: 8 drawn frames played once over the particle life (Guilty Gear Xrd: hit effects are 2D pictures switching
                // every frame). Life (proposed): 0.15 s, so each frame shows for about one 60 fps frame.
                hitBursts = MakeSystem("HitBursts", 1f, 1f, 0.15f, 0.15f, 0f, 0f, 0f, 0f, hitSheetMaterial);
                var tsa = hitBursts.textureSheetAnimation; tsa.enabled = true;
                tsa.numTilesX = 4; tsa.numTilesY = 2; tsa.animation = ParticleSystemAnimationType.WholeSheet;
                tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f)); tsa.cycleCount = 1;
                var sol = hitBursts.sizeOverLifetime; sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 1f));   // the frames grow by themselves
                var col = hitBursts.colorOverLifetime; var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 1f) });
                col.color = g;
            }
            if (!fieldEffects && ringMaterial != null)
            {
                rings = MakeSystem("Rings", 1f, 1f, 0.24f, 0.28f, 0f, 0f, 0f, 0f, ringMaterial);
                var sol = rings.sizeOverLifetime;          // expands fast, then slows (ease out)
                sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.15f, 3f, 3f), new Keyframe(1f, 1f, 0f, 0f)));
            }
            if (shardMaterial != null)
            {
                shards = MakeSystem("Shards", 0.14f, 0.26f, 0.4f, 0.6f, 3.5f, 7.5f, 2.5f, 0.5f, shardMaterial);
                var m = shards.main; m.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
                var rot = shards.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-12f, 12f);
                var sol = shards.sizeOverLifetime; sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.6f));
            }
            if (puffMaterial != null)
            {
                puffs = MakeSystem("Puffs", 0.45f, 0.75f, 0.55f, 0.9f, 0.5f, 1.6f, -0.05f, 0.7f, puffMaterial);
                var m = puffs.main; m.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
                var sol = puffs.sizeOverLifetime;          // puffs swell as they fade
                sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.5f)));
                if (!fieldEffects) SheetRandomTile(puffs);
                var lv = puffs.limitVelocityOverLifetime; lv.enabled = true; lv.drag = 2.5f; lv.multiplyDragByParticleSize = false;
            }
        }

        /// A 2x2 sheet: each particle keeps one random tile for its whole life.
        static void SheetRandomTile(ParticleSystem ps)
        {
            var tsa = ps.textureSheetAnimation; tsa.enabled = true;
            tsa.numTilesX = 2; tsa.numTilesY = 2; tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f); tsa.cycleCount = 1;
        }

        /// Leaves drifting down over the clearing, only when the forest scenery is on (D-031). Values (proposed).
        void MakeLeaves()
        {
            if (leafMaterial == null || GameObject.Find("ForestArena") == null) return;
            leaves = MakeSystem("Leaves", 0.12f, 0.2f, 11f, 13f, 0f, 0.2f, 0f, 0f, leafMaterial);
            leaves.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            leaves.transform.position = new Vector3(0f, 9f, 0f);
            var m = leaves.main; m.maxParticles = 150; m.prewarm = true;
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(0.45f, 0.6f, 0.25f), 0f), new GradientColorKey(new Color(0.75f, 0.62f, 0.3f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            m.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
            var em = leaves.emission; em.enabled = true; em.rateOverTime = 5f;
            var sh = leaves.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(30f, 0.1f, 30f);
            var vel = leaves.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.15f, 0.35f); vel.y = new ParticleSystem.MinMaxCurve(-0.85f, -0.65f); vel.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            var noise = leaves.noise; noise.enabled = true; noise.strength = 0.5f; noise.frequency = 0.35f; noise.scrollSpeed = 0.2f;
            var rot = leaves.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);
            var sol = leaves.sizeOverLifetime; sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 1f));
            var col = leaves.colorOverLifetime;           // fade in and out so none pop
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
            col.color = fade;
            if (leafMaterial.shader.name == "ArenaRL/LeafFall")
            {
                // The shader draws a whole leaf on each quad. Let it tumble in the air instead of facing the lens.
                m.startSize = new ParticleSystem.MinMaxCurve(.075f, .135f);
                m.startRotation3D = true;
                var any = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
                m.startRotationX = any; m.startRotationY = any; m.startRotationZ = any;
                rot.separateAxes = true;
                rot.x = new ParticleSystem.MinMaxCurve(-2.1f, 2.1f);
                rot.y = new ParticleSystem.MinMaxCurve(-1.3f, 1.3f);
                rot.z = new ParticleSystem.MinMaxCurve(-1.1f, 1.1f);
                leaves.GetComponent<ParticleSystemRenderer>().alignment = ParticleSystemRenderSpace.World;
                if (fieldEffects) MakeLoose(any, fade);
            }
            else SheetRandomTile(leaves);
            leaves.Play();
        }

        /// Dry leaves lying on the ground, thrown up by feet, falls and heavy cuts (Kick). Drag and a small share of
        /// gravity give a sinking speed of about 0.7 m/s. Values (proposed).
        void MakeLoose(ParticleSystem.MinMaxCurve any, Gradient fade)
        {
            loose = MakeSystem("Loose leaves", .08f, .15f, 1.4f, 2.6f, 0f, 0f, .16f, 0f, leafMaterial);
            var m = loose.main; m.maxParticles = 90;
            m.startRotation3D = true; m.startRotationX = any; m.startRotationY = any; m.startRotationZ = any;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(.96f, .41f, .2f), 0f), new GradientColorKey(new Color(1f, .79f, .44f), .5f),
                              new GradientColorKey(new Color(.84f, .61f, .39f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            m.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
            var rot = loose.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-8f, 8f); rot.y = new ParticleSystem.MinMaxCurve(-5f, 5f); rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
            var air = loose.limitVelocityOverLifetime; air.enabled = true; air.limit = 12f; air.dampen = 0f; air.drag = 2.2f; air.multiplyDragByParticleSize = false;
            var noise = loose.noise; noise.enabled = true; noise.strength = .55f; noise.frequency = .8f; noise.scrollSpeed = .3f;
            var sol = loose.sizeOverLifetime; sol.enabled = false;
            var col = loose.colorOverLifetime; col.color = fade;
            loose.GetComponent<ParticleSystemRenderer>().alignment = ParticleSystemRenderSpace.World;
            var floor = transform.Find("Spark floor");
            if (floor) Rebound(loose, floor, .05f);
        }

        static void Burst(ParticleSystem ps, Vector3 pos, Vector3 dir, int count, Color color)
        {
            if (ps == null) return;
            ps.transform.position = pos;
            ps.transform.rotation = dir.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(dir) : Quaternion.identity;
            var main = ps.main; main.startColor = color;
            ps.Emit(count);
        }

        /// One glint system per fighter, simulated in local space so its particle moves with the system (moved to the tip).
        ParticleSystem MakeGlint(string name)
        {
            var ps = MakeSystem(name, glintSize * 0.85f, glintSize, glintLife * 0.9f, glintLife, 0f, 0f, 0f, 0f, fxMaterial);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.maxParticles = 6;
            main.startSize3D = true;
            ps.Play();
            return ps;
        }

        ParticleSystem MakeSystem(string name, float size0, float size1, float life0, float life1, float speed0, float speed1, float gravity, float cone, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.maxParticles = 300;   // keeps simulating; particles only come from Emit()
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSize = new ParticleSystem.MinMaxCurve(size0, size1);
            main.startLifetime = new ParticleSystem.MinMaxCurve(life0, life1);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed0, speed1);
            main.gravityModifier = gravity;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = cone > 0f;
            shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = cone * 90f; shape.radius = 0.05f;
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }
    }
}
