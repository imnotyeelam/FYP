using Fyp.Development.Progress;
using Fyp.Development.Recovery;
using Fyp.Development.Recursion;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Fyp.Development.Story.Editor
{
    /// <summary>
    /// One-shot scene wiring for the v1.3.0 playtest usability refinements (handover sections 90-91). No menu items:
    /// invoke deliberately. Each step is Undo-registered and refuses Play Mode, a dirty scene or a second run.
    /// - InstallControlsTutorial: StoryCanvas/ControlsTutorial card, assigned to StoryDirector.controlsTutorial.
    /// - InstallRecoveryPanel: Production_Gameplay/DeveloperRecovery (hidden Developer &amp; Recovery panel; its UI is
    ///   built at runtime) with a Main Hub safe-spawn marker at the player's start pose and explicit references to the
    ///   existing travel objects, teleport manager, story director and progress tracker.
    /// </summary>
    public static class UsabilityRefinementInstaller
    {
        const string ScenePath = "Assets/Scenes/CozyWoodland_Production.unity";
        const string FontPath = "Assets/Font/Vanilla Caramel SDF.asset";
        const string PaperPath = "Assets/Bamao/BamaoUIPack/Sprites/Button/Popup_paper_bg.png";
        const string ButtonPath = "Assets/Development/UI/Sprites/UI_ButtonMoss.png"; // shared Finish/Replay button sprite

        static string Precheck(out UnityEngine.SceneManagement.Scene scene)
        {
            scene = EditorSceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Refused: Play Mode.";
            if (scene.path != ScenePath) return "Refused: open " + ScenePath + ".";
            if (scene.isDirty) return "Refused: scene has unsaved changes.";
            return null;
        }

        public static string InstallControlsTutorial()
        {
            string refused = Precheck(out var scene);
            if (refused != null) return refused;
            var canvas = GameObject.Find("StoryCanvas");
            var director = Object.FindFirstObjectByType<StoryDirector>(FindObjectsInactive.Include);
            if (canvas == null || director == null) return "Refused: StoryCanvas or StoryDirector missing.";
            if (canvas.transform.Find("ControlsTutorial") != null) return "Refused: already installed.";
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            var paper = AssetDatabase.LoadAssetAtPath<Sprite>(PaperPath);
            var button = AssetDatabase.LoadAssetAtPath<Sprite>(ButtonPath);
            if (font == null || paper == null || button == null) return "Refused: font or sprite missing.";

            // Full-screen controls card, last sibling so it draws above the HUD and dialogue.
            var tutRt = StoryUi.Rect("ControlsTutorial", canvas.transform, Vector2.zero, Vector2.one);
            Undo.RegisterCreatedObjectUndo(tutRt.gameObject, "Add controls tutorial");
            var tutorial = tutRt.gameObject.AddComponent<ControlsTutorialView>();
            tutorial.font = font; tutorial.panelSprite = paper; tutorial.buttonSprite = button;
            tutorial.Build();
            tutRt.SetAsLastSibling();
            Undo.RecordObject(director, "Assign controls tutorial");
            director.controlsTutorial = tutorial;
            EditorUtility.SetDirty(director);
            EditorSceneManager.MarkSceneDirty(scene);
            return "Installed: StoryCanvas/ControlsTutorial; StoryDirector assigned (scene not saved).";
        }

        public static string InstallRecoveryPanel()
        {
            string refused = Precheck(out var scene);
            if (refused != null) return refused;
            var gameplay = GameObject.Find("Production_Gameplay");
            if (gameplay == null) return "Refused: Production_Gameplay missing.";
            if (gameplay.transform.Find("DeveloperRecovery") != null) return "Refused: already installed.";

            var director = Object.FindFirstObjectByType<StoryDirector>(FindObjectsInactive.Include);
            var teleport = Object.FindFirstObjectByType<TeleportManager>(FindObjectsInactive.Include);
            var progress = Object.FindFirstObjectByType<FragmentProgressTracker>(FindObjectsInactive.Include);
            var devPanel = Object.FindFirstObjectByType<RuinDeveloperPanel>(FindObjectsInactive.Include);
            RuinEntrance toRuin1 = null, toRuin2 = null;
            foreach (var e in Object.FindObjectsByType<RuinEntrance>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (e.name == "Hub_Ruin01_Gateway") toRuin1 = e;
                else if (e.name == "Hub_Ruin02_Gateway") toRuin2 = e;
            }
            Ruin02FarmAccess toFarm = null;
            foreach (var f in Object.FindObjectsByType<Ruin02FarmAccess>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!f.isFarmReturn) toFarm = f;
            Ruin03TravelStone toRuin3 = null;
            foreach (var s in Object.FindObjectsByType<Ruin03TravelStone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (s.requireMainStory) toRuin3 = s;
            if (director == null || director.player == null || teleport == null || teleport.player == null || progress == null ||
                toRuin1 == null || toRuin2 == null || toFarm == null || toRuin3 == null)
                return "Refused: a required travel, player or progress reference is missing.";
            var player = teleport.player;
            var movement = player.GetComponent<PlayerMovement>();
            var controller = player.GetComponent<CharacterController>();
            var camera = Object.FindFirstObjectByType<Fyp.Development.EnvironmentV2.Production.CwpThirdPersonCamera>(FindObjectsInactive.Include);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            var paper = AssetDatabase.LoadAssetAtPath<Sprite>(PaperPath);
            var button = AssetDatabase.LoadAssetAtPath<Sprite>(ButtonPath);
            if (movement == null || controller == null || camera == null || font == null || paper == null || button == null)
                return "Refused: player components, camera, font or sprite missing.";

            var go = new GameObject("DeveloperRecovery");
            Undo.RegisterCreatedObjectUndo(go, "Add Developer & Recovery panel");
            go.transform.SetParent(gameplay.transform, false);
            // Main Hub safe spawn: the adventure's own start pose (walkable by construction).
            var hubSpawn = new GameObject("Recovery_HubSpawn").transform;
            hubSpawn.SetParent(go.transform, false);
            hubSpawn.SetPositionAndRotation(player.position, player.rotation);

            var panel = go.AddComponent<DeveloperRecoveryPanel>();
            panel.font = font; panel.panelSprite = paper; panel.buttonSprite = button;
            panel.player = player; panel.playerMovement = movement; panel.characterController = controller;
            panel.cameraFollow = camera; panel.teleportManager = teleport;
            panel.story = director; panel.progress = progress; panel.jump = director.jump; panel.editorDeveloperPanel = devPanel;
            panel.hubSpawn = hubSpawn; panel.hubToRuin1 = toRuin1; panel.hubToRuin2 = toRuin2; panel.ruin2ToFarm = toFarm; panel.hubToRuin3 = toRuin3;
            EditorSceneManager.MarkSceneDirty(scene);
            return $"Installed: Production_Gameplay/DeveloperRecovery (hub spawn {hubSpawn.position}); travel: {toRuin1.name}, {toRuin2.name}, {toFarm.name}, {toRuin3.name} (scene not saved).";
        }
    }
}
