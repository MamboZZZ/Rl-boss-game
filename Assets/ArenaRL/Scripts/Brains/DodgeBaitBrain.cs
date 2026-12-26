namespace ArenaRL
{
    /// Scripted player (D-013): one fixed trick, the same against every opponent.
    /// Dodge-bait, the student's rules (2026-12-24):
    ///   1. dodge as soon as they are in attack range, whether they attack or not
    ///   2. then hit back
    /// Until the next dodge is ready it stays out of their reach.
    public class DodgeBaitBrain : IFighterBrain
    {
        readonly ArenaConfig cfg;
        bool hitBack;      // from a dodge until the hit back has come out

        public DodgeBaitBrain(ArenaConfig cfg) { this.cfg = cfg; }
        public string Name => "Dodge-bait";
        public bool DecidesEveryStep => false;
        public void OnMatchStart(int seed) { hitBack = false; }

        public FighterAction Decide(in FighterObservation o)
        {
            var turn = BotUtil.TurnToward(o, cfg);

            // It gives up the hit back when it is hit itself, or when the next dodge is ready before the attack has started
            // (a dodge during its own wind-up would cancel the attack, D-019).
            if (o.selfState == CombatState.Dodging) hitBack = true;
            else if (o.selfState == CombatState.Recovery || o.selfState == CombatState.Hitstun ||
                     o.DodgeReady && o.selfState != CombatState.Windup) hitBack = false;

            // 2. Pressed during the dodge already, so the attack starts when it ends. It turns to them during the wind-up (D-029).
            if (hitBack)
            {
                var stepIn = BotUtil.InRange(o, cfg, 0.6f) ? Move.None : Move.Forward;   // stay close (the capsules touch at 1 m)
                bool hit = BotUtil.InRange(o, cfg, 1f) && o.AttackReady;   // once: pressed again it would become a combo (D-026)
                return new FighterAction(stepIn, Strafe.None, turn, hit ? Combat.Attack : Combat.None);
            }

            // 1. Forward past them on the side with more room, which stays close enough to hit back. Not in range yet: walk in.
            if (o.DodgeReady)
            {
                bool inRange = BotUtil.InRange(o, cfg, 1f);
                return new FighterAction(Move.Forward, inRange ? BotUtil.OpenSide(o) : Strafe.None, turn,
                                         inRange ? Combat.Dodge : Combat.None);
            }

            // Wait for the next dodge out of their reach.
            return new FighterAction(BotUtil.InRange(o, cfg, 1.3f) ? Move.Back : Move.None, Strafe.None, turn, Combat.None);
        }
    }
}
