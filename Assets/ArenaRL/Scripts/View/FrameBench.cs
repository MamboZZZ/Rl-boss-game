using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEngine;

namespace ArenaRL
{
    /// Frame-time benchmark for art changes (view only): runs only with "-framebench <csv> [-benchSeconds 30]".
    /// ArenaRL.exe -framebench bench.csv -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
    /// AI vs AI (FSM vs BT-WR, logs off), third-person follow camera, vsync off, no frame cap. After 3 s of warm-up it
    /// records every frame's time and the render counters, then appends one summary row (p50/p95/p99 ms, mean draw
    /// calls, SetPass calls, triangles) to the csv and quits. Same machine for every comparison (CLAUDE.md).
    public class FrameBench : MonoBehaviour
    {
        string path; float seconds = 30f; string label = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            var a = System.Environment.GetCommandLineArgs();
            string p = null, lab = ""; float s = 30f;
            for (int i = 0; i < a.Length - 1; i++)
            {
                if (a[i] == "-framebench") p = Path.GetFullPath(a[i + 1]);
                if (a[i] == "-benchSeconds") float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out s);
                if (a[i] == "-benchLabel") lab = a[i + 1];
            }
            if (p == null) return;
            Application.runInBackground = true;
            var fb = new GameObject("FrameBench").AddComponent<FrameBench>();
            fb.path = p; fb.seconds = s; fb.label = lab;
        }

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            var match = FindAnyObjectByType<MatchManager>();
            var rig = FindAnyObjectByType<CameraRig>();
            match.BeginSet(new GameSetup { mode = GameMode.AIvAI, aiA = BrainType.FSM, aiB = BrainType.BTWR, matches = 0, writeLogs = false });
            rig.Follow(0, CameraView.ThirdPerson);
            using var draw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var setp = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            using var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            using var cpuMain = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Main Thread Frame Time");   // ns, work only (not the wait for the display)
            using var cpuRend = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Render Thread Frame Time");
            using var gpu = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GPU Frame Time");
            yield return new WaitForSecondsRealtime(3f);
            var ms = new List<float>(); var cm = new List<float>(); var cr = new List<float>(); var gm = new List<float>(); double dc = 0, sp = 0, tr = 0; int n = 0;
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                ms.Add(Time.unscaledDeltaTime * 1000f);
                dc += draw.LastValue; sp += setp.LastValue; tr += tris.LastValue; n++;
                cm.Add(cpuMain.LastValue * 1e-6f); cr.Add(cpuRend.LastValue * 1e-6f); gm.Add(gpu.LastValue * 1e-6f);
            }
            ms.Sort(); cm.Sort(); cr.Sort(); gm.Sort();
            float Q(List<float> l, float q) => l[Mathf.Clamp(Mathf.CeilToInt(q * l.Count) - 1, 0, l.Count - 1)];   // nearest-rank percentile
            float P(float q) => Q(ms, q);
            bool head = !File.Exists(path);
            using (var w = new StreamWriter(path, true))
            {
                if (head) w.WriteLine("label,width,height,frames,p50_ms,p95_ms,p99_ms,mean_fps,cpu_main_p50_ms,cpu_main_p99_ms,cpu_render_p50_ms,cpu_render_p99_ms,gpu_p50_ms,gpu_p99_ms,draw_calls,setpass_calls,triangles,gpu,cpu");
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                w.WriteLine(string.Join(",", label, Screen.width, Screen.height, ms.Count, P(0.5f).ToString("0.00", ci), P(0.95f).ToString("0.00", ci),
                    P(0.99f).ToString("0.00", ci), (1000f / ms.Average()).ToString("0", ci), Q(cm, .5f).ToString("0.00", ci), Q(cm, .99f).ToString("0.00", ci),
                    Q(cr, .5f).ToString("0.00", ci), Q(cr, .99f).ToString("0.00", ci), Q(gm, .5f).ToString("0.00", ci), Q(gm, .99f).ToString("0.00", ci), (dc / n).ToString("0", ci), (sp / n).ToString("0", ci),
                    (tr / n).ToString("0", ci), SystemInfo.graphicsDeviceName.Replace(",", " "), SystemInfo.processorType.Replace(",", " ")));
            }
            Application.Quit();
        }
    }
}
