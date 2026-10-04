using System;
using QFramework;

namespace Unomata.Gameplay
{
    public sealed class GameplayClockModel : AbstractModel
    {
        public Guid Context { get; internal set; }
        public double Time { get; internal set; }
        public float Delta { get; internal set; }
        public int Frame { get; internal set; } = -1;
        public bool IsFrameBlocked { get; internal set; } = true;
        protected override void OnInit() { }
        protected override void OnDeinit()
        {
            Context = Guid.Empty;
            Time = 0;
            Delta = 0;
            Frame = -1;
            IsFrameBlocked = true;
        }
    }
}
