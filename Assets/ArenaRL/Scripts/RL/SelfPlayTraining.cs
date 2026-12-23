using System.Collections.Generic;
using Unity.MLAgents;
using UnityEngine;

namespace ArenaRL
{
    public class SelfPlayTraining : MonoBehaviour
    {
        const string Behavior = "ArenaFighter";   // ต้องตรงกับชื่อใน arena_selfplay.yaml
        const float Spacing = 40f;                // ระยะห่างระหว่างสนาม (เมตร)

        class Arena
        {
            public Fighter a, b;
            public ArenaAgent agentA, agentB;
            public System.Random rng;
            public Vector3 centre;
            public int  step ;
        }

        readonly List<Arena> arenas = new List<Arena>();
        MatchManager match;
        ArenaConfig cfg;

        // standIns = ตัวเล่นสำรองตอนยังไม่ได้ต่อกับ Python
        public void Begin(MatchManager m, int count, IFighterBrain[] standIns)
        {
            match = m; cfg = m.config;
            var academy = Academy.Instance;                  // connects to mlagents-learn if it started this process
            academy.AutomaticSteppingEnabled = false;        // Cycle() asks for all decisions at once
            if (!academy.IsCommunicatorOn) Random.InitState(m.seed);      // otherwise seeded by mlagents-learn --seed
            academy.EnvironmentStep();                       // the Academy's first step only resets it

            var walls = GameObject.Find("Walls");
            for (int i = 0; i < count; i++)
            {
                var offset = new Vector3(i * Spacing, 0f, 0f);
                var x = new Arena { centre = offset, rng = new System.Random(Random.Range(1, int.MaxValue)) };
                if (i == 0) { x.a = m.fighterA; x.b = m.fighterB; }
                else
                {
                    Instantiate(walls, walls.transform.position + offset, walls.transform.rotation);
                    x.a = Instantiate(m.fighterA, offset + Vector3.up, Quaternion.identity);
                    x.b = Instantiate(m.fighterB, offset + Vector3.up + Vector3.right * 3f, Quaternion.identity);
                    x.a.Opponent = x.b; x.b.Opponent = x.a;
                }

                x.agentA = ArenaAgent.Create(Behavior, cfg, standIns[2 * i], 0);
                x.a.Brain = x.agentA;

                x.agentB = ArenaAgent.Create(Behavior, cfg, standIns[2 * i +1] , 1);
                x.b.Brain = x.agentB;

                arenas.Add(x);
            }
            Physics.SyncTransforms();
            Debug.Log($"[ArenaRL] Self-play training: {count} arenas, trainer process {(academy.IsCommunicatorOn ? "connected" : "not connected")}.");
        }

        void StartMatch(Arena x)
        {
            match.DrawSpawn(x.rng, out var p1, out float yaw1, out var p2, out float yaw2);
            x.a.ResetFighter(x.centre + p1, yaw1, x.rng.Next());
            x.b.ResetFighter(x.centre + p2, yaw2, x.rng.Next());
            x.step = 0;

            x.agentA.OnMatchStart(x.rng.Next());
            x.agentA.NewEpisode = false;

            x.agentB.OnMatchStart(x.rng.Next());
            x.agentB.NewEpisode = false;
        }

        void Update() { Cycle(); }

        void Cycle()
        {
            foreach (var x in arenas)
            {
                if (x.agentA.NewEpisode || x.agentB.NewEpisode) StartMatch(x);
                x.agentA.Ask(See(x.a, x), attacksOn: true);
                x.agentB.Ask(See(x.b, x), attacksOn: true);

            }
            Academy.Instance.EnvironmentStep();
            foreach (var x in arenas)
            {
                if (x.agentA.NewEpisode || x.agentB.NewEpisode) continue;            // the trainer process reset the environment instead of answering

                x.a.Decide(default);
                x.b.Decide(default);

                bool over = false;
                for (int i = 0; i < cfg.decisionPeriod && !over; i++)
                {
                    MatchManager.StepFighters(x.a, x.b, x.step++, Time.fixedDeltaTime);
                    over = x.a.IsDead || x.b.IsDead || x.step >= match.MaxSteps;
                }

                if (over) EndMatch(x);
            }
        }

        FighterObservation See(Fighter f, Arena x) => f.Observe(1f - x.step / (float)match.MaxSteps, cfg.ReactionDelaySteps);

        int Result(Arena x)
        {
            if (x.a.IsDead && x.b.IsDead) return 0;
            if (x.b.IsDead) return 1;
            if (x.a.IsDead) return -1;

            if (x.a.Hp > x.b.Hp + 0.5f) return 1;
            if (x.b.Hp > x.a.Hp + 0.5f) return -1;
            return 0;
        }

        void EndMatch(Arena x)
        {
            int r = Result(x);
            x.agentA.SetReward(r);
            x.agentA.Finish(See(x.a, x));
            x.agentB.SetReward(-r);
            x.agentB.Finish(See(x.b, x));
        }
    }
}
