using System;
using QFramework;

namespace Unomata.Gameplay
{
    public sealed class GameplayClockSystem : AbstractSystem
    {
        private GameplayClockModel _model;
        private GamePauseSystem _pause;
        protected override void OnInit()
        {
            _model = this.GetModel<GameplayClockModel>();
            _pause = this.GetSystem<GamePauseSystem>();
        }

        public bool Begin(Guid context)
        {
            if (context == Guid.Empty) return false;
            if (_model.Context != Guid.Empty) return _model.Context == context;
            _model.Context = context;
            _model.Time = 0;
            _model.Delta = 0;
            _model.Frame = -1;
            _model.IsFrameBlocked = true;
            return true;
        }

        public bool Advance(Guid context, int frame, float delta)
        {
            if (context == Guid.Empty || context != _model.Context || frame <= _model.Frame) return false;
            if (float.IsNaN(delta) || float.IsInfinity(delta) || delta < 0)
                throw new ArgumentOutOfRangeException(nameof(delta));
            bool blocked = _pause.BeginFrame(context, frame);
            double nextTime = _model.Time + (blocked ? 0 : delta);
            if (double.IsInfinity(nextTime)) throw new ArgumentOutOfRangeException(nameof(delta));
            _model.Frame = frame;
            _model.IsFrameBlocked = blocked;
            _model.Delta = blocked ? 0 : delta;
            _model.Time = nextTime;
            return true;
        }

        public void End(Guid context)
        {
            if (context == Guid.Empty || context != _model.Context) return;
            _model.Context = Guid.Empty;
            _model.Delta = 0;
            _model.IsFrameBlocked = true;
        }
    }
}
