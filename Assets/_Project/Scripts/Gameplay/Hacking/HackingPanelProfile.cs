using UnityEngine;

namespace Unomata.Gameplay
{
    [CreateAssetMenu(menuName = "UNOMATA/Hacking/Panel profile")]
    public sealed class HackingPanelProfile : ScriptableObject
    {
        [SerializeField] private Vector2 _viewportAnchor = new Vector2(.76f, .43f);
        [SerializeField, Min(.1f)] private float _distance = 2;
        [SerializeField, Range(.1f, .45f)] private float _heightFraction = .29f;
        [SerializeField, Range(0, 3)] private float _deadZoneDegrees = .5f;
        [SerializeField, Range(.01f, .4f)] private float _followSeconds = .10f;
        [SerializeField, Range(1, 10)] private float _maximumLagDegrees = 4;
        [SerializeField] private Color _accent = new Color(.3f, .9f, 1, 1);
        [SerializeField] private Color _deadlock = new Color(1, .35f, .4f, 1);
        [SerializeField] private Color _maxReached = new Color(.45f, 1, .7f, 1);
        public Vector2 ViewportAnchor => _viewportAnchor;
        public float Distance => _distance;
        public float HeightFraction => _heightFraction;
        public float DeadZoneDegrees => _deadZoneDegrees;
        public float FollowSeconds => _followSeconds;
        public float MaximumLagDegrees => _maximumLagDegrees;
        public Color Accent => _accent;
        public Color Deadlock => _deadlock;
        public Color MaxReached => _maxReached;
        public bool IsValid => CombatNumbers.IsFinite(_viewportAnchor.x) && CombatNumbers.IsFinite(_viewportAnchor.y) &&
            _viewportAnchor.x > .5f && _viewportAnchor.x < 1 && _viewportAnchor.y > 0 && _viewportAnchor.y < 1 &&
            CombatNumbers.IsFinite(_distance) && _distance > 0 && CombatNumbers.IsFinite(_heightFraction) && _heightFraction > 0 &&
            CombatNumbers.IsNonNegative(_deadZoneDegrees) && CombatNumbers.IsFinite(_followSeconds) && _followSeconds > 0 &&
            CombatNumbers.IsFinite(_maximumLagDegrees) && _maximumLagDegrees > _deadZoneDegrees;
    }
}
