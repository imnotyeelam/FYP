using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Fyp.Development.Recursion
{
    // UI-only projection. Intentionally has no world, interaction or reward references.
    public sealed class BridgeDiagramView : MonoBehaviour
    {
        public Image[] stones;
        public TMP_Text status;
        public Color brokenColor = new Color(.27f,.3f,.35f);
        public Color placedColor = new Color(.24f,.63f,.69f);
        public Color returnColor = new Color(.90f,.55f,.18f);   // darker amber: readable on parchment
        public Color completeColor = new Color(.32f,.72f,.48f);
        [Tooltip("Focus highlight per stone (soft amber rounded fill + dark brown rounded border, drawn behind the stone). Shown only on the stone placed at the current step.")]
        public Image[] focusFrames;
        public void Present(RecursionStep step)
        {
            var state=new BridgeSnapshotProjection(step,3);
            // Playtest guidance: a persistent focus frame marks the stone placeStone(n) affects at this step; derived
            // from the step alone, so Previous / Next / Replay / reopening always show the matching frame.
            int focus=step.Phase==RecursionPhase.Action?state.PlacedCount-1:-1;
            for(int i=0;i<stones.Length;i++)
            {
                bool placed=state.IsPlaced(i);
                stones[i].color=state.ReturningStone==i?returnColor:state.Completed?completeColor:placed?placedColor:brokenColor;
                if(focusFrames!=null && i<focusFrames.Length && focusFrames[i]!=null)focusFrames[i].gameObject.SetActive(i==focus);
                // Persistent Images move between diagram poses; no Instantiate/Destroy.
                var r=stones[i].rectTransform;
                r.anchoredPosition=new Vector2(0,placed?0:-(i%2==0?45:75));
                r.localRotation=Quaternion.Euler(0,0,placed?0:(i%2==0?-10:12));
            }
            status.text=state.Completed?"Simulation complete | stack empty":
                step.Phase==RecursionPhase.BaseCase?"Base case: no fourth stone":
                state.ReturningStone>=0?"Returning to callers | no new placements":
                focus>=0?"placeStone("+step.Parameter+") placed stone "+(focus+1)+" | Placed "+state.PlacedCount+" / 3":
                "Placed "+state.PlacedCount+" / 3 | teal = restored";
        }
    }
}
