using System;
using UnityEngine;

namespace ArenaRL
{
    /// A capsule fighter. It never reads input or decides anything itself: the MatchManager calls
    /// Decide / Act / ResolveHits in a fixed order every physics step, so a match is deterministic for a given seed.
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

        // Per-match statistics for the match log.
        public float DamageDealt { get; private set; }
        public int HitsLanded { get; private set; }
        public int HitsBlocked { get; private set; }

        /// Raised when this fighter's attack connects: (target, damage, wasBlocked).
        public event Action<Fighter, float, bool> HitLanded;

        CharacterController cc;
        int stateStepsLeft, stateStepsTotal;
        int attackCdSteps, dodgeCdSteps;
        bool hitApplied;
        bool requestUsed;          // attack/dodge fire once per decision, not every step the action is held
        Vector3 dodgeDirWorld;
        Vector3 lastPos;
        readonly float[] rays = new float[6];

        void Awake() { cc = GetComponent<CharacterController>(); }

        public void ResetFighter(Vector3 position, float yaw)
        {
            cc.enabled = false;                       // teleporting a CharacterController needs it disabled
            transform.SetPositionAndRotation(new Vector3(position.x, 1f, position.z), Quaternion.Euler(0f, yaw, 0f));
            cc.enabled = true;
            Hp = config.maxHp;
            State = CombatState.Idle;
            stateStepsLeft = stateStepsTotal = 0;
            attackCdSteps = dodgeCdSteps = 0;
            hitApplied = false;
            requestUsed = false;
            CurrentAction = FighterAction.Idle;
            Velocity = Vector3.zero;
            lastPos = transform.position;
            DamageDealt = 0f; HitsLanded = 0; HitsBlocked = 0;
        }

        public bool AttackAllowed => (State == CombatState.Idle || State == CombatState.Blocking) && attackCdSteps == 0;
        public bool DodgeAllowed => (State == CombatState.Idle || State == CombatState.Blocking) && dodgeCdSteps == 0;

        /// Step 1: ask the brain for a new action (only on decision steps).
        public void Decide(FighterObservation obs)
        {
            CurrentAction = Brain.Decide(obs);
            requestUsed = false;
        }

        /// Step 2: timers, state changes and movement.
        public void Act(float dt)
        {
            if (attackCdSteps > 0) attackCdSteps--;
            if (dodgeCdSteps > 0) dodgeCdSteps--;
            AdvanceTimedState();

            var a = CurrentAction;
            if (State == CombatState.Idle || State == CombatState.Blocking)
            {
                if (!requestUsed && a.combat == Combat.Attack && AttackAllowed)
                {
                    EnterTimed(CombatState.Windup, config.Steps(config.attackWindup));
                    attackCdSteps = config.Steps(config.attackCooldown);
                    requestUsed = true;
                }
                else if (!requestUsed && a.combat == Combat.Dodge && DodgeAllowed)
                {
                    EnterTimed(CombatState.Dodging, config.Steps(config.dodgeDuration));
                    dodgeCdSteps = config.Steps(config.dodgeCooldown);
                    dodgeDirWorld = DodgeDirection(a);
                    requestUsed = true;
                }
                else if (a.combat == Combat.Block) State = CombatState.Blocking;
                else if (State == CombatState.Blocking) State = CombatState.Idle;
            }

            Vector3 move = Vector3.zero;
            if (State == CombatState.Idle || State == CombatState.Blocking)
            {
                float turn = a.turn == Turn.Left ? -1f : a.turn == Turn.Right ? 1f : 0f;
                transform.Rotate(0f, turn * config.turnSpeed * dt, 0f);
                float fwd = a.move == Move.Forward ? 1f : a.move == Move.Back ? -1f : 0f;
                float side = a.strafe == Strafe.Right ? 1f : a.strafe == Strafe.Left ? -1f : 0f;
                move = transform.forward * fwd * config.moveSpeed + transform.right * side * config.strafeSpeed;
                if (State == CombatState.Blocking) move *= config.blockMoveMultiplier;
            }
            else if (State == CombatState.Dodging)
            {
                move = dodgeDirWorld * config.dodgeSpeed;
            }
            // Windup / Active / Recovery: committed, no movement or turning.

            cc.Move(move * dt);
            var p = transform.position;
            if (Mathf.Abs(p.y - 1f) > 1e-3f) { cc.enabled = false; p.y = 1f; transform.position = p; cc.enabled = true; }
            Velocity = (transform.position - lastPos) / dt;
            lastPos = transform.position;
        }

        /// Step 3: apply this fighter's hit, if its attack is in the active phase.
        public void ResolveHits()
        {
            if (State != CombatState.Active || hitApplied || Opponent == null) return;
            Vector3 toTarget = Opponent.transform.position - transform.position; toTarget.y = 0f;
            if (toTarget.magnitude > config.attackRange) return;
            if (Vector3.Angle(transform.forward, toTarget) > config.attackConeDegrees * 0.5f) return;
            if (Opponent.State == CombatState.Dodging) return;          // dodge = invulnerable

            bool blocked = Opponent.State == CombatState.Blocking &&
                           Vector3.Angle(Opponent.transform.forward, -toTarget) <= config.blockConeDegrees * 0.5f;
            float dmg = config.attackDamage * (blocked ? config.blockDamageFactor : 1f);
            Opponent.Hp = Mathf.Max(0f, Opponent.Hp - dmg);
            hitApplied = true;
            DamageDealt += dmg;
            if (blocked) HitsBlocked++; else HitsLanded++;
            HitLanded?.Invoke(Opponent, dmg, blocked);
        }

        public FighterObservation Observe(float timeLeftFrac)
        {
            var o = new FighterObservation();
            var op = Opponent;
            Vector3 rel = op.transform.position - transform.position; rel.y = 0f;
            Vector3 local = transform.InverseTransformDirection(rel);
            o.selfHpFrac = Hp / config.maxHp;
            o.oppHpFrac = op.Hp / config.maxHp;
            o.oppLocalPos = new Vector2(local.x, local.z);
            o.distance = rel.magnitude;
            o.angleToOpp = Vector3.SignedAngle(transform.forward, rel, Vector3.up);
            o.oppFacingMe = rel.sqrMagnitude > 1e-6f ? Vector3.Dot(op.transform.forward, -rel.normalized) : 0f;
            Vector3 lv = transform.InverseTransformDirection(op.Velocity);
            o.oppLocalVel = new Vector2(lv.x, lv.z);
            o.selfAttackCdFrac = attackCdSteps / (float)config.Steps(config.attackCooldown);
            o.selfDodgeCdFrac = dodgeCdSteps / (float)config.Steps(config.dodgeCooldown);
            o.selfState = State;
            o.oppState = op.State;
            o.oppStateProgress = op.StateProgress;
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
        public int AttackCooldownSteps => attackCdSteps;
        public int DodgeCooldownSteps => dodgeCdSteps;

        void EnterTimed(CombatState s, int steps)
        {
            State = s; stateStepsLeft = stateStepsTotal = steps;
            if (s == CombatState.Windup) hitApplied = false;
        }

        void AdvanceTimedState()
        {
            if (State != CombatState.Windup && State != CombatState.Active &&
                State != CombatState.Recovery && State != CombatState.Dodging) return;
            if (--stateStepsLeft > 0) return;
            switch (State)
            {
                case CombatState.Windup: EnterTimed(CombatState.Active, config.Steps(config.attackActive)); break;
                case CombatState.Active: EnterTimed(CombatState.Recovery, config.Steps(config.attackRecovery)); break;
                default: State = CombatState.Idle; stateStepsLeft = stateStepsTotal = 0; break;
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
