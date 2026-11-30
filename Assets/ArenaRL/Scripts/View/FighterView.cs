using UnityEngine;

namespace ArenaRL
{
    /// The visible character (docs/game-plan.md §4): built from primitives at start-up and posed every frame from the
    /// Fighter's combat state. It only reads the Fighter, has no colliders, and never changes the game, so headless
    /// and training runs can leave it off. Hits are decided by the game rule (range, cone), not by this sword.
    [RequireComponent(typeof(Fighter))]
    public class FighterView : MonoBehaviour
    {
        public Color teamColor = Color.blue;
        public Material partMaterial;        // opaque lit material; colours are set per part with property blocks
        public Material telegraphMaterial;   // transparent material that uses vertex colours (Sprites/Default)
        public bool showTelegraph = true;
        [Tooltip("Layer for head and body, hidden from this fighter's own first-person camera. -1 = Default.")]
        public int firstPersonHideLayer = -1;

        static readonly Color WindupColor = new Color(1f, 0.85f, 0.1f);
        static readonly Color ActiveColor = new Color(1f, 0.15f, 0.1f);
        static readonly Color RecoveryColor = new Color(0.45f, 0.45f, 0.45f);
        static readonly Color SteelColor = new Color(0.8f, 0.82f, 0.86f);
        static readonly Color BlockShieldColor = new Color(0.6f, 0.85f, 1f);
        static readonly Color DeadColor = new Color(0.25f, 0.25f, 0.27f);

        Fighter f;
        Transform root, upper, armR, armL, shield;
        Renderer[] bodyR;
        Renderer swordR, shieldR, visorR;
        Renderer[] all;
        MeshRenderer teleR;
        Mesh teleMesh;
        Color[] teleColors;
        MaterialPropertyBlock mpb;
        float lastHp = -1f, flashUntil, shieldFlashUntil;
        Vector2 swordPose, shieldArmPose;      // (pitch, yaw) of the shoulder pivots
        float twist;

        void Awake()
        {
            f = GetComponent<Fighter>();
            mpb = new MaterialPropertyBlock();
            var mr = GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = false;                       // the plain capsule is replaced by the parts below
            var nose = transform.Find("Nose");
            if (nose != null) nose.gameObject.SetActive(false);
            Build();
        }

        void Build()
        {
            int hide = firstPersonHideLayer >= 0 ? firstPersonHideLayer : gameObject.layer;
            root = Node("View", transform, new Vector3(0f, -1f, 0f));     // at the feet, so a fall pivots on the ground
            var legL = Part("LegL", PrimitiveType.Cylinder, root, new Vector3(-0.17f, 0.42f, 0f), new Vector3(0.22f, 0.42f, 0.22f), hide);
            var legR = Part("LegR", PrimitiveType.Cylinder, root, new Vector3(0.17f, 0.42f, 0f), new Vector3(0.22f, 0.42f, 0.22f), hide);
            upper = Node("Upper", root, new Vector3(0f, 0.85f, 0f));
            var torso = Part("Torso", PrimitiveType.Capsule, upper, new Vector3(0f, 0.38f, 0f), new Vector3(0.62f, 0.42f, 0.42f), hide);
            var head = Part("Head", PrimitiveType.Sphere, upper, new Vector3(0f, 1.0f, 0f), Vector3.one * 0.42f, hide);
            visorR = Part("Visor", PrimitiveType.Cube, upper, new Vector3(0f, 1.02f, 0.17f), new Vector3(0.32f, 0.09f, 0.12f), hide);

            // Right arm + sword: one straight lever from the shoulder (arm 0.6 m, blade 1.1 m), so the tip reaches about
            // 1.7 m in front of the centre when held level, inside the 2 m attack range at which a hit counts.
            armR = Node("ShoulderR", upper, new Vector3(0.4f, 0.68f, 0f));
            var armRmesh = Part("ArmR", PrimitiveType.Cylinder, armR, new Vector3(0f, -0.3f, 0f), new Vector3(0.13f, 0.3f, 0.13f), gameObject.layer);
            Part("Hilt", PrimitiveType.Cube, armR, new Vector3(0f, -0.62f, 0f), new Vector3(0.25f, 0.05f, 0.08f), gameObject.layer);
            swordR = Part("Sword", PrimitiveType.Cube, armR, new Vector3(0f, -1.15f, 0f), new Vector3(0.07f, 1.1f, 0.14f), gameObject.layer);

            armL = Node("ShoulderL", upper, new Vector3(-0.4f, 0.68f, 0f));
            var armLmesh = Part("ArmL", PrimitiveType.Cylinder, armL, new Vector3(0f, -0.3f, 0f), new Vector3(0.13f, 0.3f, 0.13f), gameObject.layer);
            shield = Node("Shield", upper, new Vector3(-0.5f, 0.35f, 0.05f));
            shieldR = Part("ShieldPlate", PrimitiveType.Cube, shield, Vector3.zero, new Vector3(0.7f, 0.85f, 0.08f), gameObject.layer);

            bodyR = new[] { legL, legR, torso, head, armRmesh, armLmesh };
            if (showTelegraph && telegraphMaterial != null) BuildTelegraph();
            all = root.GetComponentsInChildren<Renderer>(true);       // parts only, not the hidden plain capsule
            swordPose = new Vector2(-30f, 15f); shieldArmPose = new Vector2(-15f, -10f);
        }

