using System;
using System.Collections.Generic;

namespace ArenaRL.BT
{
    /// Minimal behavior tree (D-013): Selector, Sequence, Condition, Action, plus a weighted choice node for BT-WR.
    /// Nodes are re-evaluated from the root at every decision (no Running state needed at 10 decisions/s).
    public enum Status { Success, Failure }

    public class Context
    {
        public FighterObservation obs;
        public ArenaConfig cfg;
        public FighterAction action;   // written by the action leaf that succeeds
        public Random rng;
        public bool randomized;        // false = plain BT (always the highest weight), true = BT-WR
        public int tick;               // decision counter, so a choice can tell that its branch stayed active (D-040)
        public bool newSituation;      // I was just hit, or a new attack came into view: held choices are drawn again
    }

    public abstract class Node
    {
        public string name;
        public abstract Status Tick(Context c);
    }

    public class Selector : Node
    {
        readonly Node[] children;
        public Selector(string name, params Node[] children) { this.name = name; this.children = children; }
        public override Status Tick(Context c)
        {
            foreach (var n in children) if (n.Tick(c) == Status.Success) return Status.Success;
            return Status.Failure;
        }
    }

    public class Sequence : Node
    {
        readonly Node[] children;
        public Sequence(string name, params Node[] children) { this.name = name; this.children = children; }
        public override Status Tick(Context c)
        {
            foreach (var n in children) if (n.Tick(c) == Status.Failure) return Status.Failure;
            return Status.Success;
        }
    }

    public class Condition : Node
    {
        readonly Func<Context, bool> test;
        public Condition(string name, Func<Context, bool> test) { this.name = name; this.test = test; }
        public override Status Tick(Context c) => test(c) ? Status.Success : Status.Failure;
    }

    public class ActionLeaf : Node
    {
        readonly Func<Context, FighterAction> act;
        public ActionLeaf(string name, Func<Context, FighterAction> act) { this.name = name; this.act = act; }
        public override Status Tick(Context c) { c.action = act(c); return Status.Success; }
    }

    /// Picks one child at random by weight (BT-WR) or always the heaviest child (plain BT).
    /// Anti-repeat rule: a child picked maxRepeat times in a row is excluded from the next draw.
    /// hold (D-040): while the branch stays active a pick is kept for this many decisions, so one situation gets one draw.
    public class WeightedChoice : Node
    {
        public readonly List<(Node node, float weight)> options = new List<(Node, float)>();
        public int maxRepeat = 2;
        public int hold = 1;
        int last = -1, repeats, heldFor, lastTick = -2;

        public WeightedChoice(string name, int maxRepeat, params (Node, float)[] opts)
        {
            this.name = name; this.maxRepeat = maxRepeat; options.AddRange(opts);
        }

        public void ResetMemory() { last = -1; repeats = 0; heldFor = 0; lastTick = -2; }

        public override Status Tick(Context c)
        {
            bool stayed = c.tick == lastTick + 1;
            lastTick = c.tick;
            if (c.randomized && stayed && !c.newSituation && last >= 0 && heldFor < hold) { heldFor++; return options[last].node.Tick(c); }
            heldFor = 1;

            int pick;
            if (!c.randomized)
            {
                pick = 0;
                for (int i = 1; i < options.Count; i++) if (options[i].weight > options[pick].weight) pick = i;
            }
            else
            {
                bool block = last >= 0 && repeats >= maxRepeat && options.Count > 1;
                float total = 0f;
                for (int i = 0; i < options.Count; i++) if (!(block && i == last)) total += options[i].weight;
                double r = c.rng.NextDouble() * total;
                pick = -1;
                for (int i = 0; i < options.Count; i++)
                {
                    if (block && i == last) continue;
                    pick = i;                       // also the fallback if rounding leaves r slightly above 0
                    r -= options[i].weight;
                    if (r <= 0) break;
                }
            }
            repeats = pick == last ? repeats + 1 : 1;
            last = pick;
            return options[pick].node.Tick(c);
        }
    }
}
