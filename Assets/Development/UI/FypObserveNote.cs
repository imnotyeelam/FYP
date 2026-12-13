using TMPro;
using UnityEngine;

namespace Fyp.Development.UI
{
    /// <summary>
    /// Playtest guidance: a permanent observation note at the bottom of a guided simulation's left-hand page, below the
    /// diagram and colour legend. Created once at runtime (no scene edits), outside any layout so nothing else moves.
    /// Font and colour come from the page's own text, so it matches the existing fantasy UI.
    /// </summary>
    public static class FypObserveNote
    {
        public const string Text =
            "Watch the simulation as you step through the code. Use Previous, Next or Replay to learn at your own pace.";
        const string ObjectName = "ObserveNote";
        static readonly Color Ink = new Color(0.361f, 0.294f, 0.231f, 1f);   // muted parchment ink used by the farm legend

        /// <param name="diagram">The diagram root on the left-hand page.</param>
        /// <param name="column">Text in the diagram (status line) whose horizontal span the note aligns to.</param>
        public static TMP_Text Attach(RectTransform diagram, TMP_Text column, string text = Text)
        {
            if (diagram == null || column == null || !(diagram.parent is RectTransform page)) return null;
            var existing = page.Find(ObjectName);
            var note = existing != null ? existing.GetComponent<TextMeshProUGUI>() : null;
            if (note == null)
            {
                var go = new GameObject(ObjectName, typeof(RectTransform), typeof(TextMeshProUGUI));
                go.layer = page.gameObject.layer;
                go.transform.SetParent(page, false);
                note = go.GetComponent<TextMeshProUGUI>();
            }

            // Same horizontal span as the diagram's text column, in a fixed band above the page's bottom edge.
            var corners = new Vector3[4];
            column.rectTransform.GetWorldCorners(corners);
            float left = page.InverseTransformPoint(corners[0]).x, right = page.InverseTransformPoint(corners[2]).x;
            var rt = note.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, 0f);
            rt.pivot = new Vector2(.5f, 0f);
            rt.sizeDelta = new Vector2(right - left, 80f);
            rt.anchoredPosition = new Vector2((left + right) * .5f - (.5f - page.pivot.x) * page.rect.width, 42f);

            note.font = column.font;
            note.fontSharedMaterial = column.fontSharedMaterial;
            note.fontStyle = FontStyles.Normal;
            note.enableAutoSizing = true; note.fontSizeMin = 20f; note.fontSizeMax = 24f; note.fontSize = 24f;
            note.color = Ink;
            note.alignment = TextAlignmentOptions.Center;
            note.textWrappingMode = TextWrappingModes.Normal;
            note.overflowMode = TextOverflowModes.Overflow;
            note.raycastTarget = false;
            note.text = text;
            note.transform.SetAsLastSibling();
            return note;
        }
    }
}
