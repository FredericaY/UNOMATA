using UnityEngine;

namespace Unomata.Gameplay
{
    [CreateAssetMenu(menuName = "UNOMATA/Hacking/Target link profile")]
    public sealed class HackingLinkProfile : ScriptableObject
    {
        [SerializeField] private Color _color = new Color(.3f, .9f, 1, .85f);
        [SerializeField, Range(.5f, 5)] private float _widthPixels = 1.8f;
        [SerializeField, Range(2, 15)] private float _markerRadiusPixels = 6;
        public Color Color => _color;
        public float WidthPixels => _widthPixels;
        public float MarkerRadiusPixels => _markerRadiusPixels;
        public bool IsValid => CombatNumbers.IsFinite(_widthPixels) && _widthPixels > 0 &&
            CombatNumbers.IsFinite(_markerRadiusPixels) && _markerRadiusPixels > 0 &&
            CombatNumbers.IsFinite(_color.r) && CombatNumbers.IsFinite(_color.g) &&
            CombatNumbers.IsFinite(_color.b) && CombatNumbers.IsFinite(_color.a);
    }
}
