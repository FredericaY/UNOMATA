namespace Unomata.Core;

/// <summary>
/// Generates one shuffled round from the 48-card logical deck.
/// Logical duplicates retain draw weight, but each card value can appear only once per round.
/// </summary>
internal static class OptionGenerator
{
    // Each caller owns its cards. readonly on a cached list would not protect mutable CardData.
    internal static IReadOnlyList<CardData> Deck => BuildDeck();

    internal static IReadOnlyList<CardData> BuildDeck()
    {
        var deck = new List<CardData>(48);
        foreach (CardColor color in Enum.GetValues(typeof(CardColor)))
        {
            for (var number = 0; number <= 9; number++)
                deck.Add(new CardData { Type = CardType.Number, Color = color, Number = number });
            deck.Add(new CardData { Type = CardType.Reverse, Color = color });
            deck.Add(new CardData { Type = CardType.Reverse, Color = color });
        }
        return deck;
    }

    internal static (CardData[] Options, bool IsDeadlock) Generate(
        SessionState state, HackDifficultyConfig config, Random random)
    {
        var legalPool = new List<CardData>();
        var illegalPool = new List<CardData>();
        foreach (var card in BuildDeck())
            (CardChainRules.IsValidNext(card, state) ? legalPool : illegalPool).Add(card);

        var isSolvable = random.NextDouble() < config.SolvableRate;
        var hasWild = random.NextDouble() < config.WildAppearRate;
        var legalSlots = isSolvable ? 1 : 0;
        var illegalSlots = config.OptionCount - (hasWild ? 1 : 0) - legalSlots;

        // Capacity counts distinct values; draw probability still counts logical copies.
        var illegalCapacity = CountValues(illegalPool);
        if (illegalSlots > illegalCapacity)
        {
            legalSlots += illegalSlots - illegalCapacity;
            illegalSlots = illegalCapacity;
        }
        legalSlots = Math.Min(legalSlots, CountValues(legalPool));

        var options = new List<CardData>();
        SampleUniqueValues(legalPool, legalSlots, random, options);
        SampleUniqueValues(illegalPool, illegalSlots, random, options);
        if (hasWild) options.Add(new CardData { Type = CardType.Wild });

        for (var i = options.Count - 1; i > 0; i--)
        {
            var j = random.Next(0, i + 1);
            (options[i], options[j]) = (options[j], options[i]);
        }

        var isDeadlock = true;
        foreach (var card in options)
        {
            if (!CardChainRules.IsValidNext(card, state)) continue;
            isDeadlock = false;
            break;
        }
        return (options.ToArray(), isDeadlock);
    }

    private static int CountValues(List<CardData> cards)
    {
        var values = new HashSet<(CardType, CardColor?, int?)>();
        foreach (var card in cards) values.Add((card.Type, card.Color, card.Number));
        return values.Count;
    }

    private static void SampleUniqueValues(
        List<CardData> pool, int count, Random random, List<CardData> destination)
    {
        for (var i = 0; i < count && pool.Count > 0; i++)
        {
            // Draw from logical copies first: an unchosen Reverse retains weight two.
            var chosen = pool[random.Next(0, pool.Count)];
            destination.Add(chosen);
            for (var j = pool.Count - 1; j >= 0; j--)
            {
                var other = pool[j];
                if (other.Type == chosen.Type && other.Color == chosen.Color && other.Number == chosen.Number)
                    pool.RemoveAt(j);
            }
        }
    }
}
