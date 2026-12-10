using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Fyp.Development.Story.EditorTools
{
    /// <summary>Builds (or rebuilds) Assets/Scenes/MainMenu.unity from the static background, reusing the Guardian's
    /// Blessing button style and the Vanilla Caramel title font from the production scene, and sets the build order
    /// MainMenu (0), CozyWoodland_Production (1). Run with the production scene open, saved, outside Play Mode.
    /// The production scene itself is not modified.</summary>
    public static class MainMenuSceneBuilder
    {
        const string GameScenePath = "Assets/Scenes/CozyWoodland_Production.unity";
        const string MenuScenePath = "Assets/Scenes/MainMenu.unity";
        const string BackgroundPath = "Assets/Development/UI/MainMenu/MenuPage.png";

        [MenuItem("Tools/FYP/Main Menu/Build Main Menu Scene")]
        static void Menu() => Debug.Log(Build());

        public static string Build()
        {
            if (Application.isPlaying) return "Refused: exit Play Mode first.";
            var game = EditorSceneManager.GetActiveScene();
            if (game.path != GameScenePath) return "Refused: open " + GameScenePath + " first.";
            if (game.isDirty) return "Refused: production scene has unsaved changes.";
            var blessing = Object.FindFirstObjectByType<AncientTreeBlessing>(FindObjectsInactive.Include);
            if (blessing == null || blessing.replayButton == null || blessing.titleText == null) return "Refused: ending button/font template missing.";

            var importer = (TextureImporter)AssetImporter.GetAtPath(BackgroundPath);
            if (importer == null) return "Refused: " + BackgroundPath + " missing.";
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false; importer.maxTextureSize = 2048; importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BackgroundPath);

            var menu = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(menu);

            var cam = new GameObject("Main Camera").AddComponent<Camera>();
            cam.tag = "MainCamera"; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.cullingMask = 0;
            new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(InputSystemUIInputModule));

            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;

            var root = Rect("Menu", canvasGo.transform, Vector2.zero, Vector2.one);
            var group = root.gameObject.AddComponent<CanvasGroup>();

            // Full-screen, aspect preserved: envelope the screen (edges crop on other aspect ratios, never stretched).
            var bg = Rect("Background", root, new Vector2(.5f, .5f), new Vector2(.5f, .5f));
            var img = bg.gameObject.AddComponent<Image>(); img.sprite = sprite; img.raycastTarget = false;
            var fit = bg.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = sprite != null ? sprite.rect.width / sprite.rect.height : 16f / 9f;

            // Title in the open sky between the two trees (the image has no title).
            var title = Rect("Title", root, new Vector2(.2f, .76f), new Vector2(.8f, .93f)).gameObject.AddComponent<TextMeshProUGUI>();
            title.font = blessing.titleText.font; title.text = "The Broken Portal"; title.fontStyle = FontStyles.Bold;
            title.alignment = TextAlignmentOptions.Center; title.textWrappingMode = TextWrappingModes.NoWrap;
            title.enableAutoSizing = true; title.fontSizeMin = 60; title.fontSizeMax = 120;
            title.color = new Color(.99f, .95f, .86f, 1f);
            title.outlineWidth = .2f; title.outlineColor = new Color32(58, 38, 20, 235);
            title.raycastTarget = false;

            // Buttons on the lower meadow, centred over the stone path.
            var start = Button(blessing.replayButton.gameObject, root, "StartButton", "Start Adventure", .17f, .25f);
            var exit = Button(blessing.replayButton.gameObject, root, "ExitButton", "Exit Game", .07f, .15f);

            var controller = new GameObject("MainMenu").AddComponent<MainMenu>();
            controller.group = group; controller.startButton = start; controller.exitButton = exit;

            bool saved = EditorSceneManager.SaveScene(menu, MenuScenePath);
            EditorSceneManager.CloseScene(menu, true);
            SceneManager.SetActiveScene(game);

            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(MenuScenePath, true), new EditorBuildSettingsScene(GameScenePath, true) };
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path != MenuScenePath && s.path != GameScenePath) scenes.Add(new EditorBuildSettingsScene(s.path, false));
            EditorBuildSettings.scenes = scenes.ToArray();
            return $"MainMenu scene saved={saved}; build order: {string.Join(", ", scenes.ConvertAll(s => System.IO.Path.GetFileNameWithoutExtension(s.path) + (s.enabled ? "" : " (off)")))}";
        }

        static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        static Button Button(GameObject template, Transform parent, string name, string label, float yMin, float yMax)
        {
            var go = Object.Instantiate(template, parent);
            go.name = name; go.SetActive(true);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(.41f, yMin); rt.anchorMax = new Vector2(.59f, yMax); rt.offsetMin = rt.offsetMax = Vector2.zero;
            var b = go.GetComponent<Button>();
            for (int i = b.onClick.GetPersistentEventCount() - 1; i >= 0; i--) UnityEditor.Events.UnityEventTools.RemovePersistentListener(b.onClick, i);
            b.interactable = true;
            var text = go.GetComponentInChildren<TMP_Text>(true);
            if (text != null) text.text = label;
            return b;
        }
    }
}
