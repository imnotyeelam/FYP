using System.Collections.Generic;
using Fyp.Development.Story;
using UnityEngine;

namespace Fyp.Development.Wayfinding
{
    /// <summary>
    /// Presentation only: a trail of warm-gold ground motes from the player's feet along the shortest walkable route
    /// (<see cref="TrailNavRegion"/> NavMesh) to the current objective. Reads StoryDirector (destination, region,
    /// objective-HUD visibility); never changes story, progression, input or the player.
    /// The route is recalculated only when the player has moved (at most every <see cref="refreshInterval"/>), while
    /// the trail's start is re-projected onto it every frame, so it stays attached to the player without flicker.
    /// Dots are anchored at fixed distances from the destination (they do not slide as the player walks); a lead dot
    /// sits 0.75 m ahead of the feet. Hidden whenever the objective HUD is hidden (dialogue, cinematics, challenges,
    /// simulations, modal panels), during free exploration, for locked destinations and on arrival.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class ObjectiveTrail : MonoBehaviour
    {
        public StoryDirector story;
        public Transform player;
        public TrailNavRegion[] regions;

        [Header("Look")]
        [Min(.5f)] public float spacing = 1.75f;
        [Min(2f)] public float visibleAhead = 22f;
        [Tooltip("Distance of the first (lead) dot ahead of the player's feet.")]
        [Min(.2f)] public float leadDistance = .75f;
        [Min(.05f)] public float dotSize = .34f;
        public float groundOffset = .14f;
        [Tooltip("Dot colour (LDR; the reused mote material adds the glow).")] public Color color = new Color(1f, .74f, .26f, .95f);
        [Tooltip("Brightness wave travelling along the trail towards the destination.")]
        [Min(0f)] public float flowSpeed = 3f;
        [Min(1f)] public float flowWavelength = 7f;
        [Range(0f, 1f)] public float flowStrength = .45f;
        [Min(.1f)] public float fadeSpeed = 2.5f;

        [Header("Routing")]
        [Min(.1f)] public float refreshInterval = .5f;
        [Tooltip("Recalculate only after the player has moved this far (or left the route).")]
        [Min(.1f)] public float moveThreshold = .75f;
        [Min(.5f)] public float offRouteDistance = 1.5f;

        const int MaxDots = 48;
        ParticleSystem system;
        readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[MaxDots];
        readonly List<Vector3> route = new List<Vector3>();
        readonly List<float> cumulative = new List<float>();
        readonly List<Vector3> anchorPos = new List<Vector3>();   // ground-snapped dot positions
        readonly List<float> anchorRemaining = new List<float>(); // their distance to the destination
        readonly RaycastHit[] groundHits = new RaycastHit[8];
        float total, nextRefresh, fade, playerAlong;
        Vector3 lastCalcFeet;
        bool routeValid;
        int shown;

        public bool RouteVisible => fade > .01f && routeValid;
        public int DotCount => shown;
        public string ActiveDestination { get; private set; }
        public float RouteLength => total;
        public Vector3 RouteEnd => route.Count > 0 ? route[route.Count - 1] : Vector3.zero;
        public Vector3 FirstDot { get; private set; }

        void Awake()
        {
            system = GetComponent<ParticleSystem>();
            var main = system.main;
            main.playOnAwake = false; main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = MaxDots;
            var emission = system.emission; emission.enabled = false;
            system.Clear(); system.Play();   // kept playing so SetParticles always renders
        }

        void Update()
        {
            bool wanted = WantedDestination(out string id, out TrailNavRegion region);
            if (!wanted) { routeValid = false; ActiveDestination = null; }
            else
            {
                Vector3 feet = player.position;
                bool changed = id != ActiveDestination;
                bool moved = (feet - lastCalcFeet).sqrMagnitude > moveThreshold * moveThreshold;
                bool offRoute = routeValid && DistanceToRoute(feet) > offRouteDistance;
                if (changed || ((moved || offRoute || !routeValid) && Time.unscaledTime >= nextRefresh))
                {
                    nextRefresh = Time.unscaledTime + refreshInterval;
                    lastCalcFeet = feet;
                    ActiveDestination = id;
                    routeValid = region.TryPath(id, feet, route);
                    if (routeValid) Rebuild(); else Clear();
                }
                if (routeValid) playerAlong = Project(feet);
            }
            fade = Mathf.MoveTowards(fade, wanted && routeValid ? 1f : 0f, Time.unscaledDeltaTime * fadeSpeed);
        }

        void LateUpdate() => Draw();

        bool WantedDestination(out string id, out TrailNavRegion region)
        {
            id = null; region = null;
            if (story == null || player == null || regions == null || !story.TrailVisible) return false;
            id = story.TrailDestination;
            if (string.IsNullOrEmpty(id)) return false;
            string name = story.TrailRegion;
            foreach (var r in regions)
                if (r != null && r.isActiveAndEnabled && r.regionId == name && r.HasDestination(id)) { region = r; return true; }
            return false;
        }

        void Clear() { route.Clear(); cumulative.Clear(); anchorPos.Clear(); anchorRemaining.Clear(); total = 0f; }

        /// <summary>Cumulative lengths plus anchored dots for the stretch the player can see before the next recalculation.</summary>
        void Rebuild()
        {
            cumulative.Clear(); anchorPos.Clear(); anchorRemaining.Clear();
            total = 0f; cumulative.Add(0f);
            for (int i = 1; i < route.Count; i++) { total += Vector3.Distance(route[i - 1], route[i]); cumulative.Add(total); }
            float reach = visibleAhead + 6f;   // covers walking ahead until the next recalculation
            for (float r = Mathf.Floor(total / spacing) * spacing; r >= spacing * .5f && anchorPos.Count < MaxDots - 1; r -= spacing)
            {
                float along = total - r;
                if (along > reach) break;
                anchorPos.Add(Ground(PointAt(along)) + Vector3.up * groundOffset);
                anchorRemaining.Add(r);
            }
        }

        Vector3 PointAt(float along)
        {
            along = Mathf.Clamp(along, 0f, total);
            for (int i = 1; i < route.Count; i++)
                if (along <= cumulative[i])
                {
                    float seg = cumulative[i] - cumulative[i - 1];
                    return Vector3.Lerp(route[i - 1], route[i], seg < 1e-4f ? 0f : (along - cumulative[i - 1]) / seg);
                }
            return route[route.Count - 1];
        }

        /// <summary>Distance along the route of the point closest to the player (XZ).</summary>
        float Project(Vector3 p)
        {
            float best = float.MaxValue, bestAlong = 0f;
            for (int i = 1; i < route.Count; i++)
            {
                Vector2 a = new Vector2(route[i - 1].x, route[i - 1].z), b = new Vector2(route[i].x, route[i].z), q = new Vector2(p.x, p.z);
                Vector2 ab = b - a; float len2 = ab.sqrMagnitude;
                float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(q - a, ab) / len2);
                float d = (a + ab * t - q).sqrMagnitude;
                if (d < best) { best = d; bestAlong = cumulative[i - 1] + t * (cumulative[i] - cumulative[i - 1]); }
            }
            return bestAlong;
        }

