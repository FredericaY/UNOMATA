using System;
using QFramework;
namespace Unomata.Gameplay
{
    public sealed class AcknowledgeHackPresentationCommand : AbstractCommand
    {
        private readonly Guid _context, _session; private readonly int _round, _frame;
        public AcknowledgeHackPresentationCommand(Guid context, Guid session, int round, int frame) { _context = context; _session = session; _round = round; _frame = frame; }
        protected override void OnExecute() => this.GetSystem<HackSystem>().AcknowledgePresentation(_context, _session, _round, _frame);
    }
}
