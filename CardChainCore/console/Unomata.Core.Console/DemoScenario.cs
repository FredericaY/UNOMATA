namespace Unomata.Core.Console;

/// <summary>Input scripts verified by ConsoleScenarioScriptsTests against independent expected results.</summary>
internal sealed record DemoScenario(string Name, int Seed, int[] Selections, EndReason Reason,
    int Chain, int MaxPot, int Overflow, bool Latched, float Factor, bool Deadlock)
{
    internal static DemoScenario[]? Select(string name)
    {
        if (name == "all")
            return new[] { Create("timeup")!, Create("wrong-card")!, Create("surrender")!,
                Create("deadlock")!, Create("overflow")! };
        var scenario = Create(name);
        return scenario is null ? null : new[] { scenario };
    }

    private static DemoScenario? Create(string name) => name switch
    {
        "timeup" => new(name, 0, new[] { 0, 0, 4 }, EndReason.TimeUp, 3, 10, 0, false, 0.3f, false),
        "wrong-card" => new(name, 0, new[] { 0, 0, 4, 0 }, EndReason.WrongCard, 3, 10, 0, false, 0.3f, false),
        "surrender" => new(name, 0, new[] { 0, 0, 4 }, EndReason.Surrender, 3, 10, 0, false, 0.3f, false),
        "deadlock" => new(name, 0, new[] { 0 }, EndReason.Surrender, 1, 10, 0, false, 0.1f, true),
        "overflow" => new(name, 20, new[] { 1, 3, 4, 0, 3, 2, 3, 0, 4, 4, 4, 3, 2, 1, 2 },
            EndReason.Surrender, 15, 12, 3, true, 1.2f, false),
        _ => null
    };
}
