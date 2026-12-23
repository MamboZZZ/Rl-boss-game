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
    /// uv0 = (age 0..1, root to tip), uv1 = (metres swept by the tip, seed of this stroke), so the streaks of air in
    /// ArenaRL/FxErode keep their place along the arc while the ribbon ages.
    /// From behind the shoulder a cut can lie in the plane of the view, where the swept sheet is only a line. The older part
    /// of the sheet therefore turns about the path of the tip until part of its width faces the camera (Open).
    [DefaultExecutionOrder(50)]
    public class SwordSmear : MonoBehaviour
    {
        public Transform tip, grip;
        [Range(0f, 0.6f)] public float rootAlong = 0.22f;      // where the blade starts, as a fraction from grip to tip
        public float life = .124f;
        public float coreLife = .075f;
        [Range(0f, 1f)] public float coreFrom = 0.62f;          // the core covers the outer part of the blade (v from coreFrom to 1)
        public int subdiv = 8;                                   // Catmull-Rom points between two frame samples
        public Material bodyMaterial, coreMaterial;
        public bool emitting;
        internal bool resisted;
        float clock;
        public Color bodyColor = Color.white, coreColor = Color.white;
        [Tooltip("Tip speed (m/s) from which the smear starts to show, and where it is full. A slow blade does not strobe, so it needs no smear (Lasseter 1987).")]
        public float speedFrom = 3f, speedFull = 8f;
        [Range(0f, .8f), Tooltip("Least part of the sheet's width that faces the camera, reached a third of the way down the ribbon. The blade and the path of its tip never move (proposed).")]
        public float open = .46f;
        int side;                                                // which side of the path the sheet hangs on, kept for a whole stroke
        static readonly List<Vector3> roots = new List<Vector3>(), tips = new List<Vector3>();
        static readonly List<float> ages = new List<float>();

        struct S { public Vector3 r, t; public float time, captured, speed, swept; }
        readonly List<S> samples = new List<S>();
        Mesh bodyMesh, coreMesh;
        readonly List<Vector3> v = new List<Vector3>(); readonly List<Vector2> uv = new List<Vector2>(), along = new List<Vector2>();
        float seed;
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
            if (bodyMesh) Destroy(bodyMesh);
            if (coreMesh) Destroy(coreMesh);
        }

        void LateUpdate()
        {
            if (tip == null || grip == null || bodyR == null) return;
            // Let the ribbon hang briefly on impact. Measure velocity against
            // real frame intervals so resistance cannot brighten a slow blade.
            if (samples.Count == 0) clock = 0;
            clock += Time.deltaTime * (resisted ? .74f : 1f);
            float now = clock;
            if (emitting && Time.deltaTime > 0)
            {
                Vector3 root = Vector3.Lerp(grip.position,tip.position,rootAlong);
                if (samples.Count > 0 && ((root-samples[samples.Count-1].r).sqrMagnitude > 2.25f
                    || now-samples[samples.Count-1].time > life)) samples.Clear();
                float stamp = Time.time;
                float sp = samples.Count > 0 && stamp > samples[samples.Count-1].captured
                    ? Vector3.Distance(tip.position,samples[samples.Count-1].t) / (stamp-samples[samples.Count-1].captured) : 0f;
                if (samples.Count == 0)
                {
                    seed = Mathf.Repeat(seed + .381966f, 1f);     // golden ratio steps: no two strokes in a row look alike
                    side = 0;
                }
                float swept = samples.Count > 0 ? samples[samples.Count-1].swept + Vector3.Distance(tip.position,samples[samples.Count-1].t) : 0f;
                samples.Add(new S { r = root, t = tip.position, time = now, captured = stamp, speed = sp, swept = swept });
            }
            // Keep the newest of the dead samples: the ribbon still needs it to fade out inside that segment
            // instead of losing one whole frame of travel (up to 40 cm at 60 fps) at once.
            int trim = 0;
            while (trim + 1 < samples.Count && now - samples[trim+1].time > life) ++trim;
            if (trim > 0) samples.RemoveRange(0,trim);
            if (samples.Count > 0 && now - samples[samples.Count-1].time > life) samples.Clear();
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

        void Open(Vector3 eye)
        {
            int n = tips.Count;
            if (n < 3 || open <= 0) return;
            float lean = 0, total = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                var across = Vector3.zero;
                for (int i = 0; i < n; i++)
                {
                    var next = Vector3.Cross(tips[Mathf.Max(i-1,0)]-tips[Mathf.Min(i+1,n-1)], eye-tips[i]);
                    if (next.sqrMagnitude > 1e-8f) across = next.normalized;
                    var width = roots[i]-tips[i];
                    float length = width.magnitude, shown = Vector3.Dot(width,across);
                    if (pass == 0) { lean += shown; total += length; continue; }
                    float want = side*open*length*Mathf.SmoothStep(0,1,ages[i]/.34f);
                    if (shown*side >= want*side) continue;
                    roots[i] = tips[i] + (width+across*(want-shown)).normalized*length;
                }
                // Keep the side once it is chosen, unless the view has clearly moved to the other one.
                if (pass == 0 && (side == 0 || lean*side < -.2f*total)) side = lean < 0 ? -1 : 1;
            }
        }

        void Build(Mesh m, float now, float lifeL, float vFrom, Color c)
        {
            v.Clear(); uv.Clear(); along.Clear(); col.Clear(); tri.Clear();
            roots.Clear(); tips.Clear(); ages.Clear();
            int n = samples.Count;
            bool ended = false;
            for (int i = n - 1; i >= 1 && !ended; i--)           // newest first: u = 0 at the blade, 1 at the tail
            {
                S a = samples[Mathf.Min(i + 1, n - 1)], b = samples[i], d = samples[i - 1], e = samples[Mathf.Max(i - 2, 0)];
                int steps = i == 1 ? subdiv + 1 : subdiv;         // the last segment also writes its end point
                for (int k = 0; k < steps; k++)
                {
                    float s = k / (float)subdiv;
                    float time = Mathf.Lerp(b.time, d.time, s);
                    float age = (now - time) / lifeL;
                    ended = age >= 1f;                          // close the ribbon on its first dead point, so the tail fades to nothing
                    Vector3 r = CR(a.r, b.r, d.r, e.r, s);
                    // The rigid blade rotates while the hands move. Interpolating
                    // both endpoints independently cuts corners on a fast sweep.
                    var radius = Vector3.Slerp(b.t-b.r,d.t-d.r,s);
                    float u = Mathf.Clamp01(age);
                    roots.Add(r); tips.Add(r + radius); ages.Add((now - time) / life);
                    uv.Add(new Vector2(u, vFrom)); uv.Add(new Vector2(u, 1f));
                    var path = new Vector2(Mathf.Lerp(b.swept, d.swept, s), seed);
                    along.Add(path); along.Add(path);
                    float fast = Mathf.InverseLerp(speedFrom, speedFull, Mathf.Lerp(b.speed, d.speed, s));
                    var cc = new Color(c.r, c.g, c.b, (1f - u) * fast);   // alpha = life left (x how fast the blade went), read by ArenaRL/FxErode
                    col.Add(cc); col.Add(cc);
                    if (ended) break;
                }
            }
            var eye = Camera.main;
            if (eye) Open(eye.transform.position);
            for (int i = 0; i < tips.Count; i++) { v.Add(Vector3.Lerp(roots[i], tips[i], vFrom)); v.Add(tips[i]); }
            for (int i = 0; i + 3 < v.Count; i += 2) { tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i + 1); tri.Add(i + 3); tri.Add(i + 2); }
            m.Clear();
            m.SetVertices(v); m.SetUVs(0, uv); m.SetUVs(1, along); m.SetColors(col); m.SetTriangles(tri, 0, true);
        }
    }
}
