namespace ArenaRL
{
    /// Uniform random choice on every branch. The floor of the skill ladder (Bradley–Terry anchor = 0).
    public class RandomBrain : IFighterBrain
    {
        System.Random rng = new System.Random(0);
        public string Name => "Random";
        public bool DecidesEveryStep => false;
        public void OnMatchStart(int seed) { rng = new System.Random(seed); }

        public FighterAction Decide(in FighterObservation o) =>
            FighterAction.FromBranches(rng.Next(3), rng.Next(3), rng.Next(3), rng.Next(5));
    }
}
