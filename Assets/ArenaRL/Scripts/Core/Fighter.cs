using System;
using UnityEngine;

namespace ArenaRL
{
    /// A capsule fighter. It never reads input or decides anything itself: the MatchManager calls
    /// Decide / Act / ComputeHit / ApplyHit / ApplyReaction in a fixed order every physics step, so a match is deterministic
    /// for a given seed.
    [RequireComponent(typeof(CharacterController))]
    public class Fighter : MonoBehaviour
    {
        public int teamId;
        public ArenaConfig config;
        public LayerMask wallMask;

        public Fighter Opponent { get; set; }
        public IFighterBrain Brain { get; set; }

        public float Hp { get; private set; }
        public CombatState State { get; private set; }
        public FighterAction CurrentAction { get; private set; }
        public Vector3 Velocity { get; private set; }
        public bool IsDead => Hp <= 0f;
        /// True while the current attack (wind-up, active, recovery) is a heavy one (D-020).
        public bool AttackIsHeavy { get; private set; }
        /// Light combo (D-026): 0..3 = N1..N4 of the current (or last) light attack.
        public int ComboStep { get; private set; }

        // Per-match statistics for the match log.
        public float DamageDealt { get; private set; }
        public int HitsLanded { get; private set; }
        public int HitsBlocked { get; private set; }
        /// Attacks whose active phase ended without contact (the miss penalty of RL-[50], D-040).
        public int AttacksMissed { get; private set; }
        /// Heavy hits that broke the opponent's guard and staggered it (D-026).
        public int GuardBreaks { get; private set; }
        /// Post-match summary only (D-038): attacks started, dodges, and the longest light combo that landed (1..4).
        public int LightAttacks { get; private set; }
        public int HeavyAttacks { get; private set; }
        public int Dodges { get; private set; }
        public int BestCombo { get; private set; }

        /// Raised on the defender when a heavy hit breaks its guard (D-026).
        public event Action GuardBroken;

        /// Raised when this fighter's attack connects: (target, damage, wasBlocked).
        public event Action<Fighter, float, bool> HitLanded;

        CharacterController cc;
        int stateStepsLeft, stateStepsTotal;
        int attackCdSteps, dodgeCdSteps;
        int chainStepsLeft;        // D-026: > 0 while the next light attack continues the combo
        bool bufferedAttack;       // D-026: attack pressed during a light recovery; starts the next step when recovery ends
        bool hitApplied;
        bool requestUsed;          // attack/dodge fire once per decision, not every step the action is held
        Vector3 dodgeDirWorld;
        Vector3 lastPos;
        System.Random windupRng = new System.Random(0);
        readonly float[] rays = new float[6];

        // View only (D-021): the pose before the last physics step, so the picture can be drawn between two steps.
        Vector3 prevPos;
        Quaternion prevRot = Quaternion.identity;
        float actFixedTime = -1f;

        /// Player vs AI with mouse aim (D-021): the yaw the player looks at. The fighter faces it directly when turning is
        /// allowed (idle or blocking), instead of using the turn action. Always null for bots and the RL agent.
        public float? AimYaw { get; private set; }

        void Awake() { cc = GetComponent<CharacterController>(); }

        /// seed: draws the light wind-ups of this match (D-041). Every match and training episode must pass its own; only the
        /// menu and the screenshot tools leave it out.
        public void ResetFighter(Vector3 position, float yaw, int seed = 0)
        {
            windupRng = new System.Random(Scramble(seed));
            cc.enabled = false;                       // teleporting a CharacterController needs it disabled
            transform.SetPositionAndRotation(new Vector3(position.x, 1f, position.z), Quaternion.Euler(0f, yaw, 0f));
            cc.enabled = true;
            Hp = config.maxHp;
            State = CombatState.Idle;
            stateStepsLeft = stateStepsTotal = 0;
            attackCdSteps = dodgeCdSteps = 0;
            hitApplied = false; pending = default;
            requestUsed = false;
            CurrentAction = FighterAction.Idle;
            Velocity = Vector3.zero;
            lastPos = transform.position;
            prevPos = transform.position; prevRot = transform.rotation; actFixedTime = -1f;
            AimYaw = null;
            DamageDealt = 0f; HitsLanded = 0; HitsBlocked = 0; GuardBreaks = 0; AttacksMissed = 0;
            LightAttacks = HeavyAttacks = Dodges = BestCombo = 0;
            AttackIsHeavy = false;
            ComboStep = 0; chainStepsLeft = 0; bufferedAttack = false;
            historyHead = -1; historyCount = 0;
            RecordSnapshot();                        // the spawn is what the opponent "remembers" for the first steps
        }

