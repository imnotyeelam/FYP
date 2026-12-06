// TEST-ONLY validation for CozyWoodland_VisualTest.unity (Edit Mode, no Play Mode required).
// Drives the test wizard's CharacterController through the scene colliders, samples terrain/step data,
// checks third-person camera obstruction and measures render cost. Temporary changes are discarded by
// re-opening the saved scene at the end; nothing here is saved.
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Fyp.Development.EnvironmentV2.VisualTest
{
    public static class CozyWoodlandVisualTestValidator
    {
        const string Shots = CozyWoodlandVisualTestBuilder.ShotDir;
        [System.Serializable] class PathDef { public string name; public float[] centre; public float w_min, w_mean, w_max, inner_min, inner_mean; }

        static Vector3 U(float x, float y, float z) => CozyWoodlandVisualTestBuilder.B2U(x, y, z);

        // ---- minimal JSON for {"name":{"centre":[[x,y,z],...],"w_min":..}} ----
        static Dictionary<string, (List<Vector3> c, float wmin, float wmean, float wmax, float imin, float imean)> LoadPaths()
        {
            var txt = File.ReadAllText(Shots + "/_path_centrelines.json");
            var res = new Dictionary<string, (List<Vector3>, float, float, float, float, float)>();
            int i = 0;
            while ((i = txt.IndexOf("\"CW_Path_", i)) >= 0)
            {
                int nEnd = txt.IndexOf('"', i + 1); string name = txt.Substring(i + 1, nEnd - i - 1);
                int cs = txt.IndexOf("[[", nEnd); int ce = txt.IndexOf("]]", cs);
                var pts = new List<Vector3>();
                foreach (var tri in txt.Substring(cs + 2, ce - cs - 2).Split(new[] { "], [", "],[" }, System.StringSplitOptions.None))
                {
                    var f = tri.Split(',').Select(s => float.Parse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    pts.Add(U(f[0], f[1], f[2]));
                }
                float Num(string key) { int k = txt.IndexOf("\"" + key + "\"", ce); int c = txt.IndexOf(':', k) + 1; int e = txt.IndexOfAny(new[] { ',', '}' }, c); return float.Parse(txt.Substring(c, e - c).Trim(), System.Globalization.CultureInfo.InvariantCulture); }
                res[name] = (pts, Num("w_min"), Num("w_mean"), Num("w_max"), Num("inner_min"), Num("inner_mean"));
                i = ce;
            }
            return res;
        }

        class Walk { public bool ok = true; public string blockedAt = ""; public float maxRise, maxSlope, minY = 999, travelled; public int steps, airSteps; public List<Vector3> samples = new List<Vector3>(); public List<Vector3> dirs = new List<Vector3>(); }

        static bool Ground(Vector3 p, out RaycastHit hit, CharacterController self)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * 6f, Vector3.down, 30f).Where(h => h.collider != self).OrderBy(h => h.distance).ToArray();
            hit = hits.Length > 0 ? hits[0] : default; return hits.Length > 0;
        }

        static void Place(CharacterController cc, Vector3 p)
        {
            cc.enabled = false;
            if (Ground(p, out var h, cc)) p.y = h.point.y + 0.08f;
            cc.transform.position = p; cc.enabled = true; Physics.SyncTransforms();
        }

        static string Blocker(CharacterController cc, Vector3 dir)
        {
            var t = cc.transform; Vector3 a = t.position + Vector3.up * (cc.radius + 0.35f), b = t.position + Vector3.up * (cc.height - cc.radius);
            foreach (var h in Physics.CapsuleCastAll(a, b, cc.radius * 0.95f, dir, 0.4f)) if (h.collider != cc) return h.collider.name;
            return "?";
        }

        static Walk WalkPath(CharacterController cc, List<Vector3> pts, float speed = 4f)
        {
            var w = new Walk(); Place(cc, pts[0]);
            float dt = 0.02f, vv = -2f; float lastY = cc.transform.position.y; Vector3 lastSample = cc.transform.position;
            for (int i = 1; i < pts.Count; i++)
            {
                int stuck = 0;
                for (int s = 0; s < 1500; s++)
                {
                    var p = cc.transform.position; var d = pts[i] - p; d.y = 0;
                    if (d.magnitude < 0.25f) break;
                    var dir = d.normalized;
                    var before = p;
                    var flags = cc.Move(dir * speed * dt + Vector3.up * vv * dt);
                    bool grounded = (flags & CollisionFlags.Below) != 0;
                    vv = grounded ? -2f : vv - 9.81f * dt; if (!grounded) w.airSteps++;
                    var now = cc.transform.position; w.steps++;
                    var moved = now - before; moved.y = 0; w.travelled += moved.magnitude;
                    if (grounded) { w.maxRise = Mathf.Max(w.maxRise, now.y - lastY); lastY = now.y; }
                    w.minY = Mathf.Min(w.minY, now.y);
                                        var hz = now - lastSample; float run = new Vector2(hz.x, hz.z).magnitude; if (run > 0.5f) { if (grounded) w.maxSlope = Mathf.Max(w.maxSlope, Mathf.Atan2(Mathf.Abs(hz.y), run) * Mathf.Rad2Deg); w.samples.Add(now); w.dirs.Add(dir); lastSample = now; }
                    if (moved.magnitude < speed * dt * 0.15f) { if (++stuck > 40) { w.ok = false; w.blockedAt = "seg " + i + " at " + now.ToString("F1") + " by " + Blocker(cc, dir); return w; } }
                    else stuck = 0;
                }
            }
            return w;
        }

        static string Approach(CharacterController cc, GameObject target, float expectR)
        {
            var c = target.transform.position;
            foreach (var deg in new[] { 180f, 135f, 225f, 90f, 270f, 45f, 315f, 0f })
            {
                var dir = Quaternion.Euler(0, deg, 0) * Vector3.forward;
                var start = c + dir * (expectR + 3.5f);
                Place(cc, start);
                Vector3 a = cc.transform.position + Vector3.up * (cc.radius + 0.35f), b = cc.transform.position + Vector3.up * (cc.height - cc.radius);
                if (Physics.OverlapCapsule(a, b, cc.radius).Any(x => x != cc)) continue;
                float vv = -2f; bool side = false; string hitName = "";
                for (int s = 0; s < 400; s++)
                {
                    var d = c - cc.transform.position; d.y = 0; if (d.magnitude < 0.05f) break;
                    var f = cc.Move(d.normalized * 4f * 0.02f + Vector3.up * vv * 0.02f);
                    vv = (f & CollisionFlags.Below) != 0 ? -2f : vv - 9.81f * 0.02f;
                    if ((f & CollisionFlags.Sides) != 0) { side = true; hitName = Blocker(cc, d.normalized); }
                }
                var dd = c - cc.transform.position; dd.y = 0;
                return target.name + ": stopped " + dd.magnitude.ToString("F2") + " m from pivot (" + (side ? "side contact: " + hitName : "NO side contact") + ")" + (dd.magnitude > 0.3f && side ? " PASS" : " CHECK");
            }
            return target.name + ": no clear approach found";
        }

        public static string Run()
        {
            var sb = new StringBuilder();
            var scene = EditorSceneManager.OpenScene(CozyWoodlandVisualTestBuilder.ScenePath, OpenSceneMode.Single);
            var player = GameObject.Find("VT_Player_Wizard_TestOnly"); var cc = player.GetComponent<CharacterController>();
            Physics.SyncTransforms();

            // ---------- 1. Scale ----------
            sb.AppendLine("## Scale");
            var smr = player.GetComponentInChildren<SkinnedMeshRenderer>();
            float wizH = smr.bounds.size.y;
            sb.AppendLine("Wizard rendered height " + wizH.ToString("F2") + " m incl. hat; CharacterController h " + cc.height + " r " + cc.radius + " step " + cc.stepOffset + " slope " + cc.slopeLimit);
            float refH = cc.height;
            var heights = new SortedDictionary<string, string>();
            foreach (var r in GameObject.Find("Environment").GetComponentsInChildren<MeshRenderer>())
            {
                var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(r.gameObject); if (src == null) continue;
                string mod = src.transform.root.name;
                if (!(mod.StartsWith("CW_Tree") || mod.StartsWith("CW_Stone_Lantern") || mod.StartsWith("CW_Bridge") || mod.StartsWith("CW_Column_Broken_Tall") || mod.StartsWith("CW_Ruin_Wall") || mod.StartsWith("CW_Rock_Boulder") || mod.StartsWith("CW_Rune_Monolith"))) continue;
                if (heights.ContainsKey(mod)) continue;
                heights[mod] = r.bounds.size.y.ToString("F1") + " m (" + (r.bounds.size.y / refH).ToString("F1") + "x player)";
            }
            foreach (var kv in heights) sb.AppendLine("  " + kv.Key + ": " + kv.Value);
            var portal = GameObject.Find("FinalPortal_V03_VisualOnly");
            var prs = portal.GetComponentsInChildren<Renderer>(); var pb = prs[0].bounds; foreach (var r in prs) pb.Encapsulate(r.bounds);
            sb.AppendLine("  Portal V03 (scale 1, as in diorama): " + pb.size.y.ToString("F1") + " m tall (" + (pb.size.y / refH).ToString("F1") + "x player), " + pb.size.x.ToString("F1") + " m wide. Production hub instance uses scale 1.9 -> " + (pb.size.y * 1.9f).ToString("F1") + " m.");
            // portal walk-through opening: free width between pillars at 1 m height
            var pc = portal.transform.position + Vector3.up * 1.6f; var right = portal.transform.right;
            float half = 0; var pillarR = prs.Where(r => r.bounds.size.y > 2f && r.bounds.size.y < 7f).ToArray();
            for (float x = 0; x < 4f; x += 0.05f) { var q = pc + right * x; if (prs.Any(r => r.bounds.Contains(q) && r.bounds.size.x < 2.5f && r.bounds.size.z < 2.5f)) { half = x; break; } }
            sb.AppendLine("  Portal inner opening (approx., between pillar bounds) " + (half * 2f).ToString("F1") + " m = " + (half * 2f / (cc.radius * 2)).ToString("F1") + "x player width");

            // ---------- 2. Paths and bridge ----------
            sb.AppendLine("## Path widths (from Blender ribbon rows) and walk tests (production CharacterController, 4 m/s)");
            var paths = LoadPaths(); var camSamples = new List<(Vector3 p, Vector3 d)>();
            foreach (var kv in paths)
            {
                var v = kv.Value;
                sb.AppendLine("  " + kv.Key + ": full width min/mean/max " + v.wmin.ToString("F2") + "/" + v.wmean.ToString("F2") + "/" + v.wmax.ToString("F2") + " m, solid core " + v.imin.ToString("F2") + "/" + v.imean.ToString("F2") + " m (player Ø " + (cc.radius * 2).ToString("F1") + ")");
            }
            var routes = new List<(string, List<Vector3>)>();
            routes.Add(("Entrance south -> bridge -> plaza", paths["CW_Path_Entrance_South"].c.Concat(paths["CW_Path_Entrance_North"].c).ToList()));
            foreach (var n in new[] { "CW_Path_Branch_North", "CW_Path_Branch_NorthEast", "CW_Path_Branch_West" })
            { var l = new List<Vector3>(paths[n].c); routes.Add((n.Replace("CW_Path_", "") + " (plaza -> rim)", l)); }
            foreach (var r in routes)
            {
                var w = WalkPath(cc, r.Item2);
                sb.AppendLine("  WALK " + r.Item1 + ": " + (w.ok ? "PASS" : "BLOCKED " + w.blockedAt) + "; travelled " + w.travelled.ToString("F1") + " m, max rise/step " + w.maxRise.ToString("F2") + " m, max grade over 0.5 m " + w.maxSlope.ToString("F0") + "°, airborne frames " + w.airSteps + "/" + w.steps);
                for (int i = 0; i < w.samples.Count; i++) camSamples.Add((w.samples[i], w.dirs[i]));
            }
            // bridge: deck profile + crossing height
            var bridge = GameObject.Find("CW_Paths_Bridge").GetComponentsInChildren<Transform>().First(t => t.name.StartsWith("CW_Bridge"));
            float deckMin = 99, deckMax = -99, deckW = 0;
            var bcol = bridge.GetComponentInChildren<Collider>(); float midOff = 0.21f; // plank centres (planks ~0.3 m, gaps ~0.1 m)
            for (float z = -2.59f; z <= 2.6f; z += 0.4f)
            {
                var p = bridge.position + bridge.forward * z;
                if (bcol.Raycast(new Ray(p + Vector3.up * 5, Vector3.down), out var h, 10f)) { deckMin = Mathf.Min(deckMin, h.point.y); deckMax = Mathf.Max(deckMax, h.point.y); }
            }
            { var p0 = bridge.position + bridge.forward * midOff; bcol.Raycast(new Ray(p0 + Vector3.up * 5, Vector3.down), out var hc, 10f); float deckY = hc.point.y;
              for (float x = 0; x < 1.5f; x += 0.02f) { var p = p0 + bridge.right * x; if (!(bcol.Raycast(new Ray(p + Vector3.up * 5, Vector3.down), out var h, 10f) && Mathf.Abs(h.point.y - deckY) < 0.1f)) { deckW = x * 2; break; } } }
            var bw = WalkPath(cc, new List<Vector3> { bridge.position - bridge.forward * 3.4f, bridge.position + bridge.forward * 3.4f }); float midFoot = bw.samples.Count > 0 ? bw.samples.OrderBy(q => (q - bridge.position).sqrMagnitude).First().y : float.NaN;
            sb.AppendLine("  BRIDGE: deck plank tops "  + deckMin.ToString("F2") + ".." + deckMax.ToString("F2") + " m, clear deck width between kerbs ~" + deckW.ToString("F2") + " m; foot height at mid-span " + midFoot.ToString("F2") + " m; straight crossing " + (bw.ok ? "PASS" : "BLOCKED " + bw.blockedAt) + ", max rise/step " + bw.maxRise.ToString("F2") + ", max slope " + bw.maxSlope.ToString("F0") + "°, lowest foot " + bw.minY.ToString("F2") + " (stream bed under bridge ≈ -0.45)");

            // ---------- 3. Collisions ----------
            sb.AppendLine("## Collisions (walk at each tree/rock/ruin pivot from a start point on open terrain)");
            var terrCol = GameObject.Find("CW_Terrain_Section").GetComponent<Collider>();
            var noCol = new Dictionary<string, int>(); var cats = new Dictionary<string, int[]>(); var notes = new List<string>(); // [blocked, climbed, through, untestable]
            foreach (var grp in new[] { "CW_Trees", "CW_Rocks", "CW_Ruins", "CW_Magic_Accents", "CW_Branch_Markers" })
                foreach (Transform t in GameObject.Find(grp).transform)
                {
                    var col = t.GetComponentInChildren<Collider>();
                    var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject); string cat = src ? System.Text.RegularExpressions.Regex.Replace(src.name, @"_(A|B|C|v2|0\d)+$", "").Replace("_v2", "") : t.name;
                    if (col == null) { noCol[cat] = noCol.TryGetValue(cat, out var nc0) ? nc0 + 1 : 1; continue; }
                    if (!cats.ContainsKey(cat)) cats[cat] = new int[4];
                    var c = t.position; int res = 3;
                    foreach (var deg in new[] { 0f, 45f, 90f, 135f, 180f, 225f, 270f, 315f })
                    {
                        var st = c + Quaternion.Euler(0, deg, 0) * Vector3.forward * (col.bounds.extents.magnitude * 0.6f + 2.5f);
                        var hs = Physics.RaycastAll(st + Vector3.up * 12f, Vector3.down, 30f).OrderBy(h => h.distance).ToArray();
                        if (hs.Length == 0 || hs[0].collider != terrCol) continue;
                        cc.enabled = false; cc.transform.position = hs[0].point + Vector3.up * 0.08f; cc.enabled = true; Physics.SyncTransforms();
                        Vector3 a = cc.transform.position + Vector3.up * (cc.radius + 0.35f), b = cc.transform.position + Vector3.up * (cc.height - cc.radius);
                        if (Physics.OverlapCapsule(a, b, cc.radius).Any(x => x != cc)) continue;
                        float vv = -2f, startY = cc.transform.position.y, maxY = startY; bool side = false, onIt = false;
                        for (int s2 = 0; s2 < 300; s2++)
                        {
                            var d = c - cc.transform.position; d.y = 0; if (d.magnitude < 0.05f) break;
                            var f = cc.Move(d.normalized * 0.08f + Vector3.up * vv * 0.02f);
                            vv = (f & CollisionFlags.Below) != 0 ? -2f : vv - 9.81f * 0.02f;
                            if ((f & CollisionFlags.Sides) != 0) side = true;
                            maxY = Mathf.Max(maxY, cc.transform.position.y);
                            if (Physics.Raycast(cc.transform.position + Vector3.up * 0.2f, Vector3.down, out var gh, 0.5f) && gh.collider == col) onIt = true;
                        }
                        var dd = c - cc.transform.position; dd.y = 0;
                        if (onIt) res = 1; else if (dd.magnitude > 0.15f && side) res = 0; else res = 2;
                        if (res == 1 && notes.Count < 12) notes.Add(t.name + " (" + cat + ", collider top " + (col.bounds.max.y - startY).ToString("F2") + " m above start)");
                        if (res == 2) notes.Add("PASS-THROUGH " + t.name + " (" + cat + ")");
                        break;
                    }
                    cats[cat][res]++;
                }
            foreach (var kv in cats.OrderBy(k => k.Key)) sb.AppendLine("  " + kv.Key + ": blocked " + kv.Value[0] + ", climbed onto " + kv.Value[1] + ", passed through " + kv.Value[2] + ", no open-terrain approach " + kv.Value[3]);
            foreach (var nn in notes) sb.AppendLine("    climbed/pass: " + nn);
            sb.AppendLine("  objects without colliders (by design of the test prefabs): " + string.Join(", ", noCol.Select(k => k.Key + " x" + k.Value)));

            // ---------- 4. Slopes and sanctuary steps ----------
            sb.AppendLine("## Terrain slope distribution (area-weighted, terrain section)");
            var terr = GameObject.Find("CW_Terrain_Section"); var tm = terr.GetComponent<MeshFilter>().sharedMesh; var tv = tm.vertices; var tt = tm.triangles; var tr = terr.transform;
            float[] bins = new float[5]; float tot = 0; float maxS = 0;
            for (int i = 0; i < tt.Length; i += 3)
            {
                Vector3 a = tr.TransformPoint(tv[tt[i]]), b = tr.TransformPoint(tv[tt[i + 1]]), c2 = tr.TransformPoint(tv[tt[i + 2]]);
                var n = Vector3.Cross(b - a, c2 - a); float area = n.magnitude * 0.5f; if (area < 1e-6f) continue;
                float ang = Vector3.Angle(n.normalized * Mathf.Sign(n.y == 0 ? 1 : n.y), Vector3.up); maxS = Mathf.Max(maxS, ang);
                int bi = ang < 15 ? 0 : ang < 25 ? 1 : ang < 35 ? 2 : ang < 45 ? 3 : 4; bins[bi] += area; tot += area;
            }
            string[] bn = { "<15°", "15-25°", "25-35°", "35-45°", ">45° (CC slope limit)" };
            for (int i = 0; i < 5; i++) sb.AppendLine("  " + bn[i] + ": " + (bins[i] / tot * 100f).ToString("F1") + "%");
            sb.AppendLine("  steepest terrain facet " + maxS.ToString("F0") + "°, terrain area " + tot.ToString("F0") + " m²");
            sb.AppendLine("## Sanctuary step heights (16 radial profiles from the portal; dais slabs + terrain only; ring tops: R1/R2 ~0.80, rune bed ~0.79, outer step R3 ~0.50-0.67)");
            var pctr = portal.transform.position; float worstStep = 0; var stepHist = new List<float>();
            for (int k = 0; k < 16; k++)
            {
                var dir = Quaternion.Euler(0, k * 22.5f, 0) * Vector3.forward; float prev = float.NaN;
                for (float rr = 1.0f; rr < 9f; rr += 0.04f)
                {
                    var hs2 = Physics.RaycastAll(pctr + dir * rr + Vector3.up * 5f, Vector3.down, 12f).Where(x => x.collider.name.StartsWith("CW_Dais") || x.collider.name.StartsWith("CW_Terrain")).OrderBy(x => x.distance).ToArray();
                    if (hs2.Length == 0) continue; var h = hs2[0];
                    if (!float.IsNaN(prev)) { float st = Mathf.Abs(h.point.y - prev); if (st > 0.05f) stepHist.Add(st); worstStep = Mathf.Max(worstStep, st); }
                    prev = h.point.y;
                }
            }
            sb.AppendLine("  discrete steps found " + stepHist.Count + ", median " + (stepHist.Count > 0 ? stepHist.OrderBy(x => x).ElementAt(stepHist.Count / 2).ToString("F2") : "-") + " m, largest " + worstStep.ToString("F2") + " m (CC stepOffset " + cc.stepOffset + ")");
            int over = stepHist.Count(x => x > cc.stepOffset); sb.AppendLine("  risers above stepOffset: " + over + " of " + stepHist.Count + " (values: " + string.Join(", ", stepHist.Where(x => x > cc.stepOffset).Select(x => x.ToString("F2")).Take(20)) + ")");
            int dOk = 0; string dFail = "";
            for (int k = 0; k < 8; k++)
            {
                var dir = Quaternion.Euler(0, k * 45f + 22.5f, 0) * Vector3.forward;
                var w = WalkPath(cc, new List<Vector3> { pctr + dir * 8.5f, pctr + dir * 1.2f });
                if (w.ok) dOk++; else dFail += " [" + (k * 45 + 22.5f) + "°: " + w.blockedAt + "]";
            }
            sb.AppendLine("  walk from plaza onto dais centre from 8 directions: " + dOk + "/8 reached" + dFail);

            // ---------- 5. Camera obstruction ----------
            sb.AppendLine("## Third-person camera obstruction (CameraFollow geometry: distance 6, height 1.5, pitch 20°, yaw = travel direction)");
            var temp = new List<MeshCollider>();
            foreach (var mf in GameObject.Find("CW_VisualTest").GetComponentsInChildren<MeshFilter>())
            {
                if (mf.GetComponent<Collider>() != null) continue; var nm = mf.name;
                if (nm.StartsWith("CW_Water") || nm.StartsWith("CW_Magic") || nm.StartsWith("VT_Backdrop")) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; temp.Add(mc);
            }
            Physics.SyncTransforms(); cc.enabled = false;
            int obstructed = 0, underground = 0; var who = new Dictionary<string, int>();
            foreach (var (p, d) in camSamples)
            {
                var look = p + Vector3.up * 1.5f; var rot = Quaternion.Euler(20f, Quaternion.LookRotation(d).eulerAngles.y, 0); var camPos = look + rot * new Vector3(0, 0, -6f);
                if (Physics.Linecast(look, camPos, out var h))
                {
                    obstructed++;
                    var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(h.collider.gameObject);
                    string key = src ? src.transform.root.name : h.collider.name; key = System.Text.RegularExpressions.Regex.Replace(key, @"\.\d+$", "");
                    if (key.StartsWith("CW_Terrain")) underground++;
                    who[key] = who.TryGetValue(key, out var c0) ? c0 + 1 : 1;
                }
            }
            cc.enabled = true;
            sb.AppendLine("  samples " + camSamples.Count + " (every 0.5 m on all routes); line of sight blocked " + obstructed + " (" + (obstructed * 100f / Mathf.Max(1, camSamples.Count)).ToString("F0") + "%), of which terrain " + underground);
            foreach (var kv in who.OrderByDescending(x => x.Value).Take(8)) sb.AppendLine("    " + kv.Key + ": " + kv.Value);
            foreach (var mc in temp) Object.DestroyImmediate(mc);

            // ---------- 6. Content + render stats ----------
            sb.AppendLine("## Content");
            string root = CozyWoodlandVisualTestBuilder.Root;
            int nMod = AssetDatabase.FindAssets("t:Model", new[] { root + "/Models/Modules" }).Length, nSet = AssetDatabase.FindAssets("t:Model", new[] { root + "/Models/Sets" }).Length;
            int nPf = AssetDatabase.FindAssets("t:Prefab", new[] { root + "/Prefabs" }).Length, nMat = AssetDatabase.FindAssets("t:Material", new[] { root + "/Materials" }).Length;
            sb.AppendLine("  FBX: " + nMod + " modules + " + nSet + " sets; prefabs " + nPf + "; VisualTest materials " + nMat + " (incl. skybox)");
            var rep = new List<string>();
            foreach (var n in new[] { "CW_Tree_Ancient_Grand_v2", "CW_Tree_Broadleaf_A_v2", "CW_Tree_Birch_A_v2", "CW_Tree_Fir_A", "CW_Bush_A", "CW_Flowers_Pink", "CW_Grass_Tuft_A", "CW_Rock_Boulder_A", "CW_Stone_Lantern_Ancient", "CW_Bridge_Wood_Arched", "CW_Ruin_Wall_A", "CW_Column_Broken_Tall" })
            { var m = AssetDatabase.LoadAssetAtPath<GameObject>(root + "/Models/Modules/" + n + ".fbx").GetComponentInChildren<MeshFilter>().sharedMesh; rep.Add(n.Replace("CW_", "") + " " + m.triangles.Length / 3 + " tris/" + m.subMeshCount + " mats"); }
            sb.AppendLine("  representative modules: " + string.Join("; ", rep));
            foreach (var n in new[] { "CW_Set_Terrain", "CW_Set_Water", "CW_Set_Paths", "CW_Set_Sanctuary" })
            { int t = AssetDatabase.LoadAllAssetsAtPath(root + "/Models/Sets/" + n + ".fbx").OfType<Mesh>().Sum(m => m.triangles.Length / 3); sb.AppendLine("  " + n + ": " + t + " tris"); }
            var rends = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            long tris = 0; int subs = 0; var mats = new HashSet<Material>(); int nullMat = 0;
            foreach (var r in rends)
            {
                Mesh m = r is MeshRenderer ? r.GetComponent<MeshFilter>()?.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh; if (m == null) continue;
                tris += m.triangles.Length / 3; subs += m.subMeshCount; foreach (var mm in r.sharedMaterials) { if (mm == null) nullMat++; else mats.Add(mm); }
            }
            int pink = mats.Count(m => m.shader == null || m.shader.name.Contains("Error") || !m.shader.isSupported);
            int missingScripts = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None).Sum(g => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(g));
            sb.AppendLine("  scene: " + rends.Length + " active renderers, " + tris.ToString("N0") + " triangles (all objects), " + subs + " submesh draws before batching, " + mats.Count + " distinct materials, null material slots " + nullMat + ", unsupported/error shaders " + pink + ", missing scripts " + missingScripts);
            sb.AppendLine("  real-time lights: " + Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length + " (1 directional w/ soft shadows, rest point lights without shadows)");

            sb.AppendLine("## Render timing (Edit Mode, Main Camera -> RenderTexture, GPU sync per frame via 1px readback; 60 frames after 10 warm-up)");
            var cam = GameObject.Find("Main Camera").GetComponent<Camera>();
            var fol = cam.GetComponent<CameraFollow>();
            foreach (var (w, h) in new[] { (1920, 1080), (1024, 768) })
            {
                var rt = new RenderTexture(w, h, 24) { antiAliasing = 1 }; var px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                cam.targetTexture = rt; var times = new List<double>();
                for (int f = 0; f < 70; f++)
                {
                    var swt = Stopwatch.StartNew(); cam.Render(); RenderTexture.active = rt; px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); px.Apply(); RenderTexture.active = null; swt.Stop();
                    if (f >= 10) times.Add(swt.Elapsed.TotalMilliseconds);
                }
                cam.targetTexture = null; rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(px);
                times.Sort(); sb.AppendLine("  " + w + "x" + h + ": median " + times[times.Count / 2].ToString("F2") + " ms, p95 " + times[(int)(times.Count * 0.95f)].ToString("F2") + " ms, min " + times[0].ToString("F2") + " ms (≈" + (1000.0 / times[times.Count / 2]).ToString("F0") + " fps render-only)");
            }
            sb.AppendLine("  hardware: GPU " + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ", " + SystemInfo.graphicsMemorySize + " MB); CPU " + SystemInfo.processorType + " x" + SystemInfo.processorCount + "; RAM " + SystemInfo.systemMemorySize + " MB; Unity " + Application.unityVersion + "; URP asset " + AssetDatabase.GetAssetPath(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline) + "; quality " + QualitySettings.names[QualitySettings.GetQualityLevel()]);

            // discard all temporary changes
            EditorSceneManager.OpenScene(CozyWoodlandVisualTestBuilder.ScenePath, OpenSceneMode.Single);
            File.WriteAllText(Shots + "/_validation_results.txt", sb.ToString());
            return sb.ToString();
        }
            // ---------- Gameplay screenshots (Edit Mode; wizard posed with the production idle clip) ----------
        static Vector3 OnGround(Vector3 p, CharacterController self)
        {
            var hs = Physics.RaycastAll(p + Vector3.up * 15f, Vector3.down, 40f).Where(h => h.collider != self && (h.collider.name.StartsWith("CW_Terrain") || h.collider.name.StartsWith("CW_Dais") || h.collider.transform.root.name == "CW_VisualTest" && h.collider.GetComponentInParent<Transform>().name.Contains("Bridge"))).OrderBy(h => h.distance).ToArray();
            if (hs.Length == 0) hs = Physics.RaycastAll(p + Vector3.up * 15f, Vector3.down, 40f).Where(h => h.collider != self).OrderBy(h => h.distance).ToArray();
            if (hs.Length > 0) p.y = hs[0].point.y; return p;
        }

        static string Shot(Camera cam, GameObject player, CharacterController cc, Vector3 pos, Vector3 faceTarget, float yawOffset, float pitch, string file, float distance = 6f)
        {
            cc.enabled = false;
            pos = OnGround(pos, cc); player.transform.position = pos;
            var f = faceTarget - pos; f.y = 0; player.transform.rotation = Quaternion.LookRotation(f.normalized, Vector3.up);
            Physics.SyncTransforms();
            var look = pos + Vector3.up * 1.5f;
            var rot = Quaternion.Euler(pitch, player.transform.eulerAngles.y + yawOffset, 0);
            cam.transform.position = look + rot * new Vector3(0, 0, -distance); cam.transform.LookAt(look);
            return CozyWoodlandVisualTestBuilder.Capture(cam, file, 1920, 1080);
        }

        public static string CaptureGameplay()
        {
            var sb = new StringBuilder();
            EditorSceneManager.OpenScene(CozyWoodlandVisualTestBuilder.ScenePath, OpenSceneMode.Single);
            var player = GameObject.Find("VT_Player_Wizard_TestOnly"); var cc = player.GetComponent<CharacterController>();
            var cam = GameObject.Find("Main Camera").GetComponent<Camera>(); cam.GetComponent<CameraFollow>().enabled = false;
            var anim = player.GetComponentInChildren<Animator>();
            var idle = AssetDatabase.LoadAllAssetsAtPath("Assets/WizardPolyArt/Animations/Idle02.fbx").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
            if (idle != null) { idle.SampleAnimation(anim.gameObject, idle.length * 0.35f); anim.transform.localPosition = Vector3.zero; anim.transform.localRotation = Quaternion.identity; }
            sb.AppendLine("idle clip: " + (idle ? idle.name : "none"));
            Physics.SyncTransforms();
            var portal = GameObject.Find("FinalPortal_V03_VisualOnly").transform.position;
            var paths = LoadPaths();
            // 2. third-person towards portal: point on entrance path ~11 m from portal
            var en = paths["CW_Path_Entrance_North"].c; var pPortal = en.OrderBy(q => Mathf.Abs(Vector3.Distance(new Vector3(q.x, 0, q.z), new Vector3(portal.x, 0, portal.z)) - 11f)).First();
            sb.AppendLine(Shot(cam, player, cc, pPortal, portal, 0f, 4f, "02_ThirdPerson_Wizard_To_Portal.png"));
            // 3. woodland + ancient tree
            var tree = GameObject.Find("CW_Tree_001").transform.position; var toPlaza = portal - tree; toPlaza.y = 0;
            foreach (var ang in new[] { -55f, 55f })
            {
                var pTree = tree + Quaternion.Euler(0, ang, 0) * toPlaza.normalized * 9f;
                sb.AppendLine(Shot(cam, player, cc, pTree, tree, ang > 0 ? 15f : -15f, 4f, "_alt03_" + (ang > 0 ? "p" : "m") + "55.png"));
            }
            // 4. waterfall + pond: walk from the Blender cam-04 ground position toward the plunge pool until the pond bed starts
            var plunge = U(16.22f, 1.12f, -0.12f); var c4 = U(3f, -8.4f, 0f); var dirW = plunge - c4; dirW.y = 0; dirW.Normalize();
            var pPond = c4;
            for (float t = 0; t < 20f; t += 0.25f) { var q = OnGround(c4 + dirW * t, cc); if (q.y < -0.13f) { pPond = c4 + dirW * (t - 1.2f); break; } }
            sb.AppendLine(Shot(cam, player, cc, pPond, plunge, 12f, 9f, "04_Waterfall_Pond.png", 6.5f));
            // 5. bridge + path: wizard at mid-span, facing the plaza
            var br = GameObject.Find("CW_Bridge_Wood").transform; var fwd = Vector3.Dot(br.forward, portal - br.position) > 0 ? br.forward : -br.forward;
            sb.AppendLine(Shot(cam, player, cc, br.position + fwd * 0.21f, br.position + fwd * 10f, 38f, 16f, "05_Bridge_Path.png"));
            // 1. overview: high oblique perspective from the south-south-west
            cc.enabled = false; player.transform.position = OnGround(pPortal, cc); player.transform.rotation = Quaternion.LookRotation(new Vector3(portal.x - pPortal.x, 0, portal.z - pPortal.z));
            var target = new Vector3(-1.5f, 0.5f, -1f);
            cam.transform.position = target + Quaternion.Euler(38f, 160f, 0f) * new Vector3(0, 0, -52f); cam.transform.LookAt(target);
            bool fogWas = RenderSettings.fog; RenderSettings.fog = false; // presentation overview only; scene fog setting unchanged
            sb.AppendLine(CozyWoodlandVisualTestBuilder.Capture(cam, "01_Unity_Overview.png", 1920, 1080));
            RenderSettings.fog = fogWas;
            // 1024x768 framing check for the portal view
            Shot(cam, player, cc, pPortal, portal, 0f, 4f, "_check_1024x768_portal.png");
            var p768 = CozyWoodlandVisualTestBuilder.Capture(cam, "_check_1024x768_portal.png", 1024, 768); sb.AppendLine(p768);
            EditorSceneManager.OpenScene(CozyWoodlandVisualTestBuilder.ScenePath, OpenSceneMode.Single); // discard pose/camera changes
            return sb.ToString();
        }
    }
}
