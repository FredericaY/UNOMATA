using System;
using QFramework;

namespace Unomata.Gameplay
{
    public sealed class GamePauseModel : AbstractModel
    {
        public Guid Context { get; internal set; }
        public PauseReason Reasons { get; internal set; }
        public bool IsPaused => Reasons != PauseReason.None;
        public int TransitionFrame { get; internal set; } = -1;
        public long Revision { get; internal set; }
        public bool ResumePending { get; internal set; }
        protected override void OnInit() { }
        protected override void OnDeinit()
        {
            Context = Guid.Empty;
            Reasons = PauseReason.None;
            TransitionFrame = -1;
            Revision = 0;
            ResumePending = false;
        }
    }
}
