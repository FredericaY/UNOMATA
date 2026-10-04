using System;
using QFramework;

namespace Unomata.Gameplay
{
    public sealed class GamePauseSystem : AbstractSystem
    {
        private GamePauseModel _model;
        protected override void OnInit() { _model = this.GetModel<GamePauseModel>(); }

        public bool Begin(Guid context, bool focused, bool suspended, int frame)
        {
            if (context == Guid.Empty || frame < 0) return false;
            if (_model.Context != Guid.Empty) return _model.Context == context;
            _model.Context = context;
            _model.Reasons = (focused ? PauseReason.None : PauseReason.FocusLost) |
                (suspended ? PauseReason.ApplicationSuspended : PauseReason.None);
            _model.TransitionFrame = frame;
            _model.ResumePending = false;
            _model.Revision++;
            Publish(context, frame);
            return true;
        }

        public bool SetReason(Guid context, PauseReason reason, bool enabled, int frame)
        {
            if (context == Guid.Empty || context != _model.Context || frame < 0) return false;
            if (reason != PauseReason.Manual && reason != PauseReason.FocusLost && reason != PauseReason.ApplicationSuspended)
                throw new ArgumentOutOfRangeException(nameof(reason));
            var next = enabled ? _model.Reasons | reason : _model.Reasons & ~reason;
            if (next == _model.Reasons) return true;
            bool wasPaused = _model.IsPaused;
            _model.Reasons = next;
            _model.Revision++;
            if (wasPaused != _model.IsPaused) _model.TransitionFrame = frame;
            if (wasPaused && !_model.IsPaused) _model.ResumePending = true;
            Publish(context, frame);
            return true;
        }

        public bool ToggleManual(Guid context, int frame)
        {
            if ((_model.Reasons & (PauseReason.FocusLost | PauseReason.ApplicationSuspended)) != 0) return false;
            return SetReason(context, PauseReason.Manual, (_model.Reasons & PauseReason.Manual) == 0, frame);
        }

        public bool BlocksFrame(Guid context, int frame) => context == Guid.Empty || context != _model.Context ||
            _model.IsPaused || _model.ResumePending || _model.TransitionFrame == frame;

        public bool BeginFrame(Guid context, int frame)
        {
            bool blocked = BlocksFrame(context, frame);
            if (context == _model.Context && !_model.IsPaused && _model.ResumePending)
            {
                _model.ResumePending = false;
                _model.TransitionFrame = frame;
            }
            return blocked;
        }

        public void End(Guid context, int frame)
        {
            if (context == Guid.Empty || context != _model.Context) return;
            _model.Context = Guid.Empty;
            _model.Reasons = PauseReason.None;
            _model.ResumePending = false;
            _model.TransitionFrame = frame;
            _model.Revision++;
            this.SendEvent(new GamePauseChangedEvent(context, PauseReason.None, frame, _model.Revision, true));
        }

        private void Publish(Guid context, int frame) =>
            this.SendEvent(new GamePauseChangedEvent(context, _model.Reasons, frame, _model.Revision));
    }
}
