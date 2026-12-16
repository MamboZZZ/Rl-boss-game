namespace ArenaRL
{
    /// The "Trainer Hero" of Sun et al. 2025 [50] §4.2, the only opponent RL-[50] trains against: it "randomly moves around"
    /// and attacks when the agent is in melee range and its attack cooldown is over. It never blocks or dodges.
    /// [50] is a 2D game; in this arena the trainer also keeps turning toward the agent, or its attacks would miss. (proposed)
    public class TrainerBrain : IFighterBrain
    {
        /// Decisions a random direction is kept: 5 = 0.5 s. (proposed: [50] gives no value)
        const int Hold = 5;

        /// Off in the first three curriculum stages of [50].
        public bool canAttack = true;

        readonly ArenaConfig cfg;
        System.Random rng = new System.Random(0);
        Move move; Strafe strafe;
        int left;

        public TrainerBrain(ArenaConfig cfg) { this.cfg = cfg; }
        public string Name => "Trainer";
        public bool DecidesEveryStep => false;
        public void OnMatchStart(int seed) { rng = new System.Random(seed); left = 0; }

        public FighterAction Decide(in FighterObservation o)
        {
            if (left-- <= 0) { move = (Move)rng.Next(3); strafe = (Strafe)rng.Next(3); left = Hold - 1; }
            bool attack = canAttack && o.AttackReady && BotUtil.InRange(o, cfg, 1f) && BotUtil.Facing(o, cfg);
            return new FighterAction(move, strafe, BotUtil.TurnToward(o, cfg), attack ? Combat.Attack : Combat.None);
        }
    }
}
