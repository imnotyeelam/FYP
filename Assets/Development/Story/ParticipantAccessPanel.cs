using System;
using System.Collections;
using Fyp.Development.AI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace Fyp.Development.Story
{
    /// <summary>Participant access on the Main Menu (the MainMenu's start gate). Every participant uses the Magic
    /// Tutor, so the cloud build requires a valid code before the adventure starts. The code is checked with
    /// POST /auth/check (no quota, no AI) and kept only in memory (AIParticipantAccess) for this session: it
    /// survives Replay / Main Menu, is never written to disk, logged or shown again. The Editor's Local backend
    /// mode needs no code and passes straight through.</summary>
    public class ParticipantAccessPanel : MonoBehaviour, IAdventureStartGate
    {
        public CanvasGroup group;
        public TMP_InputField codeInput;
        public TMP_Text statusText;
        public Button continueButton, backButton;
        public TMP_Text continueLabel;
        [Tooltip("Seconds before the 'waking the server' message (Render cold start).")]
        public float coldStartHintSeconds = 4f;

        const string Prompt = "Enter the access code given to you by the researcher.";
        Action<bool> pending;
        bool checking;

        void Awake()
        {
            Show(false);
            continueButton.onClick.AddListener(Submit);
            backButton.onClick.AddListener(() => Finish(false));
            codeInput.onSubmit.AddListener(_ => Submit());
            // Wake a sleeping cloud instance while the player reads the menu (GET /health: no code, no quota).
            if (AIBackendConfig.RequiresParticipantCode) StartCoroutine(WarmUp());
        }

        public IEnumerator Run(Action<bool> done)
        {
            if (!AIBackendConfig.RequiresParticipantCode || (AIParticipantAccess.HasCode && !AIParticipantAccess.Rejected))
            {
                done(true);   // Local development backend, or already accepted this session (Replay / Main Menu)
                yield break;
            }
            pending = done;
            codeInput.text = "";
            SetStatus(AIParticipantAccess.Rejected ? "Your access code was not accepted. Please enter it again." : Prompt);
            continueLabel.text = "Continue";
            Show(true);
            EventSystem.current?.SetSelectedGameObject(codeInput.gameObject);
            codeInput.ActivateInputField();
            while (pending != null) yield return null;
        }

        void Submit()
        {
            if (checking || pending == null) return;
            if (!AIParticipantAccess.IsWellFormed(codeInput.text))
            {
                SetStatus("That code doesn't look complete. Codes have 20 letters and numbers (dashes optional).");
                return;
            }
            StartCoroutine(Check(codeInput.text));
        }

        IEnumerator Check(string raw)
        {
            checking = true;
            SetInteractable(false);
            SetStatus("Checking your access code...");
            using (var request = AIParticipantAccess.CreateAccessCheck(raw, Mathf.CeilToInt(AIBackendConfig.WarmUpBudgetSeconds)))
            {
                var op = request.SendWebRequest();
                float started = Time.unscaledTime;
                bool hinted = false;
                while (!op.isDone)
                {
                    if (!hinted && Time.unscaledTime - started > coldStartHintSeconds)
                    {
                        hinted = true;
                        SetStatus("Waking the Magic Tutor server. This can take up to a minute...");
                    }
                    yield return null;
                }
                long code = request.responseCode;
                checking = false;
                SetInteractable(true);
                if (request.result == UnityWebRequest.Result.Success && code == 200)
                {
                    AIParticipantAccess.SetCode(raw);
                    Finish(true);
                }
                else if (code == 401 || code == 403)
                {
                    SetStatus("That access code was not recognised. Please check it and try again.");
                    codeInput.ActivateInputField();
                }
                else if (code == 429)
                    SetStatus("Too many attempts. Please wait a minute, then try again.");
                else
                {
                    SetStatus("The Magic Tutor server can't be reached right now. Check your internet connection and press Retry.");
                    continueLabel.text = "Retry";
                }
            }
        }

        void Finish(bool ok)
        {
            if (checking || pending == null) return;
            codeInput.text = "";   // never left on screen or in the field
            Show(false);
            var done = pending;
            pending = null;
            done(ok);
        }

        void SetStatus(string text) { if (statusText != null) statusText.text = text; }

        void SetInteractable(bool on)
        {
            continueButton.interactable = backButton.interactable = codeInput.interactable = on;
        }

        void Show(bool on)
        {
            group.alpha = on ? 1f : 0f;
            group.interactable = group.blocksRaycasts = on;
            gameObject.SetActive(true);
        }

        IEnumerator WarmUp()
        {
            using (var request = UnityWebRequest.Get(AIBackendConfig.HealthUrl))
            {
                request.timeout = Mathf.CeilToInt(AIBackendConfig.WarmUpBudgetSeconds);
                yield return request.SendWebRequest();
            }
        }
    }
}
