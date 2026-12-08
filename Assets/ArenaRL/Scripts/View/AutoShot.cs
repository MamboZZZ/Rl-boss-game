using System.Collections;
using System.IO;
using UnityEngine;

namespace ArenaRL
{
    /// Screenshot tool for checking the visuals without clicking: runs only with "-autoshot <folder>".
    /// ArenaRL.exe -autoshot shots -screen-width 1280 -screen-height 720 -screen-fullscreen 0
    /// Takes: menu, AI vs AI overview, side shots of wind-up onset / wind-up / active / block / dodge / heavy / strafe /
    /// backwards, a guard break and a blocked hit, a follow camera at the wall, first-person, Player vs AI, then quits.
    /// Logs are off in every set it starts; the scripted brains below exist only in this tool.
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

        static string Side(int k) => k == 0 ? "blue" : "red";

        IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            var match = FindAnyObjectByType<MatchManager>();
            var rig = FindAnyObjectByType<CameraRig>();
            var views = new[] { match.fighterA.GetComponent<FighterView>(), match.fighterB.GetComponent<FighterView>() };
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("0_menu");

            match.BeginSet(new GameSetup { mode = GameMode.AIvAI, aiA = BrainType.FSM, aiB = BrainType.BTWR, matches = 0, writeLogs = false });
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("1_overview");

