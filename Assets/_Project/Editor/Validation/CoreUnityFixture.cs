using System;
using Unomata.Core;

namespace Unomata.EditorValidation
{
    [Serializable]
    public sealed class CoreUnityFixture
    {
        public int SchemaVersion, Seed, MaxSteps;
        public string Name;
        public ConfigData Config;
        public Roll[] Rolls;
        public Step[] Steps;
        public ExpectedData Expected;
        public string[] Events;

        [Serializable] public sealed class ConfigData
        {
            public int OptionCount, TargetChainCount;
            public float TotalTime, SolvableRate, WildAppearRate;
            public HackDifficultyConfig ToConfig() => new HackDifficultyConfig
            {
                OptionCount=OptionCount, TargetChainCount=TargetChainCount, TotalTime=TotalTime,
                SolvableRate=SolvableRate, WildAppearRate=WildAppearRate
            };
        }
        [Serializable] public sealed class Roll { public string Kind; public int Min,Max; public double Value; }
        [Serializable] public sealed class Step { public string Kind,Card; public int Index; public float Delta; }
        [Serializable] public sealed class ExpectedData
        {
            public int Reason,ChainCount,BasePot,MaxPot,OverflowCount;
            public bool IsMaxReached,SawDeadlock;
            public float Factor;
        }
    }
}
