using UnityEngine;
using UnityEngine.SceneManagement;

namespace Fyp.Development.Story
{
    /// <summary>
    /// Explicit scene navigation. Build order: 0 MainMenu, 1 CozyWoodland_Production.
    /// StartAdventure and Replay load the game scene, whose StoryDirector starts the opening storybook; loading it
    /// resets every gameplay, narrative, lighting and visual state (no persistence exists). ReturnToMainMenu loads
    /// MainMenu. Kept across loads on purpose: the in-memory participant code (AIParticipantAccess) and the backend
    /// status tracker. Server-side AI quotas are never touched. Methods return false when the scene cannot be loaded,
    /// so the caller can hand control back instead of leaving the player on a dead screen.
    /// </summary>
    public static class GameFlow
    {
        public const string MainMenuScene = "MainMenu";
        public const string GameScene = "CozyWoodland_Production";

        public static bool StartAdventure() => Load(GameScene);
        public static bool Replay() => Load(GameScene);
        /// <summary>Ends the participant's session: the in-memory access code is cleared (several participants may
        /// share one computer), so the next Start Adventure asks for a code again. Server-side quotas are untouched.
        /// Replay keeps the code.</summary>
        public static bool ReturnToMainMenu()
        {
            if (!Application.CanStreamedLevelBeLoaded(MainMenuScene)) return Load(MainMenuScene);
            Fyp.Development.AI.AIParticipantAccess.Clear();
            return Load(MainMenuScene);
        }

        static bool Load(string scene)
        {
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogWarning($"[GameFlow] Scene '{scene}' is not in Build Settings.");
                return false;
            }
            // Static state that would otherwise survive the load.
            Time.timeScale = 1f;
            CursorManager.allowCursorLock = true;
            SceneManager.LoadScene(scene, LoadSceneMode.Single);
            return true;
        }
    }
}
