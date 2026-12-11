using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class TeleportManager : MonoBehaviour
{
    [Header("References")]
    public Transform player;

    [Header("Arrival Reveal (Visual Polish V3)")]
    [Tooltip("The move stays instant (callers rely on it); a soft veil then fades away on arrival, hiding the camera catch-up.")]
    public bool arrivalReveal = true;
    [Range(.1f, 1.5f)] public float revealSeconds = .6f;
    public Color veilColor = new Color(.06f, .07f, .14f, 1f);

    private CharacterController controller;
    private CanvasGroup veil;
    private Coroutine reveal;

    void Awake()
    {
        if (player != null)
        {
            controller =
                player.GetComponent<CharacterController>();
        }
    }

    public void TeleportTo(Transform destination)
    {
        if (player == null || destination == null)
        {
            Debug.LogWarning("Teleport reference missing.");
            return;
        }

        if (controller != null)
            controller.enabled = false;

        player.position = destination.position;
        player.rotation = destination.rotation;

        if (controller != null)
            controller.enabled = true;

        Fyp.Development.Audio.FypSfx.Play(Fyp.Development.Audio.SfxId.Teleport);   // presentation only

        if (arrivalReveal && isActiveAndEnabled)
        {
            if (reveal != null) StopCoroutine(reveal);
            reveal = StartCoroutine(Reveal());
        }

        Debug.Log("Teleported to: " + destination.name);
    }

    IEnumerator Reveal()
    {
        EnsureVeil();
        veil.gameObject.SetActive(true);
        veil.alpha = 1f;
        yield return null; // one frame fully covered while the camera follows to the new region
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / revealSeconds)
        {
            veil.alpha = 1f - Mathf.SmoothStep(0f, 1f, t);
            yield return null;
        }
        veil.alpha = 0f;
        veil.gameObject.SetActive(false);
        reveal = null;
    }

    void OnDisable()
    {
        if (veil != null) { veil.alpha = 0f; veil.gameObject.SetActive(false); }
        reveal = null;
    }

    void EnsureVeil()
    {
        if (veil != null) return;
        var go = new GameObject("TeleportArrivalVeil", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 4000;
        veil = go.GetComponent<CanvasGroup>();
        veil.blocksRaycasts = false;
        veil.interactable = false;
        var image = new GameObject("Veil", typeof(RectTransform), typeof(Image));
        image.transform.SetParent(go.transform, false);
        var rt = (RectTransform)image.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var img = image.GetComponent<Image>();
        img.color = veilColor;
        img.raycastTarget = false;
    }
}
