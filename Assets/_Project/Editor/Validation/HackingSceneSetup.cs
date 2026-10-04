using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Unomata.EditorValidation
{
    /// <summary>Explicit asset setup only; never runs automatically on load or Play.</summary>
    public static partial class HackingSceneSetup
    {
        public static string ConfigureInputs()
        {
            RequireEditMode();
            const string path = "Assets/_Project/Settings/UnomataPlayer.inputactions";
            var source = AssetDatabase.LoadAssetAtPath<InputActionAsset>(path);
            if (source == null) throw new InvalidOperationException("Project input asset is missing.");
            string guid = AssetDatabase.AssetPathToGUID(path);
            string previous = File.ReadAllText(path);
            var copy = UnityEngine.Object.Instantiate(source);
            copy.name = source.name;
            try
            {
                var player = copy.FindActionMap("Player", true);
                EnsureButton(player, "Hack", "<Keyboard>/f");
                for (int i = 1; i <= 5; i++) EnsureButton(player, "SelectCard" + i, "<Keyboard>/" + i);
                var controls = copy.FindActionMap("GameplayControl") ?? copy.AddActionMap("GameplayControl");
                EnsureButton(controls, "Pause", "<Keyboard>/escape");
                File.WriteAllText(path, copy.ToJson(), new UTF8Encoding(false));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var loaded = AssetDatabase.LoadAssetAtPath<InputActionAsset>(path);
                if (loaded == null || AssetDatabase.AssetPathToGUID(path) != guid)
                    throw new InvalidOperationException("Input import did not preserve its asset identity.");
                return JsonConvert.SerializeObject(new
                {
                    state = "configured", guid,
                    playerActions = loaded.FindActionMap("Player").actions.Select(x => x.name).ToArray(),
                    pause = loaded.FindAction("GameplayControl/Pause", true).bindings.Select(x => x.path).ToArray()
                });
            }
            catch
            {
                File.WriteAllText(path, previous, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                throw;
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
        }

        private static void EnsureButton(InputActionMap map, string name, string path)
        {
            var action = map.FindAction(name) ?? map.AddAction(name, InputActionType.Button, expectedControlLayout: "Button");
            if (action.type != InputActionType.Button) throw new InvalidOperationException(name + " must be a Button.");
            if (!action.bindings.Any(x => x.path == path && x.groups.Split(';').Contains("KeyboardMouse")))
                action.AddBinding(path, groups: "KeyboardMouse");
        }

        private static void RequireEditMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Requires idle Edit Mode.");
        }
    }
}
