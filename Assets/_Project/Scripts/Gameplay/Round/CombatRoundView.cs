using System;
using QFramework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Unomata.Gameplay
{
    [DefaultExecutionOrder(700)]
    public sealed class CombatRoundView : MonoBehaviour
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private TMP_FontAsset _font;
        [SerializeField] private Material _light;
        [SerializeField] private AudioClip _charge, _lock, _fire;
        private CombatRoundModel _round;
        private GameplayClockModel _clock;
        private PlayerModel _player;
        private AudioModel _audio;
        private AudioSource _voice;
        private LineRenderer _guide, _core, _ring;
        private RectTransform _hud, _health, _warning, _result;
        private Image _flash, _timer, _key;
        private DamageVignette _vignette;
        private readonly Image[] _segments = new Image[5];
        private TMP_Text _hp, _alert, _title, _reason;
        private HackingPanelGraphic _alertPlate, _resultPlate;
        private Guid _id;
        private DefenderPhase _phase;
        private float _lastHp, _pulse;
        private static readonly Color Ink = new Color32(9, 28, 36, 244);
        private static readonly Color Mint = new Color32(72, 244, 192, 255);
        private static readonly Color Amber = new Color32(255, 191, 63, 255);
        private static readonly Color Red = new Color32(255, 74, 68, 255);
        private static readonly Color Steel = new Color32(55, 78, 87, 255);

        private void Awake()
        {
            var app = GameApp.Interface;
            _round = app.GetModel<CombatRoundModel>();
            _clock = app.GetModel<GameplayClockModel>();
            _player = app.GetModel<PlayerModel>();
            _audio = app.GetModel<AudioModel>();
            _voice = gameObject.AddComponent<AudioSource>();
            _voice.playOnAwake = false;
            _guide = Line("Sight", 2);
            _core = Line("Pulse", 2);
            _ring = Line("Capacitor", 48);
            _ring.loop = true;
            BuildHud();
        }

        private LineRenderer Line(string label, int count)
        {
            var line = new GameObject(label, typeof(LineRenderer)).GetComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = _light;
            line.positionCount = count;
            line.useWorldSpace = true;
            line.enabled = false;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private static RectTransform Box(Transform parent, string label, float x, float y, float w, float h)
        {
            var rt = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, y);
            return rt;
        }

        private static Image Bar(Transform parent, Color color, float x, float y, float w, float h)
        {
            var image = Box(parent, "Bar", x, y, w, h).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private TMP_Text Label(Transform parent, string text, float x, float y, float width, float size, Color color)
        {
            var label = Box(parent, "Label", x, y, width, size * 1.5f).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = _font;
            label.fontSize = size;
            label.fontStyle = FontStyles.Bold;
            label.characterSpacing = 2;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.color = color;
            label.text = text;
            label.raycastTarget = false;
            return label;
        }

        private void BuildHud()
        {
            _hud = Box(transform, "Round HUD", 0, 0, 0, 0);
            var canvas = _hud.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _camera;
            canvas.planeDistance = _camera.nearClipPlane + .04f;
            canvas.sortingOrder = 500;
            var scaler = _hud.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            _flash = Bar(_hud, Color.clear, 0, 0, 0, 0);
            _flash.rectTransform.anchorMin = Vector2.zero;
            _flash.rectTransform.anchorMax = Vector2.one;
            _vignette = Box(_hud, "Impact", 0, 0, 0, 0).gameObject.AddComponent<DamageVignette>();
            _vignette.rectTransform.anchorMin = Vector2.zero;
            _vignette.rectTransform.anchorMax = Vector2.one;
            _vignette.raycastTarget = false;

            _health = Box(_hud, "Vital signs", 214, 93, 310, 92);
            _health.anchorMin = _health.anchorMax = Vector2.zero;
            _health.gameObject.AddComponent<HackingPanelGraphic>().Draw(HackingPanelGraphic.Shape.Panel, Ink, Steel);
            Bar(_health, Mint, -118, 12, 22, 6);
            Bar(_health, Mint, -118, 12, 6, 22);
            Label(_health, "HP", -81, 12, 52, 20, Color.white);
            _hp = Label(_health, "", 37, 13, 90, 34, Color.white);
            Label(_health, "/ " + Mathf.RoundToInt(_player.MaxHp.Value), 105, 11, 68, 18, new Color(.68f, .8f, .85f));
            for (int i = 0; i < _segments.Length; i++)
            {
                float x = (i - 2) * 54;
                Bar(_health, Steel, x, -19, 50, 11);
                _segments[i] = Bar(_health, Mint, x - 25, -19, 50, 11);
                _segments[i].rectTransform.pivot = new Vector2(0, .5f);
            }

            _warning = Box(_hud, "Incoming", 0, -96, 292, 63);
            _warning.anchorMin = _warning.anchorMax = new Vector2(.5f, 1);
            _alertPlate = _warning.gameObject.AddComponent<HackingPanelGraphic>();
            _alert = Label(_warning, "", 0, 4, 274, 22, Amber);
            Bar(_warning, Steel, 0, -17, 240, 4);
            _timer = Bar(_warning, Amber, 0, -17, 240, 4);

            _result = Box(_hud, "Debrief", 0, 0, 630, 254);
            _result.anchorMin = _result.anchorMax = new Vector2(.5f, .72f);
            _resultPlate = _result.gameObject.AddComponent<HackingPanelGraphic>();
            _reason = Label(_result, "", 0, 75, 540, 19, Mint);
            _title = Label(_result, "", 0, 12, 590, 61, Color.white);
            _key = Bar(_result, Mint, -54, -70, 39, 38);
            Label(_result, "R", -54, -70, 44, 25, Ink);
            Label(_result, "RETRY", 27, -70, 115, 23, Color.white);
            _result.gameObject.SetActive(false);
            _warning.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_id != _round.Id)
            {
                _id = _round.Id;
                _lastHp = _player.HP.Value;
                _pulse = 0;
                _phase = DefenderPhase.Patrol;
                _voice.Stop();
            }
            _hud.gameObject.SetActive(_round.State != RoundState.Inactive);
            if (_clock.IsFrameBlocked) return;
            var phase = _round.Phase;
            bool playing = _round.State == RoundState.Playing;
            bool fire = phase == DefenderPhase.Fire;
            bool locked = phase == DefenderPhase.Lock;
            bool warning = playing && (phase == DefenderPhase.Track || locked);
            var accent = locked ? Red : Amber;
            float hp = _player.HP.Value;
            if (hp < _lastHp) _pulse = .34f;
            _lastHp = hp;
            _pulse = Mathf.Max(0, _pulse - _clock.Delta);
            _flash.color = playing ? Color.clear : new Color(.015f, .04f, .07f, .47f);
            _vignette.color = new Color(1, .065f, .02f, _pulse * 2);
            _health.gameObject.SetActive(playing);
            _hp.SetText("{0}", hp);
            for (int i = 0; i < _segments.Length; i++)
            {
                _segments[i].color = _pulse > 0 || hp <= _player.MaxHp.Value * .25f ? Red : Mint;
                _segments[i].rectTransform.sizeDelta = new Vector2(50 * Mathf.Clamp01(hp / _player.MaxHp.Value * 5 - i), 11);
            }

            _result.gameObject.SetActive(!playing);
            if (!playing)
            {
                bool won = _round.State == RoundState.Won;
                _key.color = _reason.color = won ? Mint : Red;
                _resultPlate.Draw(HackingPanelGraphic.Shape.Panel, Ink, _key.color);
                _reason.text = won ? "DEFENDER  /  OFFLINE" : "VITALS  /  0 HP";
                _title.text = won ? "AREA CLEAR" : "SIGNAL LOST";
            }

            _warning.gameObject.SetActive(warning);
            if (warning)
            {
                _alertPlate.Draw(HackingPanelGraphic.Shape.Panel, Ink, accent);
                _alert.text = locked ? "LOCKED   /   DODGE" : "TARGETING";
                _timer.color = _alert.color = accent;
                _timer.rectTransform.sizeDelta = new Vector2(240 * (locked ? 1 - _round.Progress : _round.Progress), 4);
            }
            _voice.volume = Mathf.Clamp01(_audio.MasterVolume.Value) * .52f;
            if (_phase != phase)
            {
                _phase = phase;
                _voice.Stop();
                _voice.clip = fire ? _fire : !warning ? null : locked ? _lock : _charge;
                if (_voice.clip != null) _voice.Play();
            }
            if (!playing && !fire && _voice.isPlaying) _voice.Stop();
            _guide.enabled = warning || (playing && fire);
            _ring.enabled = warning;
            _core.enabled = playing && fire;
            if (!_guide.enabled) return;
            var start = _round.Origin;
            var dir = _round.Direction;
            var end = fire ? _round.Impact : Physics.Raycast(start, dir, out var hit, 50,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point : start + dir * 50;
            _guide.SetPosition(0, start);
            _guide.SetPosition(1, end);
            _guide.widthMultiplier = fire ? _round.Remaining * .63f : locked ? .036f : .019f;
            _guide.startColor = _guide.endColor = fire ? Red : accent;
            if (fire)
            {
                _core.SetPosition(0, start);
                _core.SetPosition(1, end);
                _core.widthMultiplier = _guide.widthMultiplier * .45f;
                _core.startColor = _core.endColor = Color.white;
                return;
            }
            var facing = Quaternion.LookRotation(dir);
            float radius = locked ? .16f + .03f * Mathf.Sin(_round.Progress * 25) : Mathf.Lerp(.47f, .18f, _round.Progress);
            _ring.widthMultiplier = locked ? .044f : .027f;
            _ring.startColor = _ring.endColor = accent;
            for (int i = 0; i < _ring.positionCount; i++)
            {
                float a = i * 2 * Mathf.PI / _ring.positionCount;
                _ring.SetPosition(i, start + facing * new Vector3(radius * Mathf.Cos(a), radius * Mathf.Sin(a), 1.1f));
            }
        }

        private void OnDisable()
        {
            if (_voice == null) return;
            _voice.Stop();
            _guide.enabled = _core.enabled = _ring.enabled = false;
            _hud.gameObject.SetActive(false);
        }
    }
}
