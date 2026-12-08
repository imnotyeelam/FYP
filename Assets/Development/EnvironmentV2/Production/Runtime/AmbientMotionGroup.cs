using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fyp.Development.EnvironmentV2.Production
{
    /// <summary>Visual Polish V2: one lightweight driver that gently floats/rotates a list of decorative visuals.
    /// Each item keeps its authored local pose as the baseline (captured on enable, restored on disable).
    /// Only assign visual-only transforms: never colliders, platforms, landing targets or interaction roots.</summary>
    public sealed class AmbientMotionGroup : MonoBehaviour
    {
        [Serializable]
        public sealed class Item
        {
            public Transform target;
            [Tooltip("Vertical bob amplitude in metres.")] [Range(0f, .5f)] public float amplitude = .2f;
            [Tooltip("Seconds per bob cycle.")] [Range(1f, 12f)] public float period = 4f;
            [Tooltip("Continuous spin (degrees per second) around the local Y axis.")] [Range(0f, 60f)] public float spinSpeed;
            [Tooltip("Gentle tilt (degrees) for debris.")] [Range(0f, 10f)] public float swayDegrees;
            [NonSerialized] public Vector3 basePosition;
            [NonSerialized] public Quaternion baseRotation;
            [NonSerialized] public float phase, periodScale, spinDirection;
        }

        [Tooltip("Scales every amplitude and sway (0 = still).")] [Range(0f, 2f)] public float intensity = 1f;
        public List<Item> items = new List<Item>();

        float clock;

        void OnEnable()
        {
            foreach (var item in items)
            {
                if (item == null || item.target == null) continue;
                item.basePosition = item.target.localPosition;
                item.baseRotation = item.target.localRotation;
                // Deterministic per-object offsets so neighbours never move in sync.
                uint h = Hash(item.target.name + "#" + item.target.GetSiblingIndex());
                item.phase = (h % 1000u) / 1000f;
                item.periodScale = .85f + ((h / 1000u) % 300u) / 1000f;
                item.spinDirection = ((h >> 20) & 1u) == 0u ? 1f : -1f;
            }
        }

        void OnDisable()
        {
            foreach (var item in items)
            {
                if (item == null || item.target == null) continue;
                item.target.localPosition = item.basePosition;
                item.target.localRotation = item.baseRotation;
            }
        }

        void Update()
        {
            clock += Time.deltaTime;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null || item.target == null) continue;
                float a = (clock / (item.period * item.periodScale) + item.phase) * Mathf.PI * 2f;
                item.target.localPosition = item.basePosition + Vector3.up * (Mathf.Sin(a) * item.amplitude * intensity);
                Quaternion rotation = item.baseRotation;
                if (item.spinSpeed > 0f)
                    rotation *= Quaternion.AngleAxis((clock * item.spinSpeed * item.spinDirection + item.phase * 360f) % 360f, Vector3.up);
                if (item.swayDegrees > 0f)
                {
                    float s = item.swayDegrees * intensity;
                    rotation *= Quaternion.Euler(Mathf.Sin(a * .7f + 1.3f) * s, 0f, Mathf.Cos(a * .55f + .4f) * s * .7f);
                }
                item.target.localRotation = rotation;
            }
        }

        static uint Hash(string s)
        {
            uint h = 2166136261u;
            foreach (char c in s) { h ^= c; h *= 16777619u; }
            return h;
        }
    }
}
