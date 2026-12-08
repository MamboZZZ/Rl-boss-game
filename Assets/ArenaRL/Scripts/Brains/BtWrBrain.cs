using System;
using ArenaRL.BT;

namespace ArenaRL
{
    /// Weights of BT-WR: the only part of the bots that is not frozen (D-036). The 5 h tuning budget (D-013) adjusts
    /// these 28 numbers, against Random and FSM only. All starting values are (proposed).
    [Serializable]
    public class BtWrWeights
    {
        public int maxRepeat = 2;
        [UnityEngine.Header("Threatened by a light attack")] public float threatBlock = 0.5f, threatDodge = 0.3f, threatDodgeSide = 0.2f, threatBackstep = 0.2f;
        [UnityEngine.Header("Threatened by a heavy attack (D-020)")] public float heavyDodge = 0.5f, heavyDodgeSide = 0.3f, heavyBackstep = 0.3f, heavyInterrupt = 0.2f, heavyBlock = 0.2f;
        [UnityEngine.Header("In range, attack ready, opponent blocking (D-036)")] public float vsBlockHeavy = 0.5f, vsBlockFeint = 0.2f, vsBlockStrafeL = 0.15f, vsBlockStrafeR = 0.15f;
        [UnityEngine.Header("In range, attack ready")] public float attackNow = 0.45f, attackHeavy = 0.15f, attackStrafeL = 0.15f, attackStrafeR = 0.15f, attackFeint = 0.1f;
        [UnityEngine.Header("In range, attack not ready")] public float waitBlock = 0.4f, waitStrafeL = 0.2f, waitStrafeR = 0.2f, waitBackstep = 0.2f;
        [UnityEngine.Header("Out of range")] public float approachStraight = 0.6f, approachArcL = 0.2f, approachArcR = 0.2f;
        [UnityEngine.Header("Own light attack in recovery, combo open (D-026)")] public float comboContinue = 0.6f, comboStop = 0.4f;
    }

    /// Best-practice baseline (D-014): a behavior tree whose choices are weighted-random with an anti-repeat rule.
    /// With randomized = false the same tree is the plain BT (always the heaviest option). Tree frozen by D-036.
    public class BtWrBrain : IFighterBrain
    {
        readonly Context ctx = new Context();
        readonly Node root;
        readonly WeightedChoice[] choices;

        // Feint (D-019, D-036): a light attack whose wind-up is cancelled by a dodge at the next decision.
        bool feintStarted;   // set by the Feint leaf
        bool cancelNow;      // this decision: my wind-up is a feint, so dodge out of it

