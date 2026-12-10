using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Fyp.Development.Story
{
    /// <summary>
    /// Integration point between end screens and the (future) Main Menu. Replay starts a genuinely new game by
    /// reloading the active scene, so all gameplay, narrative and temporary lighting state return to their saved
    /// scene values (no persistence exists). Main Menu calls the handler a future menu registers; until one exists
    /// it falls back to Replay, which begins at the opening storybook. Both return false when no reload is
    /// possible, so the caller can hand control back to the player instead of leaving them on a dead screen.
    /// </summary>
    public static class GameFlow
    {
        /// <summary>Set by the future Main Menu system. Return true if it took over.</summary>
        public static Func<bool> MainMenuHandler;

        public static bool HasMainMenu => MainMenuHandler != null;

        /// <summary>True when the active scene can be reloaded (in the build list, or in the Editor).</summary>
        public static bool CanReplay
        {
            get
            {
#if UNITY_EDITOR
                return true;
#else
                return SceneManager.GetActiveScene().buildIndex >= 0;
#endif
            }
        }

        public static bool Replay()
        {
            if (!CanReplay) { Debug.LogWarning("[GameFlow] Replay unavailable: the active scene is not in Build Settings."); return false; }
            Time.timeScale = 1f;
            var scene = SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0) { SceneManager.LoadScene(scene.buildIndex, LoadSceneMode.Single); return true; }
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
            return true;
#else
            return false;
#endif
        }

        public static bool ReturnToMainMenu()
        {
            if (MainMenuHandler != null)
            {
                try { if (MainMenuHandler()) return true; }
                catch (Exception e) { Debug.LogException(e); }
            }
            // Temporary until the Main Menu exists: start again from the opening storybook.
            return Replay();
        }
    }
}
