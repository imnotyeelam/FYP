using TMPro;
using UnityEngine;

namespace Fyp.Development.Progress
{
    public sealed class FinalPortalInteraction : MonoBehaviour, ISharedInteractionTarget
    {
        public PortalRestorationController restoration;
        public TMP_Text toast;
        [Min(1f)] public float interactionDistance = 5f;
        [Tooltip("Restoration cinematic and ending story. When empty, E restores the portal directly (previous behaviour).")]
        public FinalPortalSequence sequence;

        FragmentProgressTracker Progress => restoration.fragmentProgress;
        int Restored => (Progress.HasFragment(FragmentProgressTracker.Ruin01) ? 1 : 0) + (Progress.HasFragment(FragmentProgressTracker.Ruin02) ? 1 : 0);
        bool CanRevisit => sequence != null && Progress.IsMainStoryCompleted && restoration.HasStartedRestoration;

        public bool UsesSharedInteraction => true;
        public Transform InteractionOrigin => transform;
        public float SharedInteractionRange => interactionDistance;
        // Ruin01 + Ruin02 only; Ruin03 is optional and never counted here.
        public bool CanSharedInteract => isActiveAndEnabled && restoration != null &&
            restoration.isActiveAndEnabled && restoration.requireFinalPortalFragments &&
            Progress != null && (sequence == null || !sequence.IsBusy) &&
            (!restoration.HasStartedRestoration || CanRevisit);
        public string SharedHint =>
            CanRevisit ? "Recursive Magic restored\nPress [E] to recall the story" :
            Progress.HasFinalPortalFragments ? $"Final Portal  |  Fragments Restored: {Restored} / 2\nPress [E] to Restore the Portal" :
            $"Final Portal  |  Fragments Restored: {Restored} / 2\nPress [E] for requirements";

        public void InteractFromShared()
        {
            if (!CanSharedInteract) return;
            if (CanRevisit) { sequence.Revisit(); return; }
            if (Progress.HasFinalPortalFragments)
            {
                if (sequence == null || !sequence.Begin()) restoration.RestoreMagic();
                return;
            }

            // Two short lines with explicit breaks: the bottom prompt already shows "Fragments Restored: X / 2".
            bool hasCalling = Progress.HasFragment(FragmentProgressTracker.Ruin01);
            bool hasReturning = Progress.HasFragment(FragmentProgressTracker.Ruin02);
            string message = hasCalling ? "Missing: Fragment of Returning Magic\nComplete Ruin II." :
                hasReturning ? "Missing: Fragment of Calling\nComplete Ruin I." :
                "The portal is still dormant.\nCollect both magic fragments.";
            FragmentRewardToast.Show(toast, message, 4f);
        }
    }
}
