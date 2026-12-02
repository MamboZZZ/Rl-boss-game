using UnityEngine;

namespace ArenaRL
{
    /// Key and mouse bindings in one place (proposed, docs/game-plan.md §3). Uses the legacy Input Manager,
    /// which is the project's active input handler.
    /// Single player only (D-021): the mouse aims the camera and the fighter; left click attack, right click block (hold),
    /// middle click heavy; F / G / R do the same from the keyboard. Q / E turn only when mouse aim is off (Editor quick tests).
    [System.Serializable]
    public class KeyMap
    {
        public KeyCode forward, back, strafeLeft, strafeRight, turnLeft, turnRight, attack, block, dodge, heavy;
        public KeyCode dodgeAlt = KeyCode.None;
        /// Mouse buttons: 0 left, 1 right, 2 middle; -1 none.
        public int mouseAttack = -1, mouseBlock = -1, mouseHeavy = -1;

        public bool Attack => Input.GetKey(attack) || Mouse(mouseAttack);
        public bool Block => Input.GetKey(block) || Mouse(mouseBlock);
        public bool Dodge => Input.GetKey(dodge) || (dodgeAlt != KeyCode.None && Input.GetKey(dodgeAlt));
        public bool Heavy => Input.GetKey(heavy) || Mouse(mouseHeavy);
        public bool AttackDown => Input.GetKeyDown(attack) || MouseDown(mouseAttack);
        public bool HeavyDown => Input.GetKeyDown(heavy) || MouseDown(mouseHeavy);
        public bool DodgeDown => Input.GetKeyDown(dodge) || (dodgeAlt != KeyCode.None && Input.GetKeyDown(dodgeAlt));

        static bool Mouse(int b) => b >= 0 && Input.GetMouseButton(b);
        static bool MouseDown(int b) => b >= 0 && Input.GetMouseButtonDown(b);

        /// Player vs AI.
        public static KeyMap Solo => new KeyMap
        {
            forward = KeyCode.W, back = KeyCode.S, strafeLeft = KeyCode.A, strafeRight = KeyCode.D,
            turnLeft = KeyCode.Q, turnRight = KeyCode.E, attack = KeyCode.F, block = KeyCode.G, dodge = KeyCode.LeftShift, heavy = KeyCode.R,
            dodgeAlt = KeyCode.Space, mouseAttack = 0, mouseBlock = 1, mouseHeavy = 2
        };

        public string Describe() =>
            "W/S move  A/D strafe  mouse aim  left click attack  middle click heavy (breaks block)  right click block (hold)  " +
            "L-Shift or Space dodge (cancels a wind-up)";
    }
}
