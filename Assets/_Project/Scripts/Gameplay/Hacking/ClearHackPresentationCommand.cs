using System;
using QFramework;

namespace Unomata.Gameplay
{
    public sealed class ClearHackPresentationCommand : AbstractCommand
    {
        private readonly Guid _context, _session;
        public ClearHackPresentationCommand(Guid context, Guid session) { _context = context; _session = session; }
        protected override void OnExecute() => this.GetSystem<HackSystem>().ClearPresentation(_context, _session);
    }
}
