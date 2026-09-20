using Xunit;

namespace Unomata.Core.Tests.CardChain;

[Collection("Card templates")]
public class OptionGeneratorSafetyTests
{
    private static (CardType, CardColor?, int?) Key(CardData card) =>
        (card.Type, card.Color, card.Number);

    private static HackDifficultyConfig Config(int count = 5, float solvable = 0, float wild = 0) =>
        new() { OptionCount = count, TargetChainCount = 10, TotalTime = 20,
            SolvableRate = solvable, WildAppearRate = wild };

    [Theory]
    [InlineData(ChainDirection.Ascending)]
    [InlineData(ChainDirection.Descending)]
    public void Generate_DoesNotEmitBothLogicalCopiesOfReverse(ChainDirection direction)
    {
        var (options, deadlock) = OptionGenerator.Generate(
            new SessionState { Direction = direction }, Config(), new DuplicateReverseRandom());
        Assert.Equal(5, options.Length);
        Assert.Equal(5, options.Select(Key).Distinct().Count());
        Assert.False(deadlock);
    }

    [Fact]
    public void Generate_ReturnedCardMutationCannotPoisonAnotherGeneration()
    {
        var state = new SessionState();
        var (first, _) = OptionGenerator.Generate(state, Config(), new Random(42));
        var expected = first.Select(Key).ToArray();
        var changed = first[0];
        var original = Key(changed);
        try
        {
            changed.Type = CardType.Empty;
            changed.Color = null;
            changed.Number = null;
            var (second, _) = OptionGenerator.Generate(state, Config(), new Random(42));
            Assert.Equal(expected, second.Select(Key).ToArray());
        }
        finally
        {
            (changed.Type, changed.Color, changed.Number) = original;
        }
    }

    [Fact]
    public void DeckQueriesAndGeneratedResultsOwnTheirCards()
    {
        var firstDeck = OptionGenerator.Deck;
        var nextDeck = OptionGenerator.Deck;
        Assert.NotSame(firstDeck[0], nextDeck[0]);
        var (first, _) = OptionGenerator.Generate(new SessionState(), Config(), new Random(42));
        var (second, _) = OptionGenerator.Generate(new SessionState(), Config(), new Random(42));
        for (var i = 0; i < first.Length; i++)
        {
            Assert.Equal(Key(first[i]), Key(second[i]));
            Assert.NotSame(first[i], second[i]);
        }
    }

    [Fact]
    public void FirstDrawPreservesTwoReverseWeightsAndOneNumberWeight()
    {
        var counts = new Dictionary<(CardType, CardColor?, int?), int>();
        for (var slot = 0; slot < 48; slot++)
        {
            var (cards, _) = OptionGenerator.Generate(new SessionState(),
                Config(1, solvable: 1), new FirstSlotRandom(slot));
            var key = Key(Assert.Single(cards));
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        Assert.Equal(44, counts.Count);
        foreach (var color in Enum.GetValues<CardColor>())
        {
            Assert.Equal(2, counts[(CardType.Reverse, color, null)]);
            for (var number = 0; number < 10; number++)
                Assert.Equal(1, counts[(CardType.Number, color, number)]);
        }
    }

    public static IEnumerable<object[]> MatrixCases()
    {
        for (var state = 0; state < 8; state++)
        foreach (var count in new[] { 3, 4, 5 })
        foreach (var solvable in new[] { 0f, 1f })
        foreach (var wild in new[] { 0f, 1f })
            yield return new object[] { state, count, solvable, wild };
    }

    [Theory]
    [MemberData(nameof(MatrixCases))]
    public void Generate_StateAndProbabilityMatrix(int stateIndex, int count, float solvable, float wild)
    {
        var states = new[]
        {
            new SessionState(),
            new SessionState { Direction = ChainDirection.Descending },
            new SessionState { LastColor = CardColor.Red },
            new SessionState { LastColor = CardColor.Blue, Direction = ChainDirection.Descending },
            new SessionState { LastColor = CardColor.Green, LastNumber = 5 },
            new SessionState { LastColor = CardColor.Yellow, LastNumber = 5, Direction = ChainDirection.Descending },
            new SessionState { LastColor = CardColor.Red, LastNumber = 9 },
            new SessionState { LastColor = CardColor.Blue, LastNumber = 0, Direction = ChainDirection.Descending }
        };
        var state = states[stateIndex];
        var before = (state.LastColor, state.LastNumber, state.Direction);
        for (var seed = 0; seed < 50; seed++)
        {
            var config = Config(count, solvable, wild);
            var (cards, deadlock) = OptionGenerator.Generate(state, config, new Random(seed));
            Assert.Equal(count, cards.Length);
            Assert.Equal(count, cards.Select(Key).Distinct().Count());
            Assert.DoesNotContain(cards, c => c.Type == CardType.Empty);
            Assert.Equal(wild == 1 ? 1 : 0, cards.Count(c => c.Type == CardType.Wild));
            Assert.Equal(!cards.Any(c => CardChainRules.IsValidNext(c, state)), deadlock);
            if (state.LastColor == null || solvable == 1 || wild == 1) Assert.False(deadlock);
            else Assert.True(deadlock);
            var (replayed, replayDeadlock) = OptionGenerator.Generate(state, config, new Random(seed));
            Assert.Equal(cards.Select(Key), replayed.Select(Key));
            Assert.Equal(deadlock, replayDeadlock);
        }
        Assert.Equal(before, (state.LastColor, state.LastNumber, state.Direction));
    }

    [Fact]
    public void ExhaustedValueCapacityReturnsUniqueShortArray()
    {
        var (cards, deadlock) = OptionGenerator.Generate(new SessionState(),
            Config(100, solvable: 1), new Random(42));
        Assert.Equal(44, cards.Length);
        Assert.Equal(44, cards.Select(Key).Distinct().Count());
        Assert.False(deadlock);
    }

    private sealed class DuplicateReverseRandom : Random
    {
        private int _call;
        public override double NextDouble() => 0.5;
        public override int Next(int minValue, int maxValue) =>
            _call++ switch { 0 => 10, 1 => 11, _ => minValue };
    }

    private sealed class FirstSlotRandom(int slot) : Random
    {
        public override double NextDouble() => 0.5;
        public override int Next(int minValue, int maxValue) => slot;
    }
}
