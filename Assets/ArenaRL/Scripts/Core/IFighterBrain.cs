namespace ArenaRL
{
    /// Anything that can control a fighter. Brains see only a FighterObservation.
    public interface IFighterBrain
    {
        string Name { get; }
        /// True only for the human player: the player is read every physics step for responsive controls.
        /// Every bot and the RL agent decide every ArenaConfig.decisionPeriod steps.
        bool DecidesEveryStep { get; }
        void OnMatchStart(int seed);
        FighterAction Decide(in FighterObservation obs);
    }
}
