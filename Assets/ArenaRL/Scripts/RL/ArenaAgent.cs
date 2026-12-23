using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEngine;

namespace ArenaRL
{
    /// An RL boss while it trains: gives the fighter's observation and action mask to ML-Agents and keeps the action that comes
    /// back. The training loop steps the match and hands out the rewards. A trained boss plays through RlBrain instead.
    public class ArenaAgent : Agent, IFighterBrain
    {
        /// ML-Agents started a new episode, so the match must start again.
        public bool NewEpisode { get; set; }
        /// The mask of the last decision, by Combat index.
        public readonly bool[] Allowed = new bool[5];

        ArenaConfig cfg;
        IFighterBrain standIn;           // decides when no trainer is connected (the check without Python)
        FighterObservation obs;
        FighterAction action;
        bool attacksOn;
        readonly float[] vector = new float[FighterObservation.VectorSize];

        public static ArenaAgent Create(string behaviorName, ArenaConfig cfg, IFighterBrain standIn,int teamId = 0)
        {
            var go = new GameObject("Agent " + behaviorName);
            go.SetActive(false);         // the behaviour must be complete before the agent wakes up
            var b = go.AddComponent<BehaviorParameters>();
            b.BehaviorName = behaviorName;
            b.TeamId = teamId;
            b.BrainParameters.VectorObservationSize = FighterObservation.VectorSize;
            b.BrainParameters.NumStackedVectorObservations = 1;
            b.BrainParameters.ActionSpec = ActionSpec.MakeDiscrete(RlActions.Branches);
            var a = go.AddComponent<ArenaAgent>();
            a.cfg = cfg; a.standIn = standIn;
            go.SetActive(true);
            return a;
        }

        // ---- called by the training loop ----

        /// Queues a decision for this view; the answer is there after Academy.EnvironmentStep().
        public void Ask(in FighterObservation o, bool attacksOn) { obs = o; this.attacksOn = attacksOn; RequestDecision(); }
        /// Ends the episode with the last view of the match.
        public void Finish(in FighterObservation o) { obs = o; EndEpisode(); }

        // ---- IFighterBrain: the fighter asks, the stored action answers ----

        public string Name => Brains.Label(BrainType.RL50);
        public bool DecidesEveryStep => false;
        public void OnMatchStart(int seed) => standIn.OnMatchStart(seed);
        public FighterAction Decide(in FighterObservation o) => action;

        // ---- ML-Agents ----

        public override void OnEpisodeBegin() => NewEpisode = true;

        public override void CollectObservations(VectorSensor sensor)
        {
            if (obs.wallRays != null) obs.WriteTo(vector, cfg);
            sensor.AddObservation(vector);
        }

        public override void WriteDiscreteActionMask(IDiscreteActionMask mask)
        {
            RlActions.AllowedCombat(obs, cfg, Allowed, attacksOn);
            for (int i = 0; i < Allowed.Length; i++) mask.SetActionEnabled(RlActions.CombatBranch, i, Allowed[i]);
        }

        public override void OnActionReceived(ActionBuffers a)
        {
            var d = a.DiscreteActions;
            action = FighterAction.FromBranches(d[0], d[1], d[2], d[3]);
        }

        public override void Heuristic(in ActionBuffers a)
        {
            var d = a.DiscreteActions;
            var x = standIn.Decide(obs);
            if (!attacksOn && (x.combat == Combat.Attack || x.combat == Combat.Heavy)) x.combat = Combat.None;
            var b = x.ToBranches();
            for (int i = 0; i < b.Length; i++) d[i] = b[i];
        }
    }
}
