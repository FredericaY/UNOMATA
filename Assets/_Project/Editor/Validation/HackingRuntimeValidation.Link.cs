using System;
using System.Linq;
using System.Threading.Tasks;
using QFramework;
using Unomata.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Unomata.EditorValidation
{
    public static partial class HackingRuntimeValidation
    {
        private static async Task TargetLinkIntegration()
        {
            _stage = "target link";
            var view = _host.Panel.GetComponent<HackingTargetLinkView>();
            Check(view != null && view.IsConfigured, "target link scene references are valid");
            var lines = view.GetComponentsInChildren<LineRenderer>(true);
            var materialIds = lines.Select(x => x.sharedMaterial.GetInstanceID()).ToArray();
            Check(lines.Length == 2 && view.GetComponentsInChildren<Collider>(true).Length == 0, "two bounded renderers and no collision/input blocker");
            await Configure(total: 60);
            Check(!view.IsVisible, "candidate hint alone shows no active connection");
            await Open();
            var enemy = _enemies.Single(x => x.Id == _hack.TargetId);
            var body = enemy.GetComponent<Collider>();
            Vector3 position = enemy.transform.position;
            Guid target = enemy.Id, session = _hack.SessionId;
            GameObject wall = null; Guid damageContext = Guid.NewGuid();
            EnemyController other = null; Vector3 otherPosition = default;
            try
            {
                Check(view.IsVisible && view.DisplayedTargetId == target, "F creates the line for the authoritative active target");
                Check(Vector3.Distance(view.TargetEndpoint, body.bounds.center) < .0001f, "source endpoint is on enemy body");
                Check(_host.Panel.TryGetLinkAnchor(out var endpoint) && Vector3.Distance(endpoint, view.PanelEndpoint) < .0001f,
                    "panel endpoint uses actual floated panel edge");
                CaptureCamera("target-link");
                enemy.transform.position += Vector3.right * 1.5f; Physics.SyncTransforms(); await Frames(3);
                Check(view.DisplayedTargetId == target && Vector3.Distance(view.TargetEndpoint, body.bounds.center) < .0001f,
                    "moving enemy updates live endpoint without rebinding session");
                Input(false); typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(_pose.Motor, 12f); await Frames(5);
                Check(_hack.SessionId == session && view.DisplayedTargetId == target, "release aim and turn away keep original target line");
                Check(_host.Panel.TryGetLinkAnchor(out endpoint) && Vector3.Distance(endpoint, view.PanelEndpoint) < .0001f,
                    "camera lag is shared by the panel endpoint");
                CaptureCamera("target-link-turn");
                var beforeTarget = view.TargetEndpoint; var beforePanel = view.PanelEndpoint;
                _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, true, Time.frameCount)); await Frames(4);
                Check(view.IsVisible && view.TargetEndpoint == beforeTarget && view.PanelEndpoint == beforePanel,
                    "pause freezes both visible endpoints");
                Check(_backgroundView.IsVisible && !_backgroundView.NeedsCapture, "paused scene capture includes world line");
                SaveTexture(_backgroundView.CaptureTexture, "target-link-blurred");
                _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, false, Time.frameCount)); await Frames(4);
                typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(_pose.Motor, 180f); await Frames(5);
                Check(!view.IsVisible && _hack.IsActive, "target behind camera hides line without ending the session");
                typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(_pose.Motor, 0f); Input(); await GameSeconds(.5f);
                Check(view.IsVisible && view.DisplayedTargetId == target, "line returns for same target when facing forward");
                wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name = "Temporary target-link occlusion";
                var camera = _pose.RenderCamera;
                wall.transform.SetPositionAndRotation(camera.transform.position + camera.transform.forward, camera.transform.rotation);
                wall.transform.localScale = new Vector3(10, 10, .05f); wall.GetComponent<Collider>().enabled = false;
                await Frames(2); CaptureCamera("target-link-foreground");
                Check(view.IsVisible && lines.All(x => x.sharedMaterial.shader.name == "UNOMATA/UI/HologramPanel"), "shared foreground material keeps link visible through scenery");
                wall.SetActive(false);
                var previousTarget = camera.targetTexture;
                foreach (var size in new[] { new Vector2Int(800, 900), new Vector2Int(1680, 720) })
                {
                    var texture = new RenderTexture(size.x, size.y, 24);
                    try
                    {
                        texture.Create(); camera.targetTexture = texture; await Frames(4);
                        Check(Mathf.Approximately(camera.aspect, (float)size.x / size.y), "link capture has correct aspect " + size);
                        Check(view.IsVisible && _host.Panel.TryGetLinkAnchor(out endpoint) && Vector3.Distance(endpoint, view.PanelEndpoint) < .0001f,
                            "target connection remains aligned at " + size);
                        SaveTexture(texture, "target-link-" + size.x + "x" + size.y);
                    }
                    finally { camera.targetTexture = previousTarget; texture.Release(); Object.Destroy(texture); }
                }
                await Frames(3);
                for (int i = 0; i < 3; i++)
                {
                    view.enabled = false; Check(!view.IsVisible, "link disable hides renderers " + i);
                    view.enabled = true; await Frames(2);
                    Check(view.IsVisible && _hack.SessionId == session, "link enable reads current session " + i);
                }
                _host.Panel.enabled = false; await Frames(2); Check(!view.IsVisible && _hack.IsActive, "hidden panel hides link but preserves host");
                _host.Panel.enabled = true; await Frames(3); Check(view.IsVisible, "panel recovery restores the line");
                enemy.enabled = false; await Frames(2);
                Check(!view.IsVisible && _hack.Outcome.Kind == HackEndKind.TargetLost, "unregister removes line in the same lifecycle");
                enemy.enabled = true; await Frames(2);
                Check(enemy.Id != target && !view.IsVisible, "new enemy identity never inherits old line");
                enemy.transform.position = position; Physics.SyncTransforms(); await Frames(3);
                await Configure(total: 60); await Open();
                Check(view.DisplayedTargetId == _hack.TargetId, "new session creates only its own target connection");
                var active = _enemies.Single(x => x.Id == _hack.TargetId);
                var enemies = _app.GetSystem<EnemySystem>(); enemies.BeginShotContext(damageContext);
                enemies.ApplyDamage(active.Id, new ShotId(damageContext, 1), 100000, active.transform.position); await Frames(2);
                Check(!view.IsVisible && !_hack.IsActive, "target death immediately removes line");
                active.enabled = false; active.enabled = true; await Frames(3);
                await Configure(total: 60); await Open(); await GameSeconds(.3f); await Tap(Key.F);
                Check(!view.IsVisible && _hack.Outcome.Kind == HackEndKind.PlayerSurrender, "normal ending hides line during result summary");
                other = _enemies.First(x => x != enemy); otherPosition = other.transform.position;
                enemy.transform.position = position + Vector3.right * 10; other.transform.position = position;
                Physics.SyncTransforms(); await Frames(3); await Configure(total: 60); await Open();
                Check(_hack.TargetId == other.Id && view.DisplayedTargetId == other.Id &&
                    Vector3.Distance(view.TargetEndpoint, other.GetComponent<Collider>().bounds.center) < .0001f,
                    "hacking a different enemy routes line to that body only");
                Check(view.GetComponentsInChildren<LineRenderer>(true).Length == 2 &&
                    lines.Select((x, i) => x.sharedMaterial.GetInstanceID() == materialIds[i]).All(x => x),
                    "repeated lifecycle creates no renderer or material instances");
            }
            finally
            {
                _app.GetSystem<EnemySystem>().ReleaseShotContext(damageContext);
                _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, false, Time.frameCount));
                if (wall != null) Object.Destroy(wall);
                if (enemy != null) { enemy.transform.position = position; enemy.enabled = true; }
                if (other != null) other.transform.position = otherPosition;
                view.enabled = _host.Panel.enabled = true;
                typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(_pose.Motor, 0f); Input();
            }
        }
    }
}
