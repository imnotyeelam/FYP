using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = Fyp.Development.EnvironmentV2.Production.CozyWoodlandProductionBuilder;

namespace Fyp.Development.EnvironmentV2.Production
{
    /// <summary>
    /// P5 follow-up: two targeted collision gaps in the P1 water blockers (measured 7 Dec 2026).
    ///
    /// Bridge: the bank blocker lines stop about 10 m short of the bridge on both banks, so the dry low bank
    /// beside/under the bridge is reachable and the one-sided bridge rails can be entered from outside. Fix:
    /// invisible side walls along the outside of the rails (full bridge length, stream bed to rail top) plus
    /// four bank closures joining the existing blocker ends to those walls. Deck and approaches untouched.
    ///
    /// Pond: no blocker along the plunge pool's west edge (waterfall foot) between the south blocker end
    /// (-46.7,-8.7) and the north one (-45.6,0.3). Fix: a box chain on the measured water edge, with tops set
    /// from the steep bank beside each box.
    ///
    /// Spring pool: the 0.5 m deep pool on the waterfall hill has no blocker; a closed ring 0.45 m outside its rim.
        ///
        /// Only Collision/P5_Bridge_Blockers and Collision/P5_Stream_Blockers are created (rebuilt if present); the
        /// invisible water-edge boxes are added to the camera's ignoredColliders.
    /// </summary>
    public static partial class CozyWoodlandP5Tools
    {
        // Ends of the existing P1_COL_Water_Blockers bank lines near the bridge (from its vertices).
        static readonly Vector2 SouthBankWestEnd = new Vector2(1.4f, 27.8f), SouthBankEastEnd = new Vector2(11.9f, 32.6f);
        static readonly Vector2 NorthBankWestEnd = new Vector2(-1.4f, 33.1f), NorthBankEastEnd = new Vector2(9.9f, 38.5f);
        // Plunge pool west edge (waterfall foot): 0.5-0.8 m on the dry side of the measured water edge
        // (first point >0.15 m deep, 0.5 m z steps), joining the two existing blocker ends. The first five points
        // retrace the existing blocker from (-42.2,-12.9): there its 0.8 m top is only 0.4-0.57 m above the bank
        // and the controller steps over it.
        static readonly Vector2[] PoolWestEdge =
        {
            new Vector2(-42.2f, -12.9f), new Vector2(-43.2f, -12.2f), new Vector2(-44.1f, -11.4f), new Vector2(-45.0f, -10.6f),
            new Vector2(-45.9f, -9.7f), new Vector2(-46.7f, -8.7f), new Vector2(-47.5f, -7.0f), new Vector2(-48.0f, -5.5f),
            new Vector2(-48.0f, -2.0f), new Vector2(-47.0f, -1.5f), new Vector2(-46.0f, -0.5f), new Vector2(-45.6f, 0.3f),
        };
        // Spring pool on the waterfall hill (P3_Water_SpringPool, surface 4.99, bed 4.5): its 9 rim vertices.
        static readonly Vector2[] SpringPoolRim =
        {
            new Vector2(-57.5f, -5.3f), new Vector2(-56.8f, -5.8f), new Vector2(-56.1f, -5.5f), new Vector2(-55.6f, -4.9f),
            new Vector2(-55.6f, -4.1f), new Vector2(-56.1f, -3.3f), new Vector2(-56.8f, -3.2f), new Vector2(-57.4f, -3.7f),
            new Vector2(-57.5f, -4.5f),
        };
        const float SpringRingOffset = 0.45f;
        const int RailSegments = 4;

        struct Rail { public float z0, z1, xa, slope; public float X(float z) => xa + (z - z0) * slope; }

