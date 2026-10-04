using System;
using QFramework;
namespace Unomata.Gameplay
{
    public sealed class GameplayRuntimeSystem : AbstractSystem
    {
        private GameplayClockModel _model;
        private GameplayClockSystem _clock;
        private GamePauseSystem _pause;
        private HackSystem _hacking;
        private EnemySystem _enemies;
        protected override void OnInit()
        {
            _model = this.GetModel<GameplayClockModel>(); _clock = this.GetSystem<GameplayClockSystem>();
            _pause = this.GetSystem<GamePauseSystem>(); _hacking = this.GetSystem<HackSystem>();
            _enemies = this.GetSystem<EnemySystem>();
        }
        public bool Begin(Guid context, bool focused, bool suspended, int frame)
        {
            if (context == Guid.Empty || frame < 0) return false;
            if (_model.Context != Guid.Empty) return _model.Context == context;
            if (!_clock.Begin(context)) return false;
            if (_pause.Begin(context, focused, suspended, frame)) return true;
            _clock.End(context); return false;
        }
        public void Tick(Guid context, int frame, float delta)
        {
            if (!_clock.Advance(context, frame, delta)) return;
            _enemies.TickHackEffects(context);
            _hacking.Tick(context, frame);
        }
        public void End(Guid context, int frame)
        {
            if (context == Guid.Empty || context != _model.Context) return;
            _clock.End(context);
            _hacking.EndContext(context);
            _enemies.ReleaseHackContext(context);
            _pause.End(context, frame);
        }
    }
}
