using System;
using QFramework;
using Unomata.Core;
using UnityEngine;

namespace Unomata.Gameplay
{
    public sealed class HackSystem : AbstractSystem
    {
        private HackModel _model;
        private PlayerInputModel _input;
        private GameplayClockModel _clock;
        private GamePauseModel _pause;
        private EnemySystem _enemies;
        private IHackTargetWorldQuery _world;
        private IHackSessionFactory _factory;
        private HackResultLinker _linker;
        private IUnRegister _death, _unregistered;
        private HackSession _session;
        private HackResult _pendingResult;
        private HackingSettings _settings, _sessionSettings;
        private double _startedAt, _deadlockAt;
        private bool _callingCore, _finishing, _targetLost, _releaseRequested, _releaseContextRequested, _disposed;
        private HackEndKind _endKind;
        private int _lastTickFrame = -1, _lastInputFrame = -1, _endedFrame = -1;

        protected override void OnInit()
        {
            _model = this.GetModel<HackModel>(); _input = this.GetModel<PlayerInputModel>();
            _clock = this.GetModel<GameplayClockModel>(); _pause = this.GetModel<GamePauseModel>();
            _enemies = this.GetSystem<EnemySystem>(); _world = this.GetUtility<IHackTargetWorldQuery>();
            _factory = this.GetUtility<IHackSessionFactory>();
            _linker = new HackResultLinker(((IBelongToArchitecture)this).GetArchitecture());
            _death = this.RegisterEvent<EnemyDiedEvent>(e => TargetLost(e.Result.EnemyId));
            _unregistered = this.RegisterEvent<EnemyUnregisteredEvent>(e => TargetLost(e.EnemyId));
        }

        public bool Configure(Guid context, Guid host, HackingSettings settings, int[] ignoredColliders)
        {
            if (context == Guid.Empty || context != _clock.Context || host == Guid.Empty || _finishing || _callingCore || _disposed) return false;
            if (_model.HostId != Guid.Empty && (_model.HostId != host || _model.Context != context)) return false;
            if (!settings.TryValidate(out var error)) { Debug.LogWarning("[HackSystem] " + error); return false; }
            if (_model.Context != context)
            {
                _lastTickFrame = _lastInputFrame = _endedFrame = -1;
                _model.Outcome = default; _model.ResultUntil = 0;
                ResetInput();
            }
            _model.Context = context; _model.HostId = host; _settings = settings;
            _factory = this.GetUtility<IHackSessionFactory>();
            _world.SetIgnoredColliders(ignoredColliders);
            return true;
        }

        public void CaptureInput(Guid context, HackInputKind kind, int index, int frame, double timestamp)
        {
            if (context == Guid.Empty || context != _clock.Context || context != _model.Context ||
                _pause.IsPaused || frame < 0 || double.IsNaN(timestamp) || double.IsInfinity(timestamp) || timestamp < 0) return;
            if (kind != HackInputKind.Toggle && kind != HackInputKind.Select) return;
            if (_input.HackIntents.Count >= 32) return;
            var session = _model.IsActive ? _model.SessionId : Guid.Empty;
            int round = _model.PresentedSession == session && frame > _model.PresentedFrame ? _model.PresentedRound : -1;
            _input.HackIntents.Add(new HackInputIntent(context, session, round, _input.HackInputEpoch, frame, timestamp, kind, index));
        }

        public void ResetInput()
        {
            _input.HackIntents.Clear();
            _input.HackInputEpoch++;
        }

        public void AcknowledgePresentation(Guid context, Guid session, int round, int frame)
        {
            if (context != _model.Context || !_model.IsActive || session != _model.SessionId ||
                round != _model.RoundRevision || frame < _model.PresentedFrame) return;
            _model.PresentedSession = session; _model.PresentedRound = round; _model.PresentedFrame = frame;
        }