        public bool AttackAllowed => (State == CombatState.Idle || State == CombatState.Blocking) && attackCdSteps == 0;
        /// Dodge is also allowed during wind-up: it cancels the attack (D-019). Active and recovery stay committed.
        public bool DodgeAllowed => (State == CombatState.Idle || State == CombatState.Blocking || State == CombatState.Windup) && dodgeCdSteps == 0;

        /// Step 1: ask the brain for a new action (only on decision steps).
        public void Decide(FighterObservation obs)
        {
            CurrentAction = Brain.Decide(obs);
            AimYaw = Brain is IAimSource aim ? aim.AimYaw : null;
            requestUsed = false;
        }

        /// D-035 (student, 2026-12-08): the same speed in every direction. The input direction is normalised first, so a
        /// diagonal (forward + strafe) is not faster than straight; strafeSpeed equals moveSpeed by default.
        Vector3 Planar(float fwd, float side)
        {
            var d = new Vector2(side, fwd);
            if (d.sqrMagnitude > 1f) d.Normalize();
            return transform.forward * (d.y * config.moveSpeed) + transform.right * (d.x * config.strafeSpeed);
        }

        /// Step 2: timers, state changes and movement.
        public void Act(float dt)
        {
            prevPos = transform.position; prevRot = transform.rotation; actFixedTime = Time.fixedTime;
            if (attackCdSteps > 0) attackCdSteps--;
            if (dodgeCdSteps > 0) dodgeCdSteps--;
            if (chainStepsLeft > 0 && (State == CombatState.Idle || State == CombatState.Blocking) && --chainStepsLeft == 0) bufferedAttack = false;
            AdvanceTimedState();

            var a = CurrentAction;
            if (State == CombatState.Idle || State == CombatState.Blocking)
            {
                bool wantLight = bufferedAttack || (!requestUsed && a.combat == Combat.Attack);
                bool wantHeavy = !bufferedAttack && !requestUsed && a.combat == Combat.Heavy;
                if ((wantLight || wantHeavy) && AttackAllowed)
                {
                    AttackIsHeavy = wantHeavy;
                    // Combo (D-026): a light attack inside the chain window is the next step; anything else starts at N1.
                    ComboStep = !AttackIsHeavy && chainStepsLeft > 0 ? ComboStep + 1 : 0;
                    chainStepsLeft = 0; bufferedAttack = false;
                    EnterTimed(CombatState.Windup, WindupSteps());
                    attackCdSteps = config.Steps(AttackIsHeavy ? config.heavyCooldown : config.attackCooldown);
                    if (AttackIsHeavy) HeavyAttacks++; else LightAttacks++;
                    requestUsed = true;
                }
                else if (!requestUsed && a.combat == Combat.Dodge && DodgeAllowed)
                {
                    EnterTimed(CombatState.Dodging, config.Steps(config.dodgeDuration));
                    dodgeCdSteps = config.Steps(config.dodgeCooldown);
                    dodgeDirWorld = DodgeDirection(a);
                    chainStepsLeft = 0; bufferedAttack = false;
                    Dodges++;
                    requestUsed = true;
                }
                else if (a.combat == Combat.Block) State = CombatState.Blocking;
                else if (State == CombatState.Blocking) State = CombatState.Idle;
            }
            else if (State == CombatState.Windup && !requestUsed && a.combat == Combat.Dodge && DodgeAllowed)
            {
                // Dodge-cancel: the attack is dropped, its cooldown is not refunded (so a feint has a cost).
                AttackIsHeavy = false;
                EnterTimed(CombatState.Dodging, config.Steps(config.dodgeDuration));
                dodgeCdSteps = config.Steps(config.dodgeCooldown);
                dodgeDirWorld = DodgeDirection(a);
                Dodges++;
                requestUsed = true;
            }
            else if (State == CombatState.Recovery && !AttackIsHeavy && ComboStep < ArenaConfig.ComboSteps - 1 &&
                     !requestUsed && a.combat == Combat.Attack)
            {
                // Combo input (D-026): pressing attack during a light recovery queues the next step for when recovery ends.
                bufferedAttack = true;
                requestUsed = true;
            }

            Vector3 move = Vector3.zero;
            if (State == CombatState.Idle || State == CombatState.Blocking)
            {
                if (AimYaw.HasValue) transform.rotation = Quaternion.Euler(0f, AimYaw.Value, 0f);
                else
                {
                    float turn = a.turn == Turn.Left ? -1f : a.turn == Turn.Right ? 1f : 0f;
                    transform.Rotate(0f, turn * config.turnSpeed * dt, 0f);
                }
                float fwd = a.move == Move.Forward ? 1f : a.move == Move.Back ? -1f : 0f;
                float side = a.strafe == Strafe.Right ? 1f : a.strafe == Strafe.Left ? -1f : 0f;
                move = Planar(fwd, side);
                if (State == CombatState.Blocking) move *= config.blockMoveMultiplier;
            }
            else if (State == CombatState.Windup || State == CombatState.Recovery)
            {
                // Slow step-in or step-back while winding up or recovering.
                // D-029 (student, 2026-12-05): turning is allowed in the wind-up only, at the normal turn speed for every
                // fighter (the player's mouse aim is limited to the same speed here), so each hit of a combo can be re-aimed.
                // Active and recovery stay locked: the cut keeps its direction and a missed attack can still be punished.
                if (State == CombatState.Windup)
                {
                    if (AimYaw.HasValue)
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0f, AimYaw.Value, 0f), config.turnSpeed * dt);
                    else
                    {
                        float turn = a.turn == Turn.Left ? -1f : a.turn == Turn.Right ? 1f : 0f;
                        transform.Rotate(0f, turn * config.turnSpeed * dt, 0f);
                    }
                }
                float fwd = a.move == Move.Forward ? 1f : a.move == Move.Back ? -1f : 0f;
                float side = a.strafe == Strafe.Right ? 1f : a.strafe == Strafe.Left ? -1f : 0f;
                move = Planar(fwd, side) * config.attackMoveMultiplier;
            }
            else if (State == CombatState.Dodging)
            {
                move = dodgeDirWorld * config.dodgeSpeed;
            }
            // Active (0.1 s): committed, no movement or turning.

