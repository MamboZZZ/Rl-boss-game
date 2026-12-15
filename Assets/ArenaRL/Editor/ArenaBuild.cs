using UnityEditor;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// Menu "ArenaRL > Build Windows Player": the build used for headless evaluation and (later) training.
    /// Batch: optional "-buildPath Builds/<folder>/ArenaRL.exe" builds elsewhere, so a running build is not overwritten.
    public static class ArenaBuild
    {
        [MenuItem("ArenaRL/Build Windows Player")]
        public static void BuildWindows()
        {
            string path = "Builds/Arena/ArenaRL.exe";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-buildPath") path = args[i + 1];
            var o = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/ArenaRL/Scenes/Arena.unity" },
                locationPathName = path,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var r = BuildPipeline.BuildPlayer(o);
            Debug.Log($"[ArenaRL] Build {r.summary.result}, errors {r.summary.totalErrors}, {r.summary.outputPath}");
        }
    }
}
