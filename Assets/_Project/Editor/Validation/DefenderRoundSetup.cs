using System;
using System.Linq;
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using TMPro;
using Unomata.Gameplay;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Unomata.EditorValidation
{
    public static class DefenderRoundSetup
    {
        public const string Path = "Assets/_Project/Scenes/Sandbox/DefenderRound.unity";
        private const string Anim = "Assets/_Project/Animations/Enemies/MechDefender/";
        private const string Sounds = "Assets/ThirdParty/Audio/SciFiWeaponsBulletHell/AUDIO/";
        private const string Data = "Assets/_Project/Settings/Combat/Enemies/";

        private static T Load<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException(path);

        private static void Assign(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (PrefabUtility.IsPartOfPrefabInstance(target))
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }

        private static T[] All<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>()).ToArray();

        [MenuItem("UNOMATA/Setup/Defender combat round")]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.GetActiveScene().isDirty ||
                SceneManager.sceneCount != 1) throw new InvalidOperationException("Open one saved scene in Edit Mode.");
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Path) == null && !AssetDatabase.CopyAsset(Freight03Setup.Path, Path))
                throw new InvalidOperationException("Cannot copy Freight03.");
            var scene = EditorSceneManager.OpenScene(Path);
            var enemy = All<EnemyController>().Single();
            var player = All<CharacterController>().Single();
            var root = All<CombatRoundController>().SingleOrDefault();
            if (root == null) root = new GameObject("Defender encounter").AddComponent<CombatRoundController>();
            Assign(root, "_player", player);
            Assign(root, "_enemy", enemy);
            Assign(player.GetComponent<PlayerAimPresentation>(), "_defeat", DefeatClip());
            Assign(root, "_deck", Deck());
            var route = new[] { new Vector3(0,0,4), new Vector3(6,0,2), new Vector3(3,0,9),
                new Vector3(-5,0,10), new Vector3(-4,0,1), new Vector3(0,0,16), new Vector3(0,0,22) };
            var so = new SerializedObject(root);
            var walk = so.FindProperty("_settings.WalkSpeed");
            if (Mathf.Approximately(walk.floatValue, .65f)) walk.floatValue = DefenderSettings.Default.WalkSpeed;
            var points = so.FindProperty("_searchPoints");
            points.arraySize = route.Length;
            for (int i = 0; i < route.Length; i++) points.GetArrayElementAtIndex(i).vector3Value = route[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            Assign(enemy.GetComponentInChildren<EnemyPresentationView>(), "_combat", root);
            var animator = enemy.GetComponentInChildren<Animator>();
            animator.runtimeAnimatorController = AnimatorAsset();
            ConfigureLegs(enemy, animator, root);
            PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
            Tree(root.gameObject);

            var view = root.GetComponent<CombatRoundView>();
            if (view == null) view = root.gameObject.AddComponent<CombatRoundView>();
            var beam = AssetDatabase.LoadAssetAtPath<Material>(Data + "DefenderBeam.mat");
            if (beam == null)
            {
                beam = new Material(Shader.Find("Sprites/Default"));
                AssetDatabase.CreateAsset(beam, Data + "DefenderBeam.mat");
            }
            Assign(view, "_light", beam);
            Assign(view, "_camera", All<Camera>().Single(c => c.CompareTag("MainCamera")));
            Assign(view, "_font", Load<TMP_FontAsset>("Assets/ThirdParty/UI/TextMeshPro/Resources/Fonts & Materials/LiberationSans SDF.asset"));
            Assign(view, "_charge", Load<AudioClip>(Sounds + "Mechanics/SFX_GUNS_MECH_SCIFI_HiTech_Gun1_Set_to_Charge_Full.wav"));
            Assign(view, "_lock", Load<AudioClip>(Sounds + "Mechanics/SFX_GUNS_MECH_SCIFI_HiTech_Gun2_Set_to_Charge.wav"));
            Assign(view, "_fire", Load<AudioClip>(Sounds + "Shoot/Laser/SFX_LASER_SCIFI_Shoot_Big_Weapon1_1.wav"));
            AssetDatabase.SaveAssetIfDirty(animator.runtimeAnimatorController);
            AssetDatabase.SaveAssetIfDirty(Load<NavMeshData>(Data + "DefenderDeck.asset"));
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Save failed.");
            EditorSceneManager.OpenScene(Path);
            if (All<CombatRoundController>().Length != 1 || All<BehaviorTree>().Length != 1 ||
                All<CombatRoundView>().Length != 1 || All<EnemyController>().Length != 1)
                throw new InvalidOperationException("Round did not survive reload.");
        }

        private static void Tree(GameObject root)
        {
            var tree = root.GetComponent<BehaviorTree>();
            if (tree == null) tree = root.AddComponent<BehaviorTree>();
            tree.RestartWhenComplete = true;
            tree.StartWhenEnabled = true;
            var source = tree.GetBehaviorSource();
            source.EntryTask = new EntryTask { ID = 0, FriendlyName = "Defender", NodeData = new NodeData() };
            var selector = new Selector { ID = 1, FriendlyName = "Select maneuver", NodeData = new NodeData() };
            source.RootTask = selector;
            var branches = new[] { DefenderIntent.Search, DefenderIntent.Charge, DefenderIntent.Patrol };
            for (int i = 0; i < branches.Length; i++)
            {
                var task = new DefenderDecision { ID = i + 2, Intent = branches[i], FriendlyName = branches[i].ToString() };
                task.NodeData = new NodeData { Offset = new Vector2(220 * (i - 1), 140) };
                selector.AddChild(task, i);
            }
            selector.NodeData.Offset = new Vector2(0, 120);
            BehaviorDesigner.Editor.BinarySerialization.Save(source);
            EditorUtility.SetDirty(tree);
        }

        private static NavMeshData Deck()
        {
            var sources = All<BoxCollider>().Where(c => c.enabled && !c.isTrigger).Select(c =>
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, size = c.size,
                    transform = c.transform.localToWorldMatrix * Matrix4x4.Translate(c.center),
                    area = c.name == "DeckPlate" ? 0 : 1
                }).ToList();
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .68f;
            settings.agentHeight = 2;
            settings.agentClimb = .15f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = .09f;
            var deck = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(new Vector3(0, 2, 8), new Vector3(18, 10, 34)), Vector3.zero, Quaternion.identity);
            if (deck == null) throw new InvalidOperationException("Deck bake failed");
            string path = Data + "DefenderDeck.asset";
            var previous = AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
            if (previous == null) { AssetDatabase.CreateAsset(deck, path); return deck; }
            EditorUtility.CopySerialized(deck, previous);
            Object.DestroyImmediate(deck);
            return previous;
        }

        private static AnimationClip DefeatClip()
        {
            const string path = "Assets/_Project/Animations/Player/Defeat.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip != null) return clip;
            clip = Object.Instantiate(AssetDatabase.LoadAllAssetsAtPath(
                "Assets/ThirdParty/Characters/Player/CombatGirls/RifleGirl/Animations/Normal/R_Die_F.fbx")
                .OfType<AnimationClip>().Single(c => c.name == "Die1" && c.humanMotion));
            clip.name = "Defeat";
            AnimationUtility.SetAnimationEvents(clip, Array.Empty<AnimationEvent>());
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        private static void ConfigureLegs(EnemyController enemy, Animator animator, CombatRoundController combat)
        {
            // 用副本采样，避免把骨骼的编辑器预览姿势写入场景。
            var visual = animator.transform;
            var sample = Object.Instantiate(visual.gameObject, enemy.transform, false);
            var mesh = new Mesh();
            try
            {
                sample.hideFlags = HideFlags.HideAndDontSave;
                var skin = sample.GetComponentInChildren<SkinnedMeshRenderer>();
                var bones = skin.bones;
                var weights = skin.sharedMesh.boneWeights;
                var idle = Load<AnimationClip>(Anim + "Idle.anim");
                var walk = Load<AnimationClip>(Anim + "Walk.anim");
                idle.SampleAnimation(sample, 0);
                skin.BakeMesh(mesh, true);
                var vertices = mesh.vertices.Select(v => skin.transform.TransformPoint(v)).ToArray();
                float bottom = vertices.Min(v => v.y);
                visual.position += Vector3.up * (enemy.transform.position.y - bottom);
                PrefabUtility.RecordPrefabInstancePropertyModifications(visual);

                var view = enemy.GetComponent<DefenderFootworkView>();
                if (view == null) view = enemy.gameObject.AddComponent<DefenderFootworkView>();
                Assign(view, "_combat", combat);
                Assign(view, "_view", enemy.GetComponent<EnemyPresentationView>());
                Assign(view, "_animator", animator);
                var so = new SerializedObject(view);
                var legs = so.FindProperty("_legs");
                legs.arraySize = 4;
                int[] knees = { 10, 7, 13, 16 };
                var rig = visual.GetComponentsInChildren<Transform>();
                for (int i = 0; i < 4; i++)
                {
                    string name = "Bone_mech_defender_" + (22 + i);
                    var ankle = rig.Single(t => t.name == name);
                    var source = bones.Single(t => t.name == name);
                    var item = legs.GetArrayElementAtIndex(i);
                    item.FindPropertyRelative("Ankle").objectReferenceValue = ankle;
                    item.FindPropertyRelative("Knee").objectReferenceValue = rig.Single(t => t.name == $"Bone_mech_defender_{knees[i]:00}");
                    item.FindPropertyRelative("Socket").objectReferenceValue = ankle.GetChild(0);
                    idle.SampleAnimation(sample, 0);
                    item.FindPropertyRelative("RestHeight").floatValue = source.position.y - bottom;
                    var sole = vertices.Where((v, j) => v.y < bottom + .02f && bones[weights[j].boneIndex0] == source)
                        .Select(v => source.InverseTransformPoint(v)).Distinct().ToArray();
                    if (sole.Length < 3) throw new InvalidOperationException("Missing sole vertices on " + name);
                    var points = item.FindPropertyRelative("Sole");
                    points.arraySize = sole.Length;
                    for (int j = 0; j < sole.Length; j++) points.GetArrayElementAtIndex(j).vector3Value = sole[j];
                    walk.SampleAnimation(sample, 0);
                    float first = enemy.transform.InverseTransformPoint(source.position).z;
                    walk.SampleAnimation(sample, walk.length * .5f);
                    float second = enemy.transform.InverseTransformPoint(source.position).z;
                    item.FindPropertyRelative("StrideCenter").floatValue = (first + second) * .5f;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(sample);
            }
        }

        private static void ConfigureRecoil(AnimatorController controller)
        {
            // 只取受击片段中的机身旋转，让下层的腿部和攻击动画继续播放。
            const string path = Anim + "Recoil.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                var source = Load<AnimationClip>(Anim + "Hit.anim");
                clip = new AnimationClip { name = "Recoil", frameRate = source.frameRate };
                foreach (var curve in AnimationUtility.GetCurveBindings(source))
                    if (curve.path.EndsWith("/Bone_mech_defender_02") && curve.propertyName.StartsWith("m_LocalRotation."))
                        AnimationUtility.SetEditorCurve(clip, curve, AnimationUtility.GetEditorCurve(source, curve));
                if (clip.length <= 0) throw new InvalidOperationException("Missing Defender recoil rotation");
                AssetDatabase.CreateAsset(clip, path);
            }
            if (controller.layers.Length == 1) controller.AddLayer("Recoil");
            var machine = controller.layers[1].stateMachine;
            var hit = machine.states.Select(s => s.state).SingleOrDefault(s => s.name == "Hit") ?? machine.AddState("Hit");
            hit.motion = clip;
            hit.writeDefaultValues = false;
        }

        private static AnimatorController AnimatorAsset()
        {
            string path = Anim + "DefenderCombat.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            var machine = controller.layers[0].stateMachine;
            var source = AssetDatabase.LoadAllAssetsAtPath(
                "Assets/ThirdParty/Characters/Enemy/MechPack/Animations/mech_defender@animations.FBX").OfType<AnimationClip>();
            string[] states = { "Idle", "Hit", "Death", "Walk", "Run", "Charge", "Fire" };
            string[] clips = { null, null, null, "walk", "run", "skillstart", "attack" };
            for (int i = 0; i < states.Length; i++)
            {
                string name = states[i];
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Anim + name + ".anim");
                if (clip == null)
                {
                    clip = Object.Instantiate(source.Single(c => c.name == clips[i]));
                    clip.name = name;
                    AnimationUtility.SetAnimationEvents(clip, Array.Empty<AnimationEvent>());
                    var config = AnimationUtility.GetAnimationClipSettings(clip);
                    config.loopTime = name == "Walk" || name == "Run";
                    AnimationUtility.SetAnimationClipSettings(clip, config);
                    AssetDatabase.CreateAsset(clip, Anim + name + ".anim");
                }
                var state = machine.states.Select(s => s.state).SingleOrDefault(s => s.name == name);
                if (state == null) state = machine.AddState(name, new Vector3(280, i * 60, 0));
                state.motion = clip;
                state.speed = name == "Walk" ? 1.6f : name == "Run" ? 1.8f : name == "Charge" ? .48f : 1;
                EditorUtility.SetDirty(state);
            }
            ConfigureRecoil(controller);
            EditorUtility.SetDirty(controller);
            return controller;
        }
    }
}
