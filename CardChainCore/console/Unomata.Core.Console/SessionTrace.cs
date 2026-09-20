namespace Unomata.Core.Console;

internal sealed class SessionTrace : IDisposable
{
    private readonly HackSession _session;
    private readonly TextWriter _output;
    private int _round;

    internal HackResult? Result { get; private set; }
    internal int EndCount { get; private set; }
    internal bool SawDeadlock { get; private set; }

    internal SessionTrace(HackSession session, TextWriter output)
    {
        _session = session;
        _output = output;
        session.OnNewRound += NewRound;
        session.OnChainSuccess += Success;
        session.OnChainFailed += Failed;
        session.OnTimeUp += TimeUp;
        session.OnMaxReached += MaxReached;
        session.OnOverflow += Overflow;
        session.OnDirectionChanged += Direction;
        session.OnSessionEnd += End;
    }

    private void NewRound(CardData current, CardData[] options, bool deadlock)
    {
        SawDeadlock |= deadlock;
        _output.WriteLine(FormattableString.Invariant(
            $"OnNewRound round={++_round} current={Card(current)} options=[{string.Join(", ", options.Select(Card))}] Deadlock={deadlock} remaining={_session.TimeRemaining:F3}"));
    }

    private static string Card(CardData card) => $"{card.Type}/{card.Color?.ToString() ?? "-"}/{card.Number?.ToString() ?? "-"}";
    private void Success(int chain) => _output.WriteLine($"OnChainSuccess chain={chain}");
    private void Failed(int chain) => _output.WriteLine($"OnChainFailed chain={chain}");
    private void TimeUp(int chain) => _output.WriteLine($"OnTimeUp chain={chain}");
    private void MaxReached(int max) => _output.WriteLine($"OnMaxReached max={max}");
    private void Overflow(int count) => _output.WriteLine($"OnOverflow count={count}");
    private void Direction(ChainDirection direction) => _output.WriteLine($"OnDirectionChanged direction={direction}");

    private void End(HackResult result)
    {
        Result = result;
        EndCount++;
        _output.WriteLine(FormattableString.Invariant(
            $"OnSessionEnd reason={result.Reason} chain={result.ChainCount} base={result.BasePot} max={result.MaxPot} overflow={result.OverflowCount} latched={result.IsMaxReached} H={result.DamageReductionFactor}"));
    }

    public void Dispose()
    {
        _session.OnNewRound -= NewRound;
        _session.OnChainSuccess -= Success;
        _session.OnChainFailed -= Failed;
        _session.OnTimeUp -= TimeUp;
        _session.OnMaxReached -= MaxReached;
        _session.OnOverflow -= Overflow;
        _session.OnDirectionChanged -= Direction;
        _session.OnSessionEnd -= End;
    }
}
