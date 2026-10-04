using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using QFramework;
using Unomata.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Unomata.EditorValidation
{
    public static class HackingPhysicsValidation
    {
        public static string Run()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Requires Edit Mode.");
            var checks = new List<string>();
            Action<bool, string> check = (ok, name) => { if (!ok) throw new InvalidOperationException(name); checks.Add(name); };
            var original = SceneManager.GetActiveScene();
            var fixture = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var app = PhysicsArchitecture.Interface;
            var context = Guid.NewGuid(); var host = Guid.NewGuid(); var targetId = Guid.NewGuid();
            var runtime = app.GetSystem<GameplayRuntimeSystem>(); var hack = app.GetSystem<HackSystem>();
            var model = app.GetModel<HackModel>(); var enemies = app.GetSystem<EnemySystem>();
            var world = app.GetUtility<IHackTargetWorldQuery>(); var gun = new UnityShotWorldQuery(); int frame = 0;
            try
            {
                SceneManager.SetActiveScene(fixture);
                Vector3 root = new Vector3(1000, 100, 1000), camera = root - Vector3.forward * 5;
                var self = Box("Self", camera, Vector3.one);
                var trigger = Box("Trigger", root + Vector3.forward, Vector3.one); trigger.isTrigger = true;
                var target = Box("Target", root + Vector3.forward * 25.5f, Vector3.one);
                var wall = Box("Wall", root + Vector3.forward * 4, new Vector3(1, 1, .2f)); wall.enabled = false;
                runtime.Begin(context, true, false, 0);
                hack.Configure(context, host, new HackingSettings(3, 10, 20, 1, 0, 25, .25f, 2, 10, -1), new[] { self.GetInstanceID() });
                enemies.Register(targetId, new EnemySettings(100, .95f, 0), new[] { target.GetInstanceID() });
                app.SendCommand(new SetAimStateCommand(true));
                Action<bool, bool> process = (ready, aim) =>
                {
                    Physics.SyncTransforms(); runtime.Tick(context, ++frame, .01f); app.SendCommand(new SetAimStateCommand(aim));
                    hack.ProcessFrame(new HackTargetFrame(context, host, frame, ready, true, camera, Vector3.forward, root));
                };
                process(true, true); check(model.CandidateId == targetId, "actual collider surface at root distance 25m is accepted through camera offset");
                target.transform.position += Vector3.forward * .01f; process(true, true);
                check(model.CandidateId == Guid.Empty, "25.01m surface is rejected");
                target.transform.position -= Vector3.forward * .01f;
                process(false, true); check(model.CandidateId == Guid.Empty, "stale camera cannot create physical target candidate");
                process(true, false); check(model.CandidateId == Guid.Empty, "not aiming cannot create physical target candidate");
                wall.enabled = true; process(true, true); check(model.CandidateId == Guid.Empty, "nearest physical wall prevents target through geometry");
                wall.enabled = false; process(true, true); check(model.CandidateId == targetId, "self and trigger are filtered without hiding target");
                wall.transform.position = camera; wall.enabled = true; process(true, true);
                check(model.CandidateId == Guid.Empty, "camera inside nonself wall is rejected");
                wall.enabled = false;
                // A muzzle obstruction below the camera ray cannot change the independent hack utility.
                var muzzleWall = Box("Muzzle obstruction", root + new Vector3(0, -2, 2), Vector3.one);
                Physics.SyncTransforms();
                var shot = gun.Raycast(root + Vector3.down * 2, Vector3.forward, 10, -1);
                check(shot.ColliderId == muzzleWall.GetInstanceID(), "separate muzzle ray sees its obstacle");
                process(true, true); check(model.CandidateId == targetId, "muzzle obstruction does not reject clear camera hacking ray");
                gun.SetIgnoredColliders(new[] { target.GetInstanceID() }); gun.Clear();
                process(true, true); check(model.CandidateId == targetId && !world.IsInsideObstacle(camera, .01f, -1), "gun query filters and cleanup cannot mutate hack query filters");
                var dense = new List<BoxCollider>();
                for (int i = 0; i < 90; i++) dense.Add(Box("Dense " + i, root + Vector3.forward * (2 + i * .08f), new Vector3(.2f, .2f, .04f)));
                Physics.SyncTransforms(); var hit = world.Raycast(camera, Vector3.forward, 40, -1);
                check(hit.ColliderId == dense[0].GetInstanceID(), "saturated hack ray still returns nearest wall");
                process(true, true); check(model.CandidateId == Guid.Empty, "dense walls never reveal farther target");
                foreach (var collider in dense) collider.enabled = false;
                for (int i = 0; i < 70; i++) Box("Dense overlap " + i, camera, Vector3.one * .02f);
                Physics.SyncTransforms(); check(world.IsInsideObstacle(camera, .01f, -1), "saturated camera overlap still blocks");
            }
            finally
            {
                runtime.End(context, frame); app.Deinit(); gun.Clear();
                SceneManager.SetActiveScene(original); EditorSceneManager.CloseScene(fixture, true);
            }
            File.WriteAllText(".utmp/hacking-loop/physics.json", JsonConvert.SerializeObject(new { state = "passed", checks }, Formatting.Indented));
            return JsonConvert.SerializeObject(new { state = "passed", assertions = checks.Count });
        }
        private static BoxCollider Box(string name, Vector3 position, Vector3 size)
        { var obj = new GameObject(name); obj.transform.position = position; var collider = obj.AddComponent<BoxCollider>(); collider.size = size; return collider; }
        public sealed class PhysicsArchitecture : Architecture<PhysicsArchitecture>
        {
            protected override void Init()
            {
                RegisterModel(new PlayerInputModel()); RegisterModel(new GamePauseModel()); RegisterModel(new GameplayClockModel());
                RegisterModel(new EnemyModel()); RegisterModel(new HackModel());
                RegisterUtility<IHackTargetWorldQuery>(new UnityHackTargetWorldQuery()); RegisterUtility<IHackSessionFactory>(new CoreHackSessionFactory());
                RegisterSystem(new GamePauseSystem()); RegisterSystem(new GameplayClockSystem()); RegisterSystem(new EnemySystem());
                RegisterSystem(new HackSystem()); RegisterSystem(new GameplayRuntimeSystem());
            }
        }
    }
}