        /// <summary>Least-squares x(z) line through the rail's vertices on one side of the deck.</summary>
        static Rail RailLine(Vector3[] verts, float side)
        {
            var v = verts.Where(p => (p.x < 5f) == (side < 0f)).ToArray();
            float mz = v.Average(p => p.z), mx = v.Average(p => p.x);
            float sxz = v.Sum(p => (p.z - mz) * (p.x - mx)), szz = v.Sum(p => (p.z - mz) * (p.z - mz));
            float slope = szz > 1e-4f ? sxz / szz : 0f;
            // outermost vertices: the rail plane is the outer face
            float off = side < 0f ? v.Min(p => p.x - (mx + (p.z - mz) * slope)) : v.Max(p => p.x - (mx + (p.z - mz) * slope));
            float z0 = v.Min(p => p.z), z1 = v.Max(p => p.z);
            return new Rail { z0 = z0, z1 = z1, slope = slope, xa = mx + (z0 - mz) * slope + off };
        }

        /// <summary>Point on the bank line (from 'from' towards 'to') just outside the rail box, so the closure's
        /// end overlap reaches the rail box but never the deck.</summary>
        static Vector2 MeetRail(Vector2 from, Vector2 to, Rail rail, float side)
        {
            float t0 = 0f, t1 = 1f;
            System.Func<float, float> f = t => { var q = Vector2.Lerp(from, to, t); return (rail.X(q.y) - q.x) * side; }; // >0 = deck side
            for (int i = 0; i < 40; i++) { float tm = (t0 + t1) * 0.5f; if (f(tm) > 0f) t1 = tm; else t0 = tm; }
            var hit = Vector2.Lerp(from, to, t0);
            return hit - (to - from).normalized * (ChainOverlap + 0.12f);
        }
        const float RailThickness = 0.3f, BankThickness = 0.5f, ChainOverlap = 0.3f, BedDepth = -2.5f;

        [MenuItem("Tools/FYP/Cozy Woodland P5/Apply Collision Gap Fixes (bridge + pond)")]
        static void ApplyGapMenu() => Debug.Log(ApplyCollisionGapFixes());

