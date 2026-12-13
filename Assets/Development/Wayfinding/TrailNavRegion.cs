using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Fyp.Development.Wayfinding
{
    /// <summary>Optional lock on a trail destination (e.g. the sealed Ruin III stone). Read-only.</summary>
    public interface ITrailGate { bool TrailGateOpen { get; } }

    /// <summary>
    /// One region's walkable area for the objective trail: a small pre-built NavMesh covering only this region
    /// (built in the Editor from the existing colliders by Tools/FYP/Wayfinding, stored as an asset), plus the named
    /// destinations. The NavMesh is loaded only while this component is enabled and is used for trail queries only;
    /// nothing moves the player. Another region = another TrailNavRegion with its own regionId, asset and destinations.
    /// </summary>
    public sealed class TrailNavRegion : MonoBehaviour
    {
        [Serializable]
        public struct Destination
        {
            public string id;                 // StoryDirector.TrailDestination key
            public Transform point;           // ground point within interaction range of the target
            [Min(.5f)] public float arriveRadius;
            [Tooltip("Optional ITrailGate; while closed this destination is never offered.")]
            public MonoBehaviour gate;
        }

        public string regionId = "Hub";
        public NavMeshData navMesh;
        public Destination[] destinations = Array.Empty<Destination>();
        [Min(.5f)] public float playerSampleRadius = 2.5f;
        [Min(.5f)] public float targetSampleRadius = 3f;

        NavMeshDataInstance instance;
        NavMeshPath path;

        void OnEnable() { if (navMesh != null) instance = NavMesh.AddNavMeshData(navMesh); }
        void OnDisable() { if (instance.valid) instance.Remove(); }

        public bool HasDestination(string id) => Find(id) >= 0;

        int Find(string id)
        {
            for (int i = 0; i < destinations.Length; i++) if (destinations[i].id == id) return i;
            return -1;
        }

        public static bool GateOpen(Destination d) => !(d.gate is ITrailGate g) || g.TrailGateOpen;

        /// <summary>
        /// Shortest walkable route (NavMesh corners) from the player's feet to the destination, or false when the
        /// destination is locked, already reached, or not reachable from where the player stands.
        /// </summary>
        public bool TryPath(string id, Vector3 feet, List<Vector3> corners)
        {
            corners.Clear();
            int i = Find(id);
            if (i < 0 || !instance.valid || destinations[i].point == null || !GateOpen(destinations[i])) return false;
            Vector3 target = destinations[i].point.position;
            Vector2 flat = new Vector2(target.x - feet.x, target.z - feet.z);
            if (flat.magnitude <= destinations[i].arriveRadius) return false;
            if (!NavMesh.SamplePosition(feet, out var from, playerSampleRadius, NavMesh.AllAreas)) return false;
            if (!NavMesh.SamplePosition(target, out var to, targetSampleRadius, NavMesh.AllAreas)) return false;
            if (path == null) path = new NavMeshPath();
            if (!NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            corners.AddRange(path.corners);
            if (corners.Count == 0) return false;
            corners[0] = new Vector3(feet.x, corners[0].y, feet.z);   // start exactly at the player
            return corners.Count >= 2;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, .75f, .25f);
            foreach (var d in destinations) if (d.point != null) Gizmos.DrawWireSphere(d.point.position, d.arriveRadius);
        }
    }
}
