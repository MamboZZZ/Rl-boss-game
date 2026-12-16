namespace ArenaRL
{
    /// Basic baseline (D-014; two fixes in D-040): a finite-state machine Chase → Attack → Retreat, with Block and Evade.
    /// - Light-attack threat: Block. Heavy-attack threat (a block cannot stop it, D-020): Evade (dodge back), or Block
    ///   if the dodge is on cooldown, which gets it guard-broken (D-026 addendum).
    /// - Attack: heavy against a blocking opponent (guard break), light otherwise (D-020).
    /// - Combo (D-026, D-036): it keeps pressing attack through the light combo while the opponent is in range and
    ///   not blocking, or while the opponent is staggered; otherwise it retreats after one hit.
    /// Deterministic: the same situation always gives the same action. It never strafes or feints (one level, D-014).
    public class FsmBrain : IFighterBrain
    {
        public enum S { Chase, Attack, Retreat, Block, Evade }

        readonly ArenaConfig cfg;
        public S state;
        int retreatLeft;

        /// Decisions spent backing off after an attack. (proposed; 0 to 10 all beat Random 400 of 400, D-040)
        public int retreatDecisions = 4;

        public FsmBrain(ArenaConfig cfg) { this.cfg = cfg; }
        public string Name => "FSM";
        public bool DecidesEveryStep => false;
        public void OnMatchStart(int seed) { state = S.Chase; retreatLeft = 0; }

        static bool SelfAttacking(in FighterObservation o) =>
            o.selfState == CombatState.Windup || o.selfState == CombatState.Active || o.selfState == CombatState.Recovery;

        public FighterAction Decide(in FighterObservation o)
        {
            // Transitions
            if (BotUtil.Threatened(o, cfg) && state != S.Attack && state != S.Evade)
            {
                if (BotUtil.ThreatenedHeavy(o, cfg) && o.DodgeReady) state = S.Evade;
                else state = S.Block;
            }
            switch (state)
            {
                case S.Block:
                    if (!o.OppAttacking) state = S.Chase;
                    break;
                case S.Evade:
                    if (o.selfState != CombatState.Dodging && !o.DodgeReady) { state = S.Retreat; retreatLeft = retreatDecisions; }
                    else if (!BotUtil.ThreatenedHeavy(o, cfg)) state = S.Chase;   // D-040: the threat is over and it never dodged
                    break;
                case S.Chase:
                    if (BotUtil.InRange(o, cfg) && BotUtil.Facing(o, cfg) && o.AttackReady) state = S.Attack;
                    break;
                case S.Attack:
                    // D-040: hit out of its attack, with the opponent now out of reach: chase again instead of swinging at air.
                    if (!SelfAttacking(o) && !(BotUtil.InRange(o, cfg, 1f) && BotUtil.Facing(o, cfg))) { state = S.Chase; break; }
                    if (BotUtil.InRange(o, cfg) && (BotUtil.OppStaggered(o) ||
                        (BotUtil.ComboOpen(o) && o.oppState != CombatState.Blocking))) break;   // keep the combo going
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
