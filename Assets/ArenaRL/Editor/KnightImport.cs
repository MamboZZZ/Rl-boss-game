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
        /// The same knight re-exported from Blender (source: ArtSource/KnightAnims.blend, D-025) with the katana parented to the
        /// right palm, the scabbard on the hips, the pack's clips unchanged and four katana clips added. Built by Claude.
        public const string KnightKatanaPath = "Assets/ArenaRL/Art/Katana/KnightKatana.fbx";
        public const string HelmetPath = "Assets/ArenaRL/Art/Knight/Helmet1.fbx";
        /// D-028: the samurai on its own rig (UAL skeleton, CC0 clips [125], [126]), exported by ArtSource/tools/samurai_export.py
        /// from ArtSource/SamuraiRig.blend with the knight's clip names, so FighterView plays it like the knight.
        public const string SamuraiPath = "Assets/ArenaRL/Art/Samurai/Samurai.fbx";
        static readonly string[] Looping = { "Idle", "Idle_swordLeft", "Idle_swordRight", "Walking", "Run", "Run_swordRight", "Katana_Hold" };

        /// Point a FighterView at the samurai. Bone names are the UAL skeleton's; phase times (s) were measured in Blender
        /// (samurai_export.measure: the frames where the katana tip moves fastest, 30 fps). Recovery ends ~0.5 s after the
        /// cut, not at the clip's end, and the layer then fades to the hold over ~0.2 s (the clips end in their own stance).
        public static void AssignSamurai(FighterView view)
        {
            view.knightModel = AssetDatabase.LoadAssetAtPath<GameObject>(SamuraiPath);
            view.swordModel = null; view.helmetModel = null;
            view.toonShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ArenaRL/Art/Shaders/ArenaToon.shader");
            view.knightClips = AssetDatabase.LoadAllAssetsAtPath(SamuraiPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview")).ToArray();
            view.comboWindEnd = new[] { 0.200f, 0.200f, 0.567f, 0.200f };
            view.comboActiveEnd = new[] { 0.300f, 0.300f, 0.700f, 0.333f };
            view.comboEnd = new[] { 0.800f, 0.800f, 1.200f, 0.833f };
            view.heavyWindEnd = 0.333f; view.heavyActiveEnd = 0.500f; view.heavyEnd = 1.367f;
            view.stepDodgeEnd = 0.30f; view.stepEnd = 0.467f;              // samurai_steps.py: low point held to frame 9, stance again at frame 14
            view.legRootBone = "pelvis"; view.counterBone = "spine_01";
            view.footLBone = "foot_l"; view.footRBone = "foot_r"; view.feetAreIK = false;
            view.upperBodyKey = "spine_01";
            view.attackFadeOut = 5f;
            view.upperFollowsRefPelvis = true;
            view.modelYaw = 180f;
        }

        /// Batch: -executeMethod ArenaRL.EditorTools.KnightImport.UseSamuraiInScene. Same in-place rule as the knight (D-021).
        [MenuItem("ArenaRL/Knight/Use samurai in open scene")]
        public static void UseSamuraiInScene()
        {
            Setup();
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Arena.unity"))
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/ArenaRL/Scenes/Arena.unity");
            var views = Object.FindObjectsByType<FighterView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var v in views) { AssignSamurai(v); EditorUtility.SetDirty(v); }
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log($"[ArenaRL] samurai assigned to {views.Length} fighters, clips: " +
                      string.Join(", ", views.Length > 0 ? views[0].knightClips.Select(c => c.name + "=" + c.length.ToString("0.00")) : new string[0]));
        }

        /// Point a FighterView at the katana knight (scene builder, and the in-place scene update below).
        public static void AssignKnight(FighterView view)
        {
            view.knightModel = AssetDatabase.LoadAssetAtPath<GameObject>(KnightKatanaPath);
            view.swordModel = null;                                    // the katana is inside the model
            view.helmetModel = null;                                   // D-027: the samurai skin has hair, no helmet
            view.toonShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ArenaRL/Art/Shaders/ArenaToon.shader");
            view.knightClips = AssetDatabase.LoadAllAssetsAtPath(KnightKatanaPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview")).ToArray();
        }

        /// Batch: -executeMethod ArenaRL.EditorTools.KnightImport.UseKatanaKnightInScene. Edits Arena.unity in place (only the
        /// FighterView fields), so object IDs and order stay the same and the headless baseline still applies (D-021 rule).
        [MenuItem("ArenaRL/Knight/Use katana knight in open scene")]
        public static void UseKatanaKnightInScene()
        {
            Setup();
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Arena.unity"))
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/ArenaRL/Scenes/Arena.unity");
            var views = Object.FindObjectsByType<FighterView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var v in views) { AssignKnight(v); EditorUtility.SetDirty(v); }
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log($"[ArenaRL] katana knight assigned to {views.Length} fighters");
        }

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

            // Katana knight: one root node (armature with the mesh, katana and scabbard under it), so the hierarchy must be
            // kept for the clip paths to start at "HumanArmature" like the pack's. Read/Write: the sword tip is found from vertices.
            var ki = (ModelImporter)AssetImporter.GetAtPath(KnightKatanaPath);
            if (ki != null)
            {
                ki.animationType = ModelImporterAnimationType.Generic;
                ki.preserveHierarchy = true;
                ki.isReadable = true;
                ki.importAnimation = true;
                ki.importCameras = false; ki.importLights = false;
                var kc = ki.defaultClipAnimations;
                kc = kc.Where(c => !Short(c.name).StartsWith("Ctl_")).ToArray();   // Blender helper actions for the sword control
                foreach (var c in kc)
                {
                    string n = Short(c.name);
                    c.name = n;
                    c.loopTime = Looping.Contains(n);
                    c.lockRootPositionXZ = false;
                }
                ki.clipAnimations = kc;
                ki.SaveAndReimport();
            }

            var sam = (ModelImporter)AssetImporter.GetAtPath(SamuraiPath);
            if (sam != null)
            {
                sam.animationType = ModelImporterAnimationType.Generic;
                sam.preserveHierarchy = true;
                sam.isReadable = true;                                      // katana tip from its vertices
                sam.importAnimation = true;
                sam.importCameras = false; sam.importLights = false;
                sam.resampleCurves = false;                                 // keep the 30 fps keys as baked
                var sc = sam.defaultClipAnimations;
                foreach (var c in sc)
                {
                    string n = Short(c.name);
                    c.name = n;
                    c.loopTime = Looping.Contains(n) || n == "Jump";      // samurai victory clip loops
                    c.lockRootPositionXZ = false;
                }
                sam.clipAnimations = sc;
                sam.SaveAndReimport();
            }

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
