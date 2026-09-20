using System.Reflection;
using Xunit;
using static Unomata.Core.Tests.CardChain.SessionTestDriver;

namespace Unomata.Core.Tests.CardChain;

public class HackSessionRewardsTests
{
    [Theory]
    [InlineData(CardType.Reverse, 11, ChainDirection.Descending)]
    [InlineData(CardType.Wild, 14, ChainDirection.Ascending)]
    public void SpecialAtThresholdExtendsPotBeforeLatch(CardType special, int max, ChainDirection direction)
    {
        var config = Config(wild: special == CardType.Wild ? 1 : 0);
        var script = Find(config, Numbers(9).Append(special).ToArray());
        var reached = 0;
        var overflow = 0;
        var session = Start(config, script, s =>
        {
            s.OnMaxReached += _ => reached++;
            s.OnOverflow += _ => overflow++;
        });
        Play(session, script);
        Assert.Equal(10, session.ChainCount);
        Assert.Equal(max, session.MaxPot);
        Assert.False(session.IsMaxLatched);
        Assert.Equal(direction, session.CurrentDirection);
        Assert.Null(session.CurrentCard.Number);
        if (special == CardType.Wild) Assert.Null(session.CurrentCard.Color);
        Assert.Equal(0, reached);
        Assert.Equal(0, overflow);
    }

    [Fact]
    public void TwoReversesLatchAtTwelveThenOverflowToFifteen()
    {
        var config = Config();
        var script = Find(config, TwoReversesThenNumbers(13));
        var maxEvents = new List<int>();
        var overflowEvents = new List<int>();
        var session = Start(config, script, s =>
        {
            s.OnMaxReached += value =>
            {
                maxEvents.Add(value);
                Assert.True(s.IsMaxLatched);
                Assert.Equal(12, s.ChainCount);
                Assert.Equal(0, s.OverflowCount);
            };
            s.OnOverflow += overflowEvents.Add;
        });
        Play(session, script);
        Assert.Equal(15, session.ChainCount);
        Assert.Equal(12, session.MaxPot);
        Assert.Equal(3, session.OverflowCount);
        Assert.Equal(ChainDirection.Ascending, session.CurrentDirection);
        Assert.Equal(new[] { 12 }, maxEvents);
        Assert.Equal(new[] { 1, 2, 3 }, overflowEvents);
    }

    [Theory]
    [InlineData(CardType.Reverse)]
    [InlineData(CardType.Wild)]
    public void SpecialAfterLatchChangesCardStateButOnlyAddsOneOverflow(CardType special)
    {
        var config = Config(basePot: 1, wild: special == CardType.Wild ? 1 : 0);
        var script = Find(config, CardType.Number, special);
        var events = new List<string>();
        var session = Start(config, script);
        session.OnChainSuccess += _ => events.Add("success");
        session.OnDirectionChanged += _ => events.Add("direction");
        session.OnMaxReached += _ => events.Add("max");
        session.OnOverflow += _ => events.Add("overflow");
        session.OnNewRound += (_, _, _) => events.Add("round");
        session.SelectOption(script.Indices[0]);
        Assert.Equal(new[] { "success", "max", "round" }, events);
        events.Clear();
        session.SelectOption(script.Indices[1]);
        Assert.Equal(special == CardType.Reverse
            ? new[] { "success", "direction", "overflow", "round" }
            : new[] { "success", "overflow", "round" }, events);
        Assert.Equal(1, session.MaxPot);
        Assert.Equal(1, session.OverflowCount);
        Assert.Null(session.CurrentCard.Number);
        Assert.Equal(special == CardType.Reverse ? ChainDirection.Descending : ChainDirection.Ascending,
            session.CurrentDirection);
        if (special == CardType.Wild) Assert.Null(session.CurrentCard.Color);
        HackResult? result = null;
        session.OnSessionEnd += value => result = value;
        session.Surrender();
        Assert.Equal(1, result!.DamageReductionFactor);
    }

    public static IEnumerable<object[]> EndCases()
    {
        foreach (var stage in new[] { 5, 11, 12, 15 })
        foreach (var reason in Enum.GetValues<EndReason>())
            yield return new object[] { stage, reason };
    }

    [Theory]
    [MemberData(nameof(EndCases))]
    public void EachEndReasonPreservesIndependentExpectedRewards(int stage, EndReason reason)
    {
        var config = Config();
        var recipe = stage == 5 ? Numbers(5) : TwoReversesThenNumbers(stage - 2);
        var script = Find(config, recipe);
        var resultEvents = new List<HackResult>();
        var events = new List<string>();
        var session = Start(config, script);
        session.OnNewRound += (_, _, _) => events.Add("round");
        session.OnChainFailed += _ =>
        {
            Assert.False(session.IsActive);
            events.Add("failed");
        };
        session.OnTimeUp += _ =>
        {
            Assert.False(session.IsActive);
            events.Add("time");
        };
        session.OnSessionEnd += result =>
        {
            Assert.False(session.IsActive);
            events.Add("end");
            resultEvents.Add(result);
        };
        Play(session, script);
        events.Clear();
        var lastCard = Key(session.CurrentCard);
        var lastOptions = session.CurrentOptions.Select(Key).ToArray();
        End(session, reason);
        session.Surrender();
        session.Tick(100);
        session.SelectOption(0);
        session.Start();
        var result = Assert.Single(resultEvents);
        Assert.Equal(reason, result.Reason);
        Assert.Equal(stage, result.ChainCount);
        Assert.Equal(10, result.BasePot);
        Assert.Equal(stage == 5 ? 10 : 12, result.MaxPot);
        Assert.Equal(stage >= 12, result.IsMaxReached);
        Assert.Equal(stage == 15 ? 3 : 0, result.OverflowCount);
        Assert.Equal(stage switch { 5 => 0.5f, 11 => 1.1f, _ => 1.2f }, result.DamageReductionFactor);
        Assert.Equal(lastCard, Key(session.CurrentCard));
        Assert.Equal(lastOptions, session.CurrentOptions.Select(Key));
        Assert.Equal(reason == EndReason.TimeUp ? 0 : 20, session.TimeRemaining);
        Assert.Equal(reason switch
        {
            EndReason.WrongCard => new[] { "failed", "end" },
            EndReason.TimeUp => new[] { "time", "end" },
            _ => new[] { "end" }
        }, events);
    }

