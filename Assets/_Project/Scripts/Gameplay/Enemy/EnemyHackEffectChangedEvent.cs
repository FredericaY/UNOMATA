namespace Unomata.Gameplay
{
    public readonly struct EnemyHackEffectChangedEvent
    {
        public EnemyHackEffectSnapshot Effect { get; }
        public EnemyHackEffectChangedEvent(EnemyHackEffectSnapshot effect) { Effect = effect; }
    }
}
