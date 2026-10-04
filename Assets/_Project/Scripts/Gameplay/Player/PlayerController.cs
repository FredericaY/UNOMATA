using UnityEngine;
using UnityEngine.InputSystem;
using QFramework;

namespace Unomata.Gameplay
{
    /// <summary>Owns business input subscriptions; writes input state only through commands.</summary>
    [DefaultExecutionOrder(-20)]
    public class PlayerController : MonoBehaviour, IController
    {
        IArchitecture IBelongToArchitecture.GetArchitecture() => GameApp.Interface;
        [SerializeField] private PlayerInput _playerInput;

        private IArchitecture _architecture;
        private PlayerInputModel _model;
        private GameplayClockModel _clock;
        private GamePauseModel _pause;
        private PlayerInputBinding _binding;
        private PlayerInput _attemptedPlayer;
        private InputActionAsset _attemptedAsset;
        private bool _started, _focused = true, _validationFailed;
        private bool _jumpArmed, _fireArmed;
        private bool _hackArmed;
        private readonly bool[] _cardArmed = new bool[5];
        private long _boundInputEpoch;
        private System.Action<InputAction.CallbackContext> _hackHandler, _selectHandler;
        private bool PauseBlocksInput => _pause != null && _pause.Context != System.Guid.Empty &&
            (_pause.IsPaused || _pause.ResumePending || _pause.TransitionFrame == Time.frameCount);
        private bool PauseBlocksBinding => _pause != null && _pause.Context != System.Guid.Empty &&
            (_pause.IsPaused || _pause.ResumePending);

        private void Awake() { _focused = Application.isFocused; }

        private void OnEnable()
        {
            _validationFailed = false;
            InputSystem.onActionChange += OnActionChange;
            // Bind from Start/Update so state is sampled in the player input update context.
        }

        private void Start()
        {
            _started = true;
            MaintainBinding();
        }

        private void Update()
        {
            MaintainBinding();
            if (_binding == null) return;
            if (!PlayerInputBinding.IsHeld(_binding.Jump)) _jumpArmed = true;
            if (!PlayerInputBinding.IsHeld(_binding.Fire)) _fireArmed = true;
            if (!PlayerInputBinding.IsHeld(_binding.Hack)) _hackArmed = true;
            for (int i = 0; i < _cardArmed.Length; i++)
                if (!PlayerInputBinding.IsHeld(_binding.SelectCards[i])) _cardArmed[i] = true;
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (!focused) Suspend();
            // On regain, Update samples fresh game input rather than editor input buffers.
        }

        private void OnDisable()
        {
            InputSystem.onActionChange -= OnActionChange;
            Suspend();
        }

        private void OnDestroy() { Suspend(); }

        private bool ContextIsAlive =>
            _architecture != null && _model != null &&
            ReferenceEquals(_architecture.GetModel<PlayerInputModel>(), _model);

        private void MaintainBinding()
        {
            // Rebind during the zero-time resume frame, while callbacks remain gated.
            // Otherwise the first fresh press on the following eligible frame has no subscriber.
            if (!_started || !isActiveAndEnabled || !_focused || PauseBlocksBinding) { Suspend(); return; }
            if (_binding != null)
            {
                if (_binding.IsCurrent(_playerInput) && ContextIsAlive && _boundInputEpoch == _model.HackInputEpoch) return;
                Suspend();
            }

            var asset = _playerInput != null ? _playerInput.actions : null;
            if (_validationFailed && _attemptedPlayer == _playerInput && _attemptedAsset == asset) return;
            _attemptedPlayer = _playerInput;
            _attemptedAsset = asset;
            if (!PlayerInputBinding.TryResolve(_playerInput, out var next, out var error))
            {
                _validationFailed = true;
                ResetInput();
                Debug.LogError("[PlayerController] Cannot bind '" + name + "': " + error, this);
                return;
            }
            _validationFailed = false;
            if (!next.IsCurrent(_playerInput)) return;

            _architecture = GameApp.Interface;
            _model = _architecture.GetModel<PlayerInputModel>();
            _clock = _architecture.GetModel<GameplayClockModel>();
            _pause = _architecture.GetModel<GamePauseModel>();
            if (PauseBlocksBinding) { ResetInput(); return; }
            _binding = next;
            _boundInputEpoch = _model.HackInputEpoch;
            var boundModel = _model;
            long boundEpoch = _boundInputEpoch;
            _hackHandler = ctx =>
            {
                if (ReferenceEquals(_binding, next) && ReferenceEquals(_model, boundModel) && boundModel.HackInputEpoch == boundEpoch)
                    OnHack(ctx);
            };
            _selectHandler = ctx =>
            {
                if (ReferenceEquals(_binding, next) && ReferenceEquals(_model, boundModel) && boundModel.HackInputEpoch == boundEpoch)
                    OnSelectCard(ctx);
            };
            _jumpArmed = !PlayerInputBinding.IsHeld(next.Jump);
            _fireArmed = !PlayerInputBinding.IsHeld(next.Fire);
            _hackArmed = !PlayerInputBinding.IsHeld(next.Hack);
            for (int i = 0; i < _cardArmed.Length; i++) _cardArmed[i] = !PlayerInputBinding.IsHeld(next.SelectCards[i]);
            next.Move.performed += OnMove; next.Move.canceled += OnMove;
            next.Jump.performed += OnJump; next.Jump.canceled += OnJump;
            next.Sprint.performed += OnSprint; next.Sprint.canceled += OnSprint;
            next.Aim.performed += OnAim; next.Aim.canceled += OnAim;
            next.Fire.performed += OnFire; next.Fire.canceled += OnFire;
            next.Hack.performed += _hackHandler; next.Hack.canceled += _hackHandler;
            foreach (var card in next.SelectCards) { card.performed += _selectHandler; card.canceled += _selectHandler; }
            _architecture.SendCommand(new SetMoveInputCommand(next.Move.ReadValue<Vector2>()));
            _architecture.SendCommand(new SetSprintInputCommand(next.Sprint.IsPressed()));
            _architecture.SendCommand(new SetAimStateCommand(next.Aim.IsPressed()));
            _architecture.SendCommand(new SetJumpInputCommand(false));
            _architecture.SendCommand(new SetFireInputCommand(false));
        }

