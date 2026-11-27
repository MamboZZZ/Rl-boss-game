using UnityEditor;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// Menu "ArenaRL > Build Windows Player": the build used for headless evaluation and (later) training.
    public static class ArenaBuild
    {
        [MenuItem("ArenaRL/Build Windows Player")]
        public static void BuildWindows()
        {
            var o = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/ArenaRL/Scenes/Arena.unity" },
                locationPathName = "Builds/Arena/ArenaRL.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var r = BuildPipeline.BuildPlayer(o);
            Debug.Log($"[ArenaRL] Build {r.summary.result}, errors {r.summary.totalErrors}, {r.summary.outputPath}");
        }
    }
}
