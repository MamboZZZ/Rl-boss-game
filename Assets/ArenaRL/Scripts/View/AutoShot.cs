using System.Collections;
using System.IO;
using UnityEngine;

namespace ArenaRL
{
    /// Screenshot tool for checking the visuals without clicking: runs only with "-autoshot <folder>".
    /// ArenaRL.exe -autoshot shots -screen-width 1280 -screen-height 720 -screen-fullscreen 0
    /// Takes: menu, AI vs AI overview, third-person shots of wind-up / active / block / dodge, first-person, PvP split, then quits.
    public class AutoShot : MonoBehaviour
    {
        string folder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-autoshot")
                {
                    var go = new GameObject("AutoShot");
                    go.AddComponent<AutoShot>().folder = Path.GetFullPath(args[i + 1]);
                }
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            var match = FindAnyObjectByType<MatchManager>();
            var rig = FindAnyObjectByType<CameraRig>();
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("0_menu");

            match.BeginSet(new GameSetup { mode = GameMode.AIvAI, aiA = BrainType.FSM, aiB = BrainType.BTWR, matches = 0, writeLogs = false });
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("1_overview");

            rig.Follow(0, CameraView.ThirdPerson);
            var want = new[] { CombatState.Windup, CombatState.Active, CombatState.Blocking, CombatState.Dodging };
            var done = new bool[want.Length];
            float until = Time.realtimeSinceStartup + 40f;
            while (Time.realtimeSinceStartup < until && System.Array.IndexOf(done, false) >= 0)
            {
                for (int k = 0; k < 2; k++)
                {
                    var f = k == 0 ? match.fighterA : match.fighterB;
                    int i = System.Array.IndexOf(want, f.State);
                    bool ready = i >= 0 && !done[i] && (f.State != CombatState.Windup || f.StateProgress > 0.6f);
                    if (!ready) continue;
                    rig.Follow(k == 0 ? 1 : 0, CameraView.ThirdPerson);      // look at fighter k from behind its opponent
                    yield return null; yield return null;
                    done[i] = true;
                    yield return Shot($"2_{want[i]}_{(k == 0 ? "blue" : "red")}");
                    break;
                }
                yield return null;
            }

            rig.Follow(0, CameraView.FirstPerson);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("3_first_person");

            match.BeginSet(new GameSetup { mode = GameMode.PvP, matches = 0, writeLogs = false });
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("4_pvp_split");
            Application.Quit();
        }

        IEnumerator Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return null; yield return null;
        }
    }
}
