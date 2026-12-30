using System;
using UnityEngine;
using UnityEngine.AI;

namespace Unomata.Gameplay
{
    // 仅负责平坦实验场的空间查询与路径缓存。隐藏时的所有目标都来自最后目击点或场地巡查点。
    internal sealed class DefenderNavigation
    {
        internal const float MuzzleHeight = 1.24f;
        private readonly Transform _body;
        private readonly CharacterController _player;
        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private readonly NavMeshPath _path = new NavMeshPath();
        private readonly Vector3[] _candidate = new Vector3[32], _route = new Vector3[32];
        private int _next, _count, _waypoint;
        private bool _triedFlank, _visited;
        private Vector3 _focus;
        private float _retry;

        internal DefenderNavigation(Transform body, CharacterController player)
        {
            _body = body;
            _player = player;
        }

        // 两条平行侧线提供横向余量。中心的实时可见性仍由第一实体命中的射线决定。
        internal bool HasMargin(Vector3 origin, Vector3 target, float width)
        {
            var side = Vector3.Cross(Vector3.up, target - origin).normalized * width;
            return Clear(origin + side, target + side) && Clear(origin - side, target - side);
        }

        private bool Clear(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            int count = Physics.RaycastNonAlloc(from, delta.normalized, _hits, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == _hits.Length) return false;
            for (int i = 0; i < count; i++)
                if (_hits[i].collider != _player && !_hits[i].collider.transform.IsChildOf(_body)) return false;
            return true;
        }

        internal void Reset()
        {
            _next = _count = _waypoint = 0;
            _triedFlank = _visited = false;
            _retry = 0;
        }

        internal void Obstructed()
        {
            _count = 0;
            _retry = .15f;
        }

        // 只在没有路线时选点。擦过柜角看到的新坐标不逐帧拉扯当前路线。
        internal bool Search(Vector3? sighting, bool clearLane, float width, Vector3[] searchPoints, float dt, out Vector3 next)
        {
            var from = _body.position;
            next = from;
            _retry = Mathf.Max(0, _retry - dt);
            if (_retry > 0) return false;
            while (_next < _count && (_route[_next] - from).sqrMagnitude < .0001f) _next++;
            if (_next >= _count)
            {
                // 射位已到且射界已打开，原地完成确认，避免在确认窗口内又冲向目击点。
                if (_count > 0 && clearLane) return false;
                _count = 0;
                if (sighting.HasValue && (!_triedFlank || (sighting.Value - _focus).sqrMagnitude > 2.25f))
                {
                    _focus = sighting.Value;
                    _triedFlank = true;
                    _visited = false;
                    PlanFlank(from, _focus, width);
                }
                if (_count == 0 && !_visited && sighting.HasValue)
                {
                    _visited = true;
                    PlanTo(from, sighting.Value);
                }
                for (int i = 0; _count == 0 && i < searchPoints.Length; i++)
                {
                    PlanTo(from, searchPoints[_waypoint]);
                    _waypoint = (_waypoint + 1) % searchPoints.Length;
                }
                if (_count == 0) { Obstructed(); return false; }
            }
            next = _route[_next];
            return true;
        }

        private void PlanFlank(Vector3 from, Vector3 sighting, float width)
        {
            var center = new Vector3(sighting.x, from.y, sighting.z);
            var radial = from - center;
            var axis = radial.sqrMagnitude > .01f ? radial.normalized : Vector3.forward;
            float best = float.PositiveInfinity;
            // 绕目击点试探左右两侧。近身拉开，远处优先寻找能跨出遮挡的较近射位。
            for (int ring = 0; ring < 3; ring++)
            {
                // 墙与柜之间容不下常规射位时才值得靠近，避免为拉开距离绕整座柜子。
                float radius = ring == 0 ? DefenderSettings.FlankDistance : ring == 1 ? 4.5f : 1.85f;
                for (int i = 1; i < 8; i++)
                {
                    var goal = center + Quaternion.AngleAxis(i * 45, Vector3.up) * axis * radius;
                    if (!NavMesh.SamplePosition(goal, out var sample, .65f, NavMesh.AllAreas) ||
                        !NavMesh.FindClosestEdge(sample.position, out var edge, NavMesh.AllAreas) ||
                        edge.distance < .25f) continue;
                    var point = sample.position;
                    point.y = from.y;
                    if ((point - from).sqrMagnitude < 2.25f) continue;
                    var origin = point + Vector3.up * MuzzleHeight;
                    if (!Clear(origin, sighting) || !HasMargin(origin, sighting, width)) continue;
                    int count = Calculate(from, point);
                    if (count < 2) continue;
                    float cost = 0;
                    for (int j = 1; j < count; j++) cost += Vector3.Distance(_candidate[j-1], _candidate[j]);
                    cost += Mathf.Max(0, 1 - edge.distance) + Mathf.Max(0, DefenderSettings.FlankDistance - radius);
                    if (cost >= best) continue;
                    best = cost;
                    Keep(count);
                }
            }
        }

        private void PlanTo(Vector3 from, Vector3 goal)
        {
            goal.y = from.y;
            if (!NavMesh.SamplePosition(goal, out var dest, 1, NavMesh.AllAreas) ||
                (dest.position - from).sqrMagnitude < .16f) return;
            int count = Calculate(from, dest.position);
            if (count >= 2) Keep(count);
        }

        private int Calculate(Vector3 from, Vector3 goal)
        {
            if (!NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, _path) ||
                _path.status != NavMeshPathStatus.PathComplete) return 0;
            int count = _path.GetCornersNonAlloc(_candidate);
            if (count == _candidate.Length) return 0;
            for (int i = 0; i < count; i++) _candidate[i].y = from.y;
            return count;
        }

        private void Keep(int count)
        {
            Array.Copy(_candidate, _route, count);
            _count = count;
            _next = 1;
        }
    }
}
