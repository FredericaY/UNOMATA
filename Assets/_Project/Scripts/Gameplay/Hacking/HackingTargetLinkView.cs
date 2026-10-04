using System;
using QFramework;
using UnityEngine;

namespace Unomata.Gameplay
{
    /// <summary>Presentation-only connection. Target identity always belongs to HackModel.</summary>
    [DefaultExecutionOrder(680), DisallowMultipleComponent]
    public sealed class HackingTargetLinkView : MonoBehaviour
    {
        [Serializable]
        private struct TargetAnchor
        {
            public EnemyController Enemy;
            public Collider Body;
        }
        [SerializeField] private HackingPanelView _panel;
        [SerializeField] private Camera _camera;
        [SerializeField] private HackingLinkProfile _profile;
        [SerializeField] private LineRenderer _line, _marker;
        [SerializeField] private TargetAnchor[] _targets;
        private IArchitecture _architecture;
        private HackModel _hack;
        private GameplayClockModel _clock;
        private GamePauseModel _pause;
        private readonly Vector3[] _ring = new Vector3[20];
        private int _targetIndex = -1;
        private Guid _resolvedId;
        private bool _reported;
        public bool IsVisible => _line != null && _line.enabled;
        public Guid DisplayedTargetId => IsVisible ? _resolvedId : Guid.Empty;
        public Vector3 TargetEndpoint => _line != null && _line.positionCount > 0 ? _line.GetPosition(0) : default;
        public Vector3 PanelEndpoint => _line != null && _line.positionCount > 1 ? _line.GetPosition(1) : default;
        private bool ContextAlive => _architecture != null && _hack != null && ReferenceEquals(_architecture.GetModel<HackModel>(), _hack);
        public bool IsConfigured => _panel != null && _camera != null && _profile != null && _profile.IsValid &&
            _line != null && _marker != null && _line.sharedMaterial != null && _marker.sharedMaterial != null &&
            _targets != null && _targets.Length > 0;

        private void OnEnable() { Hide(); _reported = false; _resolvedId = Guid.Empty; _targetIndex = -1; }
        private void LateUpdate()
        {
            if (!IsConfigured) { Hide(); Report("Missing panel/camera/profile/line or target bindings."); return; }
            if (!ContextAlive)
            {
                _architecture = GameApp.Interface;
                _hack = _architecture.GetModel<HackModel>(); _clock = _architecture.GetModel<GameplayClockModel>();
                _pause = _architecture.GetModel<GamePauseModel>(); _resolvedId = Guid.Empty; _targetIndex = -1;
            }
            if (!_hack.IsActive || _hack.TargetId == Guid.Empty || !_panel.isActiveAndEnabled || !_panel.IsVisible)
            { Hide(); return; }
            if (_resolvedId != _hack.TargetId || !TargetMatches()) ResolveTarget();
            if (!TargetMatches()) { Hide(); Report("The active target has no live presentation anchor."); return; }
            // Invalid/end/hide checks precede pause: teardown must never leave a stale connection.
            if (GameplayGate.IsBlocked(_clock, _pause, Time.frameCount)) return;
            if (!_panel.TryGetLinkAnchor(out var panelPoint)) { Hide(); return; }
            Vector3 targetPoint = _targets[_targetIndex].Body.bounds.center;
            float targetDepth = _camera.WorldToViewportPoint(targetPoint).z;
            float panelDepth = _camera.WorldToViewportPoint(panelPoint).z;
            if (targetDepth <= _camera.nearClipPlane || panelDepth <= _camera.nearClipPlane || _camera.pixelHeight <= 0)
            { Hide(); return; }

            float targetPixel = WorldUnitsPerPixel(targetDepth), panelPixel = WorldUnitsPerPixel(panelDepth);
            _line.positionCount = 2; _line.SetPosition(0, targetPoint); _line.SetPosition(1, panelPoint);
            _line.startWidth = targetPixel * _profile.WidthPixels; _line.endWidth = panelPixel * _profile.WidthPixels;
            Color color = _profile.Color;
            _line.startColor = color; _line.endColor = new Color(color.r, color.g, color.b, color.a * .65f);
            float radius = targetPixel * _profile.MarkerRadiusPixels;
            for (int i = 0; i < _ring.Length; i++)
            {
                float angle = i * (Mathf.PI * 2 / _ring.Length);
                _ring[i] = targetPoint + radius * (_camera.transform.right * Mathf.Cos(angle) + _camera.transform.up * Mathf.Sin(angle));
            }
            _marker.positionCount = _ring.Length; _marker.SetPositions(_ring);
            _marker.startWidth = _marker.endWidth = targetPixel * _profile.WidthPixels;
            _marker.startColor = _marker.endColor = color;
            _line.enabled = _marker.enabled = true;
        }
        private float WorldUnitsPerPixel(float depth) => (_camera.orthographic ? 2 * _camera.orthographicSize :
            2 * depth * Mathf.Tan(_camera.fieldOfView * .5f * Mathf.Deg2Rad)) / _camera.pixelHeight;
        private bool TargetMatches()
        {
            if (_targetIndex < 0 || _targetIndex >= _targets.Length) return false;
            var target = _targets[_targetIndex];
            return target.Enemy != null && target.Enemy.isActiveAndEnabled && target.Enemy.Id != Guid.Empty &&
                target.Enemy.Id == _hack.TargetId && target.Body != null && target.Body.enabled && target.Body.gameObject.activeInHierarchy;
        }
        private void ResolveTarget()
        {
            if (_resolvedId != _hack.TargetId) _reported = false;
            _resolvedId = _hack.TargetId; _targetIndex = -1;
            for (int i = 0; i < _targets.Length; i++)
                if (_targets[i].Enemy != null && _targets[i].Enemy.Id == _resolvedId) { _targetIndex = i; break; }
        }
        private void Report(string reason)
        {
            if (_reported) return;
            _reported = true; Debug.LogWarning("[HackingTargetLink] " + reason, this);
        }
        private void Hide() { if (_line != null) _line.enabled = false; if (_marker != null) _marker.enabled = false; }
        private void OnDisable() { Hide(); _targetIndex = -1; _resolvedId = Guid.Empty; }
        private void OnDestroy() { Hide(); }
    }
}
