using System;
using System.Linq;
using System.Threading.Tasks;
using QFramework;
using TMPro;
using Unomata.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Unomata.EditorValidation
{
    public static partial class HackingRuntimeValidation
    {
        private static async Task EdgeIntegration()
        {
            _stage = "real input edge cases";
            await Configure(); await Open();
            string expected = Card(_hack.Options[1]);
            double time = InputState.currentTime;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Digit2), time - .002);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Digit1, Key.Digit2), time - .001);
            await Frames(2); Input(); await Frames(2);
            Check(_hack.ChainCount == 1 && Card(_hack.CurrentCard) == expected, "earlier timestamp wins independently of lower numeric key");
            var session = _hack.SessionId;
            Input(false); typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(_pose.Motor, 180f); await Frames(5);
            Check(_hack.IsActive && _hack.SessionId == session && _hack.CandidateId == Guid.Empty, "release aim and look away retain original live session");
            typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(_pose.Motor, 0f); Input(); await GameSeconds(.5f); await Tap(Key.F);
            await Configure(total: .35f); await Open();
            Input(true, false, Key.F); await GameSeconds(.4f);
            Check(!_hack.IsActive && _hack.Outcome.Kind == HackEndKind.TimeUp, "guarded held F cannot restart total-time expiry");
            Input(); await Frames(3);
            await Configure(); await Tap(Key.Escape, Key.F, Key.Digit1);
            Check(_pause.IsPaused && !_hack.IsActive, "same-event Esc outranks F start and selection");
            Input(true, false, Key.Escape); await Frames(8);
            // Tap released Esc, so this is one new press that resumes; holding it must not toggle again.
            Check(!_pause.IsPaused && !_hack.IsActive, "fresh Esc resumes once and its held state never repeats");
            Input(); await Frames(3);
            await Configure(5, "overflow"); await Open();
            foreach (var step in _factory.Fixture.Steps.Where(x => x.Kind == "select"))
                await Tap((Key)((int)Key.Digit1 + step.Index));
            Check(_hack.IsMaxReached && _hack.OverflowCount == 3 && _hack.IsActive, "real input reaches retained-overflow target-loss fixture");
            var enemy = _enemies.Single(x => x.Id == _hack.TargetId); Guid old = enemy.Id;
            enemy.enabled = false; await Frames(3);
            Check(!_hack.IsActive && _hack.Outcome.Kind == HackEndKind.TargetLost && !_hack.Outcome.Applied && _hack.OverflowCount == 3,
                "unregistering bound target preserves overflow and never applies H");
            Check(_host.Panel.GetComponentsInChildren<TMP_Text>().Any(x => x.text.Contains("NO TARGET EFFECT")), "target-loss UI explicitly reports no H applied");
            enemy.enabled = true; await Frames(3);
            Check(enemy.Id != old && enemy.Snapshot.HackFactor == 0, "re-registered target receives no old result");
            await Configure(); await Open();
            _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, true, Time.frameCount)); await Frames(3);
            MagicaCloth2.MagicaManager.UpdateMethod onResumeFrame = null;
            int resumedFrame = -1;
            float beforeYaw = _pose.Motor.OrbitYaw;
            long beforeShots = _app.GetModel<ShootingModel>().ShotCount;
            onResumeFrame = () =>
            {
                if (_pause.IsPaused || _pause.ResumePending || !_clock.IsFrameBlocked || _clock.Frame != Time.frameCount) return;
                resumedFrame = Time.frameCount;
                Input(true, true, Key.Digit1, Key.Space);
                InputSystem.QueueStateEvent(_mouse, new MouseState { delta = new Vector2(2, 0) }
                    .WithButton(MouseButton.Right).WithButton(MouseButton.Left));
                MagicaCloth2.MagicaManager.afterLateUpdateDelegate -= onResumeFrame;
            };
            MagicaCloth2.MagicaManager.afterLateUpdateDelegate += onResumeFrame;
            try
            {
                _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, false, Time.frameCount)); await Frames(4);
                Cases.Add(new { name = "first-eligible-resume-input", resumedFrame, observedFrame = Time.frameCount,
                    chain = _hack.ChainCount, pending = _pause.ResumePending, transition = _pause.TransitionFrame });
                Check(resumedFrame >= 0 && _hack.ChainCount == 1, "fresh numeric press on the first eligible frame after resume is accepted");
                Check(!_pose.Motor.IsGrounded && _pose.Motor.VerticalVelocity > 0, "fresh jump on first eligible resume frame is accepted");
                Check(Mathf.Abs(Mathf.DeltaAngle(beforeYaw, _pose.Motor.OrbitYaw)) > .0001f, "fresh mouse delta on first eligible resume frame is accepted");
                Check(_app.GetModel<ShootingModel>().ShotCount > beforeShots, "fresh fire on first eligible resume frame is accepted");
            }
            finally { MagicaCloth2.MagicaManager.afterLateUpdateDelegate -= onResumeFrame; Input(); }
            await Frames(3);
            // Check cooldown data without mutating it; managed pause must preserve the actual timer.
            Input(true, true); await Frames(2);
            _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, true, Time.frameCount)); await Frames(2);
            var shooting = _app.GetModel<ShootingModel>();
            double clock = Field<double>(shooting, "Clock"), next = Field<double>(shooting, "NextShotTime");
            Guid shotContext = shooting.Context; await Frames(12);
            Check(Field<double>(shooting, "Clock") == clock && Field<double>(shooting, "NextShotTime") == next && shooting.Context == shotContext,
                "actual shooting clock and next-shot deadline remain identical throughout managed pause");
            bool resumeDeadlinePreserved = false;
            MagicaCloth2.MagicaManager.UpdateMethod onCooldownResume = null;
            onCooldownResume = () =>
            {
                if (_pause.IsPaused || _pause.ResumePending || !_clock.IsFrameBlocked || _clock.Frame != Time.frameCount) return;
                resumeDeadlinePreserved = shooting.Context == shotContext && Field<double>(shooting, "Clock") == clock &&
                    Field<double>(shooting, "NextShotTime") == next;
                MagicaCloth2.MagicaManager.afterLateUpdateDelegate -= onCooldownResume;
            };
            MagicaCloth2.MagicaManager.afterLateUpdateDelegate += onCooldownResume;
            try
            {
                _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, false, Time.frameCount));
                Input(); await Frames(4);
                Check(resumeDeadlinePreserved, "zero-time resume frame preserves exact shooting clock and deadline");
                double now = Field<double>(shooting, "Clock"), due = Field<double>(shooting, "NextShotTime");
                double expectedRemaining = Math.Max(0, Math.Max(0, next - clock) - (now - clock));
                Check(shooting.Context == shotContext && now >= clock && now - clock < .2 &&
                    Math.Abs(Math.Max(0, due - now) - expectedRemaining) < .00001,
                    "remaining cooldown consumes only newly elapsed game time after resume");
            }
            finally { MagicaCloth2.MagicaManager.afterLateUpdateDelegate -= onCooldownResume; }
            await GameSeconds(1.5f);
        }
    }
}
