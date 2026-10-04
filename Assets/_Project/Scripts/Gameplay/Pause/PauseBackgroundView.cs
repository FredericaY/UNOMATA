using System;
using QFramework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Unomata.Gameplay
{
    [DefaultExecutionOrder(900), RequireComponent(typeof(Camera)), DisallowMultipleComponent]
    public sealed class PauseBackgroundView : MonoBehaviour
    {
        [SerializeField] private PausePresentationProfile _profile;
        [SerializeField] private Canvas _overlay;
        [SerializeField] private RawImage _background;
        [SerializeField] private TMP_Text _prompt;
        private Camera _camera;
        private IArchitecture _architecture;
        private GamePauseModel _pause;
        private IUnRegister _subscription;
        private RenderTexture _capture;
        private Guid _captureContext;
        private bool _wasPaused, _captured, _reported;
        public int CaptureCount { get; private set; }
        public RenderTexture CaptureTexture => _capture;
        public float BlurRadius => _profile != null ? _profile.BlurRadius : 0;
        public bool IsVisible => _overlay != null && _overlay.enabled;
        public bool NeedsCapture => ContextAlive && _pause.IsPaused && _capture != null && !_captured && isActiveAndEnabled;
        private bool ContextAlive => _architecture != null && _pause != null &&
            ReferenceEquals(_architecture.GetModel<GamePauseModel>(), _pause);
        private bool Configured => _profile != null && _profile.IsValid && _overlay != null && _background != null && _prompt != null;
        private void Awake() { _camera = GetComponent<Camera>(); }
        private void OnEnable()
        {
            _reported = false; _wasPaused = false;
            if (_overlay != null) _overlay.enabled = false;
            if (Application.isPlaying) Bind();
        }
        private void Bind()
        {
            _subscription?.UnRegister();
            _architecture = GameApp.Interface;
            _pause = _architecture.GetModel<GamePauseModel>();
            _subscription = _architecture.RegisterEvent<GamePauseChangedEvent>(e => UpdatePresentation());
        }
        private void LateUpdate()
        {
            if (!Application.isPlaying) return;
            if (!ContextAlive) Bind();
            UpdatePresentation();
        }
        private void UpdatePresentation()
        {
            if (!Configured)
            {
                if (_overlay != null) _overlay.enabled = false;
                if (!_reported) Debug.LogWarning("[PauseBackground] Missing profile, overlay or graphics.", this);
                _reported = true; return;
            }
            bool paused = ContextAlive && _pause.Context != Guid.Empty && _pause.IsPaused;
            _overlay.enabled = paused;
            if (!paused) { _wasPaused = false; return; }
            if (!_wasPaused || _captureContext != _pause.Context) _captured = false;
            _wasPaused = true; _captureContext = _pause.Context;
            if (_camera == null) _camera = GetComponent<Camera>();
            int width = Mathf.Max(1, _camera.pixelWidth / _profile.Downsample);
            int height = Mathf.Max(1, _camera.pixelHeight / _profile.Downsample);
            if (_capture == null || _capture.width != width || _capture.height != height)
            {
                ReleaseTexture();
                _capture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
                { name = "UNOMATA paused background", hideFlags = HideFlags.DontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                _capture.Create();
                var previous = RenderTexture.active;
                RenderTexture.active = _capture; GL.Clear(false, true, Color.black); RenderTexture.active = previous;
                _background.texture = _capture; _captured = false;
            }
            _background.color = new Color(_profile.Brightness, _profile.Brightness, _profile.Brightness, 1);
            _prompt.text = (_pause.Reasons & PauseReason.Manual) != 0 ? "PAUSED\n<size=55%>ESC TO CONTINUE</size>" : "PAUSED";
        }
        public void MarkCaptured() { _captured = true; CaptureCount++; }
        private void ReleaseTexture()
        {
            if (_background != null) _background.texture = null;
            if (_capture == null) return;
            _capture.Release(); Destroy(_capture); _capture = null;
        }
        private void Release()
        {
            _subscription?.UnRegister(); _subscription = null;
            if (_overlay != null) _overlay.enabled = false;
            ReleaseTexture(); _captured = _wasPaused = false;
        }
        private void OnDisable() { Release(); }
        private void OnDestroy() { Release(); }
    }
}
