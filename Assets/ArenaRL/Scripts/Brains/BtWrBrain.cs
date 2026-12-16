using System;
using ArenaRL.BT;

namespace ArenaRL
{
    /// Every number of BT-WR (D-040). Each group below is one choice; its weights are drawn against each other.
    /// The groups marked "tuned" come from the search in tools/tuning (planning repo), which plays against Random and FSM only
    /// (D-013). The other groups hardly change the result against those two, so they keep their design values. (proposed)
    [Serializable]
    public class BtWrWeights
    {
        [UnityEngine.Tooltip("Anti-repeat: the same option at most this many times in a row.")]
        public int maxRepeat = 2;
        [UnityEngine.Tooltip("Tuned. Decisions a neutral choice (strafe, wait, approach) is kept; 3 = 0.3 s.")]
        public int hold = 6;
        [UnityEngine.Tooltip("Tuned. It starts an attack within reach × attack range; above 1 it counts on the step-in.")]
        public float reach = 1.3f;

        [UnityEngine.Header("A light attack is about to hit me (tuned)")] public float threatBlock = 0.1f, threatDodge = 0.6f, threatDodgeSide = 0.3f;
        [UnityEngine.Header("A heavy attack is about to hit me")] public float heavyDodge = 0.45f, heavyDodgeSide = 0.45f, heavyBackstep = 0.1f;
        [UnityEngine.Header("I am winding up, but their attack lands first (tuned)")] public float outpacedDodge = 0.75f, outpacedCommit = 0.25f;
        [UnityEngine.Header("They missed, or their guard is broken (tuned)")] public float punishLight = 0.35f, punishHeavy = 0.65f;
        [UnityEngine.Header("Their light attack touched me and the combo can go on (tuned)")] public float escapeBlock = 0.25f, escapeDodge = 0.1f, escapeBackstep = 0.5f, escapeAttack = 0.15f;
        [UnityEngine.Header("My light attack landed, combo open (tuned)")] public float comboContinue = 0.65f, comboHeavy = 0.15f, comboGuard = 0.2f;
        [UnityEngine.Header("In reach, attack ready, they are blocking")] public float vsBlockHeavy = 0.5f, vsBlockFeint = 0.2f, vsBlockStrafe = 0.3f;
        [UnityEngine.Header("In reach, attack ready (tuned)")] public float attackLight = 0.45f, attackHeavy = 0.1f, attackStrafe = 0.25f, attackFeint = 0.2f;
        [UnityEngine.Header("In reach, attack not ready or not facing")] public float waitBlock = 0.4f, waitStrafe = 0.4f, waitBackstep = 0.2f;
        [UnityEngine.Header("Out of reach")] public float approachStraight = 0.6f, approachArc = 0.4f;
    }

    /// Best-practice baseline (D-014, rebuilt in D-040): a behavior tree whose choices are weighted-random with an
    /// anti-repeat rule. With randomized = false the same tree is the plain BT (always the heaviest option).
    /// It knows what every brain knows: the observation and the rules. From the age of its view (the reaction delay) and the
    /// phase lengths it works out whether an attack in view can still hit, has already missed, or leaves the opponent open.
    public class BtWrBrain : IFighterBrain
    {
        readonly Context ctx = new Context();
        readonly Node root;
        readonly WeightedChoice[] choices;

        // Memory between decisions, all of it taken from the observation.
        bool feintStarted;       // set by the Feint leaf
        bool cancelNow;          // this decision: my wind-up is a feint, so dodge out of it (D-019)
        bool touched;            // the opponent's attack in view hit me, or I blocked it
        int selfAge;             // decisions in a row in the same own state, this one included
        float oppHpAtAttack;     // opponent HP in view when my current attack began
        float lastHp;
        FighterObservation last;

