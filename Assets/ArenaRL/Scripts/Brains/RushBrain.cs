namespace ArenaRL
{
    /// Scripted player (D-013): one fixed trick, the same against every opponent.
    /// Rush, the student's rules (2026-12-24):
    ///   1. get in fast: dash, or walk while the dash is not ready
    ///   2. guard if they swing on the way in (dash + guard)
    ///   3. in reach, light attacks without a pause; never a heavy one, it breaks the rhythm
    public class RushBrain : IFighterBrain
    {
        readonly ArenaConfig cfg;

        public RushBrain(ArenaConfig cfg) { this.cfg = cfg; }
        public string Name => "Rush";
        public bool DecidesEveryStep => false;
        public void OnMatchStart(int seed) { }

        public FighterAction Decide(in FighterObservation o)
        {
            var turn = BotUtil.TurnToward(o, cfg);

            // 3. Keep pressing light attack: pressed during a recovery it becomes the next hit of the combo (D-026).
            //    Standing free but unable to attack yet (cooldown, or not facing them): guard.
            if (BotUtil.InRange(o, cfg))
            {
                bool free = o.selfState == CombatState.Idle || o.selfState == CombatState.Blocking;
                bool wait = !BotUtil.Facing(o, cfg) || free && !o.AttackReady;
                var stepIn = BotUtil.InRange(o, cfg, 0.6f) ? Move.None : Move.Forward;   // stay close (the capsules touch at 1 m)
                return new FighterAction(stepIn, Strafe.None, turn, wait ? Combat.Block : Combat.Attack);
            }

            // 2. A guard does not stop a heavy attack (D-020), so against a heavy it just keeps going in.
            if (BotUtil.Threatened(o, cfg) && !o.oppHeavy)
                return new FighterAction(Move.Forward, Strafe.None, turn, Combat.Block);

            // 1. Dash only when it points at them and the gap is longer than what walking covers in the same time (1 m).
            bool dash = o.DodgeReady && turn == Turn.None && o.distance - cfg.attackRange > cfg.moveSpeed * cfg.dodgeDuration;
            return new FighterAction(Move.Forward, Strafe.None, turn, dash ? Combat.Dodge : Combat.None);
        }
    }
}
