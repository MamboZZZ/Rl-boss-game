using Unity.InferenceEngine;
using UnityEditor;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// Checks RlBrain without a trained boss: plays small networks that have the inputs and outputs of an ML-Agents model.
    ///   Unity.exe -batchmode -quit -projectPath . -executeMethod ArenaRL.EditorTools.RlSelfTest.Run -logFile <log>
    public static class RlSelfTest
    {
        const int Draws = 5000;

        [MenuItem("ArenaRL/Check RL Brain")]
        public static void Run()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/ArenaRL/Config/ArenaConfig.asset");
            string Verdict(bool ok) => ok ? "ok" : "FAILED";

            // 1. A masked option is never chosen, whatever the view.
            int masked = 0, errors = 0;
            var allowed = new bool[5];
            using (var brain = new RlBrain("test", Network(new System.Random(1)), cfg))
            {
                var rng = new System.Random(2);
                brain.OnMatchStart(3);
                for (int i = 0; i < Draws; i++)
                {
                    var o = AnyView(rng, cfg);
                    RlActions.AllowedCombat(o, cfg, allowed);
                    foreach (var ok in allowed) if (!ok) masked++;
                    if (!allowed[(int)brain.Decide(o).combat]) errors++;
                }
            }
            Debug.Log($"[ArenaRL] RL brain, mask: {Verdict(errors == 0 && masked > 0)} ({errors} of {Draws} decisions took a masked option, {masked} options were masked)");

            // 2. The same match seed gives the same actions, also in a new brain; another seed gives others.
            string a = Play(3, cfg), b = Play(3, cfg), c = Play(4, cfg);
            Debug.Log($"[ArenaRL] RL brain, repeat: {Verdict(a == b && a != c)}");

            // 3. With equal scores for every option, each is drawn equally often (5 standard deviations of a fair draw).
            var counts = new int[RlActions.Total];
            var clock = new System.Diagnostics.Stopwatch();
            using (var brain = new RlBrain("test", Network(null), cfg))
            {
                var o = AnyView(new System.Random(5), cfg); o.selfAttackCdFrac = o.selfDodgeCdFrac = 0f;
                brain.OnMatchStart(6); brain.Decide(o);
                clock.Start();
                for (int i = 0; i < Draws; i++)
                {
                    var x = brain.Decide(o).ToBranches();
                    for (int k = 0; k < x.Length; k++) counts[k * 3 + x[k]]++;
                }
                clock.Stop();
            }
            bool fair = true;
            for (int i = 0; i < counts.Length; i++)
            {
                double p = 1.0 / RlActions.Branches[Mathf.Min(i / 3, 3)];
                if (System.Math.Abs(counts[i] - Draws * p) > 5 * System.Math.Sqrt(Draws * p * (1 - p))) fair = false;
            }
            Debug.Log($"[ArenaRL] RL brain, sampling: {Verdict(fair)} (draws {string.Join(" ", counts)}; {clock.Elapsed.TotalMilliseconds / Draws:0.000} ms per decision in the Editor)");
        }

        static string Play(int seed, ArenaConfig cfg)
        {
            var rng = new System.Random(7);
            var s = new System.Text.StringBuilder();
            using (var brain = new RlBrain("test", Network(new System.Random(1)), cfg))
            {
                brain.OnMatchStart(seed);
                for (int i = 0; i < 500; i++) s.Append(string.Concat(brain.Decide(AnyView(rng, cfg)).ToBranches()));
            }
            return s.ToString();
        }

        static FighterObservation AnyView(System.Random rng, ArenaConfig cfg)
        {
            float F(float max) => (float)rng.NextDouble() * max;
            var o = new FighterObservation
            {
                selfHpFrac = F(1f), oppHpFrac = F(1f), oppLocalPos = new Vector2(F(8f) - 4f, F(8f) - 4f), angleToOpp = F(360f) - 180f,
                oppFacingMe = F(2f) - 1f, selfAttackCdFrac = rng.Next(2) * F(1f), selfDodgeCdFrac = rng.Next(2) * F(1f),
                selfState = (CombatState)rng.Next(CombatStates.Count), oppState = (CombatState)rng.Next(CombatStates.Count),
                selfComboStep = rng.Next(4), wallRays = new float[6], timeLeftFrac = F(1f)
            };
            o.distance = o.oppLocalPos.magnitude;
            for (int i = 0; i < 6; i++) o.wallRays[i] = F(cfg.arenaRadius * 2f);
            return o;
        }

        /// One layer from the 40 observations to the 14 options, then one draw per branch among the options that are not masked.
        /// rng null: all scores equal.
        static Model Network(System.Random rng)
        {
            const int In = FighterObservation.VectorSize, Out = RlActions.Total;
            var w = new float[In * Out];
            if (rng != null) for (int i = 0; i < w.Length; i++) w[i] = (float)rng.NextDouble() * 2f - 1f;
            var g = new FunctionalGraph();
            var obs = g.AddInput<float>(new TensorShape(1, In), "obs_0");
            var mask = g.AddInput<float>(new TensorShape(1, Out), "action_masks");
            var scores = Functional.MatMul(obs, Functional.Constant(new TensorShape(In, Out), w)) + (mask - 1f) * 1e6f;
            var draws = new FunctionalTensor[RlActions.Branches.Length];
            for (int b = 0, at = 0; b < draws.Length; at += RlActions.Branches[b++])
                draws[b] = Functional.Multinomial(scores.Narrow(1, at, RlActions.Branches[b]), 1);
            g.AddOutput(Functional.Concat(draws, 1), "discrete_actions");
            return g.Compile();
        }
    }
}
