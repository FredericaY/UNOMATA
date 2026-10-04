using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Unomata.EditorValidation
{
    /// <summary>Explicit Editor-only validation coordinator. No startup hooks or gameplay dependencies.</summary>
    public static class CoreUnityValidation
    {
        private static CoreUnityValidationRun _run;
        private static string _last = "{\"status\":\"idle\"}";
        private static int _frame;
        private static DateTime _deadline;
        private static bool _backgroundBefore, _settingsCaptured;
        private static bool _subscribed;

        public static string RunEdit(string name="edit")
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode || _run!=null)throw new InvalidOperationException("Requires idle Edit Mode.");
            CoreUnityImport.ValidateLoaded();
            ValidateName(name);
            var run=new CoreUnityValidationRun("all",name,false);
            try
            {
                string[] checks=CoreUnityContractChecks.Run();
                run.Result.assertions+=checks.Length;
                Directory.CreateDirectory(".utmp/core-unity");
                File.WriteAllText(".utmp/core-unity/contract-checks.json",JsonUtility.ToJson(new Checks{checks=checks},true));
                for(int i=0;i<1024 && run.IsRunning;i++)run.Step();
                if(run.IsRunning)throw new InvalidOperationException("Edit validation exceeded total steps.");
            }
            catch(Exception e){run.Fail(e);}
            finally{run.Dispose();run.Result.editorSubscriptionsRemoved=true;Save(run);}
            return _last;
        }

        public static string StartPlay(string mode="all",string name="play")
        {
            if(!EditorApplication.isPlaying || EditorApplication.isPaused || _run!=null)
                throw new InvalidOperationException("Requires idle, unpaused Play Mode.");
            CoreUnityImport.ValidateLoaded();ValidateName(name);
            _run=new CoreUnityValidationRun(mode,name,true);
            _frame=-1;_deadline=DateTime.UtcNow.AddSeconds(45);
            _backgroundBefore=Application.runInBackground;_settingsCaptured=true;
            Application.runInBackground=true;
            EditorApplication.update+=Update;
            EditorApplication.playModeStateChanged+=OnPlayMode;
            AssemblyReloadEvents.beforeAssemblyReload+=OnReload;
            _subscribed=true;
            return Status();
        }
        public static string Status()
        {
            if(_run==null)return _last;
            return JsonUtility.ToJson(new StatusData{status=_run.Result.status,name=_run.Result.name,
                assertions=_run.Result.assertions,cases=_run.Result.cases.Count,ticks=_run.Ticks,subscribed=_subscribed});
        }
        public static string Cancel(){Stop("explicit-cancel");return _last;}
        private static void Update()
        {
            if(_run==null)return;
            try
            {
                if(!EditorApplication.isPlaying){Stop("left-play-mode");return;}
                if(DateTime.UtcNow>_deadline)throw new TimeoutException("Core Unity validation timed out.");
                EditorApplication.QueuePlayerLoopUpdate();
                if(_frame==Time.frameCount)return;
                _frame=Time.frameCount;
                _run.Step();
                if(!_run.IsRunning)Stop(null);
            }
            catch(Exception e){_run?.Fail(e);Stop(null);}
        }
        private static void OnPlayMode(PlayModeStateChange state)
        {if(state==PlayModeStateChange.ExitingPlayMode || state==PlayModeStateChange.EnteredEditMode)Stop("play-mode-exit");}
        private static void OnReload(){Stop("domain-reload");}
        private static void Stop(string reason)
        {
            if(_subscribed)
            {
                EditorApplication.update-=Update;
                EditorApplication.playModeStateChanged-=OnPlayMode;
                AssemblyReloadEvents.beforeAssemblyReload-=OnReload;
                _subscribed=false;
            }
            bool settingsRestored=true;
            if(_settingsCaptured)
            {
                Application.runInBackground=_backgroundBefore;
                settingsRestored=Application.runInBackground==_backgroundBefore;
                _settingsCaptured=false;
            }
            var run=_run;_run=null;
            if(run==null)return;
            if(reason!=null)run.Cancel(reason);
            run.Dispose();run.Result.editorSubscriptionsRemoved=true;run.Result.runtimeSettingsRestored=settingsRestored;Save(run);
        }
        private static void Save(CoreUnityValidationRun run)
        {
            Directory.CreateDirectory(".utmp/core-unity");
            File.WriteAllText(".utmp/core-unity/"+run.Result.name+".json",JsonUtility.ToJson(run.Result,true));
            _last=JsonUtility.ToJson(new StatusData
            {
                status=run.Result.status,name=run.Result.name,assertions=run.Result.assertions,cases=run.Result.cases.Count,
                ticks=run.Result.ticksAtCleanup,cleanupComplete=run.Result.cleanupComplete,
                subscribed=!run.Result.editorSubscriptionsRemoved,settingsRestored=run.Result.runtimeSettingsRestored,error=run.Result.error,reason=run.Result.reason
            });
        }
        private static void ValidateName(string name)
        {if(string.IsNullOrEmpty(name)||!Regex.IsMatch(name,"^[A-Za-z0-9_-]+$"))throw new ArgumentException("Use a simple evidence name.");}
        [Serializable] private sealed class StatusData
        {public string status,name,error,reason;public int assertions,cases,ticks;public bool cleanupComplete,subscribed,settingsRestored;}
        [Serializable] private sealed class Checks {public string[] checks;}
    }
}
