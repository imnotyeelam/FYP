using System;
using Fyp.Development.Progress;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Fyp.Development.EnvironmentV2.Production
{
    /// <summary>Visual Polish V1: world atmosphere that follows the restoration of magic.
    /// A dedicated higher-priority global Volume overrides only saturation, post exposure and white-balance
    /// temperature on top of the untouched production profile (the "Magic Restored" baseline).
    /// Presentation only: reads FragmentProgressTracker and the Final Portal restoration state, never writes them.</summary>
    [ExecuteAlways]
    public sealed class WorldMagicVisualController : MonoBehaviour
    {
        public enum AtmosphereState { Dormant, ReturningMagic, AlmostRestored, MagicRestored }

        [Serializable]
        public struct Look
        {
            [Range(-100f, 100f)] public float saturation;
            [Range(-2f, 2f)] public float postExposure;
            [Range(-100f, 100f)] public float temperature;
            public Look(float saturation, float postExposure, float temperature)
            { this.saturation = saturation; this.postExposure = postExposure; this.temperature = temperature; }
            public static Look Lerp(Look a, Look b, float t) => new Look(Mathf.Lerp(a.saturation, b.saturation, t),
                Mathf.Lerp(a.postExposure, b.postExposure, t), Mathf.Lerp(a.temperature, b.temperature, t));
        }

        [Header("Gameplay state (read only)")]
        public FragmentProgressTracker progress;
        public PortalRestorationController restoration;

        [Header("Volumes")]
        [Tooltip("Dedicated atmosphere Volume (higher priority). Its profile is copied at runtime, so the asset is never changed in Play Mode.")]
        public Volume atmosphereVolume;
        [Tooltip("The existing production profile. Read only: its values define the Magic Restored look.")]
        public VolumeProfile baselineProfile;

        [Header("Atmosphere states")]
        public Look dormant = new Look(-35f, -.30f, -15f);
        public Look returningMagic = new Look(-20f, -.15f, -5f);
        public Look almostRestored = new Look(-8f, -.05f, 0f);
        [Tooltip("Extra warmth on top of the original look once the portal is restored.")]
        [Range(0f, 20f)] public float restoredWarmth = 4f;
        [Range(.5f, 10f)] public float transitionSeconds = 4f;
        [Tooltip("V3: slower colour return for the Final Portal climax (starts when restoration begins).")]
        [Range(.5f, 12f)] public float restoredTransitionSeconds = 6f;

        public AtmosphereState Current { get; private set; }
        public Look Shown => shown;
        /// <summary>0 = Dormant .. 1 = Magic Restored, eased with the same transition (for ambient effects).</summary>
        public float RestorationAmount { get; private set; }
        static float LevelOf(AtmosphereState s) => (int)s / 3f;

        ColorAdjustments colorAdjustments;
        WhiteBalance whiteBalance;
        Bloom bloom;
        float baselineBloom = .3f, surgeExposure, surgeBloom, surgeStart = -1f, surgeSeconds = 1f;
        Look shown, from, to;
        float levelFrom, levelTo;
        float progressT = 1f;
        bool initialised;

#if UNITY_EDITOR
        /// <summary>Editor-only preview (-1 = follow gameplay). Never touches progression.</summary>
        [NonSerialized] public int previewState = -1;
#endif

        void OnEnable() { initialised = false; }

        void Start() { if (Application.isPlaying) SnapToProgression(); }

        bool Bind()
        {
            if (atmosphereVolume == null) return false;
            // Play Mode: Volume.profile instantiates a private copy; Edit Mode previews use the dedicated asset.
            var profile = Application.isPlaying ? atmosphereVolume.profile : atmosphereVolume.sharedProfile;
            if (profile == null) return false;
            profile.TryGet(out colorAdjustments);
            profile.TryGet(out whiteBalance);
            if (Application.isPlaying)
            {
                // Runtime copy only: a Bloom override used for brief magic surges (off until a surge plays).
                if (!profile.TryGet(out bloom)) { bloom = profile.Add<Bloom>(false); bloom.active = true; }
                if (baselineProfile != null && baselineProfile.TryGet(out Bloom b) && b.intensity.overrideState) baselineBloom = b.intensity.value;
            }
            return colorAdjustments != null;
        }

        /// <summary>The gameplay state: Final Portal restoration first, then Final Portal fragments (Ruin01/Ruin02).</summary>
        public AtmosphereState Evaluate()
        {
            if (progress != null && progress.IsMainStoryCompleted) return AtmosphereState.MagicRestored;
            if (restoration != null && restoration.HasStartedRestoration) return AtmosphereState.MagicRestored;
            int count = progress == null ? 0 :
                (progress.HasFragment(FragmentProgressTracker.Ruin01) ? 1 : 0) + (progress.HasFragment(FragmentProgressTracker.Ruin02) ? 1 : 0);
            return count >= 2 ? AtmosphereState.AlmostRestored : count == 1 ? AtmosphereState.ReturningMagic : AtmosphereState.Dormant;
        }

        public Look LookFor(AtmosphereState state)
        {
            switch (state)
            {
                case AtmosphereState.Dormant: return dormant;
                case AtmosphereState.ReturningMagic: return returningMagic;
                case AtmosphereState.AlmostRestored: return almostRestored;
                default: return Restored();
            }
        }

        // Original production look (+ subtle warmth), read from the baseline profile without changing it.
        Look Restored()
        {
            float sat = 0f, exposure = 0f, temperature = 0f;
            if (baselineProfile != null)
            {
                if (baselineProfile.TryGet(out ColorAdjustments b))
                {
                    if (b.saturation.overrideState) sat = b.saturation.value;
                    if (b.postExposure.overrideState) exposure = b.postExposure.value;
                }
                if (baselineProfile.TryGet(out WhiteBalance w) && w.temperature.overrideState) temperature = w.temperature.value;
            }
            return new Look(sat, exposure, temperature + restoredWarmth);
        }

        /// <summary>Jumps to the current gameplay state without a transition (scene start / new playthrough).</summary>
        public void SnapToProgression()
        {
            if (!Bind()) return;
            Current = Evaluate();
            shown = from = to = LookFor(Current);
            RestorationAmount = levelFrom = levelTo = LevelOf(Current);
            progressT = 1f;
            initialised = true;
            Apply(shown);
        }

        void Update()
        {
#if UNITY_EDITOR
            if (previewState >= 0)
            {
                if (colorAdjustments == null && !Bind()) return;
                shown = LookFor((AtmosphereState)previewState);
                RestorationAmount = LevelOf((AtmosphereState)previewState);
                Apply(shown);
                return;
            }
#endif
            if (!Application.isPlaying) return;
            if (!initialised) { SnapToProgression(); return; }
            var state = Evaluate();
            if (state != Current)
            {
                Current = state;
                from = shown; to = LookFor(state); progressT = 0f;
                activeTransition = state == AtmosphereState.MagicRestored ? restoredTransitionSeconds : transitionSeconds;
                levelFrom = RestorationAmount; levelTo = LevelOf(state);
            }
            if (progressT < 1f)
            {
                progressT = Mathf.Min(1f, progressT + Time.unscaledDeltaTime / Mathf.Max(.01f, activeTransition));
                float e = progressT * progressT * (3f - 2f * progressT);
                shown = Look.Lerp(from, to, e);
                RestorationAmount = Mathf.Lerp(levelFrom, levelTo, e);
                Apply(shown);
            }
            else if (surgeStart >= 0f) Apply(shown);
        }

        float activeTransition = 4f;

        /// <summary>V3: a brief, gentle brightening (exposure + bloom) that rises quickly and fades out.
        /// Presentation only; Play Mode only; the underlying atmosphere state is unchanged.</summary>
        public void Surge(float exposure, float bloomBoost, float seconds)
        {
            if (!Application.isPlaying) return;
            if (!initialised) SnapToProgression();
            surgeExposure = Mathf.Clamp(exposure, 0f, .5f);
            surgeBloom = Mathf.Clamp(bloomBoost, 0f, .6f);
            surgeSeconds = Mathf.Max(.2f, seconds);
            surgeStart = Time.unscaledTime;
        }

        float SurgeWeight()
        {
            if (surgeStart < 0f) return 0f;
            float t = (Time.unscaledTime - surgeStart) / surgeSeconds;
            if (t >= 1f) { surgeStart = -1f; return 0f; }
            return t < .15f ? Mathf.SmoothStep(0f, 1f, t / .15f) : 1f - Mathf.SmoothStep(0f, 1f, (t - .15f) / .85f);
        }

        void Apply(Look look)
        {
            if (colorAdjustments == null) return;
            float w = Application.isPlaying ? SurgeWeight() : 0f;
            colorAdjustments.active = true;
            colorAdjustments.saturation.Override(look.saturation);
            colorAdjustments.postExposure.Override(look.postExposure + surgeExposure * w);
            if (bloom != null)
            {
                bloom.intensity.overrideState = w > 0f;
                bloom.intensity.value = baselineBloom + surgeBloom * w;
            }
            if (whiteBalance != null) { whiteBalance.active = true; whiteBalance.temperature.Override(look.temperature); }
        }

#if UNITY_EDITOR
        /// <summary>Editor-only: shows one state (0-3) in the Scene/Game view, or -1 to follow gameplay again.
        /// Edit Mode changes only the dedicated atmosphere asset in memory; Clear restores its neutral values.</summary>
        public void PreviewState(int state)
        {
            previewState = Mathf.Clamp(state, -1, 3);
            if (!Bind()) return;
            if (previewState >= 0) Apply(LookFor((AtmosphereState)previewState));
            else if (Application.isPlaying) { initialised = false; }
            else Apply(Restored()); // neutral: identical to the untouched baseline (+ warmth)
            UnityEditor.SceneView.RepaintAll();
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
        }

        [ContextMenu("Preview/Dormant (0 of 2)")] void PreviewDormant() => PreviewState(0);
        [ContextMenu("Preview/Returning Magic (1 of 2)")] void PreviewReturning() => PreviewState(1);
        [ContextMenu("Preview/Almost Restored (2 of 2)")] void PreviewAlmost() => PreviewState(2);
        [ContextMenu("Preview/Magic Restored")] void PreviewRestored() => PreviewState(3);
        [ContextMenu("Preview/Clear (follow gameplay)")] void PreviewClear() => PreviewState(-1);
#endif
    }
}
