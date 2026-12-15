using System;
using Fyp.Development.AI;
using Fyp.Development.Progress;
using Fyp.Development.Recursion;
using Fyp.Development.Story;
using Fyp.Development.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Fyp.Development.Recovery
{
    /// <summary>
    /// Hidden Developer &amp; Recovery panel (Editor and player builds). Opened only by a typed numeric sequence in free roam;
    /// the sequence is a convenience, not authentication, so nothing here is privileged:
    /// - Magic Tutor diagnostics read AIBackendStatus / AIParticipantAccess (never the code, keys or URLs) and Reconnect
    ///   reuses AIBackendStatus.Reconnect (/health + /auth/check only, 20 s cooldown; never AI, quota or auth bypass).
    /// - Emergency respawn moves the player to the same arrival markers the game's own travel uses, and only to
    ///   all five destinations, regardless of region or progress (researcher-assisted recovery during evaluation).
    ///   It never grants, unlocks, completes or resets anything (normal travel stones keep their own rules), and refuses
    ///   while any story event, challenge, guide, cinematic or restoration owns the player. A respawn into a region the
    ///   player has not reached by normal travel skips that region's arrival story beat for the visit without using it up.
    /// The Editor-only RuinDeveloperPanel (Tab) and its progression shortcuts stay separate and Editor-only.
    /// </summary>
    public sealed class DeveloperRecoveryPanel : MonoBehaviour
    {
        // Not shown anywhere in the player-facing UI.
        static readonly int[] Sequence = { 1, 7, 0, 3, 0, 5 };
        const float SequenceTimeout = 3f;

        [Header("Look (reused project assets)")]
        public TMP_FontAsset font;
        public Sprite panelSprite, buttonSprite;

        [Header("Player and camera")]
        public Transform player;
        public PlayerMovement playerMovement;
        public CharacterController characterController;
        [Tooltip("Production follow camera (CwpThirdPersonCamera).")]
        public MonoBehaviour cameraFollow;
        public TeleportManager teleportManager;

        [Header("Game state (read only)")]
        public StoryDirector story;
        public FragmentProgressTracker progress;
        public Ruin01MagicJumpController jump;
        public RuinDeveloperPanel editorDeveloperPanel;

        [Header("Existing travel (destinations and rules are read from these)")]
        [Tooltip("Main Hub safe spawn (the adventure's start position).")]
        public Transform hubSpawn;
        public RuinEntrance hubToRuin1;
        public RuinEntrance hubToRuin2;
        [Tooltip("Ruin II's Magical Farm gateway (disabled legacy component: only its destination and StaffCompleted are read).")]
        public Ruin02FarmAccess ruin2ToFarm;
        public Ruin03TravelStone hubToRuin3;

        [Header("Built")]
        public GameObject root;
        public TMP_Text recoveryNote, statusLine;
        public Button reconnectButton, closeButton, resumeButton;
        public Button hubButton, ruin1Button, ruin2Button, farmButton, ruin3Button;

        public bool IsOpen { get; private set; }

        // Diagnostics rows (built at runtime).
        TMP_Text connectionValue, connectionDetail, modeValue, accessValue, serviceValue, replyValue,
                 healthLatency, healthWhen, feedbackLatency, feedbackWhen, quotaValue, quotaNote, errorValue;

        static readonly Color Good = FypUiTheme.ForestGreen;                 // confirmed success (muted green)
        static readonly Color Pending = new Color(0.69f, 0.48f, 0.12f);      // pending / unknown (amber)
        static readonly Color Bad = FypUiTheme.Ember;                         // failure (muted red)
        static readonly Color Neutral = FypUiTheme.Ink;

        int matched;
        float lastDigitAt;
        bool movementBefore, cameraBefore, allowBefore, visibleBefore;
        CursorLockMode lockBefore;
        GameObject selectionBefore;

        enum Place { Hub, Ruin1, Ruin2, Farm, Ruin3 }

        void Awake()
        {
            if (root == null) Build();
            root.SetActive(false);
            closeButton.onClick.AddListener(Close);
            resumeButton.onClick.AddListener(Close);
            reconnectButton.onClick.AddListener(OnReconnect);
            hubButton.onClick.AddListener(() => Respawn(Place.Hub));
            ruin1Button.onClick.AddListener(() => Respawn(Place.Ruin1));
            ruin2Button.onClick.AddListener(() => Respawn(Place.Ruin2));
            farmButton.onClick.AddListener(() => Respawn(Place.Farm));
            ruin3Button.onClick.AddListener(() => Respawn(Place.Ruin3));
        }

        // ---------------------------------------------------------------- activation

        void Update()
        {
            if (IsOpen) { Refresh(); return; }
            var k = Keyboard.current;
            if (k == null) return;
            if (matched > 0 && Time.unscaledTime - lastDigitAt > SequenceTimeout) matched = 0;
            if (!k.anyKey.wasPressedThisFrame) return;
            if (TypingIntoField()) { matched = 0; return; }
            int digit = PressedDigit(k);
            if (digit < 0) { matched = 0; return; }   // any other key is incorrect input
            lastDigitAt = Time.unscaledTime;
            if (digit == Sequence[matched]) matched++;
            else matched = digit == Sequence[0] ? 1 : 0;
            if (matched < Sequence.Length) return;
            matched = 0;
            Open();
        }

        // Esc after CursorManager.Update, so the same press is not handled twice (same as the guides).
        void LateUpdate()
        {
            if (IsOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
        }

        static int PressedDigit(Keyboard k)
        {
            for (int d = 0; d <= 9; d++)
            {
                var row = k[d == 0 ? Key.Digit0 : Key.Digit1 + (d - 1)];
                var pad = k[d == 0 ? Key.Numpad0 : Key.Numpad1 + (d - 1)];
                if (row.wasPressedThisFrame || pad.wasPressedThisFrame) return d;
            }
            return -1;
        }

        static bool TypingIntoField()
        {
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected == null) return false;
            var tmp = selected.GetComponent<TMP_InputField>();
            if (tmp != null && tmp.isFocused) return true;
            var legacy = selected.GetComponent<InputField>();
            return legacy != null && legacy.isFocused;
        }

        /// <summary>Opens only in ordinary free roam, so the previous control state is always the normal one.</summary>
        bool CanOpen =>
            !IsOpen && root != null && player != null && playerMovement != null && cameraFollow != null &&
            CursorManager.allowCursorLock && Cursor.lockState == CursorLockMode.Locked &&
            playerMovement.enabled && cameraFollow.enabled &&
            (editorDeveloperPanel == null || !editorDeveloperPanel.IsOpen) &&
            (story == null || story.NoSequenceOwnsPlayer);

        public void Open()
        {
            if (!CanOpen) return;
            IsOpen = true;
            movementBefore = playerMovement.enabled; cameraBefore = cameraFollow.enabled;
            allowBefore = CursorManager.allowCursorLock; lockBefore = Cursor.lockState; visibleBefore = Cursor.visible;
            selectionBefore = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            playerMovement.enabled = false; cameraFollow.enabled = false;
            InteractionHintManager.Instance?.HideAll();
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(true);
            else { CursorManager.allowCursorLock = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            statusLine.text = "";
            root.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(null);
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            root.SetActive(false);
            playerMovement.enabled = movementBefore;
            cameraFollow.enabled = cameraBefore;
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(false);
            CursorManager.allowCursorLock = allowBefore;
            Cursor.lockState = lockBefore; Cursor.visible = visibleBefore;
            EventSystem.current?.SetSelectedGameObject(selectionBefore);
        }

        void OnDisable() { if (IsOpen) Close(); }

        // ---------------------------------------------------------------- diagnostics

        void OnReconnect()
        {
            var s = AIBackendStatus.Instance;
            bool started = s != null && s.Reconnect();
            statusLine.text = started ? "Reconnect: checking server and access (no AI request)." :
                s == null ? "Reconnect unavailable: no backend tracker." : "Reconnect not started (check running or cooldown).";
            EventSystem.current?.SetSelectedGameObject(null);
        }

        void Refresh()
        {
            var s = AIBackendStatus.Instance;
            RefreshDiagnostics(s);
            float wait = s != null ? s.ReconnectCooldownRemaining : 0f;
            bool active = s != null && s.Reconnecting;
            reconnectButton.interactable = s != null && !active && wait <= 0f;
            StoryUi.Label(reconnectButton, active ? "Reconnecting..." : wait > 0f ? $"Reconnect ({Mathf.CeilToInt(wait)}s)" : "Reconnect");
            RefreshRecovery();
        }

        static string Clock(DateTime? at) => at.HasValue ? at.Value.ToString("HH:mm:ss") : "";

        static void Set(TMP_Text t, string text, Color color) { t.text = text; t.color = color; }

        void RefreshDiagnostics(AIBackendStatus s)
        {
            if (s == null)
            {
                Set(connectionValue, "Tracker not running", Bad); connectionDetail.text = "";
                foreach (var t in new[] { modeValue, accessValue, serviceValue, replyValue, quotaValue, errorValue }) Set(t, "-", Pending);
                return;
            }

            // Backend connectivity: Reconnecting (amber) / Reachable (green) / Offline (red).
            float budget = AIBackendConfig.WarmUpBudgetSeconds;
            switch (s.State)
            {
                case AIBackendReachability.Waking:
                    Set(connectionValue, "Reconnecting", Pending);
                    Set(connectionDetail, $"Trying for {Mathf.FloorToInt(s.ConnectionAttemptSeconds)} s of {budget:0} s timeout", Pending);
                    break;
                case AIBackendReachability.Ready:
                    Set(connectionValue, "Reachable", Good);
                    Set(connectionDetail, s.LastHealthAt.HasValue ? "Health check OK at " + Clock(s.LastHealthAt) : "", FypUiTheme.InkSoft);
                    break;
                case AIBackendReachability.Offline:
                    Set(connectionValue, "Offline", Bad);
                    Set(connectionDetail, $"No reply within the {budget:0} s timeout", Bad);
                    break;
                default:
                    Set(connectionValue, "Not checked yet", Pending); connectionDetail.text = "";
                    break;
            }

            Set(modeValue, AIBackendConfig.Mode == AIBackendMode.Cloud ? "Cloud (deployed server)" : "Local (this computer)", Neutral);

            if (!AIBackendConfig.RequiresParticipantCode) Set(accessValue, "Not required (Local)", FypUiTheme.InkSoft);
            else if (s.CheckingAccess) Set(accessValue, "Checking...", Pending);
            else if (!AIParticipantAccess.HasCode) Set(accessValue, "No code (local hints)", Pending);
            else if (AIParticipantAccess.Rejected) Set(accessValue, "Code not accepted", Bad);
            else Set(accessValue, "Accepted", Good);

            switch (s.Service)
            {
                case AIServiceStatus.Enabled: Set(serviceValue, "Enabled on server", Good); break;
                case AIServiceStatus.Mock: Set(serviceValue, "Practice (mock) mode", Pending); break;
                case AIServiceStatus.Disabled: Set(serviceValue, "Disabled on server", Bad); break;
                default: Set(serviceValue, "Unknown", Pending); break;
            }

            bool lastFailed = s.LastFeedbackSeconds >= 0f && s.LastFeedbackOutcome != "success";
            if (s.FeedbackConfirmed) Set(replyValue, "Confirmed", Good);
            else if (lastFailed) Set(replyValue, "Last request failed", Bad);
            else Set(replyValue, "Not confirmed yet", Pending);

            Set(healthLatency, s.LastHealthSeconds >= 0f ? $"{s.LastHealthSeconds:0.00} s" : "-", Neutral);
            Set(healthWhen, s.LastHealthAt.HasValue ? "at " + Clock(s.LastHealthAt) : "No reply yet", FypUiTheme.InkSoft);
            Set(feedbackLatency, s.LastFeedbackSeconds >= 0f ? $"{s.LastFeedbackSeconds:0.00} s" : "-", Neutral);
            if (s.LastFeedbackSeconds < 0f) Set(feedbackWhen, "No AI request yet", FypUiTheme.InkSoft);
            else Set(feedbackWhen, $"at {Clock(s.LastFeedbackAt)} - {(lastFailed ? s.LastFeedbackOutcome : "OK")}", lastFailed ? Bad : Good);

            if (s.QuotaExhausted) Set(quotaValue, "Limit reached", Bad);
            else if (s.LastFeedbackOutcome == "success") Set(quotaValue, "Last request OK", Good);
            else Set(quotaValue, "Unknown", Pending);
            quotaNote.text = "Remaining quota is not reported by the server." +
                (s.FeedbackCooldownRemaining > 0f ? $" AI hints paused {Mathf.CeilToInt(s.FeedbackCooldownRemaining)} s." : "");

            if (string.IsNullOrEmpty(s.LastError)) Set(errorValue, "None this session", Good);
            else Set(errorValue, $"{s.LastError}  (at {Clock(s.LastErrorAt)})", Bad);
        }

        // ---------------------------------------------------------------- recovery

        Place? Current
        {
            get
            {
                var r = story != null ? story.CurrentRegion : StoryDirector.Region.Unknown;
                if (r == StoryDirector.Region.Unknown && player != null) r = StoryDirector.RegionOf(player.position);
                switch (r)
                {
                    case StoryDirector.Region.Hub: return Place.Hub;
                    case StoryDirector.Region.Ruin1: return Place.Ruin1;
                    case StoryDirector.Region.Ruin2: return Place.Ruin2;
                    case StoryDirector.Region.Farm: return Place.Farm;
                    case StoryDirector.Region.Ruin3: return Place.Ruin3;
                }
                return null;
            }
        }

        bool Has(string fragment) => progress != null && progress.HasFragment(fragment);
        bool StaffDone => ruin2ToFarm != null && ruin2ToFarm.StaffCompleted;
        bool Ruin3Open => hubToRuin3 != null && hubToRuin3.TrailGateOpen;

        /// <summary>The game's own one-way travel links, with the same conditions as the stones that provide them.</summary>
        bool Link(Place from, Place to)
        {
            switch (from)
            {
                case Place.Hub: return to == Place.Ruin1 || to == Place.Ruin2 || (to == Place.Ruin3 && Ruin3Open);
                case Place.Ruin1: return to == Place.Hub && Has(FragmentProgressTracker.Ruin01);        // return stone after collection
                case Place.Ruin2: return (to == Place.Farm && StaffDone) ||                               // farm gateway stone
                                         (to == Place.Hub && Has(FragmentProgressTracker.Ruin02));         // return stone after collection
                case Place.Farm: return to == Place.Ruin2;
                case Place.Ruin3: return to == Place.Hub;
            }
            return false;
        }

        /// <summary>Reachable from the current region through legitimate travel (the current region itself included).
        /// No longer limits the buttons; used only to tell the story director when a respawn is an emergency-only visit.</summary>
        bool Reachable(Place target)
        {
            var start = Current;
            if (!start.HasValue) return false;
            bool[] seen = new bool[5];
            var queue = new System.Collections.Generic.Queue<Place>();
            queue.Enqueue(start.Value); seen[(int)start.Value] = true;
            while (queue.Count > 0)
            {
                var p = queue.Dequeue();
                if (p == target) return true;
                for (int i = 0; i < 5; i++)
                    if (!seen[i] && Link(p, (Place)i)) { seen[i] = true; queue.Enqueue((Place)i); }
            }
            return false;
        }

        static StoryDirector.Region RegionOf(Place p)
        {
            switch (p)
            {
                case Place.Hub: return StoryDirector.Region.Hub;
                case Place.Ruin1: return StoryDirector.Region.Ruin1;
                case Place.Ruin2: return StoryDirector.Region.Ruin2;
                case Place.Farm: return StoryDirector.Region.Farm;
                default: return StoryDirector.Region.Ruin3;
            }
        }

        Transform Destination(Place p)
        {
            switch (p)
            {
                case Place.Hub: return hubSpawn;
                case Place.Ruin1: return hubToRuin1 != null ? hubToRuin1.destination : null;
                case Place.Ruin2: return hubToRuin2 != null ? hubToRuin2.destination : null;
                case Place.Farm: return ruin2ToFarm != null ? ruin2ToFarm.destination : null;
                case Place.Ruin3: return hubToRuin3 != null ? hubToRuin3.destination : null;
            }
            return null;
        }

        string Blocked => story != null && !story.NoSequenceOwnsPlayer ? "a story event, challenge or restoration is active" :
            jump != null && (jump.IsOpen || jump.IsPlaying) ? "the Magic Jump is active" : null;

        void RefreshRecovery()
        {
            string blocked = Blocked;
            var here = Current;
            SetDestination(hubButton, Place.Hub, "Main Hub", blocked, here);
            SetDestination(ruin1Button, Place.Ruin1, "Ruin I", blocked, here);
            SetDestination(ruin2Button, Place.Ruin2, "Ruin II", blocked, here);
            SetDestination(farmButton, Place.Farm, "Magical Farm", blocked, here);
            SetDestination(ruin3Button, Place.Ruin3, "Ruin III", blocked, here);
            recoveryNote.text = blocked != null ? "Respawn unavailable: " + blocked + "." :
                "Moves you to a safe arrival point (researcher-assisted recovery). Progress, fragments and completed lessons " +
                "are kept; nothing is unlocked or completed.";
        }

        void SetDestination(Button b, Place p, string label, string blocked, Place? here)
        {
            bool ok = blocked == null && Destination(p) != null;
            b.interactable = ok;
            StoryUi.Label(b, here == p ? label + " (here)" : label);
        }

        void Respawn(Place p)
        {
            var destination = Destination(p);
            if (!IsOpen || Blocked != null || destination == null || teleportManager == null) return;
            if (story != null && !Reachable(p)) story.SuppressArrivalBeat(RegionOf(p));   // emergency-only visit
            jump?.ClearJumpTrail();
            bool controllerBefore = characterController != null && characterController.enabled;
            Vector3 offset = destination.position - player.position;
            teleportManager.TeleportTo(destination);                  // instant move + arrival veil (same as travel stones)
            if (characterController != null) characterController.enabled = controllerBefore;
            playerMovement.ResetVerticalVelocity();
            cameraFollow.transform.position += offset;
            RuinEntrance.AlignCamera(cameraFollow);                   // camera behind the player, like arrival by travel
            Physics.SyncTransforms();
            InteractionHintManager.Instance?.HideAll();
            Close();
        }

        // ---------------------------------------------------------------- UI

        public void Build()
        {
            var canvasGo = new GameObject("RecoveryCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 500;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            root = canvasGo;
            var r = canvasGo.transform;

            StoryUi.Image("Dim", r, Vector2.zero, Vector2.one, null, new Color(0f, 0f, 0f, .45f)).raycastTarget = true;
            var card = StoryUi.Image("Card", r, new Vector2(.15f, .08f), new Vector2(.85f, .92f), panelSprite, Color.white).transform;
            var title = StoryUi.Text("Title", card, new Vector2(.05f, .88f), new Vector2(.9f, .96f), font, 38, FypUiTheme.Ink, TextAlignmentOptions.Center);
            title.fontStyle = FontStyles.Bold; title.text = "Developer & Recovery";
            closeButton = StoryUi.Button("CloseX", card, new Vector2(.905f, .875f), new Vector2(.955f, .955f), buttonSprite, font, "X", 28, FypUiTheme.Parchment);

            var left = StoryUi.Text("TutorHeader", card, new Vector2(.06f, .8f), new Vector2(.55f, .86f), font, 27, FypUiTheme.WoodDark, TextAlignmentOptions.MidlineLeft);
            left.fontStyle = FontStyles.Bold; left.text = "Magic Tutor diagnostics";
            BuildDiagnostics(card);
            reconnectButton = StoryUi.Button("ReconnectButton", card, new Vector2(.06f, .055f), new Vector2(.27f, .135f), buttonSprite, font, "Reconnect", 26, FypUiTheme.Parchment);

            var right = StoryUi.Text("RecoveryHeader", card, new Vector2(.62f, .8f), new Vector2(.94f, .86f), font, 27, FypUiTheme.WoodDark, TextAlignmentOptions.MidlineLeft);
            right.fontStyle = FontStyles.Bold; right.text = "Emergency respawn";
            Button Dest(string name, int row) =>
                StoryUi.Button(name, card, new Vector2(.62f, .71f - row * .095f), new Vector2(.94f, .785f - row * .095f), buttonSprite, font, name, 24, FypUiTheme.Parchment);
            hubButton = Dest("Main Hub", 0); ruin1Button = Dest("Ruin I", 1); ruin2Button = Dest("Ruin II", 2);
            farmButton = Dest("Magical Farm", 3); ruin3Button = Dest("Ruin III", 4);
            recoveryNote = StoryUi.Text("RecoveryNote", card, new Vector2(.62f, .15f), new Vector2(.94f, .3f), font, 18, FypUiTheme.InkSoft, TextAlignmentOptions.TopLeft);
            recoveryNote.textWrappingMode = TextWrappingModes.Normal;

            statusLine = StoryUi.Text("StatusLine", card, new Vector2(.285f, .055f), new Vector2(.57f, .135f), font, 18, FypUiTheme.InkSoft, TextAlignmentOptions.MidlineLeft);
            resumeButton = StoryUi.Button("ResumeButton", card, new Vector2(.62f, .055f), new Vector2(.94f, .135f), buttonSprite, font, "Resume Game", 26, FypUiTheme.Parchment);

            foreach (var b in canvasGo.GetComponentsInChildren<Button>(true))
            {
                var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;   // no Space/Enter presses by accident
                var t = b.GetComponentInChildren<TMP_Text>(true);
                if (t != null) { t.enableAutoSizing = true; t.fontSizeMin = 14; t.fontSizeMax = t.fontSize; t.textWrappingMode = TextWrappingModes.NoWrap; }
            }
        }

        // Left column: label-value rows, two latency cards, quota and last error. Card-relative anchors (x .06-.56).
        void BuildDiagnostics(Transform card)
        {
            const float x0 = .06f, split = .265f, x1 = .56f;

            TMP_Text Small(string name, float y0, float y1, float xa = split, float xb = x1)
            {
                var t = StoryUi.Text(name, card, new Vector2(xa, y0), new Vector2(xb, y1), font, 19, FypUiTheme.InkSoft, TextAlignmentOptions.MidlineLeft);
                t.textWrappingMode = TextWrappingModes.NoWrap; t.enableAutoSizing = true; t.fontSizeMin = 16; t.fontSizeMax = 19;
                return t;
            }
            TMP_Text Row(string label, float y0, float y1, bool wrap = false)
            {
                var l = StoryUi.Text(label + "Label", card, new Vector2(x0, y0), new Vector2(split - .01f, y1), font, 22, FypUiTheme.InkSoft, TextAlignmentOptions.MidlineLeft);
                l.text = label; l.textWrappingMode = TextWrappingModes.NoWrap; l.enableAutoSizing = true; l.fontSizeMin = 15; l.fontSizeMax = 22;
                var v = StoryUi.Text(label + "Value", card, new Vector2(split, y0), new Vector2(x1, y1), font, 23, Neutral, TextAlignmentOptions.MidlineLeft);
                v.fontStyle = FontStyles.Bold; v.enableAutoSizing = true; v.fontSizeMin = 15; v.fontSizeMax = 23;
                v.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
                return v;
            }

            connectionValue = Row("Backend connection", .745f, .795f);
            connectionDetail = Small("ConnectionDetail", .71f, .745f);
            modeValue = Row("Backend mode", .655f, .705f);
            accessValue = Row("Participant access", .605f, .655f);
            serviceValue = Row("AI service", .555f, .605f);
            replyValue = Row("AI reply", .505f, .555f);
            Small("ServiceNote", .465f, .505f, x0, x1).text = "AI service is reported by the health check; only a successful AI reply confirms it.";

            LatencyCard(card, "HealthCard", "Health check latency", x0, .3f, out healthLatency, out healthWhen);
            LatencyCard(card, "FeedbackCard", "AI feedback latency", .32f, x1, out feedbackLatency, out feedbackWhen);

            quotaValue = Row("Quota", .245f, .295f);
            quotaNote = Small("QuotaNote", .21f, .245f);
            errorValue = Row("Last connection error", .145f, .205f, true);
        }

        void LatencyCard(Transform card, string name, string title, float xa, float xb, out TMP_Text value, out TMP_Text when)
        {
            var bg = StoryUi.Image(name, card, new Vector2(xa, .31f), new Vector2(xb, .45f), null, new Color(.43f, .23f, .17f, .08f));
            var outline = StoryUi.Get<Outline>(bg.gameObject);
            outline.effectColor = new Color(.43f, .23f, .17f, .35f); outline.effectDistance = new Vector2(1.5f, -1.5f);
            var t = StoryUi.Text("Title", bg.transform, new Vector2(.07f, .66f), new Vector2(.95f, .94f), font, 18, FypUiTheme.InkSoft, TextAlignmentOptions.MidlineLeft);
            t.text = title; t.textWrappingMode = TextWrappingModes.NoWrap; t.enableAutoSizing = true; t.fontSizeMin = 13; t.fontSizeMax = 18;
            value = StoryUi.Text("Value", bg.transform, new Vector2(.07f, .3f), new Vector2(.95f, .68f), font, 34, Neutral, TextAlignmentOptions.MidlineLeft);
            value.fontStyle = FontStyles.Bold; value.textWrappingMode = TextWrappingModes.NoWrap;
            when = StoryUi.Text("When", bg.transform, new Vector2(.07f, .06f), new Vector2(.95f, .32f), font, 18, FypUiTheme.InkSoft, TextAlignmentOptions.MidlineLeft);
            when.textWrappingMode = TextWrappingModes.NoWrap; when.enableAutoSizing = true; when.fontSizeMin = 13; when.fontSizeMax = 18;
        }
    }
}
