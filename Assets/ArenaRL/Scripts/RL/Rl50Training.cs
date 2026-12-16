using System.Collections.Generic;
using System.Globalization;
using Unity.MLAgents;
using UnityEngine;

namespace ArenaRL
{
    /// Trains RL-[50], the comparison boss (D-014): PPO against a scripted trainer, with the rewards and the 4-stage curriculum
    /// of Sun et al. 2025 [50] §4.2. Arena, rules, observation and actions are those of every other boss.
    ///   train: mlagents-learn training/config/arena_rl50.yaml ... --env-args -train RL50 -arenas 8   (see that file)
    ///   check: ArenaRL.exe -batchmode -nographics -train RL50 -arenas 8 -checkDecisions 5000 -brainA BTWR
    ///          needs no Python: a scripted brain plays in the agent's place and the rewards are compared with the events.
    public class Rl50Training : MonoBehaviour
    {
        // [50] Table 2. The training config multiplies every reward by 0.01, because ML-Agents asks for rewards within [-1, 1].
        // A blocked hit counts for neither side. At timeout there is no reward: [50] does not mention one. (proposed)
        const float Hit = 2f, Missed = -1f, GotHit = -1f, Won = 100f, Died = -100f;

        // Stage 1 only: reward per metre closer to the trainer, and per metre away from a wall nearer than WallMargin.
        // [50] gives no size. 10 is 0.1 after scaling, what the ML-Agents docs suggest for moving forward. (proposed)
        const float ApproachPerMetre = 10f, WallMargin = 1.5f;

        // The stages, [50] §4.2:   1 nobody can attack, reward for approaching     2 the agent can attack, no approach reward
        //                          3 missed attacks cost                           4 the trainer attacks; being hit and dying cost

        const string Behavior = "RL50";
        const float Spacing = 40f;              // metres between arenas; one arena is 16 m wide

        class Arena
        {
            public Fighter boss, trainer;
            public ArenaAgent agent;
            public TrainerBrain script;
            public System.Random rng;
            public Vector3 centre;
            public int stage, step, hits, missed, gotHit;    // the last three: already rewarded
            public float closeness;
            public float startCloseness, fromHits;           // check only
        }

        readonly List<Arena> arenas = new List<Arena>();
        MatchManager match;
        ArenaConfig cfg;
        int checkDecisions;
        bool Checking => checkDecisions > 0;

        public void Begin(MatchManager m, int count, int checkDecisions, IFighterBrain[] standIns)
        {
            match = m; cfg = m.config; this.checkDecisions = checkDecisions;
            var academy = Academy.Instance;                  // connects to mlagents-learn if it started this process
            academy.AutomaticSteppingEnabled = false;        // Cycle() asks for all decisions at once
            if (!academy.IsCommunicatorOn) Random.InitState(m.seed);      // otherwise seeded by mlagents-learn --seed
            academy.EnvironmentStep();                       // the Academy's first step only resets it

            var walls = GameObject.Find("Walls");
            for (int i = 0; i < count; i++)
            {
                var offset = new Vector3(i * Spacing, 0f, 0f);
                var a = new Arena { centre = offset, rng = new System.Random(Random.Range(1, int.MaxValue)) };
                if (i == 0) { a.boss = m.fighterA; a.trainer = m.fighterB; }
                else
                {
                    Instantiate(walls, walls.transform.position + offset, walls.transform.rotation);
                    a.boss = Instantiate(m.fighterA, offset + Vector3.up, Quaternion.identity);
                    a.trainer = Instantiate(m.fighterB, offset + Vector3.up + Vector3.right * 3f, Quaternion.identity);
                    a.boss.Opponent = a.trainer; a.trainer.Opponent = a.boss;
                }
                a.agent = ArenaAgent.Create(Behavior, cfg, standIns[i]);
                a.script = new TrainerBrain(cfg);
                a.boss.Brain = a.agent; a.trainer.Brain = a.script;
                if (Checking)
                {
                    a.boss.HitLanded += (t, d, blocked) => { if (!blocked) a.fromHits += Hit; };
                    a.trainer.HitLanded += (t, d, blocked) => { if (!blocked) a.fromHits += GotHit; };
                }
                arenas.Add(a);
            }
            Physics.SyncTransforms();
            Debug.Log($"[ArenaRL] RL-[50] training: {count} arenas, trainer process {(academy.IsCommunicatorOn ? "connected" : "not connected")}.");
            if (Checking) { for (int s = 1; s <= 4; s++) Check(s); Application.Quit(); }
        }

        void Update()
        {
            if (!Checking) Cycle(Mathf.RoundToInt(Academy.Instance.EnvironmentParameters.GetWithDefault("stage", 4f)));
        }

        /// One decision for every arena: all agents ask, one exchange with the trainer process answers, every match moves on.
        void Cycle(int stage)
        {
            foreach (var a in arenas)
            {
                if (a.agent.NewEpisode) StartMatch(a, stage);
                a.agent.Ask(See(a.boss, a), attacksOn: a.stage >= 2);
            }
            Academy.Instance.EnvironmentStep();
            foreach (var a in arenas)
            {
                if (a.agent.NewEpisode) continue;            // the trainer process reset the environment instead of answering
                a.trainer.Decide(See(a.trainer, a));
                a.boss.Decide(default);
                var chosen = a.boss.CurrentAction.combat;
                int before = Started(a.boss, chosen);
                bool over = false;
                for (int i = 0; i < cfg.decisionPeriod && !over; i++)
                {
                    MatchManager.StepFighters(a.boss, a.trainer, a.step++, Time.fixedDeltaTime);
                    over = a.boss.IsDead || a.trainer.IsDead || a.step >= match.MaxSteps;
                }
                if (Checking && !a.agent.Allowed[(int)chosen] && Started(a.boss, chosen) != before) maskErrors++;
                Reward(a);
                if (over) EndMatch(a);
            }
        }

