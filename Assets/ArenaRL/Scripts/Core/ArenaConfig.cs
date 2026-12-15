using UnityEngine;

namespace ArenaRL
{
    /// Game rules shared by every fighter. All values are (proposed) until approved and logged in decisions.md.
    /// RQ3 varies some of them by ±20%, so every rule lives here and nowhere else.
    [CreateAssetMenu(menuName = "ArenaRL/Arena Config", fileName = "ArenaConfig")]
    public class ArenaConfig : ScriptableObject
    {
        /// Version of the game rules, written to every run's run.json and MatchLogs/index.csv. Change it with every rule decision.
        public const string RulesVersion = "v40";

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
        [Tooltip("Sideways speed; equal to moveSpeed so every direction is the same (D-035).")]
        public float strafeSpeed = 4f;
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

        [Header("Light combo N2-N4, D-026: all values (proposed)")]
        [Tooltip("Pressing attack again during a light attack's recovery (or within comboWindow after it) starts the next step. " +
                 "N1 uses the light attack values above. Index 0 = N2, 1 = N3, 2 = N4 (finisher). After N4 the chain starts again at N1.")]
        public float[] comboWindup = { 0.25f, 0.25f, 0.40f };
        public float[] comboActive = { 0.10f, 0.10f, 0.12f };
        public float[] comboRecovery = { 0.30f, 0.35f, 0.55f };
        public float[] comboDamage = { 10f, 12f, 18f };
        [Tooltip("Seconds after a light attack's recovery during which the next attack still continues the chain.")]
        public float comboWindow = 0.3f;

        [Header("Guard break, D-026 (proposed)")]
        [Tooltip("A heavy hit on a blocking defender (inside the block cone) staggers it: no move, turn, attack, block or dodge. " +
                 "1.2 s: just longer than the breaker's fastest light follow-up (heavy cooldown 1.2 - heavy wind-up 0.45 + light wind-up 0.3 + active 0.1 = 1.15 s), so a guard break can be punished.")]
        public float staggerDuration = 1.2f;

        [Header("Hit reaction, D-039 (proposed)")]
        [Tooltip("A clean (unblocked) hit that is not a guard break cancels the victim's attack (any phase, light or heavy; the cooldown " +
                 "stays spent) and stuns it: no move, turn, attack, block or dodge. 0.40 s = N1 active + recovery, so after a clean N1 both " +
                 "fighters are free at about the same time. No published value.")]
        public float hitstunDuration = 0.4f;
        [Tooltip("D-039 addendum: a light attack (N1-N4) whose active phase ends without contact (no hit, no block: out of range or " +
                 "dodged) recovers this much longer, so a whiff can be punished on reaction: 0.23 s reaction [115] + 0.30 s N1 wind-up = 0.53 s " +
                 "< 0.30 + 0.25 s. Heavy unchanged. No published value.")]
        public float missRecoveryExtra = 0.25f;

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

        /// Light combo steps (D-026): 0 = N1 (the light attack values), 1..3 = N2..N4.
        public const int ComboSteps = 4;
        public float LightWindup(int step) => step <= 0 ? attackWindup : comboWindup[step - 1];
        public float LightActive(int step) => step <= 0 ? attackActive : comboActive[step - 1];
        public float LightRecovery(int step) => step <= 0 ? attackRecovery : comboRecovery[step - 1];
        public float LightDamage(int step) => step <= 0 ? attackDamage : comboDamage[step - 1];
    }
}
