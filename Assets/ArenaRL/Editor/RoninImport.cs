using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// The ronin skin: an original character built in Blender on the samurai's rig (SamuraiRig, UAL skeleton) with the same
    /// 17 clips, exported by ArtSource/tools/ronin_export.py. The body is one skinned mesh with one colour per material
    /// (the gi is "Armor_Gi", so it takes the team colour); the face is a drawn texture on a thin overlay, shown by
    /// Ronin_Face.mat (ArenaToon with _BaseMap and an alpha cut-out). Human play only; the game rules do not change.
    public static class RoninImport
    {
        public const string Dir = "Assets/ArenaRL/Art/Ronin";
        public const string RoninPath = Dir + "/Ronin.fbx";
        public const string FaceTexPath = Dir + "/Ronin_Face.png";
        public const string FaceMatPath = Dir + "/Ronin_Face.mat";
        const string ToonPath = "Assets/ArenaRL/Art/Shaders/ArenaToon.shader";
        static readonly string[] Looping = { "Idle_swordRight", "Walking", "Run_swordRight", "Katana_Hold", "Jump" };

        /// Same rig and clips as the samurai, so its measured phase times and bone names apply unchanged.
        public static void AssignRonin(FighterView view)
        {
            KnightImport.AssignSamurai(view);
            view.knightModel = AssetDatabase.LoadAssetAtPath<GameObject>(RoninPath);
            view.knightClips = AssetDatabase.LoadAllAssetsAtPath(RoninPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview")).ToArray();
        }

        /// Batch: -executeMethod ArenaRL.EditorTools.RoninImport.UseRoninInScene. Same in-place rule as the knight (D-021):
        /// only the FighterView fields of Arena.unity change.
        [MenuItem("ArenaRL/Knight/Use ronin in open scene")]
        public static void UseRoninInScene()
        {
            Setup();
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Arena.unity"))
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/ArenaRL/Scenes/Arena.unity");
            var views = Object.FindObjectsByType<FighterView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var v in views) { AssignRonin(v); EditorUtility.SetDirty(v); }
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log($"[ArenaRL] ronin assigned to {views.Length} fighters");
        }

        [MenuItem("ArenaRL/Knight/Apply ronin import settings")]
        public static void Setup()
        {
            // face texture: drawn features on a transparent background; alpha is the cut-out mask
            var ti = (TextureImporter)AssetImporter.GetAtPath(FaceTexPath);
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }

            var mat = AssetDatabase.LoadAssetAtPath<Material>(FaceMatPath);
            if (mat == null)
            {
                mat = new Material(AssetDatabase.LoadAssetAtPath<Shader>(ToonPath)) { name = "Ronin_Face" };
                AssetDatabase.CreateAsset(mat, FaceMatPath);
            }
            mat.shader = AssetDatabase.LoadAssetAtPath<Shader>(ToonPath);
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(FaceTexPath));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_ToonAlphaClip", 0.5f);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();

            var mi = (ModelImporter)AssetImporter.GetAtPath(RoninPath);
            if (mi == null) { Debug.LogError("[ArenaRL] " + RoninPath + " not found"); return; }
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.preserveHierarchy = true;
            mi.isReadable = true;                                       // katana tip from its vertices
            mi.importAnimation = true;
            mi.importCameras = false; mi.importLights = false;
            mi.resampleCurves = false;                                  // keep the 30 fps keys as baked
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "KN_FaceTex"), mat);
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                string n = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
                c.name = n;
                c.loopTime = Looping.Contains(n);
                c.lockRootPositionXZ = false;
            }
            mi.clipAnimations = clips;
            mi.SaveAndReimport();
        }
    }
}
