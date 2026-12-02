using System.Collections;
using System.IO;
using UnityEngine;

namespace ArenaRL
{
    /// Screenshot tool for checking the visuals without clicking: runs only with "-autoshot <folder>".
    /// ArenaRL.exe -autoshot shots -screen-width 1280 -screen-height 720 -screen-fullscreen 0
    /// Takes: menu, AI vs AI overview, third-person shots of wind-up / active / block / dodge / heavy / strafe / backwards,
    /// first-person, Player vs AI, then quits.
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
                    Application.runInBackground = true;           // keep running when the window loses focus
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
            bool heavyDone = false;
            while (Time.realtimeSinceStartup < until && (System.Array.IndexOf(done, false) >= 0 || !heavyDone))
            {
                for (int k = 0; k < 2; k++)
                {
                    var f = k == 0 ? match.fighterA : match.fighterB;
                    if (!heavyDone && f.State == CombatState.Windup && f.AttackIsHeavy && f.StateProgress > 0.7f)
                    {
                        rig.Side(k);
                        yield return null; yield return null;
                        heavyDone = true;
                        yield return Shot($"2_HeavyWindup_{(k == 0 ? "blue" : "red")}");
                        break;
                    }
                    int i = System.Array.IndexOf(want, f.State);
                    bool ready = i >= 0 && !done[i] && (f.State != CombatState.Windup || f.StateProgress > 0.6f);
                    if (!ready) continue;
                    rig.Side(k);
                    yield return null; yield return null;
                    done[i] = true;
                    yield return Shot($"2_{want[i]}_{(k == 0 ? "blue" : "red")}");
                    break;
                }
                yield return null;
            }

            // Random moves in every direction and throws many heavy attacks (1 in 5 of its combat choices): heavy wind-up and
            // swing, strafing and walking backwards (D-021 animation checks). Random is fighter A (blue).
            match.BeginSet(new GameSetup { mode = GameMode.AIvAI, aiA = BrainType.Random, aiB = BrainType.FSM, matches = 0, writeLogs = false });
            bool heavyActive = false, strafe = false, back = false;
            float strafeFor = 0f, backFor = 0f;                      // the legs turn over about 0.2 s, so wait until the move has lasted
            float until2 = Time.realtimeSinceStartup + 40f;
            while (Time.realtimeSinceStartup < until2 && !(heavyDone && heavyActive && strafe && back))
            {
                var f = match.fighterA;
                Vector3 lv = f.transform.InverseTransformDirection(f.Velocity);
                bool sideways = f.State == CombatState.Idle && Mathf.Abs(lv.x) > 2.5f && Mathf.Abs(lv.z) < 0.5f;
                bool backwards = f.State == CombatState.Idle && lv.z < -3f && Mathf.Abs(lv.x) < 0.5f;
                strafeFor = sideways ? strafeFor + Time.deltaTime : 0f;
                backFor = backwards ? backFor + Time.deltaTime : 0f;
                string name = null;
                if (!heavyDone && f.State == CombatState.Windup && f.AttackIsHeavy && f.StateProgress > 0.7f) { heavyDone = true; name = "2_HeavyWindup_blue"; }
                else if (!heavyActive && f.State == CombatState.Active && f.AttackIsHeavy) { heavyActive = true; name = "2_HeavyActive_blue"; }
                else if (!strafe && strafeFor > 0.25f) { strafe = true; name = "5_strafe_blue"; }
                else if (!back && backFor > 0.25f) { back = true; name = "5_backwards_blue"; }
                if (name != null)
                {
                    rig.Side(0);
                    yield return null; yield return null;
                    yield return Shot(name);
                }
                yield return null;
            }

            // Directional legs (D-021): blue is driven by a fixed move for a moment, seen from the side.
            foreach (var (mv, st, shot) in new[] { (Move.None, Strafe.Right, "5_strafe_blue"), (Move.Back, Strafe.None, "5_backwards_blue"), (Move.Forward, Strafe.Left, "5_diagonal_blue") })
            {
                match.BeginSet(new GameSetup { mode = GameMode.AIvAI, aiA = BrainType.Random, aiB = BrainType.Random, matches = 0, writeLogs = false });
                yield return null;
                match.fighterA.Brain = new HoldBrain(new FighterAction(mv, st, Turn.None, Combat.None));
                match.fighterB.Brain = new HoldBrain(FighterAction.Idle);
                rig.Side(0);
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot(shot);
            }

            rig.Follow(0, CameraView.FirstPerson);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("3_first_person");

            match.BeginSet(new GameSetup { mode = GameMode.PvAI, aiA = BrainType.FSM, matches = 0, writeLogs = false });
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Shot("4_player_vs_ai");
            Application.Quit();
        }

        /// Screenshot helper brain: always returns the same action.
        class HoldBrain : IFighterBrain
        {
            readonly FighterAction a;
            public HoldBrain(FighterAction a) { this.a = a; }
            public string Name => "Hold";
            public bool DecidesEveryStep => false;
            public void OnMatchStart(int seed) { }
            public FighterAction Decide(in FighterObservation o) => a;
        }

        IEnumerator Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return null; yield return null;
        }
    }
}
