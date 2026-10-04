using System;
using QFramework;
namespace Unomata.Gameplay
{
    public sealed class ProcessHackingFrameCommand : AbstractCommand
    {
        private readonly HackTargetFrame _frame;
        public ProcessHackingFrameCommand(HackTargetFrame frame) { _frame = frame; }
        protected override void OnExecute() => this.GetSystem<HackSystem>().ProcessFrame(_frame);
    }
}
