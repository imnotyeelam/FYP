using System;
using UnityEngine;
using UnityEngine.Networking;

namespace Fyp.Development.AI
{
    /// <summary>
    /// Holds the participant access code for this run, in memory only. The code is never logged,
    /// serialized, saved to disk or shown again. It is sent only as the X-Participant-Code header on
    /// Cloud Mode feedback requests (never on /health).
    ///
    /// Reusable runtime interface for the future Main Menu entry screen: call SetCode(text) and check
    /// the return value (format only; the server decides validity). Without a valid code the game
    /// keeps working with local feedback.
    ///
    /// Editor only: a development code can be supplied for the current Editor session with
    /// Tools > FYP > AI Backend > Set Development Access Code. It lives in SessionState (memory,
    /// cleared when Unity exits) and the loading code is compiled out of player builds.
    /// </summary>
    public static class AIParticipantAccess
    {
        const int CodeLength = 20;
        const int MaxRawLength = 64;
        const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // Crockford base32, as on the backend

#if UNITY_EDITOR
        public const string EditorDevelopmentCodeKey = "Fyp.AIBackend.DevParticipantCode";
#endif

        static string code;

        public static bool HasCode => !string.IsNullOrEmpty(code);
        /// <summary>True after the server answered 401 for the current code; cleared by SetCode/Clear.</summary>
        public static bool Rejected { get; private set; }
        public static event Action Changed;

        /// <summary>Stores a well-formed code (hyphens/spaces ignored; O->0, I/L->1). Returns false and keeps nothing otherwise.</summary>
        public static bool SetCode(string raw)
        {
            string normalized = Normalize(raw);
            code = normalized;
            Rejected = false;
            Changed?.Invoke();
            return normalized != null;
        }

        public static void Clear()
        {
            code = null;
            Rejected = false;
            Changed?.Invoke();
        }

        /// <summary>Format check only (same rules as the backend). Never logs the input.</summary>
        public static bool IsWellFormed(string raw) => Normalize(raw) != null;

        /// <summary>POST /auth/check for a code typed on the start screen (no quota, no AI). Returns null when the
        /// code is malformed. The code goes only into the request header; it is not stored until SetCode.</summary>
        public static UnityWebRequest CreateAccessCheck(string raw, int timeoutSeconds)
        {
            string normalized = Normalize(raw);
            if (normalized == null) return null;
            var request = new UnityWebRequest(AIBackendConfig.AuthCheckUrl, UnityWebRequest.kHttpVerbPOST)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = Mathf.Clamp(timeoutSeconds, 1, 120),
            };
            request.SetRequestHeader(AIBackendConfig.ParticipantHeader, normalized);
            return request;
        }

        internal static void ApplyHeader(UnityWebRequest request)
        {
            if (HasCode) request.SetRequestHeader(AIBackendConfig.ParticipantHeader, code);
        }

        /// <summary>/auth/check for the code already held in memory (manual Reconnect). Null without a code.
        /// No quota, no AI; the code goes only into the request header.</summary>
        internal static UnityWebRequest CreateCurrentCodeCheck(int timeoutSeconds) =>
            HasCode ? CreateAccessCheck(code, timeoutSeconds) : null;

        /// <summary>The server accepted the held code again (manual Reconnect after a rejection).</summary>
        internal static void MarkAccepted()
        {
            if (!HasCode || !Rejected) return;
            Rejected = false;
            Changed?.Invoke();
        }

        internal static void MarkRejected()
        {
            if (!HasCode || Rejected) return;
            Rejected = true;
            Debug.Log("AI backend: participant code was not accepted; local hints will be used.");
            Changed?.Invoke();
        }

        static string Normalize(string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw.Length > MaxRawLength) return null;
            var chars = new char[CodeLength];
            int count = 0;
            foreach (char c0 in raw.ToUpperInvariant())
            {
                if (c0 == ' ' || c0 == '-' || c0 == '_' || c0 == '\t') continue;
                char c = c0 == 'O' ? '0' : c0 == 'I' || c0 == 'L' ? '1' : c0;
                if (count == CodeLength || Alphabet.IndexOf(c) < 0) return null;
                chars[count++] = c;
            }
            return count == CodeLength ? new string(chars) : null;
        }

#if UNITY_EDITOR
        // Runs at the start of every Play session in the Editor only (compiled out of builds).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void LoadEditorDevelopmentCode()
        {
            code = null;
            Rejected = false;
            string dev = UnityEditor.SessionState.GetString(EditorDevelopmentCodeKey, "");
            if (dev.Length > 0) code = Normalize(dev);
        }
#endif
    }
}