        FighterObservation See(Fighter f, Arena a) => f.Observe(1f - a.step / (float)match.MaxSteps, cfg.ReactionDelaySteps);

        void StartMatch(Arena a, int stage)
        {
            match.DrawSpawn(a.rng, out var p1, out float yaw1, out var p2, out float yaw2);
            a.boss.ResetFighter(a.centre + p1, yaw1, a.rng.Next());
            a.trainer.ResetFighter(a.centre + p2, yaw2, a.rng.Next());
            a.agent.OnMatchStart(a.rng.Next()); a.script.OnMatchStart(a.rng.Next());
            a.stage = stage; a.script.canAttack = stage >= 4;
            a.step = a.hits = a.missed = a.gotHit = 0;
            a.closeness = a.startCloseness = Closeness(a); a.fromHits = 0f;
            a.agent.NewEpisode = false;
        }

        /// Stage 1 pays the change of this value, so walking back and forth earns nothing.
        float Closeness(Arena a)
        {
            float wall = cfg.arenaRadius - Vector3.Distance(a.boss.transform.position, a.centre + Vector3.up);
            return ApproachPerMetre * (Mathf.Min(wall, WallMargin) - Vector3.Distance(a.boss.transform.position, a.trainer.transform.position));
        }

        void Reward(Arena a)
        {
            float r = 0f;
            if (a.stage == 1) { float now = Closeness(a); r += now - a.closeness; a.closeness = now; }
            if (a.stage >= 2) r += Hit * (a.boss.HitsLanded - a.hits);
            if (a.stage >= 3) r += Missed * (a.boss.AttacksMissed - a.missed);
            if (a.stage >= 4) r += GotHit * (a.trainer.HitsLanded - a.gotHit);
            a.hits = a.boss.HitsLanded; a.missed = a.boss.AttacksMissed; a.gotHit = a.trainer.HitsLanded;
            if (a.trainer.IsDead) r += Won;
            if (a.boss.IsDead) r += Died;
            a.agent.AddReward(r);
        }

        void EndMatch(Arena a)
        {
            if (Checking) Compare(a);
            var s = Academy.Instance.StatsRecorder;          // shown in TensorBoard
            s.Add("RL50/Won", a.trainer.IsDead && !a.boss.IsDead ? 1f : 0f);
            s.Add("RL50/Died", a.boss.IsDead ? 1f : 0f);
            s.Add("RL50/Hits", a.boss.HitsLanded);
            s.Add("RL50/Missed", a.boss.AttacksMissed);
            s.Add("RL50/Got hit", a.trainer.HitsLanded);
            s.Add("RL50/Match seconds", a.step * Time.fixedDeltaTime);
            s.Add("RL50/Stage", a.stage);
            a.agent.Finish(See(a.boss, a));                  // starts the next episode
        }

        // ---------- check without Python ----------

        int maskErrors, rewardErrors, stageErrors, matches, won, died;
        double sumReward, sumHits, sumMissed, sumGotHit;

        static int Started(Fighter f, Combat c) =>
            c == Combat.Attack ? f.LightAttacks : c == Combat.Heavy ? f.HeavyAttacks : c == Combat.Dodge ? f.Dodges : 0;

        void Check(int stage)
        {
            maskErrors = rewardErrors = stageErrors = matches = won = died = 0;
            sumReward = sumHits = sumMissed = sumGotHit = 0;
            foreach (var a in arenas) if (!a.agent.NewEpisode) a.agent.Finish(See(a.boss, a));    // a match the last stage cut short
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < checkDecisions; i++) Cycle(stage);
            double n = Mathf.Max(1, matches), perSecond = checkDecisions * arenas.Count / clock.Elapsed.TotalSeconds;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[ArenaRL] stage {0}: {1} matches, won {2}, died {3}, per match: reward {4:0.0}, hits {5:0.0}, missed {6:0.0}, got hit {7:0.0} | " +
                "wrong rewards {8}, attacks the stage forbids {9}, masked actions that still fired {10} | {11:0} decisions/s",
                stage, matches, won, died, sumReward / n, sumHits / n, sumMissed / n, sumGotHit / n, rewardErrors, stageErrors, maskErrors, perSecond));
        }

        /// The reward the agent collected, against the same match worked out from its hit events and final state.
        void Compare(Arena a)
        {
            float want = a.stage == 1 ? Closeness(a) - a.startCloseness
                : a.fromHits + (a.stage >= 3 ? Missed * a.boss.AttacksMissed : 0f) + (a.trainer.IsDead ? Won : 0f) + (a.boss.IsDead ? Died : 0f);
            float got = a.agent.GetCumulativeReward();
            if (Mathf.Abs(got - want) > 0.01f) rewardErrors++;
            if (a.stage == 1 && a.boss.LightAttacks + a.boss.HeavyAttacks > 0 || a.stage < 4 && a.trainer.LightAttacks > 0) stageErrors++;
            matches++; if (a.trainer.IsDead) won++; if (a.boss.IsDead) died++;
            sumReward += got; sumHits += a.boss.HitsLanded; sumMissed += a.boss.AttacksMissed; sumGotHit += a.trainer.HitsLanded;
        }
    }
}
