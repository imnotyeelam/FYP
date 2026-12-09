using UnityEngine;

namespace Fyp.Development.Story
{
    /// <summary>Ruin III Magic Book on the library lectern. E presents a short reading through the StoryDirector
    /// (typewriter dialogue, replayable). Guidance only: it never unlocks, gates or changes the Spell Console.</summary>
    public sealed class Ruin03MagicBook : MonoBehaviour, ISharedInteractionTarget
    {
        public StoryDirector director;
        public PlayerMovement movement;
        [Min(1f)] public float interactionRange = 2.8f;

        public bool UsesSharedInteraction => true;
        public Transform InteractionOrigin => transform;
        public float SharedInteractionRange => interactionRange;
        public bool CanSharedInteract => isActiveAndEnabled && director != null && movement != null && movement.enabled &&
                                         CursorManager.allowCursorLock && director.CanReadRuin3Book;
        public string SharedHint => "Press [E] to read the Magic Book";
        public void InteractFromShared() { if (CanSharedInteract) director.ReadRuin3Book(); }
    }
}