        public static string ApplyCollisionGapFixes()
        {
            RequireScene();
            var sb = new StringBuilder();
            var col = Root.Find("Collision");

            // ---- bridge
            var bridge = Recreate(col, "P5_Bridge_Blockers");
            var railCol = (MeshCollider)GameObject.Find("P1_COL_Bridge_Rails").GetComponent<Collider>();
            var railVerts = railCol.sharedMesh.vertices.Select(v => railCol.transform.TransformPoint(v)).ToArray();
            int rs = 0;
            foreach (var side in new[] { -1f, 1f }) // -1 west rail, +1 east rail
            {
                var line = RailLine(railVerts, side);
                for (int i = 0; i < RailSegments; i++)
                {
                    float za = Mathf.Lerp(line.z0, line.z1, i / (float)RailSegments), zb = Mathf.Lerp(line.z0, line.z1, (i + 1) / (float)RailSegments);
                    var pa = new Vector2(line.X(za), za); var pb = new Vector2(line.X(zb), zb);
                    float top = railVerts.Where(v => (v.x < 5f) == (side < 0f) && v.z >= za - 0.4f && v.z <= zb + 0.4f).Max(v => v.y) + 0.05f;
                    Vector2 along = (pb - pa).normalized, outward = new Vector2(along.y, -along.x) * (side < 0f ? 1f : -1f);
                    if (outward.x * side < 0f) outward = -outward;
                    Vector2 mid = (pa + pb) * 0.5f + outward * (RailThickness * 0.5f);
                    Box(bridge, $"P5_COL_Bridge_Rail_{(side < 0f ? "W" : "E")}_{i:00}", new Vector3(mid.x, (top + BedDepth) * 0.5f, mid.y),
                        Quaternion.LookRotation(new Vector3(along.x, 0, along.y), Vector3.up),
                        new Vector3(RailThickness, top - BedDepth, (pb - pa).magnitude + 0.15f));
                    rs++;
                }
            }
            var west = RailLine(railVerts, -1f); var east = RailLine(railVerts, 1f);
            int n = 0;
            n += Chain(bridge, "P5_COL_Bridge_Bank_SW", new[] { SouthBankWestEnd, MeetRail(SouthBankWestEnd, SouthBankEastEnd, west, -1f) });
            n += Chain(bridge, "P5_COL_Bridge_Bank_SE", new[] { MeetRail(SouthBankEastEnd, SouthBankWestEnd, east, 1f), SouthBankEastEnd });
            n += Chain(bridge, "P5_COL_Bridge_Bank_NW", new[] { NorthBankWestEnd, MeetRail(NorthBankWestEnd, NorthBankEastEnd, west, -1f) });
            n += Chain(bridge, "P5_COL_Bridge_Bank_NE", new[] { MeetRail(NorthBankEastEnd, NorthBankWestEnd, east, 1f), NorthBankEastEnd });
            sb.AppendLine($"bridge: rail boxes {rs} (west x={west.X(west.z0):F2}..{west.X(west.z1):F2}, east x={east.X(east.z0):F2}..{east.X(east.z1):F2}, z {west.z0:F1}..{west.z1:F1}, bottom {BedDepth}); bank closures {n} boxes");

            // ---- pond west edge
            var stream = Recreate(col, "P5_Stream_Blockers");
            int m = Chain(stream, "P5_COL_Pond_WestEdge", PoolWestEdge);
            sb.AppendLine($"pond: west-edge chain {m} boxes along {PoolWestEdge.Length} measured points");
            Vector2 centre = SpringPoolRim.Aggregate(Vector2.zero, (acc, q) => acc + q) / SpringPoolRim.Length;
            var ring = SpringPoolRim.Select(q => q + (q - centre).normalized * SpringRingOffset).ToList();
            ring.Add(ring[0]);
            int sp = Chain(stream, "P5_COL_SpringPool_Rim", ring.ToArray());
            sb.AppendLine($"spring pool: closed ring {sp} boxes, {SpringRingOffset} m outside the rim");

            // Invisible water-edge boxes: the camera may pass over them (as with P1_COL_Water_Blockers).
            // The bridge side walls stay camera obstacles: they coincide with the visible rails.
            var cam = Object.FindFirstObjectByType<CwpThirdPersonCamera>();
            if (cam != null)
            {
                Undo.RecordObject(cam, "P5 gap fix camera ignore list");
                var keep = cam.ignoredColliders.Where(c => c != null && !c.name.StartsWith("P5_COL_Bridge_Bank") && !c.name.StartsWith("P5_COL_Pond") && !c.name.StartsWith("P5_COL_SpringPool"));
                var add = bridge.GetComponentsInChildren<Collider>().Where(c => c.name.StartsWith("P5_COL_Bridge_Bank"))
                    .Concat(stream.GetComponentsInChildren<Collider>());
                cam.ignoredColliders = keep.Concat(add).ToArray();
                EditorUtility.SetDirty(cam);
                sb.AppendLine($"camera ignoredColliders: {cam.ignoredColliders.Length} ({string.Join(", ", cam.ignoredColliders.Take(3).Select(c => c.name))}, ...)");
            }

            var scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            sb.AppendLine("scene saved: " + EditorSceneManager.SaveScene(scene));
            return sb.ToString();
        }

        static Transform Recreate(Transform parent, string name)
        {
            var old = parent.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "P5 gap fix");
            go.transform.SetParent(parent, false);
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go.transform;
        }