        public void ClearPresentation(Guid context, Guid session)
        {
            if (context != _model.Context || session != _model.SessionId) return;
            _model.PresentedSession = Guid.Empty; _model.PresentedRound = -1; _model.PresentedFrame = -1;
            // Losing a view must not reset movement or firing input.
            for (int i = _input.HackIntents.Count - 1; i >= 0; i--)
                if (_input.HackIntents[i].Kind == HackInputKind.Select) _input.HackIntents.RemoveAt(i);
        }

        public void Tick(Guid context, int frame)
        {
            if (context == Guid.Empty || context != _clock.Context || frame != _clock.Frame || frame <= _lastTickFrame) return;
            _lastTickFrame = frame;
            if (_clock.IsFrameBlocked || _pause.IsPaused) { ResetInput(); return; }
            if (_session == null || !_model.IsActive) return;
            if (!_enemies.Read(_model.TargetId).IsAlive) { TargetLost(_model.TargetId); return; }
            float dt = _clock.Delta;
            double startOfFrame = _clock.Time - dt;
            double deadlockLeft = _model.IsDeadlock ? Math.Max(0, _deadlockAt + _sessionSettings.DeadlockTime - startOfFrame) : double.PositiveInfinity;
            float sessionLeft = _session.TimeRemaining;
            if (deadlockLeft < sessionLeft && deadlockLeft <= dt)
            {
                if (deadlockLeft > 0) InvokeCore(() => _session.Tick((float)deadlockLeft));
                if (_session != null && _model.IsActive) Finish(HackEndKind.DeadlockTimeout);
            }
            else InvokeCore(() => _session.Tick(dt));
            RefreshCounters();
        }

        public void ProcessFrame(HackTargetFrame frame)
        {
            if (frame.Context == Guid.Empty || frame.Context != _model.Context || frame.Context != _clock.Context ||
                frame.HostId != _model.HostId || frame.Frame != _clock.Frame || frame.Frame <= _lastInputFrame) return;
            _lastInputFrame = frame.Frame;
            try
            {
                if (_pause.IsPaused || _clock.IsFrameBlocked) return;
                UpdateCandidate(frame);
                if (_endedFrame == frame.Frame || _finishing) return;
                bool toggle = false, tied = false;
                double earliest = double.PositiveInfinity;
                int selection = -1;
                foreach (var intent in _input.HackIntents)
                {
                    if (intent.Context != frame.Context || intent.Frame != frame.Frame || intent.Epoch != _input.HackInputEpoch ||
                        intent.SessionId != (_model.IsActive ? _model.SessionId : Guid.Empty)) continue;
                    if (intent.Kind == HackInputKind.Toggle) { toggle = true; continue; }
                    if (!_model.IsActive || intent.RoundRevision != _model.RoundRevision || intent.RoundRevision < 0 ||
                        intent.Index < 0 || intent.Index >= _model.Options.Count) continue;
                    if (intent.Timestamp < earliest) { earliest = intent.Timestamp; selection = intent.Index; tied = false; }
                    else if (intent.Timestamp == earliest && selection != intent.Index) tied = true;
                }
                if (!_model.IsActive)
                {
                    if (toggle && frame.CanPresent && _model.CandidateId != Guid.Empty) StartSession(_model.CandidateId);
                    return;
                }
                if (toggle && _clock.Time - _startedAt >= _sessionSettings.FGuardTime)
                { Finish(HackEndKind.PlayerSurrender); return; }
                if (frame.CanPresent && selection >= 0 && !tied)
                {
                    int index = selection;
                    InvokeCore(() => _session.SelectOption(index));
                    // A zero test window is an immediate host exit, after the Core notification batch returns.
                    if (_model.IsActive && _model.IsDeadlock && _sessionSettings.DeadlockTime == 0)
                        Finish(HackEndKind.DeadlockTimeout);
                }
            }
            finally { _input.HackIntents.Clear(); }
        }

