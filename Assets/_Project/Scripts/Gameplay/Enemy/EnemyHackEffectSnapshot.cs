using System;

namespace Unomata.Gameplay
{
    public readonly struct EnemyHackEffectSnapshot
    {
        public Guid EnemyId { get; }
        public float Factor { get; }
        public long Revision { get; }
        public bool HasTimedEffect { get; }
        public double SecondsRemaining { get; }
        public EnemyHackEffectSnapshot(Guid enemyId, float factor, long revision, bool timed, double secondsRemaining)
        { EnemyId = enemyId; Factor = factor; Revision = revision; HasTimedEffect = timed; SecondsRemaining = secondsRemaining; }
    }
}
