using System;
using System.Collections.Generic;
using QFramework;
using Unomata.Core;
using UnityEngine;

namespace Unomata.Gameplay
{
    public sealed class HackModel : AbstractModel
    {
        public Guid Context { get; internal set; }
        public Guid HostId { get; internal set; }
        public Guid SessionId { get; internal set; }
        public Guid TargetId { get; internal set; }
        public Guid CandidateId { get; internal set; }
        public Vector3 TargetPoint { get; internal set; }
        public bool IsActive { get; internal set; }
        public bool IsDeadlock { get; internal set; }
        public bool IsMaxReached { get; internal set; }
        public int RoundRevision { get; internal set; }
        public Guid PresentedSession { get; internal set; }
        public int PresentedRound { get; internal set; }
        public int PresentedFrame { get; internal set; } = -1;
        public int ChainCount { get; internal set; }
        public int BasePot { get; internal set; }
        public int MaxPot { get; internal set; }
        public int OverflowCount { get; internal set; }
        public float TotalTime { get; internal set; }
        public float TimeRemaining { get; internal set; }
        public float DeadlockRemaining { get; internal set; }
        public float FGuardRemaining { get; internal set; }
        public ChainDirection Direction { get; internal set; }
        public HackCard CurrentCard { get; internal set; } = HackCard.Empty;
        public IReadOnlyList<HackCard> Options { get; internal set; } = Array.Empty<HackCard>();
        public HackOutcome Outcome { get; internal set; }
        public double ResultUntil { get; internal set; }
        public long ViewRevision { get; internal set; }
        protected override void OnInit() { }
        protected override void OnDeinit()
        {
            Context = HostId = SessionId = TargetId = CandidateId = PresentedSession = Guid.Empty;
            IsActive = IsDeadlock = IsMaxReached = false;
            TotalTime = 0;
            Options = Array.Empty<HackCard>(); CurrentCard = HackCard.Empty;
            Outcome = default; ResultUntil = 0;
        }
    }
}
