using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unomata.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Unomata.EditorValidation
{
    // Original isolated regressions keep their legacy focus contract; the managed runtime
    // has a separate HackingRuntimeValidation for pause preservation and full integration.
    public static class HackingRegressionValidation
    {
        private static string _state = "idle", _stage, _error;
        private static bool _running, _cleaned;
        private static readonly List<object> Results = new List<object>();
        public static string Status() => JsonConvert.SerializeObject(new { state = _state, stage = _stage, error = _error, cleanupComplete = _cleaned });
        public static string Start()
        {
            if (!EditorApplication.isPlaying || _running) throw new InvalidOperationException("Requires idle Play Mode.");
            _running = true; _cleaned = false; _state = "running"; _error = null; Results.Clear(); Run(); return Status();
        }
        private static async Task Wait(Func<string> status)
        {
            double timeout = EditorApplication.timeSinceStartup + 180;
            while (true)
            {
                if (!EditorApplication.isPlaying || !_running) throw new OperationCanceledException();
                var result = JObject.Parse(status());
                if ((string)result["state"] != "running")
                {
                    Results.Add(new { name = _stage, result });
                    if ((string)result["state"] != "passed") throw new InvalidOperationException(_stage + ": " + result);
                    return;
                }
                if (EditorApplication.timeSinceStartup > timeout) throw new TimeoutException(_stage);
                EditorApplication.QueuePlayerLoopUpdate(); await Task.Delay(100);
            }
        }
        private static async void Run()
        {
            GameplayRuntimeController runtime = null; HackingController host = null;
            PlayerMotor motor = null; float yaw = 0, pitch = 0;
            EnemyController[] enemies = null; EnemyProfile[] originals = null; EnemyProfile temporary = null;
            var profileField = typeof(EnemyController).GetField("_profile", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                var roots = SceneManager.GetActiveScene().GetRootGameObjects();
                runtime = roots.SelectMany(x => x.GetComponentsInChildren<GameplayRuntimeController>()).Single();
                host = roots.SelectMany(x => x.GetComponentsInChildren<HackingController>()).Single();
                motor = host.GetComponent<PlayerMotor>(); yaw = motor.OrbitYaw; pitch = motor.OrbitPitch;
                runtime.enabled = false; host.enabled = false;
                _stage = "input baseline + new action faults";
                Unomata.Editor.Validation.InputBaselineValidation.Start(); await Wait(Unomata.Editor.Validation.InputBaselineValidation.Status);
                RestoreOrbit(motor, yaw, pitch);
                _stage = "input movement jump cloth";
                Unomata.Editor.Validation.AimInputSceneValidation.Start(); await Wait(Unomata.Editor.Validation.AimInputSceneValidation.Status);
                RestoreOrbit(motor, yaw, pitch);
                _stage = "shooting full isolated legacy contract";
                enemies = roots.SelectMany(x => x.GetComponentsInChildren<EnemyController>(true)).ToArray();
                originals = enemies.Select(x => x.Profile).ToArray();
                temporary = Object.Instantiate(originals[0]); temporary.name = "Temporary legacy shooting H1.2";
                typeof(EnemyProfile).GetField("_hackFactor", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(temporary, 1.2f);
                foreach (var enemy in enemies) { enemy.enabled = false; profileField.SetValue(enemy, temporary); enemy.enabled = true; }
                ShootingRuntimeValidation.Start("full", 60, false); await Wait(ShootingRuntimeValidation.Status);
                for (int i = 0; i < enemies.Length; i++)
                { enemies[i].enabled = false; profileField.SetValue(enemies[i], originals[i]); enemies[i].enabled = true; }
                _stage = "enemy presentation";
                EnemyPresentationRuntimeValidation.Start(60); await Wait(EnemyPresentationRuntimeValidation.Status);
                _state = "passed";
            }
            catch (Exception error) { _state = "failed"; _error = error.ToString(); }
            finally
            {
                if (enemies != null && originals != null) for (int i = 0; i < enemies.Length; i++) if (enemies[i] != null)
                { enemies[i].enabled = false; profileField.SetValue(enemies[i], originals[i]); enemies[i].enabled = true; }
                if (temporary != null) Object.Destroy(temporary);
                if (motor != null) RestoreOrbit(motor, yaw, pitch);
                if (runtime != null) runtime.enabled = true;
                if (host != null) host.enabled = true;
                _running = false; _cleaned = true;
                File.WriteAllText(".utmp/hacking-loop/regressions.json", JsonConvert.SerializeObject(new
                { state = _state, stage = _stage, error = _error, results = Results, cleanupComplete = _cleaned }, Formatting.Indented));
            }
        }
        private static void RestoreOrbit(PlayerMotor motor, float yaw, float pitch)
        {
            typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(motor, yaw);
            typeof(PlayerMotor).GetProperty("OrbitPitch").SetValue(motor, pitch);
            var buffer = motor.GetComponent<StarterAssets.StarterAssetsInputs>(); buffer.look = Vector2.zero;
        }
    }
}
