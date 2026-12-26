namespace ArenaRL
{
    /// Scripted player (D-013): one fixed trick, the same against every opponent.
    /// Turtle-counter, the student's rules (2026-12-24):
    ///   1. walk in until an attack would reach
    ///   2. hold the guard and wait for them to attack
    ///   3. a light attack: let it come into the guard, then hit back with a light attack
    ///   4. a heavy attack: hit back with a light attack at once (a guard does not stop it, D-020)
    public class TurtleCounterBrain : IFighterBrain
    {
        readonly ArenaConfig cfg;

        public TurtleCounterBrain(ArenaConfig cfg) { this.cfg = cfg; }
        public string Name => "Turtle-counter";
        public bool DecidesEveryStep => false;
        public void OnMatchStart(int seed) { }

        public FighterAction Decide(in FighterObservation o)
        {
            var turn = BotUtil.TurnToward(o, cfg);
            var stepIn = BotUtil.InRange(o, cfg, 0.6f) ? Move.None : Move.Forward;   // stay close (the capsules touch at 1 m)
            bool theyAttack = BotUtil.Threatened(o, cfg);

            // 1. Also while its own hit is on the way, so the hit still reaches them if they step back.
            if (o.selfState == CombatState.Windup || !theyAttack && !BotUtil.InRange(o, cfg))
                return new FighterAction(stepIn, Strafe.None, turn, Combat.None);

            // 3 and 4. LiveThreat works out from the phase lengths whether their swing can still hit (the view is 0.24 s old).
            bool swingOver = !BotUtil.LiveThreat(o, cfg);
            if (theyAttack && (o.oppHeavy || swingOver) && o.AttackReady)
                return new FighterAction(stepIn, Strafe.None, turn, Combat.Attack);

            // 2.
            return new FighterAction(Move.None, Strafe.None, turn, Combat.Block);
        }
    }
}
