using UnityEngine;

namespace ArenaRL
{
    /// Human control through a KeyMap. Output is the same discrete action the bots use, so human matches log in the same format.
    /// Mouse aim (D-021, Player vs AI): the CameraRig sets AimYaw from the mouse every frame and the fighter faces it directly
    /// (Fighter.AimYaw). Only the human gets this; it is never used in training or evaluation, where both sides are AI.
    /// Without mouse aim (quick Editor tests), autoFace turns toward the opponent with the bots' discrete turn action.
    public class PlayerBrain : IFighterBrain, IAimSource
    {
        public bool autoFace = true;
        /// Camera yaw in degrees while mouse aim is on; null otherwise.
        public float? AimYaw { get; set; }
        readonly KeyMap keys;
        readonly string name;
        bool latchAttack, latchHeavy, latchDodge;

        public PlayerBrain(KeyMap keys, string name = "Player") { this.keys = keys; this.name = name; }
        public PlayerBrain() : this(KeyMap.Solo) { }

        public string Name => name;
        public bool DecidesEveryStep => true;
        /// AimYaw is cleared, so the fighter keeps its spawn facing until the camera has re-aimed at it.
        public void OnMatchStart(int seed) { latchAttack = latchHeavy = latchDodge = false; AimYaw = null; }

        /// Called every rendered frame, so a click shorter than a physics step (or made during a hit stop) is not lost.
        public void Latch()
        {
            if (keys.AttackDown) latchAttack = true;
            if (keys.HeavyDown) latchHeavy = true;
            if (keys.DodgeDown) latchDodge = true;
        }

        public FighterAction Decide(in FighterObservation o)
        {
            bool w = Input.GetKey(keys.forward), s = Input.GetKey(keys.back);
            bool a = Input.GetKey(keys.strafeLeft), d = Input.GetKey(keys.strafeRight);
            bool q = Input.GetKey(keys.turnLeft), e = Input.GetKey(keys.turnRight);
            bool atk = keys.Attack || latchAttack, blk = keys.Block, dg = keys.Dodge || latchDodge, hv = keys.Heavy || latchHeavy;
            latchAttack = latchHeavy = latchDodge = false;

            var move = w && !s ? Move.Forward : s && !w ? Move.Back : Move.None;
            var strafe = d && !a ? Strafe.Right : a && !d ? Strafe.Left : Strafe.None;
            var turn = AimYaw.HasValue ? Turn.None
                     : e && !q ? Turn.Right : q && !e ? Turn.Left : (autoFace ? BotUtil.TurnToward(o) : Turn.None);
            var combat = dg ? Combat.Dodge : hv ? Combat.Heavy : atk ? Combat.Attack : blk ? Combat.Block : Combat.None;   // dodge first, so it can cancel a wind-up while an attack key is held
            return new FighterAction(move, strafe, turn, combat);
        }
    }
}
