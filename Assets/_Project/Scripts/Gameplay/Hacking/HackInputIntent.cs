using System;

namespace Unomata.Gameplay
{
    public enum HackInputKind { Toggle, Select }
    public readonly struct HackInputIntent
    {
        public Guid Context { get; }
        public Guid SessionId { get; }
        public int RoundRevision { get; }
        public long Epoch { get; }
        public int Frame { get; }
        public double Timestamp { get; }
        public HackInputKind Kind { get; }
        public int Index { get; }
        public HackInputIntent(Guid context, Guid session, int round, long epoch, int frame, double timestamp,
            HackInputKind kind, int index = -1)
        {
            Context = context; SessionId = session; RoundRevision = round; Epoch = epoch;
            Frame = frame; Timestamp = timestamp; Kind = kind; Index = index;
        }
    }
}
