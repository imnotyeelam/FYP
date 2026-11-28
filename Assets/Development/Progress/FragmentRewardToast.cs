using TMPro;
using UnityEngine;

namespace Fyp.Development.Progress
{
    // Every caller uses the same timer on the existing toast panel.
    public sealed class FragmentRewardToast : MonoBehaviour
    {
        float hideAt;

        public static void Show(TMP_Text label, string message, float seconds)
        {
            if (label == null) return;
            var panel = label.transform.parent.gameObject;
            if (!panel.TryGetComponent<FragmentRewardToast>(out var toast))
                toast = panel.AddComponent<FragmentRewardToast>();
            toast.hideAt = Time.unscaledTime + seconds;
            label.text = BalanceLines(label, message);
            label.gameObject.SetActive(true);
            panel.SetActive(true);
        }

        // Presentation only: a message too long for one line at full size is broken at the space nearest
        // its middle, so the two lines on the banner have similar lengths instead of a long line plus a
        // stray word or two. Short messages and messages with their own line breaks are left unchanged.
        static string BalanceLines(TMP_Text label, string message)
        {
            if (string.IsNullOrEmpty(message) || message.IndexOf('\n') >= 0) return message;
            float width = label.rectTransform.rect.width;
            if (width <= 0f) return message;
            bool autoSize = label.enableAutoSizing; float size = label.fontSize;
            label.enableAutoSizing = false; label.fontSize = autoSize ? label.fontSizeMax : size;
            float needed = label.GetPreferredValues(message, float.PositiveInfinity, float.PositiveInfinity).x;
            label.enableAutoSizing = autoSize; label.fontSize = size;
            if (needed <= width) return message;
            int middle = message.Length / 2, split = -1;
            for (int i = 0; i < message.Length; i++)
                if (message[i] == ' ' && (split < 0 || Mathf.Abs(i - middle) < Mathf.Abs(split - middle))) split = i;
            return split < 0 ? message : message.Substring(0, split).TrimEnd() + "\n" + message.Substring(split + 1).TrimStart();
        }

        void Update()
        {
            if (Time.unscaledTime >= hideAt) gameObject.SetActive(false);
        }
    }
}
