using System;
using System.Collections;
using Fyp.Development.AI;
using UnityEngine;
using UnityEngine.Networking;

public class AIFeedbackManager : MonoBehaviour
{
    [Header("Backend Settings")]
    [Tooltip("Legacy value kept for serialization only. Requests use AIBackendConfig (Local in the Editor by default, Cloud in player builds).")]
    public string backendURL =
        "http://127.0.0.1:8000/feedback";

    [Tooltip("Shared timeout for every AI feedback request (ChallengeAIFeedback, Ruin02FeedbackClient, legacy quiz). Feedback is never retried automatically.")]
    [Min(1)] public int feedbackTimeoutSeconds = AIBackendConfig.DefaultFeedbackTimeoutSeconds;

    /// <summary>Resolved POST /feedback URL for the current backend mode.</summary>
    public string FeedbackUrl => AIBackendConfig.FeedbackUrl;

    [Serializable]
    private class FeedbackRequest
    {
        public string playerAnswer;
    }

    [Serializable]
    private class FeedbackResponse
    {
        public string feedback;
    }

    public IEnumerator GenerateFeedback(
        string playerAnswer,
        Action<string> onComplete)
    {
        if (!AIBackendStatus.CanRequestFeedback(out _))
        {
            onComplete?.Invoke(
                "The Magic Tutor is unavailable. " +
                "Trace how n changes with each call."
            );
            yield break;
        }

        FeedbackRequest data = new FeedbackRequest
        {
            playerAnswer = playerAnswer
        };

        string json = JsonUtility.ToJson(data);

        using (UnityWebRequest request =
            AIBackendRequests.CreateFeedbackPost(json, feedbackTimeoutSeconds))
        {
            yield return request.SendWebRequest();
            AIBackendStatus.ReportFeedbackResult(request);

            if (request.result !=
                UnityWebRequest.Result.Success)
            {
                Debug.LogWarning(
                    "AI Feedback Error: " + request.error);

                onComplete?.Invoke(
                    "The Magic Tutor is unavailable. " +
                    "Trace how n changes with each call."
                );

                yield break;
            }

            FeedbackResponse result =
                JsonUtility.FromJson<FeedbackResponse>(
                    request.downloadHandler.text
                );

            if (result != null &&
                !string.IsNullOrWhiteSpace(result.feedback))
            {
                onComplete?.Invoke(result.feedback);
            }
            else
            {
                onComplete?.Invoke(
                    "No feedback received. Please try again."
                );
            }
        }
    }
}
