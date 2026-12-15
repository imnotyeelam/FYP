using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;
using Fyp.Development.AI;

namespace Fyp.Development.Recursion
{
    /// <summary>Structured context for one already-rejected answer (POST /feedback, JsonUtility).</summary>
    [Serializable]
    public sealed class ChallengeFeedbackRequest
    {
        public string playerAnswer;
        public string challengeId;
        public string ruinId;
        public string objective;
        public string question;
        public string functionCode;
        public string phase;
        public int currentStep;
        public string parameters;
        public string callStack;
        public string errorType;
        public int attemptCount;
        public string localHint;
        [Tooltip("Never shown to the model; the backend and this client use it only to withhold replies that leak it.")]
        public string protectedAnswer;
    }

    // Appended values only (Unavailable) so existing ordinals stay stable.
    public enum ChallengeFeedbackSource { None, Pending, LiveAI, Mock, Reused, Offline, Timeout, HttpError, InvalidResponse, Withheld, LocalOnly, Unavailable }

    /// <summary>
    /// Routes an already-rejected challenge answer through the established AI feedback pipeline
    /// (AIBackendConfig.FeedbackUrl -> local or cloud POST /feedback) with challenge context.
    /// When AIBackendStatus says the backend is waking, offline, AI-disabled or lacks an accepted
    /// participant code, the local hint is used at once and nothing is sent.
    /// The local hint is shown at once and kept as the offline/timeout/leak fallback. AI text never
    /// decides correctness, progression or rewards. Stale replies (newer request, Cancel on close or
    /// advance) are ignored; an identical repeat request reuses the pending/previous reply.
    /// </summary>
    public sealed class ChallengeAIFeedback : MonoBehaviour
    {
        public AIFeedbackManager manager;
        [Tooltip("Backend profile id: Ruin01Bridge, Ruin01Jump, Ruin02Staff, Ruin02Farm, FinalPortal.")]
        public string challengeId = "";
        public string ruinId = "";
        [Tooltip("Short challenge name (presentation/logging only).")]
        public string challengeName = "Recursion challenge";
        [TextArea] public string objective;
        [Tooltip("Function shown to the player, sent as context (C++ teaching text only).")]
        [TextArea] public string functionCode;
        [Tooltip("Optional reveal guards (defence in depth, never sent): a reply containing every part of any entry is withheld and the " +
                 "local hint is shown. Parts are separated by '&' and compared case-insensitively without spaces, e.g. \"awakenMagic(n-1) & awakenCrystal(n)\".")]
        public string[] revealGuards;
        [Tooltip("Legacy value kept for serialization only; AIFeedbackManager.feedbackTimeoutSeconds applies to every client.")]
        [Min(1)] public int timeoutSeconds = 12;

        /// <summary>Shared labels so players can tell live Magic Tutor replies from deterministic local hints.</summary>
        public const string TutorLabel = "<b>Magic Tutor (AI):</b> ";
        public const string PracticeTutorLabel = "<b>Magic Tutor (practice mode):</b> ";
        public const string LocalLabel = "<b>Spell Hint (local):</b> ";
        public const string TutorThinking = "<i>The Magic Tutor is thinking...</i>";
        const string ThinkingNote = "\n<size=85%><i>The Magic Tutor is thinking...</i></size>";
        const string OfflineNote = "\n<size=80%><i>(Magic Tutor offline - local hint)</i></size>";
        static string UnavailableNote(string reason) => FailureNote(AIBackendStatus.PlayerNote(reason));
        static string FailureNote(string status) => string.IsNullOrEmpty(status) ? OfflineNote : "\n<size=80%><i>(" + status + " - local hint)</i></size>";

        [Serializable] sealed class Response { public string feedback; public string source; }

        int version;
        Coroutine routine;
        string pendingKey, lastKey, lastText;
        Action<string, bool> pendingApply;
        string pendingLocal;
        readonly Dictionary<string, int> attempts = new Dictionary<string, int>();

        public bool Pending { get; private set; }
        public bool LastWasLiveAI { get; private set; }
        public ChallengeFeedbackSource LastSource { get; private set; }
        public int RequestCount { get; private set; }
        public int ReusedCount { get; private set; }
        public string LastPayload { get; private set; }
        public string LastUnavailableReason { get; private set; }

        /// <summary>Legacy overload kept for existing callers: free-text situation only.</summary>
        public void Request(string situation, string playerAnswer, string localHint, Action<string, bool> apply)
        {
            Request(new ChallengeFeedbackRequest { question = situation, playerAnswer = playerAnswer }, localHint, apply);
        }

