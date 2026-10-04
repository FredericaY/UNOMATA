using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MagicaCloth2;
using Unomata.Gameplay;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.LowLevel;
using UnityEngine.SceneManagement;

namespace Unomata.EditorSupport
{
    /// <summary>Editor-only lifecycle wrapper for the installed MagicaCloth 2.18.1.
    /// The vendor does not reconstruct managers or release all native data on a hot reload.
    /// No gameplay state or scene assets are serialized by this wrapper.</summary>
    [InitializeOnLoad]
    public static class MagicaClothReloadBridge
    {
        private const string Key = "UNOMATA.MagicaReloadBridge.v1";
        private const string ReportKey = Key + ".report";
        private const double TimeoutSeconds = 30;
        private static Recovery _recovery;
        private static bool _locked, _vendorDetached, _restoring, _awaitingReload;
        private static double _deadline;
        private static MethodInfo _initialize, _dispose, _completeJobs, _onCompilation;
        private static Action<object> _vendorCompilation;

        [Serializable]
        private sealed class ClothRecord { public int Id; public bool Enabled, Rebuild, SkipWriting; public float TimeScale; }
        [Serializable]
        private sealed class Recovery
        {
            public string Phase;
            public int[] RuntimeIds, InputIds;
            public ClothRecord[] Cloths;
            public float TimeScale, ClothScale;
            public bool AudioPaused, Background;
        }

        static MagicaClothReloadBridge()
        {
            AssemblyReloadEvents.beforeAssemblyReload += BeforeReload;
            CompilationPipeline.compilationStarted += CompilationStarted;
            CompilationPipeline.compilationFinished += CompilationFinished;
            EditorApplication.playModeStateChanged += PlayModeChanged;
            EditorApplication.update += Update;
            string pending = SessionState.GetString(Key, "");
            if (!string.IsNullOrEmpty(pending))
            {
                _recovery = JsonUtility.FromJson<Recovery>(pending);
                _restoring = true;
                EditorApplication.delayCall += Rebuild;
            }
        }

        public static string Status() => _recovery != null
            ? JsonUtility.ToJson(_recovery) : SessionState.GetString(ReportKey, "{\"phase\":\"idle\"}");

