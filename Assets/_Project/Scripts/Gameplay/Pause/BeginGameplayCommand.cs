using System;
using QFramework;
namespace Unomata.Gameplay
{
    public sealed class BeginGameplayCommand : AbstractCommand
    {
        private readonly Guid _context; private readonly bool _focused, _suspended; private readonly int _frame;
        public BeginGameplayCommand(Guid context, bool focused, bool suspended, int frame) { _context = context; _focused = focused; _suspended = suspended; _frame = frame; }
        protected override void OnExecute() => this.GetSystem<GameplayRuntimeSystem>().Begin(_context, _focused, _suspended, _frame);
    }
}
