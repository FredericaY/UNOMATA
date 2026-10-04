using System;
using QFramework;

namespace Unomata.Gameplay
{
    public sealed class SetPauseReasonCommand : AbstractCommand
    {
        private readonly Guid _context;
        private readonly PauseReason _reason;
        private readonly bool _enabled;
        private readonly int _frame;
        public SetPauseReasonCommand(Guid context, PauseReason reason, bool enabled, int frame)
        { _context = context; _reason = reason; _enabled = enabled; _frame = frame; }
        protected override void OnExecute() => this.GetSystem<GamePauseSystem>().SetReason(_context, _reason, _enabled, _frame);
    }
}
