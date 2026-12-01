using UnityEngine;

namespace ArenaRL
{
    /// All key bindings in one place (proposed, docs/game-plan.md §3). Uses the legacy Input Manager,
    /// which is the project's active input handler.
    /// Player 1 uses the same keys in Player vs AI and in PvP (D-019); Player vs AI also accepts J / K / Space / L.
    [System.Serializable]
    public class KeyMap
    {
        public KeyCode forward, back, strafeLeft, strafeRight, turnLeft, turnRight, attack, block, dodge, heavy;
        public KeyCode attackAlt = KeyCode.None, blockAlt = KeyCode.None, dodgeAlt = KeyCode.None, heavyAlt = KeyCode.None;

        public bool Attack => Input.GetKey(attack) || (attackAlt != KeyCode.None && Input.GetKey(attackAlt));
        public bool Block => Input.GetKey(block) || (blockAlt != KeyCode.None && Input.GetKey(blockAlt));
        public bool Dodge => Input.GetKey(dodge) || (dodgeAlt != KeyCode.None && Input.GetKey(dodgeAlt));
        public bool Heavy => Input.GetKey(heavy) || (heavyAlt != KeyCode.None && Input.GetKey(heavyAlt));

        /// Player 1 (left side of the keyboard), in PvP and in Player vs AI.
        public static KeyMap P1 => new KeyMap
        {
            forward = KeyCode.W, back = KeyCode.S, strafeLeft = KeyCode.A, strafeRight = KeyCode.D,
            turnLeft = KeyCode.Q, turnRight = KeyCode.E, attack = KeyCode.F, block = KeyCode.G, dodge = KeyCode.LeftShift, heavy = KeyCode.R
        };

        /// Player vs AI: Player 1's keys, plus J / K / Space for a right hand on the keyboard.
        public static KeyMap Solo
        {
            get
            {
                var k = P1;
                k.attackAlt = KeyCode.J; k.blockAlt = KeyCode.K; k.dodgeAlt = KeyCode.Space; k.heavyAlt = KeyCode.L;
                return k;
            }
        }

        /// Player vs player, right side of the keyboard (no numpad needed).
        public static KeyMap P2 => new KeyMap
        {
            forward = KeyCode.UpArrow, back = KeyCode.DownArrow, strafeLeft = KeyCode.LeftArrow, strafeRight = KeyCode.RightArrow,
            turnLeft = KeyCode.Comma, turnRight = KeyCode.Period, attack = KeyCode.Slash, block = KeyCode.RightShift, dodge = KeyCode.RightControl, heavy = KeyCode.Quote
        };

        public string Describe() =>
            $"{N(forward)}/{N(back)} move  {N(strafeLeft)}/{N(strafeRight)} strafe  {N(turnLeft)}/{N(turnRight)} turn  " +
            $"{N(attack, attackAlt)} attack  {N(heavy, heavyAlt)} heavy (breaks block)  {N(block, blockAlt)} block (hold)  {N(dodge, dodgeAlt)} dodge (cancels a wind-up)";

        static string N(KeyCode k, KeyCode alt) => alt == KeyCode.None ? N(k) : N(k) + " or " + N(alt);

        static string N(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.UpArrow: return "Up";
                case KeyCode.DownArrow: return "Down";
                case KeyCode.LeftArrow: return "Left";
                case KeyCode.RightArrow: return "Right";
                case KeyCode.Comma: return ",";
                case KeyCode.Period: return ".";
                case KeyCode.Slash: return "/";
                case KeyCode.Quote: return "'";
                case KeyCode.LeftShift: return "L-Shift";
                case KeyCode.RightShift: return "R-Shift";
                case KeyCode.RightControl: return "R-Ctrl";
                default: return k.ToString();
            }
        }
    }
}
