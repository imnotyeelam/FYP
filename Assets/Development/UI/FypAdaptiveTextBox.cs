using TMPro;
using UnityEngine;

namespace Fyp.Development.UI
{
    /// <summary>Fits a text backdrop to its text: the box keeps its top edge and grows downward between a compact
    /// minimum and the original maximum height, so short feedback does not sit in a large empty panel and long
    /// feedback is not clipped. Presentation only: never changes the text. Box and text must share a top-pinned
    /// layout (anchors with equal y, pivot y = 1); the layout tool sets that up.</summary>
    public sealed class FypAdaptiveTextBox : MonoBehaviour
    {
        public RectTransform box;
        public TMP_Text text;
        [Min(0f)] public float minHeight = 150f;
        [Min(0f)] public float maxHeight = 537f;
        [Tooltip("Vertical space between the box edge and the text (top and bottom).")]
        [Min(0f)] public float verticalPadding = 14f;

        string lastText;
        float lastWidth = -1f;

        void LateUpdate() => Fit(false);

        public void Fit(bool force)
        {
            if (box == null || text == null) return;
            float width = text.rectTransform.rect.width;
            if (!force && text.text == lastText && Mathf.Approximately(width, lastWidth)) return;
            lastText = text.text; lastWidth = width;
            float maxText = Mathf.Max(1f, maxHeight - 2f * verticalPadding);
            // Measure at the full (maximum) font size; auto-size only shrinks once the maximum height is reached.
            float size = text.enableAutoSizing ? text.fontSizeMax : text.fontSize;
            float saved = text.fontSize;
            text.fontSize = size;
            float needed = text.GetPreferredValues(text.text ?? "", Mathf.Max(1f, width), 0f).y;
            text.fontSize = saved;
            float textHeight = Mathf.Clamp(needed, Mathf.Max(1f, minHeight - 2f * verticalPadding), maxText);
            box.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, textHeight + 2f * verticalPadding);
            text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, textHeight);
        }
    }
}
