using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Fyp.Development.Story
{
    /// <summary>Small layout helpers shared by the story views (parchment UI, Vanilla Caramel text).</summary>
    public static class StoryUi
    {
        public static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var existing = parent.Find(name) as RectTransform;
            var rt = existing != null ? existing : new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
            return rt;
        }

        public static Image Image(string name, Transform parent, Vector2 min, Vector2 max, Sprite sprite, Color color)
        {
            var rt = Rect(name, parent, min, max);
            var img = StoryUi.Get<Image>(rt.gameObject);
            img.sprite = sprite;
            img.color = color;
            img.type = sprite != null && sprite.border.sqrMagnitude > 0f ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.raycastTarget = false;
            return img;
        }

        public static TextMeshProUGUI Text(string name, Transform parent, Vector2 min, Vector2 max, TMP_FontAsset font,
            float size, Color color, TextAlignmentOptions align)
        {
            var rt = Rect(name, parent, min, max);
            var t = StoryUi.Get<TextMeshProUGUI>(rt.gameObject);
            if (font != null) t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            return t;
        }

        public static Button Button(string name, Transform parent, Vector2 min, Vector2 max, Sprite sprite, TMP_FontAsset font,
            string label, float size, Color labelColor)
        {
            var img = Image(name, parent, min, max, sprite, Color.white);
            img.raycastTarget = true;
            img.preserveAspect = false;
            var b = StoryUi.Get<Button>(img.gameObject);
            b.targetGraphic = img;
            b.colors = Fyp.Development.UI.FypUiTheme.ButtonColors();
            var t = Text("Label", img.transform, Vector2.zero, Vector2.one, font, size, labelColor, TextAlignmentOptions.Center);
            t.text = label;
            t.enableAutoSizing = true; t.fontSizeMin = size * .6f; t.fontSizeMax = size;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.margin = new Vector4(10, 2, 10, 2);
            return b;
        }

        public static void Label(Button b, string text)
        {
            var t = b != null ? b.GetComponentInChildren<TMP_Text>(true) : null;
            if (t != null) t.text = text;
        }

        /// <summary>GetComponent or AddComponent (Unity null-safe; '??' does not work on components).</summary>
        public static T Get<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        public static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
    }
}
