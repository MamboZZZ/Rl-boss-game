using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// Art budget report (view only): triangles, imported (render) vertices, submeshes and bones of each art model.
    /// Render vertices are what the GPU transforms: UV seams, hard edges and material borders split vertices [Polycount wiki].
    /// Batch: -executeMethod ArenaRL.EditorTools.ArtStats.Report  (writes Logs/art_stats.txt)
    public static class ArtStats
    {
        static readonly string[] Models = {
            "Assets/ArenaRL/Art/Samurai/Samurai.fbx", "Assets/ArenaRL/Art/Katana/KnightKatana.fbx",
            "Assets/ArenaRL/Art/Forest/ForestArena.fbx" };

        [MenuItem("ArenaRL/Art/Report art budget")]
        public static void Report()
        {
            var sb = new StringBuilder("model,mesh,triangles,render_vertices,mesh_vertices_ratio,submeshes,bones,skinned\n");
            foreach (var path in Models)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) { sb.AppendLine($"{path},MISSING"); continue; }
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                    if (m == null) continue;
                    int tris = 0; for (int i = 0; i < m.subMeshCount; i++) tris += (int)m.GetIndexCount(i) / 3;
                    int bones = r is SkinnedMeshRenderer sk ? sk.bones.Length : 0;
                    sb.AppendLine($"{System.IO.Path.GetFileName(path)},{m.name},{tris},{m.vertexCount},{(float)m.vertexCount / Mathf.Max(1, tris):0.00},{m.subMeshCount},{bones},{r is SkinnedMeshRenderer}");
                }
            }
            System.IO.File.WriteAllText("Logs/art_stats.txt", sb.ToString());
            Debug.Log("[ArenaRL] art stats\n" + sb);
        }
    }
}
