using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ArenaRL
{
    /// Human control. W/S move, A/D strafe, Q/E turn, J attack, K block (hold), Space dodge.
    /// autoFace turns toward the opponent when Q/E are not pressed (comfort for humans; bots get no such help).
    public class PlayerBrain : IFighterBrain
    {
        public bool autoFace = true;
        public string Name => "Player";
        public bool DecidesEveryStep => true;
        public void OnMatchStart(int seed) { }

        public FighterAction Decide(in FighterObservation o)
        {
            bool w = Key(KeyCode.W), s = Key(KeyCode.S), a = Key(KeyCode.A), d = Key(KeyCode.D);
            bool q = Key(KeyCode.Q), e = Key(KeyCode.E), j = Key(KeyCode.J), k = Key(KeyCode.K), sp = Key(KeyCode.Space);

            var move = w && !s ? Move.Forward : s && !w ? Move.Back : Move.None;
            var strafe = d && !a ? Strafe.Right : a && !d ? Strafe.Left : Strafe.None;
            var turn = e && !q ? Turn.Right : q && !e ? Turn.Left : (autoFace ? BotUtil.TurnToward(o) : Turn.None);
            var combat = j ? Combat.Attack : sp ? Combat.Dodge : k ? Combat.Block : Combat.None;
            return new FighterAction(move, strafe, turn, combat);
        }

        static bool Key(KeyCode code)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return false;
            switch (code)
            {
                case KeyCode.W: return kb.wKey.isPressed;
                case KeyCode.S: return kb.sKey.isPressed;
                case KeyCode.A: return kb.aKey.isPressed;
                case KeyCode.D: return kb.dKey.isPressed;
                case KeyCode.Q: return kb.qKey.isPressed;
                case KeyCode.E: return kb.eKey.isPressed;
                case KeyCode.J: return kb.jKey.isPressed;
                case KeyCode.K: return kb.kKey.isPressed;
                case KeyCode.Space: return kb.spaceKey.isPressed;
                default: return false;
            }
#else
            return Input.GetKey(code);
#endif
        }
    }
}
