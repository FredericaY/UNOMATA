using Xunit;
using static Unomata.Core.Tests.CardChain.SessionTestDriver;

namespace Unomata.Core.Tests.CardChain;

public class HackSessionEventsTests
{
    [Theory]
    [InlineData("start")]
    [InlineData("tick")]
    [InlineData("select")]
    [InlineData("surrender")]
    public void AllWritesAreRejectedInsideCallbacksAndGuardIsReleased(string operation)
    {
        var session = new HackSession(Config());
        Action<CardData, CardData[], bool> listener = (_, _, _) =>
        {
            Assert.True(session.IsActive);
            switch (operation)
            {
                case "start": session.Start(); break;
                case "tick": session.Tick(1); break;
                case "select": session.SelectOption(0); break;
                default: session.Surrender(); break;
            }
        };
        session.OnNewRound += listener;
        var error = Assert.Throws<AggregateException>(session.Start);
        Assert.IsType<InvalidOperationException>(Assert.Single(error.InnerExceptions));
        Assert.True(session.IsActive);
        Assert.Equal(0, session.ChainCount);
        Assert.Equal(20, session.TimeRemaining);
        session.OnNewRound -= listener;
        session.Surrender();
        Assert.False(session.IsActive);
    }

    [Fact]
    public void SuccessListenerFailuresDoNotHideMaxAndNewRound()
    {
        var config = Config(basePot: 1);
        var script = Find(config, CardType.Number);
        var session = Start(config, script);
        var log = new List<string>();
        session.OnChainSuccess += count =>
        {
            log.Add("success-failing");
            Assert.Equal(1, count);
            Assert.True(session.IsMaxLatched);
            Assert.Equal(Key(script.Cards[0]), Key(session.CurrentCard));
            throw new FormatException("first failure");
        };
        session.OnChainSuccess += _ => log.Add("success");
        session.OnMaxReached += _ => log.Add("max");
        session.OnNewRound += (_, options, _) =>
        {
            log.Add("round-failing");
            Assert.Equal(session.CurrentOptions.Select(Key), options.Select(Key));
            throw new ArgumentException("second failure");
        };
        session.OnNewRound += (_, _, _) => log.Add("round");
        var error = Assert.Throws<AggregateException>(() => session.SelectOption(script.Indices[0]));
        Assert.Equal(new[] { "success-failing", "success", "max", "round-failing", "round" }, log);
        Assert.Collection(error.InnerExceptions,
            e => Assert.IsType<FormatException>(e), e => Assert.IsType<ArgumentException>(e));
        Assert.Equal(1, session.ChainCount);
        session.Surrender(); // The dispatch guard is not left enabled by a subscriber error.
    }

    [Fact]
    public void FailedListenerAndEndListenerExceptionsStillDeliverResultExactlyOnce()
    {
        var config = Config();
        var script = Find(config, CardType.Number);
        var session = Start(config, script);
        Play(session, script);
        var log = new List<string>();
        var results = new List<HackResult>();
        session.OnChainFailed += _ => { log.Add("failed-throw"); throw new FormatException("failed"); };
        session.OnChainFailed += count =>
        {
            log.Add("failed");
            Assert.False(session.IsActive);
            Assert.Equal(1, count);
        };
        session.OnSessionEnd += _ => { log.Add("end-throw"); session.Surrender(); };
        session.OnSessionEnd += r => { log.Add("end"); results.Add(r); };
        var error = Assert.Throws<AggregateException>(() => session.SelectOption(WrongIndex(session)));
        Assert.Equal(new[] { "failed-throw", "failed", "end-throw", "end" }, log);
        Assert.Equal(2, error.InnerExceptions.Count);
        Assert.Equal(EndReason.WrongCard, Assert.Single(results).Reason);
        session.Surrender();
        session.Tick(100);
        Assert.Single(results);
    }

    [Fact]
    public void ListenerListIsSnapshottedPerEventAndLaterEventsSeeNewSubscriptions()
    {
        var config = Config();
        var script = Find(config, CardType.Number);
        var session = new HackSession(config, new Random(script.Seed));
        var log = new List<string>();
        var changed = false;
        Action<CardData, CardData[], bool> old = (_, _, _) => log.Add("old");
        Action<CardData, CardData[], bool> added = (_, _, _) => log.Add("added");
        session.OnNewRound += (_, _, _) =>
        {
            log.Add("first");
            if (changed) return;
            changed = true;
            session.OnNewRound -= old;
            session.OnNewRound += added;
        };
        session.OnNewRound += old;
        session.Start();
        Assert.Equal(new[] { "first", "old" }, log);
        log.Clear();
        session.OnChainSuccess += _ => session.OnNewRound += (_, _, _) => log.Add("added-during-success");
        session.SelectOption(script.Indices[0]);
        Assert.Equal(new[] { "first", "added", "added-during-success" }, log);
    }

    [Fact]
    public void CallbackQueriesObserveNextOptionsBeforeNewRoundEvent()
    {
        var config = Config();
        var script = Find(config, CardType.Number, CardType.Reverse);
        var session = Start(config, script);
        (CardType, CardColor?, int?)[]? successOptions = null;
        session.OnChainSuccess += _ => successOptions = session.CurrentOptions.Select(Key).ToArray();
        session.OnNewRound += (current, options, _) =>
        {
            Assert.Equal(Key(session.CurrentCard), Key(current));
            Assert.Equal(successOptions, options.Select(Key).ToArray());
        };
        Play(session, script);
        Assert.Equal(2, session.ChainCount);
        Assert.Equal(ChainDirection.Descending, session.CurrentDirection);
    }
}
