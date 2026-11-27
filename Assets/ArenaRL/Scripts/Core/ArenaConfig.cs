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
        [Tooltip("Match length in seconds; a timeout is a draw.")]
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
        public float attackWindup = 0.2f;
        public float attackActive = 0.1f;
        public float attackRecovery = 0.3f;
        public float attackCooldown = 0.6f;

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
    }
}
