using System;
using UnityEngine;

namespace Unomata.Gameplay
{
    // MechPack 的四条小腿与大腿分属不同骨链。只修正渲染姿态，地面取实验平台上的导航根高度。
    [DefaultExecutionOrder(710), DisallowMultipleComponent]
    public sealed class DefenderFootworkView : MonoBehaviour
    {
        [Serializable]
        private struct Leg
        {
            public Transform Ankle, Knee, Socket;
            public Vector3[] Sole;
            public float RestHeight, StrideCenter;

            public float Bottom()
            {
                var m = Ankle.localToWorldMatrix;
                float min = float.PositiveInfinity;
                foreach (var p in Sole)
                    min = Mathf.Min(min, m.m10 * p.x + m.m11 * p.y + m.m12 * p.z + m.m13);
                return min;
            }

            // 保留原动画的抬腿高度。沿原膝关节的弯曲方向求两段机械臂的交点。
            public void Place(float floor, Vector3 stride)
            {
                var hip = Knee.parent;
                Vector3 start = hip.position, joint = Knee.position, foot = Ankle.position;
                Vector3 upper = joint - start, lower = Socket.position - foot;
                float height = floor + Mathf.Max(0, foot.y - floor - RestHeight);
                Vector3 goal = foot + stride;
                var rotation = Ankle.rotation;
                // 脚掌随小腿转动会改变最低点，复算一次以消除倾角误差。
                for (int i = 0; i < 2; i++)
                {
                    goal.y += height - Bottom();
                    Vector3 reach = goal - start;
                    float length = Mathf.Max(.001f, reach.magnitude);
                    Vector3 axis = reach / length;
                    float along = (upper.sqrMagnitude - lower.sqrMagnitude + length * length) / (2 * length);
                    float bend = Mathf.Sqrt(Mathf.Max(0, upper.sqrMagnitude - along * along));
                    var pole = Vector3.ProjectOnPlane(upper, axis).normalized;
                    joint = start + axis * along + pole * bend;
                    Ankle.SetPositionAndRotation(goal, Quaternion.FromToRotation(lower, joint - goal) * rotation);
                }
                Ankle.position += Vector3.up * (height - Bottom());
                hip.rotation = Quaternion.FromToRotation(upper, joint - start) * hip.rotation;
            }
        }

        [SerializeField] private CombatRoundController _combat;
        [SerializeField] private EnemyPresentationView _view;
        [SerializeField] private Animator _animator;
        [SerializeField] private Leg[] _legs;
        [SerializeField] private float _strideScale = 1.2f;
        private Vector3 _rest;
        private Vector3 _redirect;

        private void OnEnable()
        {
            _rest = _animator.transform.localPosition;
            _redirect = Vector3.zero;
        }
        private void OnDisable()
        {
            if (_animator != null) _animator.transform.localPosition = _rest;
        }

        private void LateUpdate()
        {
            if (!_animator.isActiveAndEnabled) return;
            _animator.transform.localPosition = _rest;
            float floor = transform.position.y;
            if (_view.State != EnemyPresentationState.Death)
            {
                // 横移和后退仍面朝玩家，把前进循环的摆幅映射到实际移动方向。
                Vector3 redirect = _combat.TravelSpeed > 0 ?
                    _combat.TravelDirection * _strideScale - transform.forward : Vector3.zero;
                _redirect = Vector3.MoveTowards(_redirect, redirect, Time.deltaTime * 18);
                foreach (var leg in _legs)
                {
                    float phase = transform.InverseTransformPoint(leg.Ankle.position).z - leg.StrideCenter;
                    leg.Place(floor, _redirect * phase);
                }
            }
            // 混合片段时两组对角脚可能同时离地。以最终最低点补偿，倒下时保留四肢相对姿势。
            float lowest = float.PositiveInfinity;
            foreach (var leg in _legs) lowest = Mathf.Min(lowest, leg.Bottom());
            _animator.transform.position += Vector3.up * (floor - lowest);
        }
    }
}
