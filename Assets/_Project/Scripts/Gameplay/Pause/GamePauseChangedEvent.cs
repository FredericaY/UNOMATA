using System;

namespace Unomata.Gameplay
{
    public readonly struct GamePauseChangedEvent
    {
        public Guid Context { get; }
        public PauseReason Reasons { get; }
        public bool IsPaused => Reasons != PauseReason.None;
        public bool IsReleased { get; }
        public int Frame { get; }
        public long Revision { get; }

        public GamePauseChangedEvent(Guid context, PauseReason reasons, int frame, long revision, bool released = false)
        {
            Context = context;
            Reasons = reasons;
            Frame = frame;
            Revision = revision;
            IsReleased = released;
        }
    }
}
