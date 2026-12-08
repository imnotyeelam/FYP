
using UnityEngine;
using UnityEngine.InputSystem;

public class RuinEntrance : MonoBehaviour, ISharedInteractionTarget
{
    [Header("References")]
    public Transform player;
    public Transform destination;
    public TeleportManager teleportManager;
    public GameObject interactionHint;

    [Header("Settings")]
    public float interactionDistance = 3f;
    public bool useSharedInteraction;
    public string sharedHint = "Press [E] to Travel";

    public bool UsesSharedInteraction => useSharedInteraction;
    public Transform InteractionOrigin => transform;
    public float SharedInteractionRange => interactionDistance;
    public bool CanSharedInteract => isActiveAndEnabled && player != null && destination != null && teleportManager != null;
    public string SharedHint => sharedHint;
    [Tooltip("Optional follow camera (CwpThirdPersonCamera) turned to face the arrival direction after travel.")]
    public MonoBehaviour alignCameraOnArrival;

    public void InteractFromShared()
    {
        if (useSharedInteraction && CanSharedInteract) Travel();
    }

    void Travel()
    {
        teleportManager.TeleportTo(destination);
        AlignCamera(alignCameraOnArrival);
    }

    /// <summary>Turns a follow camera behind the player (arrival markers face the important area).</summary>
    public static void AlignCamera(MonoBehaviour followCamera)
    {
        if (followCamera == null) return;
        followCamera.SendMessage("ResetBehindTarget", SendMessageOptions.DontRequireReceiver);
        followCamera.SendMessage("SnapToTarget", SendMessageOptions.DontRequireReceiver);
    }

    void Update()
    {
        if (useSharedInteraction) return;
        if (player == null)
            return;

        bool isNear = Vector3.Distance(
            player.position,
            transform.position
        ) <= interactionDistance;

        if (interactionHint != null)
            interactionHint.SetActive(isNear);

        if (isNear &&
            Keyboard.current != null &&
            Keyboard.current.eKey.wasPressedThisFrame)
        {
            if (teleportManager != null)
                Travel();
        }
    }
}
