using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fyp.Development.EnvironmentV2.Production
{
    /// <summary>Visual Polish V2: slow "breathing" emission on decorative crystals.
    /// At runtime each distinct source material gets one private copy whose emission intensity is scaled
    /// (colour hue preserved). Shared material assets are never modified; originals are restored on disable.
    /// Only assign decorative renderers: never gameplay-tinted staffs, teleport stones or portal runes.</summary>
    public sealed class AmbientEmissionPulse : MonoBehaviour
    {
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        public List<Renderer> renderers = new List<Renderer>();
        [Tooltip("Seconds per breath.")] [Range(2f, 15f)] public float period = 6f;
        [Tooltip("Emission swing around the original intensity (0.25 = +/-25%).")] [Range(0f, .6f)] public float depth = .25f;
        [Tooltip("Optional: emission is slightly dimmer while magic is dormant and fuller once restored.")]
        public WorldMagicVisualController atmosphere;
        [Range(.5f, 1f)] public float dormantMultiplier = .8f;
        [Range(1f, 1.5f)] public float restoredMultiplier = 1.15f;

        sealed class Pulse { public Material copy; public Color baseEmission; public float phase; }
        readonly Dictionary<Material, Pulse> pulses = new Dictionary<Material, Pulse>();
        readonly List<(Renderer renderer, Material[] original)> swapped = new List<(Renderer, Material[])>();
        float clock;

        void OnEnable()
        {
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || !m.HasProperty(EmissionColor) || !m.IsKeywordEnabled("_EMISSION")) continue;
                    if (!pulses.TryGetValue(m, out var p))
                    {
                        p = new Pulse { copy = new Material(m) { name = m.name + " (Ambient Pulse)" }, baseEmission = m.GetColor(EmissionColor) };
                        p.phase = (Mathf.Abs((m.name + name).GetHashCode()) % 1000) / 1000f;
                        pulses.Add(m, p);
                    }
                    mats[i] = p.copy; changed = true;
                }
                if (!changed) continue;
                swapped.Add((r, r.sharedMaterials));
                r.sharedMaterials = mats;
            }
        }

        void OnDisable()
        {
            foreach (var (r, original) in swapped) if (r != null) r.sharedMaterials = original;
            swapped.Clear();
            foreach (var p in pulses.Values) if (p.copy != null) Destroy(p.copy);
            pulses.Clear();
        }

        void Update()
        {
            clock += Time.deltaTime;
            float level = atmosphere != null ? Mathf.Lerp(dormantMultiplier, restoredMultiplier, atmosphere.RestorationAmount) : 1f;
            foreach (var p in pulses.Values)
            {
                float breath = 1f + depth * Mathf.Sin((clock / period + p.phase) * Mathf.PI * 2f);
                p.copy.SetColor(EmissionColor, p.baseEmission * (breath * level));
            }
        }
    }
}
