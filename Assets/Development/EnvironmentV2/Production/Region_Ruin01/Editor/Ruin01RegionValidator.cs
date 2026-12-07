// Ruin I preview-scene validation (editor-only, read-only except temporary walker objects that are always destroyed).
// Run with Assets/Scenes/Ruin01_Environment_Preview.unity open in Edit Mode. Nothing is saved.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using R = Fyp.Development.EnvironmentV2.Production.Ruin01.Ruin01RegionBuilder;

namespace Fyp.Development.EnvironmentV2.Production.Ruin01
{
    public static class Ruin01RegionValidator
    {
        static Transform Root => GameObject.Find(R.RegionName).transform;
        static Vector3 O => R.Origin;
        static bool IsFloorCollider(Collider c) => c.name.Contains("R1_Terrain_Main") || c.name.Contains("Paving") || c.name.Contains("R1_Spellbook_Dais") ||
                                                   c.name.StartsWith("KIT_Teleport_Plinth") || c.name.StartsWith("R1_JumpStartSurface") || (c.transform.parent != null && c.transform.parent.name.StartsWith("R1_JumpStartSurface"));
        static Vector3 Mk(R.Layout lay, string n) => V(lay.markers.First(m => m.name == n).pos);
        static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);
        static bool Ground(Vector3 local, out RaycastHit hit) =>
            Physics.Raycast(O + local + Vector3.up * 40f, Vector3.down, out hit, 120f, ~0, QueryTriggerInteraction.Ignore);