        void BuildTelegraph()
        {
            // A flat fan on the ground showing exactly the hit area (attack range and cone), drawn during wind-up and active.
            var go = new GameObject("Telegraph");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, -0.98f, 0f);
            const int seg = 24;
            float r = f.config.attackRange, half = f.config.attackConeDegrees * 0.5f;
            var v = new Vector3[seg + 2]; var t = new int[seg * 3];
            v[0] = Vector3.zero;
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.Deg2Rad * Mathf.Lerp(-half, half, i / (float)seg);
                v[i + 1] = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
            }
            for (int i = 0; i < seg; i++) { t[i * 3] = 0; t[i * 3 + 1] = i + 1; t[i * 3 + 2] = i + 2; }
            teleMesh = new Mesh { vertices = v, triangles = t };
            teleColors = new Color[v.Length];
            teleMesh.colors = teleColors;
            go.AddComponent<MeshFilter>().sharedMesh = teleMesh;
            teleR = go.AddComponent<MeshRenderer>();
            teleR.sharedMaterial = telegraphMaterial;
            teleR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            teleR.enabled = false;
        }

        void LateUpdate()
        {
            if (f == null || f.config == null) return;
            var s = f.State;
            float p = f.StateProgress;
            float k = 1f - Mathf.Exp(-18f * Time.deltaTime);

            // Hit feedback: HP went down since last frame.
            if (lastHp >= 0f && f.Hp < lastHp - 1e-3f)
            {
                if (s == CombatState.Blocking) shieldFlashUntil = Time.time + 0.12f;
                else flashUntil = Time.time + 0.12f;
            }
            lastHp = f.Hp;

            // ---- poses (pitch, yaw of the shoulder pivot; the arm hangs along -Y, pitch -90 = held level forward) ----
            Vector2 sword, shieldArm = new Vector2(-15f, -10f);
            float twistTarget = 0f;
            bool block = s == CombatState.Blocking;
            switch (s)
            {
                case CombatState.Windup:
                    float e = 1f - (1f - p) * (1f - p);
                    sword = Vector2.Lerp(new Vector2(-30f, 15f), new Vector2(-110f, 80f), e);
                    twistTarget = 25f * e; break;
                case CombatState.Active:
                    sword = Vector2.Lerp(new Vector2(-95f, 55f), new Vector2(-95f, -50f), p);   // sweeps across the 90° cone
                    twistTarget = Mathf.Lerp(25f, -25f, p); break;
                case CombatState.Recovery:
                    sword = Vector2.Lerp(new Vector2(-95f, -50f), new Vector2(-30f, 15f), p);
                    twistTarget = Mathf.Lerp(-25f, 0f, p); break;
                case CombatState.Blocking:
                    sword = new Vector2(-30f, 25f); shieldArm = new Vector2(-75f, 40f); break;
                default:
                    sword = new Vector2(-30f, 15f); break;
            }
            // Timed states snap (they are short); idle and block ease in.
            bool snap = s == CombatState.Windup || s == CombatState.Active || s == CombatState.Recovery;
            swordPose = snap ? sword : Vector2.Lerp(swordPose, sword, k);
            shieldArmPose = Vector2.Lerp(shieldArmPose, shieldArm, k);
            twist = snap ? twistTarget : Mathf.Lerp(twist, twistTarget, k);
            armR.localRotation = Quaternion.Euler(swordPose.x, swordPose.y, 0f);
            armL.localRotation = Quaternion.Euler(shieldArmPose.x, shieldArmPose.y, 0f);
            upper.localRotation = Quaternion.Euler(0f, twist, 0f);

            shield.localPosition = Vector3.Lerp(shield.localPosition, block ? new Vector3(-0.05f, 0.45f, 0.5f) : new Vector3(-0.5f, 0.35f, 0.05f), k);
            shield.localRotation = Quaternion.Slerp(shield.localRotation, block ? Quaternion.identity : Quaternion.Euler(0f, -75f, 0f), k);

            // Lean into a dodge; fall over when dead.
            Quaternion lean = Quaternion.identity;
            if (f.IsDead) lean = Quaternion.Euler(-80f, 0f, 0f);
            else if (s == CombatState.Dodging)
            {
                Vector3 lv = transform.InverseTransformDirection(f.Velocity); lv.y = 0f;
                if (lv.sqrMagnitude > 0.01f) lean = Quaternion.FromToRotation(Vector3.up, (Vector3.up + lv.normalized * 0.4f).normalized);
            }
            root.localRotation = Quaternion.Slerp(root.localRotation, lean, f.IsDead ? 1f - Mathf.Exp(-6f * Time.deltaTime) : k);

            // ---- colours ----
            Color body = teamColor;
            if (f.IsDead) body = DeadColor;
            else if (s == CombatState.Windup) body = Color.Lerp(teamColor, WindupColor, 0.3f + 0.7f * p);
            else if (s == CombatState.Active) body = ActiveColor;
            else if (s == CombatState.Recovery) body = Color.Lerp(RecoveryColor, teamColor, p);
            if (Time.time < flashUntil) body = Color.white;
            foreach (var r in bodyR) Tint(r, body);
            Tint(visorR, Color.white);
            Tint(swordR, s == CombatState.Windup ? Color.Lerp(SteelColor, WindupColor, p) : s == CombatState.Active ? ActiveColor : SteelColor);
            Color sh = teamColor * 0.6f; sh.a = 1f;
            Tint(shieldR, Time.time < shieldFlashUntil ? Color.white : block ? BlockShieldColor : sh);

            // Dodge = invulnerable: flicker (about 15 Hz).
            bool visible = s != CombatState.Dodging || Mathf.Repeat(Time.time * 15f, 1f) < 0.6f;
            foreach (var r in all) if (r != teleR) r.enabled = visible;

            if (teleR != null)
            {
                bool on = !f.IsDead && (s == CombatState.Windup || s == CombatState.Active);
                teleR.enabled = on;
                if (on)
                {
                    Color c = s == CombatState.Active ? new Color(1f, 0.15f, 0.1f, 0.5f) : new Color(1f, 0.75f, 0.1f, 0.12f + 0.3f * p);
                    for (int i = 0; i < teleColors.Length; i++) teleColors[i] = c;
                    teleMesh.colors = teleColors;
                }
            }
        }

        void Tint(Renderer r, Color c)
        {
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_Color", c);
            mpb.SetColor("_BaseColor", c);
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
