using System;
using QFramework;
using UnityEngine;

namespace Unomata.Gameplay
{
    internal sealed class HackResultLinker
    {
        private readonly IArchitecture _architecture;
        internal HackResultLinker(IArchitecture architecture) { _architecture = architecture; }

        internal bool Apply(Guid context, Guid target, float factor, float duration)
        {
            var enemies = _architecture.GetSystem<EnemySystem>();
            long expected = checked(enemies.ReadHackEffect(target).Revision + 1);
            bool applied = false;
            var acknowledgement = _architecture.RegisterEvent<EnemyHackEffectChangedEvent>(e =>
            {
                if (e.Effect.EnemyId == target && e.Effect.Revision == expected && e.Effect.Factor == factor)
                    applied = true;
            });
            try { _architecture.SendCommand(new SetEnemyHackFactorCommand(target, factor, duration, context)); }
            catch (Exception error)
            {
                // The domain may already have committed. Never retry an application after a listener failure.
                Debug.LogException(error);
            }
            finally { acknowledgement.UnRegister(); }
            return applied;
        }
    }
}
