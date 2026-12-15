using UnityEngine;

namespace ArenaRL
{
    /// What one fighter is allowed to know. Every brain (player helpers, FSM, BT-WR, exploit players, RL agent)
    /// decides only from this, so all bosses get the same information (fairness rule).
    /// The opponent's cooldown timers are NOT included: a human cannot see them either.
    public struct FighterObservation
    {
        // Semantic values (used by scripted brains).
        public float selfHpFrac, oppHpFrac;
        public Vector2 oppLocalPos;      // opponent position in my local frame (x = right, y = forward), metres
        public float distance;           // metres
        public float angleToOpp;         // signed degrees from my forward to the opponent (+ = to my right)
        public float oppFacingMe;        // dot(opp forward, direction opp -> me), 1 = looking straight at me
        public Vector2 oppLocalVel;      // opponent velocity in my local frame, m/s
        public float selfAttackCdFrac, selfDodgeCdFrac; // 0 = ready
        public CombatState selfState, oppState;
        public float oppStateProgress;   // 0..1 progress through the opponent's current timed phase
        public bool selfHeavy, oppHeavy; // the current attack is a heavy one (D-020); visible to the opponent, like its wind-up
        public int selfComboStep;        // D-026: 0..3 = N1..N4 of my current light attack, or of the next one while the chain is open
        public int oppComboStep;         // D-026: 0..3 of the opponent's current light attack (each step looks different), 0 otherwise
        public float[] wallRays;         // distance to wall along fixed local directions, metres
        public float timeLeftFrac;

        public bool AttackReady => selfAttackCdFrac <= 0f;
        public bool DodgeReady => selfDodgeCdFrac <= 0f;
        public bool OppAttacking => oppState == CombatState.Windup || oppState == CombatState.Active;
        public bool OppHeavyAttacking => OppAttacking && oppHeavy;

        // Local directions of the wall rays: front, front-right, back-right, back, back-left, front-left.
        public static readonly float[] RayAngles = { 0f, 60f, 120f, 180f, 240f, 300f };

        public const int VectorSize = 2 + 2 + 1 + 2 + 1 + 2 + 2 + CombatStates.Count * 2 + 1 + 2 + 2 + 6 + 1;   // 40 (D-039; 38 in D-026)

        /// Normalised vector for the RL agent. Scales come from the arena config so RQ3 changes stay in range.
        public void WriteTo(float[] v, ArenaConfig cfg)
        {
            float diameter = cfg.arenaRadius * 2f;
            int i = 0;
            v[i++] = selfHpFrac; v[i++] = oppHpFrac;
            v[i++] = oppLocalPos.x / diameter; v[i++] = oppLocalPos.y / diameter;
            v[i++] = distance / diameter;
            v[i++] = Mathf.Sin(angleToOpp * Mathf.Deg2Rad); v[i++] = Mathf.Cos(angleToOpp * Mathf.Deg2Rad);
            v[i++] = oppFacingMe;
            v[i++] = oppLocalVel.x / cfg.dodgeSpeed; v[i++] = oppLocalVel.y / cfg.dodgeSpeed;
            v[i++] = selfAttackCdFrac; v[i++] = selfDodgeCdFrac;
            for (int s = 0; s < CombatStates.Count; s++) v[i++] = (int)selfState == s ? 1f : 0f;
            for (int s = 0; s < CombatStates.Count; s++) v[i++] = (int)oppState == s ? 1f : 0f;
            v[i++] = oppStateProgress;
            v[i++] = selfHeavy ? 1f : 0f; v[i++] = oppHeavy ? 1f : 0f;
            v[i++] = selfComboStep / 3f; v[i++] = oppComboStep / 3f;
            for (int r = 0; r < 6; r++) v[i++] = wallRays[r] / diameter;
            v[i++] = timeLeftFrac;
        }
    }
}
