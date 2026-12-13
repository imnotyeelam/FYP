using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fyp.Development.UI;

namespace Fyp.Development.Story
{
    /// <summary>Shared bottom-of-screen narrative dialogue: speaker name and one passage at a time on parchment.
    /// Passages are typed out (StoryTypewriter); Space or a click reveals, then continues. Nothing advances by itself.
    /// Presentation only: StoryDirector owns input locking and event completion.</summary>
    public sealed class StoryDialogueView : MonoBehaviour
    {
        public TMP_FontAsset font;
        public Sprite panelSprite;
        [Tooltip("Typewriter speed.")] [Min(5f)] public float charactersPerSecond = 40f;

        [Header("Built")]
        public CanvasGroup group;
        public TMP_Text speakerText, bodyText;
        [UnityEngine.Serialization.FormerlySerializedAs("skipPrompt")] public TMP_Text prompt;

        public bool IsShowing { get; private set; }
        public bool Skipped { get; private set; }

        void Awake()
        {
            if (group == null) Build();
            if (!IsShowing) Hide();
        }

        /// <summary>Creates the layout under this RectTransform (also used by the Editor installer).</summary>
        public void Build()
        {
            var root = (RectTransform)transform;
            group = StoryUi.Get<CanvasGroup>(gameObject);
            var panel = StoryUi.Image("Panel", root, new Vector2(.2f, .03f), new Vector2(.8f, .215f), panelSprite, Color.white).rectTransform;
            speakerText = StoryUi.Text("Speaker", panel, new Vector2(.05f, .70f), new Vector2(.6f, .90f), font, 26, new Color(.55f, .38f, .16f), TextAlignmentOptions.MidlineLeft);
            speakerText.fontStyle = FontStyles.Bold;
            speakerText.characterSpacing = 3;
            speakerText.textWrappingMode = TextWrappingModes.NoWrap;
            StoryUi.Image("SpeakerRule", panel, new Vector2(.05f, .675f), new Vector2(.32f, .683f), null, new Color(.78f, .63f, .36f, .7f));
            bodyText = StoryUi.Text("Body", panel, new Vector2(.05f, .17f), new Vector2(.95f, .655f), font, 30, FypUiTheme.Ink, TextAlignmentOptions.MidlineLeft);
            bodyText.enableAutoSizing = true; bodyText.fontSizeMin = 22; bodyText.fontSizeMax = 30;
            bodyText.lineSpacing = 4;
            prompt = StoryUi.Text("ContinuePrompt", panel, new Vector2(.6f, .04f), new Vector2(.95f, .17f), font, 17, new Color(.36f, .29f, .23f, .55f), TextAlignmentOptions.MidlineRight);
            prompt.text = StoryTypewriter.RevealPrompt;
            prompt.textWrappingMode = TextWrappingModes.NoWrap;
        }

        void Hide()
        {
            IsShowing = false;
            if (group == null) return;
            group.alpha = 0f; group.interactable = false; group.blocksRaycasts = false;
            gameObject.SetActive(false);
        }

        /// <summary>Types each passage; Space or a click reveals the passage, then continues. Every passage is shown.</summary>
        public IEnumerator Play(string speaker, string[] lines)
        {
            Skipped = false; // kept for StoryDirector; narrative sequences can no longer be skipped
            if (lines == null || lines.Length == 0) yield break;
            IsShowing = true;
            gameObject.SetActive(true);
            speakerText.text = speaker;
            bodyText.text = ""; prompt.text = StoryTypewriter.RevealPrompt;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / .35f) { group.alpha = StoryUi.Smooth(t); yield return null; }
            group.alpha = 1f;
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                    for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / .2f) { bodyText.alpha = 1f - t; yield return null; }
                yield return StoryTypewriter.Present(bodyText, lines[i], prompt, charactersPerSecond);
            }
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / .3f) { group.alpha = 1f - StoryUi.Smooth(t); yield return null; }
            Hide();
        }

        /// <summary>Closes immediately (used when the director aborts a sequence).</summary>
        public void ForceClose() { StopAllCoroutines(); Hide(); }
    }
}
