using System;
using System.Collections.Generic;
using MagicaCloth2;
using QFramework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Unomata.Gameplay
{
    [DefaultExecutionOrder(-100), DisallowMultipleComponent]
    public sealed class GameplayRuntimeController : MonoBehaviour, IController
    {
        [SerializeField] private PlayerInput _playerInput;
        [SerializeField] private MagicaCloth[] _cloths = Array.Empty<MagicaCloth>();
        private IArchitecture _architecture;
        private GameplayClockModel _clock;
        private GamePauseModel _pause;
        private IUnRegister _subscription;
        private InputActionAsset _asset;
        private InputActionMap _controls;
        private InputAction _escape;
        private Guid _context;
        private bool _started, _focused, _suspended, _owns, _reported, _enabledControls;
        private bool _escapeArmed, _escapePending;
        private bool _clothSubscribed;
        private int _escapeFrame = -1;
        private readonly EnginePauseLease _enginePause = new EnginePauseLease();

        IArchitecture IBelongToArchitecture.GetArchitecture() => GameApp.Interface;
        public Guid Context => _owns ? _context : Guid.Empty;
        public bool IsPaused => ContextAlive && _pause.IsPaused;
        private bool ContextAlive => _architecture != null && _clock != null &&
            ReferenceEquals(_architecture.GetModel<GameplayClockModel>(), _clock);

        private void Awake() { _focused = Application.isFocused; }
        private void OnEnable()
        {
            _reported = false; _focused = Application.isFocused;
            if (!_clothSubscribed && _cloths != null)
            {
                foreach (var cloth in _cloths) if (cloth != null) cloth.OnBuildComplete += OnClothBuilt;
                _clothSubscribed = true;
            }
        }
        private void OnClothBuilt(MagicaCloth cloth, bool succeeded)
        {
            if (succeeded && _owns && ContextAlive && _pause.IsPaused) _enginePause.Freeze(_cloths);
        }
        private void UnbindCloth()
        {
            if (!_clothSubscribed) return;
            if (_cloths != null) foreach (var cloth in _cloths) if (cloth != null) cloth.OnBuildComplete -= OnClothBuilt;
            _clothSubscribed = false;
        }
        private void Start() { _started = true; }
        private void Update()
        {
            if (!_started) return;
            bool controlsReady = MaintainControls();
            if (!ContextAlive || !_owns)
            {
                if (!controlsReady) return;
                ReleaseRuntime();
                _architecture = GameApp.Interface;
                _clock = _architecture.GetModel<GameplayClockModel>();
                _pause = _architecture.GetModel<GamePauseModel>();
                _context = Guid.NewGuid();
                _subscription = _architecture.RegisterEvent<GamePauseChangedEvent>(OnPauseChanged);
                _architecture.SendCommand(new BeginGameplayCommand(_context, _focused, _suspended, Time.frameCount));
                _owns = _clock.Context == _context;
                if (!_owns)
                {
                    _subscription.UnRegister(); _subscription = null;
                    if (!_reported) Debug.LogError("[GameplayRuntime] Another runtime already owns this architecture.", this);
                    _reported = true; return;
                }
            }
            if (_escape != null && _focused && !PlayerInputBinding.IsHeld(_escape)) _escapeArmed = true;
            if (_escapePending && _escapeFrame == Time.frameCount && _focused)
                _architecture.SendCommand(new ToggleManualPauseCommand(_context, Time.frameCount));
            _escapePending = false;
            if (_pause.IsPaused) _enginePause.Freeze(_cloths);
            _architecture.SendCommand(new TickGameplayCommand(_context, Time.frameCount, Time.deltaTime));
            // Keep the engine frozen until the first resumed frame has consumed its zero-time gate.
            if (!_pause.IsPaused) _enginePause.Restore(!_clock.IsFrameBlocked);
        }

        private bool MaintainControls()
        {
            if (_playerInput == null || !_playerInput.isActiveAndEnabled || !_playerInput.inputIsActive)
            { UnbindControls(); return false; }
            if (_escape != null && _asset == _playerInput.actions && _controls.enabled && _escape.enabled) return true;
            UnbindControls();
            var asset = _playerInput.actions;
            var map = asset != null ? asset.FindActionMap("GameplayControl") : null;
            var pause = map?.FindAction("Pause");
            if (pause == null || pause.type != InputActionType.Button)
            {
                if (!_reported) Debug.LogError("[GameplayRuntime] PlayerInput requires GameplayControl/Pause (Button/Esc).", this);
                _reported = true; return false;
            }
            _asset = asset; _controls = map; _escape = pause;
            _enabledControls = !map.enabled;
            if (_enabledControls) map.Enable();
            _escapeArmed = !PlayerInputBinding.IsHeld(pause);
            pause.performed += OnEscape; pause.canceled += OnEscape;
            return true;
        }

        private void OnEscape(InputAction.CallbackContext action)
        {
            if (!_focused || !isActiveAndEnabled || _escape == null) return;
            bool pressed = !action.canceled && action.ReadValueAsButton();
            if (!pressed) { _escapeArmed = true; return; }
            if (!_escapeArmed) return;
            _escapeArmed = false; _escapePending = true; _escapeFrame = Time.frameCount;
        }

        private void OnPauseChanged(GamePauseChangedEvent fact)
        {
            if (fact.Context != _context) return;
            if (fact.IsPaused) _enginePause.Freeze(_cloths);
            else if (fact.IsReleased) _enginePause.Restore();
            if (ContextAlive) _architecture.SendCommand(new ResetPlayerInputCommand());
        }
        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (!focused) { _escapeArmed = false; _escapePending = false; }
            if (_owns && ContextAlive)
                _architecture.SendCommand(new SetPauseReasonCommand(_context, PauseReason.FocusLost, !focused, Time.frameCount));
        }
        private void OnApplicationPause(bool paused)
        {
            _suspended = paused;
            if (_owns && ContextAlive)
                _architecture.SendCommand(new SetPauseReasonCommand(_context, PauseReason.ApplicationSuspended, paused, Time.frameCount));
        }

        private void UnbindControls()
        {
            if (_escape != null) { _escape.performed -= OnEscape; _escape.canceled -= OnEscape; }
            _escape = null;
            if (_enabledControls && _controls != null) _controls.Disable();
            _controls = null; _asset = null; _enabledControls = false;
            _escapePending = false; _escapeArmed = false;
        }
        private void ReleaseRuntime()
        {
            if (_owns && ContextAlive)
            {
                _architecture.SendCommand(new ResetPlayerInputCommand());
                _architecture.SendCommand(new EndGameplayCommand(_context, Time.frameCount));
            }
            _owns = false;
            _subscription?.UnRegister(); _subscription = null;
            _enginePause.Restore();
            _context = Guid.Empty;
            _architecture = null; _clock = null; _pause = null;
        }
        private void OnDisable() { UnbindControls(); UnbindCloth(); ReleaseRuntime(); }
        private void OnDestroy() { UnbindControls(); UnbindCloth(); ReleaseRuntime(); }
        private void OnApplicationQuit() { UnbindControls(); UnbindCloth(); ReleaseRuntime(); }

        private sealed class EnginePauseLease
        {
            private readonly List<ClothLease> _clothLeases = new List<ClothLease>();
            private readonly struct ClothLease
            {
                internal readonly MagicaCloth Cloth;
                internal readonly ClothProcess Process;
                internal readonly float Scale;
                internal readonly bool SkipWriting;
                internal ClothLease(MagicaCloth cloth)
                { Cloth = cloth; Process = cloth.Process; Scale = cloth.GetTimeScale(); SkipWriting = cloth.Process.IsSkipWriting(); }
            }
            private bool _captured, _clothCaptured, _audioPaused;
            private float _timeScale, _clothScale;
            internal void Freeze(MagicaCloth[] cloths)
            {
                if (!_captured)
                {
                    _timeScale = Time.timeScale; _audioPaused = AudioListener.pause; _captured = true;
                }
                Time.timeScale = 0; AudioListener.pause = true;
                if (MagicaManager.IsPlaying())
                {
                    if (!_clothCaptured) { _clothScale = MagicaManager.GetGlobalTimeScale(); _clothCaptured = true; }
                    MagicaManager.SetGlobalTimeScale(0);
                    if (cloths != null) foreach (var cloth in cloths)
                    {
                        if (cloth == null || !cloth.IsValid()) continue;
                        bool captured = false;
                        foreach (var lease in _clothLeases)
                            if (lease.Cloth == cloth && ReferenceEquals(lease.Process, cloth.Process)) { captured = true; break; }
                        if (!captured) _clothLeases.Add(new ClothLease(cloth));
                        // Unscaled mode deliberately ignores the vendor's global time scale.
                        cloth.SetTimeScale(0);
                        cloth.SetSkipWriting(true);
                    }
                }
            }
            internal void Restore(bool restoreCloth = true)
            {
                if (_captured)
                {
                    Time.timeScale = _timeScale; AudioListener.pause = _audioPaused;
                    _captured = false;
                }
                // Unscaled cloth must also wait for fresh pose geometry after the zero-time resume frame.
                if (!restoreCloth) return;
                if (MagicaManager.IsPlaying())
                {
                    foreach (var lease in _clothLeases)
                    {
                        if (lease.Cloth == null || !lease.Cloth.IsValid() || !ReferenceEquals(lease.Process, lease.Cloth.Process)) continue;
                        lease.Cloth.SetTimeScale(lease.Scale); lease.Cloth.SetSkipWriting(lease.SkipWriting);
                    }
                    if (_clothCaptured) MagicaManager.SetGlobalTimeScale(_clothScale);
                }
                _clothLeases.Clear();
                _clothCaptured = false;
            }
        }
    }
}
