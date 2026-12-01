using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// Import settings for the Quaternius knight (CC0, D-019) and a text report of what is inside it
    /// (clips, bones, size, materials, when the sword hand moves fastest), so the skin's timings come from the clip data.
    public static class KnightImport
    {
        public const string KnightPath = "Assets/ArenaRL/Art/Knight/KnightCharacter.fbx";
        public const string SwordPath = "Assets/ArenaRL/Art/Knight/Sword.fbx";
        public const string HelmetPath = "Assets/ArenaRL/Art/Knight/Helmet1.fbx";
        static readonly string[] Looping = { "Idle", "Idle_swordLeft", "Idle_swordRight", "Walking", "Run", "Run_swordRight" };

        [MenuItem("ArenaRL/Knight/Apply import settings")]
        public static void Setup()
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(KnightPath);
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.importAnimation = true;
            mi.importCameras = false; mi.importLights = false;
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                string n = Short(c.name);
                c.name = n;
                c.loopTime = Looping.Contains(n);
                c.lockRootPositionXZ = false;
            }
            mi.clipAnimations = clips;
            mi.SaveAndReimport();

            foreach (var path in new[] { SwordPath, HelmetPath })
            {
                var si = (ModelImporter)AssetImporter.GetAtPath(path);
                if (si == null) continue;
                si.animationType = ModelImporterAnimationType.None;
                si.importAnimation = false; si.importCameras = false; si.importLights = false;
                si.SaveAndReimport();
            }
        }

        static string Short(string n) { int i = n.LastIndexOf('|'); return i >= 0 ? n.Substring(i + 1) : n; }

        /// Batch: -executeMethod ArenaRL.EditorTools.KnightImport.Report  (writes Logs/knight_report.txt)
        public static void Report()
        {
            Setup();
            var sb = new StringBuilder();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(KnightPath);
            var clips = AssetDatabase.LoadAllAssetsAtPath(KnightPath).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToArray();
            sb.AppendLine("CLIPS");
            foreach (var c in clips) sb.AppendLine($"  {c.name}  length={c.length:0.000}s  fps={c.frameRate}  loop={c.isLooping}");

            var go = Object.Instantiate(prefab);
            sb.AppendLine("HIERARCHY");
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) sb.AppendLine("  " + Path(t, go.transform));
            sb.AppendLine("RENDERERS");
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                sb.AppendLine($"  {r.name} ({r.GetType().Name}) bounds={r.bounds.size} centre={r.bounds.center}");
                foreach (var m in r.sharedMaterials) sb.AppendLine($"    mat {m?.name} shader={m?.shader?.name} color={(m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString() : m != null && m.HasProperty("_Color") ? m.GetColor("_Color").ToString() : "-")}");
            }
            var palmR = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Palm.R");
            var palmL = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Palm.L");
            var head = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Head");
            foreach (var c in clips)
            {
                sb.AppendLine($"SAMPLE {c.name}");
                int n = 40; Vector3 prev = Vector3.zero;
                for (int i = 0; i <= n; i++)
                {
                    float t = c.length * i / n;
                    c.SampleAnimation(go, t);
                    Vector3 p = palmR != null ? palmR.position : Vector3.zero;
                    float v = i == 0 ? 0f : (p - prev).magnitude / (c.length / n);
                    prev = p;
                    if (c.name.Contains("Attack") || c.name == "Idle_swordRight" || c.name == "Roll_sword" || c.name == "Death")
                        sb.AppendLine($"  t={t:0.000} palmR={p} speed={v:0.00} palmL={(palmL ? palmL.position : Vector3.zero)} head={(head ? head.position : Vector3.zero)} rootPos={go.transform.GetChild(0).localPosition}");
                }
            }
            Object.DestroyImmediate(go);

            var sw = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(SwordPath));
            sb.AppendLine("SWORD");
            foreach (var r in sw.GetComponentsInChildren<Renderer>(true)) sb.AppendLine($"  {r.name} bounds={r.bounds.size} centre={r.bounds.center} rot={r.transform.rotation.eulerAngles} scale={r.transform.lossyScale}");
            Object.DestroyImmediate(sw);

            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/knight_report.txt", sb.ToString());
            Debug.Log("[ArenaRL] knight report written");
        }

        static string Path(Transform t, Transform root)
        {
            string p = t.name;
            while (t != root && t.parent != null) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }
    }
}
