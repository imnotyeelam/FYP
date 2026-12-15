using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Fyp.Development.Recursion
{
    public sealed class Ruin02HarvestConsole : MonoBehaviour, ISharedInteractionTarget
    {
        public Ruin02FarmSimulation simulation;
        public Transform player, cameraView;
        public PlayerMovement movement;
        [Tooltip("Gameplay follow camera behaviour (CameraFollow, or the production CwpThirdPersonCamera).")]
        public MonoBehaviour cameraFollow;
        public GameObject panel;
        public TMP_Text code, state, feedback;
        public TMP_InputField input;
        public UnityEngine.UI.Button submit, close;
        [Tooltip("Optional presentation view (UI-B). Reads state only.")]
        public Ruin02HarvestConsoleView view;
        [Tooltip("Established AI feedback pipeline for rejected expressions (local hint is the offline fallback).")]
        public ChallengeAIFeedback aiFeedback;
        [Tooltip("Floating farm status board; hidden while the console is open, restored on close.")]
        public GameObject statusBoard;
        bool statusBoardBefore;
        [Tooltip("Optional shared notification banner (Canvas/FragmentRewardToast). Presentation only: while the console is open the banner is centred over the farm view so the console never hides it; restored on close.")]
        public RectTransform notificationBanner;
        Vector2 bannerMinBefore, bannerMaxBefore;
        bool bannerMoved;
        [Tooltip("Console view FOV for a narrow (4:3) split viewport and a wide (16:9) one; interpolated by aspect.")]
        public float narrowAspectFov = 66f, wideAspectFov = 66f;
        public bool IsOpen { get; private set; }
        bool moveBefore, cameraBefore, allowBefore, visibleBefore, closePending;
        CursorLockMode lockBefore;
        Vector3 cameraPosition;
        Rect cameraRect;
        float cameraFov;
        Quaternion cameraRotation;
        string message = "";
        /// <summary>Definitions of the helper functions the harvest spell can call (shown before the third blank).
        /// Neutral parameter names: explains the helpers without spelling out the Row 3 answer.</summary>
        public const string HelperNote = "Helpers: hasCrop(r, p) is true when plot p of row r holds a carrot; " +
            "collectCrop(r, p) harvests it.";
        HarvestConsoleMessageKind messageKind = HarvestConsoleMessageKind.Info;
        int rowsAtMessage;
        // Layout only: the code well keeps its designed size (21) and shrinks just enough on narrow (4:3) screens
        // so the longest line, "return plot[r][p] == CARROT;", is never cut off by the viewport mask.
        const float CodeMinFontSize = 18f;
        float codeBaseFontSize, codeFitWidth = -1f;
        int codeFitLength = -1;
        // Wizard visuals are hidden while the console camera is active; controller/colliders are untouched.
        Renderer[] hiddenRenderers;
        bool[] hiddenRendererStates;
        public bool UsesSharedInteraction => true;
        public Transform InteractionOrigin => transform;
        [Tooltip("Shared E range from the console marker (just in front of the Harvest Console board).")]
        [Min(1f)] public float interactionRange = 3.5f;
        public float SharedInteractionRange => interactionRange;
        public bool CanSharedInteract => isActiveAndEnabled && !IsOpen && simulation != null && (guide == null || !guide.IsOpen) &&
            !simulation.IsRunning && player != null && CursorManager.allowCursorLock;
        [Tooltip("Phase D: the Simulation Guide must be finished (explicit Finish) before the challenge opens.")]
        public Ruin02FarmGuideUI guide;
        bool GuideRequired => guide != null && !guide.GuidedLessonCompleted;
        public string SharedHint => GuideRequired ? "Press [E] to Study the Harvest Guide" : "Press [E] to use the Magic Harvest Console";
        public void InteractFromShared()
        {
            if (!CanSharedInteract) return;
            Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.MagicStoneActivation);
            if (GuideRequired) { if (!guide.IsOpen) guide.Open(); return; }
            Open();
        }

        void Start()
        {
            panel.SetActive(false);
            submit.onClick.AddListener(Submit);
            close.onClick.AddListener(RequestClose);
            input.onSubmit.AddListener(OnEnter);
        }
        void OnEnter(string value) { Submit(); }

        public static bool Matches(int row, string answer)
        {
            // Parentheses only group these side-effect-free expressions. Reject all other tokens.
            string compact = Regex.Replace(answer ?? "", @"\s+", "");
            int depth = 0;
            foreach (char c in compact)
            {
                if (c == '(') depth++;
                if (c == ')' && --depth < 0) return false;
            }
            if (depth != 0) return false;
            // Reduce only grouping around complete operands or expressions.
            string previous;
            do
            {
                previous = compact;
                compact = Regex.Replace(compact, @"\((n|row|0|1|n==0|0==n|n-1|hasCrop\(row,n\))\)", "$1");
            } while (compact != previous);
            return row == 1 ? compact == "n==0" || compact == "0==n" :
                row == 2 ? compact == "n-1" : row == 3 && compact == "hasCrop(row,n)";
        }

        /// <summary>AI context only (never affects validation): what kind of mistake the rejected expression is.</summary>
        public static string ClassifyFarmAnswer(int row, string answer)
        {
            string compact = Regex.Replace(answer ?? "", @"\s+", "");
            if (compact.Length == 0) return "empty answer";
            int depth = 0;
            foreach (char c in compact) { if (c == '(') depth++; else if (c == ')' && --depth < 0) break; }
            if (depth != 0 || compact.Contains(";")) return "invalid syntax";
            if (row == 1)
                return Regex.IsMatch(compact, @"(^|[^=!<>])=($|[^=])") ? "invalid syntax (assignment = instead of comparison)" :
                    compact.Contains("==") || compact.Contains("<") || compact.Contains(">") || compact.Contains("!=") ? "incorrect base-case condition" :
                    "not a true/false condition";
            if (row == 2)
                return compact.Contains("+") ? "argument grows instead of shrinking" :
                    compact == "n" ? "argument does not change (infinite recursion)" : "incorrect argument";
            var call = Regex.Match(compact, @"^(?<name>[A-Za-z_]\w*)\((?<args>.*)\)$");
            if (!call.Success) return "not a function-call condition";
            return call.Groups["name"].Value != "hasCrop" ? "wrong function name" : "incorrect arguments";
        }

        void Open()
        {
            IsOpen = true;
            moveBefore = movement.enabled;
            cameraBefore = cameraFollow.enabled;
            allowBefore = CursorManager.allowCursorLock;
            visibleBefore = Cursor.visible;
            lockBefore = Cursor.lockState;
            cameraPosition = cameraFollow.transform.position;
            cameraRotation = cameraFollow.transform.rotation;
            var camera = cameraFollow.GetComponent<Camera>();
            cameraRect = camera.rect;
            cameraFov = camera.fieldOfView;
            movement.enabled = false;
            cameraFollow.enabled = false;
            cameraFollow.transform.SetPositionAndRotation(cameraView.position, cameraView.rotation);
            camera.rect = new Rect(0f, 0f, .65f, 1f);
            // Presentation: keep the whole farm framed at 4:3 while filling the view at 16:9.
            float viewAspect = .65f * Screen.width / Mathf.Max(1f, Screen.height);
            camera.fieldOfView = Mathf.Lerp(narrowAspectFov, wideAspectFov, Mathf.InverseLerp(.65f * 4f / 3f, .65f * 16f / 9f, viewAspect));
            CursorManager.Instance.SetUIOpen(true);
            KeepNotificationOverFarmView(.65f);
            HidePlayerVisuals();
            if (statusBoard != null) { statusBoardBefore = statusBoard.activeSelf; statusBoard.SetActive(false); }
            panel.SetActive(true);
            message = simulation.IsComplete ? "" :
                $"Row {simulation.CompletedRows + 1} of 3: type the missing expression, then press Run Row." +
                (simulation.CompletedRows + 1 == 3 ? "\n" + HelperNote : "");
            messageKind = HarvestConsoleMessageKind.Info;
            closePending = false;
            input.text = "";
            Refresh();
            input.ActivateInputField();
        }

        public void Submit()
        {
            if (!IsOpen || simulation.IsRunning || simulation.IsComplete) return;
            int row = simulation.CompletedRows + 1;
            if (!Matches(row, input.text))
            {
                message = row == 1 ? "Which value means there are no positions left?" :
                    row == 2 ? "Each recursive call must move closer to the base case. Which position should the next call check?" :
                    "Test whether the current row and position contain a crop.";
                messageKind = HarvestConsoleMessageKind.Incorrect;
                Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.AnswerWrong);
                if (aiFeedback != null)
                {
                    int askedRow = row; string blank = row == 1 ? "the base-case condition" : row == 2 ? "the recursive call's argument" : "the plot occupancy check";
                    // Send only the code the player can see (with this row's blank) so the AI is never given the answer.
                    aiFeedback.functionCode =
                        $"void harvest(int row, int n) {{ if ({(row == 1 ? "____" : "n == 0")}) return; harvest(row, {(row == 2 ? "____" : "n - 1")}); " +
                        $"if ({(row == 3 ? "____" : "hasCrop(row, n)")}) collectCrop(row, n); }}  Initial call per row: harvest(row, 10)";
                    aiFeedback.Request(new ChallengeFeedbackRequest {
                            challengeId = "Ruin02Farm", ruinId = "Ruin02", playerAnswer = input.text, currentStep = row,
                            question = $"Row {row} of 3: fill in {blank} (the ____) of harvest(row, n).",
                            functionCode = aiFeedback.functionCode, phase = "Editing the code before the row runs",
                            parameters = $"row = {row}, starting n = 10; rows harvested so far = {simulation.CompletedRows}",
                            callStack = "(empty - harvest(row, 10) has not been called yet)",
                            errorType = ClassifyFarmAnswer(row, input.text),
                            protectedAnswer = row == 1 ? "n == 0" : row == 2 ? "n - 1" : "hasCrop(row, n)" },
                        message,
                        (text, live) => { if (!IsOpen || simulation.IsRunning || simulation.CompletedRows + 1 != askedRow) return;
                            message = text; messageKind = live ? HarvestConsoleMessageKind.Hint : HarvestConsoleMessageKind.Incorrect; Refresh(); });
                }
                Refresh();
                return;
            }
            aiFeedback?.Cancel();
            message = "Correct! Watch the calls go down first, then each plot is checked on the way back.";
            messageKind = HarvestConsoleMessageKind.Correct;
            Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.AnswerCorrect);
            rowsAtMessage = simulation.CompletedRows;
            input.text = "";
            simulation.StartNextRow();
            Refresh();
        }

        void Update()
        {
            if (!IsOpen) return;
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) RequestClose();
            if (closePending && !simulation.IsRunning) { ClosePanel(); return; }
            Refresh();
        }

        void FitCodeWidth()
        {
            if (codeBaseFontSize <= 0f) codeBaseFontSize = code.fontSize;
            float available = code.rectTransform.rect.width - code.margin.x - code.margin.z;
            if (available <= 0f || (Mathf.Approximately(available, codeFitWidth) && code.text.Length == codeFitLength)) return;
            codeFitWidth = available; codeFitLength = code.text.Length;
            // Preferred width scales linearly with font size: measure at the current size, convert to the base size.
            float needed = code.GetPreferredValues(code.text, 100000f, 100000f).x * codeBaseFontSize / code.fontSize;
            code.fontSize = needed <= available ? codeBaseFontSize
                : Mathf.Max(CodeMinFontSize, Mathf.Floor(codeBaseFontSize * available / needed * 10f) / 10f);
        }

        public void RequestClose()
        {
            if (!IsOpen) return;
            if (simulation.IsRunning)
            {
                closePending = true;
                message = "Closing when this row finishes. Row progress will be kept.";
                messageKind = HarvestConsoleMessageKind.Queued;
            }
            else ClosePanel();
        }

        void Refresh()
        {
            int row = Mathf.Min(3, simulation.CompletedRows + 1);
            if (!simulation.IsRunning && !simulation.IsComplete && !closePending &&
                messageKind == HarvestConsoleMessageKind.Correct && simulation.CompletedRows > rowsAtMessage)
            {
                message = $"Row {simulation.CompletedRows} harvested! Row {row} starts its own call chain, again from n = 10. " +
                    $"Fill in the missing expression for Row {row}." +
                    (row == 3 ? "\n" + HelperNote : "");
                messageKind = HarvestConsoleMessageKind.Info;
            }
            var step = simulation.IsRunning ? simulation.CurrentStep : null;
            code.text = Ruin02HarvestConsoleView.BuildCode(row, simulation.IsRunning, step?.Phase);
            FitCodeWidth();
            string phase = step == null ? "Ready" : step.Phase == HarvestPhase.Call ? "Calling down" :
                step.Phase == HarvestPhase.Base ? "Base case reached" : "Returning";
            // "Magical Farm Completed!" is asserted by the H3 Play check; keep the phrase.
            state.text = simulation.IsComplete ? "Magical Farm Completed!" :
                $"Row {row} of 3  |  {phase}  |  n = {step?.N ?? 10}";
            feedback.text = simulation.IsComplete ? "" : Fyp.Development.UI.FypUiTheme.ForFont(message);
            if (view != null) view.Present(feedback.text, messageKind, closePending);
            input.gameObject.SetActive(!simulation.IsRunning && !simulation.IsComplete);
            submit.gameObject.SetActive(!simulation.IsRunning && !simulation.IsComplete);
            close.GetComponentInChildren<TMP_Text>().text = closePending ? "Closing after row..." : "Close [ESC]";
        }

        void HidePlayerVisuals()
        {
            hiddenRenderers = player != null ? player.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
            hiddenRendererStates = new bool[hiddenRenderers.Length];
            for (int i = 0; i < hiddenRenderers.Length; i++)
            {
                hiddenRendererStates[i] = hiddenRenderers[i].enabled;
                hiddenRenderers[i].enabled = false;
            }
        }

        void RestorePlayerVisuals()
        {
            if (hiddenRenderers == null) return;
            for (int i = 0; i < hiddenRenderers.Length; i++)
                if (hiddenRenderers[i] != null) hiddenRenderers[i].enabled = hiddenRendererStates[i];
            hiddenRenderers = null;
            hiddenRendererStates = null;
        }

        // The console covers the right of the screen and the farm camera renders into the left viewWidth.
        // Centre the shared banner (same art, timer and text) over that view, never wider than it.
        void KeepNotificationOverFarmView(float viewWidth)
        {
            if (notificationBanner == null || bannerMoved) return;
            bannerMinBefore = notificationBanner.anchorMin;
            bannerMaxBefore = notificationBanner.anchorMax;
            float width = Mathf.Min(bannerMaxBefore.x - bannerMinBefore.x, viewWidth - .04f);
            float centre = viewWidth * .5f;
            notificationBanner.anchorMin = new Vector2(centre - width * .5f, bannerMinBefore.y);
            notificationBanner.anchorMax = new Vector2(centre + width * .5f, bannerMaxBefore.y);
            bannerMoved = true;
        }

        void RestoreNotificationBanner()
        {
            if (!bannerMoved) return;
            bannerMoved = false;
            if (notificationBanner == null) return;
            notificationBanner.anchorMin = bannerMinBefore;
            notificationBanner.anchorMax = bannerMaxBefore;
        }

        void ClosePanel()
        {
            RestoreNotificationBanner();
            // Unity's == null (not ?.) also catches objects already destroyed during scene teardown,
            // e.g. leaving Play Mode with the console open, when OnDisable runs after siblings are gone.
            if (aiFeedback != null) aiFeedback.Cancel();
            IsOpen = false;
            closePending = false;
            if (panel != null) panel.SetActive(false);
            RestorePlayerVisuals();
            if (statusBoard != null) statusBoard.SetActive(statusBoardBefore);
            if (movement != null) movement.enabled = moveBefore;
            if (cameraFollow != null)
            {
                cameraFollow.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
                if (cameraFollow.TryGetComponent<Camera>(out var camera))
                {
                    camera.rect = cameraRect;
                    camera.fieldOfView = cameraFov;
                }
                cameraFollow.enabled = cameraBefore;
            }
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(false);
            CursorManager.allowCursorLock = allowBefore;
            Cursor.visible = visibleBefore;
            Cursor.lockState = lockBefore;
        }

        void OnDisable() { if (IsOpen) ClosePanel(); }
        void OnDestroy()
        {
            if (submit != null) submit.onClick.RemoveListener(Submit);
            if (close != null) close.onClick.RemoveListener(RequestClose);
            if (input != null) input.onSubmit.RemoveListener(OnEnter);
        }
    }
}
