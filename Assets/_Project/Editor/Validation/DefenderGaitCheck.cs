using System;
using System.Collections.Generic;
using Unomata.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Unomata.EditorValidation
{
    // 在独立 Play 验证里对最终蒙皮采样，不用 Renderer 包围盒或运行时脚底标记作验证依据。
    internal sealed class DefenderGaitCheck : IDisposable
    {
        private readonly CombatRoundController _combat;
        private readonly EnemyController _enemy;
        private readonly Animator _animator;
        private readonly SkinnedMeshRenderer _skin;
        private readonly Mesh _mesh = new Mesh();
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private int _frame = -1, _walk, _run, _charge, _idle, _movingHit;
        private float _worst, _lateral, _walkCycle, _runCycle;
        private float _left = float.PositiveInfinity, _right = float.NegativeInfinity;
        private readonly Transform _ankle;
        private readonly float[] _feet = new float[4];
        public bool SideStep { get; private set; }

        public DefenderGaitCheck(EnemyController enemy, CombatRoundController combat)
        {
            _enemy = enemy;
            _combat = combat;
            _animator = enemy.GetComponentInChildren<Animator>();
            _skin = enemy.GetComponentInChildren<SkinnedMeshRenderer>();
            _ankle = _animator.transform.Find("Bone_mech_defender_01/Bone_mech_defender_25");
            EditorApplication.update += Sample;
        }

        private void Sample()
        {
            if (!_skin || !_skin.enabled || !_animator.isActiveAndEnabled || _frame == Time.frameCount ||
                Time.timeScale == 0 || !_enemy.Snapshot.IsAlive) return;
            _frame = Time.frameCount;
            _skin.BakeMesh(_mesh, true);
            _mesh.GetVertices(_vertices);
            var toRoot = _enemy.transform.worldToLocalMatrix * _skin.transform.localToWorldMatrix;
            for (int i = 0; i < 4; i++) _feet[i] = float.PositiveInfinity;
            foreach (var vertex in _vertices)
            {
                var p = toRoot.MultiplyPoint3x4(vertex);
                int foot = (p.x < 0 ? 1 : 0) + (p.z < 0 ? 2 : 0);
                _feet[foot] = Mathf.Min(_feet[foot], p.y);
            }
            float bottom = Mathf.Min(Mathf.Min(_feet[0], _feet[1]), Mathf.Min(_feet[2], _feet[3]));
            if (Mathf.Abs(bottom) > Mathf.Abs(_worst)) _worst = bottom;
            SideStep = false;
            if (_animator.IsInTransition(0)) return;
            var state = _animator.GetCurrentAnimatorStateInfo(0);
            if (state.IsName("Base Layer.Idle")) _idle++;
            if (state.IsName("Base Layer.Charge")) _charge++;
            if (state.IsName("Base Layer.Run"))
            {
                _run++;
                _runCycle = Mathf.Max(_runCycle, state.normalizedTime);
            }
            if (!state.IsName("Base Layer.Walk")) return;
            _walk++;
            _walkCycle = Mathf.Max(_walkCycle, state.normalizedTime);
            if (_animator.GetLayerWeight(1) > .9f && _combat.TravelSpeed > .1f) _movingHit++;
            if (Mathf.Abs(Vector3.Dot(_combat.TravelDirection, _enemy.transform.right)) < .8f) return;
            var x = _enemy.transform.InverseTransformPoint(_ankle.position).x;
            _left = Mathf.Min(x, _left);
            _right = Mathf.Max(x, _right);
            float lift = Mathf.Max(Mathf.Max(_feet[0], _feet[1]), Mathf.Max(_feet[2], _feet[3]));
            _lateral = Mathf.Max(_lateral, lift);
            SideStep = lift > .14f;
        }

        public string Verify()
        {
            string report = $"idle {_idle} / walk {_walk} / run {_run} / charge {_charge} / moving hits {_movingHit} " +
                $"| max ground error {_worst * 1000:F2}mm | lift {_lateral:F3}m | lateral {_right - _left:F3}m | walk/run cycles {_walkCycle:F2}/{_runCycle:F2}";
            if (_idle == 0 || _walk == 0 || _run == 0 || _charge == 0 || _movingHit == 0 || Mathf.Abs(_worst) > .005f || _right - _left < .25f ||
                _lateral < .14f || _walkCycle < 1.8f || _runCycle < 1.1f)
                throw new InvalidOperationException(report);
            return report;
        }

        public void Dispose()
        {
            EditorApplication.update -= Sample;
            UnityEngine.Object.DestroyImmediate(_mesh);
        }
    }
}
