using System.Text.Json;
using Xunit;
using Xunit.Abstractions;
using static Unomata.Core.Tests.CardChain.SessionTestDriver;

namespace Unomata.Core.Tests.CardChain;

public class ConsoleScenarioScriptsTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("timeup")]
    [InlineData("wrong-card")]
    [InlineData("surrender")]
    [InlineData("deadlock")]
    [InlineData("overflow")]
    public void ProduceAndVerifyPublicInputScript(string name)
    {
        var config = Config(solvable: name == "deadlock" ? 0 : 1);
        var recipe = name switch
        {
            "overflow" => TwoReversesThenNumbers(13),
            "deadlock" => Numbers(1),
            _ => Numbers(3)
        };
        var script = Find(config, recipe);
        var results = new List<HackResult>();
        var sawDeadlock = false;
        var session = Start(config, script, s =>
        {
            s.OnSessionEnd += results.Add;
            s.OnNewRound += (_, _, dead) => sawDeadlock |= dead;
        });
        for (var i = 0; i < script.Indices.Length; i++)
        {
            session.Tick(0.1f);
            Assert.Equal(Key(script.Cards[i]), Key(session.CurrentOptions[script.Indices[i]]));
            session.SelectOption(script.Indices[i]);
        }
        var indices = script.Indices;
        if (name == "wrong-card")
        {
            var wrong = WrongIndex(session);
            indices = indices.Append(wrong).ToArray();
            session.Tick(0.1f);
            session.SelectOption(wrong);
        }
        else if (name == "timeup") session.Tick(session.TimeRemaining);
        else session.Surrender();
        var result = Assert.Single(results);
        Assert.Equal(name == "timeup" ? EndReason.TimeUp :
            name == "wrong-card" ? EndReason.WrongCard : EndReason.Surrender, result.Reason);
        Assert.Equal(name == "overflow" ? 15 : name == "deadlock" ? 1 : 3, result.ChainCount);
        Assert.Equal(name == "overflow" ? 12 : 10, result.MaxPot);
        Assert.Equal(name == "overflow" ? 3 : 0, result.OverflowCount);
        Assert.Equal(name == "overflow" ? 1.2f : name == "deadlock" ? 0.1f : 0.3f,
            result.DamageReductionFactor);
        Assert.Equal(name == "overflow", result.IsMaxReached);
        Assert.Equal(name == "deadlock", sawDeadlock);
        output.WriteLine(JsonSerializer.Serialize(new { name, script.Seed, indices, result }));
    }
}
