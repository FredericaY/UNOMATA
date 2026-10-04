using System;
using System.Collections.Generic;
using System.Linq;
using Unomata.Core;

namespace Unomata.EditorValidation
{
    public static class CoreUnityContractChecks
    {
        public static string[] Run()
        {
            var checks=new List<string>();
            Action<bool,string> check=(ok,label)=>{if(!ok)throw new InvalidOperationException(label);checks.Add(label);};
            foreach(int count in new[]{3,4,5})
            {
                var session=new HackSession(Config(count));
                int ends=0;Action<HackResult> end=r=>ends++;
                session.OnSessionEnd+=end;
                try
                {
                    session.Start();check(session.CurrentOptions.Length==count,"default constructor "+count);
                    session.Surrender();session.Surrender();check(ends==1,"single default end "+count);
                }
                finally{session.OnSessionEnd-=end;}
            }

            var config=Config(3);var s=new HackSession(config,new Random(8));config.TargetChainCount=100;config.TotalTime=100;
            int rounds=0;int endsCount=0;
            Action<CardData,CardData[],bool> corrupt=(c,o,d)=>{c.Type=CardType.Number;o[0]=null;};
            Action<CardData,CardData[],bool> observe=(c,o,d)=>{rounds++;check(o[0]!=null && c.Type==CardType.Empty,"per-subscriber copies");};
            Action<HackResult> onEnd=r=>endsCount++;
            s.OnNewRound+=corrupt;s.OnNewRound+=observe;s.OnSessionEnd+=onEnd;
            try
            {
                s.Start();check(rounds==1 && s.CurrentOptions[0]!=null,"round state isolation");
                check(s.BasePot==10 && s.TimeRemaining==20,"config snapshot");
                var returned=s.CurrentOptions;returned[0]=null;
                var current=s.CurrentCard;current.Type=CardType.Number;
                check(s.CurrentOptions[0]!=null && s.CurrentCard.Type==CardType.Empty,"query snapshots");
                Expect<ArgumentOutOfRangeException>(()=>s.Tick(float.NaN),check,"invalid Tick");
                Expect<ArgumentOutOfRangeException>(()=>s.SelectOption(-1),check,"invalid option index");
                check(s.IsActive && s.ChainCount==0,"invalid inputs preserve active state");
                s.Surrender();check(endsCount==1,"end delivered");
                s.OnSessionEnd-=onEnd;s.OnNewRound-=corrupt;s.OnNewRound-=observe;
                s.Start();s.Tick(5);s.SelectOption(0);s.Surrender();
                check(endsCount==1 && rounds==1,"post-end inert");
            }
            finally{s.OnSessionEnd-=onEnd;s.OnNewRound-=corrupt;s.OnNewRound-=observe;}

            var reentrant=new HackSession(Config(3),new Random(9));int laterRound=0;
            Action<CardData,CardData[],bool> write=(c,o,d)=>reentrant.Surrender();
            Action<CardData,CardData[],bool> after=(c,o,d)=>laterRound++;
            reentrant.OnNewRound+=write;reentrant.OnNewRound+=after;
            try
            {
                Expect<AggregateException>(()=>reentrant.Start(),check,"reentry aggregated");
                check(reentrant.IsActive && laterRound==1,"state committed and later subscriber delivered");
            }
            finally{reentrant.OnNewRound-=write;reentrant.OnNewRound-=after;}
            reentrant.Surrender();

            var failed=new HackSession(Config(3),new Random(11));int successes=0,ended=0;
            Action<int> throws=n=>{throw new InvalidOperationException("expected listener fault");};
            Action<int> receives=n=>successes++;
            Action<HackResult> finishes=r=>ended++;
            failed.OnChainSuccess+=throws;failed.OnChainSuccess+=receives;failed.OnSessionEnd+=finishes;
            try
            {
                failed.Start();
                Expect<AggregateException>(()=>failed.SelectOption(0),check,"listener fault aggregated");
                check(failed.ChainCount==1 && successes==1 && failed.IsActive,"failed listener does not undo or repeat");
                failed.Surrender();check(ended==1,"end after handled listener fault");
            }
            finally{failed.OnChainSuccess-=throws;failed.OnChainSuccess-=receives;failed.OnSessionEnd-=finishes;}
            check(typeof(HackResult).GetProperties().All(p=>!p.CanWrite),"result read-only API");
            return checks.ToArray();
        }
        private static HackDifficultyConfig Config(int count)=>new HackDifficultyConfig
        {OptionCount=count,TargetChainCount=10,TotalTime=20,SolvableRate=1,WildAppearRate=0};
        private static void Expect<T>(Action action,Action<bool,string> check,string label) where T:Exception
        {
            bool caught=false;
            try{action();}catch(T){caught=true;}
            check(caught,label);
        }
    }
}
