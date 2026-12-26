using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ArenaRL
{
    /// The scene stores these as numbers, so new ones go at the end. The last four are the scripted players (D-013).
    public enum BrainType { Player, Random, FSM, BT, BTWR, RLSelfPlay, RL50, Rush, TurtleCounter, HitAndRun, DodgeBait }

    /// Runs matches: spawns, steps both fighters in a fixed order, detects the result, logs, restarts.
    /// Ways in:
    ///   headless / command line: -brainA FSM -brainB BTWR -matches 400 -seed 0 -runId eval_fsm_btwr -timeScale 20 (no menu)
    ///   replay check (D-038):    -replayCheck <runId>  re-runs every logged match of a run and compares it with matches.csv
    ///   bot tuning (D-040):      -tuneEval <job.json>  plays many BT-WR weight sets, results in <job.json>.csv (tools/tuning)
    ///   training (D-014):        -train RL50 -arenas 8  started by mlagents-learn (see Rl50Training)
    ///   other rule values (RQ3): -rules <file.json>  for example {"attackWindup":0.3,"attackWindupSpread":0}, with any of the above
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
        string replayCheckRun, tuneJob, trainBoss;
        int trainArenas = 8, trainCheck;
        bool tuning;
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
            if (tuneJob != null) { TuneEval(tuneJob); Finish(); return; }
            if (trainBoss != null) { Train(); return; }
            if (useMenu) { ShowMenu(); return; }

            // Headless / Editor quick test: same as the evaluation protocol.
            SetBrains(MakeBrain(brainA, btwrWeights), MakeBrain(brainB, btwrWeights));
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
            SetBrains(MakeBrain(brainA, btwrWeights), MakeBrain(brainB, btwrWeights));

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
                case BrainType.Rush: return new RushBrain(config);
                case BrainType.TurtleCounter: return new TurtleCounterBrain(config);
                case BrainType.HitAndRun: return new HitAndRunBrain(config);
                case BrainType.DodgeBait: return new DodgeBaitBrain(config);
                default:
                    var model = RlBrain.Trained(t);
                    if (model == null)
                    {
                        Application.Quit(1);         // a headless run must stop here, not wait forever
                        throw new NotSupportedException(t + " needs a trained model in Resources/Models.");
                    }
                    return new RlBrain(Brains.Label(t), Unity.InferenceEngine.ModelLoader.Load(model), config);
            }
        }

        /// Replaces both brains; an RL brain holds native memory that must be given back.
        void SetBrains(IFighterBrain a, IFighterBrain b)
        {
            (brA as IDisposable)?.Dispose(); (brB as IDisposable)?.Dispose();
            brA = a; brB = b;
        }

        void OnDestroy() => SetBrains(null, null);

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

            brainA = ta; brainB = tb; SetBrains(a, b);
            string played = ReplayFile.RulesVersion(folder);
            ReplayWarning = guessed ? "Logged before replays: brains guessed from names, current BT-WR weights used."
                          : played != ArenaConfig.RulesVersion ? $"Played with {played}. This is {ArenaConfig.RulesVersion}, so the match can go differently."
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

        // ---------- tuning (D-040) ----------

        [Serializable]
        class TuneJob { public string brain = "BTWR"; public string[] opponents; public int seed, first, matches; public BtWrWeights[] sets; }

        /// Headless: plays every weight set of a job file against every opponent, as fast as the CPU allows and without logs.
        /// Same spawns, seeds and steps as a normal run. Writes one line per weight set and opponent to <job>.csv.
        void TuneEval(string path)
        {
            var job = JsonUtility.FromJson<TuneJob>(System.IO.File.ReadAllText(path));
            var inv = CultureInfo.InvariantCulture;
            var lines = new List<string> { "set,opponent,n,win,draw,loss,hp_diff,steps,a_light,a_heavy,a_dodge,a_hits,a_blocked,a_gb,a_dmg,b_light,b_heavy,b_dodge,b_hits,b_blocked,b_gb,b_dmg" };
            tuning = true; logging = false; seed = job.seed;
            for (int k = 0; k < job.sets.Length; k++)
                foreach (var opp in job.opponents)
                {
                    IFighterBrain Make(string name) => MakeBrain((BrainType)Enum.Parse(typeof(BrainType), name, true), job.sets[k]);
                    SetBrains(Make(job.brain), Make(opp));
                    int w = 0, d = 0, l = 0; double hp = 0, steps = 0; var t = new double[14];
                    for (int i = 0; i < job.matches; i++)
                    {
                        MatchIndex = job.first + i;
                        StartMatch();
                        while (Running) SimStep();
                        if (LastWinner == "A") w++; else if (LastWinner == "B") l++; else d++;
                        hp += (fighterA.Hp - fighterB.Hp) / config.maxHp; steps += Step;
                        int c = 0;
                        foreach (var f in new[] { fighterA, fighterB })
                        {
                            t[c++] += f.LightAttacks; t[c++] += f.HeavyAttacks; t[c++] += f.Dodges; t[c++] += f.HitsLanded;
                            t[c++] += f.HitsBlocked; t[c++] += f.GuardBreaks; t[c++] += f.DamageDealt;
                        }
                    }
                    double n = Math.Max(1, job.matches);
                    var cols = new List<string> { k.ToString(), opp, job.matches.ToString(), w.ToString(), d.ToString(), l.ToString(),
                                                  (hp / n).ToString("0.00000", inv), (steps / n).ToString("0.0", inv) };
                    foreach (var x in t) cols.Add((x / n).ToString("0.###", inv));
                    lines.Add(string.Join(",", cols));
                }
            System.IO.File.WriteAllLines(path + ".csv", lines);
            MatchIndex = job.sets.Length * job.opponents.Length * job.matches;
        }

        // ---------- training (D-014) ----------

        /// -train RL50: hands the arena to the training loop. The self-play boss will get its own loop here.
        void Train()
        {
            if (trainBoss != BrainType.RL50.ToString() && trainBoss !=  BrainType.RLSelfPlay.ToString() ) throw new NotSupportedException("No training loop for " + trainBoss);
            enabled = false;
            var standIns = new IFighterBrain[trainArenas * 2];     // used only when no trainer process is connected

            for (int i = 0; i < standIns.Length; i++)
                standIns[i] = MakeBrain(brainA == BrainType.Player ? BrainType.Random : brainA, btwrWeights);

            if (trainBoss == BrainType.RLSelfPlay.ToString())
                gameObject.AddComponent<SelfPlayTraining>().Begin(this, trainArenas, standIns);
            else
                gameObject.AddComponent<Rl50Training>().Begin(this, trainArenas, trainCheck, standIns);
        }

        // ---------- one match ----------

        void StartMatch()
        {
            // Matches 2k and 2k+1 use the same spawn; the second one swaps sides (eval protocol: spawns × side swap).
            int spawnId = MatchIndex / 2;
            swapped = MatchIndex % 2 == 1;
            DrawSpawn(new System.Random(unchecked(seed * 100003 + spawnId)), out Vector3 p1, out float yaw1, out Vector3 p2, out float yaw2);

            spawnA = swapped ? p2 : p1; spawnB = swapped ? p1 : p2;
            int seedA = unchecked(seed * 7919 + MatchIndex * 2), seedB = unchecked(seedA + 1);
            fighterA.ResetFighter(spawnA, swapped ? yaw2 : yaw1, seedA);
            fighterB.ResetFighter(spawnB, swapped ? yaw1 : yaw2, seedB);
            fighterA.Brain = brA; fighterB.Brain = brB;
            brA.OnMatchStart(seedA);
            brB.OnMatchStart(seedB);
            Step = 0;
            hitStopLeft = 0;
            recA.Clear(); recB.Clear();
            Running = true;
        }

        /// Two random places at least minSpawnSeparation apart, each with a random yaw. Training draws its spawns here too.
        public void DrawSpawn(System.Random rng, out Vector3 p1, out float yaw1, out Vector3 p2, out float yaw2)
        {
            float r = config.arenaRadius * spawnRadiusFraction;
            int tries = 0;
            do { p1 = RandomInCircle(rng, r); p2 = RandomInCircle(rng, r); }
            while (Vector3.Distance(p1, p2) < minSpawnSeparation && ++tries < 100);
            yaw1 = (float)(rng.NextDouble() * 360.0); yaw2 = (float)(rng.NextDouble() * 360.0);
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

            StepFighters(fighterA, fighterB, Step, dt);
            Step++;

            if (fighterA.IsDead || fighterB.IsDead || Step >= MaxSteps) EndMatch();
        }

        /// One physics step of a match once both fighters have decided; training runs the same step.
        /// D-039: the fighter that moves first alternates every step (a CharacterController stops at the other capsule, so a
        /// fixed order favoured side A); hits are worked out for both before either is applied.
        public static void StepFighters(Fighter a, Fighter b, int step, float dt)
        {
            if (step % 2 == 0) { a.Act(dt); b.Act(dt); }
            else { b.Act(dt); a.Act(dt); }
            a.ComputeHit(); b.ComputeHit();
            a.ApplyHit(); b.ApplyHit();
            a.ApplyReaction(); b.ApplyReaction();
            a.RecordSnapshot(); b.RecordSnapshot();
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
            if (tuning) return;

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
                    case "-tuneEval": tuneJob = v; any = true; break;
                    case "-train": trainBoss = v; any = true; break;
                    case "-arenas": int.TryParse(v, out trainArenas); break;
                    case "-checkDecisions": int.TryParse(v, out trainCheck); break;
                    case "-rules": ChangeRules(v); break;
                }
            }
            return any;
        }

        /// -rules: replaces the values named in the file, for this run only. The run's replay.json keeps the values it used.
        /// JsonUtility skips names it does not know, so they are checked first: a misspelt rule must stop the run.
        void ChangeRules(string path)
        {
            try
            {
                string json = System.IO.File.ReadAllText(path);
                foreach (Match m in Regex.Matches(json, "\"(\\w+)\"\\s*:"))
                    if (typeof(ArenaConfig).GetField(m.Groups[1].Value) == null) throw new ArgumentException("No rule is called " + m.Groups[1].Value);
                JsonUtility.FromJsonOverwrite(json, config);
                Debug.Log($"[ArenaRL] Rules changed for this run: {json}");
            }
            catch { enabled = false; Application.Quit(1); throw; }
        }
    }
}
