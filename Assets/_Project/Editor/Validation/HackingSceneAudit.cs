using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using TMPro;
using Unomata.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Unomata.EditorValidation
{
    public static class HackingSceneAudit
    {
        private const string ScenePath = "Assets/_Project/Scenes/SampleScene.unity";
        public static string Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Requires idle Edit Mode.");
            if (SceneManager.GetActiveScene().path != ScenePath || SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("Requires saved SampleScene; unsaved edits are preserved.");
            var checks = new List<string>();
            Action<bool, string> check = (ok, name) => { if (!ok) throw new InvalidOperationException(name); checks.Add(name); };
            var profile = AssetDatabase.LoadAssetAtPath<HackingProfile>("Assets/_Project/Settings/Hacking/DefaultHacking.asset");
            var settings = profile.Settings;
            check(settings.TryValidate(out _) && settings.Range == 25 && settings.OptionCount == 3 && settings.TotalTime == 20 && settings.BasePot == 10 &&
                settings.SolvableRate == .95f && settings.WildAppearRate == .05f && settings.FGuardTime == .25f && settings.DeadlockTime == 2 && settings.EffectTime == 10,
                "saved default session profile matches all approved prototype values");
            foreach (int count in new[] { 4, 5 })
            {
                string path = "Assets/_Project/Settings/Hacking/Validation" + count + "Options.asset";
                var variant = AssetDatabase.LoadAssetAtPath<HackingProfile>(path);
                if (variant == null)
                {
                    variant = Object.Instantiate(profile); variant.name = "Validation " + count + " Options";
                    var data = new SerializedObject(variant); data.FindProperty("_optionCount").intValue = count;
                    data.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.CreateAsset(variant, path);
                    AssetDatabase.SaveAssetIfDirty(variant);
                }
                check(variant.Settings.OptionCount == count && variant.Settings.TryValidate(out _), "saved optional validation profile " + count);
            }
            var input = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/_Project/Settings/UnomataPlayer.inputactions");
            check(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(input)) == "582b9c51da566354e9db7db8d1f53081", "input asset retains original GUID");
            var names = new[] { "Hack", "SelectCard1", "SelectCard2", "SelectCard3", "SelectCard4", "SelectCard5", "Pause" };
            var keys = new[] { "f", "1", "2", "3", "4", "5", "escape" };
            for (int i = 0; i < names.Length; i++)
            {
                var action = input.FindAction((i == 6 ? "GameplayControl/" : "Player/") + names[i]);
                check(action != null && action.type == InputActionType.Button && action.bindings.Any(x => x.path == "<Keyboard>/" + keys[i] && x.groups.Split(';').Contains("KeyboardMouse")),
                    "saved exact key/control group: " + names[i]);
            }
            check(AssetDatabase.AssetPathToGUID("Assets/_Project/Prefabs/Player/ShoulderAimPlayer.prefab") == "0699004e9da849d47aa7b86965970177", "player prefab retains original GUID");
            check(AssetDatabase.AssetPathToGUID("Assets/_Project/Prefabs/Enemies/MechDefender.prefab") == "a32cf11556a9a364297d5f17d7408395", "enemy prefab retains original GUID");
            foreach (string level in new[] { "Performant", "Balanced", "HighFidelity" })
            {
                var renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>("Assets/_Project/Settings/URP-" + level + "-Renderer.asset");
                check(renderer != null && renderer.rendererFeatures.OfType<PauseBlurRendererFeature>().Count() == 1,
                    "saved renderer has exactly one pause feature " + level);
                foreach (var feature in renderer.rendererFeatures) check(feature != null, "renderer feature reference exists " + level);
            }
            foreach (string shaderName in new[] { "HologramPanel", "HologramText", "PauseBlur" })
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Project/Shaders/UI/" + shaderName + ".shader");
                check(shader != null && shader.isSupported && ShaderUtil.GetShaderMessages(shader).Length == 0, "supported clean shader " + shaderName);
            }
            // Reopen the actual saved scene; no serialized YAML edits or automatic scene saves.
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            var components = roots.SelectMany(x => x.GetComponentsInChildren<MonoBehaviour>(true)).ToArray();
            check(components.All(x => x != null), "saved scene reload has no missing scripts");
            check(components.OfType<GameplayRuntimeController>().Count() == 1 && components.OfType<PauseBackgroundView>().Count() == 1, "saved scene reload has unique runtime and pause view");
            var pauseRuntime = new SerializedObject(components.OfType<GameplayRuntimeController>().Single());
            var clothReferences = pauseRuntime.FindProperty("_cloths");
            var cloths = components.OfType<MagicaCloth2.MagicaCloth>().ToArray();
            check(clothReferences.arraySize == cloths.Length && Enumerable.Range(0, clothReferences.arraySize).All(i =>
                cloths.Contains((MagicaCloth2.MagicaCloth)clothReferences.GetArrayElementAtIndex(i).objectReferenceValue)), "saved pause runtime references every scene cloth");
            var host = components.OfType<HackingController>().Single(); var panel = components.OfType<HackingPanelView>().Single();
            var graphics = panel.GetComponentsInChildren<HackingPanelGraphic>(true);
            check(graphics.Length > 0 && graphics.All(g => g.GetComponent<CanvasRenderer>() != null && !g.raycastTarget),
                "saved custom graphics have renderers and never intercept input");
            check(panel.GetComponent<HackingTargetLinkView>().IsConfigured && panel.GetComponentsInChildren<LineRenderer>(true).Length == 2,
                "saved camera, target anchors and two line renderers survive panel rebuild");
            check(host.Profile == profile && host.Panel == panel && panel.IsConfigured, "saved scene reload retains complete host/panel/font references");
            check(components.OfType<EnemyController>().Count() == 3 && components.OfType<EnemyController>().All(x => x.Profile.Settings.HackFactor == 0), "saved formal enemies all start at H=0");
            foreach (var text in roots.SelectMany(x => x.GetComponentsInChildren<TMP_Text>(true)))
                check(text.font != null && text.fontSharedMaterial != null && text.fontSharedMaterial.shader.isSupported &&
                    text.font.HasCharacters("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ <>*+-./"), "saved TMP font and required glyphs " + text.name);
            check(!SceneManager.GetActiveScene().isDirty, "scene audit and reload leave saved scene clean");
            File.WriteAllText(".utmp/hacking-loop/scene-audit.json", JsonConvert.SerializeObject(new { state = "passed", checks }, Formatting.Indented));
            return JsonConvert.SerializeObject(new { state = "passed", assertions = checks.Count });
        }
    }
}
