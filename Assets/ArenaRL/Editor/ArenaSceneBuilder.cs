using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace ArenaRL.EditorTools
{
    /// Menu "ArenaRL > Build Arena Scene": builds the whole arena from code, so the scene can always be rebuilt
    /// the same way (and Claude can set it up without clicking in the Editor).
    /// Game objects that matter for the game: fight floor height, the collision wall ring (layer ArenaWall), the two fighters,
    /// MatchManager. Everything else (colosseum, lights, post-processing, UI, effects) is for people watching (D-017).
    public static class ArenaSceneBuilder
    {
        const string Root = "Assets/ArenaRL";
        const string ScenePath = Root + "/Scenes/Arena.unity";
        const string ConfigPath = Root + "/Config/ArenaConfig.asset";
        const string WallLayer = "ArenaWall";

        static readonly Color Blue = new Color(0.25f, 0.5f, 1f);
        static readonly Color Red = new Color(1f, 0.3f, 0.25f);

        [MenuItem("ArenaRL/Build Arena Scene")]
        public static void Build()
        {
            foreach (var d in new[] { "Scenes", "Config", "Materials", "Generated", "UI" })
                Directory.CreateDirectory(Path.Combine(Application.dataPath, "ArenaRL", d));
            AssetDatabase.Refresh();
            KnightImport.Setup();                                     // knight import settings (generic rig, named clips)

            RenderSetup.EnsurePipeline();
            var post = RenderSetup.EnsureProfile();
            int wallLayer = EnsureLayer(WallLayer);
            int hideA = EnsureLayer("FirstPersonHideA"), hideB = EnsureLayer("FirstPersonHideB");
            var cfg = AssetDatabase.LoadAssetAtPath<ArenaConfig>(ConfigPath);
            if (cfg == null) { cfg = ScriptableObject.CreateInstance<ArenaConfig>(); AssetDatabase.CreateAsset(cfg, ConfigPath); }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---- materials (looks are proposed) ----
            var dot = ArenaDecor.SoftDot();
            var wallMat = ArenaDecor.Lit("Wall", new Color(0.52f, 0.47f, 0.41f), 0.1f);
            var blueMat = ArenaDecor.Lit("FighterA_Blue", Blue);
            var redMat = ArenaDecor.Lit("FighterB_Red", Red);
            var partMat = ArenaDecor.Lit("FighterPart", Color.white, 0.35f, Color.black);   // emission on, set per part
            var teleMat = ArenaDecor.Fx("Telegraph", null, Color.white);
            var fxMat = ArenaDecor.Fx("FxGlow", dot, new Color(2.5f, 2.5f, 2.5f, 1f));       // > 1 so sparks and trails bloom
            var dustMat = ArenaDecor.Fx("FxDust", dot, Color.white);                          // tint 1: sand dust must not bloom white

            // ---- sky, sun, ambient, fog: late afternoon ----
            var sky = new Material(Shader.Find("Skybox/Procedural"));
            sky.SetFloat("_SunSize", 0.035f); sky.SetFloat("_AtmosphereThickness", 1.25f);
            sky.SetColor("_SkyTint", new Color(0.62f, 0.55f, 0.58f)); sky.SetColor("_GroundColor", new Color(0.3f, 0.27f, 0.24f));
            sky.SetFloat("_Exposure", 1.15f);
            sky = SaveMat(sky, "Sky");
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.52f, 0.55f, 0.66f);
            RenderSettings.ambientEquatorColor = new Color(0.46f, 0.41f, 0.37f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.21f, 0.19f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.62f, 0.53f, 0.5f);
            RenderSettings.fogStartDistance = 45f; RenderSettings.fogEndDistance = 170f;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(38f, -40f, 0f);
            sun.color = new Color(1f, 0.86f, 0.7f); sun.intensity = 1.4f;
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.85f;
            RenderSettings.sun = sun;

            var vol = new GameObject("PostFX").AddComponent<Volume>();
            vol.isGlobal = true; vol.sharedProfile = post;

            var cam = new GameObject("Main Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.transform.position = new Vector3(0f, cfg.arenaRadius * 1.7f, -cfg.arenaRadius * 1.4f);
            cam.transform.LookAt(Vector3.zero);
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.farClipPlane = 400f;
            var camData = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;

            // ---- the fight area: collision wall ring (the only part the game uses) ----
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

            // ---- colosseum (decoration only) ----
            var crowdColors = new[]
            {
                new Color(0.55f, 0.2f, 0.18f), new Color(0.22f, 0.32f, 0.55f), new Color(0.75f, 0.68f, 0.5f), new Color(0.35f, 0.45f, 0.28f),
                new Color(0.6f, 0.45f, 0.2f), new Color(0.42f, 0.3f, 0.45f), new Color(0.8f, 0.78f, 0.72f), new Color(0.3f, 0.26f, 0.22f)
            };
            var crowdMats = new Material[crowdColors.Length];
            for (int i = 0; i < crowdColors.Length; i++) crowdMats[i] = ArenaDecor.Lit("Crowd_" + i, crowdColors[i], 0.05f);
            var decor = new GameObject("Colosseum").transform;
            ArenaDecor.Build(cfg, decor,
                sand: ArenaDecor.Lit("Sand", new Color(0.78f, 0.67f, 0.5f), 0.05f),
                sandDark: ArenaDecor.Lit("SandDark", new Color(0.62f, 0.51f, 0.37f), 0.05f),
                stoneA: ArenaDecor.Lit("StoneA", new Color(0.62f, 0.57f, 0.5f), 0.08f),
                stoneB: ArenaDecor.Lit("StoneB", new Color(0.55f, 0.5f, 0.44f), 0.08f),
                stoneLight: ArenaDecor.Lit("StoneLight", new Color(0.74f, 0.7f, 0.63f), 0.1f),
                outerGround: ArenaDecor.Lit("OuterGround", new Color(0.42f, 0.38f, 0.31f), 0.03f),
                hills: ArenaDecor.Lit("Hills", new Color(0.33f, 0.37f, 0.3f), 0.02f),
                wood: ArenaDecor.Lit("Wood", new Color(0.3f, 0.2f, 0.13f), 0.15f),
                flame: ArenaDecor.Lit("Flame", new Color(1f, 0.55f, 0.15f), 0f, new Color(4f, 1.7f, 0.4f)),
                blueCloth: ArenaDecor.Lit("BlueCloth", new Color(0.18f, 0.36f, 0.8f), 0.05f),
                redCloth: ArenaDecor.Lit("RedCloth", new Color(0.78f, 0.2f, 0.16f), 0.05f),
                gold: ArenaDecor.Lit("Gold", new Color(0.85f, 0.66f, 0.25f), 0.55f, null, 0.8f),
                crowdMats: crowdMats);

            // ---- fighters and match ----
            var fa = MakeFighter("Fighter_A", 0, blueMat, Blue, partMat, teleMat, fxMat, hideA, cfg, wallLayer, new Vector3(-3f, 1f, 0f));
            var fb = MakeFighter("Fighter_B", 1, redMat, Red, partMat, teleMat, fxMat, hideB, cfg, wallLayer, new Vector3(3f, 1f, 0f));

            var mgrGo = new GameObject("MatchManager");
            var logger = mgrGo.AddComponent<MatchLogger>();
            var mgr = mgrGo.AddComponent<MatchManager>();
            mgr.config = cfg; mgr.fighterA = fa; mgr.fighterB = fb; mgr.logger = logger;
            mgr.brainA = BrainType.Player; mgr.brainB = BrainType.BTWR;
            mgr.useMenu = true;

            var rig = cam.gameObject.AddComponent<CameraRig>();
            rig.match = mgr; rig.hideLayerA = hideA; rig.hideLayerB = hideB;

            var doc = mgrGo.AddComponent<UIDocument>();
            doc.panelSettings = EnsurePanelSettings();
            var ui = mgrGo.AddComponent<ArenaUI>();
            ui.match = mgr;
            ui.styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>($"{Root}/UI/Arena.uss");

            var fx = mgrGo.AddComponent<ArenaEffects>();
            fx.match = mgr; fx.rig = rig; fx.fxMaterial = fxMat; fx.dustMaterial = dustMat;
            // Sound (D-021): Kenney CC0 packs [127], [128], subset copied to Art/Audio (see LICENSE.txt there).
            fx.hitClips = Sounds("impactPlate_medium_");
            fx.heavyHitClips = Sounds("impactPlate_heavy_");
            fx.blockClips = Sounds("impactMetal_medium_");
            fx.koClips = Sounds("impactPunch_heavy_");
            fx.swingClips = Sounds("knifeSlice");
            fx.dodgeClips = Sounds("cloth");
            fx.stepClips = Sounds("footstep");
            fx.windupClips = Sounds("impactMetal_medium_");           // played higher and quieter as the wind-up onset "tink" (proposed)
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[ArenaRL] Arena scene built at " + ScenePath);
        }

        /// All clips in Art/Audio whose file name starts with the prefix.
        static AudioClip[] Sounds(string prefix)
        {
            var list = new System.Collections.Generic.List<AudioClip>();
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip " + prefix, new[] { $"{Root}/Art/Audio" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileName(p).StartsWith(prefix)) list.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(p));
            }
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list.ToArray();
        }

        static Fighter MakeFighter(string name, int team, Material body, Color teamColor, Material partMat, Material teleMat, Material fxMat,
                                   int hideLayer, ArenaConfig cfg, int wallLayer, Vector3 pos)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());     // the CharacterController is the collider
            go.transform.position = pos;
            go.GetComponent<Renderer>().sharedMaterial = body;        // hidden at runtime by FighterView; shows in the Editor
            var cc = go.AddComponent<CharacterController>();
            cc.height = 2f; cc.radius = 0.5f; cc.center = Vector3.zero; cc.skinWidth = 0.02f; cc.minMoveDistance = 0f;

            var f = go.AddComponent<Fighter>();
            f.teamId = team; f.config = cfg; f.wallMask = 1 << wallLayer;
            var view = go.AddComponent<FighterView>();                 // the visible character, built at start-up
            view.teamColor = teamColor; view.partMaterial = partMat; view.telegraphMaterial = teleMat; view.fxMaterial = fxMat;
            view.firstPersonHideLayer = hideLayer;
            view.knightModel = AssetDatabase.LoadAssetAtPath<GameObject>(KnightImport.KnightPath);   // CC0 knight skin (D-019); null = primitive character
            view.swordModel = AssetDatabase.LoadAssetAtPath<GameObject>(KnightImport.SwordPath);
            view.helmetModel = AssetDatabase.LoadAssetAtPath<GameObject>(KnightImport.HelmetPath);
            view.knightClips = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OfType<AnimationClip>(AssetDatabase.LoadAllAssetsAtPath(KnightImport.KnightPath)));
            return f;
        }

        static PanelSettings EnsurePanelSettings()
        {
            string themePath = $"{Root}/UI/ArenaTheme.tss";
            if (!File.Exists(themePath))
            {
                File.WriteAllText(themePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(themePath);
            }
            string path = $"{Root}/UI/ArenaPanel.asset";
            var ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
            if (ps == null) { ps = ScriptableObject.CreateInstance<PanelSettings>(); AssetDatabase.CreateAsset(ps, path); }
            ps.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath);
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 0.5f;
            EditorUtility.SetDirty(ps);
            return ps;
        }

        static Material SaveMat(Material m, string name)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { old.shader = m.shader; old.CopyPropertiesFromMaterial(m); EditorUtility.SetDirty(old); return old; }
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
