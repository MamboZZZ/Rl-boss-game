namespace ArenaRL
{
    /// Basic baseline (D-014): a finite-state machine Chase → Attack → Retreat, with Block when threatened.
    /// D-020: a heavy attack cannot be blocked, so against one it dodges (D-026 addendum: if the dodge is on cooldown it
    /// blocks anyway and gets guard-broken; it used to back off),
    /// and it uses its own heavy attack when the opponent is blocking.
    /// Deterministic: the same situation always gives the same action.
    public class FsmBrain : IFighterBrain
    {
        public enum S { Chase, Attack, Retreat, Block, Evade }

        readonly ArenaConfig cfg;
        public S state;
        int retreatLeft;

        /// Decisions spent backing off after an attack. (proposed)
        public int retreatDecisions = 4;

        public FsmBrain(ArenaConfig cfg) { this.cfg = cfg; }
        public string Name => "FSM";
        public bool DecidesEveryStep => false;
        public void OnMatchStart(int seed) { state = S.Chase; retreatLeft = 0; }

        public FighterAction Decide(in FighterObservation o)
        {
            // Transitions
            if (BotUtil.Threatened(o, cfg) && state != S.Attack && state != S.Evade)
            {
                if (!BotUtil.ThreatenedHeavy(o, cfg)) state = S.Block;
                else if (o.DodgeReady) state = S.Evade;
                else state = S.Block;   // D-026 addendum: dodge on cooldown → it holds its guard and can be guard-broken

            }
            switch (state)
            {
                case S.Block:
                    if (!o.OppAttacking) state = S.Chase;
                    break;
                case S.Evade:
                    if (o.selfState != CombatState.Dodging && !o.DodgeReady) { state = S.Retreat; retreatLeft = retreatDecisions; }
                    break;
                case S.Chase:
                    if (BotUtil.InRange(o, cfg) && BotUtil.Facing(o, cfg) && o.AttackReady) state = S.Attack;
                    break;
                case S.Attack:
                    // D-026: against a staggered opponent it keeps attacking (the attack input chains the combo).
                    if (BotUtil.OppStaggered(o) && BotUtil.InRange(o, cfg)) break;
                    if (o.selfState == CombatState.Recovery || (!o.AttackReady && o.selfState == CombatState.Idle))
                    { state = S.Retreat; retreatLeft = retreatDecisions; }
                    break;
                case S.Retreat:
                    if (--retreatLeft <= 0) state = S.Chase;
                    break;
            }

            // Actions
            var turn = BotUtil.TurnToward(o, cfg);
            switch (state)
            {
                case S.Block: return new FighterAction(Move.None, Strafe.None, turn, Combat.Block);
                case S.Evade: return new FighterAction(Move.Back, Strafe.None, turn, Combat.Dodge);
                case S.Attack:
                    var hit = o.oppState == CombatState.Blocking ? Combat.Heavy : Combat.Attack;   // guard break against a blocker
                    return new FighterAction(Move.None, Strafe.None, turn, hit);
                case S.Retreat: return new FighterAction(Move.Back, Strafe.None, turn, Combat.None);
                default:
                    var move = BotUtil.InRange(o, cfg, 0.8f) ? Move.None : Move.Forward;
                    return new FighterAction(move, Strafe.None, turn, Combat.None);
            }
        }
    }
}
