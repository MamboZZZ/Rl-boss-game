using System;
using System.Globalization;
using UnityEngine;

namespace ArenaRL
{
    public enum BrainType { Player, Random, FSM, BT, BTWR, RLSelfPlay, RL50 }

    /// Runs matches: spawns, steps both fighters in a fixed order, detects the result, logs, restarts.
    /// Two ways in:
    ///   headless / command line: -brainA FSM -brainB BTWR -matches 400 -seed 0 -runId eval_fsm_btwr -timeScale 20 (no menu)
    ///   interactive: the menu (ArenaUI) calls BeginSet(setup); a set of 1/3/5 matches (or endless) then returns to the menu.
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

        /// Raised when a set starts from the menu, so the cameras can follow the right fighters.
        public event Action<GameSetup> SetStarted;

        IFighterBrain brA, brB;
        bool swapped, fromMenu, logging;
        Vector3 spawnA, spawnB;
        float restartAt = -1f;
        int hitStopLeft;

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
            if (useMenu) { ShowMenu(); return; }

            // Headless / Editor quick test: same as the evaluation protocol.
            brA = MakeBrain(brainA, 0, null); brB = MakeBrain(brainB, 1, null);
            logging = logger != null;
            if (logging) logger.Open(runId);
            StartMatch();
        }

        // ---------- interactive sets (menu) ----------

        public void ShowMenu()
        {
            Running = false; SetOver = false; InMenu = true; restartAt = -1f;
            CloseLog();
            fighterA.ResetFighter(new Vector3(-2.5f, 0f, 0f), 90f);   // facing each other, as a backdrop
            fighterB.ResetFighter(new Vector3(2.5f, 0f, 0f), -90f);
        }

        public void BeginSet(GameSetup s)
        {
            Setup = s;
            switch (s.mode)
            {
                case GameMode.PvAI:
                    brainA = s.playerSide == 0 ? BrainType.Player : s.aiA;
                    brainB = s.playerSide == 0 ? s.aiA : BrainType.Player;
                    break;
                default: brainA = s.aiA; brainB = s.aiB; break;
            }
            brA = MakeBrain(brainA, 0, s); brB = MakeBrain(brainB, 1, s);

            seed = Environment.TickCount & 0x7fff;     // a new spawn set each time; logged in matches.csv
            runId = $"{s.RunPrefix}_{DateTime.Now:yyyyMMdd_HHmmss}";
            matchesToRun = s.matches;
            MatchIndex = 0; WinsA = WinsB = Draws = 0; LastResult = ""; LastWinner = "";
            fromMenu = true; InMenu = false; SetOver = false; restartAt = -1f;
            CloseLog();
            logging = s.writeLogs && logger != null;
            if (logging) logger.Open(runId);
            SetStarted?.Invoke(s);
            StartMatch();
        }

        public void RestartSet() { if (Setup != null) BeginSet(Setup); }

        public PlayerBrain PlayerBrainOf(int side) => (side == 0 ? brA : brB) as PlayerBrain;

        IFighterBrain MakeBrain(BrainType t, int side, GameSetup s)
        {
            switch (t)
            {
                case BrainType.Player: return new PlayerBrain(KeyMap.Solo, "Player");
                case BrainType.Random: return new RandomBrain();
                case BrainType.FSM: return new FsmBrain(config);
                case BrainType.BT: return new BtWrBrain(config, btwrWeights, randomized: false);
                case BrainType.BTWR: return new BtWrBrain(config, btwrWeights, randomized: true);
                default: throw new NotSupportedException(t + " needs a trained model (not available yet).");
            }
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

            float dt = Time.fixedDeltaTime;
            float timeLeft = 1f - Step / (float)MaxSteps;
            bool decisionStep = Step % config.decisionPeriod == 0;

            // Both observe first, then both act: neither fighter sees the other's new action this step.
            // Bots and the RL agent see the opponent ReactionDelaySteps late (D-020, [9]); a human has their own reaction time.
            var obsA = fighterA.Observe(timeLeft, brA is PlayerBrain ? 0 : config.ReactionDelaySteps);
            var obsB = fighterB.Observe(timeLeft, brB is PlayerBrain ? 0 : config.ReactionDelaySteps);
            if (decisionStep || brA.DecidesEveryStep) fighterA.Decide(obsA);
            if (decisionStep || brB.DecidesEveryStep) fighterB.Decide(obsB);
            if (decisionStep && logging) logger.LogDecisionStep(this, fighterA, fighterB, obsA, obsB);

            fighterA.Act(dt); fighterB.Act(dt);
            fighterA.ResolveHits(); fighterB.ResolveHits();
            fighterA.RecordSnapshot(); fighterB.RecordSnapshot();
            Step++;

            if (fighterA.IsDead || fighterB.IsDead || Step >= MaxSteps) EndMatch();
        }

        void OnHit(Fighter attacker, bool blocked)
        {
            if (!fromMenu || Application.isBatchMode) return;     // headless runs, training and evaluation never pause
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
            if (winner == "A") WinsA++; else if (winner == "B") WinsB++; else Draws++;
            string who = winner == "A" ? BrainNameA : winner == "B" ? BrainNameB : "nobody";
            LastResult = winner == "draw" ? "Draw" : who + " wins";
            if (logging) logger.LogMatch(this, winner, swapped, spawnA, spawnB, fighterA, fighterB);

            MatchIndex++;
            // Menu sets are "best of N": stop once one side has more than half of N wins (headless runs always play all N).
            bool decided = fromMenu && matchesToRun > 0 && Mathf.Max(WinsA, WinsB) * 2 > matchesToRun;
            if (matchesToRun > 0 && (MatchIndex >= matchesToRun || decided))
            {
                if (fromMenu) { SetOver = true; CloseLog(); return; }
                Finish(); return;
            }
            if (HumanPlaying || fromMenu) restartAt = Time.realtimeSinceStartup + restartDelay;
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
                }
            }
            return any;
        }
    }
}