        private void UpdateCandidate(HackTargetFrame frame)
        {
            _model.CandidateId = Guid.Empty;
            if (!frame.IsCameraReady || !frame.CanPresent || !_input.IsAiming.Value ||
                !CombatNumbers.IsFinite(frame.CameraPosition) || !CombatNumbers.IsFinite(frame.CameraForward) ||
                !CombatNumbers.IsFinite(frame.PlayerPosition) || frame.CameraForward.sqrMagnitude < .0001f) return;
            if (_world.IsInsideObstacle(frame.CameraPosition, .01f, _settings.TargetMask)) return;
            float rayRange = _settings.Range + Vector3.Distance(frame.CameraPosition, frame.PlayerPosition);
            if (!CombatNumbers.IsFinite(rayRange)) return;
            var hit = _world.Raycast(frame.CameraPosition, frame.CameraForward.normalized, rayRange, _settings.TargetMask);
            if (!hit.HasHit || Vector3.Distance(frame.PlayerPosition, hit.Point) > _settings.Range) return;
            var target = _enemies.ReadCollider(hit.ColliderId);
            if (!target.IsAlive) return;
            _model.CandidateId = target.Id;
            if (!_model.IsActive) _model.TargetPoint = hit.Point;
        }

        private void StartSession(Guid target)
        {
            if (_session != null || _model.IsActive || _finishing || !_enemies.Read(target).IsAlive) return;
            _sessionSettings = _settings;
            _session = _factory.Create(_settings.CreateCoreConfig());
            if (_session == null) throw new InvalidOperationException("Session factory returned no session.");
            _model.TotalTime = _sessionSettings.TotalTime;
            _model.SessionId = Guid.NewGuid(); _model.TargetId = target; _model.RoundRevision = 0;
            _model.PresentedSession = Guid.Empty; _model.PresentedRound = -1; _model.PresentedFrame = -1;
            _model.Outcome = default; _model.ResultUntil = 0;
            _startedAt = _clock.Time; _targetLost = false; _endKind = HackEndKind.None;
            _pendingResult = null;
            _session.OnNewRound += OnRound;
            _session.OnSessionEnd += OnEnd;
            InvokeCore(() => _session.Start());
        }

        private void OnRound(CardData current, CardData[] options, bool deadlock)
        {
            if (_disposed || _releaseRequested) return;
            _model.CurrentCard = HackCard.From(current);
            var cards = new HackCard[options.Length];
            for (int i = 0; i < cards.Length; i++) cards[i] = HackCard.From(options[i]);
            _model.Options = Array.AsReadOnly(cards);
            _model.RoundRevision++;
            _model.IsDeadlock = deadlock;
            if (deadlock) _deadlockAt = _clock.Time;
            _model.ViewRevision++;
            RefreshCounters();
        }
        private void OnEnd(HackResult result)
        { if (_disposed || _releaseRequested) return; _pendingResult = result; _model.IsActive = false; }

        private void RefreshCounters()
        {
            if (_session == null) return;
            _model.IsActive = _session.IsActive;
            _model.ChainCount = _session.ChainCount; _model.BasePot = _session.BasePot; _model.MaxPot = _session.MaxPot;
            _model.IsMaxReached = _session.IsMaxLatched; _model.OverflowCount = _session.OverflowCount;
            _model.TimeRemaining = _session.TimeRemaining; _model.Direction = _session.CurrentDirection;
            _model.DeadlockRemaining = _model.IsDeadlock ? (float)Math.Max(0, _deadlockAt + _sessionSettings.DeadlockTime - _clock.Time) : 0;
            _model.FGuardRemaining = (float)Math.Max(0, _startedAt + _sessionSettings.FGuardTime - _clock.Time);
        }

