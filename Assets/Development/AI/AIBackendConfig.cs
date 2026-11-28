using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Fyp.Development.AI
{
    public enum AIBackendMode { Local, Cloud }

    /// <summary>
    /// Single source of truth for the AI feedback backend. Every AI client (ChallengeAIFeedback,
    /// Ruin02FeedbackClient, legacy AIFeedbackManager) and the health checker derive their URLs here.
    ///
    /// - Unity Editor: Local by default. Cloud can be chosen explicitly for this Editor session only
    ///   (Tools > FYP > AI Backend). The choice lives in SessionState, so every new Editor launch is Local.
    /// - Player builds: always Cloud (HTTPS, default certificate validation; no insecure HTTP needed).
    ///
    /// Unity never holds an OpenAI key or database credential: the backend owns them. Answer validation,
    /// progression and rewards never depend on anything in this namespace.
    /// </summary>
    public static class AIBackendConfig
    {
        public const string LocalBaseUrl = "http://127.0.0.1:8000";
        public const string CloudBaseUrl = "https://broken-portal-ai-backend.onrender.com";
        public const string ParticipantHeader = "X-Participant-Code";

        /// <summary>Starting feedback timeout; AIFeedbackManager.feedbackTimeoutSeconds overrides it per scene.</summary>
        public const int DefaultFeedbackTimeoutSeconds = 20;
        /// <summary>Total time allowed for a cold Render Free instance to answer /health (about 1 minute).</summary>
        public const float WarmUpBudgetSeconds = 75f;
        /// <summary>Health check interval during active play; Render Free spins down after 15 idle minutes.</summary>
        public const float PeriodicCheckSeconds = 600f;
        /// <summary>No keyboard/mouse/gamepad input for this long counts as idle (periodic checks pause).</summary>
        public const float IdleAfterSeconds = 300f;

#if UNITY_EDITOR
        /// <summary>Editor-only, session-only Cloud Mode switch (never saved to the project or a build).</summary>
        public const string EditorCloudModeKey = "Fyp.AIBackend.EditorCloudMode";
#endif

        public static AIBackendMode Mode
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.SessionState.GetBool(EditorCloudModeKey, false) ? AIBackendMode.Cloud : AIBackendMode.Local;
#else
                return AIBackendMode.Cloud;
#endif
            }
        }

        public static string BaseUrl => Mode == AIBackendMode.Cloud ? CloudBaseUrl : LocalBaseUrl;
        public static string FeedbackUrl => BaseUrl.TrimEnd('/') + "/feedback";
        public static string HealthUrl => BaseUrl.TrimEnd('/') + "/health";

        /// <summary>The cloud backend always requires a participant code; the local development backend does not.</summary>
        public static bool RequiresParticipantCode => Mode == AIBackendMode.Cloud;
    }

    /// <summary>Builds the shared POST /feedback request. Callers own and dispose the request.</summary>
    public static class AIBackendRequests
    {
        public static UnityWebRequest CreateFeedbackPost(string json, int timeoutSeconds)
        {
            var request = new UnityWebRequest(AIBackendConfig.FeedbackUrl, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json ?? "{}")),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = Mathf.Clamp(timeoutSeconds, 1, 120),
            };
            request.SetRequestHeader("Content-Type", "application/json");
            // No custom certificateHandler: HTTPS uses Unity's default certificate validation.
            if (AIBackendConfig.RequiresParticipantCode) AIParticipantAccess.ApplyHeader(request);
            return request;
        }
    }
}
