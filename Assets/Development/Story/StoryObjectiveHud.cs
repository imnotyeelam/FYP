using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fyp.Development.UI;

namespace Fyp.Development.Story
{
    /// <summary>Compact upper-left objective card. It only presents what StoryDirector derives from gameplay state.</summary>
    public sealed class StoryObjectiveHud : MonoBehaviour
    {
        public TMP_FontAsset font;
        public Sprite panelSprite;

        [Header("Built")]
        public CanvasGroup group;
        public TMP_Text headerText, objectiveText, fragmentsText;

        public bool Visible { get; set; }
        string shownObjective;
        float flash;

        void Awake()
        {
            if (group == null) Build();
            group.alpha = 0f; group.interactable = false; group.blocksRaycasts = false;
        }

        public void Build()
        {
            var root = (RectTransform)transform;
            group = StoryUi.Get<CanvasGroup>(gameObject);
            var panel = StoryUi.Image("Panel", root, Vector2.zero, Vector2.one, panelSprite, new Color(1f, 1f, 1f, .94f));
            headerText = StoryUi.Text("Header", panel.transform, new Vector2(.06f, .71f), new Vector2(.94f, .9f), font, 17, new Color(.55f, .41f, .2f), TextAlignmentOptions.Center);
            headerText.text = "CURRENT OBJECTIVE";
            headerText.characterSpacing = 8;
            // Primary line: larger, centred and around the vertical middle of the card.
            objectiveText = StoryUi.Text("Objective", panel.transform, new Vector2(.06f, .29f), new Vector2(.94f, .71f), font, 32, FypUiTheme.Ink, TextAlignmentOptions.Center);
            objectiveText.enableAutoSizing = true; objectiveText.fontSizeMin = 20; objectiveText.fontSizeMax = 32;
            objectiveText.fontStyle = FontStyles.Bold;
            fragmentsText = StoryUi.Text("Fragments", panel.transform, new Vector2(.06f, .1f), new Vector2(.94f, .27f), font, 17, FypUiTheme.InkSoft, TextAlignmentOptions.Center);
        }

        public void Set(string objective, string fragments)
        {
            if (objective != shownObjective)
            {
                // Do not flash on the first value; flash when the objective actually changes.
                if (shownObjective != null) flash = 1f;
                shownObjective = objective;
                objectiveText.text = objective;
            }
            if (fragmentsText.text != fragments) fragmentsText.text = fragments;
        }

        void Update()
        {
            float target = Visible ? 1f : 0f;
            group.alpha = Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime * 4f);
            if (flash > 0f && Visible)
            {
                flash = Mathf.Max(0f, flash - Time.unscaledDeltaTime / 1.6f);
                float pulse = Mathf.Sin(flash * Mathf.PI);
                transform.localScale = Vector3.one * (1f + .04f * pulse);
                headerText.color = Color.Lerp(new Color(.55f, .41f, .2f), FypUiTheme.MagicGold, pulse);
            }
            else if (transform.localScale != Vector3.one) transform.localScale = Vector3.one;
        }
    }
}
