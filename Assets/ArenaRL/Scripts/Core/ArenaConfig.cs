using UnityEngine;

namespace ArenaRL
{
    /// Game rules shared by every fighter. All values are (proposed) until approved and logged in decisions.md.
    /// RQ3 varies some of them by ±20%, so every rule lives here and nowhere else.
    [CreateAssetMenu(menuName = "ArenaRL/Arena Config", fileName = "ArenaConfig")]
    public class ArenaConfig : ScriptableObject
    {
        [Header("Decisions")]
        [Tooltip("Physics steps between decisions. 5 steps at 0.02 s = 10 decisions/s ([14], [9]).")]
        public int decisionPeriod = 5;

        [Header("Arena")]
        public float arenaRadius = 8f;
        [Tooltip("Match length in seconds; at timeout more HP wins, equal HP is a draw (D-019).")]
        public float matchSeconds = 60f;

        [Header("Fighter")]
        public float maxHp = 100f;
        public float moveSpeed = 4f;
        public float strafeSpeed = 3f;
        [Tooltip("Degrees per second.")]
        public float turnSpeed = 270f;
        [Tooltip("Speed multiplier while blocking.")]
        public float blockMoveMultiplier = 0.5f;

        [Header("Attack")]
        public float attackDamage = 10f;
        public float attackRange = 2.0f;
        [Tooltip("Full angle of the hit cone in front of the attacker, degrees.")]
        public float attackConeDegrees = 90f;
        [Tooltip("0.30 s (D-020, proposed): above human simple reaction time (213-231 ms [115]); an AI (0.24 s delay + up to 0.1 s to its next decision) can block it only sometimes.")]
        public float attackWindup = 0.3f;
        public float attackActive = 0.1f;
        public float attackRecovery = 0.3f;
        public float attackCooldown = 0.6f;
        [Tooltip("Speed multiplier during wind-up and recovery (no turning). Dodge cancels the wind-up; the attack cooldown stays spent. (proposed, D-019)")]
        public float attackMoveMultiplier = 0.5f;

        [Header("Heavy attack (guard break), D-020: all values (proposed)")]
        [Tooltip("Goes through a block (full damage). An unblocked hit during its wind-up cancels it (cooldown stays spent).")]
        public float heavyDamage = 20f;
        [Tooltip("Longer than the mean human simple reaction time (213-231 ms [115]), so a person can see it coming.")]
        public float heavyWindup = 0.45f;
        public float heavyActive = 0.1f;
        public float heavyRecovery = 0.5f;
        [Tooltip("Shared attack cooldown after a heavy attack.")]
        public float heavyCooldown = 1.2f;

        [Header("Reaction delay (D-020)")]
        [Tooltip("Every non-human brain sees the opponent this many seconds late. 230 ms as in Blade & Soul [9]; rounded up to whole physics steps.")]
        public float reactionDelay = 0.23f;

        [Header("Block")]
        [Tooltip("Share of damage taken when a hit is blocked from the front (chip damage, so blocking forever is not safe).")]
        public float blockDamageFactor = 0.2f;
        [Tooltip("Full angle in front of the defender that a block covers, degrees.")]
        public float blockConeDegrees = 120f;

        [Header("Dodge")]
        public float dodgeDuration = 0.25f;
        public float dodgeSpeed = 9f;
        public float dodgeCooldown = 1.5f;

        public int Steps(float seconds) => Mathf.Max(1, Mathf.RoundToInt(seconds / Time.fixedDeltaTime));
        /// 0.23 s at 0.02 s per step = 11.5 steps, rounded up to 12 (0.24 s), so the delay is never shorter than the source value.
        public int ReactionDelaySteps => reactionDelay <= 0f ? 0 : Mathf.CeilToInt(reactionDelay / Time.fixedDeltaTime - 1e-4f);
        public float LongestCooldown => Mathf.Max(attackCooldown, heavyCooldown);
    }
}
