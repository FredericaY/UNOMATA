using System;
using QFramework;

namespace Unomata.Gameplay
{
    public sealed class ToggleManualPauseCommand : AbstractCommand
    {
        private readonly Guid _context;
        private readonly int _frame;
        public ToggleManualPauseCommand(Guid context, int frame) { _context = context; _frame = frame; }
        protected override void OnExecute() => this.GetSystem<GamePauseSystem>().ToggleManual(_context, _frame);
    }
}
