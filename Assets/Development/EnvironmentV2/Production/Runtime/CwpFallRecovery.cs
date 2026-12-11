using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Fyp.Development.EnvironmentV2.Production
{
    /// <summary>
    /// Scene-local safety net for CozyWoodland_Production.unity (P5).
    ///
    /// While the player stands on stable ground well inside the boundary, it keeps a short history of
    /// verified safe positions. If the player drops below killHeight or ends up outside the boundary
    /// polygon, it moves them back to the most recent verified safe position (or the entrance spawn),
    /// resets PlayerMovement's vertical velocity and snaps the camera. The scene is never reloaded and
    /// no progression state is touched; Recovered lets future gameplay react (for example closing a panel).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CwpFallRecovery : MonoBehaviour
    {
        [Header("References")]
        public CharacterController player;
        public PlayerMovement movement;
        public CwpThirdPersonCamera followCamera;
        [Tooltip("Used when no verified safe position is available yet.")]
        public Transform fallbackSpawn;

        [Header("Triggers")]
        [Tooltip("Recover when the player's feet fall below this height. Lowest walkable ground is about -2.4 m.")]
        public float killHeight = -10f;
        [Tooltip("Inner edge of the boundary (XZ, closed polygon). Empty disables the out-of-bounds check.")]
        public Vector2[] boundary = new Vector2[0];
        [Tooltip("Recover when the player is this far outside the boundary polygon.")]
        public float outsideMargin = 1.0f;
        [Tooltip("Optional axis-aligned volumes (for example ravines): entering one recovers like the kill height.")]
        public Collider[] fallZones = new Collider[0];

        [Header("Safe positions")]
        public float sampleInterval = 0.25f;
        public float minSampleSpacing = 1.5f;
        [Tooltip("Samples closer than this to the boundary are not stored.")]
        public float boundaryClearance = 3f;
        public float maxGroundSlope = 35f;
        [Tooltip("Prefer a sample at least this old, so recovery does not return the player to the edge they just left.")]
        public float preferSampleAge = 1.5f;

        [Header("Presented recovery (optional, off = instant)")]
        [Tooltip("Fall zone / kill height only: the player keeps falling briefly (falling animation, no input) while the view fades to black, is recovered behind the fade, then the view fades back in. Boundary recovery stays instant.")]
        public bool presentFall;
        [Tooltip("Seconds of visible falling after the trigger; the fade to black takes the last fadeSeconds of it.")]
        public float presentFallSeconds = .75f;
        public float presentFadeSeconds = .45f;
        public float presentFadeInSeconds = .4f;
        [Tooltip("Early falling pose: inside a fall zone's footprint (XZ), not grounded, descending and with no ground within this distance below the feet, the Falling Idle pose starts at once instead of at the zone trigger.")]
        public float earlyFallClearance = 2.5f;
        [Tooltip("Seconds the player must be unsupported and descending before the early falling pose starts (filters single-frame ledge steps).")]
        public float earlyFallDelay = .1f;

        /// <summary>Raised after every recovery with the position the player was moved to.</summary>
        public event Action<Vector3> Recovered;
        public int RecoveryCount { get; private set; }
        public int SafeSampleCount => count;

        const int Capacity = 24;
        readonly Vector3[] samples = new Vector3[Capacity];
        readonly float[] sampleTimes = new float[Capacity];
        int head, count;
        float nextSample;
        readonly RaycastHit[] hits = new RaycastHit[16];

        void Reset()
        {
            player = FindFirstObjectByType<CharacterController>();
            if (player != null) movement = player.GetComponent<PlayerMovement>();
            followCamera = FindFirstObjectByType<CwpThirdPersonCamera>();
        }

        void LateUpdate()
        {
            if (player == null || !player.enabled || sequence != null) return;
            Vector3 p = player.transform.position;
            if (presentFall) TrackEarlyFall(p);
            bool fell = p.y < killHeight || InFallZone(p);
            if (fell && presentFall && isActiveAndEnabled) { presenting = true; sequence = StartCoroutine(PresentedRecover(p)); return; }
            if (fell || OutsideBy(p) > outsideMargin) { Recover(p); return; }
            if (Time.time >= nextSample)
            {
                nextSample = Time.time + sampleInterval;
                if (IsSafe(p, true)) Store(p);
            }
        }

        /// <summary>Moves the player to the best verified safe position now. Public for future gameplay/tests.</summary>
        public void Recover(Vector3 from)
        {
            Vector3 destination = ChooseDestination(from);
            player.enabled = false;
            player.transform.position = destination + Vector3.up * 0.05f;
            player.enabled = true;
            Physics.SyncTransforms();
            if (movement != null) movement.ResetVerticalVelocity();
            if (followCamera != null) followCamera.SnapToTarget();
            RecoveryCount++;
            Debug.Log($"CozyWoodland P5: player recovered from {from:F1} to safe ground at {destination:F1} (recovery {RecoveryCount}).", this);
            Recovered?.Invoke(destination);
        }

        // ---------------------------------------------------------------- presented recovery
        static readonly int FallingState = Animator.StringToHash("Base Layer.Falling Idle");
        static readonly int LocomotionState = Animator.StringToHash("Base Layer.Locomotion");
        Coroutine sequence;   // whole presentation including the fade-in
        bool presenting;      // falling / black phase, before the player is recovered
        bool movementWasEnabled;
        bool earlyFalling;
        float airTime, lastY = float.NaN;
        public bool IsEarlyFalling => earlyFalling;
        Animator animator;
        Image fade;
        public bool IsPresentingRecovery => sequence != null;

        IEnumerator PresentedRecover(Vector3 from)
        {
            // Controller off: this component (and anything else that checks it) skips the player until recovery ends.
            player.enabled = false;
            movementWasEnabled = movement != null && movement.enabled;
            if (movement != null) movement.enabled = false;
            if (!earlyFalling) PlayState(FallingState, .12f);   // already falling since the ledge: do not restart it
            float speed = 4f, gravity = 18f, elapsed = 0f, fadeStart = Mathf.Max(0f, presentFallSeconds - presentFadeSeconds);
            while (elapsed < presentFallSeconds)
            {
                float dt = Time.deltaTime; elapsed += dt; speed += gravity * dt;
                player.transform.position += Vector3.down * (speed * dt);
                if (elapsed >= fadeStart) SetFade((elapsed - fadeStart) / Mathf.Max(.01f, presentFadeSeconds));
                yield return null;
            }
            SetFade(1f);
            EndPresentation(from);
            yield return new WaitForSeconds(.15f);
            for (float t = 0f; t < presentFadeInSeconds; t += Time.deltaTime) { SetFade(1f - t / presentFadeInSeconds); yield return null; }
            SetFade(0f);
            sequence = null;
        }

        // Recover behind the black screen and give control back (also used if the sequence is interrupted).
        void EndPresentation(Vector3 from)
        {
            presenting = false;
            earlyFalling = false; airTime = 0f; lastY = float.NaN;
            PlayState(LocomotionState, .1f);
            if (movement != null) movement.enabled = movementWasEnabled;
            Recover(from);   // re-enables the controller, resets vertical velocity, snaps the camera
        }

        // Starts the Falling Idle pose as soon as the player leaves the bridge over a fall zone, and returns to
        // locomotion if they land on solid ground before reaching the zone. Animation only: movement is unchanged.
        void TrackEarlyFall(Vector3 p)
        {
            float dt = Time.deltaTime;
            float vy = float.IsNaN(lastY) || dt <= 0f ? 0f : (p.y - lastY) / dt;
            lastY = p.y;
            float zoneTop;
            bool unsupported = !player.isGrounded && vy < -1f && OverFallZone(p, out zoneTop) && !GroundWithin(p, earlyFallClearance, zoneTop);
            if (unsupported)
            {
                airTime += dt;
                if (!earlyFalling && airTime >= earlyFallDelay) { earlyFalling = true; PlayState(FallingState, .12f); }
            }
            else
            {
                airTime = 0f;
                if (earlyFalling && player.isGrounded) { earlyFalling = false; PlayState(LocomotionState, .15f); }
            }
        }

        // Ground at or below a fall zone's top is not support: reaching it triggers the recovery anyway.
        bool OverFallZone(Vector3 p, out float zoneTop)
        {
            zoneTop = float.NegativeInfinity;
            if (fallZones == null) return false;
            foreach (var z in fallZones)
            {
                if (z == null) continue;
                var b = z.bounds;
                if (p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z) { zoneTop = b.max.y; return true; }
            }
            return false;
        }

        bool GroundWithin(Vector3 p, float distance, float aboveY)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.2f, Vector3.down, hits, distance + 0.2f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!hits[i].collider.transform.IsChildOf(player.transform) && hits[i].point.y > aboveY + 0.1f) return true;
            return false;
        }

        void PlayState(int state, float blend)
        {
            if (animator == null && player != null) animator = player.GetComponentInChildren<Animator>();
            if (animator != null && animator.isActiveAndEnabled && animator.HasState(0, state)) animator.CrossFadeInFixedTime(state, blend, 0, 0f);
        }

        void OnDisable()
        {
            if (earlyFalling && sequence == null) { earlyFalling = false; PlayState(LocomotionState, .1f); }
            airTime = 0f; lastY = float.NaN;
            if (sequence == null) return;
            StopCoroutine(sequence); sequence = null;
            if (presenting && player != null) EndPresentation(player.transform.position);
            SetFade(0f);
        }

        void SetFade(float alpha)
        {
            alpha = Mathf.Clamp01(alpha);
            if (fade == null)
            {
                if (alpha <= 0f) return;
                var go = new GameObject("FallRecoveryFade", typeof(Canvas), typeof(Image));
                go.transform.SetParent(transform, false);
                var c = go.GetComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = 500;
                fade = go.GetComponent<Image>();
                fade.raycastTarget = false;
            }
            fade.color = new Color(0f, 0f, 0f, alpha);
            fade.enabled = alpha > 0f;
        }

        Vector3 ChooseDestination(Vector3 from)
        {
            int fallback = -1;
            for (int i = 0; i < count; i++)
            {
                int index = (head - 1 - i + Capacity) % Capacity;
                if (!IsSafe(samples[index], false)) continue; // re-verify: the world may have changed
                if (Time.time - sampleTimes[index] >= preferSampleAge) return samples[index];
                if (fallback < 0) fallback = index;
            }
            if (fallback >= 0) return samples[fallback];
            if (fallbackSpawn != null) return fallbackSpawn.position;
            return from.y < killHeight ? new Vector3(from.x, 2f, from.z) : from;
        }

        void Store(Vector3 p)
        {
            if (count > 0)
            {
                Vector3 last = samples[(head - 1 + Capacity) % Capacity];
                if ((last - p).sqrMagnitude < minSampleSpacing * minSampleSpacing) return;
            }
            samples[head] = p; sampleTimes[head] = Time.time;
            head = (head + 1) % Capacity;
            if (count < Capacity) count++;
        }

        bool IsSafe(Vector3 p, bool requireGrounded)
        {
            if (requireGrounded && !player.isGrounded) return false;
            if (p.y < killHeight + 2f) return false;
            if (boundary.Length >= 3 && OutsideBy(p) > -boundaryClearance) return false;
            // stable ground directly below
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.5f, Vector3.down, hits, 1.2f, ~0, QueryTriggerInteraction.Ignore);
            int nearest = -1;
            for (int i = 0; i < n; i++)
            {
                if (hits[i].collider.transform.IsChildOf(player.transform)) continue;
                if (nearest < 0 || hits[i].distance < hits[nearest].distance) nearest = i;
            }
            if (nearest < 0 || hits[nearest].normal.y < Mathf.Cos(maxGroundSlope * Mathf.Deg2Rad)) return false;
            // room for the capsule (ignoring the player itself)
            float r = player.radius * 0.95f;
            Vector3 bottom = p + player.center + Vector3.down * (player.height * 0.5f - player.radius) + Vector3.up * 0.06f;
            Vector3 top = p + player.center + Vector3.up * (player.height * 0.5f - player.radius);
            var overlaps = Physics.OverlapCapsule(bottom, top, r, ~0, QueryTriggerInteraction.Ignore);
            foreach (var c in overlaps) if (!c.transform.IsChildOf(player.transform)) return false;
            return true;
        }

        public bool InFallZone(Vector3 p)
        {
            if (fallZones == null) return false;
            foreach (var z in fallZones) if (z != null && z.bounds.Contains(p)) return true;
            return false;
        }

        /// <summary>Forgets stored safe positions (used when the region router activates this region).</summary>
        public void ClearHistory() { head = 0; count = 0; nextSample = 0f; }

        /// <summary>Signed horizontal distance outside the boundary polygon (negative = inside).</summary>
        public float OutsideBy(Vector3 p)
        {
            int n = boundary.Length;
            if (n < 3) return float.NegativeInfinity;
            var q = new Vector2(p.x, p.z);
            bool inside = false;
            float nearest = float.PositiveInfinity;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 a = boundary[i], b = boundary[j];
                if ((a.y > q.y) != (b.y > q.y) && q.x < (b.x - a.x) * (q.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
                Vector2 ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                nearest = Mathf.Min(nearest, (a + ab * t - q).magnitude);
            }
            return inside ? -nearest : nearest;
        }
    }
}
