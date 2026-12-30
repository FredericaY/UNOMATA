using BehaviorDesigner.Runtime.Tasks;
using QFramework;

namespace Unomata.Gameplay
{
    // Selector 按优先级尝试三个分支。只提交意图，最终射击仍以本帧物理和存活校验为准。
    [TaskCategory("UNOMATA")]
    public sealed class DefenderDecision : Action
    {
        public DefenderIntent Intent;
        private CombatRoundModel _round;
        private IArchitecture _app;

        public override void OnStart()
        {
            _app = GameApp.Interface;
            _round = _app.GetModel<CombatRoundModel>();
        }

        public override TaskStatus OnUpdate()
        {
            if (_round.State != RoundState.Playing) return TaskStatus.Failure;
            if (Intent == DefenderIntent.Search && _round.Phase != DefenderPhase.Search) return TaskStatus.Failure;
            if (Intent == DefenderIntent.Charge && (_round.Phase != DefenderPhase.Patrol ||
                _round.ClearTime < _round.Settings.AcquireTime || _round.Remaining > 0)) return TaskStatus.Failure;
            _app.SendCommand(new ChooseDefenderCommand(_round.Id, Intent));
            return TaskStatus.Success;
        }
    }
}
