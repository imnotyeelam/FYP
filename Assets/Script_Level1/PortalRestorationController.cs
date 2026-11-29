using System.Collections;
using Fyp.Development.Progress;
using UnityEngine;

public class PortalRestorationController : MonoBehaviour
{
    [Header("Portal References")]
    public GameObject brokenPortal;
    public GameObject completePortal;
    public GameObject challengePanel;
    public bool requireFinalPortalFragments;
    public FragmentProgressTracker fragmentProgress;

    [Header("Ruins / Pillars")]
    public GameObject[] ruinsToActivate;

    [Header("Optional VFX Objects")]
    public GameObject[] ruinEffects;
    public GameObject completePortalEffect;

    [Header("Timing")]
    public float ruinActivateDelay = 0.6f;
    public float portalRestoreDelay = 1f;

    [Header("Deferred swap (Final Portal reconstruction)")]
    [Tooltip("When a caller defers the swap, the broken -> complete swap waits for CompletePortalSwap(), " +
             "but never longer than this (unscaled seconds) after the ruin glow.")]
    public float deferredSwapTimeout = 20f;

    private bool hasRestored = false;
    private bool swapDeferred, hasSwapped;
    public bool HasStartedRestoration => hasRestored;
    public bool HasSwappedPortal => hasSwapped;

    void Start()
    {
        if (completePortal != null)
            completePortal.SetActive(false);

        if (completePortalEffect != null)
            completePortalEffect.SetActive(false);

        if (ruinEffects != null)
        {
            foreach (GameObject fx in ruinEffects)
            {
                if (fx != null)
                    fx.SetActive(false);
            }
        }
    }

    public void RestoreMagic()
    {
        RestoreMagic(false);
    }

    /// <summary>
    /// Same guard and once-only restoration as RestoreMagic(). With deferPortalSwap the caller (the Final
    /// Portal reconstruction cinematic) finishes its animation first and then calls CompletePortalSwap().
    /// </summary>
    public void RestoreMagic(bool deferPortalSwap)
    {
        if (!hasRestored && (!requireFinalPortalFragments ||
            (fragmentProgress != null && fragmentProgress.HasFinalPortalFragments)))
        {
            swapDeferred = deferPortalSwap;
            StartCoroutine(RestoreSequence());
        }
    }

    /// <summary>Performs the once-only broken -> complete swap now (only after restoration has started).</summary>
    public void CompletePortalSwap()
    {
        if (hasRestored)
            SwapPortal();
    }

    private IEnumerator RestoreSequence()
    {
        hasRestored = true;

        // Close UI first
        if (challengePanel != null)
            challengePanel.SetActive(false);

        // Unlock game view back to exploration mode if needed
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        // Activate ruin effects one by one
        for (int i = 0; i < ruinsToActivate.Length; i++)
        {
            if (ruinsToActivate[i] != null)
            {
                RuinGlow glow =
                    ruinsToActivate[i].GetComponent<RuinGlow>();

                if (glow != null)
                {
                    glow.ActivateGlow();
                }
            }

            if (ruinEffects != null && i < ruinEffects.Length && ruinEffects[i] != null)
            {
                ruinEffects[i].SetActive(true);
            }

            yield return new WaitForSeconds(ruinActivateDelay);
        }

        yield return new WaitForSeconds(portalRestoreDelay);

        if (swapDeferred)
        {
            float giveUp = Time.unscaledTime + deferredSwapTimeout;
            while (!hasSwapped && Time.unscaledTime < giveUp)
                yield return null;
        }

        SwapPortal();
    }

    private void SwapPortal()
    {
        if (hasSwapped)
            return;
        hasSwapped = true;

        // Swap broken portal to complete portal
        if (brokenPortal != null)
            brokenPortal.SetActive(false);

        if (completePortal != null)
            completePortal.SetActive(true);

        if (completePortalEffect != null)
            completePortalEffect.SetActive(true);

        Debug.Log("Magic restored!");
    }
}
