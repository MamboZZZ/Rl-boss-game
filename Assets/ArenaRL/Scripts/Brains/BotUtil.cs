namespace ArenaRL
{
    /// Small helpers shared by the scripted brains, so every bot steers the same way.
    public static class BotUtil
    {
        /// Degrees within which a bot counts as "facing" the opponent and stops turning. (proposed)
        public const float FaceDeadzone = 10f;

        public static Turn TurnToward(in FighterObservation o)
        {
            if (o.angleToOpp > FaceDeadzone) return Turn.Right;
            if (o.angleToOpp < -FaceDeadzone) return Turn.Left;
            return Turn.None;
        }

        public static bool InRange(in FighterObservation o, ArenaConfig cfg, float factor = 0.9f) =>
            o.distance <= cfg.attackRange * factor;

        public static bool Facing(in FighterObservation o, ArenaConfig cfg) =>
            System.Math.Abs(o.angleToOpp) <= cfg.attackConeDegrees * 0.5f * 0.8f;

        /// The opponent is attacking and close enough that the attack could reach me soon.
        public static bool Threatened(in FighterObservation o, ArenaConfig cfg) =>
            o.OppAttacking && o.distance <= cfg.attackRange * 1.3f;

        /// Threatened by a heavy attack, which a block cannot stop (D-020).
        public static bool ThreatenedHeavy(in FighterObservation o, ArenaConfig cfg) => Threatened(o, cfg) && o.oppHeavy;
    }
}
