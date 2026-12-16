namespace ArenaRL
{
    /// The action space of the RL bosses, the same in training and in play: branches move 3, strafe 3, turn 3, combat 5.
    public static class RlActions
    {
        public static readonly int[] Branches = { 3, 3, 3, 5 };
        public const int CombatBranch = 3, CombatOffset = 9, Total = 14;

        /// Which combat options may be chosen, by Combat index. Attack, heavy and dodge are masked while their cooldown cannot
        /// end before the next decision, so a masked option would have done nothing. A light attack stays allowed during a
        /// light recovery, where it continues the combo (D-026).
        public static void AllowedCombat(in FighterObservation o, ArenaConfig cfg, bool[] allowed, bool attacksOn = true)
        {
            bool attackSoon = o.selfAttackCdFrac * cfg.Steps(cfg.LongestCooldown) < cfg.decisionPeriod + 0.5f;
            bool dodgeSoon = o.selfDodgeCdFrac * cfg.Steps(cfg.dodgeCooldown) < cfg.decisionPeriod + 0.5f;
            allowed[(int)Combat.None] = allowed[(int)Combat.Block] = true;
            allowed[(int)Combat.Attack] = attacksOn && (attackSoon || BotUtil.ComboOpen(o));
            allowed[(int)Combat.Heavy] = attacksOn && attackSoon;
            allowed[(int)Combat.Dodge] = dodgeSoon;
        }
    }
}
