using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MagicaCloth2;
using QFramework;
using Unomata.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Unomata.EditorValidation
{
    public static partial class HackingRuntimeValidation
    {
        private static async Task PauseIntegration()
        {
            await Configure(total: 8); await Open();
            var target = _hack.TargetId; var session = _hack.SessionId;
            _app.SendCommand(new SetEnemyHackFactorCommand(target, .5f, 3, _clock.Context));
            var effects = _app.GetSystem<EnemySystem>();
            var shooting = _app.GetModel<ShootingModel>();
            var feedback = _pose.GetComponent<ShootingFeedbackView>();
            var audio = _pose.GetComponent<CombatAudioView>();
            var steps = SceneComponents<AudioBridge>().Single();
            var cloth = _pose.GetComponentInChildren<MagicaCloth>();
            var originalClothMode = cloth.SerializeData.updateMode;
            var probe = new GameObject("Temporary pause integration probes");
            var rigid = probe.AddComponent<Rigidbody>(); rigid.position = new Vector3(80, 50, 80); rigid.velocity = new Vector3(1, 2, 3);
            var source = probe.AddComponent<AudioSource>(); source.loop = true; source.volume = .02f;
            var clip = AudioClip.Create("Temporary pause probe", 48000, 1, 48000, false);
            var signal = new float[48000]; for (int i = 0; i < signal.Length; i++) signal[i] = Mathf.Sin(i * .05f) * .01f;
            clip.SetData(signal, 0); source.clip = clip; source.Play();
            var baked = new Mesh();
            Guid damageContext = Guid.NewGuid();
            var dyingEnemy = _enemies.First(e => e.Id != target);
            var deathView = dyingEnemy.GetComponent<EnemyPresentationView>();
            var deathAnimator = dyingEnemy.GetComponentInChildren<Animator>();
            try
            {
                if (_mode == "full-unscaled")
                {
                    cloth.SerializeData.updateMode = ClothUpdateMode.Unscaled;
                    cloth.SetParameterChange(); await Frames(3);
                    Check(cloth.IsValid() && cloth.SerializeData.updateMode == ClothUpdateMode.Unscaled,
                        "public cloth parameter update selects Unscaled simulation for pause verification");
                }
                effects.BeginShotContext(damageContext);
                var lethal = effects.ApplyDamage(dyingEnemy.Id, new ShotId(damageContext, 1), 100000, dyingEnemy.transform.position);
                Check(lethal.Killed && !effects.ApplyDamage(dyingEnemy.Id, new ShotId(damageContext, 1), 100000, dyingEnemy.transform.position).Accepted,
                    "death is committed once before pause");
                Input(true, true, Key.Space); await Frames(4);
                Input(true, true, Key.Escape); await Frames(2); Input(); await Frames(3);
                Check(_pause.IsPaused && (_pause.Reasons & PauseReason.Manual) != 0 && Time.timeScale == 0 && AudioListener.pause,
                    "real Esc pauses engine and audio before gameplay");
                Check(!_pose.Motor.IsGrounded && _pose.Motor.VerticalVelocity > 0, "airborne state survives pause");
                Check(cloth != null && cloth.IsValid() && MagicaManager.GetGlobalTimeScale() == 0, "active MagicaCloth uses frozen global time");
                Check(cloth.GetTimeScale() == 0 && cloth.Process.IsSkipWriting(), "per-cloth time and writing freeze both Normal and Unscaled modes");
                Check(_backgroundView.IsVisible && _backgroundView.CaptureTexture != null && !_backgroundView.NeedsCapture, "pause overlay captures rendered game including world UI");
                var particleSystems = SceneComponents<ParticleSystem>().Where(x => x.gameObject.activeInHierarchy).ToArray();
                var particleTimes = particleSystems.Select(x => x.time).ToArray();
                var meshes = _pose.GetComponentsInChildren<SkinnedMeshRenderer>();
                var vertices = meshes.Select(x => { x.BakeMesh(baked); return baked.vertices; }).ToArray();
                double clock = _clock.Time; float remaining = _hack.TimeRemaining;
                double effect = effects.ReadHackEffect(target).SecondsRemaining;
                Vector3 position = _pose.transform.position, camera = _pose.RenderCamera.transform.position, panel = _host.Panel.transform.position;
                Quaternion panelRotation = _host.Panel.transform.rotation;
                float velocity = _pose.Motor.VerticalVelocity;
                Vector3 bodyPosition = rigid.position, bodyVelocity = rigid.velocity;
                int samples = source.timeSamples, captures = _backgroundView.CaptureCount;
                float deathTime = deathAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                Check(deathView.State == EnemyPresentationState.Death, "enemy death animation is active before freeze");
                long shots = shooting.ShotCount; var shootingContext = shooting.Context;
                int activeEffects = feedback.ActiveEffectCount, footCount = steps.FootstepPlayCount, landCount = steps.LandPlayCount;
                double engineTime = Time.timeAsDouble, startWall = Time.realtimeSinceStartupAsDouble; int startFrame = Time.frameCount;
                SaveTexture(_backgroundView.CaptureTexture, "pause-background");
                ScreenCapture.CaptureScreenshot(Output + "/captures/pause-overlay-" + _fps + ".png");
                Focus(false); await Frames(2); Focus(true); await Frames(2);
                Check(_pause.Reasons == PauseReason.Manual, "focus roundtrip preserves existing manual pause");
                Suspend(true); await Frames(2); Suspend(false); await Frames(2);
                Check(_pause.Reasons == PauseReason.Manual, "system suspension roundtrip preserves manual pause");
                Input(true, true, Key.F, Key.Digit1, Key.Space);
                while (Time.realtimeSinceStartupAsDouble - startWall < 20) await Frames(2);
                Check(_clock.Time == clock && _hack.SessionId == session && _hack.TimeRemaining == remaining &&
                    effects.ReadHackEffect(target).SecondsRemaining == effect, "20 real seconds and background frames freeze 8s session and 3s effect");
                Check(_pose.transform.position == position && _pose.Motor.VerticalVelocity == velocity && _pose.RenderCamera.transform.position == camera,
                    "airborne player and camera remain frozen");
                Check(_host.Panel.transform.position == panel && _host.Panel.transform.rotation == panelRotation, "world panel inertia remains frozen");
                Check(rigid.position == bodyPosition && rigid.velocity == bodyVelocity && Time.timeAsDouble == engineTime,
                    "physics and scaled engine time remain frozen");
                Check(source.timeSamples == samples && source.clip == clip, "audio sample position freezes without replacing voice");
                Check(shooting.Context == shootingContext && shooting.ShotCount == shots && feedback.ActiveEffectCount == activeEffects,
                    "shooting context and effect tails are retained without extra shots");
                Check(steps.FootstepPlayCount == footCount && steps.LandPlayCount == landCount, "pause creates no false footstep or landing");
                for (int i = 0; i < particleSystems.Length; i++) Check(particleSystems[i].time == particleTimes[i], "particle simulation frozen " + i);
                float maxVertexDrift = 0;
                for (int i = 0; i < meshes.Length; i++)
                {
                    meshes[i].BakeMesh(baked); var current = baked.vertices;
                    for (int j = 0; j < current.Length; j++) maxVertexDrift = Mathf.Max(maxVertexDrift, Vector3.Distance(current[j], vertices[i][j]));
                }
                Check(maxVertexDrift < .0001f, "rendered character and cloth vertices stay fixed: " + maxVertexDrift);
                Check(_backgroundView.CaptureCount == captures, "pause overlay never recursively captures itself");
                Check(deathView.State == EnemyPresentationState.Death && deathAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime == deathTime,
                    "death animation and hide deadline freeze together");
                Cases.Add(new { name = "20-second-pause", wallSeconds = Time.realtimeSinceStartupAsDouble - startWall,
                    frames = Time.frameCount - startFrame, sessionRemaining = remaining, effectRemaining = effect, audioSample = samples,
                    particles = particleSystems.Length, activeEffects, maxVertexDrift, clothMode = cloth.SerializeData.updateMode.ToString() });
                Input(true, true, Key.F, Key.Digit1, Key.Space, Key.Escape); await Frames(2);
                Input(true, true, Key.F, Key.Digit1, Key.Space); await Frames(2);
                Check(!_pause.IsPaused && _hack.SessionId == session && _hack.IsActive && _hack.ChainCount == 0,
                    "Esc resumes same session and held inputs cannot surrender or select");
                Check(_hack.TimeRemaining > remaining - .2f && effects.ReadHackEffect(target).SecondsRemaining > effect - .2,
                    "resume consumes no paused wall time");
                Check(shooting.ShotCount == shots, "held fire must release before firing after resume");
                Check(Time.timeScale == 1 && !AudioListener.pause && MagicaManager.GetGlobalTimeScale() == 1, "normal engine values restore");
                Input(); await Frames(3); Input(true, true, Key.Digit1); await Frames(3); Input(); await Frames(2);
                Check(_hack.ChainCount == 1 && shooting.ShotCount > shots, "fresh number and fire work after release");
                Check(source.timeSamples != samples && rigid.position != bodyPosition, "audio and physics continue after pause");
                // Simulated focus-only transition is separate from final physical window-switch acceptance.
                Focus(false); await Frames(3); double frozen = _clock.Time; await Frames(6);
                Check(_pause.Reasons == PauseReason.FocusLost && _clock.Time == frozen, "focus-only loss freezes background gameplay");
                Focus(true); Input(); await Frames(5);
                Check(!_pause.IsPaused && _hack.SessionId == session, "focus-only return continues the same session");
                await Tap(Key.F); await GameSeconds(4.2f);
                Check(feedback.ActiveEffectCount == 0 && audio.PlayingCount == 0, "retained combat effect and audio tails finish after resume");
                Check(deathView.State == EnemyPresentationState.Hidden, "death resumes and hides after its animation completes");
            }
            finally
            {
                cloth.SerializeData.updateMode = originalClothMode; cloth.SetParameterChange();
                effects.ReleaseShotContext(damageContext);
                dyingEnemy.enabled = false; dyingEnemy.enabled = true;
                Object.Destroy(probe); Object.Destroy(clip); Object.Destroy(baked);
            }
        }
        private static async Task EffectIntegration()
        {
            var effects = _app.GetSystem<EnemySystem>();
            var target = _hack.Outcome.TargetId;
            EnemyDamageResult last = default;
            var subscription = _app.RegisterEvent<EnemyDamagedEvent>(e => last = e.Result);
            try
            {
                Input(true, true); await Frames(2); Input(); await Frames(2);
                Check(last.Accepted && last.EnemyId == target && Mathf.Abs(last.HackFactor - 1.2f) < .0001f &&
                    Mathf.Abs(last.ResolvedDamage - last.RawDamage * 1.2f) < .0001f, "real shot after 10/12/15 result uses H1.2 damage multiplier");
                var effect = effects.ReadHackEffect(target);
                Check(effect.HasTimedEffect && effect.SecondsRemaining > 9 && effect.SecondsRemaining <= 10, "result installs actual ten-second H duration");
                await GameSeconds((float)effect.SecondsRemaining + .05f);
                Check(effects.ReadHackEffect(target).Factor == 0 && !effects.ReadHackEffect(target).HasTimedEffect, "actual ten-second effect expires while no session is active");
                last = default; Input(true, true); await Frames(2); Input(); await Frames(2);
                Check(last.Accepted && last.HackFactor == 0 && Mathf.Abs(last.ResolvedDamage - last.RawDamage * (1 - last.BaseDamageReduction)) < .0001f,
                    "shot after H expiry restores original reduction formula");
                var other = _enemies.First(e => e.Id != target).Id;
                _app.SendCommand(new SetEnemyHackFactorCommand(target, .8f, .3f, _clock.Context));
                await GameSeconds(.15f); long before = effects.ReadHackEffect(target).Revision;
                _app.SendCommand(new SetEnemyHackFactorCommand(target, .8f, .6f, _clock.Context));
                _app.SendCommand(new SetEnemyHackFactorCommand(other, .6f, .3f, _clock.Context));
                await GameSeconds(.35f);
                Check(effects.ReadHackEffect(target).Revision > before && effects.ReadHackEffect(target).Factor == .8f && effects.ReadHackEffect(other).Factor == 0,
                    "real clock keeps renewed same-value effect while second target expires independently");
                _app.SendCommand(new SetEnemyHackFactorCommand(target, .2f, 1, _clock.Context));
                Check(effects.ReadHackEffect(target).Factor == .2f, "lower result overwrites in active scene");
                _app.SendCommand(new SetEnemyHackFactorCommand(target, 0, 1, _clock.Context));
                Check(effects.ReadHackEffect(target).Factor == 0 && !effects.ReadHackEffect(target).HasTimedEffect, "zero result clears effect in active scene");
            }
            finally { subscription.UnRegister(); }
        }
        private static async Task Lifecycle()
        {
            await Configure(); await Open();
            var session = _hack.SessionId; int round = _hack.RoundRevision;
            _host.Panel.enabled = false; await Tap(Key.Digit1);
            Check(_hack.IsActive && _hack.SessionId == session && _hack.RoundRevision == round && _hack.PresentedSession == Guid.Empty,
                "hidden view preserves host but rejects unpresented choice");
            _host.Panel.enabled = true; await Frames(3); await Tap(Key.Digit1);
            Check(_hack.SessionId == session && _hack.ChainCount == 1, "view reopening projects current session and accepts fresh input");
            var target = _hack.TargetId;
            _app.SendCommand(new SetEnemyHackFactorCommand(target, .5f, .3f, _clock.Context));
            _host.enabled = false; await GameSeconds(.4f);
            Check(!_hack.IsActive && _app.GetSystem<EnemySystem>().ReadHackEffect(target).Factor == 0, "host disabled while independent effect expires");
            _host.enabled = true; await Frames(4);
            for (int i = 0; i < 3; i++)
            {
                await Open(); var old = _hack.SessionId;
                _host.enabled = false; await Frames(2); _host.enabled = true; await Frames(3);
                Check(!_hack.IsActive && _hack.Outcome.SessionId == Guid.Empty && _hack.SessionId != old, "host enable cycle clears old result " + i);
                _backgroundView.enabled = false; await Frames(2); _backgroundView.enabled = true; await Frames(2);
                Check(_backgroundView.CaptureTexture == null, "background disable releases capture " + i);
            }
            Time.timeScale = .6f; AudioListener.pause = true; MagicaManager.SetGlobalTimeScale(.4f);
            var cloth = _pose.GetComponentInChildren<MagicaCloth>();
            float originalLocalScale = cloth.GetTimeScale(); bool originalSkipWriting = cloth.Process.IsSkipWriting();
            cloth.SetTimeScale(.3f); cloth.SetSkipWriting(true);
            _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, true, Time.frameCount));
            await Frames(3); Check(Time.timeScale == 0 && MagicaManager.GetGlobalTimeScale() == 0, "pause takes ownership of nondefault engine settings");
            Guid oldContext = _runtime.Context; _runtime.enabled = false;
            Check(Mathf.Approximately(Time.timeScale, .6f) && AudioListener.pause && Mathf.Approximately(MagicaManager.GetGlobalTimeScale(), .4f),
                "disabling paused runtime restores exact nondefault time/audio/cloth values");
            Check(Mathf.Approximately(cloth.GetTimeScale(), .3f) && cloth.Process.IsSkipWriting(), "pause lease restores prior local cloth scale and write-disabled flag");
            Check(_clock.Context == Guid.Empty && !_hack.IsActive, "runtime cleanup revokes old context and session");
            Time.timeScale = 1; AudioListener.pause = false; MagicaManager.SetGlobalTimeScale(1);
            cloth.SetTimeScale(originalLocalScale); cloth.SetSkipWriting(originalSkipWriting);
            _runtime.enabled = true; Suspend(false); Focus(true); Input(); await Frames(5);
            Check(_runtime.Context != Guid.Empty && _runtime.Context != oldContext && !_pause.IsPaused && !_hack.IsActive,
                "fresh runtime owns independent context without old result");
        }
        private static void SaveTexture(RenderTexture source, string name)
        {
            var previous = RenderTexture.active; var texture = new Texture2D(source.width, source.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = source; texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0); texture.Apply();
                File.WriteAllBytes(Output + "/captures/" + name + "-" + _fps + ".png", texture.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; Object.Destroy(texture); }
        }
    }
}
