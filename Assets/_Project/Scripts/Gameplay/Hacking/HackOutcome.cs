using System;
using Unomata.Core;

namespace Unomata.Gameplay
{
    public readonly struct HackOutcome
    {
        public Guid SessionId { get; }
        public Guid TargetId { get; }
        public HackEndKind Kind { get; }
        public int ChainCount { get; }
        public int OverflowCount { get; }
        public float Factor { get; }
        public bool IsMaxReached { get; }
        public bool Applied { get; }
        public HackOutcome(Guid session, Guid target, HackEndKind kind, HackResult result, bool applied)
        {
            SessionId = session; TargetId = target; Kind = kind; ChainCount = result.ChainCount;
            OverflowCount = result.OverflowCount; Factor = result.DamageReductionFactor;
            IsMaxReached = result.IsMaxReached; Applied = applied;
        }
    }
}
