using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// Textured effects (D-032): import settings for the textures made by ArtSource/tools/vfx_textures.py, one Sprites/Default
    /// material per texture (tint > 1 = blooms, as the old FxGlow), and the links on ArenaEffects and every FighterView.
    /// Edits Arena.unity in place (D-021 rule). View only: ArenaEffects is off in batch mode. Tints are (proposed).
    public static class VfxSetup
    {
        const string Dir = "Assets/ArenaRL/Art/VFX";

        static Texture2D Tex(string name)
        {
            string path = $"{Dir}/{name}.png";
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            if (imp == null) throw new System.Exception("missing " + path);
            if (!imp.alphaIsTransparency || imp.wrapMode != TextureWrapMode.Clamp || imp.textureCompression != TextureImporterCompression.Uncompressed)
            {
                imp.textureType = TextureImporterType.Default; imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp;
                imp.mipmapEnabled = true; imp.textureCompression = TextureImporterCompression.Uncompressed;   // small; avoids banding
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// Batch: -executeMethod ArenaRL.EditorTools.VfxSetup.UseTexturedFx
        [MenuItem("ArenaRL/Effects/Use textured effects")]
        public static void UseTexturedFx()
        {
            var hot = new Color(1.8f, 1.8f, 1.8f, 1f);
            var star = ArenaDecor.Fx("Fx_Star", Tex("fx_star"), new Color(2.2f, 2.2f, 2.2f, 1f));
            var spark = ArenaDecor.Fx("Fx_Spark", Tex("fx_spark"), new Color(3.2f, 3.2f, 3.2f, 1f));
            spark.shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ArenaRL/Art/Shaders/ForgeSpark.shader");
            EditorUtility.SetDirty(spark);
            var ring = ArenaDecor.Fx("Fx_Ring", Tex("fx_ring"), hot);
            var slash = ArenaDecor.Fx("Fx_Slash", Tex("fx_slash"), new Color(2.2f, 2.2f, 2.2f, 1f));
            var shard = ArenaDecor.Fx("Fx_Shard", Tex("fx_shard"), hot);
            var puff = ArenaDecor.Fx("Fx_Puff", Tex("fx_puff"), Color.white);        // dust must not bloom
            puff.shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ArenaRL/Art/Shaders/Loam.shader");
            EditorUtility.SetDirty(puff);
            var leaf = ArenaDecor.Fx("Fx_Leaf", Tex("fx_leaf"), Color.white);
            leaf.shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ArenaRL/Art/Shaders/LeafFall.shader");
            EditorUtility.SetDirty(leaf);
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Arena.unity")) scene = EditorSceneManager.OpenScene("Assets/ArenaRL/Scenes/Arena.unity");
            var fx = Object.FindObjectsByType<ArenaEffects>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var e in fx)
            {
                e.starMaterial = star; e.sparkMaterial = spark; e.ringMaterial = ring;
                e.puffMaterial = puff; e.shardMaterial = shard; e.leafMaterial = leaf;
                EditorUtility.SetDirty(e);
            }
            var views = Object.FindObjectsByType<FighterView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var v in views) { v.slashMaterial = slash; EditorUtility.SetDirty(v); }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[ArenaRL] textured effects on: {fx.Length} ArenaEffects, {views.Length} FighterViews");
        }

        /// D-034: painted sword smear (two eroding layers on ArenaRL/FxErode) and the 4x2 hit flipbook. Tints (proposed).
        /// Batch: -executeMethod ArenaRL.EditorTools.VfxSetup.UseSmearAndFlipbook
        [MenuItem("ArenaRL/Effects/Use smear and hit flipbook")]
        public static void UseSmearAndFlipbook()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ArenaRL/Art/Shaders/ArenaFxErode.shader");
            Material Erode(string name, Texture2D tex, Color tint, float src, float dst, float soft)
            {
                string path = $"Assets/ArenaRL/Materials/{name}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
                m.shader = shader; m.SetTexture("_MainTex", tex); m.SetColor("_Color", tint);
                m.SetFloat("_SrcBlend", src); m.SetFloat("_DstBlend", dst); m.SetFloat("_Soft", soft);
                m.renderQueue = 3000; EditorUtility.SetDirty(m); return m;
            }
            var body = Erode("Fx_SmearBody", Tex("fx_smear_body"), new Color(1.3f, 1.3f, 1.3f, 0.85f), 5f, 10f, 0.12f);   // alpha blend
            var core = Erode("Fx_SmearCore", Tex("fx_smear_core"), new Color(2.6f, 2.6f, 2.6f, 1f), 1f, 1f, 0.08f);     // additive, blooms
            var hit = ArenaDecor.Fx("Fx_HitSheet", Tex("fx_hit_sheet"), new Color(2.2f, 2.2f, 2.2f, 1f));
            AssetDatabase.SaveAssets();
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Arena.unity")) scene = EditorSceneManager.OpenScene("Assets/ArenaRL/Scenes/Arena.unity");
            var fx = Object.FindObjectsByType<ArenaEffects>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var e in fx) { e.hitSheetMaterial = hit; EditorUtility.SetDirty(e); }
            var views = Object.FindObjectsByType<FighterView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var v in views) { v.smearBodyMaterial = body; v.smearCoreMaterial = core; EditorUtility.SetDirty(v); }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[ArenaRL] smear and hit flipbook on: {fx.Length} ArenaEffects, {views.Length} FighterViews");
        }

        /// Back to the fixed streak, tip trail and static star (before D-034).
        [MenuItem("ArenaRL/Effects/Use fixed streak (no smear)")]
        public static void UseFixedStreak()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Arena.unity")) scene = EditorSceneManager.OpenScene("Assets/ArenaRL/Scenes/Arena.unity");
            foreach (var e in Object.FindObjectsByType<ArenaEffects>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { e.hitSheetMaterial = null; EditorUtility.SetDirty(e); }
            foreach (var v in Object.FindObjectsByType<FighterView>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { v.smearBodyMaterial = v.smearCoreMaterial = null; EditorUtility.SetDirty(v); }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// Back to the soft dots and the plain slash streak.
        [MenuItem("ArenaRL/Effects/Use plain effects")]
        public static void UsePlainFx()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Arena.unity")) scene = EditorSceneManager.OpenScene("Assets/ArenaRL/Scenes/Arena.unity");
            foreach (var e in Object.FindObjectsByType<ArenaEffects>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                e.starMaterial = e.sparkMaterial = e.ringMaterial = e.puffMaterial = e.shardMaterial = e.leafMaterial = null;
                EditorUtility.SetDirty(e);
            }
            foreach (var v in Object.FindObjectsByType<FighterView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            { v.slashMaterial = null; EditorUtility.SetDirty(v); }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
