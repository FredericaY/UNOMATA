using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using QFramework;
using Unomata.Core;
using Unomata.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Unomata.EditorValidation
{
    public static class HackingHostValidation
    {
        public static string Run()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Run host validation in Edit Mode.");
            var checks = new List<string>();
            var diagnostics = new List<string>();
            Action<bool, string> check = (ok, text) => { if (!ok) throw new InvalidOperationException(text); checks.Add(text); };
            Application.LogCallback log = (text, stack, type) =>
            { if (text.Contains("expected-hacking-listener") || text.StartsWith("[HackSystem]")) diagnostics.Add(text); };
            Application.logMessageReceived += log;
            try
            {
                foreach (string name in new[] { "timeup", "wrong-card", "surrender", "deadlock", "just-max", "overflow", "overflow-reverse", "overflow-wild" })
                {
                    using (var f = new Fixture(name, guard: 0))
                    {
                        f.Start();
                        check(f.Model.IsActive && f.Model.CurrentCard.Type == CardType.Empty, name + " starts through target/F path");
                        f.Replay(check, name);
                        var expected = f.Factory.Fixture.Expected;
                        check(!f.Model.IsActive && f.Results == 1, name + " ends exactly once");
                        check(f.Model.Outcome.ChainCount == expected.ChainCount && f.Model.Outcome.OverflowCount == expected.OverflowCount,
                            name + " chain and overflow oracle");
                        check(f.Model.MaxPot == expected.MaxPot && f.Model.IsMaxReached == expected.IsMaxReached, name + " max latch oracle");
                        check(f.Model.Outcome.Applied && Math.Abs(f.Enemies.Read(f.Target).HackFactor - expected.Factor) < .0001,
                            name + " result reaches original enemy");
                        var kind = expected.Reason == 0 ? HackEndKind.TimeUp : expected.Reason == 1 ? HackEndKind.WrongCard : HackEndKind.PlayerSurrender;
                        check(f.Model.Outcome.Kind == kind, name + " end origin");
                        f.Factory.Tape.AssertExhausted();
                        f.Factory.Last.Surrender();
                        check(f.Results == 1, name + " ended Core cannot replay reward");
                    }
                }
                using (var f = new Fixture())
                {
                    f.Start(false, true);
                    check(f.Model.ChainCount == 0, "F plus selection does not blind-pick opening round");
                    f.Begin(0); f.Select(0); f.Process(false);
                    check(f.Model.ChainCount == 0, "unpresented round cannot be selected");
                    f.Present();
                    f.Begin(0); f.Select(0, 10); f.Select(1, 10); f.Process();
                    check(f.Model.ChainCount == 0, "simultaneous numeric ties are ignored");
                    var expected = f.Model.Options[1];
                    f.Begin(0); f.Select(0, 20); f.Select(1, 19); f.Process();
                    check(f.Model.ChainCount == 1 && Same(f.Model.CurrentCard, expected), "unique earliest numeric selection wins");
                    int round = f.Model.RoundRevision;
                    f.Process();
                    check(f.Model.RoundRevision == round, "duplicate frame cannot consume another round");
                    f.Begin(0); f.Select(99); f.Process();
                    check(f.Model.IsActive && f.Model.ChainCount == 1, "nonexistent option is ignored not WrongCard");
                }
                using (var f = new Fixture())
                {
                    f.Start();
                    f.Begin(.1f); f.Toggle(); f.Select(0); f.Process();
                    check(f.Model.IsActive && f.Model.ChainCount == 1, "guarded F does not suppress selection");
                    f.Begin(.15f); f.Toggle(); f.Select(0); f.Process();
                    check(!f.Model.IsActive && f.Model.Outcome.Kind == HackEndKind.PlayerSurrender && f.Model.ChainCount == 1,
                        "valid surrender outranks selection at guard boundary");
                }
                using (var f = new Fixture())
                {
                    f.Start(); f.Begin(.1f); f.Toggle(); f.Process();
                    f.Begin(.3f); f.Process();
                    check(f.Model.IsActive, "ignored F is never deferred past guard window");
                    f.Begin(0); f.Select(0); f.Hack.ResetInput(); f.Process();
                    check(f.Model.ChainCount == 0, "input epoch reset discards pending selection");
                }
                using (var f = new Fixture(total: 7.5f, guard: 0))
                {
                    f.Start(); f.Begin(.5f); f.Process();
                    check(f.Model.TotalTime == 7.5f && f.Model.TimeRemaining == 7, "remaining time never overwrites initial duration");
                    f.Begin(0); f.Toggle(); f.Process();
                    check(!f.Model.IsActive && f.Model.TotalTime == 0, "duration cleared after settlement");
                    f.Hack.Configure(f.Context, f.Host, new HackingSettings(3, 10, 35, 1, 0, 25, 0, 2, 10, -1), Array.Empty<int>());
                    f.Start();
                    check(f.Model.TotalTime == 35 && f.Model.TimeRemaining == 35, "new session projects new duration");
                    f.Hack.EndHost(f.Context, f.Host);
                    check(f.Model.TotalTime == 0, "host release clears duration");
                }
                foreach (int count in new[] { 3, 4, 5 })
                {
                    using (var f = new Fixture(options: count))
                    {
                        f.Start();
                        check(f.Model.Options.Count == count, "option layout contract " + count);
                        f.Begin(0); f.Select(count - 1); f.Process();
                        check(f.Model.ChainCount == 1, "last available index selects " + count);
                    }
                }
                using (var f = new Fixture(total: .25f))
                {
                    f.Start();
                    f.Begin(.25f); f.Toggle(); f.Select(0); f.Process();
                    check(f.Model.Outcome.Kind == HackEndKind.TimeUp && f.Model.ChainCount == 0 && f.Results == 1,
                        "expiry precedes input and does not restart with same F");
                    f.Begin(0); f.Toggle(); f.Process();
                    check(f.Model.IsActive && f.Factory.Created == 2, "next fresh F may start another session");
                }
                foreach (var pair in new[] { new Vector2(1, .2f), new Vector2(.2f, 1), new Vector2(.2f, .2f) })
                {
                    using (var f = new Fixture("deadlock", total: pair.x, deadlock: pair.y, guard: 0))
                    {
                        f.Start(); f.Begin(0); f.Select(0); f.Process();
                        check(f.Model.IsDeadlock, "recorded deadlock reached " + pair);
                        f.Begin(2); f.Process();
                        var expected = pair.y < pair.x ? HackEndKind.DeadlockTimeout : HackEndKind.TimeUp;
                        check(f.Model.Outcome.Kind == expected && f.Results == 1, "earliest deadline or total-time tie " + pair);
                    }
                }
                using (var f = new Fixture())
                {
                    f.Start(); var session = f.Model.SessionId; var first = f.Model.Options[0];
                    f.Enemies.SetHackFactor(f.Target, .5f, 3, f.Context);
                    f.Pause.SetReason(f.Context, PauseReason.Manual, true, f.Frame + 1);
                    f.Begin(20); f.Toggle(); f.Select(0); f.Process();
                    check(f.Model.SessionId == session && f.Model.ChainCount == 0 && f.Model.TimeRemaining == 20 &&
                        f.Enemies.ReadHackEffect(f.Target).SecondsRemaining == 3, "pause freezes host and effect and discards input");
                    f.Pause.SetReason(f.Context, PauseReason.Manual, false, f.Frame + 1);
                    f.Begin(20); f.Process();
                    check(f.Model.TimeRemaining == 20 && Same(f.Model.Options[0], first), "resume keeps deck without wall-time catchup");
                    f.Begin(3); f.Process();
                    check(f.Model.IsActive && f.Enemies.Read(f.Target).HackFactor == 0, "old effect expires while a new session remains active");
                }
                using (var f = new Fixture())
                {
                    f.Start();
                    f.App.SendCommand(new SetAimStateCommand(false)); f.World.Hit = default; f.World.Inside = true;
                    f.Begin(.5f); f.Process();
                    check(f.Model.IsActive && f.Model.TargetId == f.Target, "lost aim sight and range do not drop binding");
                    f.Hack.EndHost(f.Context, f.Host);
                    check(!f.Model.IsActive && f.Results == 0 && f.Enemies.Read(f.Target).HackFactor == 0,
                        "host disposal never fabricates a successful payout");
                    long revision = f.Model.ViewRevision;
                    f.Factory.Last.Surrender();
                    check(f.Results == 0 && f.Model.ViewRevision == revision, "disposed host detaches old Core notifications");
                }
                using (var f = new Fixture("overflow", guard: 0))
                {
                    f.Start(); f.Replay(check, "lost-target", skipEnd: true);
                    check(f.Model.OverflowCount == 3 && f.Enemies.Read(f.Target).HackFactor == 0, "max and overflow do not write H early");
                    f.Enemies.Unregister(f.Target);
                    check(!f.Model.IsActive && f.Model.Outcome.Kind == HackEndKind.TargetLost && !f.Model.Outcome.Applied &&
                        f.Model.Outcome.OverflowCount == 3 && f.Results == 1, "lost target retains earned overflow without applying H");
                    var replacement = Guid.NewGuid();
                    f.Enemies.Register(replacement, new EnemySettings(100, .95f, 0), new[] { 101 });
                    f.Factory.Last.Surrender();
                    check(f.Enemies.Read(replacement).HackFactor == 0 && f.Results == 1, "late old session cannot affect new enemy identity");
                }
                using (var f = new Fixture())
                {
                    f.Start(); f.Begin(.1f); f.Select(0); f.Process();
                    var shot = Guid.NewGuid(); f.Enemies.BeginShotContext(shot);
                    f.Enemies.ApplyDamage(f.Target, new ShotId(shot, 1), 10000, Vector3.zero);
                    check(f.Model.Outcome.Kind == HackEndKind.TargetLost && !f.Model.Outcome.Applied && f.Results == 1,
                        "actual enemy death closes host immediately");
                }
                using (var f = new Fixture())
                {
                    f.World.Hit = new ShotHit(Vector3.forward * 25, Vector3.back, 25, 101);
                    f.Start(); check(f.Model.IsActive, "range includes exactly 25m");
                }
                foreach (string invalid in new[] { "range", "wall", "inside", "aim", "camera", "view" })
                {
                    using (var f = new Fixture())
                    {
                        if (invalid == "range") f.World.Hit = new ShotHit(Vector3.forward * 25.01f, Vector3.back, 25.01f, 101);
                        if (invalid == "wall") f.World.Hit = new ShotHit(Vector3.forward, Vector3.back, 1, 999);
                        if (invalid == "inside") f.World.Inside = true;
                        if (invalid == "aim") f.App.SendCommand(new SetAimStateCommand(false));
                        if (invalid == "camera") f.CameraReady = false;
                        if (invalid == "view") f.CanPresent = false;
                        f.Start();
                        check(!f.Model.IsActive && f.Factory.Created == 0, "invalid start has no Core side effects " + invalid);
                    }
                }
                using (var f = new Fixture("surrender", guard: 0))
                {
                    f.Factory.ThrowRound = f.Factory.ThrowEnd = true;
                    f.Start(); f.Replay(check, "listener-error");
                    check(f.Results == 1 && f.Model.Outcome.Applied && f.Enemies.ReadHackEffect(f.Target).Revision == 1,
                        "committed Core listener errors do not retry or duplicate reward");
                }
                using (var f = new Fixture())
                {
                    f.Begin(0); f.Enemies.SetHackFactor(f.Target, .5f, .25f, f.Context); f.Toggle(); f.Process();
                    f.Begin(.1f); f.Select(0); f.Process();
                    f.Begin(.15f); f.Toggle(); f.Process();
                    var shot = Guid.NewGuid(); f.Enemies.BeginShotContext(shot);
                    var damage = f.Enemies.ApplyDamage(f.Target, new ShotId(shot, 1), 100, Vector3.zero);
                    check(f.Model.Outcome.Applied && Math.Abs(damage.ResolvedDamage - 14.5f) < .0001f,
                        "expiry then new settlement then shot uses new factor in one frame");
                    f.Hack.EndHost(f.Context, f.Host);
                    f.Begin(10);
                    check(f.Enemies.Read(f.Target).HackFactor == 0, "closing host does not stop independent effect expiry");
                    f.Enemies.SetHackFactor(f.Target, 1, 10, f.Context);
                    f.Runtime.End(f.Context, f.Frame);
                    check(f.Enemies.Read(f.Target).HackFactor == 0 && !f.Enemies.ReadHackEffect(f.Target).HasTimedEffect,
                        "whole runtime release removes owned effects from surviving targets");
                }
                using (var f = new Fixture())
                {
                    f.Start(); var oldSession = f.Factory.Last; var oldId = f.Model.SessionId;
                    f.Runtime.End(f.Context, f.Frame);
                    check(f.Model.SessionId == Guid.Empty && !f.Model.IsActive && f.Model.Outcome.SessionId == Guid.Empty,
                        "runtime release clears session and feedback identity");
                    var nextContext = Guid.NewGuid(); var nextHost = Guid.NewGuid();
                    f.Runtime.Begin(nextContext, true, false, 0);
                    f.Hack.Configure(nextContext, nextHost, new HackingSettings(3, 10, 20, 1, 0, 25, .25f, 2, 10, -1), Array.Empty<int>());
                    f.Runtime.Tick(nextContext, 1, 0);
                    f.Hack.CaptureInput(nextContext, HackInputKind.Toggle, -1, 1, 1);
                    f.Hack.ProcessFrame(new HackTargetFrame(nextContext, nextHost, 1, true, true, Vector3.zero, Vector3.forward, Vector3.zero));
                    f.Hack.EndHost(f.Context, f.Host); oldSession.Tick(100);
                    check(f.Model.IsActive && f.Model.SessionId != oldId && f.Model.ChainCount == 0,
                        "new context with reset frame counter rejects old host and callbacks");
                    f.Runtime.End(nextContext, 1);
                }
                using (var f = new Fixture())
                {
                    var profile = ScriptableObject.CreateInstance<HackingProfile>();
                    try
                    {
                        check(f.Hack.Configure(f.Context, f.Host, profile.Settings, Array.Empty<int>()), "profile settings accepted");
                        var serialized = new SerializedObject(profile);
                        serialized.FindProperty("_totalTime").floatValue = 1;
                        serialized.FindProperty("_optionCount").intValue = 5;
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                        string snapshot = JsonUtility.ToJson(profile);
                        f.Start();
                        check(f.Model.TimeRemaining == 20 && f.Model.Options.Count == 3, "host owns copied profile values");
                        f.Begin(.3f); f.Toggle(); f.Process();
                        check(JsonUtility.ToJson(profile) == snapshot, "running session never writes back profile asset");
                        check(!f.Hack.Configure(f.Context, f.Host, new HackingSettings(2, 10, 20, 1, 0, 25, .25f, 2, 10, -1), Array.Empty<int>()),
                            "invalid hacking option configuration refused");
                    }
                    finally { UnityEngine.Object.DestroyImmediate(profile); }
                }
                IArchitecture firstArchitecture = null;
                using (var f = new Fixture())
                {
                    f.Factory.RoundAction = () => f.Hack.EndHost(f.Context, f.Host);
                    f.Start();
                    check(!f.Model.IsActive && f.Model.HostId == Guid.Empty && f.Results == 0,
                        "teardown requested inside a Core callback is deferred without payout");
                }
                using (var f = new Fixture())
                {
                    f.Start(); f.Begin(.3f); f.Select(0); f.Process();
                    var subscription = f.App.RegisterEvent<EnemyHackEffectChangedEvent>(e =>
                    { if (e.Effect.HasTimedEffect) f.Runtime.End(f.Context, f.Frame); });
                    try
                    {
                        f.Begin(0); f.Toggle(); f.Process();
                        check(f.Results == 0 && f.Model.Outcome.SessionId == Guid.Empty && f.Enemies.Read(f.Target).HackFactor == 0,
                            "runtime release during effect notification suppresses stale outcome");
                    }
                    finally { subscription.UnRegister(); }
                }
                for (int run = 0; run < 2; run++)
                {
                    var app = GameApp.Interface;
                    try
                    {
                        check(app.GetSystem<GamePauseSystem>() != null && app.GetSystem<GameplayClockSystem>() != null &&
                            app.GetSystem<HackSystem>() != null && app.GetSystem<GameplayRuntimeSystem>() != null,
                            "GameApp registers initialized gameplay services " + run);
                        check(app.GetUtility<IHackSessionFactory>() is CoreHackSessionFactory && app.GetModel<HackModel>() != null,
                            "GameApp registers production factory and projection " + run);
                        if (run == 0) firstArchitecture = app;
                        else check(!ReferenceEquals(firstArchitecture, app), "independent architecture has no retained previous runtime");
                    }
                    finally { app.Deinit(); }
                }
                var report = JsonConvert.SerializeObject(new { state = "passed", checks, diagnostics }, Formatting.Indented);
                Directory.CreateDirectory(".utmp/hacking-loop"); File.WriteAllText(".utmp/hacking-loop/host-domain.json", report);
                return JsonConvert.SerializeObject(new { state = "passed", assertions = checks.Count, expectedDiagnostics = diagnostics.Count });
            }
            catch (Exception error)
            {
                Directory.CreateDirectory(".utmp/hacking-loop");
                File.WriteAllText(".utmp/hacking-loop/host-domain.json", JsonConvert.SerializeObject(new { state = "failed", checks, error = error.ToString(), diagnostics }, Formatting.Indented));
                throw;
            }
            finally { Application.logMessageReceived -= log; }
        }

        private static bool Same(HackCard a, HackCard b) => a.Type == b.Type && a.Color == b.Color && a.Number == b.Number;
        private static string Card(HackCard card) => card.Type + "/" + (card.Color?.ToString() ?? "-") + "/" + (card.Number?.ToString() ?? "-");

        private sealed class Fixture : IDisposable
        {
            internal readonly IArchitecture App;
            internal readonly Guid Context = Guid.NewGuid(), Host = Guid.NewGuid(), Target = Guid.NewGuid();
            internal readonly HackSystem Hack;
            internal readonly HackModel Model;
            internal readonly EnemySystem Enemies;
            internal readonly GamePauseSystem Pause;
            internal readonly GameplayRuntimeSystem Runtime;
            internal readonly World World;
            internal readonly Factory Factory;
            internal bool CameraReady = true, CanPresent = true;
            internal int Frame, Results;
            private readonly IUnRegister _ended;
            internal Fixture(string recording = null, int options = 3, float? total = null, float deadlock = 2, float guard = .25f)
            {
                App = TestArchitecture.Interface;
                Factory = (Factory)App.GetUtility<IHackSessionFactory>(); World = (World)App.GetUtility<IHackTargetWorldQuery>();
                if (recording != null) Factory.Fixture = JsonConvert.DeserializeObject<CoreUnityFixture>(File.ReadAllText("Tools/CoreUnityFixtures/" + recording + ".json"));
                var config = Factory.Fixture?.Config.ToConfig() ?? new HackDifficultyConfig
                { OptionCount = options, TargetChainCount = 10, TotalTime = 20, SolvableRate = 1, WildAppearRate = 0 };
                Hack = App.GetSystem<HackSystem>(); Model = App.GetModel<HackModel>(); Enemies = App.GetSystem<EnemySystem>();
                Pause = App.GetSystem<GamePauseSystem>(); Runtime = App.GetSystem<GameplayRuntimeSystem>();
                Runtime.Begin(Context, true, false, 0);
                Hack.Configure(Context, Host, new HackingSettings(config.OptionCount, config.TargetChainCount, total ?? config.TotalTime,
                    config.SolvableRate, config.WildAppearRate, 25, guard, deadlock, 10, -1), Array.Empty<int>());
                Enemies.Register(Target, new EnemySettings(100, .95f, 0), new[] { 101 });
                World.Hit = new ShotHit(Vector3.forward * 10, Vector3.back, 10, 101);
                App.SendCommand(new SetAimStateCommand(true));
                _ended = App.RegisterEvent<HackEndedEvent>(e => Results++);
            }
            internal void Begin(float delta) { Runtime.Tick(Context, ++Frame, delta); }
            internal void Toggle() { App.SendCommand(new StartHackCommand(Context, Frame, Frame)); }
            internal void Select(int index, double? timestamp = null)
            { App.SendCommand(new SelectCardCommand(Context, index, Frame, timestamp ?? Frame)); }
            internal void Process(bool present = true)
            {
                App.SendCommand(new ProcessHackingFrameCommand(new HackTargetFrame(Context, Host, Frame,
                    CameraReady, CanPresent, Vector3.zero, Vector3.forward, Vector3.zero)));
                if (present) Present();
            }
            internal void Present()
            { Hack.AcknowledgePresentation(Context, Model.SessionId, Model.RoundRevision, Frame); }
            internal void Start(bool present = true, bool simultaneousSelect = false)
            { Begin(0); Toggle(); if (simultaneousSelect) Select(0); Process(present); }
            internal void Replay(Action<bool, string> check, string label, bool skipEnd = false)
            {
                foreach (var step in Factory.Fixture.Steps)
                {
                    if (skipEnd && step.Kind == "surrender") continue;
                    Begin(step.Kind == "tick" ? step.Delta : 0);
                    if (step.Kind == "select")
                    {
                        check(step.Index < Model.Options.Count && Card(Model.Options[step.Index]) == step.Card,
                            label + " visible recorded choice " + Frame);
                        Select(step.Index);
                    }
                    else if (step.Kind == "surrender") Toggle();
                    Process();
                }
            }
            public void Dispose() { _ended.UnRegister(); Runtime.End(Context, Frame); App.Deinit(); }
        }
        public sealed class TestArchitecture : Architecture<TestArchitecture>
        {
            protected override void Init()
            {
                RegisterModel(new PlayerInputModel()); RegisterModel(new GamePauseModel()); RegisterModel(new GameplayClockModel());
                RegisterModel(new EnemyModel()); RegisterModel(new HackModel());
                RegisterUtility<IHackTargetWorldQuery>(new World()); RegisterUtility<IHackSessionFactory>(new Factory());
                RegisterSystem(new GamePauseSystem()); RegisterSystem(new GameplayClockSystem()); RegisterSystem(new EnemySystem());
                RegisterSystem(new HackSystem()); RegisterSystem(new GameplayRuntimeSystem());
            }
        }
        private sealed class World : IHackTargetWorldQuery
        {
            internal ShotHit Hit; internal bool Inside;
            public void SetIgnoredColliders(int[] ids) { }
            public bool IsInsideObstacle(Vector3 origin, float radius, int mask) => Inside;
            public ShotHit Raycast(Vector3 origin, Vector3 direction, float range, int mask) => Hit;
            public void Clear() { }
        }
        private sealed class Factory : IHackSessionFactory
        {
            internal CoreUnityFixture Fixture;
            internal HackSession Last;
            internal TapeRandom Tape;
            internal int Created;
            internal bool ThrowRound, ThrowEnd;
            internal Action RoundAction;
            public HackSession Create(HackDifficultyConfig config)
            {
                Created++;
                System.Random random = Fixture != null ? Tape = new TapeRandom(Fixture.Rolls) : new System.Random(1701);
                Last = new HackSession(config, random);
                if (RoundAction != null) Last.OnNewRound += (card, options, dead) => RoundAction();
                if (ThrowRound) Last.OnNewRound += (card, options, dead) => { if (ThrowRound) { ThrowRound = false; throw new InvalidOperationException("expected-hacking-listener-round"); } };
                if (ThrowEnd) Last.OnSessionEnd += result => { throw new InvalidOperationException("expected-hacking-listener-end"); };
                return Last;
            }
        }
        private sealed class TapeRandom : System.Random
        {
            private readonly CoreUnityFixture.Roll[] _rolls;
            private int _position;
            internal TapeRandom(CoreUnityFixture.Roll[] rolls) { _rolls = rolls; }
            private double Take(string kind, int min, int max)
            {
                if (_position >= _rolls.Length) throw new InvalidOperationException("Host fixture random tape exhausted.");
                var roll = _rolls[_position++];
                if (roll.Kind != kind || roll.Min != min || roll.Max != max) throw new InvalidOperationException("Host fixture random request mismatch.");
                return roll.Value;
            }
            public override double NextDouble() => Take("double", 0, 0);
            public override int Next(int min, int max) => (int)Take("int", min, max);
            internal void AssertExhausted() { if (_position != _rolls.Length) throw new InvalidOperationException("Host fixture left unused random data."); }
        }
    }
}