        private void OnActionChange(object changed, InputActionChange change)
        {
            if (_binding == null) return; // Update handles activation after a suspension.
            if (!_binding.Owns(changed)) return;
            if (change == InputActionChange.ActionDisabled || change == InputActionChange.ActionMapDisabled ||
                change == InputActionChange.BoundControlsAboutToChange)
                Suspend();
        }

        private void Suspend()
        {
            var old = _binding;
            _binding = null; // Canceled/cleanup callbacks cannot write after this point.
            if (old != null)
            {
                old.Move.performed -= OnMove; old.Move.canceled -= OnMove;
                old.Jump.performed -= OnJump; old.Jump.canceled -= OnJump;
                old.Sprint.performed -= OnSprint; old.Sprint.canceled -= OnSprint;
                old.Aim.performed -= OnAim; old.Aim.canceled -= OnAim;
                old.Fire.performed -= OnFire; old.Fire.canceled -= OnFire;
                old.Hack.performed -= _hackHandler; old.Hack.canceled -= _hackHandler;
                foreach (var card in old.SelectCards) { card.performed -= _selectHandler; card.canceled -= _selectHandler; }
                ResetInput();
            }
            _jumpArmed = _fireArmed = false;
            _hackArmed = false;
            _hackHandler = _selectHandler = null;
            System.Array.Clear(_cardArmed, 0, _cardArmed.Length);
        }

        private void ResetInput()
        {
            // Never consult the lazy GameApp.Interface during teardown.
            if (ContextIsAlive) _architecture.SendCommand(new ResetPlayerInputCommand());
        }

        private bool CanReceive()
        {
            if (PauseBlocksInput)
            {
                if (PauseBlocksBinding) Suspend();
                return false;
            }
            if (_binding != null && _focused && isActiveAndEnabled &&
                _binding.IsCurrent(_playerInput) && ContextIsAlive) return true;
            Suspend();
            return false;
        }

        private void OnMove(InputAction.CallbackContext ctx)
        {
            if (CanReceive())
                _architecture.SendCommand(new SetMoveInputCommand(ctx.canceled ? Vector2.zero : ctx.ReadValue<Vector2>()));
        }

        private void OnJump(InputAction.CallbackContext ctx)
        {
            if (!CanReceive()) return;
            bool pressed = !ctx.canceled && ctx.ReadValueAsButton();
            if (!pressed) _jumpArmed = true;
            _architecture.SendCommand(new SetJumpInputCommand(pressed && _jumpArmed));
        }

        private void OnSprint(InputAction.CallbackContext ctx)
        {
            if (CanReceive())
                _architecture.SendCommand(new SetSprintInputCommand(!ctx.canceled && ctx.ReadValueAsButton()));
        }

        private void OnAim(InputAction.CallbackContext ctx)
        {
            if (CanReceive())
                _architecture.SendCommand(new SetAimStateCommand(!ctx.canceled && ctx.ReadValueAsButton()));
        }

        private void OnFire(InputAction.CallbackContext ctx)
        {
            if (!CanReceive()) return;
            bool pressed = !ctx.canceled && ctx.ReadValueAsButton();
            if (!pressed) _fireArmed = true;
            _architecture.SendCommand(new SetFireInputCommand(pressed && _fireArmed));
        }

        private void OnHack(InputAction.CallbackContext ctx)
        {
            if (!CanReceive()) return;
            bool pressed = !ctx.canceled && ctx.ReadValueAsButton();
            if (!pressed) { _hackArmed = true; return; }
            if (!_hackArmed) return;
            _hackArmed = false;
            _architecture.SendCommand(new StartHackCommand(_clock?.Context ?? System.Guid.Empty, Time.frameCount, ctx.time));
        }
        private void OnSelectCard(InputAction.CallbackContext ctx)
        {
            if (!CanReceive()) return;
            for (int i = 0; i < _cardArmed.Length; i++)
            {
                if (!ReferenceEquals(ctx.action, _binding.SelectCards[i])) continue;
                bool pressed = !ctx.canceled && ctx.ReadValueAsButton();
                if (!pressed) { _cardArmed[i] = true; return; }
                if (!_cardArmed[i]) return;
                _cardArmed[i] = false;
                _architecture.SendCommand(new SelectCardCommand(_clock?.Context ?? System.Guid.Empty, i, Time.frameCount, ctx.time));
                return;
            }
        }
    }
}
