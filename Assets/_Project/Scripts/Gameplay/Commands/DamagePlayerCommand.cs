using System;
using QFramework;
using UnityEngine;

namespace Unomata.Gameplay
{
    /// <summary>提交射击的首个碰撞，伤害量只取本局配置。无参命令无效。</summary>
    public sealed class DamagePlayerCommand : AbstractCommand
    {
        private readonly Guid _round, _enemy;
        private readonly int _shot;
        private readonly bool _hit;
        private readonly Vector3 _end;

        public DamagePlayerCommand() { }
        internal DamagePlayerCommand(Guid round, Guid enemy, int shot, bool hit, Vector3 end)
        { _round = round; _enemy = enemy; _shot = shot; _hit = hit; _end = end; }

        protected override void OnExecute() =>
            this.GetSystem<CombatRoundSystem>().Resolve(_round, _enemy, _shot, _hit, _end);
    }
}
