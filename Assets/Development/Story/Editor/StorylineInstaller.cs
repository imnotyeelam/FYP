using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Fyp.Development.EnvironmentV2.Production;
using Fyp.Development.Progress;
using Fyp.Development.Recursion;

namespace Fyp.Development.Story.EditorTools
{
    /// <summary>One-shot installer for the main storyline in CozyWoodland_Production (no menu item; run once via
    /// Unity MCP). Refuses Play Mode, a dirty scene, the wrong scene or a second run. Creates only story objects
    /// and cinematic anchors, and edits the Final Portal ending text; gameplay objects are only referenced.</summary>
    public static class StorylineInstaller
    {
        const string ScenePath = "Assets/Scenes/CozyWoodland_Production.unity";
        const string BackupDir = "LocalBackups/Storyline_e197d09";

        public static string Install()
        {
            if (Application.isPlaying) return "Refused: exit Play Mode first.";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) return "Refused: active scene is " + scene.path;
            if (scene.isDirty) return "Refused: scene has unsaved changes.";
            var gameplay = GameObject.Find("Production_Gameplay");
            if (gameplay == null) return "Refused: Production_Gameplay missing.";
            if (gameplay.transform.Find("Story") != null || GameObject.Find("StoryCanvas") != null) return "Refused: storyline already installed.";

            // The only checkpoint: the scene as committed at e197d09.
            Directory.CreateDirectory(BackupDir);
            File.Copy(ScenePath, Path.Combine(BackupDir, "CozyWoodland_Production_preStoryline.unity"), true);

            var font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/Font/Vanilla Caramel SDF.asset");
            var paper = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Bamao/BamaoUIPack/Sprites/Button/Popup_paper_bg.png");

            // ---- world anchors
            var story = new GameObject("Story").transform;
            story.SetParent(gameplay.transform, false);
            var anchors = new GameObject("CinematicAnchors").transform; anchors.SetParent(story, false);
            Transform A(string name, Vector3 at, Vector3 look)
            {
                var t = new GameObject(name).transform; t.SetParent(anchors, false);
                t.position = at; t.rotation = Quaternion.LookRotation(look - at); return t;
            }
            Transform P(string name, Vector3 at)
            {
                var t = new GameObject(name).transform; t.SetParent(anchors, false); t.position = at; return t;
            }
            var shots = new[]
            {
                A("Opening_1_Woodland_Start", new Vector3(62f, 58f, 104f), new Vector3(0f, 0f, -6f)),
                A("Opening_1_Woodland_End", new Vector3(48f, 46f, 86f), new Vector3(0f, 0f, -8f)),
                A("Opening_2_TreeSanctuary_Start", new Vector3(-14f, 11f, 9f), new Vector3(20f, 6f, -24f)),
                A("Opening_2_TreeSanctuary_End", new Vector3(-9f, 9.5f, 4f), new Vector3(22f, 7f, -26f)),
                A("Opening_3_BrokenPortal_Start", new Vector3(0.2f, 6.5f, 9f), new Vector3(0f, 6f, -12f)),
                A("Opening_3_BrokenPortal_End", new Vector3(0.2f, 5.6f, 5f), new Vector3(0f, 6.2f, -12f)),
            };
            var ending = A("Ending_PortalTreeSanctuary", new Vector3(-16f, 9f, 11f), new Vector3(10f, 6f, -20f));
            var sanctuary = P("SanctuaryCentre", new Vector3(0f, 0f, -10f));
            var tree = P("Focus_AncientTree", new Vector3(33f, 9f, -31f));
            var ruin1Gate = P("Focus_SkywardEntrance", new Vector3(3f, 4.5f, -53.8f));
            var ruin2Gate = P("Focus_TidewellEntrance", new Vector3(-45f, 2.6f, -25.5f));
            var portal = P("Focus_BrokenPortal", new Vector3(0f, 6f, -12f));
            var farmView = GameObject.Find("Region_MagicFarm/Gameplay/Ruin02_MagicalFarm/FarmCameraView");

