namespace Unomata.Core.Console;

internal static class Program
{
    private const int MaxSteps = 64;

    private static int Main(string[] args)
    {
        string name;
        if (args.Length == 0) name = "all";
        else if (args.Length == 2 && args[0] == "--scenario") name = args[1];
        else return Usage("Expected --scenario <name>.");

        var scenarios = DemoScenario.Select(name);
        if (scenarios is null) return Usage($"Unknown scenario '{name}'.");
        return Execute(scenarios, MaxSteps, System.Console.Out, System.Console.Error);
    }

    private static int Usage(string error)
    {
        System.Console.Error.WriteLine(error);
        System.Console.Error.WriteLine("Usage: --scenario all|timeup|wrong-card|surrender|deadlock|overflow");
        return 2;
    }

    // Kept separate so failure-path verification can exercise the exact host boundary.
    internal static int Execute(DemoScenario[] scenarios, int maxSteps, TextWriter output, TextWriter error)
    {
        try
        {
            foreach (var scenario in scenarios) RunScenario(scenario, maxSteps, output);
            return 0;
        }
        catch (Exception exception)
        {
            error.WriteLine($"FAIL: {exception.GetType().Name}: {exception.Message}");
            return 1;
        }
    }

    private static void RunScenario(DemoScenario scenario, int maxSteps, TextWriter output)
    {
        var config = new HackDifficultyConfig
        {
            OptionCount = 5,
            TargetChainCount = 10,
            TotalTime = 20,
            SolvableRate = scenario.Name == "deadlock" ? 0 : 1,
            WildAppearRate = 0
        };
        output.WriteLine(FormattableString.Invariant(
            $"SCENARIO {scenario.Name} seed={scenario.Seed} options=5 base=10 time=20 solvable={config.SolvableRate} wild=0"));
        var session = new HackSession(config, new Random(scenario.Seed));
        using var trace = new SessionTrace(session, output);
        var steps = 0;
        void Step()
        {
            if (++steps > maxSteps) throw new InvalidOperationException($"Scenario {scenario.Name} exceeded {maxSteps} operations.");
        }
        Step();
        session.Start();
        foreach (var index in scenario.Selections)
        {
            if (!session.IsActive) throw new InvalidOperationException("Script continued after an unexpected early end.");
            Step();
            session.Tick(0.1f);
            Step();
            session.SelectOption(index);
        }
        if (scenario.Reason == EndReason.TimeUp)
        {
            Step();
            session.Tick(session.TimeRemaining);
        }
        else if (scenario.Reason == EndReason.Surrender)
        {
            Step();
            session.Surrender();
        }

        var result = trace.Result;
        if (session.IsActive || result is null || trace.EndCount != 1 ||
            result.Reason != scenario.Reason || result.ChainCount != scenario.Chain ||
            result.BasePot != 10 || result.MaxPot != scenario.MaxPot ||
            result.OverflowCount != scenario.Overflow || result.IsMaxReached != scenario.Latched ||
            result.DamageReductionFactor != scenario.Factor || trace.SawDeadlock != scenario.Deadlock)
            throw new InvalidOperationException($"Actual result did not match scenario {scenario.Name}.");
        output.WriteLine($"PASS {scenario.Name}");
    }
}
