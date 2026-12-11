using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Fyp.Development.Recursion
{
    /// <summary>Recursive magical leaps with controller-driven movement and one animation cycle per segment.</summary>
    public sealed class Ruin01MagicJumpController : MonoBehaviour, ISharedInteractionTarget, ISharedInteractionPriority
    {
        public BridgePracticeController bridgePractice;
        public Transform player;
        public PlayerMovement playerMovement;
        [Tooltip("Gameplay follow camera behaviour (CameraFollow, or the production CwpThirdPersonCamera); disabled while the challenge owns the view.")]
        public MonoBehaviour cameraFollow;
        public CharacterController characterController;
        public Animator animator;
        public AnimationClip runningJumpClip;
        public Transform jumpStartPoint;
        public MeshCollider jumpStartSurface;
        public Transform interactionAnchor;
        public Ruin01JumpGuidedSimulation jumpGuide;
        public Transform[] destinations;
        public Ruin01MagicJumpTrigger[] magicTriggers;
        public GameObject panel;
        public TMP_InputField input;
        public Button castButton;
        public Button closeButton;
        public TMP_Text statusText;
        [Tooltip("Kept for compatibility. Every jump outcome is deterministic, so feedback is local and no AI request is made.")]
        public ChallengeAIFeedback aiFeedback;
        [Min(.2f)] public float secondsPerLeap = .8f;
        [Min(1f)] public float interactionDistance = 3f;
        [Min(0f)] public float leapArcHeight = .8f;
        [Min(0f)] public float failureFeedbackSeconds = .85f;
        [Min(.1f)] public float platformPauseSeconds = .9f;
        [Min(0f)] public float animationBlendSeconds = .06f;

        [Header("Execution route extensions")]
        [Tooltip("Verified far-side landing for the sixth leap (overshoot). Without it the sixth leap is prevented.")]
        public Transform overshootLanding;
        [Min(0f)] public float overshootArcHeight = 2.6f;
        [Tooltip("Golden rune circle at the exact (fifth) landing; turns green on a successful landing.")]
        public Renderer destinationCircle;
        public Color circleIdleColor = new Color(1f, .78f, .25f), circleSuccessColor = new Color(.35f, .95f, .45f);
        [Min(0f)] public float circleEmission = 2.2f;
        [Tooltip("Height of the vertical rune beacon shown above the circle while a spell executes (0 = none).")]
        [Min(0f)] public float beaconHeight = 24f;
        [Tooltip("Retired fixed pose (kept for compatibility); the simulation now uses the locked follow camera.")]
        public Transform simulationCameraPose;
        [Tooltip("Locked follow-camera pitch during the simulation (low enough to see the destinations ahead).")]
        [Range(0f, 45f)] public float followPitch = 15f;
        [Tooltip("Follow distance during the simulation; 0 keeps the normal gameplay distance.")]
        [Min(0f)] public float followDistance = 0f;
        [Min(.05f)] public float callPauseSeconds = .45f;
        [Min(.05f)] public float baseCasePauseSeconds = .8f;
        [Min(.5f)] public float resultHoldSeconds = 2.4f;

        [Header("Falling (incomplete sequence above the canyon)")]
        public AnimationClip fallingClip;
        [Min(.2f)] public float fallSeconds = 1.4f;
        [Min(1f)] public float fallDistance = 12f;
        [Tooltip("Fade-out (while still falling) and fade-in duration of the n = 1..4 recovery.")]
        [Min(.05f)] public float recoveryFadeSeconds = .35f;
        Image fadeImage;

        [Header("Structured panel (optional; legacy single status text when unset)")]
        public TMP_Text codeText;
        public TMP_Text stateText, stepsText, stackHeading;
        public Image[] stackRows;
        public TMP_Text[] stackLabels;
        public Image feedbackFill, feedbackIcon;
        public Sprite iconInfo, iconCorrect, iconIncorrect;

        public const int MaxN = 6;
        readonly System.Collections.Generic.List<int> frames = new System.Collections.Generic.List<int>();
        JumpPhase phase;
        int activeLine = -1;
        Vector3 cameraPosBefore;
        Quaternion cameraRotBefore;
        bool cameraMoved;
        MaterialPropertyBlock circleBlock;
        LineRenderer beacon;
        Material beaconMaterial;
        static readonly int FallingState = Animator.StringToHash("Base Layer.Falling Idle");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), ColorId = Shader.PropertyToID("_Color"), EmissionColorId = Shader.PropertyToID("_EmissionColor");
        public bool DestinationReached => completed;
        public int StackDepth => frames.Count;

        bool open, playing, completed, developerPrerequisitesUnlocked;
        bool movementBefore, cameraBefore, controllerBefore, cursorBefore, allowBefore, rootMotionBefore;
        CursorLockMode lockBefore;
        GameObject selectionBefore;
        Coroutine playback;
        TrailRenderer jumpTrail;
        Material jumpTrailMaterial;
        int requested, calls, performed, currentN, attempts, animationPlayCount, animationActivationCount;
        static readonly int LocomotionState = Animator.StringToHash("Base Layer.Locomotion");
        static readonly int RunningJumpState = Animator.StringToHash("Base Layer.Running Jump");
        static readonly int RunningJumpShortState = Animator.StringToHash("Running Jump");
        static readonly int MagicJumpSpeed = Animator.StringToHash("MagicJumpSpeed");

        public bool JumpChallengeCompleted => completed;
        public event Action LandedSuccessfully;
        public bool IsOpen => open;
        public bool IsPlaying => playing;
        public int CallCount => calls;
        public int PerformedJumps => performed;
        public int CurrentN => currentN;
        public int AttemptCount => attempts;
        public bool DeveloperPrerequisitesUnlocked => developerPrerequisitesUnlocked;
        public int AnimationPlayCount => animationPlayCount;
        public int AnimationActivationCount => animationActivationCount;
        public int RunningJumpStateHash => RunningJumpState;
        public bool IsJumpAnimationActive => animator != null &&
            (IsRunningJump(animator.GetCurrentAnimatorStateInfo(0)) ||
             (animator.IsInTransition(0) && IsRunningJump(animator.GetNextAnimatorStateInfo(0))));
        public bool UsesSharedInteraction => true;
        // Prefer the rock's local action only within its range; the existing Hub return stays registered.
        public int SharedInteractionPriority => 100;
        public Transform InteractionOrigin => interactionAnchor;
        public float SharedInteractionRange => interactionDistance;
        public bool CanSharedInteract => enabled && isActiveAndEnabled && !open && !playing && !completed &&
            (jumpGuide == null || !jumpGuide.IsOpen) &&
            bridgePractice != null && (developerPrerequisitesUnlocked ||
                (bridgePractice.IsComplete && bridgePractice.GuidedLessonCompleted)) &&
            player != null && jumpStartPoint != null && interactionAnchor != null &&
            Vector3.Distance(player.position, interactionAnchor.position) <= interactionDistance &&
            IsPlayerOnJumpStartSurface() && CursorManager.allowCursorLock;
        public string SharedHint => "Press [E] to Cast Recursive Magic Jump";

        void Awake()
        {
            if (bridgePractice == null || player == null || playerMovement == null || cameraFollow == null ||
                characterController == null || animator == null || runningJumpClip == null ||
                !runningJumpClip.isHumanMotion || jumpStartPoint == null || jumpStartSurface == null || interactionAnchor == null ||
                !jumpStartSurface.enabled || jumpStartSurface.isTrigger || destinations == null || destinations.Length != 5 ||
                Array.Exists(destinations, t => t == null) || magicTriggers == null || magicTriggers.Length != 5 ||
                Array.Exists(magicTriggers, t => t == null) || panel == null || input == null || castButton == null ||
                closeButton == null || statusText == null)
            {
                Debug.LogError("Ruin 1 magic jump needs explicit bridge, player, route and panel references.", this);
                enabled = false;
                return;
            }
            panel.SetActive(false);
            HideAllPlatforms();
            SetCircle(false);
            animator.applyRootMotion = false;
            castButton.onClick.AddListener(Submit);
            closeButton.onClick.AddListener(Close);
        }

        public void InteractFromShared()
        {
            if (CanSharedInteract) Open();
        }

        bool IsPlayerOnJumpStartSurface()
        {
            if (player == null || characterController == null || jumpStartSurface == null ||
                !jumpStartSurface.enabled || jumpStartSurface.isTrigger) return false;
            float probeHeight = Mathf.Max(1.5f, characterController.stepOffset + 1f);
            var ray = new Ray(player.position + Vector3.up * probeHeight, Vector3.down);
            return jumpStartSurface.Raycast(ray, out var hit, probeHeight + characterController.stepOffset + .75f) &&
                Vector3.Angle(hit.normal, Vector3.up) <= characterController.slopeLimit;
        }

        public void Open()
        {
            if (!CanSharedInteract) return;
            if (jumpGuide != null && !jumpGuide.IsCompleted && !developerPrerequisitesUnlocked)
            {
                jumpGuide.Open();
                return;
            }
            open = true;
            movementBefore = playerMovement.enabled;
            cameraBefore = cameraFollow.enabled;
            controllerBefore = characterController.enabled;
            lockBefore = Cursor.lockState;
            cursorBefore = Cursor.visible;
            allowBefore = CursorManager.allowCursorLock;
            selectionBefore = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            playerMovement.enabled = false;
            cameraFollow.enabled = false;
            InteractionHintManager.Instance?.HideAll();
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(true);
            else { CursorManager.allowCursorLock = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            panel.SetActive(true);
            input.gameObject.SetActive(true);
            castButton.gameObject.SetActive(true);
            input.text = "";
            phase = JumpPhase.Ready; activeLine = -1; frames.Clear();
            SetStatus("Land exactly inside the golden rune circle. magicJump(n) calls itself until n == 0, then each returning frame makes one leap. " +
                "Enter a starting value for n (0 to " + MaxN + ") and press Cast Spell.", FeedbackKind.Info);
            input.Select();
            input.ActivateInputField();
        }

        void Update()
        {
            if (!open || playing || Keyboard.current == null) return;
            if (Keyboard.current.escapeKey.wasPressedThisFrame) Close();
            else if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame)
                Submit();
        }

        public void Submit()
        {
            if (!open || playing) return;
            string raw = input.text == null ? "" : input.text.Trim();
            // Deterministic local validation (no AI request): only whole numbers 0..6 are executed, so the recursion
            // depth and the movement stay bounded and every outcome lands on a verified safe point.
            if (!int.TryParse(raw, out int n) || n < 0 || n > MaxN)
            {
                phase = JumpPhase.Ready; activeLine = -1;
                SetStatus(string.IsNullOrEmpty(raw)
                    ? "Type a starting value for n, then press Cast Spell."
                    : int.TryParse(raw, out int bad)
                        ? "magicJump(" + bad + ") is not supported here. To keep the spell safe, choose a whole number from 0 to " + MaxN + "."
                        : "\"" + raw + "\" is not a whole number. Enter only the starting value of n (0 to " + MaxN + ").",
                    FeedbackKind.Incorrect);
                Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.AnswerWrong);
                return;
            }
            requested = n;
            calls = 0;
            performed = 0;
            currentN = n;
            attempts++;
            frames.Clear();
            playing = true;
            phase = JumpPhase.Call;
            rootMotionBefore = animator.applyRootMotion;
            animator.applyRootMotion = false;
            HideAllPlatforms();
            input.gameObject.SetActive(false);
            castButton.gameObject.SetActive(false);
            closeButton.interactable = false;
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(false);
            else { CursorManager.allowCursorLock = true; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            EnterSimulationCamera();
            characterController.enabled = false;
            ClearJumpTrail();
            player.position = jumpStartPoint.position;
            var forward = destinations[0].position - jumpStartPoint.position;
            forward.y = 0;
            player.rotation = Quaternion.LookRotation(forward, Vector3.up);
            playback = StartCoroutine(RunAttempt());
        }

        IEnumerator RunAttempt()
        {
            SetStatus("Casting magicJump(" + requested + ")...", FeedbackKind.Info);
            yield return MagicJump(requested);
            HideAllPlatforms();
            if (jumpTrail != null) jumpTrail.emitting = false;
            phase = JumpPhase.Result; activeLine = -1;
            if (requested == destinations.Length && performed == destinations.Length)
            {
                // Exact destination: the only result that completes the challenge.
                RestoreLocomotionAnimation();
                PlaceSafely(destinations[destinations.Length - 1], false);
                SetCircle(true);
                completed = true;
                Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.AnswerCorrect);
                SetStatus("Exact landing! magicJump(" + requested + ") made " + performed + " leaps and stopped inside the golden circle. " +
                    "Every frame returned, so the call stack is empty. The challenge is complete.", FeedbackKind.Correct);
                yield return new WaitForSeconds(resultHoldSeconds);
                playing = false;
                playback = null;
                closeButton.interactable = true;
                ExitSimulationCamera(true);
                Close();
                Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.RuinComplete);   // Ruin I complete (bridge + exact landing); reward queue staggers it
                LandedSuccessfully?.Invoke();
                yield break;
            }
            string result;
            if (requested == 0)
            {
                result = "magicJump(0) reached the base case immediately: n == 0 returns before any call or leap, so you did not move. " +
                    "Try a larger starting value of n.";
                SetStatus(result, FeedbackKind.Incorrect);
                Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.AnswerWrong);
                yield return new WaitForSeconds(resultHoldSeconds * .6f);
            }
            else if (performed < destinations.Length)
            {
                // Incomplete sequence above the canyon: show the whole result (fall) before the safe reset.
                result = "Not far enough. magicJump(" + requested + ") made only " + performed + (performed == 1 ? " leap" : " leaps") +
                    " - one per returning frame - and the stack emptied above the canyon. You have not reached the golden circle. " +
                    "Try a different starting value of n.";
                SetStatus(result, FeedbackKind.Incorrect);
                Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.AnswerWrong);
                yield return FallAndRecover();   // keeps falling, fades out, resets at the start while black, fades in
            }
            else
            {
                // Overshoot: the canyon was crossed safely, but the exact target was passed.
                RestoreLocomotionAnimation();
                result = "Well done! You crossed the canyon with " + performed + " jumps, but you went beyond the intended destination. " +
                    "Try adjusting the initial value of n to reach the exact target.";
                SetStatus(result, FeedbackKind.Hint);
                Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.AnswerWrong);   // overshoot: safe, but not the solution
                yield return new WaitForSeconds(resultHoldSeconds);
            }
            ClearJumpTrail();
            PlaceSafely(jumpStartPoint, false);
            FinishAttemptAnimation();
            ExitSimulationCamera(false);
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(true);
            else { CursorManager.allowCursorLock = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            input.gameObject.SetActive(true);
            castButton.gameObject.SetActive(true);
            closeButton.interactable = true;
            input.text = "";
            playing = false;
            playback = null;
            phase = JumpPhase.Ready;
            SetStatus(result + "\nYou are back at the start - enter a new n.", requested == 0 || performed < destinations.Length ? FeedbackKind.Incorrect : FeedbackKind.Hint);
            input.Select();
            input.ActivateInputField();
        }

        // The real recursion: each invocation pushes one frame; n = 0 is the base case (no leap); each returning
        // frame performs exactly one leap. Leaps 1-5 follow the route; leap 6 lands on the verified far-side point.
        IEnumerator MagicJump(int n)
        {
            frames.Add(n);
            currentN = n;
            if (n == 0)
            {
                phase = JumpPhase.Base; activeLine = 1;
                SetStatus("magicJump(0): n == 0 is true - base case. Return at once without leaping; the waiting frames now resume.", FeedbackKind.Info);
                yield return new WaitForSeconds(baseCasePauseSeconds);
                frames.RemoveAt(frames.Count - 1);
                yield break;
            }
            calls++;
            phase = JumpPhase.Call; activeLine = 2;
            SetStatus("magicJump(" + n + "): n is not 0, so call magicJump(" + (n - 1) + "). This frame waits on the stack - no leap yet.", FeedbackKind.Info);
            yield return new WaitForSeconds(callPauseSeconds);
            yield return MagicJump(n - 1);
            currentN = n;
            phase = JumpPhase.Return; activeLine = 3;
            int index = performed;
            bool overshoot = index >= destinations.Length;
            if (overshoot && (overshootLanding == null || index > destinations.Length))
            {
                // Defensive cap: never move past the last verified point.
                SetStatus("The spell reached the end of the verified route. Extra movement was prevented.", FeedbackKind.Hint);
                yield return new WaitForSeconds(.55f);
                frames.RemoveAt(frames.Count - 1);
                yield break;
            }
            var from = index == 0 ? jumpStartPoint.position : destinations[index - 1].position;
            var to = overshoot ? overshootLanding.position : destinations[index].position;
            SetStatus("Back in magicJump(" + n + "): its call returned, so perform leap " + (index + 1) + ".", FeedbackKind.Info);
            PlayRunningJumpAnimation();
            BeginJumpTrail();
            Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.JumpTrail);   // one per real leap, in sync with Travel
            yield return Travel(from, to, secondsPerLeap, overshoot ? overshootArcHeight : leapArcHeight);
            if (jumpTrail != null) jumpTrail.emitting = false;
            if (!landingBlended) RestoreLocomotionAnimation();
            performed++;
            HideAllPlatforms();
            if (!overshoot) { magicTriggers[index].RevealAtFeet(player.position); Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.PlatformAppear); }
            frames.RemoveAt(frames.Count - 1);
            SetStatus("magicJump(" + n + ") finished leap " + performed + " and returned" +
                (frames.Count > 0 ? " to magicJump(" + frames[frames.Count - 1] + ")." : ". The stack is empty."), FeedbackKind.Info);
            yield return new WaitForSeconds(platformPauseSeconds);
            // The last platform of a short sequence stays until the fall begins.
            if (!overshoot && !(frames.Count == 0 && performed < destinations.Length)) magicTriggers[index].Hide();
        }

        // n = 1..4: continuous accelerating fall (never paused mid-air) with the locked follow camera still tracking.
        // The fade-out starts while falling; at the recovery threshold the player is reset to the start behind the
        // black screen, idle animation restored, then the view fades back in. The character controller stays disabled
        // throughout, so CwpFallRecovery (which skips a disabled controller) cannot interfere.
        IEnumerator FallAndRecover()
        {
            HideAllPlatforms();
            PlayFallingAnimation();
            float gravity = 2f * fallDistance / Mathf.Max(.1f, fallSeconds * fallSeconds);
            float speed = 0f, elapsed = 0f, fadeStart = Mathf.Max(0f, fallSeconds - recoveryFadeSeconds);
            while (elapsed < fallSeconds || FadeAlpha < 1f)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                speed += gravity * dt;
                player.position += Vector3.down * (speed * dt);
                if (elapsed >= fadeStart) SetFade(Mathf.Clamp01((elapsed - fadeStart) / Mathf.Max(.01f, recoveryFadeSeconds)));
                yield return null;
            }
            ClearJumpTrail();
            PlaceSafely(jumpStartPoint, false);
            FinishAttemptAnimation();
            ExitSimulationCamera(false);
            yield return new WaitForSeconds(.15f);
            for (float t = 0f; t < recoveryFadeSeconds; t += Time.deltaTime) { SetFade(1f - t / recoveryFadeSeconds); yield return null; }
            SetFade(0f);
        }

        // Full-screen fade drawn just beneath the challenge canvas, so the feedback panel stays readable.
        float FadeAlpha => fadeImage != null ? fadeImage.color.a : 0f;
        void SetFade(float alpha)
        {
            if (fadeImage == null)
            {
                if (alpha <= 0f) return;
                var root = panel != null ? panel.GetComponentInParent<Canvas>() : null;
                var go = new GameObject("Ruin01JumpFade", typeof(Canvas), typeof(Image));
                var c = go.GetComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = root != null ? root.rootCanvas.sortingOrder - 1 : -1;
                fadeImage = go.GetComponent<Image>();
                fadeImage.raycastTarget = false;
            }
            fadeImage.color = new Color(0f, 0f, 0f, Mathf.Clamp01(alpha));
            fadeImage.enabled = alpha > 0f;
        }

        void PlayFallingAnimation()
        {
            if (fallingClip == null || animator == null || !animator.HasState(0, FallingState)) return;
            animator.CrossFadeInFixedTime(FallingState, .12f, 0, 0f);
        }

        // Locked third-person follow: the shared follow camera (with its collision protection) tracks the player along
        // the route, looking down the canyon so upcoming destinations and the rune circle stay ahead; no manual rotation.
        void EnterSimulationCamera()
        {
            var camT = cameraFollow.transform;
            cameraPosBefore = camT.position; cameraRotBefore = camT.rotation;
            SetBeacon(true);
            Vector3 ahead = (destinations != null && destinations.Length > 0 && destinations[destinations.Length - 1] != null
                ? destinations[destinations.Length - 1].position : player.position + player.forward) - jumpStartPoint.position;
            ahead.y = 0f;
            float yaw = ahead.sqrMagnitude > .01f ? Quaternion.LookRotation(ahead).eulerAngles.y : player.eulerAngles.y;
            cameraFollow.enabled = true;
            cameraFollow.SendMessage("LockView", new Vector3(yaw, followPitch, followDistance), SendMessageOptions.DontRequireReceiver);
            cameraMoved = true;
        }

        // Retry: back to the view the player had at the start. Success: the follow camera re-frames the landing.
        void ExitSimulationCamera(bool snapBehindPlayer)
        {
            var camT = cameraFollow.transform;
            if (cameraMoved) cameraFollow.SendMessage("UnlockView", SendMessageOptions.DontRequireReceiver);
            cameraFollow.enabled = false;   // the panel keeps the camera paused; Close() restores it
            if (cameraMoved && !snapBehindPlayer) camT.SetPositionAndRotation(cameraPosBefore, cameraRotBefore);
            cameraMoved = false;
            SetBeacon(false);
            if (snapBehindPlayer)
            {
                cameraFollow.SendMessage("ResetBehindTarget", SendMessageOptions.DontRequireReceiver);
                cameraFollow.SendMessage("SnapToTarget", SendMessageOptions.DontRequireReceiver);
            }
        }

        void SetCircle(bool reached)
        {
            if (destinationCircle == null) return;
            var c = reached ? circleSuccessColor : circleIdleColor;
            circleBlock ??= new MaterialPropertyBlock();
            destinationCircle.GetPropertyBlock(circleBlock);
            circleBlock.SetColor(BaseColorId, c);
            circleBlock.SetColor(ColorId, c);
            circleBlock.SetColor(EmissionColorId, c * circleEmission);
            destinationCircle.SetPropertyBlock(circleBlock);
            var glow = destinationCircle.GetComponentInChildren<Light>(true);
            if (glow != null) glow.color = c;
            if (beacon != null) ColorBeacon(c);
        }

        // Vertical rune beacon over the destination circle (simulation view only), using the jump trail's glow shader.
        void SetBeacon(bool visible)
        {
            if (destinationCircle == null || beaconHeight <= 0f) return;
            if (beacon == null)
            {
                if (!visible) return;
                var shader = Resources.Load<Shader>("Ruin01JumpTrail");
                if (shader == null || !shader.isSupported) return;
                beaconMaterial = new Material(shader) { name = "Ruin 1 Destination Beacon" };
                beacon = new GameObject("DestinationBeacon").AddComponent<LineRenderer>();
                beacon.transform.SetParent(destinationCircle.transform, true);
                beacon.useWorldSpace = true; beacon.positionCount = 2; beacon.sharedMaterial = beaconMaterial;
                beacon.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; beacon.receiveShadows = false;
                beacon.widthCurve = new AnimationCurve(new Keyframe(0f, 1.6f), new Keyframe(1f, .2f));
                var b = destinationCircle.bounds.center;
                beacon.SetPosition(0, new Vector3(b.x, destinationCircle.bounds.min.y, b.z));
                beacon.SetPosition(1, new Vector3(b.x, destinationCircle.bounds.min.y + beaconHeight, b.z));
                ColorBeacon(completed ? circleSuccessColor : circleIdleColor);
            }
            beacon.enabled = visible;
        }

        void ColorBeacon(Color c)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                      new[] { new GradientAlphaKey(.85f, 0f), new GradientAlphaKey(0f, 1f) });
            beacon.colorGradient = g;
        }

        enum JumpPhase { Ready, Call, Base, Return, Result }
        enum FeedbackKind { Info, Correct, Incorrect, Hint }

        void BeginJumpTrail()
        {
            if (jumpTrail == null)
            {
                var shader = Resources.Load<Shader>("Ruin01JumpTrail");
                if (shader == null || !shader.isSupported) return;
                jumpTrailMaterial = new Material(shader) { name = "Ruin 1 Magic Jump Trail" };
                jumpTrail = Ruin01JumpTrail.Create(animator, jumpTrailMaterial);
            }
            jumpTrail.Clear();
            jumpTrail.enabled = true;
            jumpTrail.emitting = true;
        }

        internal void ClearJumpTrail()
        {
            if (jumpTrail == null) return;
            jumpTrail.emitting = false;
            jumpTrail.Clear();
            jumpTrail.enabled = false;
        }

        void HideAllPlatforms()
        {
            if (magicTriggers == null) return;
            foreach (var trigger in magicTriggers) if (trigger != null) trigger.Hide();
        }

        void PlayRunningJumpAnimation()
        {
            animator.applyRootMotion = false;
            float cycleSeconds = Mathf.Max(.01f, secondsPerLeap);
            animator.SetFloat(MagicJumpSpeed, Mathf.Max(.01f, runningJumpClip.length / cycleSeconds));
            animator.CrossFadeInFixedTime(RunningJumpState, animationBlendSeconds, 0, 0f);
            animationPlayCount++;
        }

        static bool IsRunningJump(AnimatorStateInfo state)
        {
            return state.fullPathHash == RunningJumpState || state.shortNameHash == RunningJumpShortState;
        }

        void RestoreLocomotionAnimation()
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;
            animator.CrossFadeInFixedTime(LocomotionState, animationBlendSeconds, 0, 0f);
        }

        void FinishAttemptAnimation()
        {
            RestoreLocomotionAnimation();
            if (animator != null) animator.applyRootMotion = rootMotionBefore;
        }

        void PlaceSafely(Transform destination, bool shiftCamera)
        {
            characterController.enabled = false;
            Vector3 offset = destination.position - player.position;
            player.position = destination.position;
            if (shiftCamera) cameraFollow.transform.position += offset;
            playerMovement.ResetVerticalVelocity();
            characterController.enabled = controllerBefore;
        }

        // The Running Jump clip ends with the body about 0.8 m low (root height baked from the centre of mass), so
        // blending to locomotion only after touchdown visibly lifted the player back up on every platform. The blend
        // now starts during the descent and finishes at touchdown, so each leap lands upright and flows into the next.
        const float LandingBlendStart = .7f;
        bool landingBlended;

        IEnumerator Travel(Vector3 from, Vector3 to, float seconds, float arc)
        {
            float elapsed = 0;
            landingBlended = false;
            bool animationObserved = false;
            var direction = to - from;
            direction.y = 0;
            if (direction.sqrMagnitude > .01f) player.rotation = Quaternion.LookRotation(direction);
            while (elapsed < seconds)
            {
                if (IsJumpAnimationActive) animationObserved = true;
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / seconds);
                if (!landingBlended && t >= LandingBlendStart && animator != null && animator.runtimeAnimatorController != null)
                {
                    landingBlended = true;
                    animator.CrossFadeInFixedTime(LocomotionState, Mathf.Max(animationBlendSeconds, (1f - t) * seconds), 0, 0f);
                }
                float ease = t * t * (3f - 2f * t);
                player.position = Vector3.Lerp(from, to, ease) + Vector3.up *
                    (arc * Mathf.Sin(Mathf.PI * t));
                yield return null;
            }
            player.position = to;
            if (IsJumpAnimationActive) animationObserved = true;
            if (animationObserved) animationActivationCount++;
        }

        void SetStatus(string message) => SetStatus(message, FeedbackKind.Info);

        void SetStatus(string message, FeedbackKind kind)
        {
            bool structured = codeText != null;
            if (statusText != null) statusText.text = structured ? Fyp.Development.UI.FypUiTheme.ForFont(message) :
                "Current n: " + currentN + "   Calls executed: " + calls + "   Leaps completed: " + performed + "\n" + message;
            if (!structured) return;
            if (stateText != null) stateText.text = playing || phase == JumpPhase.Result
                ? "magicJump(" + requested + ")   |   current n = " + currentN + "   |   stack depth " + frames.Count + "   |   leaps " + performed
                : attempts == 0 ? "Choose the starting value of n (0 to " + MaxN + ")" : "Attempt " + attempts + " finished   |   leaps made: " + performed;
            codeText.text = BuildCode(activeLine);
            PresentStack();
            PresentSteps();
            if (feedbackFill != null)
                feedbackFill.color = kind == FeedbackKind.Correct ? Fyp.Development.UI.FypUiTheme.CorrectFill :
                    kind == FeedbackKind.Incorrect ? Fyp.Development.UI.FypUiTheme.IncorrectFill :
                    kind == FeedbackKind.Hint ? Fyp.Development.UI.FypUiTheme.HintFill : Fyp.Development.UI.FypUiTheme.InfoFill;
            if (feedbackIcon != null)
            {
                var icon = kind == FeedbackKind.Correct ? iconCorrect : kind == FeedbackKind.Incorrect ? iconIncorrect : iconInfo;
                if (icon != null) feedbackIcon.sprite = icon;
            }
        }

        public static string BuildCode(int active)
        {
            string[] lines =
            {
                "void magicJump(int n) {",
                "    if (n == 0) return;",
                "    magicJump(n - 1);",
                "    leap();",
                "}"
            };
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                string number = Fyp.Development.UI.FypUiTheme.LineNumberTag + (i + 1) + "</color>  ";
                text.Append(i == active ? number + Fyp.Development.UI.FypUiTheme.ActiveLineTag + lines[i] + "</color>" : number + lines[i]);
                if (i < lines.Length - 1) text.Append('\n');
            }
            return text.ToString();
        }

        void PresentStack()
        {
            if (stackRows == null || stackLabels == null) return;
            int depth = frames.Count;
            for (int i = 0; i < stackRows.Length && i < stackLabels.Length; i++)
            {
                bool visible = i < depth;
                stackRows[i].gameObject.SetActive(visible);
                if (!visible) continue;
                bool top = i == 0;
                int n = frames[depth - 1 - i];
                string tag = !top ? "" : phase == JumpPhase.Base ? "  BASE" : phase == JumpPhase.Return ? "  LEAP" : "  CALL";
                stackLabels[i].text = top ? "<b>magicJump(" + n + ")" + tag + "</b>" : "magicJump(" + n + ")  waiting";
                stackRows[i].color = top ? Fyp.Development.UI.FypUiTheme.GoldGlow : Color.white;
                stackLabels[i].color = top ? Fyp.Development.UI.FypUiTheme.Ink : Fyp.Development.UI.FypUiTheme.Parchment;
            }
            if (stackHeading != null)
                stackHeading.text = depth == 0 ? "<b>Call Stack</b>\n<size=68%>empty</size>" : "<b>Call Stack</b>\n<size=68%>depth " + depth + "  |  active frame at top</size>";
        }

        void PresentSteps()
        {
            if (stepsText == null) return;
            string[] steps = { "Choose n", "Call down (push)", "Base case: n == 0", "Return: 1 leap each", "Check the landing" };
            int current = phase == JumpPhase.Ready ? 0 : phase == JumpPhase.Call ? 1 : phase == JumpPhase.Base ? 2 : phase == JumpPhase.Return ? 3 : 4;
            var text = new System.Text.StringBuilder("<b>Spell Steps</b>\n");
            for (int i = 0; i < steps.Length; i++)
            {
                string line = (i + 1) + "  " + steps[i];
                text.Append(i == current ? "<color=#6E3A2C><b>> " + line + "</b></color>" : "<color=#8A7A66>  " + line + "</color>");
                if (i < steps.Length - 1) text.Append('\n');
            }
            stepsText.text = text.ToString();
        }

        public void SetDeveloperPrerequisiteOverride(bool unlocked)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying || playing) return;
            developerPrerequisitesUnlocked = unlocked;
