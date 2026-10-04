using System;
using QFramework;
using UnityEngine;

namespace Unomata.Gameplay
{
    [DefaultExecutionOrder(550), DisallowMultipleComponent]
    public sealed class HackingController : MonoBehaviour, IController
    {
        [SerializeField] private PlayerAimPresentation _pose;
        [SerializeField] private HackingProfile _profile;
        [SerializeField] private HackingPanelView _panel;
        private IArchitecture _architecture;
        private HackModel _model;
        private GameplayClockModel _clock;
        private GamePauseModel _pause;
        private Guid _host, _context;
        private int[] _ignored;
        private bool _reported;
        public Guid HostId => _host;
        public HackingProfile Profile => _profile;
        public HackingPanelView Panel => _panel;
        IArchitecture IBelongToArchitecture.GetArchitecture() => GameApp.Interface;
        private bool ContextAlive => _architecture != null && _model != null && ReferenceEquals(_architecture.GetModel<HackModel>(), _model);
        private void Awake()
        {
            var colliders = GetComponentsInChildren<Collider>(true);
            _ignored = new int[colliders.Length];
            for (int i = 0; i < colliders.Length; i++) _ignored[i] = colliders[i].GetInstanceID();
        }
        private void OnEnable() { _host = Guid.NewGuid(); _reported = false; }
        private void LateUpdate()
        {
            if (_pose == null || _profile == null || _panel == null)
            { Release(); Report("Missing pose, session profile or panel."); return; }
            if (!ContextAlive)
            {
                _architecture = GameApp.Interface;
                _model = _architecture.GetModel<HackModel>(); _clock = _architecture.GetModel<GameplayClockModel>();
                _pause = _architecture.GetModel<GamePauseModel>(); _context = Guid.Empty;
            }
            if (_clock.Context == Guid.Empty) { Release(); return; }
            if (_context != _clock.Context)
            {
                if (_context != Guid.Empty) _architecture.SendCommand(new EndHackingHostCommand(_context, _host));
                if (!_profile.Settings.TryValidate(out var error)) { Report(error); return; }
                _context = _clock.Context;
                _architecture.SendCommand(new ConfigureHackingCommand(_context, _host, _profile.Settings, _ignored));
                if (_model.HostId != _host) { Report("Another hacking host owns this context."); return; }
            }
            if (GameplayGate.IsBlocked(_clock, _pause, Time.frameCount)) return;
            var camera = _pose.RenderCamera;
            bool ready = _pose.isActiveAndEnabled && _pose.IsInitialized && _pose.CameraFrame == Time.frameCount && camera != null;
            bool canPresent = _panel.isActiveAndEnabled && _panel.IsConfigured;
            if (!_panel.IsConfigured) Report("Hacking panel is not configured; new sessions are disabled.");
            _architecture.SendCommand(new ProcessHackingFrameCommand(new HackTargetFrame(_context, _host, Time.frameCount,
                ready, canPresent, camera != null ? camera.transform.position : Vector3.zero,
                camera != null ? camera.transform.forward : Vector3.zero, transform.position)));
        }
        private void Report(string message)
        {
            if (_reported) return;
            _reported = true; Debug.LogError("[HackingController] " + message, this);
        }
        private void Release()
        {
            if (ContextAlive && _context != Guid.Empty) _architecture.SendCommand(new EndHackingHostCommand(_context, _host));
            _context = Guid.Empty;
        }
        private void OnDisable() { Release(); }
        private void OnDestroy() { Release(); }
    }
}
