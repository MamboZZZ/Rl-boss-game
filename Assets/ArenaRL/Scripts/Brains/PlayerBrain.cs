using UnityEngine;

namespace ArenaRL
{
    /// Human control through a KeyMap. Output is the same discrete action the bots use, so human matches log in the same format.
    /// autoFace (lock-on) turns toward the opponent with BotUtil.TurnToward when no turn key is held: the same discrete
    /// turn action and deadzone a bot uses, so it gives no finer control than a bot has.
    public class PlayerBrain : IFighterBrain
    {
        public bool autoFace = true;
        readonly KeyMap keys;
        readonly string name;

        public PlayerBrain(KeyMap keys, string name = "Player") { this.keys = keys; this.name = name; }
        public PlayerBrain() : this(KeyMap.Solo) { }

        public string Name => name;
        public bool DecidesEveryStep => true;
        public void OnMatchStart(int seed) { }

        public FighterAction Decide(in FighterObservation o)
        {
            bool w = Input.GetKey(keys.forward), s = Input.GetKey(keys.back);
            bool a = Input.GetKey(keys.strafeLeft), d = Input.GetKey(keys.strafeRight);
            bool q = Input.GetKey(keys.turnLeft), e = Input.GetKey(keys.turnRight);
            bool atk = keys.Attack, blk = keys.Block, dg = keys.Dodge, hv = keys.Heavy;

            var move = w && !s ? Move.Forward : s && !w ? Move.Back : Move.None;
            var strafe = d && !a ? Strafe.Right : a && !d ? Strafe.Left : Strafe.None;
            var turn = e && !q ? Turn.Right : q && !e ? Turn.Left : (autoFace ? BotUtil.TurnToward(o) : Turn.None);
            var combat = dg ? Combat.Dodge : hv ? Combat.Heavy : atk ? Combat.Attack : blk ? Combat.Block : Combat.None;   // dodge first, so it can cancel a wind-up while an attack key is held
            return new FighterAction(move, strafe, turn, combat);
        }
    }
}
