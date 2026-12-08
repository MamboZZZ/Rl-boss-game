namespace ArenaRL
{
    /// Anything that can control a fighter. Brains see only a FighterObservation.
    public interface IFighterBrain
    {
        string Name { get; }
        /// True only for the human player (and its replay): read every physics step for responsive controls.
        /// Every bot and the RL agent decide every ArenaConfig.decisionPeriod steps.
        bool DecidesEveryStep { get; }
        void OnMatchStart(int seed);
        FighterAction Decide(in FighterObservation obs);
    }

    /// A brain that may face a yaw directly (the human's mouse aim, D-021, and its replay). Bots never implement it.
    public interface IAimSource
    {
        float? AimYaw { get; }
    }
}
