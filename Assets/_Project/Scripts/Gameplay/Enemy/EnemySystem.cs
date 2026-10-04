using System;
using System.Collections.Generic;
using QFramework;
using UnityEngine;
namespace Unomata.Gameplay
{
    public sealed class EnemySystem : AbstractSystem
    {
        private EnemyModel _model;
        private GameplayClockModel _clock;
        private GamePauseModel _pause;
        private readonly List<PendingEffect> _effectScratch = new List<PendingEffect>();
        private readonly HashSet<Guid> _pendingEffectReleases = new HashSet<Guid>();
        private bool _updatingEffects;
        private readonly struct PendingEffect
        {
            internal readonly Guid Id;
            internal readonly EnemyModel.Record Record;
            internal readonly long Revision;
            internal PendingEffect(Guid id, EnemyModel.Record record)
            { Id = id; Record = record; Revision = record.HackRevision; }
        }
        protected override void OnInit()
        {
            _model = this.GetModel<EnemyModel>();
            _clock = this.GetModel<GameplayClockModel>();
            _pause = this.GetModel<GamePauseModel>();
        }

        public bool Register(Guid id, EnemySettings settings, int[] colliderIds)
        {
            if (!settings.TryValidate(out var error)) return Reject(error);
            if (id == Guid.Empty || _model.Records.ContainsKey(id)) return Reject("Enemy identity is empty or already registered.");
            if (colliderIds == null || colliderIds.Length == 0) return Reject("Enemy needs a collider identity.");
            var unique = new HashSet<int>();
            foreach (int colliderId in colliderIds)
                if (colliderId == 0 || !unique.Add(colliderId) || _model.ColliderOwners.ContainsKey(colliderId))
                    return Reject("Enemy collider identity is zero, duplicated or already owned.");
            var record = new EnemyModel.Record
            {
                State = new EnemySnapshot(id, settings.MaxHp, settings.MaxHp, settings.BaseDamageReduction, settings.HackFactor),
                ColliderIds = (int[])colliderIds.Clone()
            };
            _model.Records.Add(id, record);
            foreach (int colliderId in record.ColliderIds) _model.ColliderOwners.Add(colliderId, id);
            this.SendEvent(new EnemyRegisteredEvent(record.State));
            return true;
        }

        public void Unregister(Guid id)
        {
            if (!_model.Records.TryGetValue(id, out var record)) return;
            foreach (int colliderId in record.ColliderIds) _model.ColliderOwners.Remove(colliderId);
            _model.Records.Remove(id);
            this.SendEvent(new EnemyUnregisteredEvent(id));
        }

        public EnemySnapshot Read(Guid id) => _model.Records.TryGetValue(id, out var record) ? record.State : default;
        public EnemySnapshot ReadCollider(int colliderId) => _model.ColliderOwners.TryGetValue(colliderId, out var id) ? Read(id) : default;
        public EnemySnapshot[] ReadAll()
        {
            var states = new EnemySnapshot[_model.Records.Count];
            int index = 0;
            foreach (var record in _model.Records.Values) states[index++] = record.State;
            return states;
        }

        public bool SetHackFactor(Guid id, float factor)
        {
            if (!CombatNumbers.IsNonNegative(factor)) return Reject("HackFactor must be finite and nonnegative.");
            if (!_model.Records.TryGetValue(id, out var record) || !record.State.IsAlive) return false;
            if (record.State.HackFactor == factor && !record.HasTimedHack) return true;
            CommitHack(id, record, factor, Guid.Empty, 0, false);
            return true;
        }

        public bool SetHackFactor(Guid id, float factor, float duration, Guid context)
        {
            if (!CombatNumbers.IsNonNegative(factor) || !CombatNumbers.IsFinite(duration) || duration <= 0)
                return Reject("Timed hack needs a finite nonnegative factor and a finite positive duration.");
            if (_clock == null || context == Guid.Empty || _clock.Context != context) return false;
            if (!_model.Records.TryGetValue(id, out var record) || !record.State.IsAlive) return false;
            double expiry = _clock.Time + duration;
            if (double.IsInfinity(expiry)) return Reject("Timed hack expiry overflow.");
            CommitHack(id, record, factor, factor > 0 ? context : Guid.Empty, factor > 0 ? expiry : 0, factor > 0);
            return true;
        }

        public EnemyHackEffectSnapshot ReadHackEffect(Guid id)
        {
            if (!_model.Records.TryGetValue(id, out var record)) return default;
            return EffectSnapshot(id, record);
        }

        public void TickHackEffects(Guid context)
        {
            if (_clock == null || context == Guid.Empty || _clock.Context != context ||
                _clock.IsFrameBlocked || (_pause != null && _pause.IsPaused)) return;
            UpdateEffects(context, false);
        }

        public void ReleaseHackContext(Guid context)
        {
            if (context != Guid.Empty) UpdateEffects(context, true);
        }

