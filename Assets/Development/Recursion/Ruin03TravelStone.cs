using Fyp.Development.Progress;
using Fyp.Development.Story;
using TMPro;
using UnityEngine;

namespace Fyp.Development.Recursion
{
    /// <summary>
    /// Ruin III travel through the shared E dispatcher and TeleportManager (same instant move, arrival veil and
    /// camera alignment as the other hub stones; the region recovery router follows the player on its own).
    /// Hub gateway (requireMainStory): sealed until FragmentProgressTracker.IsMainStoryCompleted, i.e. the Final
    /// Portal restored and the main story completed; two fragments alone never unlock it. While sealed, E shows the
    /// requirement on the shared toast and the rune stays dim; once unlocked it glows gold with motes and stays so
    /// for the playthrough. Return Stone (requireMainStory off): always available, so the player can never be
    /// stranded in Ruin III. Both refuse while a story event, the crystal simulation or the library restoration owns
    /// control (the dispatcher already blocks modal UI and unlocked cursors). Reads progress only; never grants.
    /// Developer Mode's own Ruin III teleport is separate and unaffected.
    /// </summary>
    public sealed class Ruin03TravelStone : MonoBehaviour, ISharedInteractionTarget, Fyp.Development.Wayfinding.ITrailGate
    {
        [Header("Travel")]
        public Transform player;
        public TeleportManager teleportManager;
        public Transform destination;
        [Tooltip("Follow camera (CwpThirdPersonCamera) turned behind the player after travel.")]
        public MonoBehaviour alignCameraOnArrival;
        [Min(1f)] public float interactionDistance = 3f;
        public string travelHint = "Press [E] to Travel to Ruin III";

        [Header("Unlock (hub gateway only)")]
        public bool requireMainStory;
        public FragmentProgressTracker progress;
        public TMP_Text toast;
        public string sealedHint = "Ruin III is sealed\nPress [E] for requirements";
        public string sealedMessage = "Restore the Broken Portal to unlock the Guardian's Trial.";

        [Header("Control owners (read only)")]
        public StoryDirector story;
        public Ruin03CrystalSimulation simulation;
        public Ruin03LibraryRestoration restoration;

        [Header("Rune visual (hub gateway only)")]
        public Renderer[] runeRenderers = new Renderer[0];
        public Light runeLight;
        public ParticleSystem unlockedMotes;
        [ColorUsage(false, true)] public Color sealedEmission = new Color(.1f, .06f, .16f);
        [ColorUsage(false, true)] public Color unlockedEmission = new Color(2.6f, 1.55f, .35f);
        public Color sealedLightColor = new Color(.62f, .36f, 1f);
        public Color unlockedLightColor = new Color(1f, .72f, .3f);
        [Min(0f)] public float sealedLightIntensity = .25f;
        [Min(0f)] public float unlockedLightIntensity = 2.2f;
        [Min(0f)] public float fadeSeconds = 1.6f;

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock block;
        float level = -1f;

        /// <summary>Latched for the playthrough (scene session); the tracker's completion never reverts either.</summary>
        public bool Unlocked { get; private set; }
        /// <summary>Navigation trail: a sealed gateway is never a trail destination (read-only, same rule as Unlocked).</summary>
        public bool TrailGateOpen => !requireMainStory || Unlocked || (progress != null && progress.IsMainStoryCompleted);

        bool ControlOwned =>
            (story != null && story.IsBusy) ||
            (simulation != null && simulation.IsPlaying) ||
            (restoration != null && restoration.IsPlaying);

        public bool UsesSharedInteraction => true;
        public Transform InteractionOrigin => transform;
        public float SharedInteractionRange => interactionDistance;
        public bool CanSharedInteract => isActiveAndEnabled && player != null && destination != null && teleportManager != null &&
                                         !ControlOwned && (!requireMainStory || progress != null);
        public string SharedHint => !requireMainStory || Unlocked ? travelHint : sealedHint;

        void OnEnable()
        {
            Refresh();
            ApplyVisual(Unlocked ? 1f : 0f);   // reloads and revisits show the right state at once
        }

        void OnDisable()
        {
            if (runeRenderers != null) foreach (var r in runeRenderers) if (r != null) r.SetPropertyBlock(null);
        }

        void Refresh()
        {
            if (!Unlocked && (!requireMainStory || (progress != null && progress.IsMainStoryCompleted))) Unlocked = true;
        }

        void Update()
        {
            Refresh();
            if (!requireMainStory) return;
            float target = Unlocked ? 1f : 0f;
            if (Mathf.Approximately(level, target)) return;
            ApplyVisual(fadeSeconds <= 0f ? target : Mathf.MoveTowards(level, target, Time.unscaledDeltaTime / fadeSeconds));
        }

        public void InteractFromShared()
        {
            if (!CanSharedInteract) return;
            Refresh();
            if (requireMainStory && !Unlocked)
            {
                FragmentRewardToast.Show(toast, sealedMessage, 4f);
                return;
            }
            teleportManager.TeleportTo(destination);
            RuinEntrance.AlignCamera(alignCameraOnArrival);
        }

        void ApplyVisual(float t)
        {
            level = t;
            if (!requireMainStory) return;
            if (block == null) block = new MaterialPropertyBlock();
            Color emission = Color.Lerp(sealedEmission, unlockedEmission, t);
            if (runeRenderers != null)
                foreach (var r in runeRenderers)
                {
                    if (r == null) continue;
                    var mats = r.sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        // Only the emissive accent slot; the shared rock material stays untouched.
                        if (mats[m] == null || !mats[m].IsKeywordEnabled("_EMISSION")) continue;
                        r.GetPropertyBlock(block, m);
                        block.SetColor(EmissionId, emission);
                        r.SetPropertyBlock(block, m);
                    }
                }
            if (runeLight != null)
            {
                runeLight.color = Color.Lerp(sealedLightColor, unlockedLightColor, t);
                runeLight.intensity = Mathf.Lerp(sealedLightIntensity, unlockedLightIntensity, t);
            }
            if (unlockedMotes != null)
            {
                if (t > .5f && !unlockedMotes.isPlaying) unlockedMotes.Play(true);
                else if (t <= .5f && unlockedMotes.isPlaying) unlockedMotes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}