            // ---- story canvas
            var canvasGo = new GameObject("StoryCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 40;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            var root = canvasGo.transform;

            var hudRt = StoryUi.Rect("ObjectiveHud", root, new Vector2(.012f, .855f), new Vector2(.235f, .985f));
            hudRt.pivot = new Vector2(0f, 1f); hudRt.offsetMin = hudRt.offsetMax = Vector2.zero;
            var hud = hudRt.gameObject.AddComponent<StoryObjectiveHud>(); hud.font = font; hud.panelSprite = paper; hud.Build();

            var dlgRt = StoryUi.Rect("Dialogue", root, Vector2.zero, Vector2.one);
            var dialogue = dlgRt.gameObject.AddComponent<StoryDialogueView>();
            dialogue.font = font; dialogue.panelSprite = paper;
            dialogue.Build(); dialogue.group.alpha = 0f; dlgRt.gameObject.SetActive(false);

            var bookRt = StoryUi.Rect("Storybook", root, Vector2.zero, Vector2.one);
            var book = bookRt.gameObject.AddComponent<StorybookView>();
            book.font = font;
            book.Build(); bookRt.gameObject.SetActive(false);

            var camRt = StoryUi.Rect("CinematicOverlay", root, Vector2.zero, Vector2.one);
            var storyCam = camRt.gameObject.AddComponent<StoryCamera>();
            storyCam.font = font;
            storyCam.Build(); storyCam.fade.gameObject.SetActive(false); storyCam.skipPrompt.gameObject.SetActive(false);

            var mainCam = GameObject.Find("Main Camera");
            storyCam.cam = mainCam.GetComponent<Camera>();
            storyCam.follow = mainCam.GetComponent<CwpThirdPersonCamera>();
            var player = storyCam.follow.target;
            storyCam.player = player;

            // ---- director
            var director = story.gameObject.AddComponent<StoryDirector>();
            director.pages = StoryScript.DefaultPages();
            for (int i = 0; i < director.pages.Length; i++)
                director.pages[i].image = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Images/" + (i + 1) + ".png");
            director.events = StoryScript.DefaultEvents();
            foreach (var e in director.events)
            {
                if (e.id == StoryScript.A_Sanctuary) { e.lookDuring = tree; e.lookAfter = ruin1Gate; }
                else if (e.id == StoryScript.C_Ruin1Complete) { e.lookDuring = ruin1Gate; e.lookAfter = ruin2Gate; }
                else if (e.id == StoryScript.E_FarmArrival) e.poseDuring = farmView != null ? farmView.transform : null;
                else if (e.id == StoryScript.F_Ruin2Complete) { e.lookDuring = ruin2Gate; e.lookAfter = portal; }
                else if (e.id == StoryScript.G_FinalPortal) e.lookDuring = portal;
            }
            director.openingShots = shots;
            director.endingPose = ending;
            director.sanctuaryCentre = sanctuary;
            director.storybook = book; director.dialogue = dialogue; director.hud = hud; director.storyCamera = storyCam;
            director.player = player;
            director.progress = Object.FindFirstObjectByType<FragmentProgressTracker>(FindObjectsInactive.Include);
            director.finalPortal = Object.FindFirstObjectByType<FinalPortalSequence>(FindObjectsInactive.Include);
            director.interactionManager = Object.FindFirstObjectByType<InteractionHintManager>(FindObjectsInactive.Include);
            director.ruin1Book = Object.FindFirstObjectByType<AncientSpellbookUI>(FindObjectsInactive.Include);
            director.bridge = Object.FindFirstObjectByType<BridgePracticeController>(FindObjectsInactive.Include);
            director.jump = Object.FindFirstObjectByType<Ruin01MagicJumpController>(FindObjectsInactive.Include);
            director.ruin2Book = Object.FindFirstObjectByType<Ruin02SpellbookUI>(FindObjectsInactive.Include);
            director.staffPractice = Object.FindFirstObjectByType<Ruin02PracticeController>(FindObjectsInactive.Include);
            director.staffRestoration = Object.FindFirstObjectByType<Ruin02AirRestoration>(FindObjectsInactive.Include);
            director.harvest = Object.FindFirstObjectByType<Ruin02HarvestConsole>(FindObjectsInactive.Include);

            // ---- Final Portal completion screen text (existing panel and Continue Exploring button)
            var fps = director.finalPortal;
            if (fps != null)
            {
                var so = new SerializedObject(fps);
                so.FindProperty("title").stringValue = "THE BROKEN PORTAL";
                so.FindProperty("story").stringValue = "<size=125%>Magic Restored</size>\n\n<i>\"" + StoryScript.Theme + "\"</i>\n\nFragments Collected: 2/2";
                so.FindProperty("footer").stringValue = "Main Adventure Completed";
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            string missing = "";
            if (director.progress == null) missing += " progress";
            if (director.finalPortal == null) missing += " finalPortal";
            if (director.ruin1Book == null) missing += " ruin1Book";
            if (director.bridge == null) missing += " bridge";
            if (director.jump == null) missing += " jump";
            if (director.ruin2Book == null) missing += " ruin2Book";
            if (director.staffPractice == null) missing += " staffPractice";
            if (director.staffRestoration == null) missing += " staffRestoration";
            if (director.harvest == null) missing += " harvest";
            if (farmView == null) missing += " farmView";
            foreach (var p in director.pages) if (p.image == null) missing += " pageImage";
            return "Installed. saved=" + saved + " player=" + (player != null ? player.name : "null") + " missing:" + (missing == "" ? " none" : missing);
        }

        /// <summary>Presentation update (8 Dec 2026): automatic playback, feathered storybook, no buttons or counters.
        /// Rebuilds the three story views in place and samples each illustration's paper colour. Run once.</summary>
        public static string ApplyPresentationUpdate()
        {
            if (Application.isPlaying) return "Refused: exit Play Mode first.";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) return "Refused: active scene is " + scene.path;
            if (scene.isDirty) return "Refused: scene has unsaved changes.";
            var directorGo = GameObject.Find("Production_Gameplay/Story");
            var director = directorGo != null ? directorGo.GetComponent<StoryDirector>() : null;
            if (director == null) return "Refused: storyline not installed.";
            var book = director.storybook; var dialogue = director.dialogue; var storyCam = director.storyCamera;
            if (book.feather != null) return "Refused: presentation update already applied.";

            void Remove(Transform parent, params string[] names)
            {
                foreach (var n in names) { var t = parent.Find(n); if (t != null) Object.DestroyImmediate(t.gameObject); }
            }
            Remove(book.transform, "PreviousButton", "NextButton", "SkipButton", "PageIndicator", "PageTitle");
            var panel = dialogue.transform.Find("Panel");
            if (panel != null) Remove(panel, "SpeakerPlate", "PreviousButton", "NextButton", "SkipButton", "Progress");
            Remove(storyCam.transform, "CinematicSkip");

            // Paper colour of each illustration, from the outer band of the original PNG (asset untouched).
            Color sum = Color.black; int count = 0;
            for (int i = 0; i < director.pages.Length; i++)
            {
                string path = "Assets/Images/" + (i + 1) + ".png";
                var tex = new Texture2D(2, 2);
                if (!File.Exists(path) || !tex.LoadImage(File.ReadAllBytes(path))) { Object.DestroyImmediate(tex); continue; }
                int w = tex.width, h = tex.height, band = Mathf.Max(2, Mathf.RoundToInt(h * .012f));
                Color c = Color.black; int n = 0;
                for (int x = 0; x < w; x += 4) for (int y = 0; y < band; y++) { c += tex.GetPixel(x, y); c += tex.GetPixel(x, h - 1 - y); n += 2; }
                for (int y = 0; y < h; y += 4) for (int x = 0; x < band; x++) { c += tex.GetPixel(x, y); c += tex.GetPixel(w - 1 - x, y); n += 2; }
                Object.DestroyImmediate(tex);
                c /= n; c.a = 1f;
                director.pages[i].paper = c; sum += c; count++;
            }
            if (count > 0) { sum /= count; sum.a = 1f; book.background = sum; }

            book.gameObject.SetActive(true); book.Build(); book.gameObject.SetActive(false);
            dialogue.gameObject.SetActive(true); dialogue.Build(); dialogue.group.alpha = 0f; dialogue.gameObject.SetActive(false);
            storyCam.Build(); storyCam.fade.gameObject.SetActive(false); storyCam.skipPrompt.gameObject.SetActive(false);
            EditorUtility.SetDirty(director); EditorUtility.SetDirty(book); EditorUtility.SetDirty(dialogue); EditorUtility.SetDirty(storyCam);
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            string papers = ""; foreach (var p in director.pages) papers += " #" + ColorUtility.ToHtmlStringRGB(p.paper);
            return "Updated. saved=" + saved + " paper:" + papers + " default #" + ColorUtility.ToHtmlStringRGB(book.background);
        }
    }
}
