using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace Fyp.Development.AI
{
    /// <summary>Whether the backend process answers /health (independent of the AI mode it reports).</summary>
    public enum AIBackendReachability { Unknown, Waking, Ready, Offline }

    /// <summary>The "ai" value reported by /health: enabled (live), mock, or disabled.</summary>
    public enum AIServiceStatus { Unknown, Enabled, Mock, Disabled }

    /// <summary>
    /// Non-blocking backend readiness tracker, created automatically once per Play session.
    ///
    /// - Startup: GET /health with bounded backoff for up to ~75 s (Render Free cold start).
    /// - Every ~10 minutes of ACTIVE play (focused, not paused, input within 5 minutes) it re-checks;
    ///   checks pause while idle or unfocused and run again when play resumes after a long break.
    /// - Only one health request at a time; everything stops when the game exits.
    /// - /health never authenticates, never reserves quota and never calls OpenAI.
    ///
    /// Feedback clients ask CanRequestFeedback() before sending. While the backend is waking, offline,
    /// AI-disabled, cooling down after 429/503, or (Cloud) without an accepted participant code, they
    /// use their local hint immediately. Gameplay, validation and rewards never wait on this class.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AIBackendStatus : MonoBehaviour
    {
        const float FirstRetrySeconds = 2f, MaxRetrySeconds = 15f;
        const float MaxAttemptSeconds = 45f;
        const float ResumeRecheckSeconds = 300f;
        const float FirstOfflineRetrySeconds = 120f;
        const float ServiceUnavailableCooldown = 300f, DefaultLimitCooldown = 600f;

        public static AIBackendStatus Instance { get; private set; }
        public static event Action<AIBackendStatus> Changed;

        public AIBackendReachability State { get; private set; } = AIBackendReachability.Unknown;
        public AIServiceStatus Service { get; private set; } = AIServiceStatus.Unknown;
        public AIBackendMode Mode { get; private set; }
        public bool Checking => routine != null;
        public bool ActivePlay { get; private set; }
        public int HealthRequestCount { get; private set; }
        public float LastHealthSeconds { get; private set; } = -1f;
        public string LastProblem { get; private set; }
        public float FeedbackCooldownRemaining => Mathf.Max(0f, cooldownUntil - Now);

        [Serializable] sealed class HealthResponse { public string status; public string ai; }

        Coroutine routine;
        UnityWebRequest active;
        bool focused = true, paused, wasInactive, recheckRequested, stopping;
        float lastInputAt, lastCheckAt = float.NegativeInfinity, cooldownUntil, offlineRetry = FirstOfflineRetrySeconds;
        static float Now => Time.realtimeSinceStartup;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null) return;
            var go = new GameObject("AIBackendStatus");
            DontDestroyOnLoad(go);
            go.AddComponent<AIBackendStatus>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            Mode = AIBackendConfig.Mode;
            focused = Application.isFocused;
            lastInputAt = Now;
        }

        void Start() { StartCheck(true, "startup"); }

        // -- feedback gate -------------------------------------------------------------------

        /// <summary>True when a feedback POST is worth sending now. reason explains a refusal (no secrets).</summary>
        public static bool CanRequestFeedback(out string reason)
        {
            if (AIBackendConfig.RequiresParticipantCode)
            {
                if (!AIParticipantAccess.HasCode) { reason = "no participant access code"; return false; }
                if (AIParticipantAccess.Rejected) { reason = "participant access code not accepted"; return false; }
            }
            var s = Instance;
            if (s == null) { reason = null; return true; } // no tracker (e.g. Edit Mode tools): unchanged behaviour
            if (s.Mode != AIBackendConfig.Mode) { reason = "backend mode changed; rechecking"; return false; }
            switch (s.State)
            {
                case AIBackendReachability.Unknown: reason = "backend not checked yet"; return false;
                case AIBackendReachability.Waking: reason = "backend waking up"; return false;
                case AIBackendReachability.Offline: reason = "backend offline"; return false;
            }
            if (s.Service == AIServiceStatus.Disabled) { reason = "AI disabled on the backend"; return false; }
            if (s.FeedbackCooldownRemaining > 0f) { reason = "AI feedback paused after a server limit"; return false; }
            reason = null;
            return true;
        }

        /// <summary>Feedback clients report every completed POST so the gate can react (no automatic retry).</summary>
        public static void ReportFeedbackResult(UnityWebRequest request)
        {
            if (request == null) return;
            long code = request.responseCode;
            if (code == 401) AIParticipantAccess.MarkRejected();
            var s = Instance;
            if (s == null) return;
            if (request.result == UnityWebRequest.Result.Success) { s.MarkReachable(); return; }
            if (code == 429)
            {
                float wait = float.TryParse(request.GetResponseHeader("Retry-After"), out float seconds) && seconds > 0
                    ? Mathf.Min(seconds, DefaultLimitCooldown) : DefaultLimitCooldown;
                s.Cooldown(wait, "HTTP 429");
            }
            else if (code == 503) s.Cooldown(ServiceUnavailableCooldown, "HTTP 503");
            else if (code == 0) s.RequestRecheck(request.result.ToString()); // network error or timeout
        }

        /// <summary>Schedules a non-blocking reachability check (ignored while one is running).</summary>
        public void RequestRecheck(string why = null)
        {
            if (why != null) LastProblem = why;
            recheckRequested = true;
        }

        // -- health checks -------------------------------------------------------------------

        void StartCheck(bool warmUp, string why)
        {
            if (routine != null || stopping) return;
            recheckRequested = false;
            routine = StartCoroutine(CheckRoutine(warmUp, why));
        }

        IEnumerator CheckRoutine(bool warmUp, string why)
        {
            var mode = AIBackendConfig.Mode;
            float started = Now, delay = FirstRetrySeconds;
            if (warmUp) SetState(AIBackendReachability.Waking, Service, why);
            while (true)
            {
                float remaining = warmUp ? AIBackendConfig.WarmUpBudgetSeconds - (Now - started) : MaxAttemptSeconds;
                int timeout = Mathf.Clamp(Mathf.CeilToInt(remaining), 1, (int)MaxAttemptSeconds);
                float sent = Now;
                bool ok = false; AIServiceStatus service = AIServiceStatus.Unknown;
                using (var request = UnityWebRequest.Get(AIBackendConfig.HealthUrl))
                {
                    request.timeout = timeout;
                    active = request;
                    HealthRequestCount++;
                    yield return request.SendWebRequest();
                    active = null;
                    if (stopping) { routine = null; yield break; }
                    if (request.result == UnityWebRequest.Result.Success && TryParse(request.downloadHandler.text, out service)) ok = true;
                    else LastProblem = request.responseCode > 0 ? "HTTP " + request.responseCode : request.result.ToString();
                }
                if (mode != AIBackendConfig.Mode) break; // mode switched mid-check; Update starts a fresh one
                if (ok)
                {
                    LastHealthSeconds = Now - sent;
                    offlineRetry = FirstOfflineRetrySeconds;
                    SetState(AIBackendReachability.Ready, service, null);
                    break;
                }
                if (!warmUp) { warmUp = true; started = Now; SetState(AIBackendReachability.Waking, Service, LastProblem); continue; }
                if (Now - started + delay >= AIBackendConfig.WarmUpBudgetSeconds)
                {
                    SetState(AIBackendReachability.Offline, Service, LastProblem);
                    break;
                }
                yield return new WaitForSecondsRealtime(delay);
                if (stopping) { routine = null; yield break; }
                delay = Mathf.Min(delay * 2f, MaxRetrySeconds);
            }
            lastCheckAt = Now;
            if (State == AIBackendReachability.Offline) offlineRetry = Mathf.Min(offlineRetry * 2f, AIBackendConfig.PeriodicCheckSeconds);
            routine = null;
        }

        static bool TryParse(string json, out AIServiceStatus service)
        {
            service = AIServiceStatus.Unknown;
            HealthResponse parsed = null;
            try { parsed = JsonUtility.FromJson<HealthResponse>(json); } catch (ArgumentException) { }
            if (parsed == null || parsed.status != "ok") return false;
            service = parsed.ai == "enabled" ? AIServiceStatus.Enabled : parsed.ai == "mock" ? AIServiceStatus.Mock :
                parsed.ai == "disabled" ? AIServiceStatus.Disabled : AIServiceStatus.Unknown;
            return true;
        }

        void MarkReachable()
        {
            if (State != AIBackendReachability.Ready && routine == null) SetState(AIBackendReachability.Ready, Service, null);
        }

        void Cooldown(float seconds, string why)
        {
            cooldownUntil = Mathf.Max(cooldownUntil, Now + seconds);
            LastProblem = why;
            Debug.Log($"AI backend: {why}; local hints for about {Mathf.RoundToInt(seconds)} s.");
            Changed?.Invoke(this);
        }

        void SetState(AIBackendReachability state, AIServiceStatus service, string why)
        {
            if (state == State && service == Service) return;
            State = state; Service = service;
            string detail = state == AIBackendReachability.Ready ? $", AI {service.ToString().ToLowerInvariant()}" :
                string.IsNullOrEmpty(why) ? "" : $" ({why})";
            Debug.Log($"AI backend [{Mode}]: {state}{detail}.");
            Changed?.Invoke(this);
        }

        // -- scheduling ----------------------------------------------------------------------

        void Update()
        {
            if (stopping) return;
            if (InputThisFrame()) lastInputAt = Now;

            if (Mode != AIBackendConfig.Mode)
            {
                // Editor-only mode switch: forget the old backend's state and warm up the new one.
                if (routine != null) { StopCoroutine(routine); routine = null; AbortActive(); }
                Mode = AIBackendConfig.Mode; cooldownUntil = 0f; offlineRetry = FirstOfflineRetrySeconds;
                State = AIBackendReachability.Unknown; Service = AIServiceStatus.Unknown;
                StartCheck(true, "mode changed");
                return;
            }

            ActivePlay = focused && !paused && Now - lastInputAt < AIBackendConfig.IdleAfterSeconds;
            if (routine != null) return;
            if (!ActivePlay) { wasInactive = true; return; }
            if (wasInactive)
            {
                wasInactive = false;
                // Back from a long break: the free instance may have spun down. Warm it up again.
                if (Now - lastCheckAt >= ResumeRecheckSeconds) { StartCheck(true, "play resumed"); return; }
            }
            float interval = State == AIBackendReachability.Offline ? offlineRetry : AIBackendConfig.PeriodicCheckSeconds;
            if (recheckRequested || Now - lastCheckAt >= interval)
                StartCheck(State != AIBackendReachability.Ready, recheckRequested ? "recheck" : "periodic");
        }

        static bool InputThisFrame()
        {
            var k = Keyboard.current; var m = Mouse.current; var g = Gamepad.current;
            return (k != null && k.anyKey.wasPressedThisFrame) ||
                   (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame ||
                                  m.delta.ReadValue().sqrMagnitude > 0.25f)) ||
                   (g != null && g.wasUpdatedThisFrame);
        }

        void OnApplicationFocus(bool hasFocus) { focused = hasFocus; }
        void OnApplicationPause(bool isPaused) { paused = isPaused; }

        void AbortActive()
        {
            if (active == null) return;
            try { active.Abort(); active.Dispose(); } catch (Exception) { }
            active = null;
        }

        void Shutdown()
        {
            if (stopping) return;
            stopping = true;
            StopAllCoroutines();
            routine = null;
            AbortActive();
        }

        void OnApplicationQuit() { Shutdown(); }

        void OnDestroy()
        {
            Shutdown();
            if (Instance == this) Instance = null;
        }
    }
}
