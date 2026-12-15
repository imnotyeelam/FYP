using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Fyp.Development.UI;

namespace Fyp.Development.Story
{
    /// <summary>
    /// One-time gameplay controls card (parchment, Vanilla Caramel), shown by StoryDirector when the player first
    /// gains control after the opening story and cinematic. Presentation only: the director keeps the cursor unlocked
    /// and the story lock active while it is open (movement and mouse look need a locked cursor), and restores normal
    /// control when "Got it!" is pressed. The texts list the existing bindings (PlayerMovement: W A S D, Shift;
    /// CwpThirdPersonCamera: mouse; InteractionHintManager: E; CursorManager: Esc / click); nothing is rebound.
    /// </summary>
    public sealed class ControlsTutorialView : MonoBehaviour
    {
        public TMP_FontAsset font;
        public Sprite panelSprite, buttonSprite;

        [Header("Built")]
        public CanvasGroup group;
        public TMP_Text titleText, keysText, actionsText, footnoteText;
        public Button gotItButton;

        public bool IsShowing { get; private set; }
        bool dismissed;

        static readonly string[] Keys = { "W  A  S  D", "Mouse", "Hold Shift", "E" };
        static readonly string[] Actions = { "Move", "Look around", "Sprint", "Interact" };

        void Awake()
        {
            if (group == null) Build();
            HideNow();
            if (gotItButton != null) gotItButton.onClick.AddListener(Dismiss);
        }

        void OnDestroy() { if (gotItButton != null) gotItButton.onClick.RemoveListener(Dismiss); }

        public void Build()
        {
            var root = (RectTransform)transform;
            group = StoryUi.Get<CanvasGroup>(gameObject);
            // Soft dim that also stops clicks reaching anything behind the card.
            var dim = StoryUi.Image("Dim", root, Vector2.zero, Vector2.one, null, new Color(0f, 0f, 0f, .35f));
            dim.raycastTarget = true;
            var card = StoryUi.Image("Card", root, new Vector2(.33f, .27f), new Vector2(.67f, .73f), panelSprite, Color.white);
            card.raycastTarget = true;
            titleText = StoryUi.Text("Title", card.transform, new Vector2(.08f, .8f), new Vector2(.92f, .93f), font, 40, FypUiTheme.Ink, TextAlignmentOptions.Center);
            titleText.fontStyle = FontStyles.Bold;
            titleText.text = "Controls";
            string keys = "", actions = "";
            for (int i = 0; i < Keys.Length; i++) { keys += (i > 0 ? "\n" : "") + Keys[i]; actions += (i > 0 ? "\n" : "") + Actions[i]; }
            keysText = StoryUi.Text("Keys", card.transform, new Vector2(.1f, .34f), new Vector2(.43f, .78f), font, 29, FypUiTheme.WoodDark, TextAlignmentOptions.MidlineRight);
            keysText.fontStyle = FontStyles.Bold; keysText.lineSpacing = 28; keysText.text = keys;
            actionsText = StoryUi.Text("Actions", card.transform, new Vector2(.48f, .34f), new Vector2(.94f, .78f), font, 29, FypUiTheme.Ink, TextAlignmentOptions.MidlineLeft);
            actionsText.lineSpacing = 28; actionsText.text = actions;
            footnoteText = StoryUi.Text("Footnote", card.transform, new Vector2(.08f, .24f), new Vector2(.92f, .33f), font, 21, FypUiTheme.InkSoft, TextAlignmentOptions.Center);
            footnoteText.text = "Esc frees the mouse cursor; click the world to continue.";
            gotItButton = StoryUi.Button("GotItButton", card.transform, new Vector2(.34f, .07f), new Vector2(.66f, .2f), buttonSprite, font, "Got it!", 30, FypUiTheme.Parchment);
            var nav = gotItButton.navigation; nav.mode = Navigation.Mode.None; gotItButton.navigation = nav; // Space/Enter cannot press it by accident
        }

        /// <summary>Shows the card and waits for "Got it!". The caller owns cursor/control locking.</summary>
        public IEnumerator Run()
        {
            if (group == null) yield break;
            IsShowing = true; dismissed = false;
            EventSystem.current?.SetSelectedGameObject(null); // a story Space press must not "submit" the button
            group.blocksRaycasts = true; group.interactable = true;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / .3f) { group.alpha = StoryUi.Smooth(t); yield return null; }
            group.alpha = 1f;
            while (!dismissed) yield return null;
            group.interactable = false;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / .25f) { group.alpha = 1f - StoryUi.Smooth(t); yield return null; }
            HideNow();
            EventSystem.current?.SetSelectedGameObject(null);
            IsShowing = false;
        }

        public void Dismiss() { if (IsShowing) dismissed = true; }

        void HideNow()
        {
            if (group == null) return;
            group.alpha = 0f; group.interactable = false; group.blocksRaycasts = false;
        }
    }
}
