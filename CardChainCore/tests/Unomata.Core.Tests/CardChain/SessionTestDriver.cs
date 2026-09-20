using Xunit;

namespace Unomata.Core.Tests.CardChain;

internal sealed record SessionScript(int Seed, int[] Indices, CardData[] Cards);

internal static class SessionTestDriver
{
    internal static HackDifficultyConfig Config(int basePot = 10, float wild = 0, float solvable = 1) =>
        new() { OptionCount = 5, TargetChainCount = basePot, TotalTime = 20,
            SolvableRate = solvable, WildAppearRate = wild };

    internal static (CardType, CardColor?, int?) Key(CardData card) =>
        (card.Type, card.Color, card.Number);

    // Find a deterministic input recipe using the already independently tested A2/A3 primitives.
    // This does not calculate or inspect HackSession rewards/results.
    internal static SessionScript Find(HackDifficultyConfig config, params CardType[] recipe)
    {
        for (var seed = 0; seed < 10000; seed++)
        {
            var state = new SessionState();
            var random = new Random(seed);
            var round = OptionGenerator.Generate(state, config, random);
            var indices = new List<int>();
            var cards = new List<CardData>();
            foreach (var type in recipe)
            {
                var index = Array.FindIndex(round.Options, card =>
                    card.Type == type && CardChainRules.IsValidNext(card, state));
                if (index < 0) break;
                indices.Add(index);
                cards.Add(round.Options[index]);
                CardChainRules.ApplyPrev(round.Options[index], state);
                round = OptionGenerator.Generate(state, config, random);
            }
            if (indices.Count == recipe.Length)
                return new SessionScript(seed, indices.ToArray(), cards.ToArray());
        }
        throw new InvalidOperationException("No deterministic script found within 10000 seeds.");
    }

    internal static CardType[] Numbers(int count) => Enumerable.Repeat(CardType.Number, count).ToArray();
    internal static CardType[] TwoReversesThenNumbers(int count) =>
        new[] { CardType.Reverse, CardType.Reverse }.Concat(Numbers(count)).ToArray();

    internal static HackSession Start(HackDifficultyConfig config, SessionScript script,
        Action<HackSession>? subscribe = null)
    {
        var session = new HackSession(config, new Random(script.Seed));
        subscribe?.Invoke(session);
        session.Start();
        return session;
    }

    internal static void Play(HackSession session, SessionScript script, int count = -1)
    {
        var length = count < 0 ? script.Indices.Length : count;
        for (var i = 0; i < length; i++)
        {
            Assert.Equal(Key(script.Cards[i]), Key(session.CurrentOptions[script.Indices[i]]));
            session.SelectOption(script.Indices[i]);
            Assert.True(session.IsActive);
            Assert.Equal(Key(script.Cards[i]), Key(session.CurrentCard));
        }
    }

    internal static int WrongIndex(HackSession session)
    {
        var state = new SessionState { Direction = session.CurrentDirection };
        var current = session.CurrentCard;
        state.LastColor = current.Color;
        state.LastNumber = current.Number;
        var index = Array.FindIndex(session.CurrentOptions, card => !CardChainRules.IsValidNext(card, state));
        Assert.True(index >= 0, "Fixture must expose an actual illegal option.");
        return index;
    }

    internal static void End(HackSession session, EndReason reason)
    {
        if (reason == EndReason.TimeUp) session.Tick(session.TimeRemaining);
        else if (reason == EndReason.WrongCard) session.SelectOption(WrongIndex(session));
        else session.Surrender();
    }

    internal sealed class CountingRandom(int seed = 42) : Random(seed)
    {
        public int Calls { get; private set; }
        public bool Fail { get; set; }
        public override double NextDouble()
        {
            Calls++;
            if (Fail) throw new InvalidOperationException("Injected random failure.");
            return base.NextDouble();
        }
        public override int Next(int minValue, int maxValue)
        {
            Calls++;
            if (Fail) throw new InvalidOperationException("Injected random failure.");
            return base.Next(minValue, maxValue);
        }
    }
}
