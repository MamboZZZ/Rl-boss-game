using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ArenaRL.EditorTools
{
    /// Mountain-forest clearing in place of the colosseum (student's request 2026-12-05). Decoration only: the model has no
    /// colliders and nothing on the ArenaWall layer. The collision wall ring stays exactly as it was; only its renderers are
    /// switched off (the shimenawa rope in the model marks it). The colosseum root is set inactive, not deleted, so
    /// UseColosseumInScene switches back. Model: ArtSource/tools/forest_arena.py (ArtSource/ForestArena.blend).
    /// Colours are the model's (proposed) flat colours, read from the material names; fog and ambient are (proposed).
    public static class ForestScenery
    {
        public const string FbxPath = "Assets/ArenaRL/Art/Forest/ForestArena.fbx";
        const string RootName = "ForestArena";

        // Same values as COLORS in forest_arena.py (keep the two in step).
        static readonly (string name, Color c)[] Colors =
        {
            ("Earth", new Color(0.46f, 0.36f, 0.25f)), ("EarthDark", new Color(0.36f, 0.28f, 0.2f)), ("Grass", new Color(0.33f, 0.45f, 0.22f)),
            ("GrassDark", new Color(0.24f, 0.35f, 0.17f)), ("Moss", new Color(0.4f, 0.42f, 0.22f)), ("Wood", new Color(0.32f, 0.22f, 0.14f)),
            ("Rope", new Color(0.78f, 0.68f, 0.42f)), ("Paper", new Color(0.95f, 0.95f, 0.92f)), ("Stone", new Color(0.55f, 0.54f, 0.5f)),
            ("StoneDark", new Color(0.42f, 0.41f, 0.38f)), ("Bark", new Color(0.3f, 0.2f, 0.14f)), ("Cedar", new Color(0.14f, 0.27f, 0.16f)),
            ("CedarLight", new Color(0.2f, 0.34f, 0.18f)), ("Bamboo", new Color(0.48f, 0.6f, 0.3f)), ("BambooLeaf", new Color(0.36f, 0.52f, 0.24f)),
            ("Bush", new Color(0.22f, 0.38f, 0.18f)), ("Mountain", new Color(0.38f, 0.43f, 0.52f)), ("MountainFar", new Color(0.5f, 0.56f, 0.66f)),
            ("Snow", new Color(0.92f, 0.94f, 0.97f)), ("Vermilion", new Color(0.78f, 0.2f, 0.1f)), ("Black", new Color(0.08f, 0.07f, 0.07f)),
            ("BlueCloth", new Color(0.18f, 0.36f, 0.8f)), ("RedCloth", new Color(0.78f, 0.2f, 0.16f)),
        };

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

        /// Batch: -executeMethod ArenaRL.EditorTools.ForestScenery.UseForestInScene. Edits Arena.unity in place (D-021 rule).
        [MenuItem("ArenaRL/Scenery/Use forest clearing")]
        public static void UseForestInScene()
        {
            ImportSettings();
            var scene = OpenArena();
            var col = Find(scene, "Colosseum");
            if (col != null) col.SetActive(false);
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
                r.sharedMaterial = ArenaDecor.Lit("Forest_" + key, entry.c, key == "Snow" ? 0.3f : 0.05f);
                r.shadowCastingMode = key.StartsWith("Mountain") || key == "Snow" || key.StartsWith("Earth") || key.StartsWith("Grass") || key == "Moss"
                    ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
                n++;
            }
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;

            // Cool mountain haze instead of the colosseum's warm dust; starts nearer so the far peaks fade.
            RenderSettings.fogColor = new Color(0.62f, 0.68f, 0.72f);
            RenderSettings.fogStartDistance = 30f; RenderSettings.fogEndDistance = 230f;
            RenderSettings.ambientEquatorColor = new Color(0.44f, 0.47f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.23f, 0.17f);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            var b = root.GetComponentsInChildren<Renderer>().Select(x => x.bounds).Aggregate((a, c) => { a.Encapsulate(c); return a; });
            var blue = root.GetComponentsInChildren<Renderer>().First(x => x.name.StartsWith("Torii_Blue")).bounds.center;
            Debug.Log($"[ArenaRL] forest clearing on: {n} renderers, bounds {b.center} size {b.size}, blue torii at {blue}");
        }

        /// Back to the colosseum look of D-017 (the colosseum objects were only switched off).
        [MenuItem("ArenaRL/Scenery/Use colosseum")]
        public static void UseColosseumInScene()
        {
            var scene = OpenArena();
            var col = Find(scene, "Colosseum");
            if (col != null) col.SetActive(true);
            var root = Find(scene, RootName);
            if (root != null) Object.DestroyImmediate(root);
            SetWallsVisible(scene, true);
            RenderSettings.fogColor = new Color(0.62f, 0.53f, 0.5f);
            RenderSettings.fogStartDistance = 45f; RenderSettings.fogEndDistance = 170f;
            RenderSettings.ambientEquatorColor = new Color(0.46f, 0.41f, 0.37f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.21f, 0.19f);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[ArenaRL] colosseum on");
        }
    }
}
