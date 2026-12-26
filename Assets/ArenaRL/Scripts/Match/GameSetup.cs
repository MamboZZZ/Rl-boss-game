namespace ArenaRL
{
    /// Player vs player (split-screen) was removed in D-021: the game is single player (Player vs AI) or AI vs AI.
    public enum GameMode { PvAI, AIvAI }
    public enum CameraView { ThirdPerson, FirstPerson }

    /// What the menu chose for one set of matches.
    [System.Serializable]
    public class GameSetup
    {
        public GameMode mode = GameMode.PvAI;
        public BrainType aiA = BrainType.FSM;      // AI vs AI: side A; Player vs AI: the AI
        public BrainType aiB = BrainType.BTWR;     // AI vs AI: side B
        public int playerSide = 0;                 // Player vs AI: 0 = blue (A), 1 = red (B)
        public CameraView view = CameraView.ThirdPerson;
        public int matches = 3;                    // 0 = endless
        public bool writeLogs = true;

        public string RunPrefix => mode == GameMode.PvAI ? "pvai" : "aivai";
    }

    public static class Brains
    {
        /// The menu shows five in a row: first the bosses, then the other opponents.
        public static readonly BrainType[] AiList =
        {
            BrainType.FSM, BrainType.BT, BrainType.BTWR, BrainType.RLSelfPlay, BrainType.RL50,
            BrainType.Random, BrainType.Rush, BrainType.TurtleCounter, BrainType.HitAndRun, BrainType.DodgeBait
        };

        public static string Label(BrainType t)
        {
            switch (t)
            {
                case BrainType.BTWR: return "BT-WR";
                case BrainType.RLSelfPlay: return "RL (self-play)";
                case BrainType.RL50: return "RL-[50]";
                case BrainType.TurtleCounter: return "Turtle-counter";
                case BrainType.HitAndRun: return "Hit-and-run";
                case BrainType.DodgeBait: return "Dodge-bait";
                default: return t.ToString();
            }
        }

        /// The RL bosses need a trained ONNX model (phase 3 of docs/game-plan.md).
        public static bool Available(BrainType t) => t != BrainType.RLSelfPlay && t != BrainType.RL50 || RlBrain.Trained(t) != null;
    }
}
