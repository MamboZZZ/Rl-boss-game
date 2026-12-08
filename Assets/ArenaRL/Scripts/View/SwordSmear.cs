using System.Collections.Generic;
using UnityEngine;

namespace ArenaRL
{
    /// Sword smear (view only, never read by the game): a ribbon over the area the blade swept in the last few frames,
    /// drawn as two painted layers that erode away. Why (sources in decisions.md):
    ///  - a fast blade jumps far between frames and the eye sees separate images ("strobing"); stretching the object so its
    ///    positions overlap fixes it (Lasseter 1987, squash and stretch), and Guilty Gear Xrd adds an extra mesh in the
    ///    sword's swept shape for a frame (GDC 2015 talk, Q&A);
    ///  - slash effects are layered: a base layer for shape and colour and a smaller, brighter highlight layer on the same
    ///    path, both eroding to dissipate (VFX portfolio breakdown);
    ///  - the path between frames is curved (Catmull-Rom), because natural motion follows arcs (Lasseter 1987).
    /// Samples: one per rendered frame while emitting = (blade root, tip, time). Life, widths and colours are (proposed).
    public class SwordSmear : MonoBehaviour
    {
        public Transform tip, grip;
        [Range(0f, 0.6f)] public float rootAlong = 0.22f;      // where the blade starts, as a fraction from grip to tip
        public float life = 0.16f;                               // seconds a sample stays
        public float coreLife = 0.09f;
        [Range(0f, 1f)] public float coreFrom = 0.62f;          // the core covers the outer part of the blade (v from coreFrom to 1)
        public int subdiv = 4;                                   // Catmull-Rom points between two frame samples
        public Material bodyMaterial, coreMaterial;
        public bool emitting;
        public Color bodyColor = Color.white, coreColor = Color.white;
        [Tooltip("Tip speed (m/s) from which the smear starts to show, and where it is full. A slow blade does not strobe, so it needs no smear (Lasseter 1987).")]
        public float speedFrom = 3f, speedFull = 8f;

        struct S { public Vector3 r, t; public float time, speed; }
        readonly List<S> samples = new List<S>();
        Mesh bodyMesh, coreMesh;
        readonly List<Vector3> v = new List<Vector3>(); readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Color> col = new List<Color>(); readonly List<int> tri = new List<int>();
        MeshRenderer bodyR, coreR;

        void Start()
        {
            bodyR = Layer("SmearBody", bodyMaterial, out bodyMesh);
            coreR = Layer("SmearCore", coreMaterial, out coreMesh);
        }

        MeshRenderer Layer(string n, Material m, out Mesh mesh)
        {
            var go = new GameObject(n);                      // world space: not parented, so the ribbon stays where it was drawn
            go.hideFlags = HideFlags.DontSave;
            mesh = new Mesh { name = n }; mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.enabled = false;
            return r;
        }

        void OnDestroy()
        {
            if (bodyR != null) Destroy(bodyR.gameObject);
            if (coreR != null) Destroy(coreR.gameObject);
        }

        void LateUpdate()
        {
            if (tip == null || grip == null || bodyR == null) return;
            float now = Time.time;
            if (emitting)
            {
                float sp = samples.Count > 0 && now > samples[samples.Count - 1].time
                    ? Vector3.Distance(tip.position, samples[samples.Count - 1].t) / (now - samples[samples.Count - 1].time) : 0f;
                samples.Add(new S { r = Vector3.Lerp(grip.position, tip.position, rootAlong), t = tip.position, time = now, speed = sp });
            }
            samples.RemoveAll(s => now - s.time > life);
            bool show = samples.Count >= 2;
            bodyR.enabled = show; coreR.enabled = show && coreMaterial != null;
            if (!show) return;
            Build(bodyMesh, now, life, 0f, bodyColor);
            if (coreMaterial != null) Build(coreMesh, now, coreLife, coreFrom, coreColor);
        }

        static Vector3 CR(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        void Build(Mesh m, float now, float lifeL, float vFrom, Color c)
        {
            v.Clear(); uv.Clear(); col.Clear(); tri.Clear();
            int n = samples.Count;
            for (int i = n - 1; i >= 1; i--)                     // newest first: u = 0 at the blade, 1 at the tail
            {
                S a = samples[Mathf.Min(i + 1, n - 1)], b = samples[i], d = samples[i - 1], e = samples[Mathf.Max(i - 2, 0)];
                int steps = i == 1 ? subdiv + 1 : subdiv;         // the last segment also writes its end point
                for (int k = 0; k < steps; k++)
                {
                    float s = k / (float)subdiv;
                    float time = Mathf.Lerp(b.time, d.time, s);
                    float age = (now - time) / lifeL;
                    if (age > 1f) continue;
                    Vector3 r = CR(a.r, b.r, d.r, e.r, s), t = CR(a.t, b.t, d.t, e.t, s);
                    Vector3 r2 = Vector3.Lerp(r, t, vFrom);
                    float u = Mathf.Clamp01(age);
                    v.Add(r2); v.Add(t);
                    uv.Add(new Vector2(u, vFrom)); uv.Add(new Vector2(u, 1f));
                    float fast = Mathf.InverseLerp(speedFrom, speedFull, Mathf.Lerp(b.speed, d.speed, s));
                    var cc = new Color(c.r, c.g, c.b, (1f - age) * fast);   // alpha = life left (x how fast the blade went), read by ArenaRL/FxErode
                    col.Add(cc); col.Add(cc);
                }
            }
            for (int i = 0; i + 3 < v.Count; i += 2) { tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i + 1); tri.Add(i + 3); tri.Add(i + 2); }
            m.Clear();
            m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(col); m.SetTriangles(tri, 0, true);
        }
    }
}
