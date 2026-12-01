using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// The colosseum around the fight area (D-017). Decoration only: no colliders, nothing on the ArenaWall layer,
    /// so the fighters' movement and raycast observations are exactly the same as in the plain arena.
    /// All sizes and colours are (proposed) looks.
    public static class ArenaDecor
    {
        const string Root = "Assets/ArenaRL";
        const string GenDir = Root + "/Generated";

        public static void Build(ArenaConfig cfg, Transform parent, Material sand, Material sandDark, Material stoneA, Material stoneB,
                                 Material stoneLight, Material outerGround, Material hills, Material wood, Material flame,
                                 Material blueCloth, Material redCloth, Material gold, Material[] crowdMats)
        {
            Directory.CreateDirectory(GenDir);
            float R = cfg.arenaRadius;

            // Fight floor: sand disc with two painted rings (centre and 3/4 radius).
            Obj("Sand", parent, RingMesh("Sand", 0f, R + 0.3f, 0f, 0f, 96, false), sand);
            Obj("SandRingOuter", parent, RingMesh("SandRingOuter", R * 0.72f, R * 0.74f, 0.004f, 0.004f, 96, false), sandDark);
            Obj("SandRingInner", parent, RingMesh("SandRingInner", 1.0f, 1.12f, 0.004f, 0.004f, 64, false), sandDark);
            Obj("OuterGround", parent, RingMesh("OuterGround", 0f, 170f, -0.02f, -0.02f, 64, false), outerGround);

            // Wall cap and walkway on top of the collision wall (which the scene builder makes).
            Obj("WallCap", parent, RingMesh("WallCap", R - 0.05f, R + 0.75f, 2.25f, 2.0f, 96, true), stoneLight);
            Obj("Walkway", parent, RingMesh("Walkway", R + 0.75f, R + 1.4f, 2.25f, 2.25f, 96, false), stoneB);

            // Six tiers of seats.
            const int tiers = 6; const float tierDepth = 1.25f, tierRise = 0.75f;
            float r0 = R + 1.4f, y0 = 2.25f;
            for (int i = 0; i < tiers; i++)
            {
                float rin = r0 + i * tierDepth, top = y0 + (i + 1) * tierRise, bottom = y0 + i * tierRise;
                Obj($"Tier_{i}", parent, RingMesh($"Tier_{i}", rin, rin + tierDepth, top, bottom, 128, false), i % 2 == 0 ? stoneA : stoneB);
            }
            float rimIn = r0 + tiers * tierDepth, rimTop = y0 + tiers * tierRise + 1.85f;
            Obj("Rim", parent, RingMesh("Rim", rimIn, rimIn + 0.6f, rimTop, y0 + tiers * tierRise, 128, true), stoneLight);

            // Colonnade on the rim.
            var cols = new GameObject("Colonnade").transform; cols.SetParent(parent, false);
            for (int i = 0; i < 28; i++)
            {
                float a = i * 360f / 28f;
                var c = Prim("Column", PrimitiveType.Cylinder, cols, stoneLight);
                c.position = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, rimTop + 1.1f, rimIn + 0.3f);
                c.localScale = new Vector3(0.45f, 1.1f, 0.45f);
            }
            Obj("Entablature", parent, RingMesh("Entablature", rimIn - 0.1f, rimIn + 0.7f, rimTop + 2.5f, rimTop + 2.2f, 128, true), stoneLight);

            // Two gate towers (east = blue side, west = red side) give each team a home side to orient by.
            var gateSkip = new List<Vector2>();
            foreach (var (angle, cloth, name) in new[] { (90f, blueCloth, "GateBlue"), (270f, redCloth, "GateRed") })
            {
                var g = new GameObject(name).transform; g.SetParent(parent, false);
                g.rotation = Quaternion.Euler(0f, angle, 0f);
                float mid = (r0 + rimIn) * 0.5f;
                Box("Tower", g, new Vector3(0f, 5.5f, mid), new Vector3(4.2f, 11f, rimIn - r0 + 1.2f), stoneLight);
                Box("Opening", g, new Vector3(0f, 3.6f, r0 - 0.02f), new Vector3(2.2f, 2.8f, 0.1f), wood);
                Box("Banner", g, new Vector3(0f, 7.6f, r0 - 0.08f), new Vector3(2.4f, 3.6f, 0.06f), cloth);
                Box("Stripe", g, new Vector3(0f, 7.6f, r0 - 0.12f), new Vector3(0.35f, 3.6f, 0.04f), gold);
                Box("Crown", g, new Vector3(0f, 11.2f, mid), new Vector3(4.6f, 0.5f, rimIn - r0 + 1.6f), stoneB);
                gateSkip.Add(new Vector2(angle - 9f, angle + 9f));
            }

            // Banners on the rim face, alternating team colours.
            var banners = new GameObject("Banners").transform; banners.SetParent(parent, false);
            for (int i = 0; i < 16; i++)
            {
                float a = i * 360f / 16f + 11.25f;
                if (InSkip(a, gateSkip)) continue;
                var t = new GameObject("Banner").transform; t.SetParent(banners, false);
                t.rotation = Quaternion.Euler(0f, a, 0f);
                Box("Cloth", t, new Vector3(0f, rimTop - 0.9f, rimIn - 0.04f), new Vector3(1.1f, 1.6f, 0.05f), i % 2 == 0 ? blueCloth : redCloth);
                Box("Trim", t, new Vector3(0f, rimTop - 0.12f, rimIn - 0.07f), new Vector3(1.25f, 0.12f, 0.06f), gold);
            }

            // Torches on the wall cap. TorchFlicker animates the flame and its light at runtime.
            var torches = new GameObject("Torches").transform; torches.SetParent(parent, false);
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f + 22.5f;
                var t = new GameObject("Torch").transform; t.SetParent(torches, false);
                t.position = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 2.25f, R + 0.35f);
                var post = Prim("Post", PrimitiveType.Cylinder, t, wood); post.localPosition = new Vector3(0f, 0.3f, 0f); post.localScale = new Vector3(0.12f, 0.3f, 0.12f);
                var bowl = Prim("Bowl", PrimitiveType.Cylinder, t, stoneB); bowl.localPosition = new Vector3(0f, 0.65f, 0f); bowl.localScale = new Vector3(0.42f, 0.07f, 0.42f);
                var fl = Prim("Flame", PrimitiveType.Sphere, t, flame); fl.localPosition = new Vector3(0f, 0.85f, 0f); fl.localScale = Vector3.one * 0.3f;
                var lgo = new GameObject("Light"); lgo.transform.SetParent(t, false); lgo.transform.localPosition = new Vector3(0f, 1.1f, 0f);
                var l = lgo.AddComponent<Light>(); l.type = LightType.Point; l.range = 7f; l.intensity = 2.2f; l.color = new Color(1f, 0.62f, 0.3f); l.shadows = LightShadows.None;
                var fk = t.gameObject.AddComponent<TorchFlicker>(); fk.flame = fl; fk.torchLight = l;
            }

            // Crowd: blocky people on every tier, merged into one mesh per colour (few draw calls). CrowdMotion bobs them.
            var crowdRoot = new GameObject("Crowd").transform; crowdRoot.SetParent(parent, false);
            var cube = PrimitiveMesh(PrimitiveType.Cube);
            var groups = new List<CombineInstance>[crowdMats.Length];
            for (int g = 0; g < groups.Length; g++) groups[g] = new List<CombineInstance>();
            var rng = new System.Random(1234);
            for (int i = 0; i < tiers; i++)
            {
                float seatR = r0 + i * tierDepth + 0.6f, baseY = y0 + (i + 1) * tierRise;
                int n = Mathf.FloorToInt(2f * Mathf.PI * seatR / 0.75f);
                for (int k = 0; k < n; k++)
                {
                    float a = k * 360f / n + (float)rng.NextDouble() * 2f;
                    if (InSkip(a, gateSkip) || rng.NextDouble() < 0.22) continue;
                    var rot = Quaternion.Euler(0f, a + 180f + (float)(rng.NextDouble() * 20 - 10), 0f);   // face the arena
                    Vector3 p = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, baseY, seatR);
                    float s = 0.9f + (float)rng.NextDouble() * 0.2f;
                    int g = rng.Next(groups.Length);
                    groups[g].Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(p + Vector3.up * 0.3f * s, rot, new Vector3(0.42f, 0.6f, 0.32f) * s) });
                    groups[g].Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(p + Vector3.up * 0.76f * s, rot, Vector3.one * 0.26f * s) });
                }
            }
            var motion = crowdRoot.gameObject.AddComponent<CrowdMotion>();
            motion.groups = new Transform[groups.Length];
            for (int g = 0; g < groups.Length; g++)
            {
                var m = new Mesh { name = "Crowd_" + g, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.CombineMeshes(groups[g].ToArray(), true, true);
                motion.groups[g] = Obj("Crowd_" + g, crowdRoot, SaveMesh(m), crowdMats[g]).transform;
            }

            // Distant hills, softened by fog.
            var hillRoot = new GameObject("Hills").transform; hillRoot.SetParent(parent, false);
            var hr = new System.Random(77);
            for (int i = 0; i < 16; i++)
            {
                float a = i * 360f / 16f + (float)hr.NextDouble() * 15f;
                var h = Prim("Hill", PrimitiveType.Sphere, hillRoot, hills);
                h.position = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, -4f, 115f + (float)hr.NextDouble() * 35f);
                h.localScale = new Vector3(45f + (float)hr.NextDouble() * 40f, 14f + (float)hr.NextDouble() * 16f, 45f + (float)hr.NextDouble() * 30f);
            }
        }

        static bool InSkip(float a, List<Vector2> skip)
        {
            a = Mathf.Repeat(a, 360f);
            foreach (var s in skip) if (a >= s.x && a <= s.y) return true;
            return false;
        }

        // ---------- mesh helpers ----------

        /// A flat ring (annulus) at height yTop, plus a vertical inner face from yFront up to yTop (skipped when equal),
        /// plus an outer face down to the ground when outerFace is true.
        static Mesh RingMesh(string name, float rIn, float rOut, float yTop, float yFront, int seg, bool outerFace)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nrm)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                for (int k = 0; k < 4; k++) n.Add(nrm);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);   // clockwise = front face in Unity
            }
            for (int s = 0; s < seg; s++)
            {
                float a0 = s * Mathf.PI * 2f / seg, a1 = (s + 1) * Mathf.PI * 2f / seg;
                Vector3 d0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0)), d1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                // top, seen from above
                Quad(d0 * rIn + Vector3.up * yTop, d0 * rOut + Vector3.up * yTop, d1 * rOut + Vector3.up * yTop, d1 * rIn + Vector3.up * yTop, Vector3.up);
                if (yFront < yTop - 1e-4f)   // inner face, seen from the centre
                {
                    Vector3 mid = -(d0 + d1).normalized;
                    Quad(d0 * rIn + Vector3.up * yFront, d0 * rIn + Vector3.up * yTop, d1 * rIn + Vector3.up * yTop, d1 * rIn + Vector3.up * yFront, mid);
                }
                if (outerFace)
                {
                    Vector3 mid = (d0 + d1).normalized;
                    Quad(d1 * rOut, d1 * rOut + Vector3.up * yTop, d0 * rOut + Vector3.up * yTop, d0 * rOut, mid);
                }
            }
            var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return SaveMesh(m);
        }

        static Mesh SaveMesh(Mesh m)
        {
            string path = $"{GenDir}/{m.name}.asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old != null) { old.Clear(); EditorUtility.CopySerialized(m, old); EditorUtility.SetDirty(old); return old; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static GameObject Obj(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go;
        }

        static Transform Prim(string name, PrimitiveType type, Transform parent, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go.transform;
        }

        static void Box(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var t = Prim(name, PrimitiveType.Cube, parent, mat);
            t.localPosition = localPos; t.localRotation = Quaternion.identity; t.localScale = scale;
        }

        static Mesh PrimitiveMesh(PrimitiveType t)
        {
            var go = GameObject.CreatePrimitive(t);
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(go);
            return m;
        }

        // ---------- materials ----------

        public static Material Lit(string name, Color c, float smooth = 0.15f, Color? emission = null, float metallic = 0f)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            if (m.shader != shader) m.shader = shader;
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// Transparent material that uses vertex colours (Sprites/Default): telegraph, trails, particles. tint > 1 feeds bloom.
        public static Material Fx(string name, Texture2D tex, Color tint)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var shader = Shader.Find("Sprites/Default");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            if (m.shader != shader) m.shader = shader;
            m.mainTexture = tex;
            m.SetColor("_Color", tint);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// A soft round dot (white, alpha falls off to the edge) for sparks and trails.
        public static Texture2D SoftDot()
        {
            string path = $"{GenDir}/SoftDot.png";
            if (!File.Exists(path))
            {
                const int N = 64;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f)) / (N / 2f);
                        float a = Mathf.Clamp01(1f - d); a *= a;
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp; imp.mipmapEnabled = false;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
