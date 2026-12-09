using Fyp.Development.Progress;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Fyp.Development.Recursion
{
    /// <summary>Editor Play Mode shortcuts only. The component disables itself in every player build.</summary>
    public sealed class RuinDeveloperPanel : MonoBehaviour
    {
        public GameObject panel;
        public TMP_Text statusText;
        public UnityEngine.UI.Button hubButton;
        public UnityEngine.UI.Button ruin01Button;
        public UnityEngine.UI.Button ruin02Button;
        public UnityEngine.UI.Button unlockJumpButton;
        [UnityEngine.Serialization.FormerlySerializedAs("resetJumpButton")]
        public UnityEngine.UI.Button farmButton;
        [Tooltip("Ruin III (optional Guardian's Trial) arrival; Editor-only test shortcut.")]
        public UnityEngine.UI.Button ruin03Button;
        public Transform ruin03ArrivalSpawn;
        public UnityEngine.UI.Button closeButton;
        public Transform player;
        public PlayerMovement playerMovement;
        [Tooltip("Gameplay follow camera behaviour (CameraFollow, or the production CwpThirdPersonCamera).")]
        public MonoBehaviour cameraFollow;
        public CharacterController characterController;
        public Transform mainHubSpawn;
        public Transform ruin01JumpStart;
        public Transform ruin02EntrySpawn;
        public Transform farmEntrySpawn;
        public Ruin01MagicJumpController jumpController;
        public InteractionHintManager interactionHints;
        [Header("Final Portal testing (Editor Play Mode only; session-only progress)")]
        [Tooltip("Shared fragment tracker. Grants use TryCollect, so repeats never duplicate and Ruin03 is never granted.")]
        public FragmentProgressTracker fragmentProgress;
        [Tooltip("Safe spot in front of the Final Portal, outside its E range, so the tester walks up and presses E.")]
        public Transform finalPortalSpawn;
        public UnityEngine.UI.Button grantCallingButton, grantReturningButton, grantBothButton, finalPortalButton;

        bool open, movementBefore, cameraBefore, controllerBefore, cursorVisibleBefore, cursorAllowedBefore;
        CursorLockMode cursorLockBefore;
        GameObject selectionBefore;

        public bool IsOpen => open;
        public bool IsEditorOnlyAvailable => Application.isEditor;
        public bool CanOpen => Application.isEditor && enabled && isActiveAndEnabled && !open &&
            jumpController != null && !jumpController.IsOpen && !jumpController.IsPlaying &&
            playerMovement != null && playerMovement.enabled && cameraFollow != null && cameraFollow.enabled &&
            characterController != null && characterController.enabled && CursorManager.allowCursorLock &&
            Cursor.lockState == CursorLockMode.Locked && !HasOtherModal() && !HasActiveCinematic();

        void Awake()
        {
#if !UNITY_EDITOR
            if (panel != null) panel.SetActive(false);
            enabled = false;
#else
            if (panel == null || statusText == null || hubButton == null || ruin01Button == null ||
                ruin02Button == null || unlockJumpButton == null || farmButton == null || closeButton == null ||
                player == null || playerMovement == null || cameraFollow == null || characterController == null ||
                mainHubSpawn == null || ruin01JumpStart == null || ruin02EntrySpawn == null || farmEntrySpawn == null ||
                jumpController == null || interactionHints == null)
            {
                Debug.LogError("Developer Mode needs explicit panel, player, spawn and jump references.", this);
                enabled = false;
                return;
            }
            panel.SetActive(false);
            hubButton.onClick.AddListener(TeleportToMainHub);
            ruin01Button.onClick.AddListener(TeleportToRuin01JumpStart);
            ruin02Button.onClick.AddListener(TeleportToRuin02Entry);
            unlockJumpButton.onClick.AddListener(UnlockRuin01JumpForTesting);
            farmButton.onClick.AddListener(TeleportToMagicalFarm);
            if (ruin03Button != null) ruin03Button.onClick.AddListener(TeleportToRuin03);
            closeButton.onClick.AddListener(Close);
            // Optional Final Portal testing section (older scenes without it keep working).
            if (grantCallingButton != null) grantCallingButton.onClick.AddListener(GrantCallingFragment);
            if (grantReturningButton != null) grantReturningButton.onClick.AddListener(GrantReturningFragment);
            if (grantBothButton != null) grantBothButton.onClick.AddListener(GrantBothFragments);
            if (finalPortalButton != null) finalPortalButton.onClick.AddListener(TeleportToFinalPortal);
#endif
        }

        void Update()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying || Keyboard.current == null || !Keyboard.current.tabKey.wasPressedThisFrame) return;
            if (open) Close();
            else Open();
#endif
        }

        public void Open()
        {
#if UNITY_EDITOR
            if (!CanOpen) return;
            open = true;
            movementBefore = playerMovement.enabled;
            cameraBefore = cameraFollow.enabled;
            controllerBefore = characterController.enabled;
            cursorLockBefore = Cursor.lockState;
            cursorVisibleBefore = Cursor.visible;
            cursorAllowedBefore = CursorManager.allowCursorLock;
            selectionBefore = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            playerMovement.enabled = false;
            cameraFollow.enabled = false;
            interactionHints.HideAll();
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(true);
            else
            {
                CursorManager.allowCursorLock = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            statusText.text = "Editor Play Mode shortcuts. No progression or rewards are changed.";
            panel.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(closeButton.gameObject);
#endif
        }

        public void Close()
        {
#if UNITY_EDITOR
            if (!open) return;
            open = false;
            panel.SetActive(false);
            RestoreControls();
#endif
        }

        public void TeleportToMainHub() => Teleport(mainHubSpawn, "Main Hub Player Spawn");
        public void TeleportToRuin01JumpStart() => Teleport(ruin01JumpStart, "Ruin 1 JumpStartPoint");
        public void TeleportToRuin02Entry() => Teleport(ruin02EntrySpawn, "Ruin 2 EntrySpawn");
        public void TeleportToMagicalFarm() => Teleport(farmEntrySpawn, "Magical Farm");
        public void TeleportToRuin03() => Teleport(ruin03ArrivalSpawn, "Ruin III. Walk to the Spell Console and press E");
        public void TeleportToFinalPortal() => Teleport(finalPortalSpawn, "the Final Portal. Walk forward and press E");

        public void GrantCallingFragment() => GrantFragments(true, false);
        public void GrantReturningFragment() => GrantFragments(false, true);
        public void GrantBothFragments() => GrantFragments(true, true);

        // Testing only: adds tracker fragments for this Play session. It does not complete any ruin
        // challenge, never grants Ruin03, and never restores the portal or starts the cinematic.
        void GrantFragments(bool calling, bool returning)
        {
#if UNITY_EDITOR
            if (fragmentProgress == null || !CanUseShortcut()) return;
            bool added = false;
            if (calling) added |= fragmentProgress.TryCollect(FragmentProgressTracker.Ruin01);
            if (returning) added |= fragmentProgress.TryCollect(FragmentProgressTracker.Ruin02);
            statusText.text = (added ? "Debug grant (this Play session)." : "Already granted.") +
                " Final Portal fragments " + fragmentProgress.FinalPortalProgress + ".";
#endif
        }

        public void UnlockRuin01JumpForTesting()
        {
#if UNITY_EDITOR
            if (!CanUseShortcut()) return;
            jumpController.SetDeveloperPrerequisiteOverride(true);
            statusText.text = "Ruin 1 Jump unlocked for this Play session only. Bridge and lesson progress were not changed.";
#endif
        }

        public void ResetRuin01JumpAttempt()
        {
#if UNITY_EDITOR
            if (!CanUseShortcut()) return;
            jumpController.ResetForDeveloperTesting();
            statusText.text = "Ruin 1 Jump attempt reset for testing. No progression or rewards were granted.";
#endif
        }

        void Teleport(Transform destination, string label)
        {
#if UNITY_EDITOR
            if (destination == null || !CanUseShortcut()) return;
            jumpController.ClearJumpTrail();
            characterController.enabled = false;
            Vector3 offset = destination.position - player.position;
            player.SetPositionAndRotation(destination.position, destination.rotation);
            cameraFollow.transform.position += offset;
            playerMovement.ResetVerticalVelocity();
            Physics.SyncTransforms();
            characterController.enabled = controllerBefore;
            statusText.text = "Teleported to " + label + ".";
            Close();
#endif
        }

        bool CanUseShortcut()
        {
            return open && jumpController != null && !jumpController.IsOpen && !jumpController.IsPlaying &&
                !HasOtherModal() && !HasActiveCinematic();
        }

        bool HasOtherModal()
        {
            if (interactionHints == null || interactionHints.modalPanels == null) return false;
            foreach (var modal in interactionHints.modalPanels)
                if (modal != null && modal != panel && modal.activeInHierarchy) return true;
            return false;
        }

        bool HasActiveCinematic()
        {
#if UNITY_EDITOR
            foreach (var practice in FindObjectsByType<Ruin02PracticeController>(FindObjectsSortMode.None))
                if (practice.IsCinematicActive) return true;
            foreach (var restoration in FindObjectsByType<Ruin02AirRestoration>(FindObjectsSortMode.None))
                if (restoration.IsPlaying) return true;
#endif
            return false;
        }

        void RestoreControls()
        {
            characterController.enabled = controllerBefore;
            playerMovement.enabled = movementBefore;
            cameraFollow.enabled = cameraBefore;
            if (CursorManager.Instance != null) CursorManager.Instance.SetUIOpen(false);
            CursorManager.allowCursorLock = cursorAllowedBefore;
            Cursor.lockState = cursorLockBefore;
            Cursor.visible = cursorVisibleBefore;
            EventSystem.current?.SetSelectedGameObject(selectionBefore);
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            if (open)
            {
                open = false;
                if (panel != null) panel.SetActive(false);
                RestoreControls();
            }
#endif
        }

        void OnDestroy()
        {
#if UNITY_EDITOR
            if (hubButton != null) hubButton.onClick.RemoveListener(TeleportToMainHub);
            if (ruin01Button != null) ruin01Button.onClick.RemoveListener(TeleportToRuin01JumpStart);
            if (ruin02Button != null) ruin02Button.onClick.RemoveListener(TeleportToRuin02Entry);
            if (unlockJumpButton != null) unlockJumpButton.onClick.RemoveListener(UnlockRuin01JumpForTesting);
            if (farmButton != null) farmButton.onClick.RemoveListener(TeleportToMagicalFarm);
            if (closeButton != null) closeButton.onClick.RemoveListener(Close);
            if (grantCallingButton != null) grantCallingButton.onClick.RemoveListener(GrantCallingFragment);
            if (grantReturningButton != null) grantReturningButton.onClick.RemoveListener(GrantReturningFragment);
            if (grantBothButton != null) grantBothButton.onClick.RemoveListener(GrantBothFragments);
            if (finalPortalButton != null) finalPortalButton.onClick.RemoveListener(TeleportToFinalPortal);
#endif
        }
    }
}
