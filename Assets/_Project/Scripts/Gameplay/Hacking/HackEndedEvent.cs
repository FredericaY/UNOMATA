namespace Unomata.Gameplay
{
    public readonly struct HackEndedEvent
    {
        public HackOutcome Outcome { get; }
        public HackEndedEvent(HackOutcome outcome) { Outcome = outcome; }
    }
}
