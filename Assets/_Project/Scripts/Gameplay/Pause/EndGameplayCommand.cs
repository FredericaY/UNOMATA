using System;
using QFramework;
namespace Unomata.Gameplay
{
    public sealed class EndGameplayCommand : AbstractCommand
    {
        private readonly Guid _context; private readonly int _frame;
        public EndGameplayCommand(Guid context, int frame) { _context = context; _frame = frame; }
        protected override void OnExecute() => this.GetSystem<GameplayRuntimeSystem>().End(_context, _frame);
    }
}
