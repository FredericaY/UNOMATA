using System.Reflection;
using Xunit;
using static Unomata.Core.Tests.CardChain.SessionTestDriver;

namespace Unomata.Core.Tests.CardChain;

[Collection("Card templates")]
public class HackSessionLifecycleTests
{
    public static IEnumerable<object[]> InvalidConfigurations()
    {
        foreach (var value in new[] { 0, 2, 6, int.MaxValue })
            yield return new object[] { "options", (double)value };
        foreach (var value in new[] { 0, -1 })
            yield return new object[] { "base", (double)value };
        foreach (var field in new[] { "time", "solvable", "wild" })
        foreach (var value in new[] { -1d, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            yield return new object[] { field, value };
        yield return new object[] { "time", 0d };
        yield return new object[] { "solvable", 1.01d };
        yield return new object[] { "wild", 1.01d };
    }

    [Theory]
    [MemberData(nameof(InvalidConfigurations))]
    public void ConstructorRejectsInvalidConfigurationWithoutRandomDraws(string field, double value)
    {
        var config = Config();
        switch (field)
        {
            case "options": config.OptionCount = (int)value; break;
            case "base": config.TargetChainCount = (int)value; break;
            case "time": config.TotalTime = (float)value; break;
            case "solvable": config.SolvableRate = (float)value; break;
            case "wild": config.WildAppearRate = (float)value; break;
        }
        var random = new CountingRandom();
        Assert.Throws<ArgumentOutOfRangeException>(() => new HackSession(config, random));
        Assert.Equal(0, random.Calls);
    }

    [Fact]
    public void ConstructorRejectsNulls()
    {
        Assert.Throws<ArgumentNullException>(() => new HackSession(null!));
        Assert.Throws<ArgumentNullException>(() => new HackSession(null!, new Random(1)));
        Assert.Throws<ArgumentNullException>(() => new HackSession(Config(), null!));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void InitialStateAndConfigAreOwnedBySession(int count)
    {
        var config = Config();
        config.OptionCount = count;
        var session = new HackSession(config, new Random(42));
        config.OptionCount = 100;
        config.TotalTime = 100;
        config.TargetChainCount = 100;
        config.SolvableRate = float.NaN;
        config.WildAppearRate = 1;
        Assert.False(session.IsActive);
        Assert.Equal(0, session.ChainCount);
        Assert.Equal(0, session.OverflowCount);
        Assert.False(session.IsMaxLatched);
        Assert.Equal(10, session.BasePot);
        Assert.Equal(10, session.MaxPot);
        Assert.Equal(20, session.TimeRemaining);
        Assert.Equal(ChainDirection.Ascending, session.CurrentDirection);
        Assert.Equal((CardType.Empty, (CardColor?)null, (int?)null), Key(session.CurrentCard));
        Assert.Empty(session.CurrentOptions);
        var rounds = 0;
        session.OnNewRound += (current, options, deadlock) =>
        {
            rounds++;
            Assert.True(session.IsActive);
            Assert.Equal(CardType.Empty, current.Type);
            Assert.Equal(count, options.Length);
            Assert.False(deadlock);
            Assert.DoesNotContain(options, c => c.Type == CardType.Wild);
        };
        session.Start();
        session.Start();
        Assert.Equal(1, rounds);
    }

    [Fact]
    public void InactiveMethodsAreNoOpsAndEndedInstanceCannotRestart()
    {
        var random = new CountingRandom();
        var session = new HackSession(Config(), random);
        var rounds = 0;
        var ends = 0;
        session.OnNewRound += (_, _, _) => rounds++;
        session.OnSessionEnd += _ => ends++;
        session.Tick(float.NaN);
        session.SelectOption(-1);
        session.Surrender();
        Assert.Equal(0, random.Calls);
        Assert.Equal(0, ends);
        session.Start();
        var calls = random.Calls;
        session.Surrender();
        var retained = session.CurrentOptions.Select(Key).ToArray();
        session.Start();
        session.Tick(float.PositiveInfinity);
        session.SelectOption(int.MaxValue);
        session.Surrender();
        Assert.False(session.IsActive);
        Assert.Equal(1, rounds);
        Assert.Equal(1, ends);
        Assert.Equal(calls, random.Calls);
        Assert.Equal(retained, session.CurrentOptions.Select(Key));
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void ActiveInvalidTimeDoesNotMutateAnything(float delta)
    {
        var random = new CountingRandom();
        var session = new HackSession(Config(), random);
        session.Start();
        var calls = random.Calls;
        var options = session.CurrentOptions.Select(Key).ToArray();
        Assert.Throws<ArgumentOutOfRangeException>(() => session.Tick(delta));
        Assert.True(session.IsActive);
        Assert.Equal(20, session.TimeRemaining);
        Assert.Equal(0, session.ChainCount);
        Assert.Equal(calls, random.Calls);
        Assert.Equal(options, session.CurrentOptions.Select(Key));
    }

    [Theory]
    [InlineData(20f)]
    [InlineData(100f)]
    [InlineData(float.MaxValue)]
    public void ExactAndOversizedTickEndBeforeSubsequentSelection(float delta)
    {
        var session = new HackSession(Config());
        var events = new List<string>();
        session.OnTimeUp += count =>
        {
            events.Add("time");
            Assert.False(session.IsActive);
            Assert.Equal(0, session.TimeRemaining);
            Assert.Equal(0, count);
        };
        session.OnSessionEnd += result =>
        {
            events.Add("end");
            Assert.Equal(EndReason.TimeUp, result.Reason);
            Assert.Equal(0, result.DamageReductionFactor);
        };
        session.Start();
        session.Tick(delta);
        session.SelectOption(0);
        session.Tick(delta);
        Assert.Equal(new[] { "time", "end" }, events);
        Assert.Equal(0, session.ChainCount);
        Assert.Equal(0, session.TimeRemaining);
    }

    [Fact]
    public void FractionalTicksAndPublicRemainingBoundaryAreConsistent()
    {
        var session = new HackSession(Config());
        session.Start();
        session.Tick(0);
        Assert.Equal(20, session.TimeRemaining);
        for (var i = 0; i < 17; i++) session.Tick(0.1f);
        Assert.InRange(session.TimeRemaining, 18.29999f, 18.30001f);
        session.Tick(float.Epsilon);
        Assert.True(session.IsActive);
        session.Tick(session.TimeRemaining);
        Assert.False(session.IsActive);
        Assert.Equal(0, session.TimeRemaining);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(5)]
    [InlineData(int.MaxValue)]
    public void InvalidIndexDoesNotCauseWrongCardOrConsumeRandom(int index)
    {
        var random = new CountingRandom();
        var session = new HackSession(Config(), random);
        var failed = 0;
        session.OnChainFailed += _ => failed++;
        session.Start();
        var calls = random.Calls;
        Assert.Throws<ArgumentOutOfRangeException>(() => session.SelectOption(index));
        Assert.Equal(0, failed);
        Assert.True(session.IsActive);
        Assert.Equal(0, session.ChainCount);
        Assert.Equal(calls, random.Calls);
    }

    [Fact]
    public void QueriesAndEachRoundSubscriberReceiveIndependentDeepSnapshots()
    {
        var config = Config();
        var script = Find(config, CardType.Number);
        var session = Start(config, script, s =>
        {
            s.OnNewRound += (card, options, _) =>
            {
                card.Type = CardType.Wild;
                options[0].Type = CardType.Empty;
                Array.Reverse(options);
                options[0] = null!;
            };
            s.OnNewRound += (card, options, _) =>
            {
                Assert.Equal(Key(s.CurrentCard), Key(card));
                Assert.Equal(s.CurrentOptions.Select(Key), options.Select(Key));
            };
        });
        var original = session.CurrentOptions.Select(Key).ToArray();
        var changed = session.CurrentOptions;
        changed[0].Number = 999;
        changed[0] = null!;
        Array.Reverse(changed);
        var current = session.CurrentCard;
        current.Type = CardType.Number;
        current.Number = 99;
        Assert.Equal(original, session.CurrentOptions.Select(Key));
        Assert.Equal(CardType.Empty, session.CurrentCard.Type);
        Play(session, script);
        Assert.Equal(1, session.ChainCount);
    }

    [Fact]
    public void EmptyTemplateMutationDoesNotChangeNewSession()
    {
        var template = CardData.Empty;
        var original = Key(template);
        try
        {
            template.Type = CardType.Number;
            template.Color = CardColor.Red;
            template.Number = 9;
            var session = new HackSession(Config());
            Assert.Equal((CardType.Empty, (CardColor?)null, (int?)null), Key(session.CurrentCard));
            session.Start();
            Assert.Equal(CardType.Empty, session.CurrentCard.Type);
        }
        finally { (template.Type, template.Color, template.Number) = original; }
        Assert.Same(template, CardData.Empty);
    }

    [Fact]
    public void RandomFailureBeforeFirstRoundLeavesCreatedStateRetryable()
    {
        var random = new CountingRandom { Fail = true };
        var session = new HackSession(Config(), random);
        var rounds = 0;
        session.OnNewRound += (_, _, _) => rounds++;
        Assert.Throws<InvalidOperationException>(session.Start);
        Assert.False(session.IsActive);
        Assert.Empty(session.CurrentOptions);
        Assert.Equal(0, rounds);
        random.Fail = false;
        session.Start();
        Assert.True(session.IsActive);
        Assert.Equal(1, rounds);
    }

    [Fact]
    public void ResultIsReadOnlyAndSessionExposesOnlyEightFormalEvents()
    {
        Assert.Equal(8, typeof(HackSession).GetEvents().Length);
        Assert.Null(typeof(HackSession).GetProperty("TargetId"));
        Assert.Null(typeof(HackSession).GetEvent("OnComboTriggered"));
        Assert.Empty(typeof(HackResult).GetFields(BindingFlags.Public | BindingFlags.Instance));
        Assert.All(typeof(HackResult).GetProperties(), p => Assert.Null(p.SetMethod));
        Assert.Empty(typeof(HackResult).GetConstructors());
    }
}
