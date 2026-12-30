using System;
using QFramework;
using UnityEngine;

namespace Unomata.Gameplay
{
    public enum RoundState { Inactive, Playing, Won, Lost }
    public enum DefenderPhase { Patrol, Search, Track, Lock, Fire }
    public enum DefenderIntent { Hold, Charge, Search, Patrol }

    [Serializable]
    public struct DefenderSettings
    {
        internal const float FlankDistance = 2.8f;
        [Min(.1f)] public float Opening, Interval, Tracking, Lock, Damage, WalkSpeed, RunSpeed, PreferredDistance;
        [Min(.01f)] public float LaneHalfWidth, AcquireTime, OcclusionBudget, RepositionTime;
        public float FallLimit;
        public static DefenderSettings Default => new DefenderSettings
        {
            Opening = 1.8f, Interval = 2.4f, Tracking = 1, Lock = .75f, Damage = 20,
            WalkSpeed = 1.1f, RunSpeed = 3.8f, PreferredDistance = 8, FallLimit = -3,
            LaneHalfWidth = .18f, AcquireTime = .22f, OcclusionBudget = .2f, RepositionTime = .6f
        };
    }

    public sealed class CombatRoundModel : AbstractModel
    {
        public Guid Id { get; internal set; }
        public Guid Enemy { get; internal set; }
        public RoundState State { get; internal set; }
        public DefenderPhase Phase { get; internal set; }
        public bool Visible { get; internal set; }
        public Vector3 LastSeen { get; internal set; }
        public Vector3 Origin { get; internal set; }
        public Vector3 Direction { get; internal set; }
        public Vector3 Impact { get; internal set; }
        public int Shots { get; internal set; }
        public float Remaining { get; internal set; }
        public float Progress { get; internal set; }
        public bool Pending { get; internal set; }
        internal DefenderIntent Intent;
        internal DefenderSettings Settings;
        internal float ClearTime, OccludedTime, RepositionRemaining;
        internal bool HasSighting;
        internal int Frame;
        protected override void OnInit() { }
    }
}
