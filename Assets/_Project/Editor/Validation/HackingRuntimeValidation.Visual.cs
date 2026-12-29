using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using QFramework;
using Unomata.Gameplay;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Unomata.EditorValidation
{
    public static partial class HackingRuntimeValidation
    {
        private static async Task VisualIntegration()
        {
            _stage = "visual trajectories";
            await Configure(5, total: 240); await Open();
            var panel = _host.Panel; var camera = _pose.RenderCamera; var rect = (RectTransform)panel.transform;
            var originalTarget = camera.targetTexture; var initialPosition = camera.transform.position;
            var originalRotation = camera.transform.rotation; var originalAspect = camera.aspect;
            int quality = QualitySettings.GetQualityLevel(); RenderTexture target = null;
            var corners = new Vector3[4];
            float maxLag = 0, minX = 1, maxX = 0, minY = 1, maxY = 0;
            var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube); blocker.name = "Temporary foreground occlusion probe";
            blocker.GetComponent<Collider>().enabled = false;
            var cpu = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 256);
            var allocations = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 256);
            FrameTimingManager.CaptureFrameTimings();
            try
            {
                Check(panel.transform.parent == null && !panel.GetComponentsInChildren<Graphic>(true).Any(g => g.raycastTarget) &&
                    panel.GetComponentsInChildren<Collider>(true).Length == 0, "panel is independent of body bones and cannot block input or physics");
                foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1280, 800), new Vector2Int(1680, 720), new Vector2Int(800, 900) })
                {
                    if (target != null) { camera.targetTexture = originalTarget; target.Release(); Object.Destroy(target); }
                    target = new RenderTexture(size.x, size.y, 24); target.Create(); camera.targetTexture = target;
                    camera.ResetAspect();
                    await Frames(4);
                    Check(Mathf.Approximately(camera.aspect, (float)size.x / size.y), "camera projection matches requested aspect " + size);
                    float aspectMin = 1, aspectMax = 0;
                    for (int i = 0; i < 30; i++)
                    {
                        float angle = i < 10 ? 178 + i * .4f : i < 20 ? -178 - (i - 10) * 18 : 0;
                        typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(_pose.Motor, angle);
                        typeof(PlayerMotor).GetProperty("OrbitPitch").SetValue(_pose.Motor, Mathf.Sin(i * .4f) * 30);
                        Input(true, false, i < 20 ? Key.W : Key.None); await Frames(2);
                        rect.GetWorldCorners(corners);
                        foreach (var corner in corners)
                        {
                            var point = camera.WorldToViewportPoint(corner);
                            minX = Mathf.Min(minX, point.x); maxX = Mathf.Max(maxX, point.x);
                            minY = Mathf.Min(minY, point.y); maxY = Mathf.Max(maxY, point.y);
                            aspectMin = Mathf.Min(aspectMin, point.x); aspectMax = Mathf.Max(aspectMax, point.x);
                            Check(point.z > 0 && point.x >= .529f && point.x <= .986f && point.y >= .049f && point.y <= .951f,
                                "viewport safe at " + size.x + "x" + size.y + " step " + i);
                        }
                        maxLag = Mathf.Max(maxLag, panel.LagDegrees);
                        Check(panel.LagDegrees <= 4.01f, "angular lag bounded on fast yaw/pitch step " + i);
                    }
                    Input();
                    typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(_pose.Motor, 0f);
                    typeof(PlayerMotor).GetProperty("OrbitPitch").SetValue(_pose.Motor, 0f);
                    await Frames(12);
                    // Force an opaque surface immediately in front of the panel while preserving its own material.
                    blocker.transform.SetPositionAndRotation(camera.transform.position + camera.transform.forward, camera.transform.rotation);
                    blocker.transform.localScale = new Vector3(10, 10, .05f); await Frames(2);
                    SaveTexture(target, "foreground-" + size.x + "x" + size.y);
                    blocker.SetActive(false);
                    Check(panel.IsVisible && _hack.IsActive && _hack.Options.Count == 5, "all five options survive opaque geometry " + size);
                    await Frames(2);
                    SaveTexture(target, "aspect-" + size.x + "x" + size.y);
                    Cases.Add(new { name = "aspect", width = size.x, height = size.y, minX = aspectMin, maxX = aspectMax });
                    blocker.SetActive(true);
                }
                blocker.SetActive(false); Input();
                // Capture both directions of the dead zone with a fixed camera, away from bone animation.
                var initialPanelRotation = panel.transform.rotation;
                var poseMethod = typeof(HackingPanelView).GetMethod("UpdatePose", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                camera.transform.rotation = Quaternion.Euler(0, 0, 0);
                for (int i = 0; i < 90; i++) poseMethod.Invoke(panel, new object[] { 1f / _fps });
                var settled = panel.transform.rotation;
                camera.transform.rotation = Quaternion.Euler(0, .1f, 0); poseMethod.Invoke(panel, new object[] { 1f / _fps });
                Check(Quaternion.Angle(settled, panel.transform.rotation) < .1f, "sub-deadzone camera movement does not immediately rigidly follow");
                camera.transform.rotation = originalRotation;
                await Frames(4);
                // Renderer changes and camera sizes must replace exactly one owned capture texture.
                foreach (int level in new[] { 0, 1, 2 })
                {
                    QualitySettings.SetQualityLevel(level, true); await Frames(4);
                    _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, true, Time.frameCount)); await Frames(4);
                    Check(_backgroundView.IsVisible && !_backgroundView.NeedsCapture && _backgroundView.CaptureTexture.width == target.width / 4,
                        "quality " + level + " captures current render target dimensions");
                    SaveTexture(_backgroundView.CaptureTexture, "blur-quality-" + level);
                    var old = _backgroundView.CaptureTexture;
                    camera.targetTexture = originalTarget; target.Release(); Object.Destroy(target);
                    target = new RenderTexture(1280 + level * 80, 720, 24); target.Create(); camera.targetTexture = target; await Frames(4);
                    Check(_backgroundView.CaptureTexture != old && _backgroundView.CaptureTexture.width == target.width / 4 && !_backgroundView.NeedsCapture,
                        "paused resizing captures a new bounded texture " + level);
                    Check(Resources.FindObjectsOfTypeAll<RenderTexture>().Count(x => x.name == "UNOMATA paused background") == 1,
                        "only one owned pause texture survives resize " + level);
                    _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, false, Time.frameCount)); await Frames(4);
                }
                QualitySettings.SetQualityLevel(quality, true);
                camera.targetTexture = originalTarget; target.Release(); Object.Destroy(target); target = null;
                await Frames(8);
                // Measure an undisturbed active HUD interval, then the same scene with the View disabled.
                foreach (bool shown in new[] { true, false })
                {
                    panel.enabled = shown; await Frames(8);
                    int start = Time.frameCount; double wall = Time.realtimeSinceStartupAsDouble;
                    long cpuTotal = 0, allocTotal = 0; int samples = 0;
                    while (Time.realtimeSinceStartupAsDouble - wall < 3)
                    { await Frames(1); cpuTotal += cpu.LastValue; allocTotal += allocations.LastValue; samples++; }
                    var timing = new FrameTiming[1]; uint available = FrameTimingManager.GetLatestTimings(1, timing);
                    Cases.Add(new { name = "performance", hudVisible = shown, targetFps = _fps,
                        actualFps = (Time.frameCount - start) / (Time.realtimeSinceStartupAsDouble - wall), samples,
                        cpuRecorderValid = cpu.Valid, cpuMeanMilliseconds = samples > 0 ? cpuTotal / (double)samples / 1e6 : 0,
                        allocationRecorderValid = allocations.Valid, meanAllocatedBytes = samples > 0 ? allocTotal / (double)samples : 0,
                        gpuTimingAvailable = available > 0 && timing[0].gpuFrameTime > 0, gpuMilliseconds = available > 0 ? timing[0].gpuFrameTime : 0 });
                }
                panel.enabled = true;
                Cases.Add(new { name = "pose-bounds", maxLag, minX, maxX, minY, maxY });
            }
            finally
            {
                cpu.Dispose(); allocations.Dispose();
                panel.enabled = true; camera.targetTexture = originalTarget;
                // Assigning aspect unconditionally locks the next run to the previous Game view.
                camera.ResetAspect();
                if (!Mathf.Approximately(camera.aspect, originalAspect)) camera.aspect = originalAspect;
                camera.transform.SetPositionAndRotation(initialPosition, originalRotation);
                if (target != null) { target.Release(); Object.Destroy(target); }
                Object.Destroy(blocker); QualitySettings.SetQualityLevel(quality, true);
                _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, false, Time.frameCount));
            }
        }
    }
}
