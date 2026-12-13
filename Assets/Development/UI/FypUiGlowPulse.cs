using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Fyp.Development.UI
{
    /// <summary>
    /// Brief, subtle brightness pulse for a button whose image is already white-tinted (so tinting toward white would
    /// show nothing): a copy of the button's own sprite, warm white, fades in and out above the image and below the
    /// label. Playtest feedback: players missed the Ruin II Continue button once it became enabled.
    /// Presentation only: unscaled time, at most a few slow pulses (no flashing), never touches the button's colours,
    /// interactable state, scale or position, and never blocks clicks. Always ends (or is cut off) fully transparent.
    /// </summary>
    public sealed class FypUiGlowPulse : MonoBehaviour
    {
        static readonly Color Warm = new Color(1f, .97f, .86f, 0f);

        Image glow;
        Coroutine run;

        public static void Play(Image target, int pulses = 2, float secondsPerPulse = .8f, float amount = .32f)
        {
            if (target == null || !target.isActiveAndEnabled) return;
            var pulse = target.GetComponent<FypUiGlowPulse>();
            if (pulse == null) pulse = target.gameObject.AddComponent<FypUiGlowPulse>();
            pulse.Begin(target, pulses, secondsPerPulse, amount);
        }

        void Begin(Image target, int pulses, float secondsPerPulse, float amount)
        {
            if (glow == null)
            {
                var go = new GameObject("PulseGlow", typeof(RectTransform), typeof(Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(target.transform, false);
                rt.SetAsFirstSibling();                 // above the button image, below its label
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                glow = go.GetComponent<Image>();
                glow.sprite = target.sprite; glow.type = target.type;
                glow.pixelsPerUnitMultiplier = target.pixelsPerUnitMultiplier;
                glow.preserveAspect = target.preserveAspect;
                glow.raycastTarget = false;
            }
            if (run != null) StopCoroutine(run);
            glow.color = Warm;
            run = StartCoroutine(Run(Mathf.Max(1, pulses), Mathf.Max(.2f, secondsPerPulse), Mathf.Clamp01(amount)));
        }

        IEnumerator Run(int pulses, float secondsPerPulse, float amount)
        {
            float total = pulses * secondsPerPulse;
            for (float t = 0f; t < total; t += Time.unscaledDeltaTime)
            {
                var c = Warm; c.a = amount * Mathf.Sin(t / secondsPerPulse * Mathf.PI) * Mathf.Sin(t / secondsPerPulse * Mathf.PI);
                glow.color = c;
                yield return null;
            }
            Finish();
        }

        void Finish()
        {
            if (glow != null) glow.color = Warm;
            run = null;
        }

        void OnDisable()
        {
            if (run != null) StopCoroutine(run);
            Finish();
        }
    }
}
