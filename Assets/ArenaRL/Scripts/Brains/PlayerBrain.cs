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
            bool atk = Input.GetKey(keys.attack), blk = Input.GetKey(keys.block), dg = Input.GetKey(keys.dodge);

            var move = w && !s ? Move.Forward : s && !w ? Move.Back : Move.None;
            var strafe = d && !a ? Strafe.Right : a && !d ? Strafe.Left : Strafe.None;
            var turn = e && !q ? Turn.Right : q && !e ? Turn.Left : (autoFace ? BotUtil.TurnToward(o) : Turn.None);
            var combat = atk ? Combat.Attack : dg ? Combat.Dodge : blk ? Combat.Block : Combat.None;
            return new FighterAction(move, strafe, turn, combat);
        }
    }
}
