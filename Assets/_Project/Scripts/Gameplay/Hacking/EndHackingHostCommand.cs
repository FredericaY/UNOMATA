using System;
using QFramework;
namespace Unomata.Gameplay
{
    public sealed class EndHackingHostCommand : AbstractCommand
    {
        private readonly Guid _context, _host;
        public EndHackingHostCommand(Guid context, Guid host) { _context = context; _host = host; }
        protected override void OnExecute() => this.GetSystem<HackSystem>().EndHost(_context, _host);
    }
}
