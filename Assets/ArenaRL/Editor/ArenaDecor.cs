using System.IO;
using UnityEditor;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// Material and texture helpers for the view (scene builder, forest clearing, effects). The colosseum generator that
    /// used to live here (D-017) was removed on 2026-12-14 with the colosseum; it remains in the git history.
    /// All colours are (proposed) looks.
    public static class ArenaDecor
    {
        const string Root = "Assets/ArenaRL";
        const string GenDir = Root + "/Generated";

        public static Material Lit(string name, Color c, float smooth = 0.15f, Color? emission = null, float metallic = 0f)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            if (m.shader != shader) m.shader = shader;
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// Transparent material that uses vertex colours (Sprites/Default): telegraph, trails, particles. tint > 1 feeds bloom.
        public static Material Fx(string name, Texture2D tex, Color tint)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var shader = Shader.Find("Sprites/Default");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            if (m.shader != shader) m.shader = shader;
            m.mainTexture = tex;
            m.SetColor("_Color", tint);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// A soft round dot (white, alpha falls off to the edge) for sparks and trails.
        public static Texture2D SoftDot()
        {
            string path = $"{GenDir}/SoftDot.png";
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(GenDir);
                const int N = 64;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f)) / (N / 2f);
                        float a = Mathf.Clamp01(1f - d); a *= a;
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp; imp.mipmapEnabled = false;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