        static void Box(Transform parent, string name, Vector3 centre, Quaternion rotation, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(centre, rotation);
            go.AddComponent<BoxCollider>().size = size;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>Boxes along a polyline; top = highest ground within 1.5 m either side + 1.1 m, bottom well below the bed.</summary>
        static int Chain(Transform parent, string name, Vector2[] pts)
        {
            int count = 0;
            for (int i = 0; i + 1 < pts.Length; i++)
            {
                Vector2 a = pts[i], b = pts[i + 1], along = (b - a).normalized, side = new Vector2(-along.y, along.x);
                float hi = float.MinValue, lo = float.MaxValue;
                for (int k = 0; k <= 4; k++)
                    foreach (float s in new[] { -1.5f, 0f, 1.5f })
                    {
                        Vector2 q = Vector2.Lerp(a, b, k / 4f) + side * s;
                        if (GroundAt(new Vector3(q.x, 0, q.y), out var g)) { hi = Mathf.Max(hi, g.point.y); lo = Mathf.Min(lo, g.point.y); }
                    }
                if (hi == float.MinValue) { hi = 0f; lo = 0f; }
                float yTop = hi + 1.1f, yBot = Mathf.Min(lo - 2f, BedDepth);
                Vector2 mid = (a + b) * 0.5f;
                Box(parent, $"{name}_{i:00}", new Vector3(mid.x, (yTop + yBot) * 0.5f, mid.y),
                    Quaternion.LookRotation(new Vector3(along.x, 0, along.y), Vector3.up),
                    new Vector3(BankThickness, yTop - yBot, (b - a).magnitude + 2f * ChainOverlap));
                count++;
            }
            return count;
        }

        // ------------------------------------------------------------------ targeted validation

        [MenuItem("Tools/FYP/Cozy Woodland P5/Validate Collision Gap Fixes")]
        static void ValidateGapMenu() => Debug.Log(ValidateCollisionGapFixes());

        public static string ValidateCollisionGapFixes()
        {
            RequireScene();
            Physics.SyncTransforms();
            var R = new StringBuilder();
            R.AppendLine("CozyWoodland P5 collision-gap validation (Edit Mode simulation; not a Play Mode test) " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            Preservation(R);

            var groups = new[] { Root.Find("Collision/P5_Bridge_Blockers"), Root.Find("Collision/P5_Stream_Blockers") }.Where(g => g != null).ToArray();
            var water = new WaterProbe();
            try
            {
                foreach (bool withFix in new[] { false, true })
                {
                    if (!withFix && groups.Length == 0) continue;
                    foreach (var g in groups) g.gameObject.SetActive(withFix); // temporary, restored below
                    Physics.SyncTransforms();
                    string tag = withFix ? "AFTER fix" : "BEFORE fix (P5 gap boxes temporarily inactive)";
                    var bridge = Reach(R, "bridge " + tag, -6f, 14f, 20f, 46f,
                        new[] { new Vector2(5f, 23f), new Vector2(5f, 43f), new Vector2(-5f, 22f), new Vector2(13f, 44f) },
                        p => water.Under(p) ? "water" : UnderDeck(p) ? "under-deck" : null, true);
                    var pond = Reach(R, "pond+waterfall " + tag, -64f, -34f, -18f, 8f,
                        new[] { new Vector2(-50f, 6f), new Vector2(-50f, -14f), new Vector2(-60f, 2f), new Vector2(-60f, -10f) },
                        p => !water.Under(p) ? null : (p.x > -37.5f && p.z < -12f) ? "rill-cascade(out of scope)" : p.y > 3f ? "spring-pool" : "plunge/pond", false);
                    RailHold(R, tag);
                    if (withFix) CameraOver(R, bridge);
                }
            }
            finally
            {
                foreach (var g in groups) g.gameObject.SetActive(true);
                Physics.SyncTransforms();
                water.Dispose();
            }

            R.AppendLine("[bridge-cross] north->south: " + Walk(new List<Vector3> { new Vector3(5f, 0, 24.5f), new Vector3(5f, 0, 41.5f) }));
            R.AppendLine("[bridge-cross] south->north: " + Walk(new List<Vector3> { new Vector3(5f, 0, 41.5f), new Vector3(5f, 0, 24.5f) }));
            R.AppendLine("[bridge-cross] along the west rail (x+0.6): " + Walk(new List<Vector3> { new Vector3(3.6f, 0, 26f), new Vector3(3.65f, 0, 29f), new Vector3(4.25f, 0, 38f), new Vector3(4.3f, 0, 40.5f) }));
            R.AppendLine("[bridge-cross] along the east rail (x-0.6): " + Walk(new List<Vector3> { new Vector3(5.8f, 0, 26f), new Vector3(5.8f, 0, 29f), new Vector3(6.4f, 0, 38f), new Vector3(6.5f, 0, 40.5f) }));
            RoutesSubset(R, "Spawn->Bridge->Plaza->Dais", "Dais->Tidewell");
            R.AppendLine("scene dirty after validation: " + SceneManager.GetActiveScene().isDirty);
            File.WriteAllText(OutDir + "/_p5_gapfix_validation_results.txt", R.ToString());
            return R.ToString();
        }

        static Collider Deck => GameObject.Find("P1_COL_Bridge_Deck").GetComponent<Collider>();

        static bool OnDeck(Vector3 feet) =>
            Physics.RaycastAll(feet + Vector3.up * 0.3f, Vector3.down, 0.6f, ~0, QueryTriggerInteraction.Ignore).Any(h => h.collider == Deck);

        /// <summary>Below the deck (the deck surface is more than 0.3 m above these feet).</summary>
        static bool UnderDeck(Vector3 feet) =>
            Deck.Raycast(new Ray(new Vector3(feet.x, 5f, feet.z), Vector3.down), out var h, 10f) && h.point.y > feet.y + 0.3f;

        sealed class WaterProbe : System.IDisposable
        {
            readonly List<GameObject> temps = new List<GameObject>();
            readonly HashSet<Collider> cols = new HashSet<Collider>();
            public WaterProbe()
            {
                foreach (var mr in Root.Find("Environment").GetComponentsInChildren<MeshRenderer>())
                {
                    string n = mr.name;
                    if (n.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) < 0 || n.Contains("Foam") || n.Contains("Ripple") || n.Contains("Fall")) continue;
                    var mf = mr.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                    var go = new GameObject("_P5_tmp_water") { hideFlags = HideFlags.HideAndDontSave };
                    go.transform.SetPositionAndRotation(mr.transform.position, mr.transform.rotation); go.transform.localScale = mr.transform.lossyScale;
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; cols.Add(mc);
                    go.SetActive(false); temps.Add(go);
                }
            }
            /// <summary>True if a water surface lies more than 0.15 m above these feet (temporary colliders exist only during the query).</summary>
            public bool Under(Vector3 feet)
            {
                foreach (var t in temps) t.SetActive(true);
                Physics.SyncTransforms();
                bool r = Physics.RaycastAll(feet + Vector3.up * 20f, Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore).Any(h => cols.Contains(h.collider) && h.point.y > feet.y + 0.15f);
                foreach (var t in temps) t.SetActive(false);
                Physics.SyncTransforms();
                return r;
            }
            public void Dispose() { foreach (var t in temps) Object.DestroyImmediate(t); Physics.SyncTransforms(); }
        }

        /// <summary>
        /// Reachability flood fill on a 1 m grid: a CharacterController with the player's settings walks from each
        /// reached cell to its 8 neighbours at running pace (0.117 m per step, gravity 0.1). Starts only from the given
        /// dry approach points, so cells count only if the player can really get there. Unsafe cells are counted and
        /// not expanded. Returns the reached safe feet positions.
        /// </summary>
        static List<Vector3> Reach(StringBuilder R, string label, float x0, float x1, float z0, float z1, Vector2[] seeds,
            System.Func<Vector3, string> unsafeKind, bool checkRails)
        {
            var proto = ProtoController();
            var rails = GameObject.Find("P1_COL_Bridge_Rails").GetComponent<Collider>();
            int nx = Mathf.RoundToInt(x1 - x0) + 1, nz = Mathf.RoundToInt(z1 - z0) + 1;
            var reached = new Dictionary<int, Vector3>();
            var queue = new Queue<int>();
            var safe = new List<Vector3>();
            var kinds = new SortedDictionary<string, int>(); var where = new List<string>();
            int railHits = 0, seedsUsed = 0; var railWhere = new List<string>();
            var cc = NewWalker(out var go);
            try
            {
                foreach (var sd in seeds)
                {
                    go.SetActive(false); bool ok = StandAt(new Vector3(sd.x, 0, sd.y), proto, out var s); go.SetActive(true);
                    if (!ok || unsafeKind(s) != null) continue;
                    int k = Mathf.RoundToInt(sd.x - x0) * nz + Mathf.RoundToInt(sd.y - z0);
                    if (reached.ContainsKey(k)) continue;
                    reached[k] = s; queue.Enqueue(k); safe.Add(s); seedsUsed++;
                }
                while (queue.Count > 0)
                {
                    int k = queue.Dequeue(); int i = k / nz, j = k % nz; var from = reached[k];
                    for (int di = -1; di <= 1; di++)
                        for (int dj = -1; dj <= 1; dj++)
                        {
                            int ni = i + di, nj = j + dj; if ((di == 0 && dj == 0) || ni < 0 || nj < 0 || ni >= nx || nj >= nz) continue;
                            int nk = ni * nz + nj; if (reached.ContainsKey(nk)) continue;
                            var target = new Vector3(x0 + ni, 0, z0 + nj);
                            Place(cc, from); bool railHit = false;
                            for (int step = 0; step < 16; step++)
                            {
                                var to = target - cc.transform.position; to.y = 0;
                                if (to.magnitude < 0.1f) break;
                                cc.Move(to.normalized * Mathf.Min(0.117f, to.magnitude) + Vector3.down * 0.1f);
                                if (checkRails && !railHit)
                                {
                                    var f = cc.transform.position;
                                    if (!OnDeck(f) && Physics.OverlapCapsule(f + Vector3.up * 0.4f, f + Vector3.up * 1.6f, 0.28f, ~0, QueryTriggerInteraction.Ignore).Contains(rails)) railHit = true;
                                }
                            }
                            var e = cc.transform.position;
                            if (railHit) { railHits++; if (railWhere.Count < 5) railWhere.Add(e.ToString("F1")); }
                            if (new Vector2(e.x - target.x, e.z - target.z).magnitude > 0.35f) continue;
                            reached[nk] = e;
                            string kind = unsafeKind(e);
                            if (kind != null) { kinds.TryGetValue(kind, out int c0); kinds[kind] = c0 + 1; if (where.Count < 8) where.Add(kind + "@" + e.ToString("F1") + "<-" + from.ToString("F1")); continue; }
                            safe.Add(e); queue.Enqueue(nk);
                        }
                }
            }
            finally { Object.DestroyImmediate(go); Physics.SyncTransforms(); }
            R.AppendLine($"[reach:{label}] seeds={seedsUsed}, reachable cells={reached.Count} (safe {safe.Count}); reachable UNSAFE cells: " +
                (kinds.Count == 0 ? "0" : string.Join(", ", kinds.Select(kv => kv.Key + "=" + kv.Value)) + "  e.g. " + string.Join(" ", where)) +
                (checkRails ? $"; walks pushing into bridge rails from off-deck={railHits}" + (railWhere.Count > 0 ? " at " + string.Join(" ", railWhere) : "") : ""));
            return safe;
        }

        /// <summary>From the deck, 1 m inside each rail, run straight at the rail for 3 m (every 1 m along the span).</summary>
        static void RailHold(StringBuilder R, string tag)
        {
            var proto = ProtoController();
            var col = (MeshCollider)GameObject.Find("P1_COL_Bridge_Rails").GetComponent<Collider>();
            var verts = col.sharedMesh.vertices.Select(v => col.transform.TransformPoint(v)).ToArray();
            var cc = NewWalker(out var go); int walks = 0, off = 0; var where = new List<string>();
            try
            {
                foreach (var side in new[] { -1f, 1f })
                {
                    var rail = RailLine(verts, side);
                    for (float z = 29f; z <= 37f; z += 1f)
                    {
                        go.SetActive(false); bool ok = StandAt(new Vector3(rail.X(z) - side * 1f, 0, z), proto, out var s); go.SetActive(true);
                        if (!ok || !OnDeck(s)) continue;
                        Place(cc, s); walks++;
                        for (int i = 0; i < 26; i++) cc.Move(new Vector3(side, 0, 0) * 0.117f + Vector3.down * 0.1f);
                        var e = cc.transform.position;
                        if (!OnDeck(e) || (e.x - rail.X(e.z)) * side > 0f) { off++; if (where.Count < 4) where.Add(e.ToString("F1")); }
                    }
                }
            }
            finally { Object.DestroyImmediate(go); Physics.SyncTransforms(); }
            R.AppendLine($"[rail-hold {tag}] deck-to-rail runs={walks} (west+east, z 29..37): left the deck={off}" + (where.Count > 0 ? " at " + string.Join(" ", where) : ""));
        }

        static void RoutesSubset(StringBuilder R, params string[] prefixes)
        {
            var sb = new StringBuilder();
            Routes(sb);
            foreach (var line in sb.ToString().Split('\n'))
                if (prefixes.Any(p => line.StartsWith("[walk] " + p))) R.AppendLine(line.TrimEnd('\r'));
        }

        /// <summary>Camera at every reachable safe position around the bridge (deck and banks), 12 yaws x 5 pitches.</summary>
        static void CameraOver(StringBuilder R, List<Vector3> positions)
        {
            var cam = Object.FindFirstObjectByType<CwpThirdPersonCamera>();
            var earlier = new[] { new Vector3(2f, -1.5f, 32f), new Vector3(7f, -1.3f, 32f), new Vector3(7f, -0.2f, 27f) };
            foreach (var t in earlier)
            {
                bool r = positions.Any(p => new Vector2(p.x - t.x, p.z - t.z).magnitude < 0.75f && Mathf.Abs(p.y - t.y) < 0.6f);
                R.AppendLine($"[camera-bridge] earlier failing spot {t:F1}: {(r ? "still reachable" : "no longer reachable")}");
            }
            int poses = 0, inside = 0, los = 0, under = 0; var bad = new List<string>();
            foreach (var p in positions)
            {
                var pivot = p + Vector3.up * cam.height;
                for (int y = 0; y < 360; y += 30)
                    foreach (var pitch in new[] { cam.minPitch, 0f, 20f, 45f, cam.maxPitch })
                    {
                        poses++;
                        var np = cam.EvaluatePose(p, y, pitch, out _);
                        bool u = BelowGround(np, cam), i2 = InsideObstacle(np, cam);
                        bool l = Physics.Linecast(np, pivot, out var lh, ~0, QueryTriggerInteraction.Ignore) && cam.IsObstacle(lh.collider);
                        if (u) under++; if (i2) inside++; if (l) los++;
                        if ((u || i2 || l) && bad.Count < 8) bad.Add($"target {p:F1}{(OnDeck(p) ? " (deck)" : "")} yaw {y} pitch {pitch} cam {np:F2} under={u} inside={i2} los={(l ? lh.collider.name : "-")}");
                    }
            }
            R.AppendLine($"[camera-bridge] reachable safe positions={positions.Count}, poses={poses}: under ground={under}, inside obstacle={inside}, line of sight blocked={los}");
            foreach (var s in bad) R.AppendLine("   " + s);
        }
    }
}