        private void InvokeCore(Action operation)
        {
            if (_callingCore || _session == null) throw new InvalidOperationException("Reentrant Core operation rejected by host.");
            _callingCore = true;
            try { operation(); }
            catch (AggregateException error) { Debug.LogException(error); }
            catch (Exception error)
            {
                Debug.LogException(error);
                DetachSession(); _model.IsActive = false; _endedFrame = _clock.Frame;
            }
            finally { _callingCore = false; }
            if (_disposed) return;
            if (_releaseRequested)
            {
                bool releaseContext = _releaseContextRequested;
                _releaseRequested = _releaseContextRequested = false;
                var context = _model.Context;
                EndHost(context, _model.HostId);
                if (releaseContext) EndContext(context);
                return;
            }
            RefreshCounters();
            if (_targetLost && _pendingResult == null && _model.IsActive) Finish(HackEndKind.TargetLost);
            else FlushResult();
        }

        private void Finish(HackEndKind kind)
        {
            if (_session == null || !_session.IsActive || _finishing) return;
            _endKind = kind;
            InvokeCore(() => _session.Surrender());
        }
        private void TargetLost(Guid id)
        {
            if (!_model.IsActive || id != _model.TargetId) return;
            _targetLost = true; _endKind = HackEndKind.TargetLost;
            if (!_callingCore) Finish(HackEndKind.TargetLost);
        }

        private void FlushResult()
        {
            if (_pendingResult == null || _finishing) return;
            _finishing = true;
            var result = _pendingResult; _pendingResult = null;
            var session = _model.SessionId; var target = _model.TargetId;
            var context = _model.Context;
            var kind = _targetLost ? HackEndKind.TargetLost : _endKind;
            if (kind == HackEndKind.None)
                kind = result.Reason == EndReason.TimeUp ? HackEndKind.TimeUp :
                    result.Reason == EndReason.WrongCard ? HackEndKind.WrongCard : HackEndKind.PlayerSurrender;
            _endedFrame = _clock.Frame;
            DetachSession(); _model.IsActive = false;
            try
            {
                bool applied = kind != HackEndKind.TargetLost && _enemies.Read(target).IsAlive &&
                    _linker.Apply(context, target, result.DamageReductionFactor, _sessionSettings.EffectTime);
                if (_disposed || _model.Context != context || _clock.Context != context || _model.SessionId != session) return;
                _model.Outcome = new HackOutcome(session, target, kind, result, applied);
                _model.ResultUntil = _clock.Time + 1.5;
                _model.ViewRevision++;
                this.SendEvent(new HackEndedEvent(_model.Outcome));
            }
            catch (Exception error) { Debug.LogException(error); }
            finally { _finishing = false; }
        }

        public void EndHost(Guid context, Guid host)
        {
            if (context != _model.Context || host != _model.HostId) return;
            if (_callingCore) { _releaseRequested = true; return; }
            DetachSession(); _pendingResult = null; ResetInput();
            _model.HostId = _model.Context = _model.CandidateId = Guid.Empty;
            _model.IsActive = false; _model.PresentedSession = Guid.Empty;
            _model.SessionId = _model.TargetId = Guid.Empty;
            _model.Outcome = default; _model.ResultUntil = 0;
            _model.Options = Array.Empty<HackCard>();
            _world.Clear();
        }
        public void EndContext(Guid context)
        {
            if (context == Guid.Empty || (_model.Context != Guid.Empty && context != _model.Context)) return;
            if (_callingCore) { _releaseRequested = _releaseContextRequested = true; return; }
            EndHost(context, _model.HostId);
            _model.SessionId = _model.TargetId = Guid.Empty;
            _model.Outcome = default; _model.ResultUntil = 0;
            _model.Options = Array.Empty<HackCard>();
            _lastTickFrame = _lastInputFrame = _endedFrame = -1;
        }
        private void DetachSession()
        {
            if (_session != null) { _session.OnNewRound -= OnRound; _session.OnSessionEnd -= OnEnd; }
            _session = null;
            _model.TotalTime = 0;
        }
        protected override void OnDeinit()
        {
            _disposed = true;
            _death?.UnRegister(); _unregistered?.UnRegister();
            _death = _unregistered = null;
            DetachSession(); _pendingResult = null; _world.Clear();
        }
    }
}
