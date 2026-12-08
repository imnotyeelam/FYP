using UnityEngine;
using UnityEngine.InputSystem;

namespace Fyp.Development.EnvironmentV2.Production
{
    /// <summary>
    /// Scene-local third-person camera for CozyWoodland_Production.unity (P5).
    ///
    /// Same controls, defaults and framing as the production CameraFollow (which is left unchanged and
    /// only disabled on this scene's camera): mouse look while the cursor is locked, pivot = target +
    /// height, orbit at distance with pitch/yaw. Added:
    ///  - SphereCast obstruction from the pivot: the camera moves in immediately when blocked and
    ///    returns smoothly when the view clears;
    ///  - a ground-clearance check so the near plane never goes under terrain;
    ///  - light vertical smoothing of the pivot (step snaps) without horizontal lag;
    ///  - SnapToTarget()/ResetBehindTarget() for teleports and fall recovery (large target jumps snap
    ///    automatically).
    ///
    /// Coexistence: another camera system (cinematic, recursion simulation) can disable this component
    /// while it drives the camera; when re-enabled it snaps to the target with no blend from a stale pose.
    /// The camera ignores the target's own colliders, triggers, colliders listed in ignoredColliders and
    /// colliders smaller than minObstacleSize (decorative props).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CwpThirdPersonCamera : MonoBehaviour
    {
        [Header("Target and controls (CameraFollow defaults)")]
        public Transform target;
        public float distance = 6f;
        public float height = 1.5f;
        public float sensitivity = 0.15f;
        public float minPitch = -20f;
        public float maxPitch = 65f;
        [Tooltip("Pitch used by ResetBehindTarget and on first start (CameraFollow starts at 20).")]
        public float defaultPitch = 20f;

        [Header("Obstruction")]
        [Tooltip("Radius of the probe sphere (covers the near plane: near 0.1 at 60 degrees FOV needs about 0.13).")]
        public float probeRadius = 0.25f;
        [Tooltip("Preferred closest distance when obstructed; the camera still comes closer rather than enter an obstacle.")]
        public float minDistance = 0.4f;
        [Tooltip("Gap kept between the camera and an obstacle surface.")]
        public float surfacePadding = 0.1f;
        [Tooltip("Minimum height of the camera above the ground directly below it.")]
        public float groundClearance = 0.35f;
        [Tooltip("Time to ease back out once the obstruction clears (moving in is immediate).")]
        public float recoverTime = 0.25f;
        [Tooltip("Colliders whose largest bounds dimension is below this are treated as decoration.")]
        public float minObstacleSize = 0.5f;
        public LayerMask obstructionMask = ~(1 << 2); // everything except Ignore Raycast
        [Tooltip("Invisible gameplay blockers the camera may pass through (for example water blockers).")]
        public Collider[] ignoredColliders = new Collider[0];

        [Header("Vertical smoothing")]
        [Tooltip("Smoothing of the pivot height only (stairs, step offsets). Horizontal follow is immediate.")]
        public float verticalSmoothTime = 0.08f;
        [Tooltip("The smoothed pivot never trails the real pivot by more than this (metres).")]
        public float maxVerticalLag = 0.5f;
        [Tooltip("A target jump larger than this in one frame (teleport, recovery) snaps the camera.")]
        public float snapDistance = 4f;

        float yaw, pitch;
        float currentDistance, distanceVelocity;
        float pivotY, pivotYVelocity;
        bool snapPending = true, orientationSet;
        Vector3 lastTargetPosition;
        readonly RaycastHit[] hits = new RaycastHit[32];

        public float Yaw => yaw;
        public float Pitch => pitch;
        public float CurrentDistance => currentDistance;
        /// <summary>True when the last frame's view was shortened by an obstacle or the ground.</summary>
        public bool Obstructed { get; private set; }

        void Start()
        {
            if (!orientationSet) { yaw = transform.eulerAngles.y; pitch = defaultPitch; orientationSet = true; }
        }

        void OnEnable() { snapPending = true; }

        /// <summary>Re-frames instantly at the current yaw/pitch (no smoothing). Call after a teleport.</summary>
        public void SnapToTarget() { snapPending = true; if (isActiveAndEnabled) Apply(0f, true); }

        /// <summary>Places the camera behind the target at the default pitch, instantly.</summary>
        public void ResetBehindTarget()
        {
            if (target != null) SetOrientation(target.eulerAngles.y, defaultPitch);
            SnapToTarget();
        }

        public void SetOrientation(float newYaw, float newPitch)
        {
            yaw = newYaw;
            pitch = Mathf.Clamp(newPitch, minPitch, maxPitch);
            orientationSet = true;
        }

        // Scripted sequences (Magic Leap simulation) lock the view: same follow and collision, no manual rotation.
        bool viewLocked;
        float lockedYawBefore, lockedPitchBefore, lockedDistanceBefore;
        public bool ViewLocked => viewLocked;

        /// <summary>Locks yaw/pitch (and distance when z &gt; 0) and ignores mouse input until UnlockView. x = yaw, y = pitch, z = distance.</summary>
        public void LockView(Vector3 yawPitchDistance)
        {
            if (!viewLocked) { lockedYawBefore = yaw; lockedPitchBefore = pitch; lockedDistanceBefore = distance; }
            viewLocked = true;
            if (yawPitchDistance.z > 0f) distance = yawPitchDistance.z;
            SetOrientation(yawPitchDistance.x, yawPitchDistance.y);
            SnapToTarget();
        }

        /// <summary>Restores the orientation and distance saved by LockView and re-enables mouse control.</summary>
        public void UnlockView()
        {
            if (!viewLocked) return;
            viewLocked = false;
            distance = lockedDistanceBefore;
            SetOrientation(lockedYawBefore, lockedPitchBefore);
            snapPending = true;
        }

        void LateUpdate()
        {
            if (target == null) return;
            if (!viewLocked && Cursor.lockState == CursorLockMode.Locked && Mouse.current != null)
            {
                Vector2 delta = Mouse.current.delta.ReadValue();
                yaw += delta.x * sensitivity;
                pitch = Mathf.Clamp(pitch - delta.y * sensitivity, minPitch, maxPitch);
            }
            bool jumped = (target.position - lastTargetPosition).sqrMagnitude > snapDistance * snapDistance;
            Apply(Time.deltaTime, snapPending || jumped);
        }

        void Apply(float dt, bool snap)
        {
            if (target == null) return;
            if (!orientationSet) { yaw = transform.eulerAngles.y; pitch = defaultPitch; orientationSet = true; }
            Vector3 tp = target.position;
            lastTargetPosition = tp;
            float desiredPivotY = tp.y + height;

            if (snap || dt <= 0f) { pivotY = desiredPivotY; pivotYVelocity = 0f; }
            else
            {
                pivotY = Mathf.SmoothDamp(pivotY, desiredPivotY, ref pivotYVelocity, verticalSmoothTime, Mathf.Infinity, dt);
                pivotY = Mathf.Clamp(pivotY, desiredPivotY - maxVerticalLag, desiredPivotY + maxVerticalLag);
            }
            Vector3 pivot = new Vector3(tp.x, pivotY, tp.z);
            Vector3 dir = Quaternion.Euler(pitch, yaw, 0f) * Vector3.back;

            float allowed = AllowedDistance(pivot, dir, distance);
            if (snap || dt <= 0f || allowed <= currentDistance) { currentDistance = allowed; distanceVelocity = 0f; }
            else currentDistance = Mathf.SmoothDamp(currentDistance, allowed, ref distanceVelocity, recoverTime, Mathf.Infinity, dt);

            Vector3 position = pivot + dir * currentDistance;
            bool lifted = KeepAboveGround(ref position);
            Obstructed = allowed < distance - 0.01f || lifted;

            transform.position = position;
            transform.LookAt(pivot);
            snapPending = false;
        }

        /// <summary>Settled (unsmoothed) camera position for a target position and orientation. For validation tools.</summary>
        public Vector3 EvaluatePose(Vector3 targetPosition, float atYaw, float atPitch, out bool obstructed)
        {
            Vector3 pivot = targetPosition + Vector3.up * height;
            Vector3 dir = Quaternion.Euler(Mathf.Clamp(atPitch, minPitch, maxPitch), atYaw, 0f) * Vector3.back;
            float allowed = AllowedDistance(pivot, dir, distance);
            Vector3 position = pivot + dir * allowed;
            bool lifted = KeepAboveGround(ref position);
            obstructed = allowed < distance - 0.01f || lifted;
            return position;
        }

        /// <summary>True when this camera treats the collider as an obstacle (see class summary).</summary>
        public bool IsObstacle(Collider c) => Blocks(c);

        /// <summary>Distance the camera can sit from the pivot along dir before touching an obstacle.</summary>
        public float AllowedDistance(Vector3 pivot, Vector3 dir, float desired)
        {
            // If the full probe already overlaps an obstacle at the pivot (player pressed into a rail or pier), the
            // cast has no direction information for it; repeat with a thin probe instead of ignoring the obstacle.
            float nearest = Probe(pivot, dir, desired, probeRadius, out bool overlapped);
            if (overlapped) nearest = Mathf.Min(nearest, Probe(pivot, dir, desired, ThinProbeRadius, out _));
            // Never pushed past an obstacle: if the player is pressed against a trunk/wall the camera comes all
            // the way in rather than clipping through it. minDistance only applies when there is room for it.
            float free = nearest - surfacePadding;
            return Mathf.Clamp(free, Mathf.Min(minDistance, Mathf.Max(free, 0.05f)), desired);
        }

        const float ThinProbeRadius = 0.08f;

        /// <summary>Distance (sphere centre from pivot) at which a probe of this radius first touches an obstacle.</summary>
        float Probe(Vector3 pivot, Vector3 dir, float desired, float radius, out bool overlapped)
        {
            overlapped = false;
            int count = Physics.SphereCastNonAlloc(pivot, radius, dir, hits, desired + surfacePadding,
                obstructionMask, QueryTriggerInteraction.Ignore);
            float nearest = desired + surfacePadding;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (!Blocks(h.collider)) continue;
                if (h.distance <= 0f && h.point == Vector3.zero) { overlapped = true; continue; } // starts inside: no direction
                if (h.distance < nearest) nearest = h.distance;
            }
            // Single-sided mesh colliders (bridge deck/rails, P1 proxies) are invisible to queries from their back
            // side. Cast back from the candidate camera position towards the pivot as well: the obstacle closest to
            // the pivot found that way also limits the distance.
            float reach = nearest;
            if (reach > 0.05f)
            {
                Vector3 from = pivot + dir * reach;
                int back = Physics.SphereCastNonAlloc(from, radius, -dir, hits, reach,
                    obstructionMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < back; i++)
                {
                    var h = hits[i];
                    if (h.distance <= 0f && h.point == Vector3.zero) continue;
                    if (!Blocks(h.collider)) continue;
                    // sphere centre is one radius beyond the surface here; an outward cast would stop one radius short
                    float fromPivot = reach - h.distance - 2f * radius;
                    // Only the far face of this obstacle is visible, so its thickness is unknown. When the pivot is
                    // outside the collider's bounds, stop where the line enters those bounds instead.
                    Bounds b = h.collider.bounds;
                    b.Expand(2f * radius);
                    if (!b.Contains(pivot) && b.IntersectRay(new Ray(pivot, dir), out float enter))
                        fromPivot = Mathf.Min(fromPivot, enter);
                    if (fromPivot < nearest) nearest = Mathf.Max(0f, fromPivot);
                }
            }
            return nearest;
        }

        bool KeepAboveGround(ref Vector3 position)
        {
            const float above = 1.0f;
            int count = Physics.RaycastNonAlloc(position + Vector3.up * above, Vector3.down, hits, above + groundClearance + 2f,
                obstructionMask, QueryTriggerInteraction.Ignore);
            float ground = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (!Blocks(h.collider) || h.point.y > position.y + 0.001f) continue; // ignore overhangs above the camera
                if (h.point.y > ground) ground = h.point.y;
            }
            if (float.IsNegativeInfinity(ground) || position.y >= ground + groundClearance) return false;
            position.y = ground + groundClearance;
            return true;
        }

        bool Blocks(Collider c)
        {
            if (c == null || c.isTrigger) return false;
            if (target != null && c.transform.IsChildOf(target)) return false;
            for (int i = 0; i < ignoredColliders.Length; i++) if (ignoredColliders[i] == c) return false;
            if (!(c is TerrainCollider))
            {
                Vector3 s = c.bounds.size;
                if (Mathf.Max(s.x, Mathf.Max(s.y, s.z)) < minObstacleSize) return false;
            }
            return true;
        }
    }
}
