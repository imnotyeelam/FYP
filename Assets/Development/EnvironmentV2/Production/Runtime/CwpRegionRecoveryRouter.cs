using UnityEngine;

namespace Fyp.Development.EnvironmentV2.Production
{
    /// <summary>
    /// Keeps exactly one CwpFallRecovery active in the single production scene: the one whose boundary
    /// polygon contains (or is nearest to) the player. Runs before the recovery components each frame, so a
    /// teleport between regions never triggers the previous region's out-of-bounds recovery. A newly
    /// activated region starts with an empty safe-position history (its fallback spawn is the arrival point).
    /// Never touches progression.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class CwpRegionRecoveryRouter : MonoBehaviour
    {
        public CharacterController player;
        public CwpFallRecovery[] regions = new CwpFallRecovery[0];
        public CwpFallRecovery Active { get; private set; }

        void LateUpdate()
        {
            if (player == null || regions == null) return;
            Vector3 p = player.transform.position;
            CwpFallRecovery best = null; float bestOutside = float.PositiveInfinity;
            foreach (var r in regions)
            {
                if (r == null || r.boundary == null || r.boundary.Length < 3) continue;
                float o = r.OutsideBy(p);
                if (o < bestOutside) { bestOutside = o; best = r; }
            }
            if (best == null || best == Active) { EnsureOnly(Active); return; }
            Active = best;
            best.ClearHistory();
            EnsureOnly(best);
        }

        void EnsureOnly(CwpFallRecovery active)
        {
            foreach (var r in regions) if (r != null && r.enabled != (r == active)) r.enabled = r == active;
        }
    }
}
