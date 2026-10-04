using System;
using QFramework;
namespace Unomata.Gameplay
{
    /// <summary>Records input intent; HackSystem owns arbitration and Core operations.</summary>
    public class StartHackCommand : AbstractCommand
    {
        private readonly Guid _context;
        private readonly int _frame;
        private readonly double _timestamp;
        public StartHackCommand() { }
        public StartHackCommand(Guid context, int frame, double timestamp)
        { _context = context; _frame = frame; _timestamp = timestamp; }
        protected override void OnExecute() =>
            this.GetSystem<HackSystem>()?.CaptureInput(_context, HackInputKind.Toggle, -1, _frame, _timestamp);
    }
}
