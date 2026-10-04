using System;
using QFramework;
namespace Unomata.Gameplay
{
    public sealed class SetEnemyHackFactorCommand : AbstractCommand
    {
        private readonly Guid _id;
        private readonly float _factor;
        private readonly float? _duration;
        private readonly Guid _context;
        private readonly bool _hasExplicitContext;
        public SetEnemyHackFactorCommand(Guid id, float factor) { _id = id; _factor = factor; }
        public SetEnemyHackFactorCommand(Guid id, float factor, float duration)
        { _id = id; _factor = factor; _duration = duration; }
        public SetEnemyHackFactorCommand(Guid id, float factor, float duration, Guid context)
        { _id = id; _factor = factor; _duration = duration; _context = context; _hasExplicitContext = true; }
        protected override void OnExecute()
        {
            var system = this.GetSystem<EnemySystem>();
            if (_duration.HasValue)
                system.SetHackFactor(_id, _factor, _duration.Value,
                    _hasExplicitContext ? _context : this.GetModel<GameplayClockModel>()?.Context ?? Guid.Empty);
            else system.SetHackFactor(_id, _factor);
        }
    }
}
