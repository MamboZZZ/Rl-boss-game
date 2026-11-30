using UnityEngine;

namespace ArenaRL
{
    /// All key bindings in one place (proposed, docs/game-plan.md §3). Uses the legacy Input Manager,
    /// which is the project's active input handler.
    [System.Serializable]
    public class KeyMap
    {
        public KeyCode forward, back, strafeLeft, strafeRight, turnLeft, turnRight, attack, block, dodge;

        /// Player vs AI.
        public static KeyMap Solo => new KeyMap
        {
            forward = KeyCode.W, back = KeyCode.S, strafeLeft = KeyCode.A, strafeRight = KeyCode.D,
            turnLeft = KeyCode.Q, turnRight = KeyCode.E, attack = KeyCode.J, block = KeyCode.K, dodge = KeyCode.Space
        };

        /// Player vs player, left side of the keyboard.
        public static KeyMap P1 => new KeyMap
        {
            forward = KeyCode.W, back = KeyCode.S, strafeLeft = KeyCode.A, strafeRight = KeyCode.D,
            turnLeft = KeyCode.Q, turnRight = KeyCode.E, attack = KeyCode.F, block = KeyCode.G, dodge = KeyCode.LeftShift
        };

        /// Player vs player, right side of the keyboard (no numpad needed).
        public static KeyMap P2 => new KeyMap
        {
            forward = KeyCode.UpArrow, back = KeyCode.DownArrow, strafeLeft = KeyCode.LeftArrow, strafeRight = KeyCode.RightArrow,
            turnLeft = KeyCode.Comma, turnRight = KeyCode.Period, attack = KeyCode.Slash, block = KeyCode.RightShift, dodge = KeyCode.RightControl
        };

        public string Describe() =>
            $"{N(forward)}/{N(back)} move  {N(strafeLeft)}/{N(strafeRight)} strafe  {N(turnLeft)}/{N(turnRight)} turn  " +
            $"{N(attack)} attack  {N(block)} block (hold)  {N(dodge)} dodge";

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
                case KeyCode.LeftShift: return "L-Shift";
                case KeyCode.RightShift: return "R-Shift";
                case KeyCode.RightControl: return "R-Ctrl";
                default: return k.ToString();
            }
        }
    }
}
