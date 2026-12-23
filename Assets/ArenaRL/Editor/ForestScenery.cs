using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ArenaRL.EditorTools
{
    /// Mountain-forest clearing around the fight area (student's request 2026-12-05, D-031; it replaced the colosseum, which
    /// was removed on 2026-12-14). Decoration only: the model has no colliders and nothing on the ArenaWall layer. The
    /// collision wall ring stays exactly as it was; only its renderers are switched off (the shimenawa rope in the model
    /// marks it). ArtSource/tools/cedars.py uses forest_arena.py to build Cedars.blend and Cedars.fbx.
    /// Preserve scene object IDs when updating the surface maps and portrait lights.
    public static class ForestScenery
    {
        public const string FbxPath = "Assets/ArenaRL/Art/Forest/Cedars.fbx";
        const string RootName = "ForestArena";

        // Base colours before grading for the forest haze.
        static readonly (string name, Color c)[] Colors =
        {
            ("Ember", Color.white), ("Earth", new Color(0.46f, 0.36f, 0.25f)), ("EarthDark", new Color(0.36f, 0.28f, 0.2f)), ("Grass", new Color(0.33f, 0.45f, 0.22f)),
            ("GrassDark", new Color(0.24f, 0.35f, 0.17f)), ("Moss", new Color(0.4f, 0.42f, 0.22f)), ("Wood", new Color(0.32f, 0.22f, 0.14f)),
            ("Rope", new Color(0.78f, 0.68f, 0.42f)), ("Paper", new Color(0.95f, 0.95f, 0.92f)), ("Stone", new Color(0.55f, 0.54f, 0.5f)),
            ("StoneDark", new Color(0.42f, 0.41f, 0.38f)), ("Bark", new Color(0.3f, 0.2f, 0.14f)), ("Cedar", new Color(0.14f, 0.27f, 0.16f)),
            ("CedarLight", new Color(0.2f, 0.34f, 0.18f)), ("Bamboo", new Color(0.48f, 0.6f, 0.3f)), ("BambooLeaf", new Color(0.36f, 0.52f, 0.24f)),
            ("Bush", new Color(0.22f, 0.38f, 0.18f)), ("Mountain", new Color(0.38f, 0.43f, 0.52f)), ("MountainFar", new Color(0.5f, 0.56f, 0.66f)),
            ("Snow", new Color(0.92f, 0.94f, 0.97f)), ("Vermilion", new Color(0.78f, 0.2f, 0.1f)), ("Black", new Color(0.08f, 0.07f, 0.07f)),
            ("BlueCloth", new Color(0.18f, 0.36f, 0.8f)), ("RedCloth", new Color(0.78f, 0.2f, 0.16f)),
        };

        // Batch entry point, same two importers as ArenaSceneBuilder.
        public static void BuildReview()
        {
            RoninImport.UseRoninInScene();
            UseForestInScene();
            ArenaBuild.BuildWindows();
        }

        static Material Surface(string key, Color baseColor)
        {
            bool bough = key == "Cedar" || key == "CedarLight";
            bool bark = key == "Bark" || key == "Wood";
            bool weathered = key == "Vermilion";              // stones get ArenaRL/Fieldstone from ForestSurfaces.Bind
            bool soil = key.StartsWith("Earth");
            var color = Color.Lerp(baseColor.grayscale * Color.white, baseColor, .55f);
            if (soil) color = new Color(.72f, .71f, .695f);
            if (bark) color = new Color(.76f, .765f, .78f);
            if (key == "Vermilion") color = new Color(1.37f, .68f, .58f);
            if (key.StartsWith("Stone")) color *= 1.45f;
            if (bough) color = key == "Cedar" ? new Color(.87f, .93f, 1f) : new Color(.81f, .79f, .65f);
            if (key == "Grass" || key == "GrassDark" || key == "Moss") color = new Color(.215f, .244f, .175f);
            if (key == "Ember") return ArenaDecor.Lit("Forest_Ember", new Color(1,.58f,.25f), .4f, new Color(3f,1.38f,.45f));
            color.a = 1;
            var m = ArenaDecor.Lit("Forest_" + key, color, key == "Snow" ? .3f : .105f);
            string map = bough ? "Bough" : bark || weathered ? "BarkGrain" : soil ? "Loam" : null;
            if (key.EndsWith("Cloth")) m.SetFloat("_Cull", 0);
            if (map != null) m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/ArenaRL/Art/Forest/{map}.tga"));
            if (bough)
            {
                m.shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ArenaRL/Art/Shaders/Cedar.shader");
                m.SetFloat("_AlphaClip", 1);
                m.SetFloat("_Cutoff", .39f);
                m.SetFloat("_Cull", 0);
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.DisableKeyword("_ALPHATEST_ON");
                EditorUtility.SetDirty(m);
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            return m;
        }

        static void ImportSettings()
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
            if (imp == null) throw new System.Exception("missing " + FbxPath);
            bool dirty = imp.materialImportMode != ModelImporterMaterialImportMode.None || !imp.bakeAxisConversion
                         || imp.importAnimation || imp.addCollider || imp.isReadable;
            imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.bakeAxisConversion = true; imp.importAnimation = false; imp.addCollider = false; imp.isReadable = false;
            imp.importCameras = false; imp.importLights = false;
            if (dirty) imp.SaveAndReimport();
        }

        static Scene OpenArena()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Arena.unity")) scene = EditorSceneManager.OpenScene("Assets/ArenaRL/Scenes/Arena.unity");
            return scene;
        }

        static GameObject Find(Scene s, string name) => s.GetRootGameObjects().FirstOrDefault(g => g.name == name);

        static void SetWallsVisible(Scene s, bool on)
        {
            var walls = Find(s, "Walls");
            if (walls == null) return;
            foreach (var r in walls.GetComponentsInChildren<MeshRenderer>(true)) { r.enabled = on; EditorUtility.SetDirty(r); }
        }

        // The importer and the full scenery builder share one grade. Touch only existing scene lights.
        internal static void ApplyPortraitLighting(Scene scene)
        {
            var root = Find(scene, RootName);
            var key = Find(scene, "Sun");
            if (!root || !key) return;
            var sun = key.GetComponent<Light>();
            var bounce = root.transform.Find("Sky bounce")?.GetComponent<Light>();
            var rim = root.transform.Find("Sunset rim")?.GetComponent<Light>();
            if (!sun || !bounce || !rim) return;
            bool linear = PlayerSettings.colorSpace == ColorSpace.Linear;
            RenderSetup.RefreshForest();
            ForestSurfaces.Bind(root);
            RenderSettings.fogColor = new Color(.275f, .434f, .468f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .011f;
            RenderSettings.ambientSkyColor = new Color(.72f, .825f, .915f);
            RenderSettings.ambientEquatorColor = new Color(.51f, .648f, .701f);
            RenderSettings.ambientGroundColor = new Color(.422f, .384f, .338f);
            sun.color = new Color(1f, .875f, .715f);
            sun.intensity = linear ? 2.71f : 1.34f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .80f;
            sun.transform.rotation = Quaternion.Euler(38, -134, 0);
            bounce.color = new Color(.692f, .86f, 1f);
            bounce.intensity = linear ? .74f : .48f;
            bounce.transform.rotation = Quaternion.Euler(38, 53, 0);
            rim.color = new Color(1f, .815f, .624f);
            rim.intensity = linear ? .73f : .41f;
            rim.transform.rotation = Quaternion.Euler(21, 163, 0);
            foreach (var light in new[] { sun, bounce, rim })
            {
                EditorUtility.SetDirty(light);
                EditorUtility.SetDirty(light.transform);
            }
        }

        /// Batch: -executeMethod ArenaRL.EditorTools.ForestScenery.UseForestInScene. Edits Arena.unity in place (D-021 rule).
        [MenuItem("ArenaRL/Scenery/Use forest clearing")]
        public static void UseForestInScene()
        {
            ImportSettings();
            var scene = OpenArena();
            SetWallsVisible(scene, false);

            var root = Find(scene, RootName);
            if (root != null) Object.DestroyImmediate(root);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            root = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            root.name = RootName;
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            int n = 0;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string key = r.name.Substring(r.name.LastIndexOf('_') + 1);
                var entry = Colors.FirstOrDefault(e => e.name == key);
                if (entry.name == null) { Debug.LogWarning("[ArenaRL] forest: no colour for " + r.name); continue; }
                r.sharedMaterial = Surface(key, entry.c);
                r.shadowCastingMode = key.StartsWith("Mountain") || key == "Snow" || key.StartsWith("Earth") || key.StartsWith("Grass") || key == "Moss"
                    ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
                n++;
            }
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;

            foreach (string title in new [] { "Sky bounce", "Sunset rim" })
            {
                var fill = new GameObject(title).AddComponent<Light>();
                fill.transform.SetParent(root.transform, false);
                fill.type = LightType.Directional;
                fill.shadows = LightShadows.None;
            }
            ApplyPortraitLighting(scene);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            var b = root.GetComponentsInChildren<Renderer>().Select(x => x.bounds).Aggregate((a, c) => { a.Encapsulate(c); return a; });
            var blue = root.GetComponentsInChildren<Renderer>().First(x => x.name.StartsWith("Torii_Blue")).bounds.center;
            Debug.Log($"[ArenaRL] forest clearing on: {n} renderers, bounds {b.center} size {b.size}, blue torii at {blue}");
        }
    }
}
