using UnityEngine;

namespace Unomata.Gameplay
{
    [CreateAssetMenu(menuName = "UNOMATA/Hacking/Session profile")]
    public sealed class HackingProfile : ScriptableObject
    {
        [SerializeField, Range(3, 5)] private int _optionCount = 3;
        [SerializeField, Min(1)] private int _basePot = 10;
        [SerializeField, Min(.01f)] private float _totalTime = 20;
        [SerializeField, Range(0, 1)] private float _solvableRate = .95f;
        [SerializeField, Range(0, 1)] private float _wildAppearRate = .05f;
        [SerializeField, Min(.01f)] private float _range = 25;
        [SerializeField, Min(0)] private float _fGuardTime = .25f;
        [SerializeField, Min(0)] private float _deadlockTime = 2;
        [SerializeField, Min(.01f)] private float _effectTime = 10;
        [SerializeField] private LayerMask _targetMask = Physics.DefaultRaycastLayers;
        public HackingSettings Settings => new HackingSettings(_optionCount, _basePot, _totalTime, _solvableRate,
            _wildAppearRate, _range, _fGuardTime, _deadlockTime, _effectTime, _targetMask);
    }
}