        public BtWrBrain(ArenaConfig cfg, BtWrWeights w, bool randomized = true)
        {
            ctx.cfg = cfg; ctx.randomized = randomized; ctx.rng = new Random(0);

            ActionLeaf Act(string n, Move m, Strafe s, Combat c) =>
                new ActionLeaf(n, x => new FighterAction(m, s, BotUtil.TurnToward(x.obs, x.cfg), c));
            FighterAction Make(Context x, Move m, Strafe s, Combat c) => new FighterAction(m, s, BotUtil.TurnToward(x.obs, x.cfg), c);

            // Dodges: back, or to the side with more room (the dodge direction comes from move/strafe).
            // If the dodge is on cooldown: against a light attack block instead; against a heavy one just move.
            var dodgeOrBlock = new ActionLeaf("Dodge", x => Make(x, Move.Back, Strafe.None, x.obs.DodgeReady ? Combat.Dodge : Combat.Block));
            var dodgeSideOrBlock = new ActionLeaf("DodgeSide", x => Make(x, Move.None, BotUtil.OpenSide(x.obs), x.obs.DodgeReady ? Combat.Dodge : Combat.Block));
            var dodgeOrBackstep = new ActionLeaf("Dodge", x => Make(x, Move.Back, Strafe.None, x.obs.DodgeReady ? Combat.Dodge : Combat.None));
            var dodgeOrSidestep = new ActionLeaf("DodgeSide", x => Make(x, Move.None, BotUtil.OpenSide(x.obs), x.obs.DodgeReady ? Combat.Dodge : Combat.None));
            // An unblocked hit cancels a heavy wind-up ("light beats heavy", D-020).
            var interrupt = new ActionLeaf("Interrupt", x => Make(x, Move.None, Strafe.None, x.obs.AttackReady ? Combat.Attack : Combat.None));
            // Feint: start a light attack; the FeintCancel branch dodges out of its wind-up at the next decision.
            // With the dodge on cooldown a feint cannot be cancelled, so it steps back instead.
            var feint = new ActionLeaf("Feint", x =>
            {
                if (!x.obs.DodgeReady) return Make(x, Move.Back, Strafe.None, Combat.None);
                feintStarted = true;
                return Make(x, Move.None, Strafe.None, Combat.Attack);
            });

            var heavyThreat = new WeightedChoice("DefendHeavy", w.maxRepeat,
                (dodgeOrBackstep, w.heavyDodge),
                (dodgeOrSidestep, w.heavyDodgeSide),
                (Act("Backstep", Move.Back, Strafe.None, Combat.None), w.heavyBackstep),
                (interrupt, w.heavyInterrupt),
                (Act("Block", Move.None, Strafe.None, Combat.Block), w.heavyBlock));   // a mistake: the guard is broken (D-026)
            var threat = new WeightedChoice("Defend", w.maxRepeat,
                (Act("Block", Move.None, Strafe.None, Combat.Block), w.threatBlock),
                (dodgeOrBlock, w.threatDodge),
                (dodgeSideOrBlock, w.threatDodgeSide),
                (Act("Backstep", Move.Back, Strafe.None, Combat.None), w.threatBackstep));
            var combo = new WeightedChoice("Combo", w.maxRepeat,
                (Act("Continue", Move.None, Strafe.None, Combat.Attack), w.comboContinue),
                (Act("Stop", Move.None, Strafe.None, Combat.None), w.comboStop));
            // Against a block: a heavy breaks the guard; a feint baits a dodge or a counter; strafing reaches past the
            // 120° block cone.
            var vsBlock = new WeightedChoice("VsBlock", w.maxRepeat,
                (Act("Heavy", Move.None, Strafe.None, Combat.Heavy), w.vsBlockHeavy),
                (feint, w.vsBlockFeint),
                (Act("StrafeL", Move.None, Strafe.Left, Combat.None), w.vsBlockStrafeL),
                (Act("StrafeR", Move.None, Strafe.Right, Combat.None), w.vsBlockStrafeR));
            var attack = new WeightedChoice("Attack", w.maxRepeat,
                (Act("AttackNow", Move.None, Strafe.None, Combat.Attack), w.attackNow),
                (Act("Heavy", Move.None, Strafe.None, Combat.Heavy), w.attackHeavy),
                (Act("StrafeL", Move.None, Strafe.Left, Combat.None), w.attackStrafeL),
                (Act("StrafeR", Move.None, Strafe.Right, Combat.None), w.attackStrafeR),
                (feint, w.attackFeint));
            var wait = new WeightedChoice("Wait", w.maxRepeat,
                (Act("Block", Move.None, Strafe.None, Combat.Block), w.waitBlock),
                (Act("StrafeL", Move.None, Strafe.Left, Combat.None), w.waitStrafeL),
                (Act("StrafeR", Move.None, Strafe.Right, Combat.None), w.waitStrafeR),
                (Act("Backstep", Move.Back, Strafe.None, Combat.None), w.waitBackstep));
            var approach = new WeightedChoice("Approach", w.maxRepeat,
                (Act("Straight", Move.Forward, Strafe.None, Combat.None), w.approachStraight),
                (Act("ArcL", Move.Forward, Strafe.Left, Combat.None), w.approachArcL),
                (Act("ArcR", Move.Forward, Strafe.Right, Combat.None), w.approachArcR));
            choices = new[] { heavyThreat, threat, combo, vsBlock, attack, wait, approach };

            bool ReadyInRange(Context x) => BotUtil.InRange(x.obs, x.cfg) && BotUtil.Facing(x.obs, x.cfg) && x.obs.AttackReady;
            root = new Selector("Root",
                new Sequence("FeintCancel?", new Condition("FeintWindup", x => cancelNow),
                    Act("CancelDodge", Move.Back, Strafe.None, Combat.Dodge)),
                new Sequence("DefendHeavy?", new Condition("ThreatenedHeavy", x => BotUtil.ThreatenedHeavy(x.obs, x.cfg)), heavyThreat),
                new Sequence("Defend?", new Condition("Threatened", x => BotUtil.Threatened(x.obs, x.cfg)), threat),
                new Sequence("Punish?", new Condition("OppStaggered", x => BotUtil.OppStaggered(x.obs) && BotUtil.InRange(x.obs, x.cfg)),
                    Act("Punish", Move.None, Strafe.None, Combat.Attack)),
                new Sequence("Combo?", new Condition("ComboOpen", x => BotUtil.ComboOpen(x.obs) && BotUtil.InRange(x.obs, x.cfg)), combo),
                new Sequence("VsBlock?", new Condition("OppBlocking", x => ReadyInRange(x) && x.obs.oppState == CombatState.Blocking), vsBlock),
                new Sequence("Attack?", new Condition("InRangeReady", ReadyInRange), attack),
                new Sequence("Wait?", new Condition("InRange", x => BotUtil.InRange(x.obs, x.cfg)), wait),
                approach);
            Name = randomized ? "BT-WR" : "BT";
        }

        public string Name { get; }
        public bool DecidesEveryStep => false;

        public void OnMatchStart(int seed)
        {
            ctx.rng = new Random(seed);
            foreach (var c in choices) c.ResetMemory();
            feintStarted = cancelNow = false;
        }

        public FighterAction Decide(in FighterObservation o)
        {
            // The feint's attack starts on the next physics step, so one decision later (5 steps) it is in its wind-up
            // (15 steps). If it did not start, the feint is dropped.
            cancelNow = feintStarted && o.selfState == CombatState.Windup && o.DodgeReady;
            feintStarted = false;
            ctx.obs = o;
            ctx.action = FighterAction.Idle;
            root.Tick(ctx);
            return ctx.action;
        }
    }
}
