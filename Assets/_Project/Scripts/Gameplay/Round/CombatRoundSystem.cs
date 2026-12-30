using System;
using QFramework;
using UnityEngine;

namespace Unomata.Gameplay
{
    public sealed class CombatRoundSystem : AbstractSystem
    {
        private CombatRoundModel _round;
        private GameplayClockModel _clock;
        private PlayerModel _player;
        private PlayerSystem _health;
        private EnemySystem _enemies;

        protected override void OnInit()
        {
            _round = this.GetModel<CombatRoundModel>();
            _clock = this.GetModel<GameplayClockModel>();
            _player = this.GetModel<PlayerModel>();
            _health = this.GetSystem<PlayerSystem>();
            _enemies = this.GetSystem<EnemySystem>();
        }

        internal void Begin(Guid id, Guid enemy, DefenderSettings settings)
        {
            if (id == Guid.Empty || _round.Id != Guid.Empty || !_enemies.Read(enemy).IsAlive) return;
            _round.Id = id;
            _round.Enemy = enemy;
            _round.State = RoundState.Playing;
            _round.Phase = DefenderPhase.Patrol;
            _round.Settings = settings;
            _round.Remaining = settings.Opening;
            _round.Shots = 0;
            _round.Frame = -1;
            _round.HasSighting = _round.Visible = _round.Pending = false;
            _round.LastSeen = _round.Direction = _round.Origin = _round.Impact = Vector3.zero;
            _round.Progress = 0;
            _round.ClearTime = _round.OccludedTime = _round.RepositionRemaining = 0;
            _round.Intent = DefenderIntent.Hold;
            _health.RestoreHealth();
        }

        internal void End(Guid id)
        {
            if (_round.Id != id || id == Guid.Empty) return;
            _round.Id = _round.Enemy = Guid.Empty;
            _round.State = RoundState.Inactive;
            _round.Pending = false;
            _health.RestoreHealth();
        }

        private bool Active(Guid id) => _round.Id == id && _round.State == RoundState.Playing &&
            _clock.Context != Guid.Empty && !_clock.IsFrameBlocked;

        internal void Choose(Guid id, DefenderIntent intent)
        {
            if (Active(id)) _round.Intent = intent;
        }

        // 玩家射击已先结算。每帧最多转换一次状态，长帧不会吞掉锁向预警。
        internal void Tick(Guid id, Vector3 origin, Vector3? visiblePoint, bool clearLane, float playerHeight)
        {
            if (!Active(id) || _round.Frame >= _clock.Frame) return;
            _round.Frame = _clock.Frame;
            var settings = _round.Settings;
            if (!_enemies.Read(_round.Enemy).IsAlive) { Finish(RoundState.Won); return; }
            if (playerHeight < settings.FallLimit) _health.TakeDamage(_player.HP.Value);
            if (_player.HP.Value <= 0) { Finish(RoundState.Lost); return; }

            _round.Visible = visiblePoint.HasValue;
            if (_round.Visible)
            {
                _round.HasSighting = true;
                _round.LastSeen = visiblePoint.Value;
            }
            var dt = _clock.Delta;
            _round.ClearTime = _round.Visible && clearLane ? _round.ClearTime + dt : 0;
            _round.RepositionRemaining = Mathf.Max(0, _round.RepositionRemaining - dt);
            // 起手后只要求中心线可见。遮挡期间保留原方向与进度，累计限时避免无限闪身续蓄。
            if (_round.Phase == DefenderPhase.Track && !_round.Visible)
            {
                _round.OccludedTime += dt;
                if (_round.OccludedTime < settings.OcclusionBudget) return;
                _round.Phase = DefenderPhase.Search;
                _round.Remaining = _round.Progress = 0;
                _round.RepositionRemaining = settings.RepositionTime;
                return;
            }

            _round.Remaining = Mathf.Max(0, _round.Remaining - dt);
            if (_round.Phase == DefenderPhase.Lock)
            {
                _round.Progress = 1 - _round.Remaining / settings.Lock;
                if (_round.Remaining <= 0)
                {
                    _round.Phase = DefenderPhase.Fire;
                    _round.Shots++;
                    _round.Pending = true;
                }
                return;
            }

            if (_round.Phase == DefenderPhase.Fire)
            {
                if (_round.Pending || _round.Remaining > 0) return;
                _round.Remaining = settings.Interval;
            }
            if (_round.Phase != DefenderPhase.Track)
            {
                // 瞬间露头仍可更新目击点，不能据此打断正在进行的绕行。
                // 近身交错时不要刚出柜角就停在玩家的横移路线上。持续近身也有确认上限。
                bool searching = _round.Phase == DefenderPhase.Search;
                bool close = searching && _round.Visible &&
                    (_round.LastSeen - origin).sqrMagnitude < DefenderSettings.FlankDistance * DefenderSettings.FlankDistance;
                bool stable = _round.ClearTime >= settings.AcquireTime + (close ? settings.RepositionTime : 0);
                if (!_round.Visible || !clearLane || _round.RepositionRemaining > 0 ||
                    (searching && !stable))
                {
                    _round.Phase = DefenderPhase.Search;
                    return;
                }
                _round.Phase = DefenderPhase.Patrol;
                if (!stable || _round.Intent != DefenderIntent.Charge || _round.Remaining > 0) return;
                _round.Phase = DefenderPhase.Track;
                _round.OccludedTime = 0;
                _round.Remaining = settings.Tracking;
            }
            _round.Origin = origin;
            _round.Direction = (_round.LastSeen - origin).normalized;
            _round.Progress = 1 - _round.Remaining / settings.Tracking;
            if (_round.Remaining <= 0)
            {
                _round.Phase = DefenderPhase.Lock;
                _round.Progress = 0;
                _round.Remaining = settings.Lock;
            }
        }

        internal void Resolve(Guid id, Guid enemy, int shot, bool hit, Vector3 end)
        {
            if (!Active(id) || _round.Enemy != enemy || !_round.Pending || _round.Frame != _clock.Frame ||
                _round.Shots != shot || !_enemies.Read(enemy).IsAlive) return;
            _round.Pending = false;
            _round.Impact = end;
            _round.Remaining = .26f;
            if (hit) _health.TakeDamage(_round.Settings.Damage);
            if (_player.HP.Value <= 0) Finish(RoundState.Lost);
        }

        private void Finish(RoundState state)
        {
            _round.State = state;
            _round.Pending = false;
        }
    }
}