    [Fact]
    public void DeadlockDoesNotStartAnImplicitTwoSecondTimer()
    {
        var config = Config(solvable: 0);
        var script = Find(config, CardType.Number);
        var deadlocks = new List<bool>();
        var session = Start(config, script, s => s.OnNewRound += (_, _, dead) => deadlocks.Add(dead));
        Play(session, script);
        Assert.Equal(new[] { false, true }, deadlocks);
        session.Tick(3);
        Assert.True(session.IsActive);
        Assert.Equal(17, session.TimeRemaining);
        HackResult? result = null;
        session.OnSessionEnd += value => result = value;
        session.Surrender();
        Assert.Equal(EndReason.Surrender, result!.Reason);
        Assert.Equal(0.1f, result.DamageReductionFactor);
    }

    [Theory]
    [InlineData(CardType.Reverse)]
    [InlineData(CardType.Wild)]
    public void MaxPotOverflowDoesNotCommitHalfOfTheChosenCard(CardType special)
    {
        var config = Config(basePot: int.MaxValue, wild: special == CardType.Wild ? 1 : 0);
        var script = Find(config, special);
        var session = Start(config, script);
        var before = Snapshot(session);
        var success = 0;
        session.OnChainSuccess += _ => success++;
        Assert.Throws<OverflowException>(() => session.SelectOption(script.Indices[0]));
        Assert.Equal(before, Snapshot(session));
        Assert.Equal(0, success);
    }

    [Fact]
    public void ChainCounterOverflowCannotWrapOrEmitSuccess()
    {
        var config = Config();
        var script = Find(config, CardType.Number);
        var session = Start(config, script);
        SetField(session, "_chainCount", int.MaxValue);
        SetField(session, "_overflowCount", int.MaxValue - 10);
        SetField(session, "_isMaxLatched", true);
        var before = Snapshot(session);
        var success = 0;
        session.OnChainSuccess += _ => success++;
        Assert.Throws<OverflowException>(() => session.SelectOption(script.Indices[0]));
        Assert.Equal(before, Snapshot(session));
        Assert.Equal(0, success);
    }

    [Fact]
    public void NextRoundRandomFailureDoesNotCommitCardOrReward()
    {
        var config = Config();
        var random = new CountingRandom();
        var session = new HackSession(config, random);
        session.Start();
        var number = Array.FindIndex(session.CurrentOptions, c => c.Type == CardType.Number);
        Assert.True(number >= 0);
        var before = Snapshot(session);
        var successes = 0;
        session.OnChainSuccess += _ => successes++;
        random.Fail = true;
        Assert.Throws<InvalidOperationException>(() => session.SelectOption(number));
        Assert.Equal(before, Snapshot(session));
        Assert.Equal(0, successes);
        random.Fail = false;
        session.SelectOption(number);
        Assert.Equal(1, session.ChainCount);
    }

    [Fact]
    public void SameSeedAndInputsReplayFullEventTraceAndResult()
    {
        var config = Config();
        var script = Find(config, TwoReversesThenNumbers(13));
        Assert.Equal(Trace(config, script), Trace(config, script));
    }

    private static string[] Trace(HackDifficultyConfig config, SessionScript script)
    {
        var log = new List<string>();
        var session = Start(config, script, s =>
        {
            s.OnNewRound += (card, options, dead) => log.Add($"round:{Key(card)}:{string.Join(";", options.Select(Key))}:{dead}");
            s.OnChainSuccess += n => log.Add($"chain:{n}");
            s.OnDirectionChanged += d => log.Add($"direction:{d}");
            s.OnMaxReached += n => log.Add($"max:{n}");
            s.OnOverflow += n => log.Add($"overflow:{n}");
            s.OnSessionEnd += r => log.Add($"end:{r.Reason}:{r.ChainCount}:{r.MaxPot}:{r.OverflowCount}:{r.DamageReductionFactor}");
        });
        Play(session, script);
        session.Surrender();
        return log.ToArray();
    }

    private static string Snapshot(HackSession s) =>
        $"{s.IsActive}/{s.ChainCount}/{s.MaxPot}/{s.OverflowCount}/{s.IsMaxLatched}/{s.CurrentDirection}/{s.TimeRemaining}/{Key(s.CurrentCard)}/{string.Join(";", s.CurrentOptions.Select(Key))}";

    private static void SetField<T>(HackSession session, string field, T value) =>
        typeof(HackSession).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(session, value);
}
