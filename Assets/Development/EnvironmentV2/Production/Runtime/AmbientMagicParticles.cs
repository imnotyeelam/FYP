using UnityEngine;

namespace Fyp.Development.EnvironmentV2.Production
{
    /// <summary>Visual Polish V2: sparse floating motes whose density and brightness follow the restoration of magic.
    /// Presentation only (reads WorldMagicVisualController.RestorationAmount). No collision, no lights.</summary>
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class AmbientMagicParticles : MonoBehaviour
    {
        public WorldMagicVisualController atmosphere;
        [Tooltip("Particles per second while magic is dormant (keep subtle).")] [Range(0f, 10f)] public float dormantRate = 1.5f;
        [Tooltip("Particles per second once magic is restored.")] [Range(0f, 20f)] public float restoredRate = 6f;
        [Range(0f, 1f)] public float dormantAlpha = .45f;
        [Range(0f, 1f)] public float restoredAlpha = .9f;

        ParticleSystem system;
        Color baseColor;
        float applied = -1f;

        void Awake()
        {
            system = GetComponent<ParticleSystem>();
            baseColor = system.main.startColor.color;
        }

        void Update()
        {
            float t = atmosphere != null ? atmosphere.RestorationAmount : 1f;
            if (Mathf.Abs(t - applied) < .005f) return;
            applied = t;
            var emission = system.emission;
            emission.rateOverTime = Mathf.Lerp(dormantRate, restoredRate, t);
            var main = system.main;
            var c = baseColor; c.a = baseColor.a * Mathf.Lerp(dormantAlpha, restoredAlpha, t);
            main.startColor = c;
        }
    }
}
