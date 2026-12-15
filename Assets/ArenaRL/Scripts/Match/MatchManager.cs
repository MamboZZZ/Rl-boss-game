using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ArenaRL
{
    public enum BrainType { Player, Random, FSM, BT, BTWR, RLSelfPlay, RL50 }

    /// Runs matches: spawns, steps both fighters in a fixed order, detects the result, logs, restarts.
    /// Ways in:
    ///   headless / command line: -brainA FSM -brainB BTWR -matches 400 -seed 0 -runId eval_fsm_btwr -timeScale 20 (no menu)
    ///   replay check (D-038):    -replayCheck <runId>  re-runs every logged match of a run and compares it with matches.csv
    ///   interactive: the menu (ArenaUI) calls BeginSet(setup) or BeginReplay(folder, row).
    public class MatchManager : MonoBehaviour
    {
        public ArenaConfig config;
        public Fighter fighterA, fighterB;
        public MatchLogger logger;

        [Header("Who plays (used when the menu is off)")]
        public BrainType brainA = BrainType.Player;
        public BrainType brainB = BrainType.BTWR;
        public BtWrWeights btwrWeights = new BtWrWeights();

        [Header("Run")]
        [Tooltip("Show the menu when playing interactively. Off = start at once with brainA/brainB (quick Editor tests).")]
        public bool useMenu = true;
        public string runId = "manual";
        public int seed = 0;
        [Tooltip("0 = keep playing forever. Matches come in pairs: 2k and 2k+1 share a spawn with sides swapped.")]
        public int matchesToRun = 0;
        public float timeScale = 1f;
        [Tooltip("Seconds between matches when a human is playing.")]
        public float restartDelay = 2f;

        [Header("Hit stop: menu modes only, never headless (D-021, proposed)")]
        [Tooltip("Physics steps the match pauses after a hit, so the impact reads ([118], [119]). [119] reports 7 / about 10 frames at 60 fps (0.12 / 0.17 s) for light / heavy hits in one fighting game.")]
        public int hitStopLightSteps = 6;
        public int hitStopHeavySteps = 8;
        public int hitStopBlockedSteps = 3;

        [Header("Spawning (proposed)")]
        [Range(0.1f, 0.9f)] public float spawnRadiusFraction = 0.6f;
        public float minSpawnSeparation = 3f;

        public int MatchIndex { get; private set; }
        public int Step { get; private set; }
        public int MaxSteps => config.Steps(config.matchSeconds);
        public bool Running { get; private set; }
        public bool InMenu { get; private set; }
        public bool SetOver { get; private set; }
        public int WinsA { get; private set; }
        public int WinsB { get; private set; }
        public int Draws { get; private set; }
        public GameSetup Setup { get; private set; }
        public string LastResult { get; private set; } = "";
        /// "A", "B" or "draw" for the last finished match, and whether it ended on time.
        public string LastWinner { get; private set; } = "";
        public bool LastByTimeout { get; private set; }
        public string BrainNameA => brA?.Name ?? brainA.ToString();
        public string BrainNameB => brB?.Name ?? brainB.ToString();
        public bool HumanPlaying => brainA == BrainType.Player || brainB == BrainType.Player;

        /// D-038: the UI shows a summary after each menu match and calls NextMatch() instead of the timed restart.
        public bool HoldBetweenMatches { get; set; }
        public bool AwaitingNext { get; private set; }
        /// The log folder of the current (or last) menu set, for "watch replay".
        public string LastLogFolder { get; private set; }

        // ---------- replay (D-038) ----------
        /// True while a replay jumps by re-running steps without drawing; view effects and sounds ignore hits then.
        public static bool Seeking { get; private set; }
        public bool IsReplay { get; private set; }
        public bool ReplayDone { get; private set; }
        /// After a replay ends: does the re-run match the logged result (HP of both sides and match length)?
        public bool? ReplayMatchesLog { get; private set; }
        public string ReplayWarning { get; private set; } = "";
        public string ReplayFolder { get; private set; }
        public ReplayFile.MatchRow ReplayRow { get; private set; }

        /// Raised when a set starts from the menu, so the cameras can follow the right fighters.
        public event Action<GameSetup> SetStarted;

        IFighterBrain brA, brB;
        bool swapped, fromMenu, logging;
        Vector3 spawnA, spawnB;
        float restartAt = -1f;
        int hitStopLeft;
        string replayCheckRun;
        readonly List<ReplayFile.Input> recA = new List<ReplayFile.Input>(), recB = new List<ReplayFile.Input>();

        /// True while a hit stop holds the match (view feel only; the steps themselves are unchanged).
        public bool InHitStop => hitStopLeft > 0;

        void Awake()
        {
            bool cmdRun = ReadCommandLine();
            if (cmdRun || Application.isBatchMode) useMenu = false;
            Time.timeScale = timeScale;
        }

        void Start()
        {
            fighterA.Opponent = fighterB; fighterB.Opponent = fighterA;
            fighterA.HitLanded += (t, d, blocked) => OnHit(fighterA, blocked);
            fighterB.HitLanded += (t, d, blocked) => OnHit(fighterB, blocked);
            if (replayCheckRun != null) { ReplayCheck(replayCheckRun); Finish(); return; }
            if (useMenu) { ShowMenu(); return; }

            // Headless / Editor quick test: same as the evaluation protocol.
            brA = MakeBrain(brainA, btwrWeights); brB = MakeBrain(brainB, btwrWeights);
            logging = logger != null;
            if (logging)
            {
                logger.Open(runId); ReplayFile.WriteHeader(logger.LogFolder, brainA, brainB, btwrWeights, config);
                logger.WriteRunInfo("headless", brainA, brainB, seed, matchesToRun);
            }
            StartMatch();
        }

        // ---------- interactive sets (menu) ----------

        public void ShowMenu()
        {
            Running = false; SetOver = false; InMenu = true; restartAt = -1f; AwaitingNext = false;
            IsReplay = false; ReplayDone = false;
            CloseLog();
            fighterA.ResetFighter(new Vector3(-2.5f, 0f, 0f), 90f);   // facing each other, as a backdrop
            fighterB.ResetFighter(new Vector3(2.5f, 0f, 0f), -90f);
        }

        public void BeginSet(GameSetup s)
        {
            Setup = s;
            IsReplay = false; ReplayDone = false;
            switch (s.mode)
            {
                case GameMode.PvAI:
                    brainA = s.playerSide == 0 ? BrainType.Player : s.aiA;
                    brainB = s.playerSide == 0 ? s.aiA : BrainType.Player;
                    break;
                default: brainA = s.aiA; brainB = s.aiB; break;
            }
            brA = MakeBrain(brainA, btwrWeights); brB = MakeBrain(brainB, btwrWeights);

            seed = Environment.TickCount & 0x7fff;     // a new spawn set each time; logged in matches.csv
            runId = $"{s.RunPrefix}_{DateTime.Now:yyyyMMdd_HHmmss}";
            matchesToRun = s.matches;
            MatchIndex = 0; WinsA = WinsB = Draws = 0; LastResult = ""; LastWinner = "";
            fromMenu = true; InMenu = false; SetOver = false; restartAt = -1f; AwaitingNext = false;
            CloseLog();
            logging = s.writeLogs && logger != null;
            LastLogFolder = null;
            if (logging)
            {
                logger.Open(runId); LastLogFolder = logger.LogFolder;
                ReplayFile.WriteHeader(logger.LogFolder, brainA, brainB, btwrWeights, config);
                logger.WriteRunInfo(s.RunPrefix, brainA, brainB, seed, matchesToRun);
            }
            SetStarted?.Invoke(s);
            StartMatch();
        }

        public void RestartSet() { if (Setup != null) BeginSet(Setup); }

        /// Starts the next match of a set after the summary (HoldBetweenMatches).
        public void NextMatch()
        {
            if (!AwaitingNext) return;
            AwaitingNext = false;
            StartMatch();
        }

        public PlayerBrain PlayerBrainOf(int side) => (side == 0 ? brA : brB) as PlayerBrain;

        IFighterBrain MakeBrain(BrainType t, BtWrWeights w)
        {
            switch (t)
            {
                case BrainType.Player: return new PlayerBrain(KeyMap.Solo, "Player");
                case BrainType.Random: return new RandomBrain();
                case BrainType.FSM: return new FsmBrain(config);
                case BrainType.BT: return new BtWrBrain(config, w, randomized: false);
                case BrainType.BTWR: return new BtWrBrain(config, w, randomized: true);
                default: throw new NotSupportedException(t + " needs a trained model (not available yet).");
            }
        }

        // ---------- replay (D-038) ----------

        /// Sets up a replay of one logged match. Returns false (with a reason) when it cannot be replayed.
        public bool PrepareReplay(string folder, ReplayFile.MatchRow row, out string error)
        {
            error = "";
            var h = ReplayFile.ReadHeader(folder, row, out bool guessed);
            if (!Enum.TryParse(h.brainA, out BrainType ta) || !Enum.TryParse(h.brainB, out BrainType tb))
            { error = "Unknown brains in this run."; return false; }
            var w = string.IsNullOrEmpty(h.weights) ? btwrWeights : JsonUtility.FromJson<BtWrWeights>(h.weights);
            IFighterBrain Make(BrainType t, int side, string label)
            {
                if (t != BrainType.Player) return Brains.Available(t) ? MakeBrain(t, w) : null;
                var inputs = ReplayFile.ReadInputs(folder, row.Index, side);
                return inputs == null ? null : new ReplayBrain(label, inputs);
            }
            var a = Make(ta, 0, row["brain_a"]); var b = Make(tb, 1, row["brain_b"]);
            if (a == null || b == null) { error = "This match has no input recording for its human player (logged before replays existed)."; return false; }

            brainA = ta; brainB = tb; brA = a; brB = b;
            ReplayWarning = guessed ? "Logged before replays: brains guessed from names, current BT-WR weights used."
                          : h.config != JsonUtility.ToJson(config) ? "The rules have changed since this match was played." : "";
            ReplayFolder = folder; ReplayRow = row;
            seed = row.Int("seed"); MatchIndex = row.Index; matchesToRun = 0;
            IsReplay = true; ReplayDone = false; ReplayMatchesLog = null;
            fromMenu = true; InMenu = false; SetOver = false; AwaitingNext = false; restartAt = -1f;
            CloseLog();
            return true;
        }

        public bool BeginReplay(string folder, ReplayFile.MatchRow row, out string error)
        {
            if (!PrepareReplay(folder, row, out error)) return false;
            Setup = new GameSetup { mode = GameMode.AIvAI, writeLogs = false, matches = 1 };
            WinsA = WinsB = Draws = 0; LastResult = ""; LastWinner = "";
            SetStarted?.Invoke(Setup);
            StartMatch();
            return true;
        }

        /// Jumps the replay to a step by re-running the match (from the start when going back). One 60 s match is
        /// 3000 steps, which takes a fraction of a second.
        public void SeekTo(int target)
        {
            if (!IsReplay) return;
            target = Mathf.Clamp(target, 0, MaxSteps);
            Seeking = true;
            try
            {
                if (target < Step || !Running) { ReplayDone = false; ReplayMatchesLog = null; StartMatch(); }
                while (Running && Step < target) SimStep();
            }
            finally { Seeking = false; }
            hitStopLeft = 0;
        }

        /// Headless check: every match of a run is re-run and compared with its matches.csv row.
        void ReplayCheck(string run)
        {
            string folder = System.IO.Path.Combine(ReplayFile.Root, run);
            var rows = ReplayFile.Matches(folder);
            int ok = 0, bad = 0, skipped = 0;
            foreach (var row in rows)
            {
                if (!PrepareReplay(folder, row, out string err)) { skipped++; continue; }
                Seeking = true;
                StartMatch();
                while (Running) SimStep();
                Seeking = false;
                if (ReplayMatchesLog == true) ok++;
                else { bad++; Debug.Log($"[ArenaRL] replay mismatch: match {row.Index}"); }
            }
            Debug.Log($"[ArenaRL] Replay check '{run}': {ok} match the log, {bad} differ, {skipped} cannot be replayed.");
        }

        // ---------- one match ----------

        void StartMatch()
        {
            // Matches 2k and 2k+1 use the same spawn; the second one swaps sides (eval protocol: spawns × side swap).
            int spawnId = MatchIndex / 2;
            swapped = MatchIndex % 2 == 1;
            var rng = new System.Random(unchecked(seed * 100003 + spawnId));
            float r = config.arenaRadius * spawnRadiusFraction;
            Vector3 p1, p2;
            int tries = 0;
            do { p1 = RandomInCircle(rng, r); p2 = RandomInCircle(rng, r); }
            while (Vector3.Distance(p1, p2) < minSpawnSeparation && ++tries < 100);
            float yaw1 = (float)(rng.NextDouble() * 360.0), yaw2 = (float)(rng.NextDouble() * 360.0);

            spawnA = swapped ? p2 : p1; spawnB = swapped ? p1 : p2;
            fighterA.ResetFighter(spawnA, swapped ? yaw2 : yaw1);
            fighterB.ResetFighter(spawnB, swapped ? yaw1 : yaw2);
            fighterA.Brain = brA; fighterB.Brain = brB;
            brA.OnMatchStart(unchecked(seed * 7919 + MatchIndex * 2));
            brB.OnMatchStart(unchecked(seed * 7919 + MatchIndex * 2 + 1));
            Step = 0;
            hitStopLeft = 0;
            recA.Clear(); recB.Clear();
            Running = true;
        }

        static Vector3 RandomInCircle(System.Random rng, float radius)
        {
            double a = rng.NextDouble() * Math.PI * 2.0, d = Math.Sqrt(rng.NextDouble()) * radius;
            return new Vector3((float)(Math.Cos(a) * d), 0f, (float)(Math.Sin(a) * d));
        }

        void FixedUpdate()
        {
            if (!Running)
            {
                if (restartAt >= 0f && Time.realtimeSinceStartup >= restartAt) { restartAt = -1f; StartMatch(); }
                return;
            }

            // Hit stop pauses whole steps, so the match is the same step for step; only the wall-clock time is longer.
            if (hitStopLeft > 0) { hitStopLeft--; return; }
            SimStep();
        }

        void SimStep()
        {
            float dt = Time.fixedDeltaTime;
            float timeLeft = 1f - Step / (float)MaxSteps;
            bool decisionStep = Step % config.decisionPeriod == 0;

            // Both observe first, then both act: neither fighter sees the other's new action this step.
            // Bots and the RL agent see the opponent ReactionDelaySteps late (D-020, [9]); a human has their own reaction time.
            var obsA = fighterA.Observe(timeLeft, brA.DecidesEveryStep ? 0 : config.ReactionDelaySteps);
            var obsB = fighterB.Observe(timeLeft, brB.DecidesEveryStep ? 0 : config.ReactionDelaySteps);
            if (decisionStep || brA.DecidesEveryStep) fighterA.Decide(obsA);
            if (decisionStep || brB.DecidesEveryStep) fighterB.Decide(obsB);
            if (decisionStep && logging) logger.LogDecisionStep(this, fighterA, fighterB, obsA, obsB);
            if (logging)
            {
                if (brA is PlayerBrain) recA.Add(new ReplayFile.Input(fighterA.CurrentAction, fighterA.AimYaw));
                if (brB is PlayerBrain) recB.Add(new ReplayFile.Input(fighterB.CurrentAction, fighterB.AimYaw));
            }

            // D-039: the fighter that moves first alternates every step (a CharacterController stops at the other capsule, so a
            // fixed order favoured side A); hits are worked out for both before either is applied.
            if (Step % 2 == 0) { fighterA.Act(dt); fighterB.Act(dt); }
            else { fighterB.Act(dt); fighterA.Act(dt); }
            fighterA.ComputeHit(); fighterB.ComputeHit();
            fighterA.ApplyHit(); fighterB.ApplyHit();
            fighterA.ApplyReaction(); fighterB.ApplyReaction();
            fighterA.RecordSnapshot(); fighterB.RecordSnapshot();
            Step++;

            if (fighterA.IsDead || fighterB.IsDead || Step >= MaxSteps) EndMatch();
        }

        void OnHit(Fighter attacker, bool blocked)
        {
            if (!fromMenu || Application.isBatchMode || Seeking) return;   // headless runs, training and evaluation never pause
            int steps = blocked ? hitStopBlockedSteps : attacker.AttackIsHeavy ? hitStopHeavySteps : hitStopLightSteps;
            hitStopLeft = Mathf.Max(hitStopLeft, steps);
        }

        void EndMatch()
        {
            Running = false;
            LastByTimeout = !fighterA.IsDead && !fighterB.IsDead;
            string winner;
            if (fighterA.IsDead && fighterB.IsDead) winner = "draw";
            else if (fighterB.IsDead) winner = "A";
            else if (fighterA.IsDead) winner = "B";
            else    // timeout (D-019): more HP wins; equal HP is a draw. HP moves in steps of 2, so 0.5 is a safe margin.
                winner = fighterA.Hp > fighterB.Hp + 0.5f ? "A" : fighterB.Hp > fighterA.Hp + 0.5f ? "B" : "draw";
            LastWinner = winner;
            string who = winner == "A" ? BrainNameA : winner == "B" ? BrainNameB : "nobody";
            LastResult = winner == "draw" ? "Draw" : who + " wins";

            if (IsReplay)
            {
                var r = ReplayRow;
                ReplayMatchesLog = r != null && r["winner"] == winner && r.Int("steps") == Step &&
                                   Mathf.Abs(r.Float("hp_a") - fighterA.Hp) < 0.01f && Mathf.Abs(r.Float("hp_b") - fighterB.Hp) < 0.01f;
                ReplayDone = true;
                return;
            }

            if (winner == "A") WinsA++; else if (winner == "B") WinsB++; else Draws++;
            if (logging)
            {
                logger.LogMatch(this, winner, swapped, spawnA, spawnB, fighterA, fighterB);
                if (recA.Count > 0) ReplayFile.WriteInputs(logger.LogFolder, MatchIndex, 0, recA);
                if (recB.Count > 0) ReplayFile.WriteInputs(logger.LogFolder, MatchIndex, 1, recB);
            }

            MatchIndex++;
            // Menu sets are "best of N": stop once one side has more than half of N wins (headless runs always play all N).
            bool decided = fromMenu && matchesToRun > 0 && Mathf.Max(WinsA, WinsB) * 2 > matchesToRun;
            if (matchesToRun > 0 && (MatchIndex >= matchesToRun || decided))
            {
                if (fromMenu) { SetOver = true; CloseLog(); return; }
                Finish(); return;
            }
            if (fromMenu && HoldBetweenMatches) AwaitingNext = true;
            else if (HumanPlaying || fromMenu) restartAt = Time.realtimeSinceStartup + restartDelay;
            else StartMatch();
        }

        void CloseLog()
        {
            if (logger != null) logger.Close();
            logging = false;
        }

        void Finish()
        {
            CloseLog();
            Debug.Log($"[ArenaRL] Finished {MatchIndex} matches, run '{runId}'.");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// Returns true when any run argument was given (then the menu is skipped).
        bool ReadCommandLine()
        {
            bool any = false;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                string v = args[i + 1];
                switch (args[i])
                {
                    case "-brainA": Enum.TryParse(v, true, out brainA); any = true; break;
                    case "-brainB": Enum.TryParse(v, true, out brainB); any = true; break;
                    case "-matches": int.TryParse(v, out matchesToRun); any = true; break;
                    case "-seed": int.TryParse(v, out seed); any = true; break;
                    case "-runId": runId = v; any = true; break;
                    case "-timeScale": float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out timeScale); any = true; break;
                    case "-replayCheck": replayCheckRun = v; any = true; break;
                }
            }
            return any;
        }
    }
}
