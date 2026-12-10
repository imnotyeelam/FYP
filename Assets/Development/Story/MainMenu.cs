using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Fyp.Development.Story
{
    /// <summary>Optional step between Start Adventure and loading the game (the future Participant Access Panel).
    /// Call done(true) to continue, done(false) to stay on the menu.</summary>
    public interface IAdventureStartGate
    {
        IEnumerator Run(Action<bool> done);
    }

    /// <summary>
    /// MainMenu.unity: static background, Start Adventure and Exit Game. Start Adventure runs the optional start gate
    /// (participant access, not yet implemented), then GameFlow.StartAdventure() loads the game scene, whose
    /// StoryDirector plays the opening storybook. Presentation and navigation only.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        public CanvasGroup group;
        public Button startButton, exitButton;
        [Tooltip("Integration point: a component implementing IAdventureStartGate (e.g. the future Participant Access Panel). Empty = start directly.")]
        public MonoBehaviour startGate;
        [Min(.1f)] public float fadeSeconds = .6f;

        bool busy;

        void Awake()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            if (startButton != null) startButton.onClick.AddListener(OnStart);
            if (exitButton != null) exitButton.onClick.AddListener(OnExit);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        void OnDestroy()
        {
            if (startButton != null) startButton.onClick.RemoveListener(OnStart);
            if (exitButton != null) exitButton.onClick.RemoveListener(OnExit);
        }

        void OnStart() { if (!busy) StartCoroutine(Begin()); }

        IEnumerator Begin()
        {
            busy = true;
            SetInteractable(false);
            if (startGate is IAdventureStartGate gate)
            {
                bool? passed = null;
                yield return gate.Run(ok => passed = ok);
                if (passed != true) { SetInteractable(true); busy = false; yield break; }
            }
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / fadeSeconds)
            {
                if (group != null) group.alpha = 1f - StoryUi.Smooth(t);
                yield return null;
            }
            if (!GameFlow.StartAdventure())
            {
                if (group != null) group.alpha = 1f;
                SetInteractable(true); busy = false;
            }
        }

        void OnExit()
        {
            if (busy) return;
            busy = true;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void SetInteractable(bool on)
        {
            if (group != null) group.interactable = on;
        }
    }
}
