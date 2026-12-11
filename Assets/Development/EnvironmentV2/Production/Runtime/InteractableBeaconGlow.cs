using UnityEngine;

namespace Fyp.Development.EnvironmentV2.Production
{
    /// <summary>Phase 4B: a soft, slowly breathing magical glow that marks one interactive landmark.
    /// Adds emission to a single material slot through a per-renderer MaterialPropertyBlock (shared vendor
    /// materials are never modified) and an optional small point light created at runtime. Presentation only:
    /// it does not touch colliders, prompts or interaction logic. Everything is removed on disable.</summary>
    [DisallowMultipleComponent]
    public sealed class InteractableBeaconGlow : MonoBehaviour
    {
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        public Renderer target;
        [Tooltip("Material slot (sub-mesh) that glows, e.g. only the lamp head.")]
        public int materialIndex;
        [ColorUsage(false, true)] public Color glowColor = new Color(.55f, .8f, 1f);
        [Tooltip("Emission added on top of the material's own emission.")] [Range(0f, 3f)] public float glowIntensity = 1.8f;
        [Tooltip("Seconds per breath.")] [Range(1.5f, 8f)] public float period = 3.2f;
        [Tooltip("Swing around the mean (0.3 = +/-30%).")] [Range(0f, .6f)] public float depth = .3f;

        [Header("Light (optional)")]
        public bool addLight = true;
        public Vector3 lightOffset = new Vector3(0f, 1.7f, 0f);
        [Range(0f, 4f)] public float lightIntensity = 1.8f;
        [Range(.5f, 8f)] public float lightRange = 3.5f;

        MaterialPropertyBlock block;
        Color baseEmission;
        Light glowLight;
        float clock;

        void OnEnable()
        {
            if (target == null) target = GetComponent<Renderer>();
            if (target == null) { enabled = false; return; }
            var mats = target.sharedMaterials;
            materialIndex = Mathf.Clamp(materialIndex, 0, Mathf.Max(0, mats.Length - 1));
            var m = mats.Length > 0 ? mats[materialIndex] : null;
            baseEmission = m != null && m.HasProperty(EmissionColor) ? m.GetColor(EmissionColor) : Color.black;
            block ??= new MaterialPropertyBlock();
            if (addLight && glowLight == null)
            {
                var go = new GameObject("BeaconGlowLight") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                go.transform.localPosition = lightOffset;
                glowLight = go.AddComponent<Light>();
                glowLight.type = LightType.Point;
                glowLight.color = glowColor;
                glowLight.range = lightRange;
                glowLight.shadows = LightShadows.None;
            }
            clock = 0f;
            Apply();
        }

        void OnDisable()
        {
            if (target != null) target.SetPropertyBlock(null, materialIndex);
            if (glowLight != null) Destroy(glowLight.gameObject);
            glowLight = null;
        }

        void Update() { clock += Time.deltaTime; Apply(); }

        void Apply()
        {
            float breath = 1f + depth * Mathf.Sin(clock / period * Mathf.PI * 2f);
            target.GetPropertyBlock(block, materialIndex);
            Color e = baseEmission + glowColor * (glowIntensity * breath); e.a = 1f;
            block.SetColor(EmissionColor, e);
            target.SetPropertyBlock(block, materialIndex);
            if (glowLight != null) glowLight.intensity = lightIntensity * breath;
        }
    }
}
