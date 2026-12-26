namespace ArenaRL
{
    /// Scripted player (D-013): one fixed trick, the same against every opponent.
    /// Hit-and-run, the student's rules (2026-12-24):
    ///   1. go in and hit once
    ///   2. dash out
    ///   3. repeat
    public class HitAndRunBrain : IFighterBrain
    {
        readonly ArenaConfig cfg;
        bool leaving;      // the hit is on its way: dash out when it ends

        public HitAndRunBrain(ArenaConfig cfg) { this.cfg = cfg; }
        public string Name => "Hit-and-run";
        public bool DecidesEveryStep => false;
        public void OnMatchStart(int seed) { leaving = false; }

        public FighterAction Decide(in FighterObservation o)
        {
            var turn = BotUtil.TurnToward(o, cfg);
            var stepIn = BotUtil.InRange(o, cfg, 0.6f) ? Move.None : Move.Forward;

            // The hit has to come out first: a dodge during the wind-up would cancel it (D-019).
            if (o.selfState == CombatState.Windup)
            {
                leaving = true;
                return new FighterAction(stepIn, Strafe.None, turn, Combat.None);
            }
            if (o.selfState == CombatState.Dodging) leaving = false;   // 3.

            // 2. Pressed from the recovery on, so the dash starts on the first step the rules allow. Not ready yet: walk back.
            if (leaving) return new FighterAction(Move.Back, Strafe.None, turn, Combat.Dodge);

            // 1.
            bool hit = BotUtil.InRange(o, cfg) && BotUtil.Facing(o, cfg) && o.AttackReady;
            return new FighterAction(stepIn, Strafe.None, turn, hit ? Combat.Attack : Combat.None);
        }
    }
}
