using UnityEngine;

namespace ArenaRL
{
    /// Small helpers shared by the scripted brains, so every bot steers the same way.
    public static class BotUtil
    {
        /// Player auto-face only (decides every step): stops turning within this many degrees. (proposed)
        public const float FaceDeadzone = 10f;

        /// Bots hold a turn for a whole decision, so one turn = turnSpeed × fixedDeltaTime × decisionPeriod (27° now).
        /// They turn only if that brings them closer to facing: |angle| > half a turn (13.5° now). (proposed)
        public static float BotFaceDeadzone(ArenaConfig cfg) => 0.5f * cfg.turnSpeed * Time.fixedDeltaTime * cfg.decisionPeriod;

        /// Scripted bots (FSM, BT, BT-WR).
        public static Turn TurnToward(in FighterObservation o, ArenaConfig cfg) => TurnWithin(o, BotFaceDeadzone(cfg));

        /// Player auto-face and helpers that decide every step.
        public static Turn TurnToward(in FighterObservation o) => TurnWithin(o, FaceDeadzone);

        static Turn TurnWithin(in FighterObservation o, float deadzone)
        {
            if (o.angleToOpp > deadzone) return Turn.Right;
            if (o.angleToOpp < -deadzone) return Turn.Left;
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

        /// D-026: my light attack is in recovery and another step can follow (pressing attack now queues it).
        public static bool ComboOpen(in FighterObservation o) =>
            o.selfState == CombatState.Recovery && !o.selfHeavy && o.selfComboStep < ArenaConfig.ComboSteps - 1;

        /// D-026: the opponent's guard is broken; it cannot act until the stagger ends.
        public static bool OppStaggered(in FighterObservation o) => o.oppState == CombatState.Staggered;

        // ---------- reading an attack through the reaction delay (D-040) ----------
        // A decision sees the opponent ReactionDelaySteps + 1 physics steps late, so a wind-up in view may already have
        // turned into a hit or a miss. These helpers bring the view forward to now, from the phase lengths in ArenaConfig.

        static int InfoAge(ArenaConfig cfg) => cfg.ReactionDelaySteps + 1;
        static int StepsLeft(in FighterObservation o, int total) => Mathf.RoundToInt((1f - o.oppStateProgress) * total);
        static int OppActive(in FighterObservation o, ArenaConfig cfg) =>
            cfg.Steps(o.oppHeavy ? cfg.heavyActive : cfg.LightActive(o.oppComboStep));

        /// Steps from now until the opponent's attack can hit: 0 = on this very step, negative = it has already begun to.
        public static int StepsToImpact(in FighterObservation o, ArenaConfig cfg)
        {
            if (o.oppState == CombatState.Windup)
                return StepsLeft(o, cfg.Steps(o.oppHeavy ? cfg.heavyWindup : cfg.LightWindup(o.oppComboStep))) - InfoAge(cfg);
            if (o.oppState == CombatState.Active)
                return StepsLeft(o, OppActive(o, cfg)) - OppActive(o, cfg) - InfoAge(cfg);
            return int.MaxValue;
        }

        /// An attack that can still hit me: close enough, and its active phase is not over yet.
        public static bool LiveThreat(in FighterObservation o, ArenaConfig cfg) =>
            Threatened(o, cfg) && StepsToImpact(o, cfg) + OppActive(o, cfg) > 0;

        /// Steps from now until the opponent can act again. missed: its light attack hit nothing, so it recovers longer (D-039).
        public static int StepsToFree(in FighterObservation o, ArenaConfig cfg, bool missed)
        {
            if (o.oppState == CombatState.Staggered) return StepsLeft(o, cfg.Steps(cfg.staggerDuration)) - InfoAge(cfg);
            int rec = cfg.Steps(o.oppHeavy ? cfg.heavyRecovery : cfg.LightRecovery(o.oppComboStep) + (missed ? cfg.missRecoveryExtra : 0f));
            if (o.OppAttacking) return StepsToImpact(o, cfg) + OppActive(o, cfg) + rec;
            return o.oppState == CombatState.Recovery ? StepsLeft(o, rec) - InfoAge(cfg) : 0;
        }

        /// D-036: the side with more room to the wall (sum of the two side wall rays), for a sideways dodge or step.
        public static Strafe OpenSide(in FighterObservation o) =>
            o.wallRays[1] + o.wallRays[2] >= o.wallRays[4] + o.wallRays[5] ? Strafe.Right : Strafe.Left;
    }
}
