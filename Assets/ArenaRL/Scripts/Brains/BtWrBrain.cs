using System;
using ArenaRL.BT;

namespace ArenaRL
{
    /// Weights of BT-WR. These are what the 5 h tuning budget (D-013) adjusts, against Random and FSM only.
    /// All starting values are (proposed).
    [Serializable]
    public class BtWrWeights
    {
        public int maxRepeat = 2;
        [UnityEngine.Header("When threatened")] public float threatBlock = 0.5f, threatDodge = 0.3f, threatBackstep = 0.2f;
        [UnityEngine.Header("When threatened by a heavy attack (D-020)")] public float heavyDodge = 0.5f, heavyBackstep = 0.3f, heavyInterrupt = 0.2f;
        [UnityEngine.Header("In range, attack ready")] public float attackNow = 0.45f, attackHeavy = 0.15f, attackStrafeL = 0.15f, attackStrafeR = 0.15f, attackFeint = 0.1f;
        [UnityEngine.Header("In range, attack not ready")] public float waitBlock = 0.4f, waitStrafeL = 0.2f, waitStrafeR = 0.2f, waitBackstep = 0.2f;
        [UnityEngine.Header("Out of range")] public float approachStraight = 0.6f, approachArcL = 0.2f, approachArcR = 0.2f;
    }

    /// Best-practice baseline (D-014): a behavior tree whose choices are weighted-random with an anti-repeat rule.
    /// With randomized = false the same tree is the plain BT (always the heaviest option).
    public class BtWrBrain : IFighterBrain
    {
        readonly Context ctx = new Context();
        readonly Node root;
        readonly WeightedChoice[] choices;

        public BtWrBrain(ArenaConfig cfg, BtWrWeights w, bool randomized = true)
        {
            ctx.cfg = cfg; ctx.randomized = randomized; ctx.rng = new Random(0);

            ActionLeaf Act(string n, Move m, Strafe s, Combat c) =>
                new ActionLeaf(n, x => new FighterAction(m, s, BotUtil.TurnToward(x.obs, x.cfg), c));
            var dodgeOrBlock = new ActionLeaf("Dodge", x => new FighterAction(Move.Back, Strafe.None,
                BotUtil.TurnToward(x.obs, x.cfg), x.obs.DodgeReady ? Combat.Dodge : Combat.Block));

            var threat = new WeightedChoice("Defend", w.maxRepeat,
                (Act("Block", Move.None, Strafe.None, Combat.Block), w.threatBlock),
                (dodgeOrBlock, w.threatDodge),
                (Act("Backstep", Move.Back, Strafe.None, Combat.None), w.threatBackstep));
            // A block cannot stop a heavy attack: dodge, step out of range, or hit first (an unblocked hit cancels its wind-up).
            var dodgeOrBackstep = new ActionLeaf("Dodge", x => new FighterAction(Move.Back, Strafe.None,
                BotUtil.TurnToward(x.obs, x.cfg), x.obs.DodgeReady ? Combat.Dodge : Combat.None));
            var interrupt = new ActionLeaf("Interrupt", x => new FighterAction(Move.None, Strafe.None,
                BotUtil.TurnToward(x.obs, x.cfg), x.obs.AttackReady ? Combat.Attack : Combat.None));
            var heavyThreat = new WeightedChoice("DefendHeavy", w.maxRepeat,
                (dodgeOrBackstep, w.heavyDodge),
                (Act("Backstep", Move.Back, Strafe.None, Combat.None), w.heavyBackstep),
                (interrupt, w.heavyInterrupt));
            var attack = new WeightedChoice("Attack", w.maxRepeat,
                (Act("AttackNow", Move.None, Strafe.None, Combat.Attack), w.attackNow),
                (Act("Heavy", Move.None, Strafe.None, Combat.Heavy), w.attackHeavy),
                (Act("StrafeL", Move.None, Strafe.Left, Combat.None), w.attackStrafeL),
                (Act("StrafeR", Move.None, Strafe.Right, Combat.None), w.attackStrafeR),
                (Act("Feint", Move.Back, Strafe.None, Combat.None), w.attackFeint));
            var wait = new WeightedChoice("Wait", w.maxRepeat,
                (Act("Block", Move.None, Strafe.None, Combat.Block), w.waitBlock),
                (Act("StrafeL", Move.None, Strafe.Left, Combat.None), w.waitStrafeL),
                (Act("StrafeR", Move.None, Strafe.Right, Combat.None), w.waitStrafeR),
                (Act("Backstep", Move.Back, Strafe.None, Combat.None), w.waitBackstep));
            var approach = new WeightedChoice("Approach", w.maxRepeat,
                (Act("Straight", Move.Forward, Strafe.None, Combat.None), w.approachStraight),
                (Act("ArcL", Move.Forward, Strafe.Left, Combat.None), w.approachArcL),
                (Act("ArcR", Move.Forward, Strafe.Right, Combat.None), w.approachArcR));
            choices = new[] { heavyThreat, threat, attack, wait, approach };

            root = new Selector("Root",
                new Sequence("DefendHeavy?", new Condition("ThreatenedHeavy", x => BotUtil.ThreatenedHeavy(x.obs, x.cfg)), heavyThreat),
                new Sequence("Defend?", new Condition("Threatened", x => BotUtil.Threatened(x.obs, x.cfg)), threat),
                new Sequence("Attack?", new Condition("InRangeReady", x =>
                    BotUtil.InRange(x.obs, x.cfg) && BotUtil.Facing(x.obs, x.cfg) && x.obs.AttackReady), attack),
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
        }

        public FighterAction Decide(in FighterObservation o)
        {
            ctx.obs = o;
            ctx.action = FighterAction.Idle;
            root.Tick(ctx);
            return ctx.action;
        }
    }
}