        private void UpdateEffects(Guid context, bool release)
        {
            if (_updatingEffects)
            {
                // Expiry listeners may end the runtime. Defer its full cleanup until
                // this snapshot has finished, rather than losing the release request.
                if (release) _pendingEffectReleases.Add(context);
                return;
            }
            _updatingEffects = true;
            try
            {
                _effectScratch.Clear();
                foreach (var pair in _model.Records)
                    if (pair.Value.HasTimedHack && pair.Value.HackContext == context &&
                        (release || pair.Value.HackExpiresAt <= _clock.Time))
                        _effectScratch.Add(new PendingEffect(pair.Key, pair.Value));
                // Snapshot identity/version before publishing: subscribers may unregister or replace effects.
                foreach (var pending in _effectScratch)
                    if (_model.Records.TryGetValue(pending.Id, out var current) &&
                        ReferenceEquals(current, pending.Record) && current.HackRevision == pending.Revision &&
                        current.HackContext == context && current.HasTimedHack)
                        CommitHack(pending.Id, current, 0, Guid.Empty, 0, false);
            }
            finally
            {
                _effectScratch.Clear(); _updatingEffects = false;
                while (_pendingEffectReleases.Count > 0)
                {
                    Guid pending = Guid.Empty;
                    foreach (var owner in _pendingEffectReleases) { pending = owner; break; }
                    _pendingEffectReleases.Remove(pending);
                    UpdateEffects(pending, true);
                }
            }
        }

        private void CommitHack(Guid id, EnemyModel.Record record, float factor, Guid context, double expiry, bool timed)
        {
            var old = record.State;
            long revision = checked(record.HackRevision + 1);
            record.State = new EnemySnapshot(id, old.MaxHp, old.Hp, old.BaseDamageReduction, factor);
            record.HackRevision = revision;
            record.HackContext = context;
            record.HackExpiresAt = expiry;
            record.HasTimedHack = timed;
            var effect = EffectSnapshot(id, record);
            this.SendEvent(new EnemyHackEffectChangedEvent(effect));
            // A synchronous subscriber may have already written a newer state.
            if (old.HackFactor != factor && _model.Records.TryGetValue(id, out var current) &&
                ReferenceEquals(record, current) && current.HackRevision == revision)
                this.SendEvent(new EnemyHackFactorChangedEvent(id, factor));
        }

        private EnemyHackEffectSnapshot EffectSnapshot(Guid id, EnemyModel.Record record) =>
            new EnemyHackEffectSnapshot(id, record.State.HackFactor, record.HackRevision,
                record.HasTimedHack && record.State.IsAlive,
                record.HasTimedHack && record.State.IsAlive ? Math.Max(0, record.HackExpiresAt - (_clock?.Time ?? 0)) : 0);

        public EnemyDamageResult ApplyDamage(Guid id, ShotId shot, float rawDamage, Vector3 position)
        {
            if ((_pause != null && _pause.IsPaused) ||
                (_clock != null && _clock.Context != Guid.Empty && _clock.IsFrameBlocked)) return default;
            if (!shot.IsValid || !CombatNumbers.IsFinite(position)) { Reject("Invalid shot identity or hit position."); return default; }
            if (!_model.ActiveShotContexts.Contains(shot.Context) || !_model.Records.TryGetValue(id, out var record) || !record.State.IsAlive) return default;
            if (record.ConsumedShots.TryGetValue(shot.Context, out long sequence) && sequence >= shot.Sequence) return default;
            var before = record.State;
            if (!DamageCalculation.TryCalculate(rawDamage, before.BaseDamageReduction, before.HackFactor, out var calculation))
            { Reject("Invalid damage parameters or calculation overflow."); return default; }
            float applied = Mathf.Min(before.Hp, calculation.ResolvedDamage);
            float hp = Mathf.Max(0, before.Hp - applied);
            var result = new EnemyDamageResult(before, shot, rawDamage, calculation, applied, hp, position);
            record.ConsumedShots[shot.Context] = shot.Sequence;
            record.State = new EnemySnapshot(id, before.MaxHp, hp, before.BaseDamageReduction, before.HackFactor);
            if (result.Killed)
            {
                record.HasTimedHack = false;
                record.HackContext = Guid.Empty;
                record.HackExpiresAt = 0;
                record.HackRevision++;
            }
            _model.LastDamage = result;
            // State and watermark are committed before subscribers may reenter.
            this.SendEvent(new EnemyDamagedEvent(result));
            if (result.Killed) this.SendEvent(new EnemyDiedEvent(result));
            return result;
        }

        public void BeginShotContext(Guid context)
        {
            if (context != Guid.Empty) _model.ActiveShotContexts.Add(context);
        }
        public void ReleaseShotContext(Guid context)
        {
            _model.ActiveShotContexts.Remove(context);
            foreach (var record in _model.Records.Values) record.ConsumedShots.Remove(context);
        }
        private static bool Reject(string message) { Debug.LogWarning("[EnemySystem] " + message); return false; }
    }
}
