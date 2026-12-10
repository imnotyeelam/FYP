using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Fyp.Development.Story
{
    /// <summary>
    /// Blessing of the Ancient Tree (Ruin III Phase 4): presentation only. StoryDirector decides when it plays and owns
    /// the camera, dialogue and player control; this component turns the Ancient Tree's foliage from green to gold
    /// (a runtime copy of that one renderer's foliage material slot; the shared forest material is never touched),
    /// raises golden energy from the roots, keeps a gentle golden shimmer afterwards and shows the separate
    /// Guardian's Blessing ending (dusk, fade to black, Replay / Main Menu). Nothing here grants, gates or changes progression or fragments.
    /// </summary>
    public sealed class AncientTreeBlessing : MonoBehaviour
    {
        [Header("Ancient Tree (only this renderer changes)")]
        public Renderer tree;
        [Tooltip("Material slot of the foliage on the tree renderer (bark and glow mushrooms stay unchanged).")]
        public int foliageSlot = 1;
        public Color gold = new Color(1f, .74f, .2f, 1f);
        [ColorUsage(false, true)] public Color restingEmission = new Color(.42f, .24f, .03f, 1f);
        [ColorUsage(false, true)] public Color peakEmission = new Color(1.6f, .95f, .18f, 1f);
        [Min(1f)] public float transformSeconds = 4.2f;

        [Header("Effects")]
        [Tooltip("Golden energy rising from the roots (emits only during the blessing).")]
        public ParticleSystem rootEnergy;
        [Tooltip("Gentle golden shimmer in the canopy; plays from the blessing on, for the rest of the playthrough.")]
        public ParticleSystem canopyShimmer;
        public Light glow;
        public float peakLight = 7f, restingLight = 1.6f;
        [Tooltip("Optional shared flash/bloom (Visual Polish).")]
        public Fyp.Development.EnvironmentV2.Production.MagicMomentEffects effects;

        [Header("Camera shots (StoryDirector blends between them)")]
        public Transform shotWide, shotRoots, shotCanopy, shotFinal;

        [Header("Dusk during the transformation (temporary; restored on a new game)")]
        [Tooltip("Sun intensity multiplier at full dusk.")]
        [Range(0f, 1f)] public float duskSun = .12f;
        [Tooltip("Ambient colour multiplier at full dusk.")]
        [Range(0f, 1f)] public float duskAmbient = .2f;
        [Range(0f, 1f)] public float duskSkyExposure = .22f;
        [Range(0f, 1f)] public float duskReflections = .25f;
        public Color duskTint = new Color(.46f, .55f, .86f, 1f);
        public Color duskFog = new Color(.05f, .07f, .13f, 1f);
        [Min(.5f)] public float duskSeconds = 6f;

        [Header("Guardian's Blessing ending (separate from the main-adventure ending)")]
        [Tooltip("Root overlay; registered in InteractionHintManager.modalPanels.")]
        public GameObject overlay;
        public CanvasGroup group;
        [Tooltip("Full-screen backdrop behind the panel; opaque black for the final ending.")]
        public Image backdrop;
        public TMP_Text titleText, subtitleText, bodyText, footerText;
        [Tooltip("Starts a new game (GameFlow.Replay).")]
        public Button replayButton;
        [Tooltip("GameFlow.ReturnToMainMenu (falls back to Replay until the Main Menu exists).")]
        public Button mainMenuButton;
        public string title = "Blessing of the Ancient Tree";
        public string subtitle = "Master of Recursive Magic";
        public string body = "\"You no longer follow the spell. You create it.\"";
        public string footer = "Optional Challenge Completed";

        public bool Blessed { get; private set; }
        public bool PanelOpen => overlay != null && overlay.activeSelf;
        public Vector3 TreePosition => tree != null ? tree.bounds.center : transform.position;

        public enum EndingChoice { None, Replay, MainMenu }
        public EndingChoice Choice { get; private set; }
        /// <summary>0 = normal daylight, 1 = full dusk.</summary>
        public float DuskAmount { get; private set; }

        Material original, golden;
        // Daylight captured on Awake (scene values) so the dusk can always be undone.
        Light sun; float sunIntensity; Color sunColor;
        Color ambientSky, ambientEquator, ambientGround, fogColor; float reflections;
        Material skyOriginal, skyDusk; float skyExposure = 1f; Color skyTint = Color.gray;

        void Awake()
        {
            if (overlay != null) overlay.SetActive(false);
            if (replayButton != null) replayButton.onClick.AddListener(OnReplay);
            if (mainMenuButton != null) mainMenuButton.onClick.AddListener(OnMainMenu);
            if (tree != null && foliageSlot >= 0 && foliageSlot < tree.sharedMaterials.Length) original = tree.sharedMaterials[foliageSlot];
            CaptureDaylight();
            SetDormant();
        }

        void OnDestroy()
        {
            if (replayButton != null) replayButton.onClick.RemoveListener(OnReplay);
            if (mainMenuButton != null) mainMenuButton.onClick.RemoveListener(OnMainMenu);
            RestoreDaylight();
            if (golden != null) Destroy(golden);
        }

        // One choice per ending: the first click wins and both buttons stop responding.
        void OnReplay() { if (Choice == EndingChoice.None) Choice = EndingChoice.Replay; SetButtons(false); }
        void OnMainMenu() { if (Choice == EndingChoice.None) Choice = EndingChoice.MainMenu; SetButtons(false); }
        void SetButtons(bool on)
        {
            if (replayButton != null) replayButton.interactable = on;
            if (mainMenuButton != null) mainMenuButton.interactable = on;
        }

        /// <summary>New playthrough: green foliage, no shimmer, no light, daylight restored, panel closed.</summary>
        public void ResetToDormant()
        {
            StopAllCoroutines();
            Blessed = false;
            Choice = EndingChoice.None;
            if (overlay != null) overlay.SetActive(false);
            RestoreDaylight();
            SetDormant();
        }

        // ---------------------------------------------------------------- dusk (presentation only)

        void CaptureDaylight()
        {
            sun = RenderSettings.sun;
            if (sun != null) { sunIntensity = sun.intensity; sunColor = sun.color; }
            ambientSky = RenderSettings.ambientSkyColor; ambientEquator = RenderSettings.ambientEquatorColor; ambientGround = RenderSettings.ambientGroundColor;
            fogColor = RenderSettings.fogColor; reflections = RenderSettings.reflectionIntensity;
            skyOriginal = RenderSettings.skybox;
            if (skyOriginal != null)
            {
                if (skyOriginal.HasProperty("_Exposure")) skyExposure = skyOriginal.GetFloat("_Exposure");
                if (skyOriginal.HasProperty("_Tint")) skyTint = skyOriginal.GetColor("_Tint");
            }
        }

        /// <summary>Sky, sun, ambient light, reflections and fog toward a deep blue dusk (0..1). The golden tree's
        /// emission and its own light are unaffected, so it stands out. The skybox asset is never changed (a runtime copy).</summary>
        public void SetDusk(float w)
        {
            w = Mathf.Clamp01(w);
            DuskAmount = w;
            Color Dim(Color c, float k) => Color.Lerp(c, c * duskTint * k, w);
            if (sun != null) { sun.intensity = Mathf.Lerp(sunIntensity, sunIntensity * duskSun, w); sun.color = Color.Lerp(sunColor, duskTint, w * .6f); }
            RenderSettings.ambientSkyColor = Dim(ambientSky, duskAmbient);
            RenderSettings.ambientEquatorColor = Dim(ambientEquator, duskAmbient);
            RenderSettings.ambientGroundColor = Dim(ambientGround, duskAmbient);
            RenderSettings.fogColor = Color.Lerp(fogColor, duskFog, w);
            RenderSettings.reflectionIntensity = Mathf.Lerp(reflections, reflections * duskReflections, w);
            if (skyOriginal != null)
            {
                if (w > 0f && skyDusk == null) skyDusk = new Material(skyOriginal) { name = skyOriginal.name + " (Blessing Dusk)" };
                if (skyDusk != null)
                {
                    if (skyDusk.HasProperty("_Exposure")) skyDusk.SetFloat("_Exposure", Mathf.Lerp(skyExposure, skyExposure * duskSkyExposure, w));
                    if (skyDusk.HasProperty("_Tint")) skyDusk.SetColor("_Tint", Color.Lerp(skyTint, skyTint * duskTint, w));
                    RenderSettings.skybox = w > 0f ? skyDusk : skyOriginal;
                }
            }
        }

        public IEnumerator Dusk(float seconds)
        {
            float from = DuskAmount;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(.01f, seconds)) { SetDusk(Mathf.Lerp(from, 1f, StoryUi.Smooth(t))); yield return null; }
            SetDusk(1f);
        }

        /// <summary>Back to the scene's own daylight (new game, or this component being destroyed).</summary>
        public void RestoreDaylight()
        {
            if (DuskAmount <= 0f && skyDusk == null) return;
            SetDusk(0f);
            if (skyOriginal != null) RenderSettings.skybox = skyOriginal;
            if (skyDusk != null) { Destroy(skyDusk); skyDusk = null; }
            DuskAmount = 0f;
        }

        void SetDormant()
        {
            if (tree != null && original != null && foliageSlot < tree.sharedMaterials.Length)
            {
                var mats = tree.sharedMaterials; mats[foliageSlot] = original; tree.sharedMaterials = mats;
            }
            if (rootEnergy != null) rootEnergy.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (canopyShimmer != null) canopyShimmer.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (glow != null) { glow.intensity = 0f; glow.enabled = false; }
        }

        Material Golden()
        {
            if (golden == null && original != null)
            {
                golden = new Material(original) { name = original.name + " (Ancient Tree Blessing)" };
                golden.EnableKeyword("_EMISSION");
                golden.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                golden.SetColor("_EmissionColor", Color.black);
            }
            if (golden != null && tree != null && foliageSlot < tree.sharedMaterials.Length && tree.sharedMaterials[foliageSlot] != golden)
            {
                var mats = tree.sharedMaterials; mats[foliageSlot] = golden; tree.sharedMaterials = mats;
            }
            return golden;
        }

        static Color BaseOf(Material m) => m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;

        /// <summary>Golden energy starts rising from the roots (before the foliage turns).</summary>
        public void BeginRootEnergy()
        {
            if (rootEnergy != null) rootEnergy.Play(true);
            if (glow != null) { glow.enabled = true; glow.intensity = 0f; }
        }

        /// <summary>Green-to-gold over transformSeconds, flaring then settling to the resting glow. Leaves the tree blessed.</summary>
        public IEnumerator Transform()
        {
            var m = Golden();
            Color green = BaseOf(original);
            BeginRootEnergy();
            if (effects != null && effects.atmosphere != null) effects.atmosphere.Surge(.18f, .3f, transformSeconds + 1.5f);
            if (canopyShimmer != null) canopyShimmer.Play(true);
            bool burst = false;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / transformSeconds)
            {
                float c = StoryUi.Smooth(Mathf.Clamp01(t * 1.15f));
                // Emission rises with the colour and peaks near the end, then settles below.
                float flare = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI * .85f);
                if (m != null)
                {
                    m.SetColor("_BaseColor", Color.Lerp(green, gold, c));
                    m.SetColor("_EmissionColor", Color.Lerp(Color.black, peakEmission, flare * c));
                }
                if (glow != null) glow.intensity = Mathf.Lerp(0f, peakLight, flare);
                if (!burst && t > .72f && effects != null)
                {
                    burst = true;
                    effects.Emit(TreePosition + Vector3.up * 2f, gold, 160, 7f, 6f);
                }
                yield return null;
            }
            Blessed = true;
            if (rootEnergy != null) rootEnergy.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            // Settle to the lasting look.
            Color fromEmission = m != null ? m.GetColor("_EmissionColor") : Color.black;
            float fromLight = glow != null ? glow.intensity : 0f;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 1.6f)
            {
                float s = StoryUi.Smooth(t);
                if (m != null) m.SetColor("_EmissionColor", Color.Lerp(fromEmission, restingEmission, s));
                if (glow != null) glow.intensity = Mathf.Lerp(fromLight, restingLight, s);
                yield return null;
            }
            ApplyBlessed();
        }

        /// <summary>The lasting blessed look (also used if the sequence is interrupted).</summary>
        public void ApplyBlessed()
        {
            Blessed = true;
            var m = Golden();
            if (m != null) { m.SetColor("_BaseColor", gold); m.SetColor("_EmissionColor", restingEmission); }
            if (glow != null) { glow.enabled = true; glow.intensity = restingLight; }
            if (canopyShimmer != null && !canopyShimmer.isPlaying) canopyShimmer.Play(true);
            if (rootEnergy != null && rootEnergy.isEmitting) rootEnergy.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>Opens the Guardian's Blessing ending on an opaque black backdrop. When the screen is already
        /// black (StoryCamera fade above), the panel is shown at full opacity underneath so the fade-in reveals it.</summary>
        public void OpenEnding(bool underFade)
        {
            if (overlay == null) return;
            if (titleText != null) titleText.text = title;
            if (subtitleText != null) subtitleText.text = subtitle;
            if (bodyText != null) bodyText.text = body;
            if (footerText != null) footerText.text = footer;
            if (backdrop != null) backdrop.color = Color.black;
            Choice = EndingChoice.None;
            SetButtons(true);
            overlay.SetActive(true);
            if (group != null) { group.alpha = underFade ? 1f : 0f; group.interactable = false; group.blocksRaycasts = true; }
        }

        /// <summary>Fades the panel in if needed, then waits for Replay or Main Menu.</summary>
        public IEnumerator AwaitChoice()
        {
            if (overlay == null) yield break;
            if (group != null && group.alpha < 1f)
                for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / .8f) { group.alpha = StoryUi.Smooth(t); yield return null; }
            // Nothing is pre-selected and clicks arm after a short pause: a Space press left over from the dialogue
            // must never trigger Replay (which restarts the game). The choice is made with the mouse.
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (group != null) group.alpha = 1f;
            yield return StoryCamera.Wait(.6f);
            Choice = EndingChoice.None;
            if (group != null) group.interactable = true;
            while (Choice == EndingChoice.None) yield return null;
            if (group != null) group.interactable = false;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        /// <summary>Fallback when neither Replay nor Main Menu can load: close the ending and let the player explore.</summary>
        public IEnumerator CloseEnding()
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / .5f) { if (group != null) group.alpha = 1f - StoryUi.Smooth(t); yield return null; }
            if (overlay != null) overlay.SetActive(false);
            Choice = EndingChoice.None;
        }
    }
}
