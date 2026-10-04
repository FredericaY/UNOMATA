using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using QFramework;
using Unomata.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Unomata.EditorValidation
{
    /// <summary>Isolated domain checks; does not create or change the scene's GameApp.</summary>
    public static class HackingFoundationValidation
    {
        public static string Run()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Run foundation validation in Edit Mode.");
            var checks = new List<string>();
            var expectedWarnings = new List<string>();
            Action<bool, string> check = (passed, label) =>
            { if (!passed) throw new InvalidOperationException(label); checks.Add(label); };
            Application.LogCallback log = (message, stack, type) =>
            { if (message.StartsWith("[EnemySystem]")) expectedWarnings.Add(message); };
            Application.logMessageReceived += log;
            try
            {
                using (var f = new Fixture())
                {
                    int changed = 0;
                    var subscription = f.App.RegisterEvent<GamePauseChangedEvent>(e => changed++);
                    try
                    {
                        f.Pause.SetReason(f.Context, PauseReason.FocusLost, true, 2);
                        f.Pause.SetReason(f.Context, PauseReason.FocusLost, true, 2);
                        check(changed == 1 && f.PauseModel.IsPaused, "focus notifications are idempotent");
                        check(!f.Pause.ToggleManual(f.Context, 2), "unfocused Escape cannot toggle manual reason");
                        f.Pause.SetReason(f.Context, PauseReason.Manual, true, 2);
                        f.Pause.SetReason(f.Context, PauseReason.FocusLost, false, 3);
                        check(f.PauseModel.Reasons == PauseReason.Manual, "focus return preserves manual pause");
                        f.Pause.SetReason(f.Context, PauseReason.ApplicationSuspended, true, 3);
                        f.Pause.SetReason(f.Context, PauseReason.Manual, false, 4);
                        check(f.PauseModel.IsPaused, "system suspension survives manual reason removal");
                        f.Step(20);
                        check(f.ClockModel.Time == 0 && f.ClockModel.IsFrameBlocked, "paused background frames advance no game time");
                        f.Pause.SetReason(f.Context, PauseReason.ApplicationSuspended, false, f.Frame + 1);
                        f.Step(20);
                        check(f.ClockModel.Time == 0 && f.ClockModel.IsFrameBlocked, "resume frame consumes no wall time");
                        f.Step(1);
                        check(f.ClockModel.Time == 1 && !f.ClockModel.IsFrameBlocked, "normal frame resumes game time");
                        check(!f.Clock.Advance(f.Context, f.Frame, 4) && f.ClockModel.Time == 1, "duplicate frame rejected");
                        foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                        {
                            bool threw = false;
                            try { f.Clock.Advance(f.Context, f.Frame + 1, invalid); }
                            catch (ArgumentOutOfRangeException) { threw = true; }
                            check(threw && f.ClockModel.Time == 1, "invalid clock delta leaves state unchanged " + invalid);
                        }
                        check(!f.Pause.SetReason(Guid.NewGuid(), PauseReason.Manual, true, f.Frame), "old pause context rejected");
                        check(!f.Clock.Advance(Guid.NewGuid(), f.Frame + 1, 1), "old clock context rejected");
                        f.Pause.End(f.Context, f.Frame);
                        check(f.PauseModel.Context == Guid.Empty && !f.PauseModel.IsPaused, "pause context releases reasons");
                    }
                    finally { subscription.UnRegister(); }
                }
                using (var f = new Fixture(false))
                {
                    f.Step(10);
                    check(f.PauseModel.IsPaused && f.ClockModel.Time == 0, "initially unfocused world never advances");
                }
                using (var f = new Fixture())
                {
                    f.Step(1);
                    f.Pause.SetReason(f.Context, PauseReason.FocusLost, true, f.Frame);
                    f.Step(20);
                    f.Pause.SetReason(f.Context, PauseReason.FocusLost, false, f.Frame);
                    f.Step(20);
                    check(f.ClockModel.Time == 1 && f.ClockModel.IsFrameBlocked,
                        "focus return between Update calls gates the next real frame");
                    f.Step(1);
                    check(f.ClockModel.Time == 2, "outside-Update resume consumes exactly one zero-time frame");
                }
                using (var f = new Fixture())
                {
                    f.Step(0);
                    var a = Guid.NewGuid(); var b = Guid.NewGuid();
                    check(f.Enemies.Register(a, new EnemySettings(100, .95f, 0), new[] { 201 }), "timed fixture register A");
                    check(f.Enemies.Register(b, new EnemySettings(100, .95f, 0), new[] { 202 }), "timed fixture register B");
                    check(f.Enemies.SetHackFactor(a, 1.2f, 10, f.Context), "timed effect accepts valid result");
                    f.App.SendCommand(new SetEnemyHackFactorCommand(a, 1.2f, 10));
                    check(f.Enemies.ReadHackEffect(a).SecondsRemaining == 10, "three-argument command uses current clock owner");
                    foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                        check(!f.Enemies.SetHackFactor(a, invalid, 10, f.Context) && f.Enemies.Read(a).HackFactor == 1.2f,
                            "invalid timed factor preserves old value " + invalid);
                    long first = f.Enemies.ReadHackEffect(a).Revision;
                    f.Step(5);
                    check(Math.Abs(f.Enemies.ReadHackEffect(a).SecondsRemaining - 5) < .0001, "effect consumes game time");
                    check(f.Enemies.SetHackFactor(a, 1.2f, 10, f.Context), "same-value refresh accepted");
                    check(f.Enemies.ReadHackEffect(a).Revision > first && f.Enemies.ReadHackEffect(a).SecondsRemaining == 10,
                        "same value refreshes version and deadline");
                    f.Step(5);
                    check(f.Enemies.Read(a).HackFactor == 1.2f, "old expiry cannot clear renewed effect");
                    check(f.Enemies.SetHackFactor(b, .5f, 10, f.Context), "second target effect independent");
                    f.Step(5);
                    check(f.Enemies.Read(a).HackFactor == 0 && f.Enemies.Read(b).HackFactor == .5f, "targets expire independently");
                    check(f.Enemies.SetHackFactor(b, .25f, 10, f.Context) && f.Enemies.Read(b).HackFactor == .25f,
                        "lower result overwrites rather than keeps max");
                    check(f.Enemies.SetHackFactor(b, 0, 10, f.Context) && !f.Enemies.ReadHackEffect(b).HasTimedEffect,
                        "zero result clears previous effect");
                    f.Enemies.SetHackFactor(a, 1, 10, f.Context);
                    f.Enemies.SetHackFactor(a, .5f);
                    f.Step(11);
                    check(f.Enemies.Read(a).HackFactor == .5f && !f.Enemies.ReadHackEffect(a).HasTimedEffect,
                        "untimed debug write cancels old deadline");
                    f.Enemies.SetHackFactor(a, 1, 10, f.Context);
                    var before = f.Enemies.ReadHackEffect(a);
                    foreach (float invalid in new[] { 0, -1f, float.NaN, float.PositiveInfinity })
                        check(!f.Enemies.SetHackFactor(a, .1f, invalid, f.Context) &&
                            f.Enemies.ReadHackEffect(a).Revision == before.Revision, "invalid duration leaves deadline intact " + invalid);
                    check(!f.Enemies.SetHackFactor(a, 1, 10, Guid.NewGuid()), "stale effect owner rejected");
                    f.App.SendCommand(new SetEnemyHackFactorCommand(a, .1f, 10, Guid.Empty));
                    check(f.Enemies.Read(a).HackFactor == 1, "explicit empty context cannot borrow current runtime");
                    f.Pause.SetReason(f.Context, PauseReason.Manual, true, f.Frame + 1);
                    f.Step(20);
                    check(f.Enemies.ReadHackEffect(a).SecondsRemaining == 10, "pause freezes H deadline");
                    f.Pause.SetReason(f.Context, PauseReason.Manual, false, f.Frame + 1);
                    f.Step(20);
                    check(f.Enemies.ReadHackEffect(a).SecondsRemaining == 10, "resume does not consume paused wall time");
                    f.Enemies.Unregister(a);
                    var replacement = Guid.NewGuid();
                    f.Enemies.Register(replacement, new EnemySettings(100, .95f, 0), new[] { 201 });
                    f.Step(11);
                    check(!f.Enemies.Read(a).Exists && f.Enemies.Read(replacement).HackFactor == 0,
                        "old identity cannot affect re-registered object");
                    f.Enemies.SetHackFactor(replacement, 1, 10, f.Context);
                    f.Enemies.SetHackFactor(b, 1, 10, f.Context);
                    bool renewed = false;
                    var subscription = f.App.RegisterEvent<EnemyHackEffectChangedEvent>(e =>
                    {
                        if (e.Effect.EnemyId == replacement && e.Effect.Factor == 0 && !renewed)
                        { renewed = true; f.Enemies.SetHackFactor(b, .75f, 10, f.Context); }
                    });
                    try
                    {
                        f.Step(10);
                        check(renewed && f.Enemies.Read(b).HackFactor == .75f && f.Enemies.ReadHackEffect(b).SecondsRemaining == 10,
                            "expiry subscriber renewal survives old expiry batch");
                    }
                    finally { subscription.UnRegister(); }
                    f.Clock.End(f.Context);
                    f.Enemies.ReleaseHackContext(f.Context);
                    check(f.Enemies.Read(b).HackFactor == 0 && !f.Enemies.ReadHackEffect(b).HasTimedEffect,
                        "runtime release clears owned effects in surviving world");
                    check(!f.Enemies.SetHackFactor(b, 1, 10, f.Context), "released owner cannot create a new effect");
                }
                using (var f = new Fixture())
                {
                    f.Step(0);
                    var target = Guid.NewGuid(); var shot = Guid.NewGuid();
                    f.Enemies.Register(target, new EnemySettings(100, .95f, 0), new[] { 301 });
                    f.Enemies.SetHackFactor(target, 1, 10, f.Context);
                    var before = f.Enemies.ReadHackEffect(target);
                    var again = f.Enemies.ReadHackEffect(target);
                    check(before.Revision == again.Revision && before.SecondsRemaining == again.SecondsRemaining,
                        "effect queries are side-effect free");
                    f.Enemies.BeginShotContext(shot);
                    f.Enemies.ApplyDamage(target, new ShotId(shot, 1), 100, Vector3.zero);
                    check(!f.Enemies.ReadHackEffect(target).HasTimedEffect && f.Enemies.ReadHackEffect(target).SecondsRemaining == 0,
                        "death removes active effect timer");
                }
                using (var f = new Fixture())
                {
                    f.Step(0);
                    var first = Guid.NewGuid(); var later = Guid.NewGuid();
                    f.Enemies.Register(first, new EnemySettings(100, .95f, 0), new[] { 401 });
                    f.Enemies.Register(later, new EnemySettings(100, .95f, 0), new[] { 402 });
                    f.Enemies.SetHackFactor(first, 1, 1, f.Context);
                    f.Enemies.SetHackFactor(later, 1, 10, f.Context);
                    var subscription = f.App.RegisterEvent<EnemyHackEffectChangedEvent>(e =>
                    {
                        if (e.Effect.EnemyId != first || e.Effect.Factor != 0) return;
                        f.Clock.End(f.Context);
                        f.Enemies.ReleaseHackContext(f.Context);
                    });
                    try
                    {
                        f.Step(1);
                        check(f.ClockModel.Context == Guid.Empty && f.Enemies.Read(later).HackFactor == 0 &&
                            !f.Enemies.ReadHackEffect(later).HasTimedEffect, "runtime release inside expiry notification clears other unexpired effects");
                    }
                    finally { subscription.UnRegister(); }
                }
                var report = JsonConvert.SerializeObject(new { state = "passed", checks, expectedWarnings }, Formatting.Indented);
                Directory.CreateDirectory(".utmp/hacking-loop");
                File.WriteAllText(".utmp/hacking-loop/foundation.json", report);
                return report;
            }
            catch (Exception error)
            {
                Directory.CreateDirectory(".utmp/hacking-loop");
                File.WriteAllText(".utmp/hacking-loop/foundation.json", JsonConvert.SerializeObject(
                    new { state = "failed", checks, error = error.ToString(), expectedWarnings }, Formatting.Indented));
                throw;
            }
            finally { Application.logMessageReceived -= log; }
        }

        private sealed class Fixture : IDisposable
        {
            internal readonly IArchitecture App;
            internal readonly Guid Context = Guid.NewGuid();
            internal readonly GamePauseSystem Pause;
            internal readonly GamePauseModel PauseModel;
            internal readonly GameplayClockSystem Clock;
            internal readonly GameplayClockModel ClockModel;
            internal readonly EnemySystem Enemies;
            internal int Frame;
            internal Fixture(bool focused = true)
            {
                App = TestArchitecture.Interface;
                Pause = App.GetSystem<GamePauseSystem>(); PauseModel = App.GetModel<GamePauseModel>();
                Clock = App.GetSystem<GameplayClockSystem>(); ClockModel = App.GetModel<GameplayClockModel>();
                Enemies = App.GetSystem<EnemySystem>();
                Pause.Begin(Context, focused, false, 0);
                Clock.Begin(Context);
            }
            internal void Step(float dt) { Clock.Advance(Context, ++Frame, dt); Enemies.TickHackEffects(Context); }
            public void Dispose() { App.Deinit(); }
        }
        public sealed class TestArchitecture : Architecture<TestArchitecture>
        {
            protected override void Init()
            {
                RegisterModel(new GamePauseModel()); RegisterModel(new GameplayClockModel()); RegisterModel(new EnemyModel());
                RegisterSystem(new GamePauseSystem()); RegisterSystem(new GameplayClockSystem()); RegisterSystem(new EnemySystem());
            }
        }
    }
}