        /// <summary>Shows localHint immediately, then replaces it with the AI hint if one arrives.</summary>
        public void Request(ChallengeFeedbackRequest data, string localHint, Action<string, bool> apply)
        {
            if (apply == null || data == null) return;
            Fill(data, localHint);
            string key = DedupeKey(data);
            if (Pending && key == pendingKey)
            {
                // Same rejected answer while a reply is in flight: keep that request, refresh its target.
                pendingApply = apply; pendingLocal = localHint;
                apply(Local(localHint) + ThinkingNote, false);
                return;
            }
            Cancel();
            if (key == lastKey && lastText != null)
            {
                ReusedCount++; LastSource = ChallengeFeedbackSource.Reused; LastWasLiveAI = true;
                apply(lastText, true);
                return;
            }
            if (manager == null || !isActiveAndEnabled)
            { LastSource = ChallengeFeedbackSource.LocalOnly; LastWasLiveAI = false; apply(Local(localHint), false); return; }
            if (!AIBackendStatus.CanRequestFeedback(out string unavailable))
            {
                // Backend not usable right now: local hint immediately, no request, no waiting.
                LastSource = ChallengeFeedbackSource.Unavailable; LastWasLiveAI = false; LastUnavailableReason = unavailable;
                apply(Local(localHint) + UnavailableNote(unavailable), false);
                return;
            }

            data.attemptCount = data.attemptCount > 0 ? data.attemptCount : NextAttempt(data);
            Pending = true; pendingKey = key; pendingApply = apply; pendingLocal = localHint;
            LastSource = ChallengeFeedbackSource.Pending;
            apply(Local(localHint) + ThinkingNote, false);
            LastPayload = JsonUtility.ToJson(data);
            RequestCount++;
            routine = StartCoroutine(Run(version, key, data.protectedAnswer, data.challengeId, LastPayload));
        }

        void Fill(ChallengeFeedbackRequest d, string localHint)
        {
            if (string.IsNullOrEmpty(d.challengeId)) d.challengeId = challengeId;
            if (string.IsNullOrEmpty(d.ruinId)) d.ruinId = ruinId;
            if (string.IsNullOrEmpty(d.objective)) d.objective = objective;
            if (string.IsNullOrEmpty(d.functionCode)) d.functionCode = functionCode;
            if (string.IsNullOrEmpty(d.localHint)) d.localHint = StripTags(localHint);
            // Respect the backend's field limits so a long field never turns into an HTTP 422.
            d.playerAnswer = Clip(d.playerAnswer ?? "", 500);
            d.challengeId = Clip(d.challengeId, 40); d.ruinId = Clip(d.ruinId, 20);
            d.objective = Clip(d.objective, 300); d.question = Clip(d.question, 300);
            d.functionCode = Clip(d.functionCode, 800); d.phase = Clip(d.phase, 40);
            d.parameters = Clip(d.parameters, 200); d.callStack = Clip(d.callStack, 200);
            d.errorType = Clip(d.errorType, 60); d.localHint = Clip(d.localHint, 300);
            d.protectedAnswer = Clip(d.protectedAnswer, 120);
            // Some local hints name the answer; never hand those to the model (it would echo them).
            if (Discloses(d.localHint, d.protectedAnswer, d.challengeId)) d.localHint = null;
            d.currentStep = Mathf.Clamp(d.currentStep, 0, 100);
        }

        int NextAttempt(ChallengeFeedbackRequest d)
        {
            string q = d.challengeId + "|" + d.question;
            attempts.TryGetValue(q, out int count);
            attempts[q] = ++count;
            return Mathf.Min(count, 1000);
        }

        static string DedupeKey(ChallengeFeedbackRequest d) =>
            string.Join("|", d.challengeId, d.question, d.phase, d.parameters, d.errorType,
                Regex.Replace(d.playerAnswer ?? "", @"\s+", "").ToLowerInvariant());