        public static string Run()
        {
            var lay = R.Load(); var sb = new StringBuilder(); var root = Root; Physics.SyncTransforms();
            // 1 materials / shaders
            var rends = root.GetComponentsInChildren<Renderer>(true);
            int nullMat = 0, badShader = 0; var shaders = new HashSet<string>();
            foreach (var r in rends) foreach (var m in r.sharedMaterials)
                {
                    if (m == null) { nullMat++; continue; }
                    shaders.Add(m.shader.name);
                    if (!m.shader.isSupported || m.shader.name.Contains("InternalError") || (!m.shader.name.StartsWith("Universal Render Pipeline") && !m.shader.name.StartsWith("TextMeshPro"))) badShader++;
                }
            sb.AppendLine($"[materials] renderers={rends.Length} null={nullMat} non-URP/error={badShader} shaders=[{string.Join(", ", shaders)}]");
            // 2 transforms vs exported matrices
            var env = root.Find("Environment"); float maxErr = 0; int cnt = 0;
            var byName = new Dictionary<string, Queue<Transform>>();
            foreach (Transform g in env) foreach (Transform t in g) { if (!byName.TryGetValue(t.name, out var q)) byName[t.name] = q = new Queue<Transform>(); q.Enqueue(t); }
            foreach (var p in lay.placements)
            {
                if (!byName.TryGetValue(p.name, out var q) || q.Count == 0) continue;
                var t = q.Dequeue(); var exp = O + new Vector3(-p.m[3], p.m[11], -p.m[7]);
                maxErr = Mathf.Max(maxErr, (t.position - exp).magnitude); cnt++;
            }
            sb.AppendLine($"[transforms] checked={cnt}/{lay.placements.Length} max position error={maxErr:F4} m");
            // 3 key ground heights
            foreach (var n in new[] { "R1_MK_PlayerArrival", "R1_MK_BridgePracticeInteraction", "R1_MK_JumpRock", "R1_MK_JumpStart", "R1_MK_JumpDestination_05", "R1_MK_FragmentCollection", "R1_MK_BridgeNearEdge", "R1_MK_BridgeFarEdge" })
            {
                var p = Mk(lay, n); var line = n.Replace("R1_MK_", "") + " marker y " + p.y.ToString("F2");
                if (n == "R1_MK_BridgeFarEdge") p.z += 0.4f; if (n == "R1_MK_BridgeNearEdge") p.z -= 0.4f;
                sb.AppendLine("[height] " + line + (Ground(p, out var h) ? $" ground {h.point.y:F2} on {h.collider.name}" : " NO GROUND"));
            }
            // 4 jump corridor (same sampling as the Blender validator; floor colliders excluded)
            var route = new List<Vector3> { Mk(lay, "R1_MK_JumpStart") }; for (int i = 1; i <= 5; i++) route.Add(Mk(lay, $"R1_MK_JumpDestination_{i:00}"));
            int jh = 0, js = 0; var jhit = new HashSet<string>();
            for (int s = 0; s < 5; s++) for (int k = 0; k <= 40; k++)
                {
                    float t = k / 40f; var p = Vector3.Lerp(route[s], route[s + 1], t); p.y += 0.8f * Mathf.Sin(Mathf.PI * t);
                    foreach (var dy in new[] { 0.1f, 0.7f, 1.3f, 1.9f })
                    {
                        js++; var hits = Physics.OverlapSphere(O + p + Vector3.up * dy, 0.45f, ~0, QueryTriggerInteraction.Ignore).Where(c => !IsFloorCollider(c)).ToArray();
                        if (hits.Length > 0) { jh++; foreach (var c in hits) jhit.Add(c.name); }
                    }
                }
            sb.AppendLine($"[jump corridor] hits={jh}/{js} [{string.Join(",", jhit)}]");
            // 5 walk corridors (capsule r 0.4 above the ground)
            var segs = new (Vector2 a, Vector2 b)[] {
                (new Vector2(-3.4f, -155.33f), new Vector2(-1f, -140f)), (new Vector2(-1f, -140f), new Vector2(1f, -118f)), (new Vector2(1f, -118f), new Vector2(1.47f, -88.3f)),
                (new Vector2(1.47f, -22.7f), new Vector2(0.6f, -6f)), (new Vector2(0.6f, -6f), new Vector2(0f, 30.04f)), (new Vector2(0f, 146.98f), new Vector2(0f, 149f)) };
            int wh = 0, ws = 0; var whit = new HashSet<string>();
            foreach (var (a, b) in segs)
            {
                int n = Mathf.CeilToInt(Vector2.Distance(a, b) / 0.8f);
                for (int k = 0; k <= n; k++)
                {
                    var q = Vector2.Lerp(a, b, k / (float)n);
                    if (!Ground(new Vector3(q.x, 0, q.y), out var g)) continue;
                    foreach (var dy in new[] { 0.45f, 1.0f, 1.6f })
                    {
                        ws++; var hits = Physics.OverlapSphere(g.point + Vector3.up * dy, 0.4f, ~0, QueryTriggerInteraction.Ignore).Where(c => !IsFloorCollider(c)).ToArray();
                        if (hits.Length > 0) { wh++; foreach (var c in hits) whit.Add(c.name); }
                    }
                }
            }
            sb.AppendLine($"[walk corridor] hits={wh}/{ws} [{string.Join(",", whit)}]");
            // 6 decorative floating ruins / magic stones: no colliders
            var deco = root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("R1_LeapRuin_") || (t.parent && t.parent.name == "R1_Magic")).ToArray();
            sb.AppendLine($"[decorative] floating objects={deco.Length} colliders={deco.Sum(t => t.GetComponentsInChildren<Collider>(true).Length)}");
            // 7 unintentionally floating environment objects (gap under renderer bounds > 0.6 m)
            var floating = new List<string>();
            foreach (Transform g in env) foreach (Transform t in g)
                {
                    float gap = R.FloatGap(t, O);
                    if (gap > 0.6f) floating.Add($"{t.name}@({t.position.x - O.x:F0},{t.position.y:F1},{t.position.z:F0}) gap {gap:F1}");
                }
            sb.AppendLine($"[floating] {floating.Count} objects with >0.6 m gap: {string.Join("; ", floating.Take(25))}");
            // 8 bridge spans: broken pose stored, repaired pose reproduces the approved mesh placement
            float spanErr = 0;
            foreach (var s in lay.spans)
            {
                var mr = root.Find("BridgeSpans_MotionReady/R1_BridgeSpan_" + s.label + "_MotionRoot"); var vis = mr.Find("Visual");
                spanErr = Mathf.Max(spanErr, (mr.localPosition - V(s.broken_pivot)).magnitude);
                var keepP = mr.localPosition; var keepR = mr.localRotation;
                mr.localPosition = V(s.repaired_pivot); mr.localRotation = Quaternion.Euler(0, s.repaired_yaw, 0);
                spanErr = Mathf.Max(spanErr, (vis.position - (O + V(s.repaired_pivot))).magnitude, Quaternion.Angle(vis.rotation, Quaternion.identity) * 0.01f);
                mr.localPosition = keepP; mr.localRotation = keepR;
            }
            sb.AppendLine($"[bridge spans] {lay.spans.Length} separate MotionRoots, pose error max={spanErr:F4} (pos m / angle deg*0.01)");
            // 9 sign text fits its board
            foreach (var t in root.GetComponentsInChildren<TextMeshPro>(true))
            {
                t.ForceMeshUpdate(); var tb = t.textBounds.size; var rs = t.rectTransform.sizeDelta;
                sb.AppendLine($"[sign] {t.name} text {tb.x:F2}x{tb.y:F2} within rect {rs.x:F2}x{rs.y:F2}: {(tb.x <= rs.x + 0.01f && tb.y <= rs.y + 0.01f)} (font {t.fontSize:F2})");
            }
            sb.Append(Walks());
            sb.Append(Stats());
            return sb.ToString();
        }

        // CharacterController walkers (player capsule) pushed outward from each plateau in 24 directions.
        public static string Walks()
        {
            Physics.SyncTransforms(); var sb = new StringBuilder();
            var starts = new (string n, Vector3 p)[] { ("arrival", new Vector3(-3.4f, -1.2f, -150f)), ("arrival_W", new Vector3(-25f, -1.2f, -120f)), ("arrival_E", new Vector3(25f, -1.2f, -120f)),
                                                       ("leap", new Vector3(0f, 2.2f, 5f)), ("leap_W", new Vector3(-25f, 2.2f, 5f)), ("leap_E", new Vector3(25f, 2.2f, 5f)),
                                                       ("shrine", new Vector3(0f, 2f, 170f)), ("shrine_W", new Vector3(-25f, 2f, 175f)), ("shrine_E", new Vector3(25f, 2f, 175f)) };
            string Zone(Vector3 l) => l.z < -96f ? "arrival" : l.z > -15f && l.z < 25f ? "leap" : l.z > 150f ? "shrine" : "edge";
            var go = new GameObject("_R1_Walker"); go.hideFlags = HideFlags.HideAndDontSave;
            var cc = go.AddComponent<CharacterController>(); cc.height = 1.95f; cc.radius = 0.3f; cc.stepOffset = 0.3f; cc.slopeLimit = 45f; cc.center = new Vector3(0, 1.05f, 0);
            int walks = 0, escaped = 0, crossed = 0, falls = 0, fallsAtOpenings = 0; var bad = new List<string>(); var fallX = new List<string>();
            try
            {
                foreach (var (n, p0) in starts)
                {
                    for (int d = 0; d < 24; d++)
                    {
                        float a = d * Mathf.PI * 2f / 24f; var dir = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                        cc.enabled = false; go.transform.position = O + p0 + Vector3.up * 0.5f; cc.enabled = true; Physics.SyncTransforms();
                        string z0 = Zone(p0); walks++; bool fell = false;
                        for (int k = 0; k < 900; k++)
                        {
                            cc.Move(dir * 0.25f + Vector3.down * 0.6f);
                            var l = go.transform.position - O;
                            if (l.y < -5f) { fell = true; falls++; bool open = (Mathf.Abs(l.z - (-55f)) < 40f && l.x > -6f && l.x < 8f) || (l.z > 30f && l.z < 148f && Mathf.Abs(l.x) < 6.5f); if (open) fallsAtOpenings++; else fallX.Add($"{n}/{d}@({l.x:F0},{l.z:F0})"); break; }
                        }
                        var e = go.transform.position - O;
                        if (Mathf.Abs(e.x) > R.OuterX + 0.5f || e.z < R.OuterZ0 - 0.5f || e.z > R.OuterZ1 + 0.5f) { escaped++; bad.Add($"escape {n}/{d}@({e.x:F0},{e.z:F0})"); }
                        if (!fell && Zone(e) != z0 && Zone(e) != "edge") { crossed++; bad.Add($"cross {n}->{Zone(e)}/{d}@({e.x:F0},{e.y:F0},{e.z:F0})"); }
                    }
                }
            }
            finally { Object.DestroyImmediate(go); }
            sb.AppendLine($"[boundary walks] walkers={walks} escapedMap={escaped} crossedChallengeWithoutBridgeOrLeap={crossed} ravineFalls={falls} (at the intended openings {fallsAtOpenings}; elsewhere: {string.Join(" ", fallX.Take(12))}) {string.Join(" ", bad.Take(12))}");
            return sb.ToString();
        }

        public static string Stats()
        {
            var root = Root; var all = root.GetComponentsInChildren<Transform>(true);
            var mfs = root.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToArray();
            long tris = mfs.Sum(f => (long)f.sharedMesh.triangles.Length / 3);
            var cols = root.GetComponentsInChildren<Collider>(true);
            var mats = root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().Count();
            int stat = all.Count(t => GameObjectUtility.GetStaticEditorFlags(t.gameObject).HasFlag(StaticEditorFlags.BatchingStatic));
            string ct = string.Join(", ", cols.GroupBy(c => c.isTrigger ? "Trigger" : c is MeshCollider mc ? (mc.convex ? "MeshConvex" : "MeshStatic") : c.GetType().Name).Select(g => g.Key + "=" + g.Count()));
            var terrain = mfs.FirstOrDefault(f => f.sharedMesh.name.Contains("R1_Terrain_Main"));
            return $"[stats] GameObjects={all.Length} renderers={root.GetComponentsInChildren<Renderer>(true).Length} triangles={tris} (terrain {(terrain ? terrain.sharedMesh.triangles.Length / 3 : 0)}) uniqueMeshes={mfs.Select(f => f.sharedMesh).Distinct().Count()} uniqueMaterials={mats} batchingStatic={stat} colliders={cols.Length} [{ct}]\n";
        }
    }
}
