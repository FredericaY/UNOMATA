using System.Text.Json;
using Xunit;

namespace Unomata.Core.Tests.CardChain;

public sealed class CoreUnityFixtureTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true, WriteIndented = true };
    public static readonly string[] Names = { "timeup", "wrong-card", "surrender", "deadlock", "overflow", "just-max", "overflow-reverse", "overflow-wild" };

    [Fact]
    public void RecordedFixturesMatchVerifiedRecipes()
    {
        var export = Environment.GetEnvironmentVariable("UNOMATA_WRITE_CORE_FIXTURES");
        foreach (var recipe in Recipes())
        {
            var random = new RecordingRandom(recipe.Seed);
            var session = new HackSession(recipe.Config.ToConfig(), random);
            using var trace = new Trace(session);
            session.Start();
            var steps = new List<Step>();
            foreach (var index in recipe.Indices)
            {
                Assert.True(session.IsActive);
                steps.Add(new Step { Kind = "tick", Delta = 0.1f });
                session.Tick(0.1f);
                steps.Add(new Step { Kind = "select", Index = index, Card = CardKey(session.CurrentOptions[index]) });
                session.SelectOption(index);
            }
            if (recipe.Expected.Reason == (int)EndReason.TimeUp)
            {
                steps.Add(new Step { Kind = "tick", Delta = session.TimeRemaining });
                session.Tick(session.TimeRemaining);
            }
            else if (recipe.Expected.Reason == (int)EndReason.Surrender)
            {
                steps.Add(new Step { Kind = "surrender" });
                session.Surrender();
            }
            CheckResult(recipe.Expected, trace);
            var fixture = new Fixture
            {
                SchemaVersion = 1, Name = recipe.Name, Seed = recipe.Seed, Config = recipe.Config,
                Rolls = random.Calls.ToArray(), Steps = steps.ToArray(), Expected = recipe.Expected,
                Events = trace.Events.ToArray(), MaxSteps = 64
            };
            Replay(fixture);
            string json = JsonSerializer.Serialize(fixture, Json) + "\n";
            if (export is not null)
            {
                string expectedDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../..", "Tools/CoreUnityFixtures"));
                Assert.Equal(expectedDirectory, Path.GetFullPath(export));
                Directory.CreateDirectory(export);
                File.WriteAllText(Path.Combine(export, recipe.Name + ".json"), json);
            }
            else
            {
                var checkedIn = Load(recipe.Name);
                Assert.Equal(JsonSerializer.Serialize(fixture, Json), JsonSerializer.Serialize(checkedIn, Json));
            }
        }
    }

    [Theory]
    [InlineData("timeup")] [InlineData("wrong-card")] [InlineData("surrender")] [InlineData("deadlock")]
    [InlineData("overflow")] [InlineData("just-max")] [InlineData("overflow-reverse")] [InlineData("overflow-wild")]
    public void PublishedInputTapeDrivesRealPublicSession(string name) => Replay(Load(name));

    [Theory]
    [InlineData("empty-rolls")] [InlineData("wrong-request")] [InlineData("bad-card")] [InlineData("step-limit")] [InlineData("extra-roll")]
    public void InvalidInputTapeFailsClearly(string fault)
    {
        var fixture = Load("overflow");
        if (fault == "empty-rolls") fixture.Rolls = Array.Empty<Roll>();
        if (fault == "wrong-request") fixture.Rolls[0].Kind = "int";
        if (fault == "bad-card") fixture.Steps.First(s => s.Kind == "select").Card = "Wrong/Card";
        if (fault == "step-limit") fixture.MaxSteps = 1;
        if (fault == "extra-roll") fixture.Rolls = fixture.Rolls.Append(new Roll { Kind = "double", Value = 0.5 }).ToArray();
        Assert.Throws<InvalidOperationException>(() => Replay(fixture));
    }

    [Fact]
    public void DefaultRandomAndThreeToFiveOptionsRemainUsable()
    {
        foreach (int count in new[] { 3, 4, 5 })
        {
            var session = new HackSession(new Config { OptionCount = count }.ToConfig());
            using var trace = new Trace(session);
            session.Start();
            Assert.Equal(count, session.CurrentOptions.Length);
            session.Surrender();
            Assert.Single(trace.Results);
            Assert.Equal(0, trace.Results[0].ChainCount);
        }
    }

    private static Fixture Load(string name) =>
        JsonSerializer.Deserialize<Fixture>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "CoreUnityFixtures", name + ".json")), Json)
        ?? throw new InvalidOperationException("Missing fixture " + name);

    private static void Replay(Fixture fixture)
    {
        var random = new PlaybackRandom(fixture.Rolls);
        var session = new HackSession(fixture.Config.ToConfig(), random);
        using var trace = new Trace(session);
        int steps = 1;
        session.Start();
        foreach (var step in fixture.Steps)
        {
            if (++steps > fixture.MaxSteps) throw new InvalidOperationException("Fixture exceeded operation limit.");
            if (step.Kind == "tick") session.Tick(step.Delta);
            else if (step.Kind == "surrender") session.Surrender();
            else if (step.Kind == "select")
            {
                if (step.Index < 0 || step.Index >= session.CurrentOptions.Length || CardKey(session.CurrentOptions[step.Index]) != step.Card)
                    throw new InvalidOperationException("Fixture card/index mismatch.");
                session.SelectOption(step.Index);
            }
            else throw new InvalidOperationException("Unknown fixture operation.");
        }
        random.AssertExhausted();
        CheckResult(fixture.Expected, trace);
        Assert.Equal(fixture.Events, trace.Events);
        int events = trace.Events.Count;
        session.Start(); session.Tick(100); session.SelectOption(0); session.Surrender();
        Assert.Equal(events, trace.Events.Count);
        Assert.False(session.IsActive);
    }

    private static void CheckResult(Expected expected, Trace trace)
    {
        var result = Assert.Single(trace.Results);
        Assert.Equal((EndReason)expected.Reason, result.Reason);
        Assert.Equal(expected.ChainCount, result.ChainCount);
        Assert.Equal(expected.BasePot, result.BasePot);
        Assert.Equal(expected.MaxPot, result.MaxPot);
        Assert.Equal(expected.OverflowCount, result.OverflowCount);
        Assert.Equal(expected.IsMaxReached, result.IsMaxReached);
        Assert.Equal(expected.Factor, result.DamageReductionFactor);
        Assert.Equal(expected.SawDeadlock, trace.SawDeadlock);
    }

    private static IEnumerable<Recipe> Recipes()
    {
        var regular = new Config();
        yield return new("timeup", regular, 0, new[] {0,0,4}, new(EndReason.TimeUp,3,10,10,0,false,0.3f));
        yield return new("wrong-card", regular, 0, new[] {0,0,4,0}, new(EndReason.WrongCard,3,10,10,0,false,0.3f));
        yield return new("surrender", regular, 0, new[] {0,0,4}, new(EndReason.Surrender,3,10,10,0,false,0.3f));
        yield return new("deadlock", new Config {SolvableRate=0}, 0, new[] {0}, new(EndReason.Surrender,1,10,10,0,false,0.1f,true));
        yield return new("overflow", regular, 20, new[] {1,3,4,0,3,2,3,0,4,4,4,3,2,1,2}, new(EndReason.Surrender,15,10,12,3,true,1.2f));
        // Existing independent test preparation finds inputs; exported fixtures and Unity use public APIs only.
        var just = SessionTestDriver.Find(regular.ToConfig(), SessionTestDriver.TwoReversesThenNumbers(10));
        yield return new("just-max", regular, just.Seed, just.Indices, new(EndReason.Surrender,12,10,12,0,true,1.2f));
        foreach (var special in new[] { CardType.Reverse, CardType.Wild })
        {
            var config = new Config { TargetChainCount=1, WildAppearRate=special==CardType.Wild ? 1 : 0 };
            var input = SessionTestDriver.Find(config.ToConfig(), CardType.Number, special);
            yield return new("overflow-"+special.ToString().ToLowerInvariant(),config,input.Seed,input.Indices,
                new(EndReason.Surrender,2,1,1,1,true,1));
        }
    }

    private sealed record Recipe(string Name, Config Config, int Seed, int[] Indices, Expected Expected);
    private static string CardKey(CardData card) => $"{card.Type}/{card.Color?.ToString() ?? "-"}/{card.Number?.ToString() ?? "-"}";

    public sealed class Config
    {
        public int OptionCount = 5, TargetChainCount = 10;
        public float TotalTime = 20, SolvableRate = 1, WildAppearRate;
        public HackDifficultyConfig ToConfig() => new()
        {
            OptionCount=OptionCount,TargetChainCount=TargetChainCount,TotalTime=TotalTime,
            SolvableRate=SolvableRate,WildAppearRate=WildAppearRate
        };
    }
    public sealed class Fixture
    {
        public int SchemaVersion, Seed, MaxSteps;
        public string Name = "";
        public Config Config = new();
        public Roll[] Rolls = Array.Empty<Roll>();
        public Step[] Steps = Array.Empty<Step>();
        public Expected Expected = new();
        public string[] Events = Array.Empty<string>();
    }
    public sealed class Roll { public string Kind=""; public int Min,Max; public double Value; }
    public sealed class Step { public string Kind="",Card=""; public int Index; public float Delta; }
    public sealed class Expected
    {
        public int Reason,ChainCount,BasePot,MaxPot,OverflowCount;
        public bool IsMaxReached,SawDeadlock;
        public float Factor;
        public Expected() { }
        public Expected(EndReason reason,int chain,int baseline,int max,int overflow,bool latched,float factor,bool dead=false)
        {Reason=(int)reason;ChainCount=chain;BasePot=baseline;MaxPot=max;OverflowCount=overflow;IsMaxReached=latched;Factor=factor;SawDeadlock=dead;}
    }

    private sealed class RecordingRandom(int seed) : Random
    {
        private readonly Random _random = new(seed);
        internal readonly List<Roll> Calls = new();
        public override double NextDouble() { var n=_random.NextDouble();Calls.Add(new Roll{Kind="double",Value=n});return n; }
        public override int Next(int minValue,int maxValue) { int n=_random.Next(minValue,maxValue);Calls.Add(new Roll{Kind="int",Min=minValue,Max=maxValue,Value=n});return n; }
    }
    private sealed class PlaybackRandom(Roll[] rolls) : Random
    {
        private int _index;
        private Roll Take(string kind,int min=0,int max=0)
        {
            if (_index>=rolls.Length) throw new InvalidOperationException("Random tape exhausted.");
            var r=rolls[_index++];
            if(r.Kind!=kind || r.Min!=min || r.Max!=max || !double.IsFinite(r.Value) ||
                (kind=="double" ? r.Value<0 || r.Value>=1 : r.Value<min || r.Value>=max || r.Value!=Math.Truncate(r.Value)))
                throw new InvalidOperationException("Random request/range mismatch.");
            return r;
        }
        public override double NextDouble()=>Take("double").Value;
        public override int Next(int minValue,int maxValue)=>(int)Take("int",minValue,maxValue).Value;
        internal void AssertExhausted() { if(_index!=rolls.Length) throw new InvalidOperationException("Unused random input."); }
    }
    private sealed class Trace : IDisposable
    {
        private readonly HackSession _session;
        internal readonly List<string> Events=new();
        internal readonly List<HackResult> Results=new();
        internal bool SawDeadlock;
        internal Trace(HackSession s)
        {
            _session=s;
            s.OnNewRound+=Round;s.OnChainSuccess+=Success;s.OnChainFailed+=Failed;s.OnTimeUp+=TimeUp;
            s.OnMaxReached+=Max;s.OnOverflow+=Overflow;s.OnDirectionChanged+=Direction;s.OnSessionEnd+=End;
        }
        private void Round(CardData card,CardData[] options,bool dead)
        { SawDeadlock|=dead;Events.Add("round:"+CardKey(card)+":"+string.Join(";",options.Select(CardKey))+":"+dead); }
        private void Success(int n)=>Events.Add("success:"+n);
        private void Failed(int n)=>Events.Add("failed:"+n);
        private void TimeUp(int n)=>Events.Add("timeup:"+n);
        private void Max(int n)=>Events.Add("max:"+n);
        private void Overflow(int n)=>Events.Add("overflow:"+n);
        private void Direction(ChainDirection d)=>Events.Add("direction:"+d);
        private void End(HackResult r){Results.Add(r);Events.Add("end:"+r.Reason);}
        public void Dispose()
        {
            var s=_session;s.OnNewRound-=Round;s.OnChainSuccess-=Success;s.OnChainFailed-=Failed;s.OnTimeUp-=TimeUp;
            s.OnMaxReached-=Max;s.OnOverflow-=Overflow;s.OnDirectionChanged-=Direction;s.OnSessionEnd-=End;
        }
    }
}
