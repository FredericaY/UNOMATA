namespace Unomata.Core;

/// <summary>Immutable result of one completed hacking session. It contains no Unity/player state.</summary>
public sealed class HackResult
{
    public int ChainCount { get; }
    public int BasePot { get; }
    public int MaxPot { get; }
    public int OverflowCount { get; }
    public bool IsMaxReached { get; }
    public EndReason Reason { get; }

    /// <summary>Overflow contributes healing charges only; damage benefit freezes at the latched MaxPot.</summary>
    public float DamageReductionFactor => BasePot > 0
        ? Math.Max(0f, (float)(IsMaxReached ? MaxPot : ChainCount) / BasePot)
        : 0f;

    internal HackResult(int chainCount, int basePot, int maxPot, int overflowCount,
        bool isMaxReached, EndReason reason)
    {
        ChainCount = chainCount;
        BasePot = basePot;
        MaxPot = maxPot;
        OverflowCount = overflowCount;
        IsMaxReached = isMaxReached;
        Reason = reason;
    }
}
