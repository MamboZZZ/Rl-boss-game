using System;
using Unity.InferenceEngine;
using UnityEngine;

namespace ArenaRL
{
    /// Plays a trained RL boss: one forward pass of its ONNX network per decision, on the CPU.
    /// The network samples its action, as it did in training. The sampling is seeded per match, so a match repeats exactly
    /// and can be replayed.
    public class RlBrain : IFighterBrain, IDisposable
    {
        /// The trained network of a boss, Assets/ArenaRL/Resources/Models/RL50.onnx for RL-[50]; null until it exists.
        public static ModelAsset Trained(BrainType t) => Resources.Load<ModelAsset>("Models/" + t);

        readonly ArenaConfig cfg;
        readonly Worker worker;
        readonly Tensor<float> obsTensor = new Tensor<float>(new TensorShape(1, FighterObservation.VectorSize));
        readonly Tensor<float> maskTensor = new Tensor<float>(new TensorShape(1, RlActions.Total));
        readonly float[] vector = new float[FighterObservation.VectorSize];
        readonly bool[] allowed = new bool[5];

        public RlBrain(string name, Model model, ArenaConfig cfg)
        {
            Name = name; this.cfg = cfg;
            worker = new Worker(model, BackendType.CPU);
        }

        public string Name { get; }
        public bool DecidesEveryStep => false;

        /// System.Random spreads the seed first: neighbouring seeds would start the engine's generator with similar numbers.
        public void OnMatchStart(int seed) => Unity.InferenceEngine.Random.SetSeed(new System.Random(seed).Next(1, int.MaxValue));

        public FighterAction Decide(in FighterObservation o)
        {
            o.WriteTo(vector, cfg);
            for (int i = 0; i < vector.Length; i++) obsTensor[0, i] = vector[i];
            RlActions.AllowedCombat(o, cfg, allowed);
            for (int i = 0; i < RlActions.Total; i++)          // 1 = may be chosen, as ML-Agents writes it
                maskTensor[0, i] = i < RlActions.CombatOffset || allowed[i - RlActions.CombatOffset] ? 1f : 0f;
            worker.SetInput("obs_0", obsTensor);
            worker.SetInput("action_masks", maskTensor);
            worker.Schedule();
            var a = (Tensor<int>)worker.PeekOutput("discrete_actions");
            a.CompleteAllPendingOperations();
            return FighterAction.FromBranches(a[0, 0], a[0, 1], a[0, 2], a[0, 3]);
        }

        public void Dispose() { worker.Dispose(); obsTensor.Dispose(); maskTensor.Dispose(); }
    }
}
