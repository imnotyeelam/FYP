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

    /// <summary>Player-facing Magic Tutor connection summary (presentation only; never gates gameplay).
    /// Online means the server answered /health, which does not prove that AI replies are available;
    /// Ready is shown only after an actual feedback reply succeeded.</summary>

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
        /// <summary>Local wall-clock time of the last successful /health reply (diagnostics only).</summary>
        public DateTime? LastHealthAt { get; private set; }
        /// <summary>Round trip of the last AI feedback POST, success or failure (-1 = none this session). Diagnostics only;
        /// separate from LastHealthSeconds, which measures /health and says nothing about AI inference.</summary>
        public float LastFeedbackSeconds { get; private set; } = -1f;
        public DateTime? LastFeedbackAt { get; private set; }
        /// <summary>"success" or a short failure label (HTTP code or network result) for the last feedback POST.</summary>
        public string LastFeedbackOutcome { get; private set; }
        /// <summary>Last connection or request failure (health, feedback or access check) with its time; never contains secrets.</summary>
        public string LastError { get; private set; }
        public DateTime? LastErrorAt { get; private set; }
        public string LastProblem { get; private set; }
        public float FeedbackCooldownRemaining => Mathf.Max(0f, cooldownUntil - Now);
        /// <summary>True after the server answered a feedback request with its AI-call limit ("AI feedback limit reached",
        /// HTTP 429). Cleared only when a later feedback reply succeeds: a health check cannot prove quota is available.</summary>
        public bool QuotaExhausted { get; private set; }
        /// <summary>True once a feedback reply succeeded since the last connection problem (the only proof AI replies work).</summary>
        public bool FeedbackConfirmed { get; private set; }
        public bool Reconnecting => routine != null || authRoutine != null;
        public float ReconnectCooldownRemaining => Mathf.Max(0f, reconnectReadyAt - Now);
        /// <summary>Seconds since the current connection (warm-up) attempt began; 0 when none is running. Diagnostics only;
        /// the attempt ends Offline within AIBackendConfig.WarmUpBudgetSeconds.</summary>
        public float ConnectionAttemptSeconds => routine != null && State == AIBackendReachability.Waking ? Now - attemptStartedAt : 0f;
        /// <summary>True while a Reconnect /auth/check is in flight (diagnostics only).</summary>
        public bool CheckingAccess => authRoutine != null;

        [Serializable] sealed class HealthResponse { public string status; public string ai; }

        const float ReconnectCooldownSeconds = 20f;
        const string QuotaDetail = "limit reached"; // backend 429 detail "AI feedback limit reached." (quota, not rate limit)

        Coroutine routine, authRoutine;
        UnityWebRequest active, activeAuth;
        float reconnectReadyAt, attemptStartedAt;
        bool focused = true, paused, wasInactive, recheckRequested, stopping, hintedLocal, hintedNoCode;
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
            loggedRefusals.Clear();
            Mode = AIBackendConfig.Mode;
            focused = Application.isFocused;
            lastInputAt = Now;
        }

        void Start() { StartCheck(true, "startup"); }

        // -- feedback gate -------------------------------------------------------------------

        // Refusal reasons returned by CanRequestFeedback (Console wording; PlayerNote maps them for the UI).
        public const string ReasonNoCode = "no participant access code";
        public const string ReasonCodeRejected = "participant access code not accepted";
        public const string ReasonModeChanged = "backend mode changed; rechecking";
        public const string ReasonNotChecked = "backend not checked yet";
        public const string ReasonWaking = "backend waking up";
        public const string ReasonOffline = "backend offline";
        public const string ReasonDisabled = "AI disabled on the backend";
        public const string ReasonCooldown = "AI feedback paused after a server limit";

        static readonly System.Collections.Generic.HashSet<string> loggedRefusals = new System.Collections.Generic.HashSet<string>();

        /// <summary>True when a feedback POST is worth sending now. reason explains a refusal (no secrets).
        /// Each distinct refusal reason is logged once per Play session so "local hint" replies can be diagnosed.</summary>
        public static bool CanRequestFeedback(out string reason)
        {
            reason = Refusal();
            if (reason == null) return true;
            if (loggedRefusals.Add(reason))
                Debug.Log($"AI backend [{AIBackendConfig.Mode}]: feedback not sent ({reason}); local hint shown.");
            return false;
        }

        static string Refusal()
        {
            if (AIBackendConfig.RequiresParticipantCode)
            {
                if (!AIParticipantAccess.HasCode) return ReasonNoCode;
                if (AIParticipantAccess.Rejected) return ReasonCodeRejected;
            }
            var s = Instance;
            if (s == null) return null; // no tracker (e.g. Edit Mode tools): unchanged behaviour
            if (s.Mode != AIBackendConfig.Mode) return ReasonModeChanged;
            switch (s.State)
            {
                case AIBackendReachability.Unknown: return ReasonNotChecked;
                case AIBackendReachability.Waking: return ReasonWaking;
                case AIBackendReachability.Offline: return ReasonOffline;
            }
            if (s.Service == AIServiceStatus.Disabled) return ReasonDisabled;
            if (s.FeedbackCooldownRemaining > 0f) return ReasonCooldown;
            return null;
        }

        /// <summary>Short player-facing status for a refusal reason from CanRequestFeedback.</summary>
        public static string PlayerNote(string reason)
        {
            switch (reason)
            {
                case ReasonNoCode: return "Magic Tutor needs an access code";
                case ReasonCodeRejected: return "Magic Tutor access code not accepted";
                case ReasonModeChanged:
                case ReasonNotChecked:
                case ReasonWaking: return "Magic Tutor waking up";
                case ReasonDisabled: return "Magic Tutor unavailable";
                case ReasonCooldown: return "Magic Tutor resting";
                default: return "Magic Tutor offline";
            }
        }

        /// <summary>Short player-facing status for a feedback POST that was sent but produced no usable reply.
        /// Separates network failures from authentication, rate-limit and server errors.</summary>
        public static string PlayerNoteForFailure(UnityWebRequest request)
        {
            if (request == null) return "Magic Tutor offline";
            long code = request.responseCode;
            if (code == 401 || code == 403) return "Magic Tutor access code not accepted";
            if (code == 429) return "Magic Tutor resting";
            if (code == 503) return "Magic Tutor busy";
            if (code >= 500) return "Magic Tutor server error";
            if (code >= 400) return "Magic Tutor request error";
            if (code >= 200 && code < 300) return "Magic Tutor reply unreadable"; // HTTP OK but no usable feedback
            bool timeout = request.error != null && request.error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0;
            return timeout ? "Magic Tutor timed out" : "Magic Tutor offline";
        }

        /// <summary>Feedback clients report every completed POST so the gate can react (no automatic retry).</summary>
        /// <param name="seconds">Measured round trip of the POST, for diagnostics (negative = not measured).</param>
        public static void ReportFeedbackResult(UnityWebRequest request, float seconds = -1f)
        {
            if (request == null) return;
            long code = request.responseCode;
            if (code == 401) AIParticipantAccess.MarkRejected();
            var s = Instance;
            if (s == null) return;
            s.LastFeedbackSeconds = seconds;
            s.LastFeedbackAt = DateTime.Now;
            s.LastFeedbackOutcome = request.result == UnityWebRequest.Result.Success ? "success" :
                code > 0 ? "HTTP " + code : request.result.ToString();
            if (request.result != UnityWebRequest.Result.Success) s.NoteError("AI feedback: " + s.LastFeedbackOutcome);
            if (request.result == UnityWebRequest.Result.Success)
            {
                s.MarkReachable();
                bool changed = !s.FeedbackConfirmed || s.QuotaExhausted;
                s.FeedbackConfirmed = true; s.QuotaExhausted = false;
                if (changed) Changed?.Invoke(s);
                return;
            }
            s.FeedbackConfirmed = false;
            if (code == 429)
            {
                string body = null;
                try { body = request.downloadHandler != null ? request.downloadHandler.text : null; } catch (Exception) { }
                if (body != null && body.IndexOf(QuotaDetail, StringComparison.OrdinalIgnoreCase) >= 0) s.QuotaExhausted = true;
                float wait = float.TryParse(request.GetResponseHeader("Retry-After"), out float retryAfter) && retryAfter > 0
                    ? Mathf.Min(retryAfter, DefaultLimitCooldown) : DefaultLimitCooldown;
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

        // -- manual reconnect (Developer & Recovery panel) -------------------------------------

        /// <summary>Manual reconnect: one /health warm-up check and, in Cloud mode with a code, one /auth/check.
        /// Neither calls OpenAI or uses quota. Ignored while a check runs or during the cooldown. A confirmed quota
        /// exhaustion is kept (health cannot prove quota); other feedback pauses are lifted so the next hint may try again.</summary>
        public bool Reconnect()
        {
            if (stopping || Reconnecting || Now < reconnectReadyAt) return false;
            reconnectReadyAt = Now + ReconnectCooldownSeconds;
            offlineRetry = FirstOfflineRetrySeconds;
            if (!QuotaExhausted) cooldownUntil = 0f;
            FeedbackConfirmed = false;
            StartCheck(true, "reconnect");
            if (AIBackendConfig.RequiresParticipantCode && AIParticipantAccess.HasCode) authRoutine = StartCoroutine(AuthRoutine());
            Changed?.Invoke(this);
            return true;
        }

        IEnumerator AuthRoutine()
        {
            using (var request = AIParticipantAccess.CreateCurrentCodeCheck(20))
            {
                if (request == null) { authRoutine = null; yield break; }
                activeAuth = request;
                yield return request.SendWebRequest();
                activeAuth = null;
                if (stopping) { authRoutine = null; yield break; }
                if (request.responseCode == 200) AIParticipantAccess.MarkAccepted();
                else if (request.responseCode == 401) { AIParticipantAccess.MarkRejected(); NoteError("Access check: HTTP 401"); }
                else NoteError("Access check: " + (request.responseCode > 0 ? "HTTP " + request.responseCode : request.result.ToString()));
                // 429 (failed-attempt limit), 503 or network errors leave the code state unchanged.
            }
            authRoutine = null;
            Changed?.Invoke(this);
        }

        void NoteError(string what) { LastError = what; LastErrorAt = DateTime.Now; }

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
            attemptStartedAt = started;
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
                    else
                    {
                        LastProblem = request.responseCode > 0 ? "HTTP " + request.responseCode : request.result.ToString();
                        NoteError("Health check: " + LastProblem);
                    }
                }
                if (mode != AIBackendConfig.Mode) break; // mode switched mid-check; Update starts a fresh one
                if (ok)
                {
                    LastHealthSeconds = Now - sent;
                    LastHealthAt = DateTime.Now;
                    offlineRetry = FirstOfflineRetrySeconds;
                    SetState(AIBackendReachability.Ready, service, null);
                    if (!hintedNoCode && AIBackendConfig.RequiresParticipantCode && !AIParticipantAccess.HasCode)
                    {
                        hintedNoCode = true;
#if UNITY_EDITOR
                        Debug.Log("AI backend: Cloud backend is ready but no access code is loaded, so hints stay local. " +
                                  "Use Tools > FYP > AI Backend > Set Development Access Code (this Editor session only).");
#else
                        Debug.Log("AI backend: Cloud backend is ready but no participant access code was entered; hints stay local.");
#endif
                    }
                    break;
                }
                if (!warmUp) { warmUp = true; started = attemptStartedAt = Now; SetState(AIBackendReachability.Waking, Service, LastProblem); continue; }
                if (Now - started + delay >= AIBackendConfig.WarmUpBudgetSeconds)
                {
                    SetState(AIBackendReachability.Offline, Service, LastProblem);
#if UNITY_EDITOR
                    if (!hintedLocal && mode == AIBackendMode.Local)
                    {
                        hintedLocal = true;
                        Debug.Log($"AI backend: no local backend answered at {AIBackendConfig.LocalBaseUrl}. To use the deployed backend, " +
                                  "choose Tools > FYP > AI Backend > Use Cloud Backend (saved on this machine), then " +
                                  "Set Development Access Code (this Editor session only).");
                    }
#endif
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
            if (state != AIBackendReachability.Ready) FeedbackConfirmed = false;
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

        void AbortAuth()
        {
            if (activeAuth == null) return;
            try { activeAuth.Abort(); activeAuth.Dispose(); } catch (Exception) { }
            activeAuth = null;
        }

        void Shutdown()
        {
            if (stopping) return;
            stopping = true;
            StopAllCoroutines();
            routine = null; authRoutine = null;
            AbortActive();
            AbortAuth();
        }

        void OnApplicationQuit() { Shutdown(); }

        void OnDestroy()
        {
            Shutdown();
            if (Instance == this) Instance = null;
        }
    }
}
