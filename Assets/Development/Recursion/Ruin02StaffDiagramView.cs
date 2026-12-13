using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Fyp.Development.Recursion
{
    public sealed class Ruin02StaffDiagramView : MonoBehaviour
    {
        public Image[] indicators;
        public TMP_Text status;
        [Tooltip("Opt-in Cozy Fantasy idle colour (UI-C3). Staff colours are content and stay unchanged.")]
        public bool useFypTheme;
        [Tooltip("Focus highlight per staff row (soft amber rounded fill + dark brown rounded border, drawn behind the swatch and name). Shown only on the staff restored at the current step.")]
        public Image[] focusFrames;
        static readonly string[] Names = { "Air", "Earth", "Fire", "Ice" };
        public void Present(RecursionStep step)
        {
            if (indicators == null || indicators.Length != 4 || status == null) return;
            Color[] colors = {new Color(.62f,.38f,.95f),new Color(.54f,.83f,.28f),
                new Color(1f,.35f,.18f),new Color(.23f,.75f,1f)};
            // Playtest guidance: a persistent focus frame marks the staff absorbMagic(n) restores at this step; derived
            // from the step alone, so Previous / Next / Replay / reopening always show the matching frame.
            int focus = step.Phase == RecursionPhase.Action ? step.ActionCount - 1 : -1;
            for (int i=0;i<4;i++)
            {
                indicators[i].color = i < step.ActionCount ? colors[i] :
                    useFypTheme ? Fyp.Development.UI.FypUiTheme.InkSlateMuted : new Color(.33f,.36f,.40f);
                if (focusFrames != null && i < focusFrames.Length && focusFrames[i] != null) focusFrames[i].gameObject.SetActive(i == focus);
            }
            status.text = step.Phase == RecursionPhase.Complete ? "All four staffs restored (learning only)" :
                step.Phase == RecursionPhase.BaseCase ? "Base case: no magic absorbed" :
                focus >= 0 && focus < 4 ? "absorbMagic(" + step.Parameter + ") restored the " + Names[focus] + " staff  |  " + step.ActionCount + " / 4" :
                "Restored: " + step.ActionCount + " / 4  |  Learning only";
        }
    }
}
