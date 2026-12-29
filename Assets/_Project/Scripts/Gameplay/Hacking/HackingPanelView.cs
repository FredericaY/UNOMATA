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
        [SerializeField] private TMP_Text _time, _stats, _deadlock, _max, _action, _resultTitle, _resultNumbers, _prompt;
        [SerializeField] private Image _progress, _track;
        [SerializeField] private HackingPanelGraphic _plate;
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
                    !_current.HasDirection || !_current.gameObject.activeSelf || _options == null || _options.Length != 5 ||
                    !HackCardView.ValidText(_time) || !HackCardView.ValidText(_stats) || !HackCardView.ValidText(_prompt) ||
                    !HackCardView.ValidText(_deadlock) || !HackCardView.ValidText(_max) || !HackCardView.ValidText(_action) ||
                    !HackCardView.ValidText(_resultTitle) || !HackCardView.ValidText(_resultNumbers) ||
                    !HackCardView.ValidGraphic(_progress) || !HackCardView.ValidGraphic(_track) ||
                    !HackCardView.ValidGraphic(_plate)) return false;
                foreach (var option in _options)
                    if (option == null || option.HasDirection || !option.IsConfigured) return false;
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
                HideIncomplete("Missing camera, profile, direction, card or required UI graphic.");
                return;
            }
            if (!ContextAlive) Bind();
            if (_model.HostId == Guid.Empty) { _canvas.enabled = false; return; }
            if (GameplayGate.IsBlocked(_clock, _pause, Time.frameCount)) return;
            bool active = _model.IsActive;
            bool result = !active && _model.Outcome.SessionId != Guid.Empty && _clock.Time < _model.ResultUntil;
            if (!active && !result && _model.CandidateId == Guid.Empty) { _canvas.enabled = false; return; }
            if (active && (_model.TotalTime <= 0 || _model.Options.Count < 3 || _model.Options.Count > _options.Length))
            {
                HideIncomplete("Invalid session duration or option count.");
                return;
            }

            _canvas.worldCamera = _camera;
            _body.SetActive(active || result);
            _candidate.SetActive(!active && !result);
            _cards.SetActive(active);
            _result.SetActive(result);
            bool changed = _lastRevision != _model.ViewRevision;
            if (changed && active) RenderRound();
            if (changed && result) RenderResult();
            if (active) RenderTimers();
            UpdatePose(_clock.Delta);
            _canvas.enabled = true;
            if (!changed) return;
            _lastRevision = _model.ViewRevision;
            if (active)
                _architecture.SendCommand(new AcknowledgeHackPresentationCommand(_model.Context, _model.SessionId, _model.RoundRevision, Time.frameCount));
        }

        private void HideIncomplete(string reason)
        {
            if (_canvas != null) _canvas.enabled = false;
            _lastRevision = -1;
            if (ContextAlive && _model.IsActive && _model.PresentedSession == _model.SessionId)
                _architecture.SendCommand(new ClearHackPresentationCommand(_model.Context, _model.SessionId));
            if (!_reported) Debug.LogWarning("[HackingPanel] " + reason, this);
            _reported = true;
        }

        private void RenderRound()
        {
            int count = _model.Options.Count;
            float width = count == 3 ? 900 : count == 4 ? 960 : 1032;
            _panel.sizeDelta = new Vector2(width, 324);
            _current.Render(_model.CurrentCard, 0, _model.Direction);
            const float left = 336, right = 44, gap = 22;
            float tile = (width - left - right - (count - 1) * gap) / count;
            for (int i = 0; i < _options.Length; i++)
            {
                var option = _options[i];
                option.gameObject.SetActive(i < count);
                if (i >= count) continue;
                var rect = (RectTransform)option.transform;
                rect.sizeDelta = new Vector2(tile, rect.sizeDelta.y);
                rect.anchoredPosition = new Vector2(left + tile * .5f + i * (tile + gap), 0);
                option.Render(_model.Options[i], i + 1);
            }

            bool expanded = _model.BasePot != _model.MaxPot;
            _stats.SetText(expanded ? "{0}/{1} <color=#B6C9D3>B{2}</color> <color=#48EFA4>+{3}</color>" :
                "{0}/{1} <color=#48EFA4>+{3}</color>", _model.ChainCount, _model.MaxPot, _model.BasePot, _model.OverflowCount);
            _max.text = _model.IsMaxReached ? "MAX" : "";
            float start = _model.IsMaxReached ? 235 : 156;
            _deadlock.rectTransform.anchoredPosition = new Vector2(start, _deadlock.rectTransform.anchoredPosition.y);
            _track.rectTransform.offsetMin = new Vector2(start + (_model.IsDeadlock ? 267 : 0), _track.rectTransform.offsetMin.y);
            _progress.color = _model.IsDeadlock ? _profile.Deadlock : HackingPanelGraphic.Ink(Unomata.Core.CardColor.Green);
            DrawPlate(_model.IsDeadlock ? _profile.Deadlock : _model.IsMaxReached ? _profile.MaxReached : _profile.Accent);
        }

        private void DrawPlate(Color edge) =>
            _plate.Draw(HackingPanelGraphic.Shape.Panel, new Color32(15, 33, 41, 255), edge);

        private void RenderTimers()
        {
            _time.SetText("{0:0.0}s", _model.TimeRemaining);
            _progress.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(_model.TimeRemaining / _model.TotalTime), 1);
            if (_model.IsDeadlock) _deadlock.SetText("DEADLOCK {0:0.0}s", _model.DeadlockRemaining);
            else _deadlock.text = "";
            bool guarded = _model.FGuardRemaining > 0;
            _action.color = guarded ? new Color32(152, 166, 175, 255) : new Color32(218, 234, 239, 255);
            if (guarded) _action.SetText("{0:0.0}s", Mathf.Max(.1f, _model.FGuardRemaining));
            else _action.text = "END";
        }

        private void RenderResult()
        {
            var outcome = _model.Outcome;
            DrawPlate(outcome.Applied ? _profile.Accent : _profile.Deadlock);
            _resultTitle.text = EndLabel(outcome.Kind);
            if (outcome.Applied)
                _resultNumbers.SetText("H {0:0.00}   /   OVERFLOW +{1}", outcome.Factor, outcome.OverflowCount);
            else
                _resultNumbers.SetText("NO TARGET EFFECT   /   OVERFLOW +{0}", outcome.OverflowCount);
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
            var size = _panel.rect.size;
            float widthFraction = Mathf.Min(.41f, .3575f * size.x / 900f);
            float height = Mathf.Min(_profile.HeightFraction, widthFraction * _camera.aspect * size.y / size.x);
            float worldHeight = _camera.orthographic ? 2 * _camera.orthographicSize :
                2 * distance * Mathf.Tan(_camera.fieldOfView * .5f * Mathf.Deg2Rad);
            _panel.localScale = Vector3.one * (worldHeight * height / size.y);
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
