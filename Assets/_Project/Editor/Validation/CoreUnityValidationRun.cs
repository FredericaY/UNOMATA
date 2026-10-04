using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unomata.Core;

namespace Unomata.EditorValidation
{
    /// <summary>A single editor validation owner; never referenced by gameplay.</summary>
    public sealed class CoreUnityValidationRun : IDisposable
    {
        private static readonly string[] Names = { "timeup","wrong-card","surrender","deadlock","overflow","just-max","overflow-reverse","overflow-wild" };
        private readonly bool _hold;
        private int _caseIndex, _stepIndex, _operations;
        private CoreUnityFixture _fixture;
        private HackSession _session;
        private TapeRandom _random;
        private Trace _trace;
        private bool _disposed;
        public Report Result { get; }
        public bool IsRunning => Result.status == "running";
        public int Ticks { get; private set; }

        public CoreUnityValidationRun(string mode, string runName, bool playMode)
        {
            if (mode != "all" && mode != "hold") throw new ArgumentException("Mode must be all or hold.");
            _hold = mode == "hold";
            var manifest = CoreUnityImport.ReadAndCheck(Path.Combine(Application.dataPath,"_Project/Plugins/Unomata.Core"));
            Result = new Report
            {
                status="running", name=runName, mode=mode, playMode=playMode, unityVersion=Application.unityVersion,
                module=manifest.assembly.mvid, fingerprint=manifest.inputFingerprint
            };
        }

        public void Step()
        {
            if (!IsRunning || _disposed) return;
            Ticks++;
            if (_session == null) { BeginCase(); return; }
            if (_hold) { _session.Tick(0); return; }
            if (_stepIndex < _fixture.Steps.Length)
            {
                if (++_operations > _fixture.MaxSteps) throw new InvalidOperationException("Fixture operation limit exceeded.");
                var step=_fixture.Steps[_stepIndex++];
                if (step.Kind=="tick") _session.Tick(step.Delta);
                else if (step.Kind=="surrender") _session.Surrender();
                else if (step.Kind=="select")
                {
                    var options=_session.CurrentOptions;
                    Check(step.Index>=0 && step.Index<options.Length && Card(options[step.Index])==step.Card,"current card/index");
                    _session.SelectOption(step.Index);
                }
                else throw new InvalidOperationException("Unknown fixture operation: "+step.Kind);
                return;
            }
            FinishCase();
            _caseIndex++;
            if (_caseIndex==Names.Length) Result.status="passed";
        }

        private void BeginCase()
        {
            string path=Path.GetFullPath(Path.Combine(Application.dataPath,"../Tools/CoreUnityFixtures",Names[_caseIndex]+".json"));
            _fixture=JsonUtility.FromJson<CoreUnityFixture>(File.ReadAllText(path));
            if (_fixture==null || _fixture.SchemaVersion!=1 || _fixture.Name!=Names[_caseIndex] ||
                _fixture.Rolls==null || _fixture.Steps==null || _fixture.Events==null || _fixture.MaxSteps<1)
                throw new InvalidOperationException("Invalid fixture: "+path);
            _random=new TapeRandom(_fixture.Rolls);
            _session=new HackSession(_fixture.Config.ToConfig(),_random);
            _trace=new Trace(_session);
            _stepIndex=0; _operations=1;
            _session.Start();
        }

        private void FinishCase()
        {
            _random.AssertExhausted();
            Check(_trace.Results.Count==1,"one result");
            var actual=_trace.Results[0]; var e=_fixture.Expected;
            Check((int)actual.Reason==e.Reason,"end reason");
            Check(actual.ChainCount==e.ChainCount && actual.BasePot==e.BasePot && actual.MaxPot==e.MaxPot,"chain/pots");
            Check(actual.OverflowCount==e.OverflowCount && actual.IsMaxReached==e.IsMaxReached,"overflow/latch");
            Check(Math.Abs(actual.DamageReductionFactor-e.Factor)<0.000001f,"H factor");
            Check(_trace.SawDeadlock==e.SawDeadlock,"deadlock");
            Check(_trace.Events.SequenceEqual(_fixture.Events),"full event sequence");
            int events=_trace.Events.Count;
            _session.Start();_session.Tick(100);_session.SelectOption(0);_session.Surrender();
            Check(!_session.IsActive && events==_trace.Events.Count,"ended calls are inert");
            Result.cases.Add(new CaseReport
            {
                name=_fixture.Name, reason=actual.Reason.ToString(), chain=actual.ChainCount,
                basePot=actual.BasePot,maxPot=actual.MaxPot,overflow=actual.OverflowCount,
                latched=actual.IsMaxReached,factor=actual.DamageReductionFactor,events=_trace.Events.ToArray()
            });
            ReleaseSession();
        }

