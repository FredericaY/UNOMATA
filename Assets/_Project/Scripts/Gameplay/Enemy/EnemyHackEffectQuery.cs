using System;
using QFramework;

namespace Unomata.Gameplay
{
    public sealed class EnemyHackEffectQuery : AbstractQuery<EnemyHackEffectSnapshot>
    {
        private readonly Guid _id;
        public EnemyHackEffectQuery(Guid id) { _id = id; }
        protected override EnemyHackEffectSnapshot OnDo() => this.GetSystem<EnemySystem>().ReadHackEffect(_id);
    }
}
