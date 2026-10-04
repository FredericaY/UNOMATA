using System;
using QFramework;
namespace Unomata.Gameplay
{
    public sealed class ConfigureHackingCommand : AbstractCommand
    {
        private readonly Guid _context, _host; private readonly HackingSettings _settings; private readonly int[] _ignored;
        public ConfigureHackingCommand(Guid context, Guid host, HackingSettings settings, int[] ignored) { _context = context; _host = host; _settings = settings; _ignored = ignored; }
        protected override void OnExecute() => this.GetSystem<HackSystem>().Configure(_context, _host, _settings, _ignored);
    }
}