            cc.Move(move * dt);
            var p = transform.position;
            if (Mathf.Abs(p.y - 1f) > 1e-3f) { cc.enabled = false; p.y = 1f; transform.position = p; cc.enabled = true; }
            Velocity = (transform.position - lastPos) / dt;
            lastPos = transform.position;
        }

        // D-039: hits are resolved in three passes over both fighters (MatchManager.SimStep): compute both hits from the
        // state after both moved, then apply both (HP, stats, events), then both reactions. So the A/B order changes nothing.
        struct PendingHit { public bool hit, blocked, guardBreak, heavy; public float dmg; public int comboStep; }
        PendingHit pending;

        /// Step 3a: work out this fighter's hit, if its attack is in the active phase. Changes nothing on the opponent.
        public void ComputeHit()
        {
            pending = default;
            if (State != CombatState.Active || hitApplied || Opponent == null) return;
            Vector3 toTarget = Opponent.transform.position - transform.position; toTarget.y = 0f;
            if (toTarget.magnitude > config.attackRange) return;
            if (Vector3.Angle(transform.forward, toTarget) > config.attackConeDegrees * 0.5f) return;
            if (Opponent.State == CombatState.Dodging) return;          // dodge = invulnerable

            // A heavy attack goes through a block (guard break, D-020) and staggers the defender (D-026);
            // a light one is reduced to chip damage.
            bool inGuard = Opponent.State == CombatState.Blocking &&
                           Vector3.Angle(Opponent.transform.forward, -toTarget) <= config.blockConeDegrees * 0.5f;
            bool blocked = !AttackIsHeavy && inGuard;
            pending = new PendingHit
            {
                hit = true, blocked = blocked, guardBreak = AttackIsHeavy && inGuard, heavy = AttackIsHeavy, comboStep = ComboStep,
                dmg = (AttackIsHeavy ? config.heavyDamage : config.LightDamage(ComboStep)) * (blocked ? config.blockDamageFactor : 1f)
            };
            hitApplied = true;
        }

        /// Step 3b: damage, statistics and the HitLanded event.
        public void ApplyHit()
        {
            if (!pending.hit) return;
            Opponent.Hp = Mathf.Max(0f, Opponent.Hp - pending.dmg);
            DamageDealt += pending.dmg;
            if (pending.blocked) HitsBlocked++; else HitsLanded++;
            if (!pending.blocked && !pending.heavy) BestCombo = Mathf.Max(BestCombo, pending.comboStep + 1);
            HitLanded?.Invoke(Opponent, pending.dmg, pending.blocked);
        }

        /// Step 3c: the opponent's reaction. A guard break staggers it (D-026); any other clean hit stuns it (D-039).
        public void ApplyReaction()
        {
            if (!pending.hit) return;
            var h = pending; pending = default;
            if (Opponent.IsDead || h.blocked) return;
            if (h.guardBreak) { Opponent.Stagger(); GuardBreaks++; }
            else Opponent.Hitstun();
        }

        /// Guard broken (D-026): no action at all for staggerDuration.
        void Stagger()
        {
            AttackIsHeavy = false; chainStepsLeft = 0; bufferedAttack = false;
            EnterTimed(CombatState.Staggered, config.Steps(config.staggerDuration));
            GuardBroken?.Invoke();
        }

        /// Hit reaction (D-039): the current attack (any phase, light or heavy) and a queued combo step are dropped; the
        /// cooldown stays spent. A new clean hit restarts the stun. A guard-break stagger is not shortened by a later hit.
        void Hitstun()
        {
            if (State == CombatState.Staggered) return;
            AttackIsHeavy = false; chainStepsLeft = 0; bufferedAttack = false;
            EnterTimed(CombatState.Hitstun, config.Steps(config.hitstunDuration));
        }

        // ---------- what the other fighter can see, with a reaction delay (D-020) ----------

        public struct Snapshot
        {
            public Vector3 pos, fwd, vel;
            public float hp, progress;
            public CombatState state;
            public bool heavy;
            public int comboStep;      // D-026: step of the current light attack, 0 otherwise
        }

        const int HistoryLength = 64;
        readonly Snapshot[] history = new Snapshot[HistoryLength];
        int historyHead = -1, historyCount;

        /// Called by the MatchManager once per physics step, after hits are resolved.
        public void RecordSnapshot()
        {
            historyHead = (historyHead + 1) % HistoryLength;
            history[historyHead] = new Snapshot
            {
                pos = transform.position, fwd = transform.forward, vel = Velocity, hp = Hp,
                progress = StateProgress, state = State, heavy = AttackIsHeavy && IsAttacking,
                comboStep = IsAttacking && !AttackIsHeavy ? ComboStep : 0
            };
            historyCount = Mathf.Min(historyCount + 1, HistoryLength);
        }

        /// This fighter as it was `stepsAgo` steps ago (0 = now). Early in a match it returns the oldest record (the spawn).
        public Snapshot Past(int stepsAgo)
        {
            if (historyCount == 0) RecordSnapshot();
            stepsAgo = Mathf.Clamp(stepsAgo, 0, historyCount - 1);
            return history[(historyHead - stepsAgo + HistoryLength) % HistoryLength];
        }

        public bool IsAttacking => State == CombatState.Windup || State == CombatState.Active || State == CombatState.Recovery;

        /// delaySteps: how old the opponent information is (D-020 reaction delay; 0 for a human, who has their own).
        /// Own state, cooldowns and wall rays are always current: a fighter knows itself.
        public FighterObservation Observe(float timeLeftFrac, int delaySteps = 0)
        {
            var o = new FighterObservation();
            var op = Opponent.Past(delaySteps);
            Vector3 rel = op.pos - transform.position; rel.y = 0f;
            Vector3 local = transform.InverseTransformDirection(rel);
            o.selfHpFrac = Hp / config.maxHp;
            o.oppHpFrac = op.hp / config.maxHp;
            o.oppLocalPos = new Vector2(local.x, local.z);
            o.distance = rel.magnitude;
            o.angleToOpp = Vector3.SignedAngle(transform.forward, rel, Vector3.up);
            o.oppFacingMe = rel.sqrMagnitude > 1e-6f ? Vector3.Dot(op.fwd, -rel.normalized) : 0f;
            Vector3 lv = transform.InverseTransformDirection(op.vel);
            o.oppLocalVel = new Vector2(lv.x, lv.z);
            o.selfAttackCdFrac = attackCdSteps / (float)config.Steps(config.LongestCooldown);
            o.selfDodgeCdFrac = dodgeCdSteps / (float)config.Steps(config.dodgeCooldown);
            o.selfState = State;
            o.selfHeavy = AttackIsHeavy && IsAttacking;
            o.oppState = op.state;
            o.oppStateProgress = op.progress;
            o.oppHeavy = op.heavy;
            o.selfComboStep = IsAttacking && !AttackIsHeavy ? ComboStep : chainStepsLeft > 0 ? ComboStep + 1 : 0;
            o.oppComboStep = op.comboStep;
            float maxDist = config.arenaRadius * 2f;
            Vector3 origin = transform.position;
            for (int r = 0; r < 6; r++)
            {
                Vector3 dir = Quaternion.Euler(0f, FighterObservation.RayAngles[r], 0f) * transform.forward;
                rays[r] = Physics.Raycast(origin, dir, out var hit, maxDist, wallMask, QueryTriggerInteraction.Ignore) ? hit.distance : maxDist;
            }
            o.wallRays = (float[])rays.Clone();
            o.timeLeftFrac = timeLeftFrac;
            return o;
        }

        public float StateProgress => stateStepsTotal > 0 ? 1f - stateStepsLeft / (float)stateStepsTotal : 0f;

        // ---------- view only (D-021): render between physics steps ([121], [122]) ----------
        bool SteppedLast => actFixedTime == Time.fixedTime;
        /// How far this frame is past the last physics step, 0..1. When the last step did not move this fighter (menu,
        /// pause, between matches, hit stop) it is 1, so the picture holds still instead of swinging between two old poses.
        public float RenderAlpha => SteppedLast ? Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime) : 1f;
        public Vector3 RenderPosition => Vector3.Lerp(prevPos, transform.position, RenderAlpha);
        public Quaternion RenderRotation => Quaternion.Slerp(prevRot, transform.rotation, RenderAlpha);
        /// StateProgress drawn one step late like the position, so pose and place stay in sync.
        public float RenderProgress => stateStepsTotal > 0 && SteppedLast
            ? Mathf.Clamp01(1f - (stateStepsLeft + 1f - RenderAlpha) / stateStepsTotal) : StateProgress;
        public int AttackCooldownSteps => attackCdSteps;
        public int DodgeCooldownSteps => dodgeCdSteps;

        void EnterTimed(CombatState s, int steps)
        {
            State = s; stateStepsLeft = stateStepsTotal = steps;
            if (s == CombatState.Windup) hitApplied = false;
        }

        void AdvanceTimedState()
        {
            if (State != CombatState.Windup && State != CombatState.Active && State != CombatState.Recovery &&
                State != CombatState.Dodging && State != CombatState.Staggered && State != CombatState.Hitstun) return;
            if (--stateStepsLeft > 0) return;
            switch (State)
            {
                case CombatState.Windup: EnterTimed(CombatState.Active, config.Steps(AttackIsHeavy ? config.heavyActive : config.LightActive(ComboStep))); break;
                case CombatState.Active:
                    if (!hitApplied) AttacksMissed++;
                    // D-039 addendum: a missed light attack (no hit and no block, hitApplied still false) recovers longer.
                    float rec = AttackIsHeavy ? config.heavyRecovery : config.LightRecovery(ComboStep) + (hitApplied ? 0f : config.missRecoveryExtra);
                    EnterTimed(CombatState.Recovery, config.Steps(rec)); break;
                default:
                    // After a light attack the chain stays open for comboWindow, except after the finisher N4 (D-026).
                    if (State == CombatState.Recovery && !AttackIsHeavy && ComboStep < ArenaConfig.ComboSteps - 1)
                        chainStepsLeft = config.Steps(config.comboWindow);
                    else if (State == CombatState.Recovery) { chainStepsLeft = 0; bufferedAttack = false; }
                    State = CombatState.Idle; stateStepsLeft = stateStepsTotal = 0; AttackIsHeavy = false; break;
            }
        }

        /// D-041: each N1 draws its length, for humans and AI alike. N2-N4 and the heavy attack have one fixed length.
        int WindupSteps()
        {
            if (AttackIsHeavy) return config.Steps(config.heavyWindup);
            int n = config.Steps(config.LightWindup(ComboStep)), spread = config.WindupSpreadSteps;
            return ComboStep == 0 ? n + windupRng.Next(-spread, spread + 1) : n;
        }

        /// The brain gets the same match seed, and System.Random gives related numbers for related seeds. Mixing the bits first
        /// (the MurmurHash3 finalizer) keeps the wind-ups independent of the brain's own draws.
        static int Scramble(int seed)
        {
            unchecked
            {
                uint h = (uint)(seed ^ 0x2f6e2b1);
                h ^= h >> 16; h *= 0x85ebca6bu; h ^= h >> 13; h *= 0xc2b2ae35u; h ^= h >> 16;
                return (int)h;
            }
        }

        Vector3 DodgeDirection(FighterAction a)
        {
            float fwd = a.move == Move.Forward ? 1f : a.move == Move.Back ? -1f : 0f;
            float side = a.strafe == Strafe.Right ? 1f : a.strafe == Strafe.Left ? -1f : 0f;
            Vector3 d = transform.forward * fwd + transform.right * side;
            return d.sqrMagnitude > 0f ? d.normalized : -transform.forward;   // no direction = dodge backwards
        }
    }
}
