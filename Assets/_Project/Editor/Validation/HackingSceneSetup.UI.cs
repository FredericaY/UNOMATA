using System;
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
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Unomata.EditorValidation
{
    public static partial class HackingSceneSetup
    {
        private const string Settings = "Assets/_Project/Settings/Hacking";
        private const string UiPrefabs = "Assets/_Project/Prefabs/UI";
        private const string Materials = "Assets/_Project/Materials/UI";
        private const string PlayerPrefab = "Assets/_Project/Prefabs/Player/ShoulderAimPlayer.prefab";
        private const string EnemyPrefab = "Assets/_Project/Prefabs/Enemies/MechDefender.prefab";
        private const string FontPath = "Assets/ThirdParty/UI/TextMeshPro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        public static string ConfigureScene()
        {
            RequireEditMode();
            var scene = SceneManager.GetActiveScene();
            if (scene.path != "Assets/_Project/Scenes/SampleScene.unity" || scene.isDirty)
                throw new InvalidOperationException("Requires saved SampleScene; existing unsaved edits are not overwritten.");
            string playerGuid = AssetDatabase.AssetPathToGUID(PlayerPrefab), enemyGuid = AssetDatabase.AssetPathToGUID(EnemyPrefab);
            ConfigureInputs();
            EnsureFolder(Settings); EnsureFolder(UiPrefabs); EnsureFolder(Materials);
            var profile = Asset<HackingProfile>(Settings + "/DefaultHacking.asset");
            var panelProfile = Asset<HackingPanelProfile>(Settings + "/HologramPanel.asset");
            var pauseProfile = Asset<PausePresentationProfile>(Settings + "/PausePresentation.asset");
            var font = Required<TMP_FontAsset>(FontPath);
            var panelMaterial = PanelMaterial();
            var textMaterial = TextMaterial(font);
            CreatePanelPrefab(panelProfile, font, panelMaterial, textMaterial);
            CreatePausePrefab(font);
            ConfigurePlayerPrefab(profile);
            ConfigureEnemyPrefab(font);
            ConfigureRenderers();

            var roots = scene.GetRootGameObjects();
            var player = roots.SelectMany(x => x.GetComponentsInChildren<PlayerAimPresentation>(true)).Single();
            var camera = player.RenderCamera;
            if (camera == null) throw new InvalidOperationException("Player has no final render camera.");
            var panels = roots.SelectMany(x => x.GetComponentsInChildren<HackingPanelView>(true)).ToArray();
            if (panels.Length > 1) throw new InvalidOperationException("Multiple hacking panels in scene.");
            var panel = panels.Length == 1 ? panels[0] :
                ((GameObject)PrefabUtility.InstantiatePrefab(Required<GameObject>(UiPrefabs + "/HackingPanel.prefab"), scene)).GetComponent<HackingPanelView>();
            SetValue(panel, "_camera", camera);
            SetValue(panel, "_profile", panelProfile);
            var hacking = player.GetComponent<HackingController>() ?? player.gameObject.AddComponent<HackingController>();
            SetValue(hacking, "_pose", player); SetValue(hacking, "_profile", profile); SetValue(hacking, "_panel", panel);

            var runtime = roots.SelectMany(x => x.GetComponentsInChildren<GameplayRuntimeController>(true)).SingleOrDefault();
            if (runtime == null)
            {
                var root = new GameObject("Gameplay Runtime");
                SceneManager.MoveGameObjectToScene(root, scene);
                runtime = root.AddComponent<GameplayRuntimeController>();
            }
            SetValue(runtime, "_playerInput", player.GetComponent<PlayerInput>());
            SetArray(runtime, "_cloths", roots.SelectMany(x => x.GetComponentsInChildren<MagicaCloth2.MagicaCloth>(true)).ToArray());
            var pauseView = camera.GetComponent<PauseBackgroundView>() ?? camera.gameObject.AddComponent<PauseBackgroundView>();
            var pauseCanvas = roots.SelectMany(x => x.GetComponentsInChildren<Canvas>(true))
                .SingleOrDefault(x => PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(x.gameObject) == UiPrefabs + "/PauseOverlay.prefab");
            if (pauseCanvas == null)
                pauseCanvas = ((GameObject)PrefabUtility.InstantiatePrefab(Required<GameObject>(UiPrefabs + "/PauseOverlay.prefab"), scene)).GetComponent<Canvas>();
            SetValue(pauseView, "_profile", pauseProfile); SetValue(pauseView, "_overlay", pauseCanvas);
            SetValue(pauseView, "_background", pauseCanvas.GetComponentInChildren<RawImage>(true));
            SetValue(pauseView, "_prompt", pauseCanvas.GetComponentInChildren<TMP_Text>(true));
            var standardEnemy = Required<EnemyProfile>("Assets/_Project/Settings/Combat/Enemies/Defender.asset");
            var enemies = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<EnemyController>(true)).ToArray();
            for (int i = 0; i < enemies.Length; i++)
            {
                var enemy = enemies[i];
                enemy.name = "Mech Defender " + (i + 1);
                SetValue(enemy, "_profile", standardEnemy);
                var status = enemy.GetComponent<EnemyStatusView>();
                if (status != null) EnsureEnemyHint(status, font);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("SampleScene save failed.");
            if (AssetDatabase.AssetPathToGUID(PlayerPrefab) != playerGuid || AssetDatabase.AssetPathToGUID(EnemyPrefab) != enemyGuid)
                throw new InvalidOperationException("Existing prefab GUID changed.");
            return JsonConvert.SerializeObject(new { state = "configured", scene = scene.path, enemies = enemies.Length,
                playerGuid, enemyGuid, panel = AssetDatabase.AssetPathToGUID(UiPrefabs + "/HackingPanel.prefab"),
                pause = AssetDatabase.AssetPathToGUID(UiPrefabs + "/PauseOverlay.prefab") });
        }

        private static void ConfigurePlayerPrefab(HackingProfile profile)
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try
            {
                var pose = root.GetComponentInChildren<PlayerAimPresentation>(true);
                var host = pose.GetComponent<HackingController>() ?? pose.gameObject.AddComponent<HackingController>();
                SetValue(host, "_pose", pose); SetValue(host, "_profile", profile);
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        private static void ConfigureEnemyPrefab(TMP_FontAsset font)
        {
            var root = PrefabUtility.LoadPrefabContents(EnemyPrefab);
            try
            {
                EnsureEnemyHint(root.GetComponent<EnemyStatusView>(), font);
                PrefabUtility.SaveAsPrefabAsset(root, EnemyPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        private static void EnsureEnemyHint(EnemyStatusView view, TMP_FontAsset font)
        {
            var properties = new SerializedObject(view);
            var canvas = (Canvas)properties.FindProperty("_canvas").objectReferenceValue;
            var hint = canvas.transform.Find("HackingHint");
            var label = hint != null ? hint.GetComponent<TMP_Text>() :
                Text(canvas.transform, "HackingHint", new Vector2(0, 53), new Vector2(240, 24), "", 20, font, null);
            label.color = new Color(.35f, .95f, 1);
            SetValue(view, "_hackLabel", label);
        }

        private static void CreatePanelPrefab(HackingPanelProfile profile, TMP_FontAsset font, Material panelMaterial, Material textMaterial)
        {
            string path = UiPrefabs + "/HackingPanel.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            var preview = EditorSceneManager.NewPreviewScene();
            GameObject root = null;
            try
            {
                root = new GameObject("Hacking Panel", typeof(RectTransform), typeof(Canvas), typeof(HackingPanelView));
                SceneManager.MoveGameObjectToScene(root, preview);
                var rect = (RectTransform)root.transform; rect.sizeDelta = new Vector2(900, 360);
                var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 40;
                canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
                canvas.enabled = false;
                var view = root.GetComponent<HackingPanelView>();
                SetValue(view, "_profile", profile); SetValue(view, "_canvas", canvas); SetValue(view, "_panel", rect);
                BuildPanel(view, profile, font, panelMaterial, textMaterial);
                if (PrefabUtility.SaveAsPrefabAsset(root, path) == null) throw new InvalidOperationException("Hacking panel prefab save failed.");
            }
            finally { if (root != null) Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(preview); }
        }

        // Only replaces generated UI. Preserve the root view, camera overrides and both existing line renderers.
        public static string UpgradeHackingPanel()
        {
            RequireEditMode();
            var scene = SceneManager.GetActiveScene();
            if (scene.path != "Assets/_Project/Scenes/SampleScene.unity" || scene.isDirty)
                throw new InvalidOperationException("Requires saved SampleScene.");
            const string path = UiPrefabs + "/HackingPanel.prefab";
            var source = Required<GameObject>(path);
            var guid = AssetDatabase.AssetPathToGUID(path);
            var original = source.GetComponent<HackingPanelView>();
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original, out string _, out long originalId))
                throw new InvalidOperationException("Cannot identify panel.");
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var view = root.GetComponent<HackingPanelView>();
                var panel = root.transform.Find("Panel");
                var candidate = root.transform.Find("Candidate hint");
                if (view == null || panel == null || candidate == null || root.GetComponent<HackingTargetLinkView>() == null ||
                    root.GetComponentsInChildren<LineRenderer>(true).Length != 2)
                    throw new InvalidOperationException("Unexpected panel hierarchy. No changes saved.");
                Object.DestroyImmediate(panel.gameObject);
                Object.DestroyImmediate(candidate.gameObject);
                BuildPanel(view, Required<HackingPanelProfile>(Settings + "/HologramPanel.asset"),
                    Required<TMP_FontAsset>(FontPath), Required<Material>(Materials + "/HologramPanel.mat"),
                    Required<Material>(Materials + "/HologramText.mat"));
                if (PrefabUtility.SaveAsPrefabAsset(root, path) == null) throw new InvalidOperationException("Panel save failed.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            var saved = Required<GameObject>(path).GetComponent<HackingPanelView>();
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(saved, out string savedGuid, out long savedId) ||
                savedGuid != guid || savedId != originalId)
                throw new InvalidOperationException("Panel asset identity changed.");
            return JsonConvert.SerializeObject(new { guid, savedId, cards = saved.GetComponentsInChildren<HackCardView>(true).Length });
        }

        private static HackingPanelGraphic Shape(Transform parent, string name, Vector2 position, Vector2 size, Material material)
        {
            var graphic = Rect(parent, name, position, size).gameObject.AddComponent<HackingPanelGraphic>();
            graphic.material = material;
            graphic.raycastTarget = false;
            return graphic;
        }

        private static void FromLeft(RectTransform rect) => rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);

        private static void BuildPanel(HackingPanelView view, HackingPanelProfile profile, TMP_FontAsset font,
            Material material, Material textMaterial)
        {
            var body = Rect(view.transform, "Panel", Vector2.zero, Vector2.zero);
            Stretch(body);
            var plate = Shape(body, "Cut frame", Vector2.zero, Vector2.zero, material);
            Stretch(plate.rectTransform);
            var ink = new Color32(15, 33, 41, 255);
            plate.Draw(HackingPanelGraphic.Shape.Panel, ink, profile.Accent);
            var cards = Rect(body, "Cards", Vector2.zero, Vector2.zero);
            Stretch(cards);

            const float header = 111;
            var key = Shape(cards, "End key", new Vector2(61, header), new Vector2(34, 34), material);
            FromLeft(key.rectTransform);
            key.Draw(HackingPanelGraphic.Shape.Tile, ink, new Color32(193, 209, 216, 255));
            Text(key.transform, "F", Vector2.zero, new Vector2(34, 34), "F", 26, font, textMaterial).fontStyle = FontStyles.Bold;
            var action = Text(cards, "Action", new Vector2(117, header), new Vector2(76, 40), "END", 27, font, textMaterial);
            FromLeft(action.rectTransform);
            var max = Text(cards, "Max", new Vector2(192, header), new Vector2(76, 40), "", 27, font, textMaterial);
            FromLeft(max.rectTransform);
            max.color = profile.MaxReached;
            max.fontStyle = FontStyles.Bold;
            var deadlock = Text(cards, "Deadlock", new Vector2(156, header), new Vector2(260, 40), "", 27, font, textMaterial);
            FromLeft(deadlock.rectTransform);
            deadlock.rectTransform.pivot = new Vector2(0, .5f);
            deadlock.alignment = TextAlignmentOptions.MidlineLeft;
            deadlock.color = profile.Deadlock;
            var track = Image(cards, "Time track", Vector2.zero, Vector2.zero, new Color32(64, 80, 88, 255), material);
            HorizontalStretch(track.rectTransform, 13, header, -336);
            track.rectTransform.anchoredPosition = new Vector2(-12, header);
            var progress = Image(track.transform, "Remaining time", Vector2.zero, Vector2.zero, profile.MaxReached, material);
            Stretch(progress.rectTransform);
            var time = Text(cards, "Seconds", new Vector2(-108, header), new Vector2(132, 50), "", 37, font, textMaterial);
            time.rectTransform.anchorMin = time.rectTransform.anchorMax = new Vector2(1, .5f);
            time.alignment = TextAlignmentOptions.MidlineRight;
            time.fontStyle = FontStyles.Bold;

            var current = Card(cards, "Current", 160, 232, 0, font, material, textMaterial);
            var stats = Text(current.transform, "Chain and overflow", new Vector2(0, -116), new Vector2(258, 46),
                "", 30, font, textMaterial);
            stats.fontStyle = FontStyles.Bold;
            var divider = Image(cards, "Divider", new Vector2(306, -9), new Vector2(3, 136), new Color32(217, 235, 238, 255), material);
            FromLeft(divider.rectTransform);
            var options = new HackCardView[5];
            for (int i = 0; i < options.Length; i++)
            {
                options[i] = Card(cards, "Option " + (i + 1), 415 + 181 * i, 159, i + 1, font, material, textMaterial);
                options[i].gameObject.SetActive(i < 3);
            }
            var result = Rect(body, "Result", Vector2.zero, new Vector2(820, 198));
            var title = Text(result, "Title", new Vector2(0, 36), new Vector2(820, 72), "", 52, font, textMaterial);
            title.fontStyle = FontStyles.Bold;
            var numbers = Text(result, "Numbers", new Vector2(0, -40), new Vector2(820, 52), "", 34, font, textMaterial);
            var candidate = Rect(view.transform, "Candidate hint", Vector2.zero, new Vector2(280, 65));
            var hint = Shape(candidate, "Hint frame", Vector2.zero, Vector2.zero, material);
            Stretch(hint.rectTransform);
            hint.Draw(HackingPanelGraphic.Shape.Panel, ink, profile.Accent);
            var prompt = Text(candidate, "Prompt", Vector2.zero, new Vector2(260, 48), "F  CONNECT", 32, font, textMaterial);
            prompt.fontStyle = FontStyles.Bold;

            SetValue(view, "_body", body.gameObject); SetValue(view, "_candidate", candidate.gameObject);
            SetValue(view, "_cards", cards.gameObject); SetValue(view, "_result", result.gameObject);
            SetValue(view, "_current", current); SetArray(view, "_options", options);
            SetValue(view, "_plate", plate); SetValue(view, "_stats", stats); SetValue(view, "_action", action);
            SetValue(view, "_time", time); SetValue(view, "_progress", progress); SetValue(view, "_track", track);
            SetValue(view, "_max", max); SetValue(view, "_deadlock", deadlock); SetValue(view, "_prompt", prompt);
            SetValue(view, "_resultTitle", title); SetValue(view, "_resultNumbers", numbers);
            result.gameObject.SetActive(false);
            candidate.gameObject.SetActive(false);
        }

        private static HackCardView Card(Transform parent, string name, float x, float width, int key,
            TMP_FontAsset font, Material material, Material textMaterial)
        {
            var root = Rect(parent, name, new Vector2(x, 0), new Vector2(width, 324));
            FromLeft(root);
            var view = root.gameObject.AddComponent<HackCardView>();
            var surface = Shape(root, name + " frame", Vector2.zero, Vector2.zero, material);
            HorizontalStretch(surface.rectTransform, 150, -9, 0);
            var center = new Vector2(key == 0 ? -43 : 0, -9);
            var glyph = Text(root, name + " number", center, new Vector2(104, 146), "", key == 0 ? 122 : 114, font, textMaterial);
            glyph.alignment = TextAlignmentOptions.Midline;
            glyph.fontStyle = FontStyles.Bold;
            glyph.richText = false;
            var symbol = Shape(root, name + " symbol", center, new Vector2(82, 82), material);
            SetValue(view, "_surface", surface); SetValue(view, "_glyph", glyph); SetValue(view, "_symbol", symbol);
            if (key == 0)
            {
                var arrow = Shape(root, "Direction", new Vector2(56, -9), new Vector2(60, 90), material);
                SetValue(view, "_direction", arrow);
            }
            else
            {
                var cap = Image(root, name + " keycap", new Vector2(0, -116), new Vector2(54, 45), new Color32(239, 245, 246, 255), material);
                var label = Text(root, name + " key", new Vector2(0, -116), new Vector2(54, 45), key.ToString(), 36, font, textMaterial);
                label.color = new Color32(13, 25, 34, 255);
                label.fontStyle = FontStyles.Bold;
                label.alignment = TextAlignmentOptions.Midline;
                SetValue(view, "_keycap", cap); SetValue(view, "_key", label);
            }
            view.Render(HackCard.Empty, key);
            return view;
        }

        private static void CreatePausePrefab(TMP_FontAsset font)
        {
            string path = UiPrefabs + "/PauseOverlay.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            var preview = EditorSceneManager.NewPreviewScene(); GameObject root = null;
            try
            {
                root = new GameObject("Pause Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                SceneManager.MoveGameObjectToScene(root, preview);
                var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 2000; canvas.enabled = false;
                var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
                var background = Rect(root.transform, "Blurred game", Vector2.zero, Vector2.zero).gameObject.AddComponent<RawImage>();
                Stretch(background.rectTransform); background.raycastTarget = false;
                var prompt = Text(root.transform, "Pause prompt", Vector2.zero, new Vector2(900, 200), "PAUSED", 42, font, null);
                prompt.characterSpacing = 8; prompt.color = new Color(.86f, .95f, 1);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { if (root != null) Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(preview); }
        }

        private static void ConfigureRenderers()
        {
            var shader = Required<Shader>("Assets/_Project/Shaders/UI/PauseBlur.shader");
            foreach (string quality in new[] { "Performant", "Balanced", "HighFidelity" })
            {
                string path = "Assets/_Project/Settings/URP-" + quality + "-Renderer.asset";
                var renderer = Required<ScriptableRendererData>(path);
                var features = renderer.rendererFeatures.OfType<PauseBlurRendererFeature>().ToArray();
                if (features.Length > 1) throw new InvalidOperationException("Duplicate pause feature: " + path);
                var feature = features.Length == 1 ? features[0] : ScriptableObject.CreateInstance<PauseBlurRendererFeature>();
                if (features.Length == 0)
                {
                    feature.name = "UNOMATA Pause Blur";
                    AssetDatabase.AddObjectToAsset(feature, renderer); renderer.rendererFeatures.Add(feature);
                }
                SetValue(feature, "_shader", shader); feature.SetActive(true); feature.Create();
                var serialized = new SerializedObject(renderer); var map = serialized.FindProperty("m_RendererFeatureMap");
                map.arraySize = renderer.rendererFeatures.Count;
                for (int i = 0; i < renderer.rendererFeatures.Count; i++)
                {
                    long localId = 0;
                    if (renderer.rendererFeatures[i] != null)
                        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(renderer.rendererFeatures[i], out string ignored, out localId);
                    map.GetArrayElementAtIndex(i).longValue = localId;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo(); renderer.SetDirty();
                EditorUtility.SetDirty(renderer); AssetDatabase.SaveAssetIfDirty(renderer);
            }
        }

        private static Material PanelMaterial()
        {
            string path = Materials + "/HologramPanel.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Required<Shader>("Assets/_Project/Shaders/UI/HologramPanel.shader")) { name = "HologramPanel" };
            AssetDatabase.CreateAsset(material, path); return material;
        }
        private static Material TextMaterial(TMP_FontAsset font)
        {
            string path = Materials + "/HologramText.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(font.material) { name = "HologramText", shader = Required<Shader>("Assets/_Project/Shaders/UI/HologramText.shader") };
            material.renderQueue = 4001;
            AssetDatabase.CreateAsset(material, path); return material;
        }
        private static RectTransform Rect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var obj = new GameObject(name, typeof(RectTransform)); obj.transform.SetParent(parent, false);
            var rect = (RectTransform)obj.transform; rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = size; rect.anchoredPosition = position; return rect;
        }
        private static Image Image(Transform parent, string name, Vector2 position, Vector2 size, Color color, Material material)
        {
            var graphic = Rect(parent, name, position, size).gameObject.AddComponent<Image>();
            graphic.color = color; graphic.material = material; graphic.raycastTarget = false; return graphic;
        }
        private static TextMeshProUGUI Text(Transform parent, string name, Vector2 position, Vector2 size, string text,
            float fontSize, TMP_FontAsset font, Material material)
        {
            var label = Rect(parent, name, position, size).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font; if (material != null) label.fontSharedMaterial = material;
            label.fontSize = fontSize; label.text = text; label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false; label.overflowMode = TextOverflowModes.Overflow; label.raycastTarget = false;
            label.color = new Color(.9f, .95f, 1); return label;
        }
        private static void Stretch(RectTransform rect)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        private static void HorizontalStretch(RectTransform rect, float height, float y, float widthOffset)
        { rect.anchorMin = new Vector2(0, .5f); rect.anchorMax = new Vector2(1, .5f); rect.sizeDelta = new Vector2(widthOffset, height); rect.anchoredPosition = new Vector2(0, y); }
        private static T Required<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing asset: " + path);
        private static T Asset<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path); if (asset != null) return asset;
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) throw new InvalidOperationException("Wrong asset type: " + path);
            asset = ScriptableObject.CreateInstance<T>(); AssetDatabase.CreateAsset(asset, path); return asset;
        }
        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            if (!path.StartsWith("Assets/_Project/", StringComparison.Ordinal)) throw new InvalidOperationException("Folder outside project assets.");
            string parent = Path.GetDirectoryName(path).Replace('\\', '/'); EnsureFolder(parent);
            string guid = AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
            if (AssetDatabase.GUIDToAssetPath(guid) != path) throw new InvalidOperationException("Unexpected asset folder path.");
        }
        private static void SetValue(Object target, string name, Object value)
        {
            var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(name) ?? throw new InvalidOperationException("Missing field " + name);
            property.objectReferenceValue = value; serialized.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(target);
            if (PrefabUtility.IsPartOfPrefabInstance(target)) PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }
        private static void SetArray(Object target, string name, Object[] values)
        {
            var serialized = new SerializedObject(target); var property = serialized.FindProperty(name);
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            serialized.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(target);
        }
    }
}
