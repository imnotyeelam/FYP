using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Fyp.Development.UI.EditorTools
{
    /// <summary>Ruin II "Seal the Magic" practice panel: the feedback backdrop and text become top-pinned and adaptive
    /// (FypAdaptiveTextBox): compact for short feedback, up to the original height for long replies, at a fixed
    /// readable size. Parchment style, positions of everything else and all behaviour unchanged. Idempotent; Undo-recorded.</summary>
    public static class PracticeFeedbackLayoutTools
    {
        const string ScenePath = "Assets/Scenes/CozyWoodland_Production.unity";

        [MenuItem("Tools/FYP/UI/Apply Ruin II Practice Feedback Layout")]
        static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            if (Application.isPlaying) return "Refused: exit Play Mode first.";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) return "Refused: open " + ScenePath + ".";
            if (scene.isDirty) return "Refused: save or discard the scene's changes first.";
            var panel = Object.FindFirstObjectByType<Fyp.Development.Recursion.Ruin02PracticePanel>(FindObjectsInactive.Include);
            if (panel == null || panel.feedback == null || panel.feedbackBox == null) return "Refused: Ruin02PracticePanel feedback references missing.";

            var box = panel.feedbackBox.rectTransform;
            var text = panel.feedback.rectTransform;
            float maxHeight = box.rect.height;
            float pad = Mathf.Max(0f, (box.rect.height - text.rect.height) / 2f);
            PinTop(box); PinTop(text);

            Undo.RecordObject(panel.feedback, "Feedback text");
            panel.feedback.fontSizeMax = Mathf.Max(28f, panel.feedback.fontSizeMax);
            panel.feedback.alignment = TextAlignmentOptions.MidlineLeft;
            panel.feedback.textWrappingMode = TextWrappingModes.Normal;

            var fit = box.GetComponent<FypAdaptiveTextBox>();
            bool created = fit == null;
            if (created) fit = Undo.AddComponent<FypAdaptiveTextBox>(box.gameObject);
            Undo.RecordObject(fit, "Adaptive feedback");
            fit.box = box; fit.text = panel.feedback;
            if (created) { fit.maxHeight = maxHeight; fit.verticalPadding = Mathf.Max(10f, pad); }   // the original full height
            fit.minHeight = 150f;
            fit.Fit(true);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return $"Ruin II practice feedback is adaptive: {fit.minHeight:0}-{fit.maxHeight:0} px, padding {fit.verticalPadding:0}, text {panel.feedback.fontSizeMin:0}-{panel.feedback.fontSizeMax:0} pt. Scene saved.";
        }

        // Keep the current top edge; anchor both y anchors to it (pivot top) so height changes grow downward.
        static void PinTop(RectTransform rt)
        {
            if (Mathf.Approximately(rt.anchorMin.y, rt.anchorMax.y) && Mathf.Approximately(rt.pivot.y, 1f)) return;
            Undo.RecordObject(rt, "Pin feedback to top");
            var parent = (RectTransform)rt.parent;
            var corners = new Vector3[4]; rt.GetWorldCorners(corners);
            Vector2 bl = parent.InverseTransformPoint(corners[0]), tr = parent.InverseTransformPoint(corners[2]);
            var p = parent.rect;
            float top = (tr.y - p.yMin) / p.height;
            rt.pivot = new Vector2(rt.pivot.x, 1f);
            rt.anchorMin = new Vector2((bl.x - p.xMin) / p.width, top);
            rt.anchorMax = new Vector2((tr.x - p.xMin) / p.width, top);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, tr.y - bl.y);
        }
    }
}