        public BtWrBrain(ArenaConfig cfg, BtWrWeights w, bool randomized = true)
        {
            ctx.cfg = cfg; ctx.randomized = randomized; ctx.rng = new Random(0);
            const int WholeSituation = 99;                 // one draw per situation
            float closeEnough = 0.6f * cfg.attackRange;    // step in until about 1.2 m (the capsules touch at 1 m)

            // ---- leaves ----
            FighterAction Make(Context x, Move m, Strafe s, Combat c) => new FighterAction(m, s, BotUtil.TurnToward(x.obs, x.cfg), c);
            ActionLeaf Act(string n, Move m, Strafe s, Combat c) => new ActionLeaf(n, x => Make(x, m, s, c));
            Move StepIn(Context x) => x.obs.distance > closeEnough ? Move.Forward : Move.None;
            ActionLeaf Strike(string n, Combat c) => new ActionLeaf(n, x => Make(x, StepIn(x), Strafe.None, c));
            // Dodges: straight back, or forward past the opponent on the side with more room, which stays close enough to
            // punish a miss. With the dodge on cooldown it does `other` instead.
            ActionLeaf DodgeBack(Combat other) => new ActionLeaf("Dodge", x =>
                Make(x, Move.Back, Strafe.None, x.obs.DodgeReady ? Combat.Dodge : other));
            ActionLeaf DodgeSide(Combat other) => new ActionLeaf("DodgeSide", x => x.obs.DodgeReady
                ? Make(x, Move.Forward, BotUtil.OpenSide(x.obs), Combat.Dodge) : Make(x, Move.Back, Strafe.None, other));
            var block = Act("Block", Move.None, Strafe.None, Combat.Block);
            var backstep = Act("Backstep", Move.Back, Strafe.None, Combat.None);
            var strafeL = Act("StrafeL", Move.None, Strafe.Left, Combat.None);
            var strafeR = Act("StrafeR", Move.None, Strafe.Right, Combat.None);
            var light = Strike("Light", Combat.Attack);
            var heavy = Strike("Heavy", Combat.Heavy);
            var keepGoing = Strike("KeepGoing", Combat.None);
            // Feint: start a light attack; the FeintCancel branch dodges out of its wind-up at the next decision.
            // With the dodge on cooldown it could not be cancelled, so it steps back instead.
            var feint = new ActionLeaf("Feint", x =>
            {
                if (!x.obs.DodgeReady) return Make(x, Move.Back, Strafe.None, Combat.None);
                feintStarted = true;
                return Make(x, StepIn(x), Strafe.None, Combat.Attack);
            });
            // A heavy needs 0.45 s: only if the opponent stays open that long, otherwise a light attack.
            var heavyIfTime = new ActionLeaf("Heavy", x => Make(x, StepIn(x), Strafe.None,
                BotUtil.StepsToFree(x.obs, x.cfg, missed: true) >= x.cfg.Steps(x.cfg.heavyWindup) ? Combat.Heavy : Combat.Attack));

            // ---- weighted choices ----
            WeightedChoice Choice(string n, int hold, params (Node, float)[] o) => new WeightedChoice(n, w.maxRepeat, o) { hold = hold };
            var threat = Choice("Defend", WholeSituation, (block, w.threatBlock), (DodgeBack(Combat.Block), w.threatDodge), (DodgeSide(Combat.Block), w.threatDodgeSide));
            var heavyThreat = Choice("DefendHeavy", WholeSituation, (DodgeBack(Combat.None), w.heavyDodge), (DodgeSide(Combat.None), w.heavyDodgeSide), (backstep, w.heavyBackstep));
            var outpaced = Choice("Outpaced", WholeSituation, (DodgeSide(Combat.None), w.outpacedDodge), (keepGoing, w.outpacedCommit));
            var punish = Choice("Punish", WholeSituation, (light, w.punishLight), (heavyIfTime, w.punishHeavy));
            var escape = Choice("Escape", WholeSituation, (block, w.escapeBlock), (DodgeBack(Combat.Block), w.escapeDodge), (backstep, w.escapeBackstep), (light, w.escapeAttack));
            var combo = Choice("Combo", 1, (light, w.comboContinue), (heavy, w.comboHeavy), (block, w.comboGuard));
            var vsBlock = Choice("VsBlock", w.hold, (heavy, w.vsBlockHeavy), (feint, w.vsBlockFeint), (strafeL, w.vsBlockStrafe / 2f), (strafeR, w.vsBlockStrafe / 2f));
            var attack = Choice("Attack", w.hold, (light, w.attackLight), (heavy, w.attackHeavy), (strafeL, w.attackStrafe / 2f), (strafeR, w.attackStrafe / 2f), (feint, w.attackFeint));
            var wait = Choice("Wait", w.hold, (block, w.waitBlock), (strafeL, w.waitStrafe / 2f), (strafeR, w.waitStrafe / 2f), (backstep, w.waitBackstep));
            var approach = Choice("Approach", w.hold, (Act("Straight", Move.Forward, Strafe.None, Combat.None), w.approachStraight),
                (Act("ArcL", Move.Forward, Strafe.Left, Combat.None), w.approachArc / 2f), (Act("ArcR", Move.Forward, Strafe.Right, Combat.None), w.approachArc / 2f));
            choices = new[] { threat, heavyThreat, outpaced, punish, escape, combo, vsBlock, attack, wait, approach };

            // ---- conditions ----
            bool InReach(Context x) => BotUtil.InRange(x.obs, x.cfg, w.reach);
            bool ReadyInReach(Context x) => InReach(x) && BotUtil.Facing(x.obs, x.cfg) && x.obs.AttackReady;
            bool Live(Context x) => x.obs.selfState != CombatState.Dodging && BotUtil.LiveThreat(x.obs, x.cfg);
            bool MyWindup(Context x) => x.obs.selfState == CombatState.Windup;
            bool TheyHitFirst(Context x) => Live(x) && x.obs.DodgeReady && BotUtil.StepsToImpact(x.obs, x.cfg) <
                x.cfg.Steps(x.obs.selfHeavy ? x.cfg.heavyWindup : x.cfg.LightWindup(x.obs.selfComboStep)) - selfAge * x.cfg.decisionPeriod;
            bool OppAttackPhase(Context x) => x.obs.OppAttacking || x.obs.oppState == CombatState.Recovery;
            bool OppOpen(Context x) => (BotUtil.OppStaggered(x.obs) || OppAttackPhase(x) && !touched) && !Live(x) &&
                BotUtil.InRange(x.obs, x.cfg, 1.3f) && BotUtil.StepsToFree(x.obs, x.cfg, missed: true) >= x.cfg.Steps(x.cfg.attackWindup);
            bool LightRecovery(Context x) => BotUtil.ComboOpen(x.obs);
            // The last decision before a light attack's recovery ends. By then the delayed view shows whether it landed.
            bool RecoveryEnds(Context x) => selfAge * x.cfg.decisionPeriod >= x.cfg.Steps(x.cfg.LightRecovery(x.obs.selfComboStep));
            bool Landed(Context x) => x.obs.oppHpFrac < oppHpAtAttack - 1e-4f;
            bool ComboCanGoOn(Context x) => touched && OppAttackPhase(x) && !x.obs.oppHeavy &&
                x.obs.oppComboStep < ArenaConfig.ComboSteps - 1 && BotUtil.InRange(x.obs, x.cfg, 1.3f);

            // ---- the tree: the first branch whose condition holds decides ----
            Sequence If(string n, Func<Context, bool> test, Node then) => new Sequence(n + "?", new Condition(n, test), then);
            root = new Selector("Root",
                If("FeintWindup", x => cancelNow, DodgeSide(Combat.None)),
                If("Outpaced", x => MyWindup(x) && TheyHitFirst(x), outpaced),
                If("MyWindup", MyWindup, keepGoing),
                If("OppOpen", OppOpen, punish),
                If("HeavyComing", x => Live(x) && x.obs.oppHeavy, heavyThreat),
                If("LightComing", Live, threat),
                If("ComboDecision", x => LightRecovery(x) && RecoveryEnds(x) && Landed(x), combo),
                If("MyAttackRunning", x => x.obs.selfState == CombatState.Active || LightRecovery(x) && !RecoveryEnds(x), keepGoing),
                If("MyRecovery", x => x.obs.selfState == CombatState.Recovery, Act("Recover", Move.Back, Strafe.None, Combat.Block)),
                If("ComboCanGoOn", ComboCanGoOn, escape),
                If("OppBlocking", x => ReadyInReach(x) && x.obs.oppState == CombatState.Blocking, vsBlock),
                If("ReadyInReach", ReadyInReach, attack),
                If("InReach", InReach, wait),
                approach);
            Name = randomized ? "BT-WR" : "BT";
        }

