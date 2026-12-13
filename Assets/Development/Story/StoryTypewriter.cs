using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Fyp.Development.Story
{
    /// <summary>Shared typewriter for narrative text (storybook and dialogue). Space or a left mouse click reveals the
    /// whole passage while it is typing, and continues once it is fully visible. It never advances by itself.</summary>
    public static class StoryTypewriter
    {
        public const string RevealPrompt = "Press [Space] or click to reveal text";
        public const string ContinuePrompt = "Press [Space] or click to continue";

        static int consumedFrame = -1;

        /// <summary>True once per fresh Space press. A press used by one reader (or the cinematic) is not seen by
        /// any other code in the same frame, and held keys never repeat.</summary>
        public static bool ConsumeSpace()
        {
            var k = Keyboard.current;
            if (k == null || !k.spaceKey.wasPressedThisFrame || Time.frameCount == consumedFrame) return false;
            consumedFrame = Time.frameCount;
            return true;
        }

        /// <summary>True once per fresh Space press or left mouse click. Used by narration and by the environment
        /// cinematic skip; the once-per-frame consumption is shared, so one press never does two things.</summary>
        public static bool ConsumeAdvance()
        {
            var k = Keyboard.current; var m = Mouse.current;
            bool pressed = (k != null && k.spaceKey.wasPressedThisFrame) || (m != null && m.leftButton.wasPressedThisFrame);
            if (!pressed || Time.frameCount == consumedFrame) return false;
            consumedFrame = Time.frameCount;
            return true;
        }

        /// <summary>Frame of the last consumed Space press or click.</summary>
        public static int ConsumedFrame => consumedFrame;

        /// <summary>Types <paramref name="line"/> into <paramref name="text"/>, then waits for Space or a click.</summary>
        public static IEnumerator Present(TMP_Text text, string line, TMP_Text prompt, float charactersPerSecond, Action tick = null)
        {
            text.text = line ?? "";
            text.alpha = 1f;
            text.maxVisibleCharacters = 0;
            text.ForceMeshUpdate();
            int total = text.textInfo.characterCount;
            if (prompt != null) prompt.text = RevealPrompt;
            float shown = 0f;
            yield return null; // a press from the previous passage's frame can never count here
            while (shown < total)
            {
                tick?.Invoke();
                if (ConsumeAdvance()) break;
                shown += Mathf.Max(1f, charactersPerSecond) * Time.unscaledDeltaTime;
                text.maxVisibleCharacters = Mathf.Min(total, Mathf.FloorToInt(shown));
                yield return null;
            }
            text.maxVisibleCharacters = 99999;
            if (prompt != null) prompt.text = ContinuePrompt;
            yield return null; // the reveal press cannot also continue
            while (true)
            {
                tick?.Invoke();
                if (ConsumeAdvance()) yield break;
                yield return null;
            }
        }
    }
}
