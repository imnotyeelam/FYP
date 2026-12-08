using UnityEngine;

namespace Fyp.Development.Progress
{
    /// <summary>
    /// Immediate completion feedback for one Main Hub ruin shrine: once its fragment is in the shared
    /// FragmentProgressTracker, the shrine's emissive rune / crystal materials and accent lights brighten.
    /// Presentation only (per-material property blocks; shared materials untouched); never collects,
    /// grants or gates anything. Independent of the Final Portal (its two-fragment rule is unchanged).
    /// </summary>
    public sealed class FragmentShrineGlow : MonoBehaviour
    {
        public FragmentProgressTracker progress;
        [Tooltip("FragmentProgressTracker id this shrine reflects (Ruin01 or Ruin02).")]
        public string fragmentId = FragmentProgressTracker.Ruin01;
        public Renderer[] renderers = new Renderer[0];
        public Light[] lights = new Light[0];
        [Min(1f)] public float emissionBoost = 3.2f;
        [Min(0f)] public float completedLightIntensity = 4.5f;
        [Min(0f)] public float completedLightRange = 16f;
        [Tooltip("Seconds for the brighten-up when the fragment is collected while the shrine is loaded.")]
        [Min(0f)] public float fadeSeconds = 1.2f;

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock block;
        float[] lightIntensityBefore, lightRangeBefore;
        float level = -1f, target;

        public bool IsCompleted => progress != null && progress.HasFragment(fragmentId);

        void Awake()
        {
            block = new MaterialPropertyBlock();
            lightIntensityBefore = new float[lights.Length];
            lightRangeBefore = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++)
                if (lights[i] != null) { lightIntensityBefore[i] = lights[i].intensity; lightRangeBefore[i] = lights[i].range; }
        }

        void OnEnable()
        {
            if (progress != null) progress.FragmentCollected += OnCollected;
            target = IsCompleted ? 1f : 0f;
            Apply(target);   // revisits and reloads show the correct state at once
        }

        void OnDisable()
        {
            if (progress != null) progress.FragmentCollected -= OnCollected;
        }

        void OnCollected(string id)
        {
            if (id == fragmentId) target = 1f;
        }

        void Update()
        {
            if (Mathf.Approximately(level, target)) return;
            float step = fadeSeconds <= 0f ? 1f : Time.unscaledDeltaTime / fadeSeconds;
            Apply(Mathf.MoveTowards(level, target, step));
        }

        void Apply(float t)
        {
            level = t;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    var mat = mats[m];
                    if (mat == null || !mat.HasProperty(EmissionId) || !mat.IsKeywordEnabled("_EMISSION")) continue;
                    r.GetPropertyBlock(block, m);
                    if (t <= 0f) block.Clear();
                    else block.SetColor(EmissionId, mat.GetColor(EmissionId) * Mathf.Lerp(1f, emissionBoost, t));
                    r.SetPropertyBlock(block, m);
                }
            }
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null) continue;
                lights[i].intensity = Mathf.Lerp(lightIntensityBefore[i], Mathf.Max(lightIntensityBefore[i], completedLightIntensity), t);
                lights[i].range = Mathf.Lerp(lightRangeBefore[i], Mathf.Max(lightRangeBefore[i], completedLightRange), t);
            }
        }
    }
}
