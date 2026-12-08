using Fyp.Development.Progress;
using TMPro;
using UnityEngine;

namespace Fyp.Development.Recursion
{
    /// <summary>Ruin 2-local wrapper for the existing return entrance; it does not alter RuinEntrance globally.</summary>
    public sealed class Ruin02ReturnGate : MonoBehaviour, ISharedInteractionTarget, ISharedInteractionPriority
    {
        public RuinEntrance returnEntrance;
        public FragmentProgressTracker progress;
        public TMP_Text lockedMessage;
        // The retired H4 entrance retains route/prerequisite references without receiving E input.
        public Ruin02FarmAccess farmAccess;
        [Min(.5f)] public float messageSeconds = 2.5f;
        public enum Route { Combined, FarmOnly, HubOnly }
        [Tooltip("Combined = original single stone (lock -> farm -> collect -> hub). FarmOnly / HubOnly split the same " +
                 "state machine across two stones; the prerequisites are identical and nothing can be skipped.")]
        public Route route = Route.Combined;
        [Tooltip("Optional interaction origin for a second stone (defaults to the return entrance).")]
        public Transform originOverride;
        [Min(0f)] public float rangeOverride;
        [Tooltip("Face the follow camera along the arrival marker after travel.")]
        public bool alignCameraOnArrival;

        public bool UsesSharedInteraction => true;
        public Transform InteractionOrigin => originOverride != null ? originOverride : returnEntrance != null ? returnEntrance.transform : transform;
        public float SharedInteractionRange => rangeOverride > 0f ? rangeOverride : returnEntrance != null ? returnEntrance.interactionDistance : 0f;
        public int SharedInteractionPriority => 20;
        public bool FarmCompleted => farmAccess != null && farmAccess.console != null &&
            farmAccess.console.simulation != null && farmAccess.console.simulation.IsComplete;
        bool HasFragment => progress != null && progress.HasFragment(FragmentProgressTracker.Ruin02);
        public string SharedHint => route == Route.FarmOnly
            ? farmAccess != null && farmAccess.StaffCompleted
                ? FarmCompleted ? "Magical Farm (complete)\nPress [E] to Revisit the Farm" : "Magical Farm Gateway\nPress [E] to Travel to the Magical Farm"
                : "Magical Farm Gateway (sealed)\nPress [E] to Inspect"
            : route == Route.HubOnly
            ? HasFragment ? "Return Stone\nPress [E] to Return to Main Hub" : "Return Stone (sealed)\nPress [E] to Check Requirements"
            : progress != null && progress.HasFragment(FragmentProgressTracker.Ruin02)
            ? "Press [E] to Return to Hub"
            : farmAccess != null && farmAccess.StaffCompleted
                ? FarmCompleted ? "Press [E] to Check Return Requirements" : "Press [E] to Enter Magical Farm"
                : "Press [E] to Inspect Magic Rock";
        public bool CanSharedInteract => isActiveAndEnabled && returnEntrance != null && returnEntrance.player != null &&
            returnEntrance.destination != null && returnEntrance.teleportManager != null && progress != null &&
            farmAccess != null && farmAccess.destination != null && farmAccess.console != null &&
            farmAccess.console.simulation != null && !farmAccess.console.IsOpen && !farmAccess.console.simulation.IsRunning &&
            farmAccess.practice != null && !farmAccess.practice.IsOpen && !farmAccess.practice.IsCinematicActive &&
            CursorManager.allowCursorLock && Cursor.lockState == CursorLockMode.Locked &&
            Vector3.Distance(returnEntrance.player.position, InteractionOrigin.position) <= SharedInteractionRange;

        public void InteractFromShared()
        {
            if (!CanSharedInteract) return;
            if (route == Route.FarmOnly)
            {
                if (!farmAccess.StaffCompleted) FragmentRewardToast.Show(lockedMessage, "Restore all four staffs and finish the restoration first!", messageSeconds);
                else TeleportSafely(farmAccess.destination);
                return;
            }
            if (route == Route.HubOnly)
            {
                if (HasFragment) TeleportSafely(returnEntrance.destination);
                else FragmentRewardToast.Show(lockedMessage, !farmAccess.StaffCompleted ? "Restore all four staffs first!" :
                    !FarmCompleted ? "Complete the Magical Farm first.\nUse the Magical Farm Gateway stone." : "Collect the magic fragment first!", messageSeconds);
                return;
            }
            if (progress.HasFragment(FragmentProgressTracker.Ruin02))
            {
                TeleportSafely(returnEntrance.destination);
                return;
            }
            if (!farmAccess.StaffCompleted)
            {
                FragmentRewardToast.Show(lockedMessage, "Restore all four staffs and finish the restoration first!", messageSeconds);
                return;
            }
            if (!FarmCompleted)
            {
                TeleportSafely(farmAccess.destination);
                return;
            }
            ShowLockedMessage();
        }

        void TeleportSafely(Transform destination)
        {
            var player = returnEntrance.player;
            var controller = player.GetComponent<CharacterController>();
            bool enabledBefore = controller != null && controller.enabled;
            Vector3 offset = destination.position - player.position;
            returnEntrance.teleportManager.TeleportTo(destination);
            if (controller != null) controller.enabled = enabledBefore;
            player.GetComponent<PlayerMovement>()?.ResetVerticalVelocity();
            if (farmAccess.console.cameraFollow != null)
            {
                farmAccess.console.cameraFollow.transform.position += offset;
            }
            if (alignCameraOnArrival) RuinEntrance.AlignCamera(farmAccess.console.cameraFollow);
            Physics.SyncTransforms();
            InteractionHintManager.Instance?.HideAll();
        }

        void ShowLockedMessage()
        {
            FragmentRewardToast.Show(lockedMessage, "Collect the magic fragment first!", messageSeconds);
        }
    }
}
