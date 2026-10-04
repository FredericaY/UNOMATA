using System;
using QFramework;
namespace Unomata.Gameplay
{
    /// <summary>Records input intent; HackSystem owns arbitration and Core operations.</summary>
    public class SelectCardCommand : AbstractCommand
    {
        private readonly Guid _context;
        private readonly int _frame, _index;
        private readonly double _timestamp;
        public SelectCardCommand() { }
        public SelectCardCommand(Guid context, int index, int frame, double timestamp)
        { _context = context; _index = index; _frame = frame; _timestamp = timestamp; }
        protected override void OnExecute() =>
            this.GetSystem<HackSystem>()?.CaptureInput(_context, HackInputKind.Select, _index, _frame, _timestamp);
    }
}
