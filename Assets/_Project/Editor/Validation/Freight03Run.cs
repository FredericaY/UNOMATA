using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using QFramework;
using Unomata.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Unomata.EditorValidation
{
    // Dedicated temporary Play Mode run. Stop Play Mode after collecting the result.
    public static class Freight03Run
    {
        const string Output = ".utmp/freight03/captures/";
        public static string Status { get; private set; } = "idle";
        static bool _running;

        static T One<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<T>()).Single();

        static void Expect(bool condition, string why)
        {
            if (!condition) throw new InvalidOperationException(why);
        }

        static async Task Wait(float seconds)
        {
            double deadline = EditorApplication.timeSinceStartup + 12;
            double end = Time.unscaledTimeAsDouble + seconds;
            do
            {
                await Task.Delay(10);
                Expect(EditorApplication.isPlaying && EditorApplication.timeSinceStartup<deadline,"Play Mode stopped or stalled");
                EditorApplication.QueuePlayerLoopUpdate();
            } while (Time.unscaledTimeAsDouble<end);
        }

        static void Capture(Camera camera,string name)
        {
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(1920,1080,24,RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Default, Mathf.Max(1,QualitySettings.antiAliasing));
            var pixels = new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture = rt;
                camera.Render();
                RenderTexture.active = rt;
                pixels.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                pixels.Apply();
                File.WriteAllBytes(Output+name+".png",pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(pixels);
            }
        }

        public static string Start()
        {
            Expect(EditorApplication.isPlaying && !_running && SceneManager.GetActiveScene().path==Freight03Setup.Path,
                "Run in a fresh Freight03 Play session");
            Run();
            return Status;
        }

        static async void Run()
        {
            var pose = One<PlayerAimPresentation>();
            var pi = pose.GetComponent<PlayerInput>();
            var controller = pose.GetComponent<PlayerController>();
            var adapter = pose.GetComponent<SAInputAdapter>();
            var runtime = One<GameplayRuntimeController>();
            var actor = pose.GetComponent<CharacterController>();
            var link = One<HackingTargetLinkView>();
            var enemy = One<EnemyController>();
            var model = GameApp.Interface.GetModel<HackModel>();
            var originalDevices = pi.devices.ToArray();
            var originalScheme = pi.currentControlScheme;
            bool background = Application.runInBackground, auto = pi.neverAutoSwitchControlSchemes;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            void Send(bool aim, bool fire, params Key[] keys)
            {
                var state = new MouseState();
                if (aim) state = state.WithButton(MouseButton.Right);
                if (fire) state = state.WithButton(MouseButton.Left);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                InputSystem.QueueStateEvent(mouse, state);
            }
            void View(Vector3 point,float yaw)
            {
                actor.enabled=false;
                pose.transform.SetPositionAndRotation(point,Quaternion.Euler(0,yaw,0));
                actor.enabled=true;
                typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(pose.Motor,yaw);
                typeof(PlayerMotor).GetProperty("OrbitPitch").SetValue(pose.Motor,0f);
                Physics.SyncTransforms();
            }
            void Focus(bool value)
            {
                foreach(var c in new MonoBehaviour[]{runtime,controller,adapter,pose,pose.GetComponent<HackingController>(),
                    pose.GetComponent<ShootingController>(),pose.GetComponent<ShootingFeedbackView>()})
                    if(c) c.SendMessage("OnApplicationFocus",value,SendMessageOptions.DontRequireReceiver);
            }
            _running = true;
            Status = "running";
            try
            {
                Directory.CreateDirectory(Output);
                Application.runInBackground=true;
                controller.enabled=adapter.enabled=false;
                pi.DeactivateInput();
                pi.neverAutoSwitchControlSchemes=true;
                pi.SwitchCurrentControlScheme("KeyboardMouse",keyboard,mouse);
                pi.ActivateInput();
                controller.enabled=adapter.enabled=true;
                Focus(true);
                View(Vector3.zero,0);
                Send(false,false);
                await Wait(.8f);
                Capture(pose.RenderCamera,"Arrival");
                Send(true,false);
                await Wait(.8f);
                Capture(pose.RenderCamera,"Aim");
                Expect(model.CandidateId==enemy.Id && enemy.Id!=Guid.Empty,"No aim candidate");
                Send(true,false,Key.F);
                await Wait(.09f);
                Send(true,false);
                await Wait(.4f);
                Expect(model.IsActive && link.IsVisible && link.DisplayedTargetId==enemy.Id,"Missing target link");
                var session=model.SessionId;
                Send(true,false,Key.Digit1);
                await Wait(.1f);
                Send(true,false);
                await Wait(.38f);
                Capture(pose.RenderCamera,"Linked");
                Expect(model.IsActive && model.ChainCount==1 && link.IsVisible,"First choice failed");
                float hp=enemy.Snapshot.Hp;
                Send(true,true,Key.W);
                await Wait(.36f);
                Send(true,false);
                await Wait(.18f);
                Expect(enemy.Snapshot.Hp<hp && pose.transform.position.z>.05f,"Moving shot failed");
                float remaining=enemy.Snapshot.Hp;
                View(new Vector3(6.05f,0,4.15f),-47);
                await Wait(.72f);
                Expect(Physics.Linecast(pose.transform.position+Vector3.up*1.4f,
                    enemy.GetComponent<Collider>().bounds.center,out var obstruction,1) &&
                    obstruction.collider.name.StartsWith("RelayCabinet"),"Cabinet missing");
                Expect(model.IsActive && model.SessionId==session && model.TargetId==enemy.Id,"Lost target behind cover");
                Capture(pose.RenderCamera,"Cover");
                Send(true,true);
                await Wait(.3f);
                Send(false,false);
                await Wait(.2f);
                Expect(enemy.Snapshot.Hp==remaining,"Firing through cabinet");
                View(new Vector3(1,0,12.4f),0);
                Send(false,false,Key.W,Key.LeftShift);
                await Wait(1.35f);
                Send(false,false);
                await Wait(.15f);
                float z=pose.transform.position.z;
                Expect(z>15 && Mathf.Abs(pose.transform.position.y)<.2f,"Failed to traverse arch, z="+z);
                Status="passed | shots "+hp+" -> "+remaining+" | cover held | gate z="+z+" | captures "+Output;
            }
            catch(Exception e) { Status="failed | "+e; }
            finally
            {
                if(pi && EditorApplication.isPlaying)
                {
                    Send(false,false);
                    pi.DeactivateInput();
                    if(originalDevices.Length>0) pi.SwitchCurrentControlScheme(originalScheme,originalDevices);
                    pi.neverAutoSwitchControlSchemes=auto;
                    pi.ActivateInput();
                    Focus(Application.isFocused);
                }
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                Application.runInBackground=background;
                _running=false;
            }
        }
    }
}
