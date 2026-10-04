using System;
using QFramework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Unomata.Gameplay
{
    [DefaultExecutionOrder(650), DisallowMultipleComponent]
    public sealed class HackingPanelView : MonoBehaviour, IController
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private HackingPanelProfile _profile;
        [SerializeField] private Canvas _canvas;
        [SerializeField] private RectTransform _panel;
        [SerializeField] private GameObject _body, _candidate, _cards, _result;
        [SerializeField] private HackCardView _current;
        [SerializeField] private HackCardView[] _options;
        [SerializeField] private TMP_Text _status, _time, _chain, _pool, _direction, _overflow, _action, _resultTitle, _resultNumbers;
        [SerializeField] private Image _progress, _border;
        [SerializeField] private RectTransform _baseMarker;
        private IArchitecture _architecture;
        private HackModel _model;
        private GameplayClockModel _clock;
        private GamePauseModel _pause;
        private readonly Vector3[] _corners = new Vector3[4];
        private Quaternion _anchorRotation, _visualRotation;
        private Vector3 _lastCameraPosition;
        private bool _poseReady, _reported;
        private long _lastRevision = -1;
        private TMP_Text[] _labels;
        private float[] _baseFontSizes;
        public bool IsVisible => _canvas != null && _canvas.enabled;
        public float LagDegrees => _camera != null && _poseReady ? Quaternion.Angle(_camera.transform.rotation, _visualRotation) : 0;
        public HackCardView CurrentCard => _current;
        public bool TryGetLinkAnchor(out Vector3 point)
        {
            point = default;
            if (!isActiveAndEnabled || !IsVisible || _panel == null || !_poseReady) return false;
            point = _panel.TransformPoint(new Vector3(_panel.rect.xMin, 0, 0));
            return true;
        }
        public HackCardView Option(int index) => _options != null && index >= 0 && index < _options.Length ? _options[index] : null;
        IArchitecture IBelongToArchitecture.GetArchitecture() => GameApp.Interface;
        private bool ContextAlive => _architecture != null && _model != null && ReferenceEquals(_architecture.GetModel<HackModel>(), _model);
        public bool IsConfigured
        {
            get
            {
                if (_camera == null || _profile == null || !_profile.IsValid || _canvas == null || _panel == null ||
                    _body == null || _candidate == null || _cards == null || _result == null || _current == null || !_current.IsConfigured ||
                    _options == null || _options.Length != 5 || _status == null || _time == null || _chain == null || _pool == null ||
                    _direction == null || _overflow == null || _action == null || _resultTitle == null || _resultNumbers == null ||
                    _progress == null || _border == null || _baseMarker == null) return false;
                foreach (var option in _options) if (option == null || !option.IsConfigured) return false;
                if (!HackCardView.ValidText(_status) || !HackCardView.ValidText(_time) || !HackCardView.ValidText(_chain) ||
                    !HackCardView.ValidText(_pool) || !HackCardView.ValidText(_direction) || !HackCardView.ValidText(_overflow) ||
                    !HackCardView.ValidText(_action) || !HackCardView.ValidText(_resultTitle) || !HackCardView.ValidText(_resultNumbers)) return false;
                return true;
            }
        }

        private void OnEnable()
        {
            _reported = false; _poseReady = false; _lastRevision = -1;
            if (_labels == null)
            {
                _labels = GetComponentsInChildren<TMP_Text>(true);
                _baseFontSizes = new float[_labels.Length];
                for (int i = 0; i < _labels.Length; i++) _baseFontSizes[i] = _labels[i].fontSize;
            }
            if (_canvas != null) _canvas.enabled = false;
        }
        private void Bind()
        {
            _architecture = GameApp.Interface;
            _model = _architecture.GetModel<HackModel>(); _clock = _architecture.GetModel<GameplayClockModel>();
            _pause = _architecture.GetModel<GamePauseModel>();
            _lastRevision = -1;
        }
        private void LateUpdate()
        {
            if (!IsConfigured)
            {
                if (_canvas != null) _canvas.enabled = false;
                if (!_reported) Debug.LogWarning("[HackingPanel] Missing camera, profile or required card graphics.", this);
                _reported = true; return;
            }
            if (!ContextAlive) Bind();
            if (_model.HostId == Guid.Empty) { _canvas.enabled = false; return; }
            if (GameplayGate.IsBlocked(_clock, _pause, Time.frameCount)) return;
            bool result = !_model.IsActive && _model.Outcome.SessionId != Guid.Empty && _clock.Time < _model.ResultUntil;
            bool show = _model.IsActive || result || _model.CandidateId != Guid.Empty;
            _canvas.enabled = show;
            if (!show) return;
            _canvas.worldCamera = _camera;
            _body.SetActive(_model.IsActive || result);
            _candidate.SetActive(!_model.IsActive && !result);
            _cards.SetActive(_model.IsActive); _result.SetActive(result);
            UpdatePose(_clock.Delta);
            if (_lastRevision != _model.ViewRevision)
            {
                _lastRevision = _model.ViewRevision; RenderRound();
                if (_model.IsActive)
                    _architecture.SendCommand(new AcknowledgeHackPresentationCommand(_model.Context, _model.SessionId, _model.RoundRevision, Time.frameCount));
            }
            if (_model.IsActive)
            {
                _time.SetText("{0:0.0}s", _model.TimeRemaining);
                if (_model.IsDeadlock) _status.SetText("DEADLOCK  /  {0:0.0}s", _model.DeadlockRemaining);
                else _status.text = _model.IsMaxReached ? "MAX LOCKED" : "LINK ACTIVE";
                if (_model.FGuardRemaining > 0) _action.SetText("F  READY IN {0:0.0}s", _model.FGuardRemaining);
                else _action.text = "F  RELEASE";
            }
            else if (result)
            {
                _status.text = "LINK SUMMARY"; _time.text = ""; _action.text = "F  NEW TARGET";
                _resultTitle.text = EndLabel(_model.Outcome.Kind);
                if (_model.Outcome.Applied)
                    _resultNumbers.SetText("H {0:0.00}   /   OVERFLOW +{1}", _model.Outcome.Factor, _model.Outcome.OverflowCount);
                else _resultNumbers.SetText("NO TARGET EFFECT   /   OVERFLOW +{0}", _model.Outcome.OverflowCount);
            }
        }

        private void RenderRound()
        {
            _current.Render(_model.CurrentCard, 0);
            int count = _model.Options.Count;
            float width = count > 0 ? Mathf.Min(180, (632 - (count - 1) * 12) / count) : 0;
            float total = count * width + Mathf.Max(0, count - 1) * 12;
            for (int i = 0; i < _options.Length; i++)
            {
                bool active = i < count; _options[i].gameObject.SetActive(active);
                if (!active) continue;
                _options[i].Render(_model.Options[i], i + 1);
                var rect = (RectTransform)_options[i].transform;
                rect.sizeDelta = new Vector2(width, 198);
                rect.anchoredPosition = new Vector2(114 - total * .5f + width * .5f + i * (width + 12), 0);
            }
            _chain.SetText("CHAIN {0}", _model.ChainCount);
            _pool.SetText("BASE {0} / MAX {1}", _model.BasePot, _model.MaxPot);
            _direction.text = _model.Direction == Unomata.Core.ChainDirection.Ascending ? "ASC +1" : "DESC -1";
            _overflow.SetText("OVERFLOW +{0}", _model.OverflowCount);
            float progress = _model.MaxPot > 0 ? Mathf.Clamp01((float)_model.ChainCount / _model.MaxPot) : 0;
            _progress.rectTransform.anchorMax = new Vector2(progress, 1);
            float baseline = _model.MaxPot > 0 ? Mathf.Clamp01((float)_model.BasePot / _model.MaxPot) : 1;
            _baseMarker.anchorMin = _baseMarker.anchorMax = new Vector2(baseline, .5f);
            Color color = _model.IsDeadlock ? _profile.Deadlock : _model.IsMaxReached ? _profile.MaxReached : _profile.Accent;
            _border.color = color; _progress.color = color;
        }

        private void UpdatePose(float delta)
        {
            var cameraTransform = _camera.transform;
            var desired = cameraTransform.rotation;
            if (!_poseReady || Vector3.Distance(cameraTransform.position, _lastCameraPosition) > 10)
            { _anchorRotation = _visualRotation = desired; _poseReady = true; }
            float difference = Quaternion.Angle(_anchorRotation, desired);
            if (difference > _profile.DeadZoneDegrees)
                _anchorRotation = Quaternion.RotateTowards(_anchorRotation, desired, difference - _profile.DeadZoneDegrees);
            _visualRotation = Quaternion.Slerp(_visualRotation, _anchorRotation, 1 - Mathf.Exp(-delta / _profile.FollowSeconds));
            if (Quaternion.Angle(desired, _visualRotation) > _profile.MaximumLagDegrees)
                _visualRotation = Quaternion.RotateTowards(desired, _visualRotation, _profile.MaximumLagDegrees);
            float distance = Mathf.Max(_camera.nearClipPlane + .2f, _profile.Distance);
            var viewport = _profile.ViewportAnchor;
            var target = _camera.ViewportToWorldPoint(new Vector3(viewport.x, viewport.y, distance));
            var localOffset = Quaternion.Inverse(desired) * (target - cameraTransform.position);
            _panel.SetPositionAndRotation(cameraTransform.position + _visualRotation * localOffset, _visualRotation);
            float height = Mathf.Min(_profile.HeightFraction, .41f * _camera.aspect / (900f / 360f));
            float worldHeight = _camera.orthographic ? 2 * _camera.orthographicSize :
                2 * distance * Mathf.Tan(_camera.fieldOfView * .5f * Mathf.Deg2Rad);
            _panel.localScale = Vector3.one * (worldHeight * height / 360);
            _panel.GetWorldCorners(_corners);
            float minX = 1, maxX = 0, minY = 1, maxY = 0;
            foreach (var corner in _corners)
            {
                var v = _camera.WorldToViewportPoint(corner);
                minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x);
                minY = Mathf.Min(minY, v.y); maxY = Mathf.Max(maxY, v.y);
            }
            float dx = minX < .53f ? .53f - minX : maxX > .985f ? .985f - maxX : 0;
            float dy = minY < .05f ? .05f - minY : maxY > .95f ? .95f - maxY : 0;
            if (dx != 0 || dy != 0)
            {
                var center = _camera.WorldToViewportPoint(_panel.position);
                _panel.position += _camera.ViewportToWorldPoint(new Vector3(center.x + dx, center.y + dy, center.z)) - _panel.position;
            }
            _lastCameraPosition = cameraTransform.position;
            // Keep secondary labels readable in narrow windows without widening over the crosshair.
            float pixelsPerUnit = Mathf.Max(.01f, (maxX - minX) * _camera.pixelWidth / _panel.rect.width);
            for (int i = 0; i < _labels.Length; i++)
                if (_labels[i] != null) _labels[i].fontSize = Mathf.Max(_baseFontSizes[i], 10f / pixelsPerUnit);
        }
        private static string EndLabel(HackEndKind kind)
        {
            switch (kind)
            {
                case HackEndKind.TimeUp: return "TIME COMPLETE";
                case HackEndKind.WrongCard: return "LINK FAILED";
                case HackEndKind.PlayerSurrender: return "LINK RELEASED";
                case HackEndKind.DeadlockTimeout: return "DEADLOCK EXIT";
                case HackEndKind.TargetLost: return "TARGET LOST";
                default: return "LINK CLOSED";
            }
        }
        private void OnDisable()
        {
            if (_canvas != null) _canvas.enabled = false;
            _poseReady = false;
            if (ContextAlive && _model.IsActive)
                _architecture.SendCommand(new ClearHackPresentationCommand(_model.Context, _model.SessionId));
        }
        private void OnDestroy() { if (_canvas != null) _canvas.enabled = false; }
    }
}