        IEnumerator Run(int requestVersion, string key, string protectedAnswer, string requestChallenge, string json)
        {
            ChallengeFeedbackSource source;
            string text = null, failureNote;
            long httpStatus;
            using (var request = AIBackendRequests.CreateFeedbackPost(json, manager.feedbackTimeoutSeconds))
            {
                float sentAt = Time.realtimeSinceStartup;
                yield return request.SendWebRequest();
                AIBackendStatus.ReportFeedbackResult(request, Time.realtimeSinceStartup - sentAt); // 401/429/503/network update the shared gate; never retried; latency for diagnostics
                if (requestVersion != version) yield break;
                httpStatus = request.responseCode;
                failureNote = AIBackendStatus.PlayerNoteForFailure(request); // network vs auth/limit/server, for the fallback note
                if (request.result != UnityWebRequest.Result.Success)
                {
                    source = request.responseCode > 0 ? ChallengeFeedbackSource.HttpError :
                        request.error != null && request.error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0 ?
                        ChallengeFeedbackSource.Timeout : ChallengeFeedbackSource.Offline;
                }
                else
                {
                    Response parsed = null;
                    try { parsed = JsonUtility.FromJson<Response>(request.downloadHandler.text); } catch (ArgumentException) { }
                    if (parsed == null) source = ChallengeFeedbackSource.InvalidResponse;
                    else if (parsed.source == "withheld") source = ChallengeFeedbackSource.Withheld;
                    else if (string.IsNullOrWhiteSpace(parsed.feedback) || (parsed.source != "openai" && parsed.source != "mock"))
                        source = ChallengeFeedbackSource.InvalidResponse;
                    else if (Discloses(parsed.feedback, protectedAnswer, requestChallenge) || Reveals(parsed.feedback, revealGuards)) source = ChallengeFeedbackSource.Withheld;
                    else { source = parsed.source == "mock" ? ChallengeFeedbackSource.Mock : ChallengeFeedbackSource.LiveAI; text = parsed.feedback.Trim(); }
                }
            }
            var apply = pendingApply; string local = pendingLocal;
            routine = null; Pending = false; pendingKey = null; pendingApply = null;
            LastSource = source;
            LastWasLiveAI = text != null;
            if (text != null)
            {
                lastKey = key;
                lastText = (source == ChallengeFeedbackSource.Mock ? PracticeTutorLabel : TutorLabel) + Fyp.Development.UI.FypUiTheme.ForFont(text);
                apply?.Invoke(lastText, true);
            }
            else
            {
                Debug.LogWarning($"{challengeName} AI feedback: {source}{(httpStatus > 0 ? " (HTTP " + httpStatus + ")" : "")}; local hint shown.", this);
                apply?.Invoke(Local(local) + (source == ChallengeFeedbackSource.Withheld ? "" : FailureNote(failureNote)), false);
            }
        }

        /// <summary>Defence in depth (the backend also checks): reject a reply containing the protected answer.</summary>
        /// <summary>Prefixes a deterministic local hint with the local label (once; empty stays empty).</summary>
        public static string Local(string hint) =>
            string.IsNullOrEmpty(hint) || hint.StartsWith(LocalLabel) ? hint : LocalLabel + hint;

        /// <summary>Multiple-choice challenges with every option visible: naming the correct call while explaining is
        /// allowed; only telling the player which option to pick is withheld. Mirrors the backend
        /// (server.py SELECTION_POLICY_CHALLENGES / directs_selection); keep both pattern lists identical.</summary>
        public static readonly HashSet<string> SelectionPolicyChallenges = new HashSet<string> { "Ruin01Bridge" };
        const string SelectVerbs = "(choose|pick|select|click|tap|go with|opt for)";
        static readonly string[] SelectionPatterns =
        {
            @"\b(correct|right|proper|expected)\s+(answer|option|choice|step|move|one)\s*(is|would be|should be|=|:)",
            @"\b(is|would be|must be)\s+(the\s+)?(correct|right|proper|expected)\s+(answer|option|choice|one|step)\b",
            @"\bthe\s+answer\s+(is|would be|should be)\b",
            @"\byou('ll|\s+will)?\s+(should|need to|must|want to|have to|ought to)\s+" + SelectVerbs + @"\b",
            @"(^|[.!?:;]\s*)" + SelectVerbs + @"\b",
        };
        static readonly string[] SelectionTargetPatterns =   // {T} = the correct option's call or text
        {
            @"\b(choose|pick|select|click|tap|go with|opt for|press|answer with|mark)\b[^.!?]{0,40}{T}",
            @"\b(try|use)\s+{T}",
            @"\bnext\b[^.!?]{0,25}?\b(is|will be|should be|would be|must be|=|:)\s*(to\s+)?(call\s+|run\s+)?{T}",
            @"{T}[^.!?]{0,25}\b(comes|runs|happens|goes|executes|is|should be|must be)\s+next\b",
            @"{T}\s*(next|now)\b",
            @"{T}\s*(is|would be)\s+(the\s+)?(answer|one|option|choice)\b",
        };

        static string NormaliseChoiceText(string text)
        {
            text = Regex.Replace((text ?? "").ToLowerInvariant(), @"\s+", " ").Trim();
            return Regex.Replace(Regex.Replace(text, @"\s*\(\s*", "("), @"\s*\)", ")");
        }

