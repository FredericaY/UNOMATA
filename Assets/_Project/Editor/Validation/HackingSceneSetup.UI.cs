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
                var body = Rect(root.transform, "Panel", Vector2.zero, new Vector2(900, 360));
                Image(body, "Background", Vector2.zero, new Vector2(900, 360), new Color(.016f, .036f, .055f, .92f), panelMaterial);
                var border = Image(body, "Top edge", new Vector2(0, 179), new Vector2(900, 3), profile.Accent, panelMaterial);
                Image(body, "Bottom edge", new Vector2(0, -179), new Vector2(900, 2), new Color(.25f, .66f, .8f, .5f), panelMaterial);
                Image(body, "Left edge", new Vector2(-449, 0), new Vector2(2, 360), profile.Accent * .65f, panelMaterial);
                Image(body, "Right edge", new Vector2(449, 0), new Vector2(2, 360), profile.Accent * .65f, panelMaterial);
                var status = Text(body, "Status", new Vector2(-184, 145), new Vector2(488, 36), "LINK ACTIVE", 28, font, textMaterial);
                status.alignment = TextAlignmentOptions.MidlineLeft; status.color = profile.Accent;
                var time = Text(body, "Time", new Vector2(336, 145), new Vector2(180, 38), "20.0s", 32, font, textMaterial);
                time.alignment = TextAlignmentOptions.MidlineRight;
                Image(body, "Header rule", new Vector2(0, 117), new Vector2(850, 1), new Color(.3f, .55f, .65f, .5f), panelMaterial);
                var cards = Rect(body, "Cards", Vector2.zero, new Vector2(900, 230));
                var current = Card(cards, "Current", new Vector2(-338, 0), 164, 0, font, panelMaterial, textMaterial);
                var options = new HackCardView[5];
                for (int i = 0; i < options.Length; i++) options[i] = Card(cards, "Option " + (i + 1), new Vector2(-150 + i * 136, 0), 124, i + 1, font, panelMaterial, textMaterial);
                var chain = Text(body, "Chain", new Vector2(-337, -131), new Vector2(175, 27), "CHAIN 0", 22, font, textMaterial);
                chain.alignment = TextAlignmentOptions.MidlineLeft;
                var pool = Text(body, "Pool", new Vector2(-88, -131), new Vector2(302, 27), "BASE 10 / MAX 10", 21, font, textMaterial);
                var direction = Text(body, "Direction", new Vector2(129, -131), new Vector2(146, 27), "ASC +1", 21, font, textMaterial);
                var overflow = Text(body, "Overflow", new Vector2(323, -131), new Vector2(217, 27), "OVERFLOW +0", 20, font, textMaterial);
                var track = Image(body, "Progress track", new Vector2(-128, -160), new Vector2(594, 8), new Color(.1f, .18f, .22f), panelMaterial);
                var progress = Image(track.transform, "Progress", Vector2.zero, Vector2.zero, profile.Accent, panelMaterial);
                Stretch(progress.rectTransform);
                var marker = Image(track.transform, "Base marker", Vector2.zero, new Vector2(2, 14), Color.white, panelMaterial).rectTransform;
                marker.anchorMin = marker.anchorMax = new Vector2(1, .5f);
                var action = Text(body, "Action", new Vector2(307, -160), new Vector2(244, 24), "F  RELEASE", 20, font, textMaterial);
                var result = Rect(body, "Result", new Vector2(0, 0), new Vector2(820, 198));
                var resultTitle = Text(result, "Title", new Vector2(0, 28), new Vector2(820, 65), "LINK COMPLETE", 40, font, textMaterial);
                var resultNumbers = Text(result, "Numbers", new Vector2(0, -36), new Vector2(820, 50), "H 1.00 / OVERFLOW +0", 28, font, textMaterial);
                var candidate = Rect(root.transform, "Candidate hint", Vector2.zero, new Vector2(280, 58));
                Image(candidate, "Background", Vector2.zero, new Vector2(280, 58), new Color(.015f, .065f, .09f, .94f), panelMaterial);
                Image(candidate, "Edge", new Vector2(-139, 0), new Vector2(3, 58), profile.Accent, panelMaterial);
                Text(candidate, "Prompt", Vector2.zero, new Vector2(260, 48), "F  CONNECT", 28, font, textMaterial);
                SetValue(view, "_body", body.gameObject); SetValue(view, "_candidate", candidate.gameObject);
                SetValue(view, "_cards", cards.gameObject); SetValue(view, "_result", result.gameObject);
                SetValue(view, "_current", current); SetArray(view, "_options", options);
                SetValue(view, "_status", status); SetValue(view, "_time", time); SetValue(view, "_chain", chain); SetValue(view, "_pool", pool);
                SetValue(view, "_direction", direction); SetValue(view, "_overflow", overflow); SetValue(view, "_action", action);
                SetValue(view, "_resultTitle", resultTitle); SetValue(view, "_resultNumbers", resultNumbers);
                SetValue(view, "_progress", progress); SetValue(view, "_border", border); SetValue(view, "_baseMarker", marker);
                result.gameObject.SetActive(false);
                if (PrefabUtility.SaveAsPrefabAsset(root, path) == null) throw new InvalidOperationException("Hacking panel prefab save failed.");
            }
            finally { if (root != null) Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(preview); }
        }

        private static HackCardView Card(Transform parent, string name, Vector2 position, float width, int key,
            TMP_FontAsset font, Material panelMaterial, Material textMaterial)
        {
            var root = Rect(parent, name, position, new Vector2(width, 198));
            var view = root.gameObject.AddComponent<HackCardView>();
            var background = Image(root, "Surface", new Vector2(0, 14), new Vector2(width, 166), new Color(.04f, .08f, .12f, .96f), panelMaterial);
            HorizontalStretch(background.rectTransform, 166, 14, 0);
            var accent = Image(root, "Color strip", new Vector2(0, 96), new Vector2(width, 3), new Color(.35f, .75f, 1), panelMaterial);
            HorizontalStretch(accent.rectTransform, 3, 96, 0);
            var type = Text(root, "Type", new Vector2(0, 72), new Vector2(width - 16, 24), "SIGNAL", 19, font, textMaterial);
            HorizontalStretch(type.rectTransform, 24, 72, -16);
            var glyph = Text(root, "Glyph", new Vector2(0, 10), new Vector2(width - 16, 110), "-", 66, font, textMaterial);
            HorizontalStretch(glyph.rectTransform, 110, 10, -16); glyph.richText = false;
            Image(root, "Keycap", new Vector2(0, -87), new Vector2(key == 0 ? 116 : 56, 28), new Color(.13f, .21f, .26f, .97f), panelMaterial);
            var keyText = Text(root, "Key", new Vector2(0, -87), new Vector2(key == 0 ? 112 : 52, 28), key == 0 ? "CURRENT" : key.ToString(), 20, font, textMaterial);
            SetValue(view, "_background", background); SetValue(view, "_accent", accent); SetValue(view, "_type", type);
            SetValue(view, "_glyph", glyph); SetValue(view, "_key", keyText);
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