        private static T[] SceneComponents<T>() where T : Component
        {
            var found = new List<T>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects()) found.AddRange(root.GetComponentsInChildren<T>(true));
            }
            return found.ToArray();
        }
        private static T Resolve<T>(int id) where T : UnityEngine.Object => EditorUtility.InstanceIDToObject(id) as T;

        private static void ValidateVendor()
        {
            if (AboutMenu.MagicaClothVersion != "2.18.1")
                throw new NotSupportedException("MagicaCloth hot reload requires the audited 2.18.1 package.");
            const BindingFlags methods = BindingFlags.Static | BindingFlags.NonPublic;
            _initialize = typeof(MagicaManager).GetMethod("Initialize", methods, null, Type.EmptyTypes, null);
            _dispose = typeof(MagicaManager).GetMethod("Dispose", methods, null, Type.EmptyTypes, null);
            _completeJobs = typeof(ClothManager).GetMethod("CompleteMasterJob", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            _onCompilation = typeof(MagicaManager).GetMethod("OnStarted", methods, null, new[] { typeof(object) }, null);
            if (_initialize == null || _dispose == null || _completeJobs == null || _onCompilation == null ||
                _initialize.ReturnType != typeof(void) || _dispose.ReturnType != typeof(void) || _completeJobs.ReturnType != typeof(void))
                throw new MissingMethodException("MagicaCloth 2.18.1 lifecycle signatures changed; update the project reload wrapper before upgrading.");
            _vendorCompilation = (Action<object>)Delegate.CreateDelegate(typeof(Action<object>), _onCompilation);
        }
        private static void DetachVendorCompilation()
        {
            if (_vendorDetached || !Application.isPlaying || SceneComponents<GameplayRuntimeController>().Length == 0) return;
            ValidateVendor();
            // Its original callback disposes managers immediately, before async cloth builds finish.
            // This wrapper owns that same lifecycle only while this project's runtime is active.
            CompilationPipeline.compilationStarted -= _vendorCompilation;
            _vendorDetached = true;
        }
        private static void PlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                try { DetachVendorCompilation(); }
                catch (Exception error) { Fail(error); }
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                if (_recovery != null) Restore(false);
                if (_vendorDetached && _vendorCompilation != null) CompilationPipeline.compilationStarted += _vendorCompilation;
                _vendorDetached = false;
                Unlock();
            }
        }
        private static void CompilationStarted(object context)
        {
            if (!Application.isPlaying || _recovery != null || SceneComponents<GameplayRuntimeController>().Length == 0) return;
            try
            {
                EditorApplication.LockReloadAssemblies(); _locked = true;
                Prepare();
                if (BuildsFinished()) ReleaseNativeResources();
            }
            catch (Exception error) { Fail(error); }
        }
        private static void BeforeReload()
        {
            if (!Application.isPlaying || _restoring) return;
            try
            {
                if (_recovery == null && SceneComponents<GameplayRuntimeController>().Length > 0) Prepare();
                if (_recovery == null || _recovery.Phase == "prepared") return;
                if (!BuildsFinished())
                    throw new InvalidOperationException("A forced script reload interrupted an active cloth build. Wait for cloth initialization before forcing a reload.");
                ReleaseNativeResources();
            }
            catch (Exception error) { Fail(error); }
        }
        private static void CompilationFinished(object context)
        {
            if (_recovery == null || _restoring) return;
            // A failed compile does not unload this domain. Do not leave its world held forever.
            _awaitingReload = true;
            if (_recovery.Phase == "prepared") _deadline = EditorApplication.timeSinceStartup + 2;
        }
        private static void Prepare()
        {
            ValidateVendor();
            var runtimes = SceneComponents<GameplayRuntimeController>().Where(x => x.enabled).ToArray();
            var inputs = SceneComponents<PlayerInput>().Where(x => x.enabled).ToArray();
            var cloths = SceneComponents<MagicaCloth>();
            _recovery = new Recovery
            {
                Phase = "waiting-for-build", RuntimeIds = runtimes.Select(x => x.GetInstanceID()).ToArray(),
                InputIds = inputs.Select(x => x.GetInstanceID()).ToArray(), Background = Application.runInBackground,
                Cloths = cloths.Select(x => new ClothRecord { Id = x.GetInstanceID(), Enabled = x.enabled,
                    Rebuild = x.isActiveAndEnabled || x.Process.IsState(ClothProcess.State_Build) }).ToArray()
            };
            // The runtime restores its own pause lease through the normal teardown contract first.
            foreach (var runtime in runtimes) runtime.enabled = false;
            _recovery.TimeScale = Time.timeScale; _recovery.AudioPaused = AudioListener.pause;
            _recovery.ClothScale = MagicaManager.IsPlaying() ? MagicaManager.GetGlobalTimeScale() : 1;
            foreach (var record in _recovery.Cloths)
            {
                var cloth = Resolve<MagicaCloth>(record.Id);
                record.TimeScale = cloth != null && cloth.IsValid() ? cloth.GetTimeScale() : 1;
                record.SkipWriting = cloth != null && cloth.IsValid() && cloth.Process.IsSkipWriting();
            }
            foreach (var input in inputs) input.enabled = false;
            foreach (var cloth in cloths) cloth.enabled = false;
            Time.timeScale = 0; AudioListener.pause = true; Application.runInBackground = true;
            _deadline = EditorApplication.timeSinceStartup + TimeoutSeconds;
            Save();
        }
        private static bool BuildsFinished() => _recovery.Cloths.All(record =>
        {
            var cloth = Resolve<MagicaCloth>(record.Id);
            return cloth == null || !cloth.Process.Result.IsProcess();
        });
        private static void ReleaseNativeResources()
        {
            if (MagicaManager.Cloth != null) _completeJobs.Invoke(MagicaManager.Cloth, null);
            foreach (var record in _recovery.Cloths)
            {
                var cloth = Resolve<MagicaCloth>(record.Id);
                if (cloth != null) cloth.Process.Dispose();
            }
            _dispose.Invoke(null, null);
            var loop = PlayerLoop.GetCurrentPlayerLoop(); RemoveVendorLoop(ref loop); PlayerLoop.SetPlayerLoop(loop);
            _recovery.Phase = "prepared"; Save(); Unlock();
            if (_awaitingReload) _deadline = EditorApplication.timeSinceStartup + 2;
        }
        private static void RemoveVendorLoop(ref PlayerLoopSystem node)
        {
            if (node.subSystemList == null) return;
            var children = new List<PlayerLoopSystem>();
            foreach (var entry in node.subSystemList)
            {
                if (entry.type == typeof(MagicaManager)) continue;
                var child = entry; RemoveVendorLoop(ref child); children.Add(child);
            }
            node.subSystemList = children.ToArray();
        }
        private static void Rebuild()
        {
            if (_recovery == null) return;
            if (!Application.isPlaying) { Restore(false); return; }
            try
            {
                ValidateVendor();
                if (_recovery.Phase != "prepared") throw new InvalidOperationException("Cloth native cleanup did not finish before assembly reload.");
                var loop = PlayerLoop.GetCurrentPlayerLoop(); RemoveVendorLoop(ref loop); PlayerLoop.SetPlayerLoop(loop);
                _initialize.Invoke(null, null);
                _vendorDetached = false; DetachVendorCompilation();
                MagicaManager.SetGlobalTimeScale(0);
                foreach (var record in _recovery.Cloths)
                {
                    var cloth = Resolve<MagicaCloth>(record.Id);
                    if (cloth == null) throw new InvalidOperationException("Cloth object disappeared during reload: " + record.Id);
                    cloth.enabled = false;
                    if (!record.Rebuild) continue;
                    cloth.Initialize();
                    if (!cloth.BuildAndRun()) throw new InvalidOperationException("Cloth reconstruction could not start: " + cloth.name);
                }
                _recovery.Phase = "rebuilding"; _deadline = EditorApplication.timeSinceStartup + TimeoutSeconds; Save();
            }
            catch (Exception error) { Fail(error); }
        }
        private static void Update()
        {
            if (_recovery == null) return;
            if (!Application.isPlaying) { Restore(false); return; }
            try
            {
                if (_recovery.Phase == "waiting-for-build")
                {
                    if (BuildsFinished()) ReleaseNativeResources();
                    else if (EditorApplication.timeSinceStartup > _deadline) throw new TimeoutException("Cloth build did not finish before reload.");
                }
                else if (_recovery.Phase == "rebuilding")
                {
                    bool ready = true;
                    foreach (var record in _recovery.Cloths.Where(x => x.Rebuild))
                    {
                        var cloth = Resolve<MagicaCloth>(record.Id);
                        if (cloth == null || cloth.Process.Result.IsError()) throw new InvalidOperationException("Cloth rebuild failed after reload.");
                        ready &= cloth.IsValid();
                    }
                    if (ready) Restore(true);
                    else if (EditorApplication.timeSinceStartup > _deadline) throw new TimeoutException("Cloth did not become valid after reload.");
                    else EditorApplication.QueuePlayerLoopUpdate();
                }
                else if (_recovery.Phase == "prepared" && _awaitingReload && EditorApplication.timeSinceStartup > _deadline)
                    throw new InvalidOperationException("Compilation completed without a domain reload; stopping Play with engine values restored.");
            }
            catch (Exception error) { Fail(error); }
        }
        private static void Restore(bool resumeComponents)
        {
            if (_recovery == null) { Unlock(); return; }
            var state = _recovery;
            Time.timeScale = state.TimeScale; AudioListener.pause = state.AudioPaused;
            if (MagicaManager.IsPlaying()) MagicaManager.SetGlobalTimeScale(state.ClothScale);
            if (resumeComponents && Application.isPlaying)
            {
                foreach (var record in state.Cloths)
                {
                    var cloth = Resolve<MagicaCloth>(record.Id);
                    if (cloth == null) continue;
                    if (cloth.IsValid()) { cloth.SetTimeScale(record.TimeScale); cloth.SetSkipWriting(record.SkipWriting); }
                    cloth.enabled = record.Enabled;
                }
                foreach (int id in state.InputIds) { var input = Resolve<PlayerInput>(id); if (input != null) input.enabled = true; }
                foreach (int id in state.RuntimeIds) { var runtime = Resolve<GameplayRuntimeController>(id); if (runtime != null) runtime.enabled = true; }
            }
            Application.runInBackground = state.Background;
            state.Phase = resumeComponents ? "restored" : "stopped";
            SessionState.SetString(ReportKey, JsonUtility.ToJson(state)); SessionState.EraseString(Key);
            _recovery = null; _restoring = _awaitingReload = false; Unlock();
        }
        private static void Fail(Exception error)
        {
            Restore(false);
            SessionState.SetString(ReportKey, JsonUtility.ToJson(new Failure { phase = "failed", error = error.ToString() }));
            Debug.LogError("[MagicaClothReloadBridge] " + error);
            if (Application.isPlaying) EditorApplication.isPlaying = false;
        }
        [Serializable] private sealed class Failure { public string phase, error; }
        private static void Save() => SessionState.SetString(Key, JsonUtility.ToJson(_recovery));
        private static void Unlock() { if (!_locked) return; _locked = false; EditorApplication.UnlockReloadAssemblies(); }
    }
}