        /// <summary>True when a multiple-choice reply tells the player which option to pick or states it is correct.</summary>
        public static bool DirectsSelection(string reply, string protectedAnswer)
        {
            if (string.IsNullOrWhiteSpace(reply)) return false;
            string text = NormaliseChoiceText(reply);
            foreach (var p in SelectionPatterns) if (Regex.IsMatch(text, p)) return true;
            string target = NormaliseChoiceText(protectedAnswer);
            if (target.Length == 0) return false;
            string t = Regex.Escape(target);
            foreach (var p in SelectionTargetPatterns) if (Regex.IsMatch(text, p.Replace("{T}", t))) return true;
            return false;
        }

        /// <summary>The challenge's answer-protection policy: selection directives for the multiple-choice bridge,
        /// the strict protected-answer check (Leaks) for every other challenge.</summary>
        public static bool Discloses(string reply, string protectedAnswer, string challenge) =>
            challenge != null && SelectionPolicyChallenges.Contains(challenge)
                ? DirectsSelection(reply, protectedAnswer)
                : Leaks(reply, protectedAnswer);

        public static bool Leaks(string reply, string protectedAnswer)
        {
            if (string.IsNullOrWhiteSpace(reply) || string.IsNullOrWhiteSpace(protectedAnswer)) return false;
            string secret = Regex.Replace(protectedAnswer, @"\s+", "").ToLowerInvariant();
            if (Regex.IsMatch(secret, @"^\d+$"))
                return Regex.IsMatch(reply, $@"\bn\s*(=|==|is|equals|of|to|should be|must be)\s*{secret}\b|\({secret}\)|\b{secret}\s+(leaps?|jumps?|times|platforms?|destinations?|calls?)\b|\b(enter|type|use|choose|try)\s+{secret}\b", RegexOptions.IgnoreCase);
            return secret.Length >= 3 && Regex.Replace(reply, @"\s+", "").ToLowerInvariant().Contains(secret);
        }

        /// <summary>True when the reply contains every part of any guard entry (parts split by '&amp;', spaces ignored).</summary>
        public static bool Reveals(string reply, string[] guards)
        {
            if (string.IsNullOrWhiteSpace(reply) || guards == null) return false;
            string text = Regex.Replace(reply, @"\s+", "").ToLowerInvariant();
            foreach (var guard in guards)
            {
                if (string.IsNullOrWhiteSpace(guard)) continue;
                bool all = true; int parts = 0;
                foreach (var part in guard.Split('&'))
                {
                    string p = Regex.Replace(part, @"\s+", "").ToLowerInvariant();
                    if (p.Length == 0) continue;
                    parts++;
                    if (!text.Contains(p)) { all = false; break; }
                }
                if (all && parts > 0) return true;
            }
            return false;
        }

        /// <summary>Pure classification of a typed call answer (staff/farm), sent as errorType context.</summary>
        public static string ClassifyCallAnswer(string answer, string expectedName)
        {
            string value = Regex.Replace(answer ?? "", @"\s+", "").TrimEnd(';');
            if (value.Length == 0) return "empty answer";
            int depth = 0;
            foreach (char c in value) { if (c == '(') depth++; else if (c == ')' && --depth < 0) return "invalid syntax (unbalanced parentheses)"; }
            if (depth != 0) return "invalid syntax (unbalanced parentheses)";
            var call = Regex.Match(value, @"^(?<name>[A-Za-z_]\w*)\((?<args>.*)\)$");
            if (call.Success)
                return string.Equals(call.Groups["name"].Value, expectedName, StringComparison.Ordinal) ?
                    "incorrect argument" : "wrong function name";
            if (Regex.IsMatch(value, @"^[A-Za-z_]\w*\d+$") || Regex.IsMatch(value, @"^[A-Za-z_]\w*$") && value != "return")
                return value.StartsWith(expectedName, StringComparison.OrdinalIgnoreCase) ? "invalid syntax (missing parentheses)" : "wrong statement or function name";
            return "incorrect operation";
        }

        public static string FormatStack(string function, IEnumerable<int> frames)
        {
            var parts = new List<string>();
            foreach (int f in frames) parts.Add(function + "(" + f + ")");
            return parts.Count == 0 ? "(empty)" : string.Join(" > ", parts) + " (top last)";
        }

        static string StripTags(string s) => s == null ? null : Regex.Replace(s, "<.*?>", "");
        static string Clip(string s, int max) => s != null && s.Length > max ? s.Substring(0, max) : s;

        /// <summary>Invalidates any in-flight request (call on close, advance or a new submission).</summary>
        public void Cancel()
        {
            version++;
            if (routine != null) { StopCoroutine(routine); routine = null; }
            if (Pending) LastSource = ChallengeFeedbackSource.None;
            Pending = false; pendingKey = null; pendingApply = null;
        }

        void OnDisable() { Cancel(); }
    }
}