#endif
        }

        public void ResetForDeveloperTesting()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying || playing) return;
            if (open) Close();
            ClearJumpTrail();
            completed = false;
            SetCircle(false);
            frames.Clear();
            requested = calls = performed = currentN = attempts = 0;
            animationPlayCount = 0;
            animationActivationCount = 0;
            HideAllPlatforms();
            FinishAttemptAnimation();
#endif
        }

        public void Close()
        {
            if (!open || playing) return;
            aiFeedback?.Cancel();
            open = false;
            if (panel != null) panel.SetActive(false);
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(false);
            CursorManager.allowCursorLock = allowBefore;
            Cursor.lockState = lockBefore;
            Cursor.visible = cursorBefore;
            if (playerMovement != null) playerMovement.enabled = movementBefore;
            if (cameraFollow != null) cameraFollow.enabled = cameraBefore;
            if (characterController != null) characterController.enabled = controllerBefore;
            FinishAttemptAnimation();
            EventSystem.current?.SetSelectedGameObject(selectionBefore);
        }

        void OnDisable()
        {
            SetFade(0f);
            ClearJumpTrail();
            HideAllPlatforms();
            FinishAttemptAnimation();
            if (!open) return;
            if (playback != null) StopCoroutine(playback);
            playing = false;
            if (closeButton != null) closeButton.interactable = true;
            if (cameraFollow != null && cameraMoved) ExitSimulationCamera(false);
            if (!completed && jumpStartPoint != null && player != null) PlaceSafely(jumpStartPoint, true);
            Close();
        }

        void OnDestroy()
        {
            if (jumpTrail != null) Destroy(jumpTrail.gameObject);
            if (jumpTrailMaterial != null) Destroy(jumpTrailMaterial);
            if (beacon != null) Destroy(beacon.gameObject);
            if (beaconMaterial != null) Destroy(beaconMaterial);
            if (fadeImage != null) Destroy(fadeImage.gameObject);
            if (castButton != null) castButton.onClick.RemoveListener(Submit);
            if (closeButton != null) closeButton.onClick.RemoveListener(Close);
        }
    }
}
