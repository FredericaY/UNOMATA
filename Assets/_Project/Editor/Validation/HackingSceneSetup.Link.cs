using System;
using System.Linq;
using Newtonsoft.Json;
using Unomata.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Unomata.EditorValidation
{
    public static partial class HackingSceneSetup
    {
        public static string ConfigureTargetLink()
        {
            RequireEditMode();
            var scene = SceneManager.GetActiveScene();
            if (scene.path != "Assets/_Project/Scenes/SampleScene.unity" || scene.isDirty)
                throw new InvalidOperationException("Requires saved SampleScene; unsaved edits are preserved.");
            string path = UiPrefabs + "/HackingPanel.prefab", guid = AssetDatabase.AssetPathToGUID(path);
            var profile = Asset<HackingLinkProfile>(Settings + "/TargetLink.asset");
            var material = Required<Material>(Materials + "/HologramPanel.mat");
            var prefab = PrefabUtility.LoadPrefabContents(path);
            try
            {
                ConfigureLinkGraphics(prefab.GetComponent<HackingPanelView>(), profile, material);
                PrefabUtility.SaveAsPrefabAsset(prefab, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(prefab); }
            var roots = scene.GetRootGameObjects();
            var panel = roots.SelectMany(x => x.GetComponentsInChildren<HackingPanelView>(true)).Single();
            var pose = roots.SelectMany(x => x.GetComponentsInChildren<PlayerAimPresentation>(true)).Single();
            var link = ConfigureLinkGraphics(panel, profile, material);
            SetValue(link, "_camera", pose.RenderCamera);
            var enemies = roots.SelectMany(x => x.GetComponentsInChildren<EnemyController>(true)).ToArray();
            var serialized = new SerializedObject(link); var targets = serialized.FindProperty("_targets");
            targets.arraySize = enemies.Length;
            for (int i = 0; i < enemies.Length; i++)
            {
                var body = enemies[i].GetComponent<Collider>();
                if (body == null) throw new InvalidOperationException("Enemy requires a stable body collider: " + enemies[i].name);
                var item = targets.GetArrayElementAtIndex(i);
                item.FindPropertyRelative("Enemy").objectReferenceValue = enemies[i];
                item.FindPropertyRelative("Body").objectReferenceValue = body;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(link);
            PrefabUtility.RecordPrefabInstancePropertyModifications(link);
            AssetDatabase.SaveAssetIfDirty(profile);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene) || guid != AssetDatabase.AssetPathToGUID(path))
                throw new InvalidOperationException("Target link save/GUID check failed.");
            EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
            var restored = SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(x => x.GetComponentsInChildren<HackingTargetLinkView>(true)).Single();
            if (!restored.IsConfigured || restored.GetComponentsInChildren<LineRenderer>(true).Length != 2)
                throw new InvalidOperationException("Saved target link did not reload correctly.");
            return JsonConvert.SerializeObject(new { state = "saved-and-reloaded", guid, targets = enemies.Length, renderers = 2 });
        }
        private static HackingTargetLinkView ConfigureLinkGraphics(HackingPanelView panel, HackingLinkProfile profile, Material material)
        {
            var link = panel.GetComponent<HackingTargetLinkView>();
            if (link == null) link = panel.gameObject.AddComponent<HackingTargetLinkView>();
            SetValue(link, "_panel", panel); SetValue(link, "_profile", profile);
            SetValue(link, "_line", LinkRenderer(panel.transform, "Target connection", false, material));
            SetValue(link, "_marker", LinkRenderer(panel.transform, "Target endpoint", true, material));
            return link;
        }
        private static LineRenderer LinkRenderer(Transform parent, string name, bool ring, Material material)
        {
            var child = parent.Find(name);
            if (child == null)
            {
                var obj = new GameObject(name); obj.transform.SetParent(parent, false); obj.layer = parent.gameObject.layer;
                child = obj.transform;
            }
            var line = child.GetComponent<LineRenderer>();
            if (line == null) line = child.gameObject.AddComponent<LineRenderer>();
            line.sharedMaterial = material; line.useWorldSpace = true; line.loop = ring;
            line.positionCount = ring ? 20 : 2; line.widthMultiplier = 1;
            line.startWidth = line.endWidth = .003f; line.startColor = line.endColor = new Color(.3f, .9f, 1, .85f);
            line.alignment = LineAlignment.View; line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = ring ? 0 : 4; line.numCornerVertices = 0;
            line.generateLightingData = false; line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
            line.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            line.sortingOrder = ring ? 31 : 30; line.enabled = false;
            EditorUtility.SetDirty(line);
            if (PrefabUtility.IsPartOfPrefabInstance(line)) PrefabUtility.RecordPrefabInstancePropertyModifications(line);
            return line;
        }
    }
}
