using System.Diagnostics;
using System.IO;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace ArenaRL.EditorTools
{
    /// After every player build: writes build_info.txt next to the exe. Line 1 = the git commit, with "+dirty" when tracked
    /// files had uncommitted changes; line 2 = build time. MatchLogger copies line 1 into each run's run.json.
    public class BuildInfoWriter : IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            string dir = Path.GetDirectoryName(report.summary.outputPath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            string commit = Git("rev-parse --short HEAD");
            if (commit != "" && Git("status --porcelain --untracked-files=no") != "") commit += "+dirty";
            File.WriteAllText(Path.Combine(dir, "build_info.txt"),
                (commit == "" ? "unknown" : commit) + "\n" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n");
        }

        static string Git(string args)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo("git", args)
                { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
                string o = p.StandardOutput.ReadToEnd().Trim();
                p.WaitForExit(5000);
                return p.ExitCode == 0 ? o : "";
            }
            catch (System.Exception) { return ""; }
        }
    }
}
