using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ArenaRL
{
    // One rendering camera in the arena. No values here enter GameSetup, the
    // observation vector, replay inputs, simulation clock or ML-Agents settings.
    [Serializable]
    internal struct Picture
    {
        public int resolution, shadows, air, reflection, occlusion, plants, wind, glow, lens;
        public int antialias, textures, reach, contact, skin, pelt;
        public static Picture Preset(int quality) => new Picture {
            resolution = quality == 2 ? 1 : 0,
            shadows = quality, air = quality, reflection = quality == 2 ? 1 : 0,
            occlusion = quality == 0 ? 0 : 1, plants = quality, wind = 1,
            glow = 1, lens = quality == 0 ? 0 : 1,
            antialias = quality == 0 ? 1 : 2, textures = quality == 0 ? 0 : 1,
            reach = quality, contact = quality, skin = quality, pelt = quality == 0 ? 0 : 1
        };
        public int PresetIndex
        {
            get
            {
                for (int i=0; i<3; i++) if (Equals(Preset(i))) return i;
                return -1;
            }
        }
        public bool Valid => (uint)resolution < 3 && (uint)shadows < 3 && (uint)air < 3 &&
            (uint)reflection < 2 && (uint)occlusion < 2 && (uint)plants < 3 &&
            (uint)wind < 2 && (uint)glow < 2 && (uint)lens < 2 && (uint)antialias < 3 && (uint)textures < 2 &&
            (uint)reach < 3 && (uint)contact < 3 && (uint)skin < 3 && (uint)pelt < 2;
    }

    internal sealed class ArenaPresentation : IDisposable
    {
        const string Key = "Arena.Picture.v2";
        const string LegacyKey = "Arena.Picture.v1";
        internal static Picture Current { get; private set; } = Picture.Preset(2);
        readonly UniversalRenderPipelineAsset urp;
        readonly ScriptableRendererFeature ambient;
        readonly int originalResolution, originalSamples, originalMipLimit;
        readonly float originalShadowDistance;
        readonly float originalScale;
        readonly bool originalAmbient;
        readonly GameObject root;
        readonly Mesh groundCover;
        readonly Bloom bloom;
        readonly bool review;
        readonly float initialFog;

        internal ArenaPresentation(Material verge, ScriptableRendererFeature ambientShadows, MeshFilter[] shapes, Material[] surfaces)
        {
            urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            originalMipLimit = QualitySettings.globalTextureMipmapLimit;
            if (urp)
            {
                originalShadowDistance = urp.shadowDistance;
                originalSamples = urp.msaaSampleCount;
                originalResolution = urp.mainLightShadowmapResolution;
                originalScale = urp.renderScale;
            }
            ambient = ambientShadows;
            originalAmbient = ambient && ambient.isActive;
            initialFog = RenderSettings.fogDensity;
            review = Array.Exists(Environment.GetCommandLineArgs(), x =>
                x == "-reviewStills" || x == "-motionReview" || x == "-autoshot");
            root = new GameObject("Clearing / presentation");
            var volume = root.AddComponent<Volume>();
            volume.priority = 100;
            volume.isGlobal = true;
            bloom = volume.profile.Add<Bloom>(false);
            var grade = volume.profile.Add<ColorAdjustments>(false);
            grade.contrast.Override(8f);
            grade.saturation.Override(-3f);
            grade.postExposure.Override(.16f);
            var vignette = volume.profile.Add<Vignette>(false);
            vignette.intensity.Override(.205f);
            vignette.smoothness.Override(.42f);
            if (verge && GameObject.Find("ForestArena"))
            {
                groundCover = new ForestGrowth().Plant(verge,root.transform);
                root.AddComponent<WoodlandBorder>().Create(shapes,surfaces);
                for (int i=0; i<8; i++)
                {
                    float a = (i+.5f)*Mathf.PI/4;
                    var lamp = new GameObject("Lantern / amber").AddComponent<Light>();
                    lamp.transform.SetParent(root.transform,false);
                    lamp.transform.position = new Vector3(Mathf.Cos(a)*10.2f,1.23f,Mathf.Sin(a)*10.2f);
                    lamp.type = LightType.Point;
                    lamp.color = new Color(1f,.61f,.258f);
                    lamp.intensity = 3.1f;
                    lamp.range = 4.94f;
                    lamp.shadows = LightShadows.None;
                }
            }
            var start = Picture.Preset(2);
            if (!review && (PlayerPrefs.HasKey(Key) || PlayerPrefs.HasKey(LegacyKey)))
            {
                try
                {
                    bool migrate = !PlayerPrefs.HasKey(Key);
                    var saved = JsonUtility.FromJson<Picture>(PlayerPrefs.GetString(migrate ? LegacyKey : Key));
                    if (migrate)
                    {
                        saved.antialias = 2;
                        saved.textures = saved.pelt = 1;
                        saved.reach = saved.contact = saved.skin = 2;
                    }
                    if (saved.Valid) start = saved;
                }
                catch (ArgumentException) { Debug.LogWarning("Invalid picture preferences. Using Cinematic."); }
            }
            Apply(start);
            if (groundCover && QualitySettings.realtimeReflectionProbes)
            {
                // One capture at load. Exclude the two first-person bodies, near weapons,
                // invisible colliders, HUD and FX. A change in pose never schedules a capture.
                var capture = new GameObject("Forest light / fixed environment");
                capture.transform.SetParent(root.transform,false);
                capture.transform.position = new Vector3(0,1.8f,0);
                var probe = capture.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Realtime;
                probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
                probe.size = new Vector3(34,12,34);
                probe.resolution = 256;
                probe.intensity = 1.16f;
                probe.hdr = true;
                probe.nearClipPlane = 1.6f;
                probe.farClipPlane = 52;
                probe.shadowDistance = 32;
                probe.cullingMask = 1 << 0;
                probe.RenderProbe();
            }
        }

        internal void Apply(Picture value)
        {
            if (!value.Valid) return;
            Current = value;
            if (urp)
            {
                int samples = 1 << value.antialias;
                if (urp.msaaSampleCount != samples) urp.msaaSampleCount = samples;
                urp.shadowDistance = value.reach == 0 ? 22 : value.reach == 1 ? 34 : 46;
                urp.renderScale = value.resolution == 0 ? 1f : value.resolution == 1 ? 1.15f : 1.33f;
                urp.mainLightShadowmapResolution = 1024 << value.shadows;
            }
            int mipLimit = 1 - value.textures;
            if (QualitySettings.globalTextureMipmapLimit != mipLimit) QualitySettings.globalTextureMipmapLimit = mipLimit;
            if (ambient && ambient.isActive != (value.occlusion != 0)) ambient.SetActive(value.occlusion != 0);
            Shader.SetGlobalFloat("_ForestContact",value.contact);
            Shader.SetGlobalFloat("_RoninSkin",value.skin);
            Shader.SetGlobalFloat("_RoninPelt",value.pelt);
            RenderSettings.fogDensity = value.air == 0 ? .026f : initialFog;
            bloom.intensity.Override(value.glow == 0 ? 0 : .32f);
            Shader.SetGlobalFloat("_ForestDensity",value.plants == 0 ? .17f : value.plants == 1 ? .61f : 1f);
            Shader.SetGlobalFloat("_ForestWind",value.wind);
            Shader.SetGlobalFloat("_ForestSteps",value.air == 2 ? 36f : 16f);
        }

        internal void Save()
        {
            if (review) return;
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(Current));
            PlayerPrefs.Save();
        }

        public void Dispose()
        {
            if (urp)
            {
                urp.mainLightShadowmapResolution = originalResolution;
                urp.renderScale = originalScale;
                urp.msaaSampleCount = originalSamples;
                urp.shadowDistance = originalShadowDistance;
            }
            if (QualitySettings.globalTextureMipmapLimit != originalMipLimit) QualitySettings.globalTextureMipmapLimit = originalMipLimit;
            if (ambient) ambient.SetActive(originalAmbient);
            Shader.SetGlobalFloat("_ForestContact",2f);
            Shader.SetGlobalFloat("_RoninSkin",2f);
            Shader.SetGlobalFloat("_RoninPelt",1f);
            RenderSettings.fogDensity = initialFog;
            if (root) Object.Destroy(root);
            if (groundCover) Object.Destroy(groundCover);
            Current = Picture.Preset(2);
            Shader.SetGlobalFloat("_ForestDensity",1f);
            Shader.SetGlobalFloat("_ForestWind",1f);
            Shader.SetGlobalFloat("_ForestSteps",36f);
        }
    }
}
