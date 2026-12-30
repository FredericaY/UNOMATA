using System;
using UnityEngine;
using QFramework;

namespace Unomata.Gameplay
{
    internal sealed class BeginRoundCommand : AbstractCommand
    {
        private readonly Guid _round, _enemy;
        private readonly DefenderSettings _settings;
        internal BeginRoundCommand(Guid round, Guid enemy, DefenderSettings settings)
        { _round = round; _enemy = enemy; _settings = settings; }
        protected override void OnExecute() => this.GetSystem<CombatRoundSystem>().Begin(_round, _enemy, _settings);
    }

    internal sealed class EndRoundCommand : AbstractCommand
    {
        private readonly Guid _round;
        internal EndRoundCommand(Guid round) => _round = round;
        protected override void OnExecute() => this.GetSystem<CombatRoundSystem>().End(_round);
    }

    internal sealed class ChooseDefenderCommand : AbstractCommand
    {
        private readonly Guid _round;
        private readonly DefenderIntent _intent;
        internal ChooseDefenderCommand(Guid round, DefenderIntent intent)
        { _round = round; _intent = intent; }
        protected override void OnExecute() => this.GetSystem<CombatRoundSystem>().Choose(_round, _intent);
    }

    internal sealed class TickRoundCommand : AbstractCommand
    {
        private readonly Guid _round;
        private readonly Vector3 _origin;
        private readonly Vector3? _visible;
        private readonly bool _clearLane;
        private readonly float _height;
        internal TickRoundCommand(Guid round, Vector3 origin, Vector3? visible, bool clearLane, float height)
        { _round = round; _origin = origin; _visible = visible; _clearLane = clearLane; _height = height; }
        protected override void OnExecute() =>
            this.GetSystem<CombatRoundSystem>().Tick(_round, _origin, _visible, _clearLane, _height);
    }
}