        public string Name { get; }
        public bool DecidesEveryStep => false;

        public void OnMatchStart(int seed)
        {
            ctx.rng = new Random(seed);
            ctx.tick = 0;
            foreach (var c in choices) c.ResetMemory();
            feintStarted = cancelNow = touched = false;
            lastHp = oppHpAtAttack = 1f;
            selfAge = 0;
            last = default;
        }

        public FighterAction Decide(in FighterObservation o)
        {
            Remember(o);
            // The feint's attack starts on the next physics step, so one decision later (5 steps) it is in its wind-up
            // (at least 12 steps). If it did not start, the feint is dropped.
            cancelNow = feintStarted && o.selfState == CombatState.Windup && o.DodgeReady;
            feintStarted = false;
            ctx.obs = o;
            ctx.tick++;
            ctx.action = FighterAction.Idle;
            root.Tick(ctx);
            return ctx.action;
        }

        void Remember(in FighterObservation o)
        {
            selfAge = o.selfState == last.selfState ? selfAge + 1 : 1;
            if (o.selfState == CombatState.Windup && selfAge == 1) oppHpAtAttack = o.oppHpFrac;

            bool newAttack = o.oppState == CombatState.Windup && (last.oppState != CombatState.Windup || o.oppHeavy != last.oppHeavy ||
                             o.oppComboStep != last.oppComboStep || o.oppStateProgress < last.oppStateProgress);
            // Own HP is seen without delay, so a hit is felt no later than the attack that caused it comes into view.
            bool justHit = o.selfHpFrac < lastHp - 1e-4f;
            lastHp = o.selfHpFrac;
            if (newAttack) touched = false;
            if (justHit) touched = true;
            ctx.newSituation = newAttack || justHit;
            last = o;
        }
    }
}
