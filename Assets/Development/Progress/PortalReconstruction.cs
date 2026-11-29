using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Fyp.Development.Progress
{
    /// <summary>
    /// Presentation only, for the V03 Broken Portal: gentle dormant levitation of the displaced arch stones
    /// and debris, then their reconstruction onto the RestoreTarget transforms imported with the model.
    ///
    /// It never touches progression, input, colliders or the fragment tracker. FinalPortalSequence drives
    /// the reconstruction (settle, three phases, debris dissolve, rune awakening) and then asks
    /// PortalRestorationController to swap to the complete Restored Portal, which shares the same root
    /// transform, so the swap has no visible jump.
    /// </summary>
    public sealed class PortalReconstruction : MonoBehaviour
    {
        public enum State { Dormant, Settling, Ready, Reconstructing, Reconstructed }

        [Serializable]
        public sealed class Stone
        {
            public Transform stone;
            public Transform target;
            [Tooltip("0 = lower arch (with Calling), 1 = upper arch (with Returning), 2 = keystone and crown.")]
            [Range(0, 2)] public int phase;
            [NonSerialized] public Vector3 basePosition;
            [NonSerialized] public Quaternion baseRotation;
            [NonSerialized] public bool moving, restored;
        }

        public Stone[] stones = new Stone[0];
        [Tooltip("Small floating rocks and crystal fragments (one mesh). It bobs while dormant and dissolves into the arch.")]
        public Transform debris;

        [Header("Rune awakening (per-instance property blocks; shared materials are never edited)")]
        public Material dormantAmber;
        public Material dormantBlue;
        public Material restoredAmber;
        public Material restoredBlue;

        [Header("Dormant levitation (model-space metres / degrees)")]
        public float bobHeight = .07f;
        public float bobPeriod = 4.6f;
        public float swayDegrees = 2.5f;
        public float debrisBobHeight = .035f;
        public float debrisSwayDegrees = 1.5f;

        [Header("Reconstruction")]
        [Tooltip("Upward arc (model metres) added mid-flight so stones visibly lift before settling into place.")]
        public float arcLift = .35f;

        public State Current { get; private set; } = State.Dormant;
        public bool AllRestored
        {
            get
            {
                foreach (var s in stones) if (s != null && s.stone != null && s.target != null && !s.restored) return false;
                return true;
            }
        }

        float idleClock, idleSpeed = 1f;
        Vector3 debrisPosition, debrisScale, debrisCentre;
        Quaternion debrisRotation;
        readonly List<(Renderer renderer, int index, Material from, Material to)> runeSlots = new List<(Renderer, int, Material, Material)>();
        MaterialPropertyBlock block;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        void Awake()
        {
            foreach (var s in stones)
            {
                if (s == null || s.stone == null) continue;
                s.basePosition = s.stone.localPosition;
                s.baseRotation = s.stone.localRotation;
            }
            if (debris != null)
            {
                debrisPosition = debris.localPosition; debrisRotation = debris.localRotation; debrisScale = debris.localScale;
                var mf = debris.GetComponent<MeshFilter>();
                Vector3 meshCentre = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.center : Vector3.zero;
                debrisCentre = debrisPosition + debrisRotation * Vector3.Scale(debrisScale, meshCentre);
            }
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    if (mats[i] == dormantAmber && restoredAmber != null) runeSlots.Add((r, i, dormantAmber, restoredAmber));
                    else if (mats[i] == dormantBlue && restoredBlue != null) runeSlots.Add((r, i, dormantBlue, restoredBlue));
                }
            }
        }

        void Update()
        {
            if (Current != State.Dormant && Current != State.Settling) return;
            idleClock += Time.deltaTime * idleSpeed;
            for (int i = 0; i < stones.Length; i++)
            {
                var s = stones[i];
                if (s == null || s.stone == null) continue;
                // Different period and phase per stone: suspended, never chaotic.
                float period = bobPeriod * (.82f + .36f * Frac(i * .618f));
                float a = (idleClock / period + i * .37f) * Mathf.PI * 2f;
                s.stone.localPosition = s.basePosition + Vector3.up * (Mathf.Sin(a) * bobHeight);
                s.stone.localRotation = s.baseRotation * Quaternion.Euler(
                    Mathf.Sin(a * .7f + i) * swayDegrees, Mathf.Sin(a * .5f + i * 2f) * swayDegrees * .6f, Mathf.Cos(a * .6f + i) * swayDegrees * .5f);
            }
            if (debris != null && debris.localScale != Vector3.zero)
            {
                float a = idleClock / (bobPeriod * 1.3f) * Mathf.PI * 2f;
                Quaternion sway = Quaternion.AngleAxis(Mathf.Sin(a * .5f) * debrisSwayDegrees, Vector3.up);
                debris.localRotation = sway * debrisRotation;
                debris.localPosition = debrisCentre + sway * (debrisPosition - debrisCentre) + Vector3.up * (Mathf.Sin(a) * debrisBobHeight);
            }
        }

        /// <summary>Slows the levitation to a stop so every stone keeps its current animated pose.</summary>
        public void BeginSettle(float seconds)
        {
            if (Current != State.Dormant) return;
            StartCoroutine(Settle(seconds));
        }

        IEnumerator Settle(float seconds)
        {
            Current = State.Settling;
            yield return Animate(seconds, t => idleSpeed = 1f - Smooth(t));
            idleSpeed = 0f;
            Current = State.Ready;
        }

        /// <summary>Moves every not-yet-restored stone of one phase to its RestoreTarget, staggered.</summary>
        public IEnumerator ReconstructPhase(int phase, float seconds, float stagger, Action<Vector3, int> arrived)
        {
            if (Current == State.Dormant || Current == State.Settling) { StopAllCoroutines(); idleSpeed = 0f; }
            if (Current != State.Reconstructed) Current = State.Reconstructing;
            int running = 0, order = 0;
            foreach (var s in stones)
            {
                if (s == null || s.stone == null || s.target == null || s.phase != phase || s.moving || s.restored) continue;
                running++;
                StartCoroutine(Fly(s, order++ * stagger, seconds, () => { running--; arrived?.Invoke(s.stone.position, phase); }));
            }
            // Timeout guard: if this object is deactivated mid-flight its coroutines stop; never hang the caller.
            float giveUp = Time.unscaledTime + seconds + stagger * order + 2f;
            while (running > 0 && Time.unscaledTime < giveUp) yield return null;
            if (AllRestored) Current = State.Reconstructed;
        }

        IEnumerator Fly(Stone s, float delay, float seconds, Action done)
        {
            s.moving = true;
            if (delay > 0f) yield return Wait(delay);
            // Capture the current animated transform as the start pose.
            Vector3 fromPos = s.stone.position; Quaternion fromRot = s.stone.rotation;
            float lift = arcLift * transform.lossyScale.y;
            yield return Animate(seconds, t =>
            {
                float p = 1f - (1f - t) * (1f - t) * (1f - t);   // decelerate into place
                Vector3 to = s.target.position;
                s.stone.SetPositionAndRotation(Vector3.Lerp(fromPos, to, p) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * lift),
                    Quaternion.Slerp(fromRot, s.target.rotation, Smooth(t)));
            });
            s.stone.SetPositionAndRotation(s.target.position, s.target.rotation);
            s.moving = false; s.restored = true;
            done();
        }

        /// <summary>Shrinks the small debris into its centre (the arch) and hides it.</summary>
        public IEnumerator DissolveDebris(float seconds)
        {
            if (debris == null || !debris.gameObject.activeSelf) yield break;
            var mf = debris.GetComponent<MeshFilter>();
            Vector3 meshCentre = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.center : Vector3.zero;
            Vector3 startScale = debris.localScale; Quaternion rot = debris.localRotation;
            Vector3 centre = debris.localPosition + rot * Vector3.Scale(startScale, meshCentre);
            yield return Animate(seconds, t =>
            {
                float k = 1f - Smooth(t);
                debris.localScale = startScale * k;
                debris.localPosition = centre - rot * Vector3.Scale(debris.localScale, meshCentre);
            });
            debris.gameObject.SetActive(false);
        }

        /// <summary>Brightens the dormant runes on this instance towards the restored rune materials.</summary>
        public IEnumerator AwakenRunes(float seconds)
        {
            if (runeSlots.Count == 0) yield break;
            if (block == null) block = new MaterialPropertyBlock();
            yield return Animate(seconds, t =>
            {
                float e = Smooth(t);
                foreach (var (r, i, from, to) in runeSlots)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(block, i);
                    block.SetColor(BaseColor, Color.Lerp(from.GetColor(BaseColor), to.GetColor(BaseColor), e));
                    block.SetColor(EmissionColor, Color.Lerp(from.GetColor(EmissionColor), to.GetColor(EmissionColor), e));
                    r.SetPropertyBlock(block, i);
                }
            });
        }

        /// <summary>Fallback: place every stone at its target at once (no animation).</summary>
        public void SnapRestored()
        {
            StopAllCoroutines();
            foreach (var s in stones)
            {
                if (s == null || s.stone == null || s.target == null) continue;
                s.stone.SetPositionAndRotation(s.target.position, s.target.rotation);
                s.moving = false; s.restored = true;
            }
            if (debris != null) debris.gameObject.SetActive(false);
            Current = State.Reconstructed;
        }

        /// <summary>World bounds of everything currently visible on this portal (used for camera framing).</summary>
        public Bounds WorldBounds()
        {
            bool any = false; var b = new Bounds(transform.position, Vector3.zero);
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        static float Frac(float x) => x - Mathf.Floor(x);
        static float Smooth(float t) => t * t * (3f - 2f * t);

        static IEnumerator Wait(float seconds)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end) yield return null;
        }

        static IEnumerator Animate(float seconds, Action<float> step)
        {
            float start = Time.unscaledTime;
            while (true)
            {
                float t = seconds <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - start) / seconds);
                step(t);
                if (t >= 1f) yield break;
                yield return null;
            }
        }
    }
}
