using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    // Import the same way both from a clean checkout and from the existing arena.
    internal static class ForestSurfaces
    {
        const string Root = "Assets/ArenaRL/";
        const string Soil = "forest_ground_04";
        const string Moss = "brown_mud_leaves_01";
        const string Bark = "bark_brown_02";

        static Texture2D Load(string slug, string channel)
        {
            string path = Root + "Art/Forest/Ground/" + slug + "_" + channel + ".jpg";
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) throw new InvalidOperationException("Missing clearing map " + path);
            var kind = channel == "nor_gl" ? TextureImporterType.NormalMap : TextureImporterType.Default;
            bool color = channel == "Diffuse";
            if (ti.textureType != kind || (kind == TextureImporterType.Default && ti.sRGBTexture != color) ||
                ti.anisoLevel != 16 || ti.textureCompression != TextureImporterCompression.CompressedHQ ||
                ti.wrapMode != TextureWrapMode.Repeat || ti.filterMode != FilterMode.Trilinear)
            {
                ti.textureType = kind;
                if (kind == TextureImporterType.Default) ti.sRGBTexture = color;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.anisoLevel = 16;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.filterMode = FilterMode.Trilinear;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        internal static void Bind(GameObject forest)
        {
            var floor = AssetDatabase.LoadAssetAtPath<Shader>(Root + "Art/Shaders/ForestFloor.shader");
            if (!floor || ShaderUtil.ShaderHasError(floor)) throw new InvalidOperationException("Invalid clearing shader");
            var growth = AssetDatabase.LoadAssetAtPath<Shader>(Root + "Art/Shaders/ForestGrowth.shader");
            if (!growth || ShaderUtil.ShaderHasError(growth))
                throw new InvalidOperationException("Invalid ground cover shader");
            string path = Root + "Materials/Forest_Growth.mat";
            var cover = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!cover) { cover = new Material(growth); AssetDatabase.CreateAsset(cover,path); }
            else if (cover.shader != growth) { cover.shader = growth; EditorUtility.SetDirty(cover); }

            var renderer = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRendererData>(
                Root + "Rendering/ArenaRenderer.asset");
            var ao = renderer.rendererFeatures.OfType<UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion>().First();
            foreach (var rig in forest.scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<CameraRig>(true)))
            {
                rig.forestMargin = cover;
                ForestLibrary.Assign(rig);
                rig.ambientShadows = ao;
                EditorUtility.SetDirty(rig);
            }
            var stone = Load(Soil,"Diffuse");
            var gravel = Load(Soil,"nor_gl");
            var grit = Load(Soil,"arm");
            var loam = Load(Moss,"Diffuse");
            var leaves = Load(Moss,"nor_gl");
            var damp = Load(Moss,"arm");
            var bark = Load(Bark,"Diffuse");
            var grain = Load(Bark,"nor_gl");
            var twist = AssetDatabase.LoadAssetAtPath<Shader>(Root+"Art/Shaders/BoundStraw.shader");
            if (!twist || ShaderUtil.ShaderHasError(twist)) throw new InvalidOperationException("Invalid cord shader");
            var cloth = AssetDatabase.LoadAssetAtPath<Shader>(Root+"Art/Shaders/ShrineBanner.shader");
            if (!cloth || ShaderUtil.ShaderHasError(cloth)) throw new InvalidOperationException("Invalid banner shader");
            var rock = AssetDatabase.LoadAssetAtPath<Shader>(Root+"Art/Shaders/Fieldstone.shader");
            if (!rock || ShaderUtil.ShaderHasError(rock)) throw new InvalidOperationException("Invalid stone shader");
            var materials = forest.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
                .Where(m => m && m.name.StartsWith("Forest_")).Distinct();
            foreach (var mat in materials)
            {
                switch (mat.name)
                {
                    case "Forest_Earth":
                    case "Forest_EarthDark":
                    case "Forest_Grass":
                    case "Forest_GrassDark":
                    case "Forest_Moss":
                        mat.shader = floor;
                        mat.SetColor("_BaseColor",Color.white);
                        mat.SetTexture("_BaseMap",stone);
                        mat.SetTexture("_BumpMap",gravel);
                        mat.SetTexture("_StoneARM",grit);
                        mat.SetTexture("_Loam",loam);
                        mat.SetTexture("_LoamNormal",leaves);
                        mat.SetTexture("_LoamARM",damp);
                        break;
                    case "Forest_Bark":
                    case "Forest_Wood":
                        mat.SetTexture("_BaseMap",bark);
                        mat.SetTextureScale("_BaseMap",mat.name == "Forest_Bark" ? new Vector2(2,2.25f) : Vector2.one);
                        mat.SetColor("_BaseColor",new Color(.82f,.78f,.75f));
                        mat.SetTexture("_BumpMap",grain);
                        mat.SetFloat("_BumpScale",.94f);
                        ForestLibrary.SetSurface(mat,"Bark");
                        mat.EnableKeyword("_NORMALMAP");
                        break;
                    case "Forest_BlueCloth":
                    case "Forest_RedCloth":
                        mat.shader=cloth;
                        mat.SetColor("_BaseColor",mat.name=="Forest_BlueCloth" ?
                            new Color(.13f,.24f,.464f) : new Color(.544f,.128f,.081f));
                        break;
                    case "Forest_Stone":
                    case "Forest_StoneDark":
                        mat.shader=rock;
                        mat.SetTexture("_BaseMap",null);
                        break;
                    case "Forest_Rope":
                        mat.shader=twist;
                        break;
                    case "Forest_Ember":
                        mat.SetColor("_EmissionColor",new Color(7.1f,2.55f,.51f));
                        break;
                    default: continue;
                }
                EditorUtility.SetDirty(mat);
            }
        }
    }
}
