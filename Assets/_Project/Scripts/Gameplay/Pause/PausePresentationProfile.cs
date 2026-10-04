using UnityEngine;

namespace Unomata.Gameplay
{
    [CreateAssetMenu(menuName = "UNOMATA/Pause/Presentation profile")]
    public sealed class PausePresentationProfile : ScriptableObject
    {
        [SerializeField, Range(1, 8)] private int _downsample = 4;
        [SerializeField, Range(.25f, 5)] private float _blurRadius = 1.6f;
        [SerializeField, Range(.2f, 1)] private float _brightness = .7f;
        public int Downsample => _downsample;
        public float BlurRadius => _blurRadius;
        public float Brightness => _brightness;
        public bool IsValid => _downsample >= 1 && _downsample <= 8 && CombatNumbers.IsFinite(_blurRadius) && _blurRadius > 0 &&
            CombatNumbers.IsFinite(_brightness) && _brightness > 0 && _brightness <= 1;
    }
}