        float DistanceToRoute(Vector3 p)
        {
            Vector3 c = PointAt(Project(p));
            return new Vector2(c.x - p.x, c.z - p.z).magnitude;
        }

        Vector3 Ground(Vector3 p)
        {
            int count = Physics.RaycastNonAlloc(p + Vector3.up * 2.5f, Vector3.down, groundHits, 6f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                if (player != null && groundHits[i].collider.transform.IsChildOf(player)) continue;
                if (groundHits[i].point.y > best) best = groundHits[i].point.y;
            }
            if (!float.IsNegativeInfinity(best)) p.y = best;
            return p;
        }

        void Draw()
        {
            if (system == null) return;
            shown = 0;
            if (fade > .001f && route.Count >= 2)
            {
                float t = Time.unscaledTime;
                float remainingNow = total - playerAlong;
                // Lead dot: follows the player's feet along the route.
                if (remainingNow > leadDistance + .25f)
                {
                    FirstDot = Ground(PointAt(playerAlong + leadDistance)) + Vector3.up * groundOffset;
                    Emit(FirstDot, remainingNow - leadDistance, 1f, t);
                }
                for (int i = 0; i < anchorPos.Count && shown < MaxDots; i++)
                {
                    float along = remainingNow - anchorRemaining[i];   // distance ahead of the player
                    if (along < leadDistance + .6f || along > visibleAhead) continue;
                    // Soft ends: fade in just beyond the lead dot, fade out over the last 5 m of the window.
                    float edge = Mathf.Clamp01((along - (leadDistance + .6f)) / .9f) * Mathf.Clamp01((visibleAhead - along) / 5f);
                    Emit(anchorPos[i], anchorRemaining[i], edge, t);
                }
            }
            system.SetParticles(particles, shown);
        }

        void Emit(Vector3 pos, float remaining, float edge, float t)
        {
            // Phase uses distance to the destination: the bright crest travels towards it.
            float phase = Mathf.Repeat((remaining + t * flowSpeed) / flowWavelength, 1f);
            float wave = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(phase * Mathf.PI * 2f)), 6f);
            Color c = color * (1f - flowStrength + flowStrength * (.55f + wave));
            c.a = color.a * fade * edge;
            var p = particles[shown++];
            p.position = pos;
            p.startColor = c;
            p.startSize = dotSize * (1f + .18f * wave);
            p.startLifetime = 10f; p.remainingLifetime = 10f;
            p.velocity = Vector3.zero;
            particles[shown - 1] = p;
        }

        void OnDisable() { fade = 0f; shown = 0; if (system != null) system.Clear(); }
    }
}
