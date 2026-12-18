using System.IO;
using System.Linq;
using ArenaRL.View;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ArenaRL.EditorTools
{
    /// Creates the URP assets (D-017) from code: pipeline asset, renderer (Forward+, SSAO) and the post-processing profile.
    /// Rendering only matters for people watching; headless training and evaluation do not render.
    public static class RenderSetup
    {
        const string Dir = "Assets/ArenaRL/Rendering";
        const string UrpPackage = "Packages/com.unity.render-pipelines.universal";

        static void ConfigureFeatures(UniversalRendererData renderer)
        {
            AddFeatureOnce<ScreenSpaceAmbientOcclusion>(renderer, "SSAO");
            var ao = renderer.rendererFeatures.OfType<ScreenSpaceAmbientOcclusion>().First();
            var so = new SerializedObject(ao);
            var settings = so.FindProperty("m_Settings");
            settings.FindPropertyRelative("Intensity").floatValue = 2.15f;
            settings.FindPropertyRelative("Radius").floatValue = .119f;
            settings.FindPropertyRelative("DirectLightingStrength").floatValue = .43f;
            settings.FindPropertyRelative("Falloff").floatValue = 28f;
            settings.FindPropertyRelative("Downsample").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ArenaRL/Art/Shaders/ForestAir.shader");
            if (!shader || ShaderUtil.ShaderHasError(shader))
                throw new System.InvalidOperationException("Invalid forest air shader");
            AddFeatureOnce<ForestAir>(renderer, "Forest atmosphere");
            var air = renderer.rendererFeatures.OfType<ForestAir>().First();
            so = new SerializedObject(air);
            so.FindProperty("airShader").objectReferenceValue = shader;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(ao);
            EditorUtility.SetDirty(air);
            EditorUtility.SetDirty(renderer);
        }

        static void ConfigureShadows(UniversalRenderPipelineAsset asset)
        {
            // Full resolution preserves the lip contour and avoids blurred wet reflections.
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("m_OpaqueDownsampling").intValue = (int)Downsampling.None;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            asset.shadowDistance = 46f;
            asset.shadowCascadeCount = 4;
            asset.cascade4Split = new Vector3(.136f,.32f,.612f);
            asset.mainLightShadowmapResolution = 4096;
            asset.shadowDepthBias = .56f;
            asset.shadowNormalBias = .47f;
            EditorUtility.SetDirty(asset);
        }

        internal static void RefreshForest()
        {
            ConfigureFeatures(AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Dir + "/ArenaRenderer.asset"));
            ConfigureShadows(AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Dir + "/ArenaURP.asset"));
            EnsureProfile();
            AssetDatabase.SaveAssets();
        }

        public static UniversalRenderPipelineAsset EnsurePipeline()
        {
            Directory.CreateDirectory(Dir);
            AssetDatabase.Refresh();

            var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Dir + "/ArenaRenderer.asset");
            if (rd == null)
            {
                rd = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rd, Dir + "/ArenaRenderer.asset");
            }
            if (rd.postProcessData == null)
                rd.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(UrpPackage + "/Runtime/Data/PostProcessData.asset");
            rd.renderingMode = RenderingMode.ForwardPlus;          // no per-object light limit (torches + effects)
            ConfigureFeatures(rd);
            EditorUtility.SetDirty(rd);

            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Dir + "/ArenaURP.asset");
            if (asset == null)
            {
                asset = UniversalRenderPipelineAsset.Create(rd);
                AssetDatabase.CreateAsset(asset, Dir + "/ArenaURP.asset");
            }
            asset.supportsHDR = true;
            asset.msaaSampleCount = 4;
            ConfigureShadows(asset);
            var so = new SerializedObject(asset);
            SetBool(so, "m_SoftShadowsSupported", true);
            SetBool(so, "m_AdditionalLightShadowsSupported", false);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);

            GraphicsSettings.defaultRenderPipeline = asset;
            for (int i = 0; i < QualitySettings.names.Length; i++)     // every quality level uses the same asset
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            AssetDatabase.SaveAssets();
            return asset;
        }

        /// Post-processing: bloom (glowing swords, flames, sparks), ACES tonemapping, a little contrast and a vignette.
        /// Values are (proposed) looks, not research parameters.
        public static VolumeProfile EnsureProfile()
        {
            string path = Dir + "/ArenaPost.asset";
            var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (p == null) { p = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p, path); }

            var bloom = Get<Bloom>(p);
            bloom.threshold.Override(.94f); bloom.intensity.Override(.42f); bloom.scatter.Override(.73f);
            var tone = Get<Tonemapping>(p);
            tone.mode.Override(TonemappingMode.ACES);
            var color = Get<ColorAdjustments>(p);
            color.postExposure.Override(PlayerSettings.colorSpace == ColorSpace.Linear ? .08f : .02f); color.contrast.Override(4f); color.saturation.Override(-6f);
            var vig = Get<Vignette>(p);
            vig.intensity.Override(.23f); vig.smoothness.Override(0.45f);
            EditorUtility.SetDirty(p);
            AssetDatabase.SaveAssets();
            return p;
        }

        static T Get<T>(VolumeProfile p) where T : VolumeComponent
        {
            if (p.TryGet<T>(out var c)) return c;
            c = p.Add<T>(true);
            c.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(c, p);
            return c;
        }

        static void AddFeatureOnce<T>(ScriptableRendererData rd, string name) where T : ScriptableRendererFeature
        {
            if (rd.rendererFeatures.Exists(f => f is T)) return;
            var feat = ScriptableObject.CreateInstance<T>();
            feat.name = name;
            AssetDatabase.AddObjectToAsset(feat, rd);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feat, out _, out long localId);
            // Same as the renderer inspector does: the feature list and its id map must stay in step.
            var so = new SerializedObject(rd);
            var list = so.FindProperty("m_RendererFeatures");
            var map = so.FindProperty("m_RendererFeatureMap");
            list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feat;
            map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetBool(SerializedObject so, string prop, bool v)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.boolValue = v;
            else Debug.LogWarning("[ArenaRL] URP asset has no property " + prop);
        }
    }
}
