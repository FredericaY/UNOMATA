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
    public static class DefenderRoundRun
    {
        const string Output = ".utmp/defender/captures/";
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

        public static string Start() => Start(false);
        public static string StartCover() => Start(true);

        static string Start(bool cover)
        {
            Expect(EditorApplication.isPlaying && !_running && SceneManager.GetActiveScene().path==DefenderRoundSetup.Path,
                "Run in a fresh DefenderRound Play session");
            Run(cover);
            return Status;
        }

        static async void Run(bool cover)
        {
            var pose = One<PlayerAimPresentation>();
            var pi = pose.GetComponent<PlayerInput>();
            var controller = pose.GetComponent<PlayerController>();
            var adapter = pose.GetComponent<SAInputAdapter>();
            var runtime = One<GameplayRuntimeController>();
            var actor = pose.GetComponent<CharacterController>();
            var link = One<HackingTargetLinkView>();
            var enemy = One<EnemyController>();
            using var gait = new DefenderGaitCheck(enemy, One<CombatRoundController>());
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
                var app = GameApp.Interface;
                var round = app.GetModel<CombatRoundModel>();
                var hp = app.GetModel<PlayerModel>().HP;
                var clock = app.GetModel<GameplayClockModel>();
                string Detail() => $"{round.State} {round.Phase} t={round.Remaining:F2} shots={round.Shots} HP={hp.Value} enemy={enemy.Snapshot.Hp} pos={enemy.transform.position} hero={actor.transform.position} pause={runtime.IsPaused}";
                async Task Until(Func<bool> ready, string step, double timeout = 9)
                {
                    Status = step + " | " + Detail();
                    var deadline = EditorApplication.timeSinceStartup + timeout;
                    while (!ready())
                    {
                        await Wait(.02f);
                        Expect(EditorApplication.timeSinceStartup < deadline, step + " | " + Detail());
                    }
                }
                async Task Tap(Key key, bool aim = true)
                {
                    Send(aim, false, key);
                    await Wait(.09f);
                    Send(aim, false);
                    await Wait(.12f);
                }
                async Task Retry()
                {
                    var prior = round.Id;
                    var oldEnemy = enemy.Id;
                    var oldShot = round.Shots;
                    Send(false, false);
                    await Wait(.25f);
                    await Tap(Key.R, false);
                    await Until(() => round.Id != prior && round.State == RoundState.Playing, "retry");
                    Expect(enemy.Id != oldEnemy && enemy.Snapshot.IsAlive && enemy.Snapshot.Hp == enemy.Snapshot.MaxHp &&
                        enemy.Snapshot.HackFactor == 0 && hp.Value == 100 && !model.IsActive && model.SessionId == Guid.Empty &&
                        round.Shots == 0 && actor.transform.position.magnitude < .15f, "dirty restart " + Detail());
                    app.SendCommand(new DamagePlayerCommand());
                    Replay(prior, oldEnemy, oldShot);
                    Expect(hp.Value == 100 && !pose.PlayingDefeat && pose.IsInitialized, "stale shot or pose");
                }
                void Replay(Guid id, Guid source, int shot)
                {
                    var cmd = (DamagePlayerCommand)Activator.CreateInstance(typeof(DamagePlayerCommand),
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null,
                        new object[] { id, source, shot, true, Vector3.zero }, null);
                    app.SendCommand(cmd);
                }

                // Editor 可能在接入测试键盘前已经推进，先验证坠场并从 R 后的新局计数。
                await Until(() => round.State != RoundState.Inactive && !runtime.IsPaused, "begin");
                if (round.State != RoundState.Playing) await Retry();
                View(new Vector3(-10,-4,0), 0);
                await Until(() => round.State == RoundState.Lost, "fall", 2);
                float fallen = actor.transform.position.y;
                await Wait(.3f);
                Expect(hp.Value == 0 && actor.transform.position.y == fallen, "fall continued after death");
                await Retry();
                if (cover)
                {
                    // 首次巡移朝向右墙。绕开后不可随下一帧重新向墙内横移。
                    enemy.transform.position = new Vector3(6.35f, 0, 1.4f);
                    View(new Vector3(6.35f, 0, -6.2f), 0);
                    await Wait(.95f);
                    float away = 6.35f - enemy.transform.position.x;
                    Expect(away > .4f && round.Visible, "wall oscillation " + Detail());
                    await Until(() => round.Phase == DefenderPhase.Track, "corner setup");
                    Status = "open side of cabinet";
                    string left = await CheckCorner(enemy.transform, actor, round, clock, View, 1);
                    View(new Vector3(-10,-4,0), 0);
                    await Until(() => round.State == RoundState.Lost, "reset corner");
                    await Retry();
                    await Until(() => round.Phase == DefenderPhase.Track, "second corner setup");
                    Status = "wall side of cabinet";
                    string right = await CheckCorner(enemy.transform, actor, round, clock, View, -1);
                    Status = $"passed | away from wall {away:F2}m | open {left} | wall {right}";
                    return;
                }
                Send(true,false);
                await Until(() => model.CandidateId == enemy.Id, "acquire");
                await Tap(Key.F);
                await Until(() => model.IsActive && link.IsVisible, "link");
                await Tap(Key.Digit1);
                await Until(() => model.ChainCount == 1, "card");
                var session = model.SessionId;
                var first = round.Id;
                await Until(() => round.Phase == DefenderPhase.Track, "track");
                CaptureFeet(enemy.transform, "Plant");
                Capture(pose.RenderCamera,"Track");
                await Until(() => round.Phase == DefenderPhase.Lock, "lock");
                Capture(pose.RenderCamera,"Lock");
                await Tap(Key.Escape);
                Expect(runtime.IsPaused, "pause failed");
                float frozen = round.Remaining;
                double pausedAt = clock.Time;
                await Tap(Key.R);
                await Wait(.9f);
                Expect(round.Id == first && clock.Time == pausedAt && round.Remaining == frozen && hp.Value == 100, "pause leaked");
                await Tap(Key.Escape);
                await Until(() => round.Shots == 1, "first hit");
                Expect(hp.Value == 80 && model.SessionId == session && model.IsActive, "hit broke link " + Detail());
                Replay(round.Id, enemy.Id, round.Shots);
                Expect(hp.Value == 80, "double hit");
                Capture(pose.RenderCamera,"Hit");
                await Tap(Key.R);
                Expect(round.Id == first, "live retry");
                await Until(() => gait.SideStep, "lateral stride");
                CaptureFeet(enemy.transform, "Walk");
                await Until(() => round.Phase == DefenderPhase.Lock, "second lock");
                Vector3 locked = round.Direction;
                Send(true,false,Key.D);
                await Until(() => round.Shots == 2, "strafe");
                Send(true,false);
                Expect(round.Direction == locked && hp.Value == 80 && actor.transform.position.x > .3f,
                    "strafe did not dodge " + Detail());
                Capture(pose.RenderCamera,"Dodge");

                // 在锁定前进入高柜阴影，验证角色不动时能否被重新发现。
                View(Vector3.zero, 0);
                await Until(() => round.Phase == DefenderPhase.Track, "reacquire");
                Vector3 before = enemy.transform.position;
                View(new Vector3(6.05f,0,4.15f),-47);
                await Until(() => round.Phase == DefenderPhase.Search, "cover", 1.2);
                await Until(() => Vector3.Distance(before, enemy.transform.position) > .45f, "flank");
                Capture(pose.RenderCamera, "Cover");
                Expect(model.IsActive && model.SessionId == session && round.Shots == 2 && hp.Value == 80, "cover broke hack or shot");
                await Until(() => round.Phase == DefenderPhase.Track, "reopen line", 10);
                float moved = Vector3.Distance(before, enemy.transform.position);
                Expect(moved > .45f && round.Remaining > .62f, "no new wind-up");
                await Until(() => hp.Value <= 60, "hit after flank");
                Send(false, false);
                View(Vector3.zero, 0);
                await Until(() => round.State == RoundState.Lost, "death", 36);
                await Wait(1.9f);
                Expect(hp.Value == 0 && !model.IsActive && !controller.enabled && pose.PlayingDefeat, "loss controls");
                Expect(!One<EnemyStatusView>().IsVisible, "stale enemy HUD");
                var weapon = new SerializedObject(pose).FindProperty("_weapon").objectReferenceValue as Transform;
                Expect(weapon != null && Vector3.Distance(weapon.position, pose.RightHand.position) < .02f,
                    "floating weapon after defeat");
                Capture(pose.RenderCamera, "Lost");
                await Retry();

                Send(true,false);
                await Until(() => model.CandidateId == enemy.Id, "second acquire");
                await Tap(Key.F);
                await Until(() => model.IsActive && link.IsVisible, "second link");
                await Tap(Key.Digit1);
                await Until(() => model.ChainCount == 1 && model.FGuardRemaining <= 0, "chain");
                await Tap(Key.F);
                await Until(() => !model.IsActive && enemy.Snapshot.HackFactor > 0, "resist");
                Send(true,true);
                double end = EditorApplication.timeSinceStartup + 22;
                while (round.State == RoundState.Playing)
                {
                    var to = enemy.transform.position - actor.transform.position;
                    typeof(PlayerMotor).GetProperty("OrbitYaw").SetValue(pose.Motor,
                        Mathf.Atan2(to.x - .44f, to.z) * Mathf.Rad2Deg);
                    await Wait(.04f);
                    Expect(EditorApplication.timeSinceStartup < end, "kill timeout " + Detail());
                }
                Expect(round.State == RoundState.Won && hp.Value > 0 && !enemy.Snapshot.IsAlive, "kill " + Detail());
                await Wait(.65f);
                Capture(pose.RenderCamera,"Won");
                await Retry();

                // 对准机柜前的玩家，锁向后沿同一射线移到柜后，须由机柜吸收该发。
                await Until(() => round.Phase == DefenderPhase.Track, "cabinet track");
                var cabinet = new Vector3(4.58f, 0, 5.6f);
                var line = (cabinet - enemy.transform.position).normalized;
                View(cabinet - line * 1.65f, -47);
                await Until(() => round.Phase == DefenderPhase.Lock, "cabinet lock");
                View(cabinet + line * 1.65f, -47);
                await Until(() => round.Shots == 1, "blocked shot");
                Expect(Physics.Raycast(round.Origin, round.Direction, out var surface, 50, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && surface.collider.name.StartsWith("RelayCabinet") &&
                    Vector3.Distance(surface.point, round.Impact) < .01f && hp.Value == 100, "penetration " + Detail());
                Status = $"passed | fall R | lock pause | hit 100 -> 80 | strafe | flank {moved:F2}m | death R | hack kill R | blocked shot | " + gait.Verify();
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

        // 用同一组实体机柜和角色胶囊测试一瞬遮挡，随后沿柜面反复横移。
        static async Task<string> CheckCorner(Transform enemy, CharacterController actor, CombatRoundModel round,
            GameplayClockModel clock, Action<Vector3,float> view, int side)
        {
            var cabinet = new Vector3(4.58f, 0, 5.6f);
            var rotation = Quaternion.Euler(0, -17, 0);
            Vector3 Point(float x, float z) => cabinet + rotation * new Vector3(side * x, 0, z);
            Expect(UnityEngine.AI.NavMesh.SamplePosition(Point(-1.68f,.45f), out var start, .4f,
                UnityEngine.AI.NavMesh.AllAreas), "corner not walkable");
            enemy.position = new Vector3(start.position.x, 0, start.position.z);
            var from = enemy.position;
            var voice = One<CombatRoundView>().GetComponent<AudioSource>();
            var charge = voice.clip;
            Expect(charge, "missing targeting cue");
            view(Point(-.85f,-1.6f), -40);
            await Wait(.12f);
            Expect(round.Visible && round.Phase == DefenderPhase.Track, "setup blocked");
            var aim = round.Direction;
            var last = round.LastSeen;
            float remaining = round.Remaining;
            view(Point(.95f,-1.6f), -40);
            await Wait(.09f);
            bool held = !round.Visible && round.LastSeen == last && round.Direction == aim &&
                round.Remaining == remaining && round.Phase == DefenderPhase.Track && voice.clip == charge;
            view(Point(-.85f,-1.6f), -40);
            await Wait(.12f);
            bool resumed = round.Visible && round.Phase == DefenderPhase.Track && round.Remaining < remaining;

            var begin = clock.Time;
            var deadline = EditorApplication.timeSinceStartup + 15;
            int cues = 0, entries = 0;
            float travel = 0;
            var clip = voice.clip;
            var phase = round.Phase;
            var position = enemy.position;
            var route = new System.Text.StringBuilder();
            float sampleAt = 0;
            double first = -1;
            bool full = true;
            while (clock.Time - begin < 6 && round.Shots == 0)
            {
                float t = (float)(clock.Time - begin);
                var target = Point(.16f - Mathf.Cos(t * 4) * 1.01f,-1.6f);
                actor.Move(target - actor.transform.position);
                // 测试驱动横移，不让 PlayerMotor 再把这段外部速度作为下一帧的前进速度。
                actor.Move(Vector3.zero);
                await Task.Yield();
                Expect(EditorApplication.isPlaying && EditorApplication.timeSinceStartup < deadline, "corner timeout");
                if (Vector3.Distance(target, actor.transform.position) >= .1f)
                    throw new InvalidOperationException($"off route at {t:F2}s side={side} target={target} " +
                        $"player={actor.transform.position} enemy={enemy.position} phase={round.Phase} path={route}");
                if (voice.clip == charge && clip != charge) cues++;
                if (round.Phase == DefenderPhase.Track && phase != round.Phase)
                {
                    entries++;
                    full &= round.Remaining > .90f && round.Visible;
                    if (first < 0) first = clock.Time - begin;
                }
                clip = voice.clip;
                phase = round.Phase;
                travel += Vector3.Distance(position, enemy.position);
                position = enemy.position;
                if (travel >= sampleAt)
                {
                    route.Append($" ({position.x:F1},{position.z:F1})");
                    sampleAt += .75f;
                }
                Expect(UnityEngine.AI.NavMesh.SamplePosition(position, out _, .15f, UnityEngine.AI.NavMesh.AllAreas),
                    "left walkable area at " + position);
            }
            string report = $"held={held} resumed={resumed} charges={entries} cues={cues} first={first:F2}s " +
                $"travel={travel:F2}m net={Vector3.Distance(from, position):F2}m full={full} shots={round.Shots} t={clock.Time-begin:F2} path={route}";
            Expect(held && resumed && full && entries == 1 && cues == 1 && first > .6 &&
                Vector3.Distance(from, position) > 1 && round.Shots == 1, report);
            return report;
        }

        private static void CaptureFeet(Transform enemy, string label)
        {
            var camera = new GameObject("Gait inspection", typeof(Camera)).GetComponent<Camera>();
            camera.enabled = false;
            try
            {
                camera.fieldOfView = 32;
                camera.transform.position = enemy.TransformPoint(new Vector3(2.3f, 1.05f, 5.1f));
                camera.transform.LookAt(enemy.position + Vector3.up * .8f);
                Capture(camera, label);
            }
            finally { Object.Destroy(camera.gameObject); }
        }
    }
}
