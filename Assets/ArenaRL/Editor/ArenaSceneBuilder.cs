using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// Menu "ArenaRL > Build Arena Scene": builds the whole arena from code, so the scene can always be rebuilt
    /// the same way (and Claude can set it up without clicking in the Editor).
    public static class ArenaSceneBuilder
    {
        const string Root = "Assets/ArenaRL";
        const string ScenePath = Root + "/Scenes/Arena.unity";
        const string ConfigPath = Root + "/Config/ArenaConfig.asset";
        const string WallLayer = "ArenaWall";

        [MenuItem("ArenaRL/Build Arena Scene")]
        public static void Build()
        {
            foreach (var d in new[] { "Scenes", "Config", "Materials" })
                Directory.CreateDirectory(Path.Combine(Application.dataPath, "ArenaRL", d));
            AssetDatabase.Refresh();

            int wallLayer = EnsureLayer(WallLayer);
            var cfg = AssetDatabase.LoadAssetAtPath<ArenaConfig>(ConfigPath);
            if (cfg == null) { cfg = ScriptableObject.CreateInstance<ArenaConfig>(); AssetDatabase.CreateAsset(cfg, ConfigPath); }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var cam = new GameObject("Main Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.transform.position = new Vector3(0f, cfg.arenaRadius * 1.7f, -cfg.arenaRadius * 1.4f);
            cam.transform.LookAt(Vector3.zero);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.13f, 0.16f);

            var groundMat = Mat("Ground", new Color(0.55f, 0.57f, 0.6f));
            var wallMat = Mat("Wall", new Color(0.2f, 0.22f, 0.26f));
            var blueMat = Mat("FighterA_Blue", new Color(0.25f, 0.5f, 1f));
            var redMat = Mat("FighterB_Red", new Color(1f, 0.3f, 0.25f));
            var noseMat = Mat("Nose", new Color(0.95f, 0.9f, 0.3f));

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ground.name = "Ground";
            Object.DestroyImmediate(ground.GetComponent<Collider>());   // fighters keep y fixed; no ground physics needed
            ground.transform.position = new Vector3(0f, -0.05f, 0f);
            ground.transform.localScale = new Vector3(cfg.arenaRadius * 2f, 0.05f, cfg.arenaRadius * 2f);
            ground.GetComponent<Renderer>().sharedMaterial = groundMat;

            var walls = new GameObject("Walls");
            const int segments = 36;
            float ring = cfg.arenaRadius + 0.25f;
            float segLen = 2f * Mathf.PI * ring / segments + 0.05f;
            for (int i = 0; i < segments; i++)
            {
                float a = i * 360f / segments;
                var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
                w.name = $"Wall_{i:00}";
                w.layer = wallLayer;
                w.transform.SetParent(walls.transform);
                w.transform.rotation = Quaternion.Euler(0f, a, 0f);
                w.transform.position = w.transform.rotation * new Vector3(0f, 1f, ring);
                w.transform.localScale = new Vector3(segLen, 2f, 0.5f);
                w.GetComponent<Renderer>().sharedMaterial = wallMat;
            }

            var fa = MakeFighter("Fighter_A", 0, blueMat, noseMat, cfg, wallLayer, new Vector3(-3f, 1f, 0f));
            var fb = MakeFighter("Fighter_B", 1, redMat, noseMat, cfg, wallLayer, new Vector3(3f, 1f, 0f));

            var mgrGo = new GameObject("MatchManager");
            var logger = mgrGo.AddComponent<MatchLogger>();
            var mgr = mgrGo.AddComponent<MatchManager>();
            mgr.config = cfg; mgr.fighterA = fa; mgr.fighterB = fb; mgr.logger = logger;
            mgr.brainA = BrainType.Player; mgr.brainB = BrainType.BTWR;
            var hud = mgrGo.AddComponent<ArenaHud>();
            hud.match = mgr;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[ArenaRL] Arena scene built at " + ScenePath);
        }

        static Fighter MakeFighter(string name, int team, Material body, Material nose, ArenaConfig cfg, int wallLayer, Vector3 pos)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());     // the CharacterController is the collider
            go.transform.position = pos;
            go.GetComponent<Renderer>().sharedMaterial = body;
            var cc = go.AddComponent<CharacterController>();
            cc.height = 2f; cc.radius = 0.5f; cc.center = Vector3.zero; cc.skinWidth = 0.02f; cc.minMoveDistance = 0f;

            var n = GameObject.CreatePrimitive(PrimitiveType.Cube);   // shows which way the fighter faces
            n.name = "Nose";
            Object.DestroyImmediate(n.GetComponent<Collider>());
            n.transform.SetParent(go.transform, false);
            n.transform.localPosition = new Vector3(0f, 0.5f, 0.5f);
            n.transform.localScale = new Vector3(0.3f, 0.3f, 0.4f);
            n.GetComponent<Renderer>().sharedMaterial = nose;

            var f = go.AddComponent<Fighter>();
            f.teamId = team; f.config = cfg; f.wallMask = 1 << wallLayer;
            return f;
        }

        static Material Mat(string name, Color c)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(shader) { color = c };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static int EnsureLayer(string layerName)
        {
            int existing = LayerMask.NameToLayer(layerName);
            if (existing >= 0) return existing;
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                var sp = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(sp.stringValue)) { sp.stringValue = layerName; tagManager.ApplyModifiedProperties(); return i; }
            }
            Debug.LogError("[ArenaRL] No free layer slot for " + layerName);
            return 0;
        }

        static void AddToBuildSettings(string path)
        {
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (list.Exists(s => s.path == path)) return;
            list.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
