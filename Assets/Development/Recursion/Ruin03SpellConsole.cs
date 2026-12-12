using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Fyp.Development.Recursion
{
    /// <summary>Ruin III "The Guardian's Trial": the Recursive Spell Console. The player writes the complete awakenMagic function;
    /// validation is local (Ruin03SpellLanguage: restricted parser + interpreter, never native execution). Optional challenge:
    /// it never touches fragments or main-story progression. Phase B: no crystal simulation; a correct spell stores its trace
    /// (LastResult.Trace) and raises SpellCast for Phase C.</summary>
    public sealed class Ruin03SpellConsole : MonoBehaviour, ISharedInteractionTarget
    {
        [Header("Player")]
        public Transform player;
        public PlayerMovement movement;
        [Tooltip("Gameplay follow camera behaviour (disabled while the console is open so the mouse does not turn the view).")]
        public MonoBehaviour cameraFollow;

        [Header("UI")]
        public GameObject panel;
        public TMP_Text title, taskText, signatureText, helperText, statusText, feedbackText, tutorText;
        public TMP_Text helperSignatureText;
        [Tooltip("Optional: the helper's call example (code font) and the closing note under it.")]
        public TMP_Text helperExampleText, helperNoteText;
        public TMP_InputField codeInput;
        public Image feedbackBox, feedbackAccent;
        public Button castButton, clearButton, closeButton;

        [Header("Magic Tutor")]
        [Tooltip("Established AI hint pipeline. Correctness is always local; the tutor only phrases a hint.")]
        public ChallengeAIFeedback aiFeedback;
        [Tooltip("After a rejected cast, request a Magic Tutor hint through the shared pipeline (participant access, quota, " +
                 "timeout and offline fallback unchanged). The local hint is always shown first.")]
        public bool useMagicTutor = true;

        [Header("Phase C simulation")]
        [Tooltip("Plays the validated trace on the crystals after an accepted cast.")]
        public Ruin03CrystalSimulation simulation;
        [Tooltip("How long the accepted feedback stays visible before the console closes and the simulation starts.")]
        [Min(0f)] public float launchDelay = 1.6f;

        [Header("Interaction")]
        [Min(1f)] public float interactionRange = 3f;

        public bool IsOpen { get; private set; }
        public bool Solved { get; private set; }
        public int Attempts { get; private set; }
        public SpellResult LastResult { get; private set; }
        /// <summary>Raised after every cast (correct or not). Phase C plays the crystal simulation from result.Trace.</summary>
        public event Action<SpellResult> SpellCast;

        bool moveBefore, cameraBefore, allowBefore, visibleBefore, navigationBefore;
        UnityEngine.EventSystems.EventSystem navigationSystem;
        CursorLockMode lockBefore;

        public const string Title = "The Guardian's Trial - Awaken the Ancient Crystals";
        public const string TaskLine = "Write the complete recursive function awakenMagic(int n). It must awaken crystals 1 to n, one by one, in ascending order.";
        public const string Signature = "void awakenMagic(int n)";
        public const string HelperSignature = "void awakenCrystal(int k)";
        public const string HelperHeading = "Available Helper Function";
        public const string HelperDoc = "This function is already provided. It awakens the crystal with the given number.";
        public const string HelperExampleLabel = "Example:";
        public const string HelperExample = "awakenCrystal(2);\n// Awakens crystal number 2";
        public const string HelperNote = "You only need to call this function, not define it.";
        public static readonly string[,] Examples = { { "awakenMagic(0)", "No crystals awakened" }, { "awakenMagic(3)", "1, 2, 3" }, { "awakenMagic(5)", "1, 2, 3, 4, 5" } };
        public static readonly string[] Requirements = { "Use recursion.", "Include a base case.", "Awaken crystals during the return phase.", "No loops or extra variables.", "No additional functions." };
        public const string KeysHint = "Tab indent  |  Ctrl+Enter cast  |  Esc close";
        const string Placeholder = "// Write the complete awakenMagic function here.";
        // Development reference only: given to the AI pipeline as protectedAnswer so replies that leak it are withheld. Never shown.
        /// <summary>Magic Tutor replies are withheld if they spell out the recursive step in order or the exact base case.</summary>
        public static readonly string[] TutorRevealGuards = { "awakenMagic(n-1) & awakenCrystal(n)", "if(n==0)return", "if(n<=0)return", "if(n<1)return" };
        const string ProtectedReference = "void awakenMagic(int n) { if (n == 0) { return; } awakenMagic(n - 1); awakenCrystal(n); }";

        // ------------------------------------------------------------------ shared E interaction
        public bool UsesSharedInteraction => true;
        public Transform InteractionOrigin => transform;
        public float SharedInteractionRange => interactionRange;
        public bool CanSharedInteract => isActiveAndEnabled && !IsOpen && (simulation == null || !simulation.IsPlaying) && player != null && movement != null && movement.enabled && CursorManager.allowCursorLock;
        public string SharedHint => Solved ? "Press [E] to review your spell at the Recursive Spell Console" : "Press [E] to use the Recursive Spell Console";
        public void InteractFromShared() { if (CanSharedInteract) Open(); }

        void Start()
        {
            if (panel != null) panel.SetActive(false);
            if (castButton != null) castButton.onClick.AddListener(Cast);
            if (clearButton != null) clearButton.onClick.AddListener(ClearCode);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (codeInput != null)
            {
                codeInput.lineType = TMP_InputField.LineType.MultiLineNewline;
                codeInput.characterLimit = Ruin03SpellLanguage.MaxSourceLength;
                codeInput.onValidateInput += BlockTabCharacter;
                codeInput.restoreOriginalTextOnEscape = false;   // Esc closes the console; the draft is kept for the session
                codeInput.onFocusSelectAll = false;                // reopening keeps the caret instead of selecting the whole draft
                if (codeInput.placeholder is TMP_Text ph) ph.text = Placeholder;
            }
            if (title != null) title.text = Title;
            if (taskText != null) taskText.text = TaskLine;
            if (signatureText != null) signatureText.text = Signature;
            if (helperSignatureText != null) helperSignatureText.text = HelperSignature;
            if (helperText != null) helperText.text = HelperDoc;
            if (helperExampleText != null) helperExampleText.text = HelperExample;
            if (helperNoteText != null) helperNoteText.text = HelperNote;
        }

        // Tab is handled in Update (four spaces); the raw tab character is dropped. Ctrl+Enter casts, so its newline is dropped too.
        // Only while Enter itself is held: Ctrl+V paste also runs every clipboard character through this validator with Ctrl
        // held, and its line breaks must be kept (dropping '\n' from CRLF left bare '\r', so pasted lines overlapped on line 1).
        char BlockTabCharacter(string text, int index, char added)
        {
            if (added == '\t') return '\0';
            var kb = Keyboard.current;
            if (added == '\n' && kb != null && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed) &&
                (kb.enterKey.isPressed || kb.numpadEnterKey.isPressed)) return '\0';
            return added;
        }

        // ------------------------------------------------------------------ open / close (modal, cursor and control restore)
        public void Open()
        {
            if (IsOpen || panel == null) return;
            IsOpen = true;
            moveBefore = movement != null && movement.enabled;
            cameraBefore = cameraFollow != null && cameraFollow.enabled;
            allowBefore = CursorManager.allowCursorLock;
            visibleBefore = Cursor.visible; lockBefore = Cursor.lockState;
            if (movement != null) movement.enabled = false;
            if (cameraFollow != null) cameraFollow.enabled = false;
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(true);
            else { CursorManager.allowCursorLock = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            // The UI module's Submit (bound to Enter) deactivates a focused TMP_InputField even in MultiLineNewline mode,
            // so plain Enter never reached the editor as a newline. Navigation/Submit is suspended while the console is
            // open (buttons are mouse-driven; Esc, Tab and Ctrl+Enter are handled in Update) and restored on Close.
            navigationSystem = UnityEngine.EventSystems.EventSystem.current;
            navigationBefore = navigationSystem != null && navigationSystem.sendNavigationEvents;
            if (navigationSystem != null) navigationSystem.sendNavigationEvents = false;
            panel.SetActive(true);
            if (LastResult == null) Present(Solved ? "" : "Write your spell, then press Cast Spell.", Kind.Info);
            RefreshStatus();
            codeInput?.ActivateInputField();
        }

        public void Close()
        {
            if (!IsOpen) return;
            if (launching != null) { StopCoroutine(launching); launching = null; }   // closing early cancels the pending simulation
            SetCastInteractable(true);
            if (aiFeedback != null) aiFeedback.Cancel();
            IsOpen = false;
            if (panel != null) panel.SetActive(false);
            if (navigationSystem != null) { navigationSystem.sendNavigationEvents = navigationBefore; navigationSystem = null; }
            if (movement != null) movement.enabled = moveBefore;
            if (cameraFollow != null) cameraFollow.enabled = cameraBefore;
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(false);
            CursorManager.allowCursorLock = allowBefore;
            Cursor.visible = visibleBefore; Cursor.lockState = lockBefore;
        }

        void OnDisable() { if (IsOpen) Close(); }

        Coroutine launching;

        // Shows the accepted feedback briefly, closes the console (restoring its saved state, draft kept) and hands over to the simulation.
        System.Collections.IEnumerator Launch(SpellResult accepted)
        {
            SetCastInteractable(false);
            float end = Time.unscaledTime + launchDelay;
            while (Time.unscaledTime < end) { if (!IsOpen) { launching = null; yield break; } yield return null; }
            launching = null;
            Close();
            if (simulation != null) simulation.Play(accepted.Trace);
        }

        void SetCastInteractable(bool on) { if (castButton != null) castButton.interactable = on; if (clearButton != null) clearButton.interactable = on; }
        void OnDestroy()
        {
            if (castButton != null) castButton.onClick.RemoveListener(Cast);
            if (clearButton != null) clearButton.onClick.RemoveListener(ClearCode);
            if (closeButton != null) closeButton.onClick.RemoveListener(Close);
            if (codeInput != null) codeInput.onValidateInput -= BlockTabCharacter;
        }

        void Update()
        {
            if (!IsOpen) return;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame) { Close(); return; }
                bool focused = codeInput != null && codeInput.isFocused;
                if (focused && kb.tabKey.wasPressedThisFrame) InsertAtCaret("    ");
                if ((kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed) && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) Cast();
            }
            RefreshStatus();
        }

        void InsertAtCaret(string s)
        {
            int a = Mathf.Min(codeInput.stringPosition, codeInput.selectionStringAnchorPosition), b = Mathf.Max(codeInput.stringPosition, codeInput.selectionStringAnchorPosition);
            a = Mathf.Clamp(a, 0, codeInput.text.Length); b = Mathf.Clamp(b, 0, codeInput.text.Length);
            if (codeInput.text.Length - (b - a) + s.Length > Ruin03SpellLanguage.MaxSourceLength) return;
            codeInput.text = codeInput.text.Substring(0, a) + s + codeInput.text.Substring(b);
            codeInput.stringPosition = codeInput.selectionStringAnchorPosition = a + s.Length;
        }

        void RefreshStatus()
        {
            if (statusText == null || codeInput == null) return;
            int pos = Mathf.Clamp(codeInput.stringPosition, 0, codeInput.text.Length), line = 1, col = 1;
            for (int i = 0; i < pos; i++) { if (codeInput.text[i] == '\n') { line++; col = 1; } else col++; }
            // The latest cast and the session's completed trial are reported separately, so a rejected spell never reads as a success.
            string last = LastResult == null ? "Not yet cast" : LastResult.IsCorrect ? $"<color=#{ColorUtility.ToHtmlStringRGB(Fyp.Development.UI.FypUiTheme.CorrectText)}>Last cast: accepted</color>" : $"<color=#{ColorUtility.ToHtmlStringRGB(Fyp.Development.UI.FypUiTheme.IncorrectText)}>Last cast: rejected</color>";
            string state = $"{last}   |   Attempts: {Attempts}" + (Solved && (LastResult == null || !LastResult.IsCorrect) ? "   |   Trial already completed" : "");
            statusText.text = $"Line {line}, Col {col}   |   {codeInput.text.Length}/{Ruin03SpellLanguage.MaxSourceLength}   |   {state}";
        }

        public void ClearCode()
        {
            if (codeInput == null) return;
            codeInput.text = ""; codeInput.ActivateInputField();
        }

        // ------------------------------------------------------------------ validation and feedback
        enum Kind { Info, Correct, Incorrect, Hint }

        public void Cast()
        {
            if (!IsOpen || codeInput == null || launching != null) return;   // one accepted cast launches once
            string code = codeInput.text;
            var result = Ruin03SpellLanguage.Validate(code);
            Attempts++; LastResult = result;
            if (result.IsCorrect)
            {
                Solved = true;
                Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.AnswerCorrect);
                if (aiFeedback != null) aiFeedback.Cancel();
                bool simulate = simulation != null && simulation.isActiveAndEnabled && !simulation.IsPlaying && Ruin03CrystalSimulation.IsPlayable(result.Trace);
                Present(simulate ? result.Message + "\nWatch the crystals as your spell unfolds..." : result.Message, Kind.Correct);
                SetTutor("");
                if (simulate) launching = StartCoroutine(Launch(result));
            }
            else
            {
                Present(result.Message, Kind.Incorrect);
                Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.AnswerWrong);
                string local = Ruin03SpellLanguage.LocalHint(result.Verdict);
                SetTutor(ChallengeAIFeedback.LocalLabel + local);
                if (useMagicTutor && aiFeedback != null)
                {
                    int askedAttempt = Attempts;
                    aiFeedback.Request(new ChallengeFeedbackRequest
                    {
                        challengeId = "Ruin03GuardianTrial", ruinId = "Ruin03", playerAnswer = code, currentStep = 1, attemptCount = Attempts,
                        objective = "Write a recursive function awakenMagic(int n) that awakens crystals 1..n in ascending order as the calls return.",
                        question = "Write the complete awakenMagic(int n) function. Helper: awakenCrystal(int k) awakens crystal k.",
                        functionCode = code, phase = "Writing the function before casting",
                        parameters = result.FailingN >= 0 ? $"failing test input n = {result.FailingN}" : "tested with n = 0..5",
                        callStack = result.Trace.Count > 0 ? Ruin03SpellLanguage.FormatTrace(result.Trace.GetRange(0, Mathf.Min(14, result.Trace.Count))) : "(not run)",
                        errorType = Ruin03SpellLanguage.ErrorCategory(result.Verdict), localHint = local, protectedAnswer = ProtectedReference
                    }, ChallengeAIFeedback.LocalLabel + local,
                    (text, live) => { if (IsOpen && Attempts == askedAttempt && !Solved) SetTutor(text, live); });
                }
            }
            RefreshStatus();
            SpellCast?.Invoke(result);
        }

        // One feedback area: the validator's result (immediate, local) and the tutor section (local hint, then the
        // Magic Tutor reply when it arrives). A live AI reply comes first; the validator line stays below it.
        string validatorMessage = "", tutorSection = "";
        bool tutorLive;
        ScrollRect feedbackScroll;

        void Present(string message, Kind kind)
        {
            validatorMessage = message ?? "";
            Compose();
            var fill = kind == Kind.Correct ? Fyp.Development.UI.FypUiTheme.CorrectFill : kind == Kind.Incorrect ? Fyp.Development.UI.FypUiTheme.IncorrectFill : Fyp.Development.UI.FypUiTheme.InfoFill;
            var accent = kind == Kind.Correct ? Fyp.Development.UI.FypUiTheme.CorrectText : kind == Kind.Incorrect ? Fyp.Development.UI.FypUiTheme.IncorrectText : Fyp.Development.UI.FypUiTheme.MagicGold;
            if (feedbackBox != null) feedbackBox.color = fill;
            if (feedbackAccent != null) feedbackAccent.color = accent;
        }

        void SetTutor(string text, bool live = false)
        {
            tutorSection = text ?? ""; tutorLive = live && tutorSection.Length > 0;
            Compose();
        }

        void Compose()
        {
            if (feedbackText == null) return;
            string validator = Fyp.Development.UI.FypUiTheme.ForFont(validatorMessage);
            string tutor = Fyp.Development.UI.FypUiTheme.ForFont(tutorSection);
            string text = tutor.Length == 0 ? validator
                : tutorLive ? tutor + (validator.Length > 0 ? "\n<size=88%><color=#5C4B3B>" + validator + "</color></size>" : "")
                : validator + (validator.Length > 0 ? "\n" : "") + tutor;
            feedbackText.text = text;
            if (tutorText != null) tutorText.text = "";   // legacy separate tutor box (hidden)
            if (feedbackScroll == null) feedbackScroll = feedbackText.GetComponentInParent<ScrollRect>(true);
            if (feedbackScroll != null) { Canvas.ForceUpdateCanvases(); feedbackScroll.verticalNormalizedPosition = 1f; }
        }

#if UNITY_EDITOR
        /// <summary>Editor/developer test entry: opens the console regardless of distance. Never grants progression.</summary>
        public void DeveloperOpen() { if (Application.isEditor && !IsOpen) Open(); }
#endif
    }
}
