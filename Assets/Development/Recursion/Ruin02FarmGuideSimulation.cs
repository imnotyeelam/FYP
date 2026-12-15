using System;
using UnityEngine;

namespace Fyp.Development.Recursion
{
    /// <summary>
    /// Teaching playback for the Magical Farm Simulation Guide (pattern: Ruin02SpellbookSimulation).
    /// Next/Previous/Replay/slider only move teaching snapshots; nothing touches the real farm.
    /// </summary>
    public sealed class Ruin02FarmGuideSimulation : MonoBehaviour
    {
        public RecursionPanelView details;
        public Ruin02FarmGuideDiagramView diagram;
        RecursiveGatherGuideLesson lesson;
        RecursionPlayback playback;
        GameObject legend, farmRowsNote;   // final checkpoint: the farm note takes the legend's place
        bool initialized, completed, reachedFinal;
        public int CheckpointIndex => playback == null ? 0 : playback.Index;
        public RecursionPlayback Playback => playback;
        public RecursiveGatherGuideLesson Lesson => lesson;
        public bool IsCompleted => completed;
        public bool HasReachedFinalCheckpoint => reachedFinal;
        public event Action FinalCheckpointReached;
        public Action CloseRequested;

        void EnsureInitialized()
        {
            if (initialized) return;
            lesson = RecursiveGatherGuideLesson.Create();
            playback = new RecursionPlayback(lesson.Trace);
            details.Initialize(NextStep, PreviousStep, Replay, () => CloseRequested?.Invoke(), JumpToStep);
            initialized = true;
            // Playtest guidance: permanent observation note at the bottom of the left-hand page.
            if(diagram!=null)Fyp.Development.UI.FypObserveNote.Attach((RectTransform)diagram.transform, diagram.status);
            BuildFarmRowsNote();
        }

        /// <summary>Playtest feedback: players did not see how harvest(row, n) covers three rows when only n changes.
        /// On the final checkpoint a short note bridges gather(k) to the farm spell. It matches RecursiveHarvestLesson
        /// (one Harvest(row, 10) call chain per row 1..3, row fixed, n counting down) and names no blank's expression.
        /// Presentation only: built at runtime, replaces the colour legend while shown.</summary>
        void BuildFarmRowsNote()
        {
            if (diagram == null || details == null) return;
            var legendTransform = diagram.transform.Find("Legend");
            if (legendTransform == null) return;
            legend = legendTransform.gameObject;
            var area = (RectTransform)legendTransform;
            farmRowsNote = new GameObject("FarmRowsNote", typeof(RectTransform));
            farmRowsNote.layer = diagram.gameObject.layer;
            var rt = (RectTransform)farmRowsNote.transform;
            rt.SetParent(diagram.transform, false);
            rt.anchorMin = area.anchorMin; rt.anchorMax = area.anchorMax;
            rt.offsetMin = area.offsetMin; rt.offsetMax = area.offsetMax;

            var words = Label("Explanation", rt, new Vector2(0f, .4f), Vector2.one, diagram.status.font, 23f, 19f);
            words.text = "<b>In the Magical Farm</b> the spell has two inputs: <b>row</b> stays the same for a whole call chain " +
                         "and <b>n</b> counts down like k. After a row is finished, the farm starts a separate call for the next row:";
            var code = Label("Code", rt, Vector2.zero, new Vector2(1f, .38f), details.code.font, 23f, 18f);
            code.text = "harvest(1, 10);  harvest(2, 10);  harvest(3, 10);";
            code.textWrappingMode = TMPro.TextWrappingModes.NoWrap;   // one line; auto-size shrinks it on narrow screens
            farmRowsNote.SetActive(false);
        }

        TMPro.TextMeshProUGUI Label(string name, RectTransform parent, Vector2 min, Vector2 max, TMPro.TMP_FontAsset font, float size, float minSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TMPro.TextMeshProUGUI));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var t = go.GetComponent<TMPro.TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.fontSize = size; t.enableAutoSizing = true; t.fontSizeMin = minSize; t.fontSizeMax = size;
            t.color = diagram.status.color;
            t.alignment = TMPro.TextAlignmentOptions.Center;
            t.textWrappingMode = TMPro.TextWrappingModes.Normal;
            t.raycastTarget = false;
            return t;
        }
        void OnEnable() { EnsureInitialized(); Render(); }
        public void NextStep() { EnsureInitialized(); playback.Next(); Render(); }
        public void PreviousStep() { EnsureInitialized(); playback.Previous(); Render(); }
        public void Replay() { EnsureInitialized(); playback.Replay(); Render(); }
        public void JumpToStep(int index) { EnsureInitialized(); playback.JumpTo(index); Render(); }
        void Render()
        {
            details.Present(playback);
            details.title.text = "Harvest Guide | gather(4)";
            if (diagram != null) diagram.Present(lesson, playback.Index);
            bool atEnd = playback.Index == playback.Trace.Steps.Count - 1;
            if (farmRowsNote != null) { farmRowsNote.SetActive(atEnd); if (legend != null) legend.SetActive(!atEnd); }
            if (!reachedFinal && playback.Index == playback.Trace.Steps.Count - 1)
            {
                reachedFinal = true;
                FinalCheckpointReached?.Invoke();
            }
        }
        /// <summary>Only an explicit Finish completes the guide, and only once the final checkpoint has been reached.
        /// That eligibility is latched, so Finish keeps working after Previous/Replay/slider moves and on reopening.</summary>
        public bool CompleteLesson()
        {
            EnsureInitialized();
            if (completed) return true;
            if (!reachedFinal) return false;
            completed = true;
            return true;
        }
        void OnDestroy() { if (initialized && details != null) details.Disconnect(); }
    }
}