            rig.Follow(0, CameraView.ThirdPerson);
            var want = new[] { CombatState.Windup, CombatState.Active, CombatState.Blocking, CombatState.Dodging };
            var done = new bool[want.Length];
            float until = Time.realtimeSinceStartup + 40f;
            bool heavyDone = false, onsetDone = false;
            while (Time.realtimeSinceStartup < until && (System.Array.IndexOf(done, false) >= 0 || !heavyDone || !onsetDone))
            {
                for (int k = 0; k < 2; k++)
                {
                    var f = k == 0 ? match.fighterA : match.fighterB;
                    // Wind-up onset (review item 3): the glint at the sword tip on the first wind-up frames of a light attack.
                    if (!onsetDone && f.State == CombatState.Windup && !f.AttackIsHeavy && f.StateProgress < 0.2f)
                    {
                        rig.Side(k);
                        yield return null; yield return null;
                        onsetDone = true;
                        yield return Shot($"2_WindupOnset_{Side(k)}");
                        break;
                    }
                    if (!heavyDone && f.State == CombatState.Windup && f.AttackIsHeavy && f.StateProgress > 0.7f)
                    {
                        rig.Side(k);
                        yield return null; yield return null;
                        heavyDone = true;
                        yield return Shot($"2_HeavyWindup_{Side(k)}");
                        break;
                    }
                    int i = System.Array.IndexOf(want, f.State);
                    // Dodge: mid-roll (progress 0.3-0.7, proposed) with the flicker off, so the roll pose itself is visible.
                    bool ready = i >= 0 && !done[i]
                                 && (f.State != CombatState.Windup || f.StateProgress > 0.6f)
                                 && (f.State != CombatState.Dodging || (f.StateProgress > 0.3f && f.StateProgress < 0.7f));
                    if (!ready) continue;
                    bool dodge = f.State == CombatState.Dodging;
                    if (dodge) foreach (var v in views) if (v != null) v.dodgeFlicker = false;
                    rig.Side(k);
                    yield return null; yield return null;
                    done[i] = true;
                    yield return Shot($"2_{want[i]}_{Side(k)}");
                    if (dodge) foreach (var v in views) if (v != null) v.dodgeFlicker = true;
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

            // Hit feedback (review items 1 and 6): blue walks up to red, who holds block facing blue. A heavy goes through the
            // block, so red's armour must flash white (not the shield); a light attack is blocked, so only the shield flashes.
            yield return HitShot(match, rig, Combat.Heavy, "6_guardbreak_red");
            yield return new WaitForSecondsRealtime(0.15f);
            yield return Shot("8_stagger_red");                           // D-026: red's guard is broken
            yield return HitShot(match, rig, Combat.Attack, "6_blocked_red");

            // Combo N1-N4 (D-026): blue presses attack every decision next to an idle red; one shot per step, mid-cut.
            match.BeginSet(new GameSetup { mode = GameMode.AIvAI, aiA = BrainType.Random, aiB = BrainType.Random, matches = 0, writeLogs = false });
            yield return null;
            match.fighterA.Brain = new ScriptBrain(match.config, Combat.Attack, blocker: false, spam: true);
            match.fighterB.Brain = new HoldBrain(FighterAction.Idle);
            rig.Side(0);
            var comboDone = new bool[ArenaConfig.ComboSteps];
            float comboBy = Time.realtimeSinceStartup + 12f;
            while (System.Array.IndexOf(comboDone, false) >= 0 && Time.realtimeSinceStartup < comboBy)
            {
                var a = match.fighterA;
                if (a.State == CombatState.Active && !a.AttackIsHeavy && !comboDone[a.ComboStep] && a.StateProgress > 0.4f)
                { comboDone[a.ComboStep] = true; yield return Shot($"9_combo_N{a.ComboStep + 1}_blue"); }
                else yield return null;
            }
            if (System.Array.IndexOf(comboDone, false) >= 0) Debug.LogWarning("[ArenaRL] AutoShot: combo steps missing");

            // Quickstep (D-026): blue dashes left, then forward; shot at the low point.
            foreach (var (mv, st, shot) in new[] { (Move.None, Strafe.Left, "10_quickstep_left_blue"), (Move.Forward, Strafe.None, "10_quickstep_fwd_blue") })
            {
                match.BeginSet(new GameSetup { mode = GameMode.AIvAI, aiA = BrainType.Random, aiB = BrainType.Random, matches = 0, writeLogs = false });
                yield return null;
                match.fighterB.Brain = new HoldBrain(FighterAction.Idle);
                rig.Side(0);
                yield return new WaitForSecondsRealtime(0.4f);
                match.fighterA.Brain = new HoldBrain(new FighterAction(mv, st, Turn.None, Combat.Dodge));
                float stepBy = Time.realtimeSinceStartup + 4f;
                while (!(match.fighterA.State == CombatState.Dodging && match.fighterA.StateProgress > 0.55f) && Time.realtimeSinceStartup < stepBy)
                    yield return null;
                yield return Shot(shot);
            }

            // Follow camera at the wall (review item 4): blue walks backwards into the wall, then the AI follow camera looks
            // past blue at red. Every other point of the arena lies inward, so the unclamped camera would be behind the wall.
            match.BeginSet(new GameSetup { mode = GameMode.AIvAI, aiA = BrainType.Random, aiB = BrainType.Random, matches = 0, writeLogs = false });
            yield return null;
            match.fighterA.Brain = new HoldBrain(new FighterAction(Move.Back, Strafe.None, Turn.None, Combat.None));
            match.fighterB.Brain = new HoldBrain(FighterAction.Idle);
            float wallBy = Time.realtimeSinceStartup + 4f, nearWall = match.config.arenaRadius - 0.7f;
            while (Time.realtimeSinceStartup < wallBy && new Vector2(match.fighterA.transform.position.x, match.fighterA.transform.position.z).magnitude < nearWall)
                yield return null;
            match.fighterA.Brain = new HoldBrain(FighterAction.Idle);
            rig.Follow(0, CameraView.ThirdPerson);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("7_wall_follow_blue");

            // First-person after a fresh set (review item 7): FSM chases, so blue faces red instead of the wall.
            match.BeginSet(new GameSetup { mode = GameMode.AIvAI, aiA = BrainType.FSM, aiB = BrainType.BTWR, matches = 0, writeLogs = false });
            yield return null;
            rig.Follow(0, CameraView.FirstPerson);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("3_first_person");

            match.BeginSet(new GameSetup { mode = GameMode.PvAI, aiA = BrainType.FSM, matches = 0, writeLogs = false });
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Shot("4_player_vs_ai");

            // D-038: summary between matches, replay HUD, replay end card, replay browser.
            var ui = FindAnyObjectByType<ArenaUI>();
            match.BeginSet(new GameSetup { mode = GameMode.AIvAI, aiA = BrainType.FSM, aiB = BrainType.BTWR, matches = 3, writeLogs = true });
            float endBy = Time.realtimeSinceStartup + 90f;
            while (!match.AwaitingNext && Time.realtimeSinceStartup < endBy) yield return null;
            yield return new WaitForSecondsRealtime(ui.summaryDelay + 0.5f);
            yield return Shot("10_summary");
            string runFolder = match.LastLogFolder;
            var rows = runFolder != null ? ReplayFile.Matches(runFolder) : new System.Collections.Generic.List<ReplayFile.MatchRow>();
            if (rows.Count > 0 && match.BeginReplay(runFolder, rows[0], out string err))
            {
                rig.Follow(-1, CameraView.ThirdPerson);
                yield return new WaitForSecondsRealtime(2f);
                yield return Shot("11_replay_hud");
                match.SeekTo(int.MaxValue);
                yield return new WaitForSecondsRealtime(ui.summaryDelay + 0.5f);
                yield return Shot("12_replay_end");
                Debug.Log($"[ArenaRL] AutoShot replay check: {match.ReplayMatchesLog}");
            }
            else Debug.LogWarning("[ArenaRL] AutoShot: no replay");
            match.ShowMenu();
            ui.OpenReplays();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("13_replay_browser");
            Application.Quit();
        }

        /// Blue (scripted attacker with the given attack) against red (holds block, turns to face blue). Shoots red from
        /// the side on the frame blue's first hit lands. Gives up after 12 s.
        IEnumerator HitShot(MatchManager match, CameraRig rig, Combat attack, string name)
        {
            match.BeginSet(new GameSetup { mode = GameMode.AIvAI, aiA = BrainType.Random, aiB = BrainType.Random, matches = 0, writeLogs = false });
            yield return null;
            match.fighterA.Brain = new ScriptBrain(match.config, attack, blocker: false);
            match.fighterB.Brain = new ScriptBrain(match.config, Combat.None, blocker: true);
            rig.Side(1);
            bool hit = false;
            System.Action<Fighter, float, bool> onHit = (t, d, b) => hit = true;
            match.fighterA.HitLanded += onHit;
            float giveUp = Time.realtimeSinceStartup + 12f;
            while (!hit && Time.realtimeSinceStartup < giveUp) yield return null;
            match.fighterA.HitLanded -= onHit;
            if (hit) yield return Shot(name);
            else Debug.LogWarning("[ArenaRL] AutoShot: no hit for " + name);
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

        /// Screenshot helper brain: the attacker turns to the opponent, walks in and attacks once in range and ready;
        /// the blocker turns to the opponent and holds block.
        class ScriptBrain : IFighterBrain
        {
            readonly ArenaConfig cfg;
            readonly Combat attack;
            readonly bool blocker, spam;
            public ScriptBrain(ArenaConfig cfg, Combat attack, bool blocker, bool spam = false)
            { this.cfg = cfg; this.attack = attack; this.blocker = blocker; this.spam = spam; }
            public string Name => "Script";
            public bool DecidesEveryStep => false;
            public void OnMatchStart(int seed) { }
            public FighterAction Decide(in FighterObservation o)
            {
                var turn = BotUtil.TurnToward(o);
                if (blocker) return new FighterAction(Move.None, Strafe.None, turn, Combat.Block);
                bool close = o.distance <= cfg.attackRange * 0.8f;
                bool go = close && BotUtil.Facing(o, cfg) && (spam || (o.AttackReady && o.selfState == CombatState.Idle));
                return new FighterAction(close ? Move.None : Move.Forward, Strafe.None, turn, go ? attack : Combat.None);
            }
        }

        IEnumerator Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return null; yield return null;
        }
    }
}
