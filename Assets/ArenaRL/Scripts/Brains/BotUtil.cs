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

        /// D-036: the side with more room to the wall (sum of the two side wall rays), for a sideways dodge or step.
        public static Strafe OpenSide(in FighterObservation o) =>
            o.wallRays[1] + o.wallRays[2] >= o.wallRays[4] + o.wallRays[5] ? Strafe.Right : Strafe.Left;
    }
}
