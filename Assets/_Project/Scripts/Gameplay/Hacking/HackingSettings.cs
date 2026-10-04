using Unomata.Core;

namespace Unomata.Gameplay
{
    public readonly struct HackingSettings
    {
        public int OptionCount { get; }
        public int BasePot { get; }
        public float TotalTime { get; }
        public float SolvableRate { get; }
        public float WildAppearRate { get; }
        public float Range { get; }
        public float FGuardTime { get; }
        public float DeadlockTime { get; }
        public float EffectTime { get; }
        public int TargetMask { get; }

        public HackingSettings(int options, int basePot, float totalTime, float solvableRate, float wildRate,
            float range, float fGuardTime, float deadlockTime, float effectTime, int targetMask)
        {
            OptionCount = options; BasePot = basePot; TotalTime = totalTime; SolvableRate = solvableRate;
            WildAppearRate = wildRate; Range = range; FGuardTime = fGuardTime; DeadlockTime = deadlockTime;
            EffectTime = effectTime; TargetMask = targetMask;
        }

        public bool TryValidate(out string error)
        {
            if (OptionCount < 3 || OptionCount > 5) error = "Option count must be 3, 4 or 5.";
            else if (BasePot <= 0) error = "Base pot must be positive.";
            else if (!Positive(TotalTime) || !Positive(Range) || !Positive(EffectTime))
                error = "Session time, range and effect time must be finite and positive.";
            else if (!Rate(SolvableRate) || !Rate(WildAppearRate)) error = "Probabilities must be finite and in [0,1].";
            else if (!CombatNumbers.IsNonNegative(FGuardTime) || !CombatNumbers.IsNonNegative(DeadlockTime))
                error = "Input guard and deadlock window must be finite and nonnegative.";
            else if (TargetMask == 0) error = "Target mask must include the world and enemies.";
            else { error = null; return true; }
            return false;
        }
        public HackDifficultyConfig CreateCoreConfig() => new HackDifficultyConfig
        {
            OptionCount = OptionCount, TargetChainCount = BasePot, TotalTime = TotalTime,
            SolvableRate = SolvableRate, WildAppearRate = WildAppearRate
        };
        private static bool Positive(float value) => CombatNumbers.IsFinite(value) && value > 0;
        private static bool Rate(float value) => CombatNumbers.IsFinite(value) && value >= 0 && value <= 1;
    }
}
