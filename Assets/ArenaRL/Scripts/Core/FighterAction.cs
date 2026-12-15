namespace ArenaRL
{
    public enum Move { None = 0, Forward = 1, Back = 2 }
    public enum Strafe { None = 0, Left = 1, Right = 2 }
    public enum Turn { None = 0, Left = 1, Right = 2 }
    public enum Combat { None = 0, Attack = 1, Block = 2, Dodge = 3, Heavy = 4 }   // Heavy: D-020

    /// One decision: four discrete branches, the same shape the ML-Agents agent will output.
    public struct FighterAction
    {
        public Move move;
        public Strafe strafe;
        public Turn turn;
        public Combat combat;

        public FighterAction(Move m, Strafe s, Turn t, Combat c) { move = m; strafe = s; turn = t; combat = c; }
        public static FighterAction Idle => new FighterAction(Move.None, Strafe.None, Turn.None, Combat.None);

        public int[] ToBranches() => new[] { (int)move, (int)strafe, (int)turn, (int)combat };
        public static FighterAction FromBranches(int m, int s, int t, int c) =>
            new FighterAction((Move)m, (Strafe)s, (Turn)t, (Combat)c);
    }

    /// Staggered (D-026): after a guard break; the fighter can do nothing until it ends.
    /// Hitstun (D-039): after any other clean hit, shorter; the fighter can do nothing until it ends. Added last, so the
    /// numbers of the older states (logs, observation order) do not change.
    public enum CombatState { Idle = 0, Windup = 1, Active = 2, Recovery = 3, Blocking = 4, Dodging = 5, Staggered = 6, Hitstun = 7 }

    public static class CombatStates
    {
        public const int Count = 8;
    }
}
