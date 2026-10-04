using Unomata.Core;

namespace Unomata.Gameplay
{
    public readonly struct HackCard
    {
        public CardType Type { get; }
        public CardColor? Color { get; }
        public int? Number { get; }
        public HackCard(CardType type, CardColor? color, int? number) { Type = type; Color = color; Number = number; }
        public static HackCard From(CardData card) => new HackCard(card.Type, card.Color, card.Number);
        public static HackCard Empty => new HackCard(CardType.Empty, null, null);
    }
}
