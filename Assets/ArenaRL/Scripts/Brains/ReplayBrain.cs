using System.Collections.Generic;

namespace ArenaRL
{
    /// Replays a human's recorded input (D-038): the action and mouse-aim yaw of every physics step, in order.
    /// Everything else in a replay comes from re-running the deterministic match (same seed, same brains).
    public class ReplayBrain : IFighterBrain, IAimSource
    {
        readonly List<ReplayFile.Input> inputs;
        int i;
        public ReplayBrain(string name, List<ReplayFile.Input> inputs) { Name = name; this.inputs = inputs; }

        public string Name { get; }
        public bool DecidesEveryStep => true;
        public float? AimYaw { get; private set; }
        public void OnMatchStart(int seed) { i = 0; AimYaw = null; }

        public FighterAction Decide(in FighterObservation o)
        {
            if (i >= inputs.Count) { AimYaw = null; return FighterAction.Idle; }
            var x = inputs[i++];
            AimYaw = x.aim;
            return x.action;
        }
    }
}
