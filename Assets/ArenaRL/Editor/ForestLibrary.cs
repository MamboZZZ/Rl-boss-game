using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    // Shared mesh instances under a single view-only root. The FBX is a library:
    // no new persistent transforms are inserted into the simulation scene.
    internal static class ForestLibrary
    {
        const string Root = "Assets/ArenaRL/";
        const string Dir = Root + "Art/Forest/Woodland/";
        const string Model = Dir + "Woodland.fbx";

        static Texture2D Texture(string name, bool srgb=false, bool normal=false, bool alpha=false)
        {
            var path=Dir+name;
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) throw new InvalidOperationException(path);
            var kind = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType!=kind || (!normal && ti.sRGBTexture!=srgb) || ti.anisoLevel!=8 ||
                ti.textureCompression!=TextureImporterCompression.CompressedHQ || ti.filterMode!=FilterMode.Trilinear ||
                (alpha && !ti.mipMapsPreserveCoverage))
            {
                ti.textureType=kind;
                if (!normal) ti.sRGBTexture=srgb;
                ti.textureCompression=TextureImporterCompression.CompressedHQ;
                ti.anisoLevel=8;
                ti.filterMode=FilterMode.Trilinear;
                if (alpha)
                {
                    ti.alphaIsTransparency=true;
                    ti.mipMapsPreserveCoverage=true;
                    ti.alphaTestReferenceValue=.49f;
                }
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material Surface(string label)
        {
            bool leaf=label=="Brake";
            var path=Root+"Materials/Forest_"+label+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m=new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m,path);
            }
            m.enableInstancing=true;
            m.SetColor("_BaseColor", leaf ? new Color(.92f,1,.91f) : Color.white);
            m.SetTexture("_BaseMap",Texture(label+(leaf ? "_Color.png" : "_Color.jpg"),true,false,leaf));
            m.SetTexture("_BumpMap",Texture(label+"_Normal.jpg",false,true));
            m.SetFloat("_BumpScale",leaf ? .58f : .93f);
            m.EnableKeyword("_NORMALMAP");
            SetSurface(m,label);
            if (leaf)
            {
                m.SetFloat("_Cull",0);
                m.SetFloat("_AlphaClip",1);
                m.SetFloat("_Cutoff",.49f);
                m.SetOverrideTag("RenderType","TransparentCutout");
                m.EnableKeyword("_ALPHATEST_ON");
                m.renderQueue=(int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        internal static void SetSurface(Material material,string name)
        {
            var mask=Texture(name+"_Surface.png");
            material.SetTexture("_MetallicGlossMap",mask);
            material.SetTexture("_OcclusionMap",mask);
            material.SetFloat("_Smoothness",.85f);
            material.SetFloat("_OcclusionStrength",.83f);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.EnableKeyword("_OCCLUSIONMAP");
        }

        internal static void Assign(CameraRig rig)
        {
            var importer=(ModelImporter)AssetImporter.GetAtPath(Model);
            if (importer.materialImportMode!=ModelImporterMaterialImportMode.None ||
                !importer.bakeAxisConversion || importer.importAnimation)
            {
                importer.materialImportMode=ModelImporterMaterialImportMode.None;
                importer.bakeAxisConversion=true;
                importer.importAnimation=false;
                importer.importLights=false;
                importer.importCameras=false;
                importer.SaveAndReimport();
            }
            var shapes=AssetDatabase.LoadAssetAtPath<GameObject>(Model).GetComponentsInChildren<MeshFilter>(true)
                .OrderBy(m=>m.sharedMesh.name).ToArray();
            var names=new[] { "Brake","Boulder","Trunk","Stump" };
            var mats=names.ToDictionary(k=>k,Surface);
            if (shapes.Length!=12 || shapes.Any(m=>m.sharedMesh.subMeshCount!=1))
                throw new InvalidOperationException("Unexpected woodland geometry");
            foreach (var f in shapes)
            {
                var bounds = f.GetComponent<Renderer>().bounds;
                var span = Mathf.Max(bounds.size.x,bounds.size.z);
                Debug.Log($"[Woodland] {f.sharedMesh.name} raw {f.sharedMesh.bounds.size:F4}, scale {f.transform.lossyScale:F2}, span {span:F3}");
            }
            rig.forestShapes=shapes;
            rig.forestSurfaces=shapes.Select(m=>mats[names.Single(n=>m.sharedMesh.name.StartsWith(n))]).ToArray();
            EditorUtility.SetDirty(rig);
        }
    }
}
