using Fyp.Development.AI;
using UnityEditor;
using UnityEngine;

namespace Fyp.Development.AI.EditorTools
{
    /// <summary>
    /// Editor-only controls for the AI backend (nothing here is saved to the project, scenes or builds).
    /// The Local/Cloud choice persists in EditorPrefs on this machine; the development code is session-only,
    /// so every new Editor launch starts with no code.
    /// </summary>
    public static class AIBackendEditorTools
    {
        const string Root = "Tools/FYP/AI Backend/";

        [MenuItem(Root + "Use Local Backend (Editor default)", false, 1)]
        static void UseLocal() => SetCloud(false);
        [MenuItem(Root + "Use Local Backend (Editor default)", true)]
        static bool UseLocalValidate() { Menu.SetChecked(Root + "Use Local Backend (Editor default)", AIBackendConfig.Mode == AIBackendMode.Local); return true; }

        [MenuItem(Root + "Use Cloud Backend (saved on this machine)", false, 2)]
        static void UseCloud() => SetCloud(true);
        [MenuItem(Root + "Use Cloud Backend (saved on this machine)", true)]
        static bool UseCloudValidate() { Menu.SetChecked(Root + "Use Cloud Backend (saved on this machine)", AIBackendConfig.Mode == AIBackendMode.Cloud); return true; }

        static void SetCloud(bool cloud)
        {
            AIBackendConfig.SetEditorCloudMode(cloud);
            Debug.Log($"AI backend mode saved for this machine: {AIBackendConfig.Mode} ({AIBackendConfig.BaseUrl}). " +
                      "The development access code is still session-only.");
        }

        [MenuItem(Root + "Set Development Access Code...", false, 20)]
        static void SetCode() => AIDevelopmentCodeWindow.Open();

        [MenuItem(Root + "Clear Development Access Code", false, 21)]
        static void ClearCode()
        {
            SessionState.EraseString(AIParticipantAccess.EditorDevelopmentCodeKey);
            if (EditorApplication.isPlaying) AIParticipantAccess.Clear();
            Debug.Log("AI backend: development access code cleared for this Editor session.");
        }

        [MenuItem(Root + "Log Status", false, 40)]
        static void LogStatus()
        {
            var s = AIBackendStatus.Instance;
            bool stored = SessionState.GetString(AIParticipantAccess.EditorDevelopmentCodeKey, "").Length > 0;
            string runtime = s == null ? "not running (enter Play Mode)" :
                $"{s.State}, AI {s.Service}, health requests {s.HealthRequestCount}, last health {s.LastHealthSeconds:F1} s, " +
                $"active play {s.ActivePlay}, cooldown {s.FeedbackCooldownRemaining:F0} s, last problem {s.LastProblem ?? "none"}";
            bool can = AIBackendStatus.CanRequestFeedback(out string reason);
            Debug.Log($"AI backend: mode {AIBackendConfig.Mode}; feedback {AIBackendConfig.FeedbackUrl}; health {AIBackendConfig.HealthUrl}; " +
                      $"dev code stored {(stored ? "yes" : "no")}; runtime code {(AIParticipantAccess.HasCode ? (AIParticipantAccess.Rejected ? "rejected" : "present") : "none")}; " +
                      $"status {runtime}; feedback allowed {can}{(can ? "" : " (" + reason + ")")}.");
        }

        [MenuItem(Root + "Check Health Now (Play Mode)", false, 41)]
        static void CheckNow()
        {
            if (AIBackendStatus.Instance == null) { Debug.LogWarning("Enter Play Mode first."); return; }
            AIBackendStatus.Instance.RequestRecheck("manual");
            Debug.Log("AI backend: health recheck requested (GET /health only; no feedback, no OpenAI).");
        }
        [MenuItem(Root + "Check Health Now (Play Mode)", true)]
        static bool CheckNowValidate() => EditorApplication.isPlaying;
    }

    /// <summary>Masked entry for an existing development access code. The code is never logged or echoed.</summary>
    public sealed class AIDevelopmentCodeWindow : EditorWindow
    {
        string entry = "";
        string note;

        public static void Open()
        {
            var w = GetWindow<AIDevelopmentCodeWindow>(true, "AI Development Access Code", true);
            w.minSize = w.maxSize = new Vector2(420, 150);
            w.ShowUtility();
        }

        void OnGUI()
        {
            EditorGUILayout.HelpBox("Paste an existing DEVELOPMENT access code. It is kept in memory for this Editor " +
                                    "session only (SessionState), sent only to the Cloud backend, never logged, and never " +
                                    "included in scenes, assets or player builds.", MessageType.Info);
            entry = EditorGUILayout.PasswordField("Access code", entry);
            if (note != null) EditorGUILayout.LabelField(note, EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Cancel", GUILayout.Width(90))) { entry = ""; Close(); }
                if (GUILayout.Button("Save", GUILayout.Width(90)))
                {
                    if (!AIParticipantAccess.IsWellFormed(entry)) { note = "That is not a well-formed access code (20 characters)."; return; }
                    SessionState.SetString(AIParticipantAccess.EditorDevelopmentCodeKey, entry.Trim());
                    if (EditorApplication.isPlaying) AIParticipantAccess.SetCode(entry);
                    entry = "";
                    Debug.Log("AI backend: development access code stored for this Editor session.");
                    Close();
                }
            }
        }

        void OnDestroy() { entry = ""; }
    }
}
