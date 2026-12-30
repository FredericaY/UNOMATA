using System;
using QFramework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace Unomata.Gameplay
{
    // 晚于 ShootingController(600)，早于卡牌面板。保持暂停宿主与相机存活。
    [DefaultExecutionOrder(620), DisallowMultipleComponent]
    public sealed class CombatRoundController : MonoBehaviour, IController
    {
        [SerializeField] private CharacterController _player;
        [SerializeField] private EnemyController _enemy;
        [SerializeField] private NavMeshData _deck;
        [SerializeField] private Vector3[] _searchPoints;
        [SerializeField] private DefenderSettings _settings = DefenderSettings.Default;
        private IArchitecture _app;
        private CombatRoundModel _round;
        private GameplayClockModel _clock;
        private GamePauseModel _pause;
        private NavMeshDataInstance _surface;
        private DefenderNavigation _navigation;
        private Guid _id;
        private Pose _playerSpawn, _enemySpawn;
        private Behaviour[] _controls;
        private bool _finished, _searching;
        private int _strafeShot, _strafeSign;
        private const float Range = 50f;
        public float TravelSpeed { get; private set; }
        public Vector3 TravelDirection { get; private set; }

        IArchitecture IBelongToArchitecture.GetArchitecture() => GameApp.Interface;
        private bool Bound => _app != null && ReferenceEquals(_round, _app.GetModel<CombatRoundModel>());
        private bool Blocked => !Bound || _clock.Context == Guid.Empty ||
            GameplayGate.IsBlocked(_clock, _pause, Time.frameCount);

        private void Awake()
        {
            _playerSpawn = new Pose(_player.transform.position, _player.transform.rotation);
            _enemySpawn = new Pose(_enemy.transform.position, _enemy.transform.rotation);
            _controls = new Behaviour[] { _player.GetComponent<PlayerController>(), _player.GetComponent<SAInputAdapter>(),
                _player.GetComponent<HackingController>(), _player.GetComponent<ShootingController>(),
                _player.GetComponent<PlayerMotor>() };
            _navigation = new DefenderNavigation(_enemy.transform, _player);
        }

        private void OnEnable()
        {
            _app = GameApp.Interface;
            _round = _app.GetModel<CombatRoundModel>();
            _clock = _app.GetModel<GameplayClockModel>();
            _pause = _app.GetModel<GamePauseModel>();
            _surface = NavMesh.AddNavMeshData(_deck);
            if (_finished) Retry();
        }

        private void Begin()
        {
            _id = Guid.NewGuid();
            _searching = _finished = false;
            _strafeShot = -1;
            _navigation.Reset();
            TravelSpeed = 0;
            _app.SendCommand(new BeginRoundCommand(_id, _enemy.Id, _settings));
        }

        private void Retry()
        {
            _app.SendCommand(new EndRoundCommand(_id));
            _enemy.gameObject.SetActive(false);
            _enemy.transform.SetPositionAndRotation(_enemySpawn.position, _enemySpawn.rotation);
            _enemy.gameObject.SetActive(true);

            var pose = _player.GetComponent<PlayerAimPresentation>();
            pose.enabled = _player.enabled = false;
            _player.transform.SetPositionAndRotation(_playerSpawn.position, _playerSpawn.rotation);
            _player.enabled = true;
            Begin();
            foreach (var control in _controls) control.enabled = true;
            pose.enabled = true;
            Physics.SyncTransforms();
        }

        private void LateUpdate()
        {
            if (Blocked) return;
            if (_id == Guid.Empty) Begin();
            if (_round.Id != _id) return;
            if (_finished)
            {
                if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) Retry();
                return;
            }

            var origin = _enemy.transform.position + Vector3.up * DefenderNavigation.MuzzleHeight;
            var target = _player.bounds.center;
            bool visible = Cast(origin, (target - origin).normalized, out _);
            bool clearLane = visible && _navigation.HasMargin(origin, target, _settings.LaneHalfWidth);
            _app.SendCommand(new TickRoundCommand(_id, origin, visible ? target : (Vector3?)null, clearLane,
                _player.transform.position.y));
            if (_round.Pending)
            {
                bool hit = Cast(_round.Origin, _round.Direction, out var impact);
                _app.SendCommand(new DamagePlayerCommand(_id, _enemy.Id, _round.Shots, hit, impact));
            }
            if (_round.State != RoundState.Playing)
            {
                _finished = true;
                TravelSpeed = 0;
                foreach (var control in _controls) control.enabled = false;
            }
        }

        // 射线起点在自身胶囊内部，PhysX 忽略起点所在碰撞体。
        private bool Cast(Vector3 origin, Vector3 direction, out Vector3 end)
        {
            bool found = Physics.Raycast(origin, direction, out var hit, Range,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            end = found ? hit.point : origin + direction * Range;
            return found && hit.collider == _player;
        }

        private void Update()
        {
            if (Blocked || _round.Id != _id || _round.State != RoundState.Playing) return;
            TravelSpeed = 0;
            var body = _enemy.transform;
            var delta = Vector3.ProjectOnPlane(_round.LastSeen - body.position, Vector3.up);
            var dt = _clock.Delta;
            bool search = _round.Phase == DefenderPhase.Search;
            if (!search)
            {
                _searching = false;
                if (_round.Phase == DefenderPhase.Lock || _round.Phase == DefenderPhase.Fire) return;
                Face(delta, dt);
                if (_round.Phase != DefenderPhase.Patrol || _round.Intent != DefenderIntent.Patrol) return;
                // 距离合适后沿横向换步，近身则拉开。
                var offset = delta.magnitude - _settings.PreferredDistance;
                if (Mathf.Abs(offset) > 1 && Patrol(delta.normalized * Mathf.Sign(offset), dt)) return;
                // 触墙后保持新的横移方向，否则每挪开一帧就会再次撞向同一边。
                if (_strafeShot != _round.Shots)
                {
                    _strafeShot = _round.Shots;
                    _strafeSign = _strafeShot % 2 == 0 ? -1 : 1;
                }
                var side = Vector3.Cross(Vector3.up, delta.normalized) * _strafeSign;
                if (!Patrol(side, dt) && Patrol(-side, dt)) _strafeSign *= -1;
                return;
            }
            if (_round.Intent != DefenderIntent.Search) return;
            if (!_searching)
            {
                _searching = true;
                _navigation.Reset();
            }
            Vector3? sighting = _round.HasSighting ? _round.LastSeen : (Vector3?)null;
            if (_navigation.Search(sighting, _round.ClearTime > 0, _settings.LaneHalfWidth, _searchPoints, dt, out var next) &&
                !MoveTo(next, _settings.RunSpeed, dt, true)) _navigation.Obstructed();
        }

        private bool Patrol(Vector3 direction, float dt)
        {
            var from = _enemy.transform.position;
            var next = from + direction * Mathf.Max(.45f, _settings.WalkSpeed * dt);
            // 缓行只试探眼前一段，避免沿着后撤或横移方向自己躲回柜后。
            return direction.sqrMagnitude > .001f && !NavMesh.Raycast(from, next, out _, NavMesh.AllAreas) &&
                _navigation.HasMargin(next + Vector3.up * DefenderNavigation.MuzzleHeight,
                    _round.LastSeen, _settings.LaneHalfWidth) && MoveTo(next, _settings.WalkSpeed, dt, false);
        }

        private void Face(Vector3 direction, float dt)
        {
            if (direction.sqrMagnitude < .001f) return;
            var body = _enemy.transform;
            body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(direction), 480 * dt);
        }

        private bool MoveTo(Vector3 next, float speed, float dt, bool turn)
        {
            var body = _enemy.transform;
            var from = body.position;
            var position = Vector3.MoveTowards(from, next, speed * dt);
            if ((_player.bounds.ClosestPoint(position + Vector3.up) - (position + Vector3.up)).sqrMagnitude < .38f &&
                (_player.transform.position - position).sqrMagnitude < (_player.transform.position - from).sqrMagnitude)
                return false;
            if (turn) Face(next - from, dt);
            body.position = position;
            TravelDirection = (position - from).normalized;
            TravelSpeed = dt > 0 ? Vector3.Distance(position, from) / dt : 0;
            Physics.SyncTransforms();
            return true;
        }

        private void OnDisable()
        {
            if (_surface.valid) _surface.Remove();
            if (Bound) _app.SendCommand(new EndRoundCommand(_id));
            _id = Guid.Empty;
            _app = null;
        }
    }
}
