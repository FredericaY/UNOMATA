using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Newtonsoft.Json;
using QFramework;
using StarterAssets;
using Unomata.Core;
using Unomata.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Unomata.EditorValidation
{
    // Editor-only integration driver: real InputSystem callbacks and public Core replay APIs.
    public static partial class HackingRuntimeValidation
    {
        private static bool _running, _cleaned;
        private static string _state = "idle", _error, _stage, _mode;
        private static int _fps;
        private static readonly List<string> Checks = new List<string>();
        private static readonly List<object> Cases = new List<object>();
        private static IArchitecture _app;
        private static HackModel _hack;
        private static GameplayClockModel _clock;
        private static GamePauseModel _pause;
        private static HackingController _host;
        private static GameplayRuntimeController _runtime;
        private static PlayerAimPresentation _pose;
        private static PlayerController _controller;
        private static SAInputAdapter _adapter;
        private static PauseBackgroundView _backgroundView;
        private static EnemyController[] _enemies;
        private static Keyboard _keyboard;
        private static Mouse _mouse;
        private static HackingProfile _temporaryProfile;
        private static Factory _factory;
        private static readonly string Output = ".utmp/redesign-hacking-panel";

        public static string Status() => JsonConvert.SerializeObject(new
        { state = _state, stage = _stage, error = _error, checks = Checks.Count, targetFps = _fps, cleanupComplete = _cleaned });
        public static string Start(int fps = 60, string mode = "full")
        {
            if (!EditorApplication.isPlaying || _running) throw new InvalidOperationException("Requires idle Play Mode.");
            _running = true; _cleaned = false; _state = "running"; _error = null; _fps = fps; _mode = mode;
            Checks.Clear(); Cases.Clear(); AssemblyReloadEvents.beforeAssemblyReload += Cancel;
            Run(); return Status();
        }
        public static void Cancel() { _running = false; }
        private static void Check(bool ok, string description)
        { if (!ok) throw new InvalidOperationException(_stage + ": " + description); Checks.Add(description); }
        private static T[] SceneComponents<T>() where T : Component => SceneManager.GetActiveScene().GetRootGameObjects()
            .SelectMany(x => x.GetComponentsInChildren<T>(true)).ToArray();
        private static void Field(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        private static T Field<T>(object target, string name) =>
            (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        private static async Task Frames(int count)
        {
            int end = Time.frameCount + count; double deadline = EditorApplication.timeSinceStartup + Math.Max(20, count / 10d);
            while (Time.frameCount < end)
            {
                if (!_running || !EditorApplication.isPlaying) throw new OperationCanceledException();
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Player frames stalled in " + _stage);
                EditorApplication.QueuePlayerLoopUpdate(); await Task.Delay(5);
            }
        }
        private static async Task GameSeconds(float seconds)
        {
            double end = _clock.Time + seconds, wallEnd = EditorApplication.timeSinceStartup + seconds * 4 + 10;
            while (_clock.Time < end)
            { if (EditorApplication.timeSinceStartup > wallEnd) throw new TimeoutException("Game clock stalled."); await Frames(1); }
        }
        private static void Input(bool aim = true, bool fire = false, params Key[] keys)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));
            var mouse = new MouseState();
            if (aim) mouse = mouse.WithButton(MouseButton.Right);
            if (fire) mouse = mouse.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(_mouse, mouse);
        }
        private static async Task Tap(params Key[] keys)
        { Input(true, false, keys); await Frames(2); Input(); await Frames(2); }
        private static void Focus(bool focused)
        {
            foreach (var component in new MonoBehaviour[] { _runtime, _controller, _adapter, _pose,
                _pose.GetComponent<ShootingController>(), _pose.GetComponent<ShootingFeedbackView>(),
                _pose.GetComponent<CombatAudioView>(), _pose.GetComponentInChildren<AudioBridge>() })
                if (component != null) component.SendMessage("OnApplicationFocus", focused, SendMessageOptions.DontRequireReceiver);
        }
        private static void Suspend(bool suspended) => _runtime.SendMessage("OnApplicationPause", suspended);
        private static async Task Configure(int options = 3, string tape = null, float total = 20, float effect = 10, PanelDraws draws = null)
        {
            Input(); await Frames(2); _host.enabled = false;
            _factory.Fixture = tape != null ? JsonConvert.DeserializeObject<CoreUnityFixture>(File.ReadAllText("Tools/CoreUnityFixtures/" + tape + ".json")) : null;
            var config = _factory.Fixture?.Config.ToConfig();
            _factory.Draws = draws;
            Field(_temporaryProfile, "_optionCount", config?.OptionCount ?? options);
            Field(_temporaryProfile, "_basePot", config?.TargetChainCount ?? 10);
            Field(_temporaryProfile, "_totalTime", total);
            Field(_temporaryProfile, "_solvableRate", config?.SolvableRate ?? (draws != null ? .95f : 1f));
            Field(_temporaryProfile, "_wildAppearRate", config?.WildAppearRate ?? (draws != null ? .05f : 0f));
            Field(_temporaryProfile, "_effectTime", effect);
            _host.enabled = true; await Frames(4);
            Check(_hack.HostId == _host.HostId && _hack.CandidateId != Guid.Empty, "configured host has a live center-ray candidate: " + options + "/" + tape);
        }
        private static async Task Open()
        {
            await Tap(Key.F);
            Check(_hack.IsActive && _hack.PresentedSession == _hack.SessionId && _hack.PresentedRound == _hack.RoundRevision,
                "F opens a presented session through real callbacks");
        }

        private static async void Run()
        {
            bool background = Application.runInBackground; int fps = Application.targetFrameRate, vsync = QualitySettings.vSyncCount;
            PlayerInput pi = null; InputDevice[] devices = null; string scheme = null; bool auto = false;
            bool inputActive = false, controllerEnabled = false, adapterEnabled = false, suspended = false, focused = false;
            HackingProfile profile = null; IHackSessionFactory factory = null;
            Vector3 position = default; Quaternion rotation = default; float yaw = 0, pitch = 0;
            string profileJson = null; double wallStart = 0; int startFrame = 0;
            try
            {
                _stage = "setup"; Directory.CreateDirectory(Output + "/captures");
                _pose = SceneComponents<PlayerAimPresentation>().Single(); _host = _pose.GetComponent<HackingController>();
                _runtime = SceneComponents<GameplayRuntimeController>().Single(); _backgroundView = SceneComponents<PauseBackgroundView>().Single();
                _controller = _pose.GetComponent<PlayerController>(); _adapter = _pose.GetComponent<SAInputAdapter>();
                _enemies = SceneComponents<EnemyController>();
                _app = GameApp.Interface; _hack = _app.GetModel<HackModel>(); _clock = _app.GetModel<GameplayClockModel>(); _pause = _app.GetModel<GamePauseModel>();
                profile = _host.Profile; profileJson = EditorJsonUtility.ToJson(profile);
                factory = _app.GetUtility<IHackSessionFactory>(); _factory = new Factory();
                _temporaryProfile = Object.Instantiate(profile); _temporaryProfile.name = "Temporary hacking validation profile";
                _host.enabled = false; Field(_host, "_profile", _temporaryProfile); _app.RegisterUtility<IHackSessionFactory>(_factory); _host.enabled = true;
                suspended = Field<bool>(_runtime, "_suspended"); focused = Field<bool>(_runtime, "_focused");
                pi = _pose.GetComponent<PlayerInput>(); devices = pi.devices.ToArray(); scheme = pi.currentControlScheme;
                auto = pi.neverAutoSwitchControlSchemes; inputActive = pi.inputIsActive;
                controllerEnabled = _controller.enabled; adapterEnabled = _adapter.enabled;
                position = _pose.transform.position; rotation = _pose.transform.rotation; yaw = _pose.Motor.OrbitYaw; pitch = _pose.Motor.OrbitPitch;
                Application.runInBackground = true; Application.targetFrameRate = _fps; QualitySettings.vSyncCount = 0;
                _keyboard = InputSystem.AddDevice<Keyboard>(); _mouse = InputSystem.AddDevice<Mouse>();
                _controller.enabled = _adapter.enabled = false; pi.DeactivateInput(); pi.neverAutoSwitchControlSchemes = true;
                pi.SwitchCurrentControlScheme("KeyboardMouse", _keyboard, _mouse); pi.ActivateInput();
                _controller.enabled = _adapter.enabled = true; Suspend(false); Focus(true);
                Input(false); await Frames(8); Input(); await GameSeconds(.7f);
                Check(!_pause.IsPaused && _clock.Time > 0 && _pose.IsInitialized, "managed runtime resumes with real input binding");
                Check(_enemies.Length == 3 && _enemies.All(e => e.Snapshot.IsAlive && e.Snapshot.HackFactor == 0), "formal scene has three H=0 live targets");
                Check(_host.Panel.IsConfigured, "world panel references are complete");
                wallStart = Time.realtimeSinceStartupAsDouble; startFrame = Time.frameCount;
                if (_mode == "panel") await PanelIntegration();
                else if (_mode == "visual") await VisualIntegration();
                else if (_mode == "edges") await EdgeIntegration();
                else if (_mode == "link") await TargetLinkIntegration();
                else
                {
                _stage = "3/4/5 options";
                foreach (int count in new[] { 3, 4, 5 })
                {
                    await Configure(count); await Open();
                    Check(_hack.Options.Count == count, "real host option count " + count);
                    Check(_host.Panel.CurrentCard.DisplayedSymbol == HackingPanelGraphic.Shape.Empty &&
                        _host.Panel.CurrentCard.DisplayedDirection == HackingPanelGraphic.Shape.Up &&
                        _host.Panel.CurrentCard.DisplayedKey == "", "Empty has brackets and an up arrow without a key " + count);
                    for (int i = 0; i < 5; i++)
                        Check(_host.Panel.Option(i).gameObject.activeSelf == (i < count) &&
                            (i >= count || _host.Panel.Option(i).DisplayedKey == (i + 1).ToString()), "ordered independent keycap " + count + "/" + i);
                    CaptureCamera("options-" + count);
                    if (count < 5) { await Tap(Key.Digit5); Check(_hack.IsActive && _hack.ChainCount == 0, "out-of-range key does not fail session " + count); }
                    Input(true, false, Key.Digit1, Key.Digit2); await Frames(2); Input(); await Frames(2);
                    Check(_hack.ChainCount == 0, "same-event numeric tie ignored " + count);
                    var key = (Key)((int)Key.Digit1 + count - 1);
                    Input(true, false, key); await Frames(12);
                    Check(_hack.IsActive && _hack.ChainCount == 1, "hold last available number advances exactly once " + count);
                    Input(); await GameSeconds(.3f); await Tap(Key.F);
                    Check(!_hack.IsActive && _hack.Outcome.Kind == HackEndKind.PlayerSurrender && _hack.Outcome.Applied, "fresh F settles original target " + count);
                }
                _stage = "start and surrender arbitration";
                await Configure(); await Tap(Key.F, Key.Digit1);
                Check(_hack.IsActive && _hack.ChainCount == 0, "same-frame start does not blind select");
                Check(_hack.FGuardRemaining > 0, "second F test remains inside configured guard");
                await Tap(Key.F, Key.Digit1);
                Check(_hack.IsActive && _hack.ChainCount == 1, "guarded F permits fresh numeric choice");
                await GameSeconds(.3f); await Tap(Key.F, Key.Digit1);
                Check(!_hack.IsActive && _hack.ChainCount == 1, "valid surrender outranks fresh numeric choice");
                _stage = "public Core golden replays";
                foreach (string tape in new[] { "wrong-card", "surrender", "just-max", "overflow", "overflow-reverse", "overflow-wild", "deadlock" })
                    await Replay(tape);
                _stage = "pause integration"; await PauseIntegration();
                _stage = "lifecycle"; await Lifecycle();
                }
                Check(EditorJsonUtility.ToJson(profile) == profileJson, "runtime leaves source profile unchanged");
                Cases.Add(new { name = "total-frame-sampling", actualFps = (Time.frameCount - startFrame) / (Time.realtimeSinceStartupAsDouble - wallStart), frames = Time.frameCount - startFrame });
                _state = "passed";
            }
            catch (Exception error) { _state = error is OperationCanceledException ? "cancelled" : "failed"; _error = error.ToString(); }
            finally
            {
                AssemblyReloadEvents.beforeAssemblyReload -= Cancel;
                if (_host != null) { _host.enabled = false; Field(_host, "_profile", profile); }
                if (_app != null && factory != null) _app.RegisterUtility<IHackSessionFactory>(factory);
                if (_pause != null && _runtime != null)
                    _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, false, Time.frameCount));
                if (pi != null)
                {
                    pi.DeactivateInput(); if (devices != null && devices.Length > 0) pi.SwitchCurrentControlScheme(scheme, devices);
                    pi.neverAutoSwitchControlSchemes = auto; if (inputActive) pi.ActivateInput();
                }
                if (_keyboard != null) InputSystem.RemoveDevice(_keyboard);
                if (_mouse != null) InputSystem.RemoveDevice(_mouse);
                _keyboard = null; _mouse = null;
                if (_pose != null)
                {
                    var capsule = _pose.GetComponent<CharacterController>(); bool enabled = capsule.enabled; capsule.enabled = false;
                    _pose.transform.SetPositionAndRotation(position, rotation); capsule.enabled = enabled;
                    typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(_pose.Motor, yaw);
                    typeof(PlayerMotor).GetProperty("OrbitPitch").SetValue(_pose.Motor, pitch);
                    _app.SendCommand(new ResetPlayerInputCommand());
                    var input = _pose.GetComponent<StarterAssetsInputs>(); input.move = input.look = Vector2.zero; input.jump = input.sprint = false;
                    _controller.enabled = controllerEnabled; _adapter.enabled = adapterEnabled;
                    if (_runtime != null) { Suspend(suspended); Focus(focused); }
                }
                if (_enemies != null) foreach (var enemy in _enemies) if (enemy != null) { enemy.enabled = false; enemy.enabled = true; }
                if (_host != null) { _host.Panel.enabled = true; _host.enabled = true; }
                if (_runtime != null && !_runtime.enabled) _runtime.enabled = true;
                if (_temporaryProfile != null) Object.Destroy(_temporaryProfile);
                Application.runInBackground = background; Application.targetFrameRate = fps; QualitySettings.vSyncCount = vsync;
                _running = false; _cleaned = true;
                File.WriteAllText(Output + "/" + (_mode == "panel" ? "panel" : _mode == "visual" ? "visual" : _mode == "edges" ? "edges" : _mode == "link" ? "link" : "runtime") + "-" + _fps + ".json", JsonConvert.SerializeObject(new
                { state = _state, stage = _stage, error = _error, checks = Checks, cases = Cases, cleanupComplete = _cleaned }, Formatting.Indented));
            }
        }
        private static async Task Replay(string name)
        {
            await Configure(5, name); await Open();
            foreach (var step in _factory.Fixture.Steps)
            {
                if (step.Kind == "select")
                {
                    var card = _hack.Options[step.Index];
                    Check(Card(card) == step.Card, name + " visible golden choice " + _hack.ChainCount);
                    await Tap((Key)((int)Key.Digit1 + step.Index));
                }
                else if (step.Kind == "surrender") { await GameSeconds(.3f); await Tap(Key.F); }
                else if (step.Kind == "tick") await GameSeconds(step.Delta);
            }
            var expected = _factory.Fixture.Expected;
            Check(!_hack.IsActive && _hack.Outcome.Applied && _hack.ChainCount == expected.ChainCount &&
                _hack.OverflowCount == expected.OverflowCount && Mathf.Abs(_hack.Outcome.Factor - expected.Factor) < .0001f, name + " actual input reaches golden outcome");
            _factory.Tape.AssertExhausted();
            CaptureCamera("result-" + name);
            if (name == "overflow") await EffectIntegration();
        }
        private static string Card(HackCard card) => card.Type + "/" + (card.Color?.ToString() ?? "-") + "/" + (card.Number?.ToString() ?? "-");
        private static void CaptureCamera(string name)
        {
            var camera = _pose.RenderCamera;
            var target = new RenderTexture(1280, 720, 24); var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var previous = camera.targetTexture; var active = RenderTexture.active;
            try
            {
                camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); pixels.Apply();
                File.WriteAllBytes(Output + "/captures/" + name + "-" + _fps + ".png", pixels.EncodeToPNG());
            }
            finally { camera.targetTexture = previous; RenderTexture.active = active; target.Release(); Object.Destroy(target); Object.Destroy(pixels); }
        }
        private sealed class Factory : IHackSessionFactory
        {
            internal CoreUnityFixture Fixture;
            internal PanelDraws Draws;
            internal TapeRandom Tape;
            public HackSession Create(HackDifficultyConfig config) => new HackSession(config,
                Fixture != null ? Tape = new TapeRandom(Fixture.Rolls) : (System.Random)Draws ?? new System.Random(1701));
        }
        private sealed class TapeRandom : System.Random
        {
            private readonly CoreUnityFixture.Roll[] _rolls; private int _index;
            internal TapeRandom(CoreUnityFixture.Roll[] rolls) { _rolls = rolls; }
            private double Take(string kind, int min, int max)
            {
                if (_index >= _rolls.Length) throw new InvalidOperationException("Replay tape exhausted.");
                var roll = _rolls[_index++];
                if (roll.Kind != kind || roll.Min != min || roll.Max != max) throw new InvalidOperationException("Replay request diverged.");
                return roll.Value;
            }
            public override double NextDouble() => Take("double", 0, 0);
            public override int Next(int min, int max) => (int)Take("int", min, max);
            internal void AssertExhausted() { Check(_index == _rolls.Length, "real host consumes exactly the public replay tape"); }
        }
    }
}
