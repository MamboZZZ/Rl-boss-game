using System;
using System.Globalization;
using UnityEngine;

namespace ArenaRL
{
    public enum BrainType { Player, Random, FSM, BT, BTWR }

    /// Runs matches: spawns, steps both fighters in a fixed order, detects the result, logs, restarts.
    /// Headless use (later): -brainA FSM -brainB BTWR -matches 400 -seed 0 -runId eval_fsm_btwr -timeScale 20
    public class MatchManager : MonoBehaviour
    {
        public ArenaConfig config;
        public Fighter fighterA, fighterB;
        public MatchLogger logger;

        [Header("Who plays")]
        public BrainType brainA = BrainType.Player;
        public BrainType brainB = BrainType.BTWR;
        public BtWrWeights btwrWeights = new BtWrWeights();

        [Header("Run")]
        public string runId = "manual";
        public int seed = 0;
        [Tooltip("0 = keep playing forever. Matches come in pairs: 2k and 2k+1 share a spawn with sides swapped.")]
        public int matchesToRun = 0;
        public float timeScale = 1f;
        [Tooltip("Seconds between matches when a human is playing.")]
        public float restartDelay = 2f;

        [Header("Spawning (proposed)")]
        [Range(0.1f, 0.9f)] public float spawnRadiusFraction = 0.6f;
        public float minSpawnSeparation = 3f;

        public int MatchIndex { get; private set; }
        public int Step { get; private set; }
        public int MaxSteps => config.Steps(config.matchSeconds);
        public bool Running { get; private set; }
        public string LastResult { get; private set; } = "";
        public string BrainNameA => brA?.Name ?? brainA.ToString();
        public string BrainNameB => brB?.Name ?? brainB.ToString();

        IFighterBrain brA, brB;
        bool swapped;
        Vector3 spawnA, spawnB;
        float restartAt = -1f;

        void Awake()
        {
            ReadCommandLine();
            Time.timeScale = timeScale;
        }

        void Start()
        {
            fighterA.Opponent = fighterB; fighterB.Opponent = fighterA;
            brA = MakeBrain(brainA); brB = MakeBrain(brainB);
            if (logger != null) logger.Open(runId);
            StartMatch();
        }

        IFighterBrain MakeBrain(BrainType t)
        {
            switch (t)
            {
                case BrainType.Player: return new PlayerBrain();
                case BrainType.Random: return new RandomBrain();
                case BrainType.FSM: return new FsmBrain(config);
                case BrainType.BT: return new BtWrBrain(config, btwrWeights, randomized: false);
                default: return new BtWrBrain(config, btwrWeights, randomized: true);
            }
        }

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

            float dt = Time.fixedDeltaTime;
            float timeLeft = 1f - Step / (float)MaxSteps;
            bool decisionStep = Step % config.decisionPeriod == 0;

            // Both observe first, then both act: neither fighter sees the other's new action this step.
            var obsA = fighterA.Observe(timeLeft);
            var obsB = fighterB.Observe(timeLeft);
            if (decisionStep || brA.DecidesEveryStep) fighterA.Decide(obsA);
            if (decisionStep || brB.DecidesEveryStep) fighterB.Decide(obsB);
            if (decisionStep && logger != null) logger.LogDecisionStep(this, fighterA, fighterB, obsA, obsB);

            fighterA.Act(dt); fighterB.Act(dt);
            fighterA.ResolveHits(); fighterB.ResolveHits();
            Step++;

            if (fighterA.IsDead || fighterB.IsDead || Step >= MaxSteps) EndMatch();
        }

        void EndMatch()
        {
            Running = false;
            string winner = fighterA.IsDead && fighterB.IsDead ? "draw"
                          : fighterB.IsDead ? "A" : fighterA.IsDead ? "B" : "draw";   // timeout = draw
            string who = winner == "A" ? BrainNameA : winner == "B" ? BrainNameB : "nobody";
            LastResult = winner == "draw" ? "Draw" : $"{who} wins";
            if (logger != null) logger.LogMatch(this, winner, swapped, spawnA, spawnB, fighterA, fighterB);

            MatchIndex++;
            if (matchesToRun > 0 && MatchIndex >= matchesToRun) { Finish(); return; }
            bool human = brainA == BrainType.Player || brainB == BrainType.Player;
            if (human) restartAt = Time.realtimeSinceStartup + restartDelay;
            else StartMatch();
        }

        void Finish()
        {
            if (logger != null) logger.Close();
            Debug.Log($"[ArenaRL] Finished {MatchIndex} matches, run '{runId}'.");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void ReadCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                string v = args[i + 1];
                switch (args[i])
                {
                    case "-brainA": Enum.TryParse(v, true, out brainA); break;
                    case "-brainB": Enum.TryParse(v, true, out brainB); break;
                    case "-matches": int.TryParse(v, out matchesToRun); break;
                    case "-seed": int.TryParse(v, out seed); break;
                    case "-runId": runId = v; break;
                    case "-timeScale": float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out timeScale); break;
                }
            }
        }
    }
}