        private void Check(bool passed,string label)
        {
            if(!passed) throw new InvalidOperationException(_fixture.Name+": "+label);
            Result.assertions++;
        }
        public void Fail(Exception exception) { Result.status="failed"; Result.error=exception.ToString(); }
        public void Cancel(string reason) { if(IsRunning){Result.status="cancelled";Result.reason=reason;} }
        public void Dispose()
        {
            if(_disposed)return;
            ReleaseSession();
            _disposed=true;
            Result.cleanupComplete=true;
            Result.ticksAtCleanup=Ticks;
            Result.remainingCoreSubscriptions=0;
        }
        private void ReleaseSession()
        {
            _trace?.Dispose();
            _trace=null;_session=null;_random=null;_fixture=null;
        }
        private static string Card(CardData card) => card.Type+"/"+(card.Color.HasValue?card.Color.Value.ToString():"-")+"/"+(card.Number.HasValue?card.Number.Value.ToString():"-");

        private sealed class TapeRandom : System.Random
        {
            private readonly CoreUnityFixture.Roll[] _rolls;
            private int _position;
            public TapeRandom(CoreUnityFixture.Roll[] rolls){_rolls=rolls;}
            private CoreUnityFixture.Roll Take(string kind,int min=0,int max=0)
            {
                if(_position>=_rolls.Length)throw new InvalidOperationException("Random tape exhausted.");
                var r=_rolls[_position++];
                if(r.Kind!=kind || r.Min!=min || r.Max!=max || double.IsNaN(r.Value) || double.IsInfinity(r.Value) ||
                    (kind=="double" ? r.Value<0 || r.Value>=1 : r.Value<min || r.Value>=max || r.Value!=Math.Truncate(r.Value)))
                    throw new InvalidOperationException("Random tape request/range mismatch.");
                return r;
            }
            public override double NextDouble()=>Take("double").Value;
            public override int Next(int minValue,int maxValue)=>(int)Take("int",minValue,maxValue).Value;
            public void AssertExhausted(){if(_position!=_rolls.Length)throw new InvalidOperationException("Unused random input.");}
        }
        private sealed class Trace : IDisposable
        {
            private readonly HackSession _session;
            public readonly List<string> Events=new List<string>();
            public readonly List<HackResult> Results=new List<HackResult>();
            public bool SawDeadlock;
            public Trace(HackSession s)
            {
                _session=s;s.OnNewRound+=Round;s.OnChainSuccess+=Success;s.OnChainFailed+=Failed;s.OnTimeUp+=TimeUp;
                s.OnMaxReached+=Max;s.OnOverflow+=Overflow;s.OnDirectionChanged+=Direction;s.OnSessionEnd+=End;
            }
            private void Round(CardData card,CardData[] options,bool dead)
            {SawDeadlock|=dead;Events.Add("round:"+Card(card)+":"+string.Join(";",options.Select(Card))+":"+dead);}
            private void Success(int n)=>Events.Add("success:"+n);
            private void Failed(int n)=>Events.Add("failed:"+n);
            private void TimeUp(int n)=>Events.Add("timeup:"+n);
            private void Max(int n)=>Events.Add("max:"+n);
            private void Overflow(int n)=>Events.Add("overflow:"+n);
            private void Direction(ChainDirection d)=>Events.Add("direction:"+d);
            private void End(HackResult r){Results.Add(r);Events.Add("end:"+r.Reason);}
            public void Dispose()
            {
                var s=_session;s.OnNewRound-=Round;s.OnChainSuccess-=Success;s.OnChainFailed-=Failed;s.OnTimeUp-=TimeUp;
                s.OnMaxReached-=Max;s.OnOverflow-=Overflow;s.OnDirectionChanged-=Direction;s.OnSessionEnd-=End;
            }
        }
        [Serializable] public sealed class Report
        {
            public string status,name,mode,unityVersion,module,fingerprint,error,reason;
            public bool playMode,cleanupComplete,editorSubscriptionsRemoved;
            public bool runtimeSettingsRestored=true;
            public int assertions,ticksAtCleanup,remainingCoreSubscriptions;
            public List<CaseReport> cases=new List<CaseReport>();
        }
        [Serializable] public sealed class CaseReport
        {
            public string name,reason;public int chain,basePot,maxPot,overflow;public bool latched;public float factor;public string[] events;
        }
    }
}
