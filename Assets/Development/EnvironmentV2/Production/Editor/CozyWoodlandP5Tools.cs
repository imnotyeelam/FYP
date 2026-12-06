using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = Fyp.Development.EnvironmentV2.Production.CozyWoodlandProductionBuilder;

namespace Fyp.Development.EnvironmentV2.Production
{
    /// <summary>
    /// P5 technical polish for CozyWoodland_Production.unity, applied incrementally to the CURRENT scene
    /// (the user's manual adjustments are the source of truth; nothing is rebuilt from the P4 layout).
    ///
    /// Apply():
    ///  1. writes a transform snapshot of the scene (once) so preservation can be proven afterwards;
    ///  2. adds Collision/P5_Boundary_Containment: a closed chain of thick BoxColliders along the P1
    ///     boundary line (the P1 wall is a one-sided, zero-thickness mesh facing outward, which the
    ///     CharacterController passes through from inside). The P1 wall is left unchanged;
    ///  3. adds the scene-local CwpThirdPersonCamera to Main Camera (CameraFollow kept, only disabled) and
    ///     P5_Runtime with CwpFallRecovery.
    /// Only objects named P5_* and those two camera component settings are created or changed.
    /// </summary>
    public static partial class CozyWoodlandP5Tools
    {
        public const string ScenePath = "Assets/Scenes/CozyWoodland_Production.unity";
        public const string OutDir = "E:/FYP/LocalBackups/CozyWoodland_Production_P5";
        const string SnapshotFile = OutDir + "/P5_pre_apply_transform_snapshot.txt";
        const string BoundaryRootName = "P5_Boundary_Containment";
        const string RuntimeName = "P5_Runtime";
        const float SegmentLength = 4f, Thickness = 2f, EndOverlap = 0.5f, BelowWall = 3f, AboveWall = 2.5f, MinAboveGround = 4.5f;

        static Transform Root => GameObject.Find("CWP_Production").transform;

        static void RequireScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Leave Play Mode first.");
            if (SceneManager.GetActiveScene().path != ScenePath) throw new System.InvalidOperationException("Open " + ScenePath + " first.");
        }

        // ------------------------------------------------------------------ apply

        [MenuItem("Tools/FYP/Cozy Woodland P5/Apply P5 Fixes (current production scene)")]
        static void ApplyMenu() => Debug.Log(Apply());

        public static string Apply()
        {
            RequireScene();
            Directory.CreateDirectory(OutDir);
            var sb = new StringBuilder();
            if (!File.Exists(SnapshotFile)) sb.AppendLine(WriteSnapshot(SnapshotFile));
            else sb.AppendLine("snapshot kept: " + SnapshotFile);
            var polygon = InstallBoundary(sb);
            InstallRuntime(polygon, sb);
            var scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            sb.AppendLine("scene saved: " + EditorSceneManager.SaveScene(scene));
            return sb.ToString();
        }

        struct Column { public Vector2 xz; public float ymin, ymax; }

        static List<Column> WallColumns()
        {
            var mc = GameObject.Find("P1_COL_Boundary_Wall").GetComponent<MeshCollider>();
            var tr = mc.transform;
            var map = new Dictionary<Vector2Int, Column>();
            foreach (var lv in mc.sharedMesh.vertices)
            {
                var p = tr.TransformPoint(lv);
                var key = new Vector2Int(Mathf.RoundToInt(p.x * 20f), Mathf.RoundToInt(p.z * 20f));
                if (map.TryGetValue(key, out var c)) { c.ymin = Mathf.Min(c.ymin, p.y); c.ymax = Mathf.Max(c.ymax, p.y); }
                else c = new Column { xz = new Vector2(p.x, p.z), ymin = p.y, ymax = p.y };
                map[key] = c;
            }
            return map.Values.OrderBy(c => Mathf.Atan2(c.xz.y, c.xz.x)).ToList();
        }

        /// <summary>Builds the box chain and returns the inner boundary polygon (XZ).</summary>
        static Vector2[] InstallBoundary(StringBuilder sb)
        {
            var cols = WallColumns();
            // break points every ~SegmentLength along the closed line
            var breaks = new List<int> { 0 };
            for (int i = 1; i < cols.Count; i++)
                if ((cols[i].xz - cols[breaks[breaks.Count - 1]].xz).magnitude >= SegmentLength) breaks.Add(i);
            if ((cols[0].xz - cols[breaks[breaks.Count - 1]].xz).magnitude < SegmentLength * 0.5f && breaks.Count > 3) breaks.RemoveAt(breaks.Count - 1);
            var polygon = breaks.Select(i => cols[i].xz).ToArray();
            Vector2 centroid = polygon.Aggregate(Vector2.zero, (a, b) => a + b) / polygon.Length;

            var parent = Root.Find("Collision");
            var old = parent.Find(BoundaryRootName);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var rootGo = new GameObject(BoundaryRootName);
            Undo.RegisterCreatedObjectUndo(rootGo, "P5 boundary");
            rootGo.transform.SetParent(parent, false);
            GameObjectUtility.SetStaticEditorFlags(rootGo, StaticEditorFlags.BatchingStatic);

            float minH = float.MaxValue, maxLen = 0;
            for (int s = 0; s < breaks.Count; s++)
            {
                int i0 = breaks[s], i1 = breaks[(s + 1) % breaks.Count];
                Vector2 a = cols[i0].xz, b = cols[i1].xz;
                float lo = float.MaxValue, hi = float.MinValue;
                for (int k = i0; ; k = (k + 1) % cols.Count) { lo = Mathf.Min(lo, cols[k].ymin); hi = Mathf.Max(hi, cols[k].ymax); if (k == i1) break; }
                lo -= BelowWall; hi += AboveWall;
                Vector2 along = (b - a).normalized, mid = (a + b) * 0.5f;
                Vector2 outward = new Vector2(along.y, -along.x);
                if (Vector2.Dot(outward, mid - centroid) < 0) outward = -outward;
                // at least MinAboveGround over the highest ground just inside this segment (slopes)
                for (int k = 0; k <= 4; k++)
                    foreach (float inset in new[] { 1.5f, 3f, 5f })
                    {
                        Vector2 q = Vector2.Lerp(a, b, k / 4f) - outward * inset;
                        if (GroundAt(new Vector3(q.x, 0, q.y), out var g)) hi = Mathf.Max(hi, g.point.y + MinAboveGround);
                    }
                float len = (b - a).magnitude + 2f * EndOverlap;
                Vector2 c2 = mid + outward * (Thickness * 0.5f);
                var go = new GameObject($"P5_COL_Boundary_{s:000}");
                go.transform.SetParent(rootGo.transform, false);
                go.transform.SetPositionAndRotation(new Vector3(c2.x, (lo + hi) * 0.5f, c2.y), Quaternion.LookRotation(new Vector3(along.x, 0f, along.y), Vector3.up));
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(Thickness, hi - lo, len);
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                minH = Mathf.Min(minH, hi - lo); maxLen = Mathf.Max(maxLen, len);
            }
            sb.AppendLine($"boundary: wall columns={cols.Count}, segments={breaks.Count}, box thickness={Thickness} m, length<={maxLen:F1} m, min height={minH:F1} m (wall bottom -{BelowWall} m, top +{AboveWall} m)");
            return polygon;
        }

        static void InstallRuntime(Vector2[] polygon, StringBuilder sb)
        {
            var cam = GameObject.Find("Main Camera");
            var follow = cam.GetComponent<CameraFollow>();
            var tpc = cam.GetComponent<CwpThirdPersonCamera>();
            if (tpc == null) tpc = Undo.AddComponent<CwpThirdPersonCamera>(cam);
            Undo.RecordObject(tpc, "P5 camera");
            tpc.target = follow.target; tpc.distance = follow.distance; tpc.height = follow.height;
            tpc.sensitivity = follow.sensitivity; tpc.minPitch = follow.minPitch; tpc.maxPitch = follow.maxPitch;
            var water = GameObject.Find("P1_COL_Water_Blockers");
            tpc.ignoredColliders = water != null ? new[] { water.GetComponent<Collider>() } : new Collider[0];
            Undo.RecordObject(follow, "P5 camera");
            follow.enabled = false; // kept on the camera (unchanged script) for comparison/rollback

            var player = follow.target.GetComponent<CharacterController>();
            var old = Root.Find(RuntimeName);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var rt = new GameObject(RuntimeName);
            Undo.RegisterCreatedObjectUndo(rt, "P5 runtime");
            rt.transform.SetParent(Root, false);
            var fr = rt.AddComponent<CwpFallRecovery>();
            fr.player = player;
            fr.movement = player.GetComponent<PlayerMovement>();
            fr.followCamera = tpc;
            var spawn = GameObject.Find("P1_MK_Entrance_Spawn");
            fr.fallbackSpawn = spawn != null ? spawn.transform : null;
            fr.boundary = polygon;
            sb.AppendLine($"camera: CwpThirdPersonCamera on Main Camera (target {tpc.target.name}, distance {tpc.distance}, height {tpc.height}, pitch {tpc.minPitch}..{tpc.maxPitch}); CameraFollow disabled, not removed; ignored colliders: {tpc.ignoredColliders.Length}");
            sb.AppendLine($"recovery: P5_Runtime/CwpFallRecovery, boundary polygon {polygon.Length} points, fallback {(fr.fallbackSpawn ? fr.fallbackSpawn.name : "none")}, kill height {fr.killHeight} m");
        }

        // ------------------------------------------------------------------ snapshot / preservation

        static string Path(Transform t)
        {
            var parts = new List<string>();
            for (var x = t; x != null; x = x.parent) parts.Add(x.name + "#" + x.GetSiblingIndex());
            parts.Reverse();
            return string.Join("/", parts);
        }

        static bool IsP5(Transform t)
        {
            for (var x = t; x != null; x = x.parent) if (x.name.StartsWith("P5_")) return true;
            return false;
        }

        static List<string> SnapshotLines()
        {
            var lines = new List<string>();
            foreach (var g in SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var t in g.GetComponentsInChildren<Transform>(true))
                {
                    if (IsP5(t)) continue;
                    var p = t.position; var r = t.rotation.eulerAngles; var s = t.lossyScale;
                    lines.Add($"{Path(t)}|{p.x:F4},{p.y:F4},{p.z:F4}|{r.x:F3},{r.y:F3},{r.z:F3}|{s.x:F4},{s.y:F4},{s.z:F4}|{(t.gameObject.activeSelf ? 1 : 0)}");
                }
            return lines;
        }

        static string WriteSnapshot(string file)
        {
            var lines = SnapshotLines();
            File.WriteAllLines(file, lines);
            return $"snapshot: {lines.Count} transforms -> {file} (md5 {Md5(lines)})";
        }

        static string Md5(List<string> lines)
        {
            using (var md5 = MD5.Create())
                return System.BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines)))).Replace("-", "").Substring(0, 12).ToLowerInvariant();
        }

        // ------------------------------------------------------------------ validation (edit mode)

        [MenuItem("Tools/FYP/Cozy Woodland P5/Validate P5 (edit mode, writes report)")]
        static void ValidateMenu() => Debug.Log(Validate());

        public static string Validate()
        {
            RequireScene();
            Physics.SyncTransforms();
            var R = new StringBuilder();
            R.AppendLine("CozyWoodland P5 validation (Edit Mode simulation; not a Play Mode test) " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            Preservation(R);
            Boundary(R);
            Recovery(R);
            CameraChecks(R);
            Routes(R);
            MovedObjects(R);
            File.WriteAllText(OutDir + "/_p5_validation_results.txt", R.ToString());
            return R.ToString();
        }

        static void Preservation(StringBuilder R)
        {
            if (!File.Exists(SnapshotFile)) { R.AppendLine("[preserve] no snapshot"); return; }
            var before = File.ReadAllLines(SnapshotFile).ToList(); var now = SnapshotLines();
            var setB = new HashSet<string>(before); var setN = new HashSet<string>(now);
            var changed = before.Where(l => !setN.Contains(l)).ToList();
            var added = now.Where(l => !setB.Contains(l)).ToList();
            R.AppendLine($"[preserve] transforms before={before.Count} now(excl. P5_*)={now.Count} changed/removed={changed.Count} added={added.Count} md5 {Md5(before)} -> {Md5(now)}");
            foreach (var l in changed.Take(10)) R.AppendLine("   was: " + l);
            foreach (var l in added.Take(10)) R.AppendLine("   now: " + l);
        }

        static CharacterController protoCache;
        // Cached: the route walks temporarily deactivate the player, and GameObject.Find skips inactive objects.
        static CharacterController ProtoController()
        {
            if (protoCache == null) protoCache = GameObject.Find("CWP_Player_Wizard_TestOnly").GetComponent<CharacterController>();
            return protoCache;
        }

        static CharacterController NewWalker(out GameObject go)
        {
            var proto = ProtoController();
            go = new GameObject("_P5_Walker");
            var cc = go.AddComponent<CharacterController>();
            cc.height = proto.height; cc.radius = proto.radius; cc.stepOffset = proto.stepOffset;
            cc.slopeLimit = proto.slopeLimit; cc.center = proto.center; cc.skinWidth = proto.skinWidth;
            return cc;
        }

        /// <summary>Highest non-trigger surface below (60 m), ignoring CharacterControllers and the P5 boundary boxes.</summary>
        static bool GroundAt(Vector3 p, out RaycastHit hit)
        {
            hit = default; bool found = false;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, 60f, p.z), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider is CharacterController || h.collider is CapsuleCollider || h.collider.name.StartsWith("P5_COL_Boundary")) continue; // capsules = tree trunks
                if (!found || h.point.y > hit.point.y) { hit = h; found = true; }
            }
            return found;
        }

        static void Place(CharacterController cc, Vector3 p)
        {
            cc.enabled = false; cc.transform.position = p + Vector3.up * 0.05f; cc.enabled = true; Physics.SyncTransforms();
        }

        static void Boundary(StringBuilder R)
        {
            var fr = Object.FindFirstObjectByType<CwpFallRecovery>();
            var poly = fr.boundary;
            var boxes = Root.Find("Collision/" + BoundaryRootName).GetComponentsInChildren<BoxCollider>();
            // 1. continuity: horizontal rays from 2 m inside, every ~1 m, at 0.3 / 1.0 / 1.9 / 3.0 m above ground
            int rays = 0, missed = 0; var missAt = new List<string>();
            var walker = NewWalker(out var wgo);
            int walks = 0, escaped = 0, slides = 0, slideEsc = 0; var escAt = new List<string>();
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length];
                Vector2 along = (b - a).normalized; Vector2 inward = new Vector2(-along.y, along.x);
                if (fr.OutsideBy(new Vector3((a.x + b.x) * 0.5f + inward.x, 0, (a.y + b.y) * 0.5f + inward.y)) > 0) inward = -inward;
                Vector3 outDir = new Vector3(-inward.x, 0, -inward.y);
                int n = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude));
                for (int k = 0; k < n; k++)
                {
                    Vector2 q = Vector2.Lerp(a, b, (k + 0.5f) / n) + inward * 2f;
                    if (!GroundAt(new Vector3(q.x, 0, q.y), out var g)) continue;
                    foreach (float h in new[] { 0.3f, 1.0f, 1.9f, 3.0f })
                    {
                        rays++;
                        bool hit = boxes.Any(bc => bc.Raycast(new Ray(g.point + Vector3.up * h, outDir), out _, 6f));
                        if (!hit) { missed++; if (missAt.Count < 8) missAt.Add($"({q.x:F1},{q.y:F1}) h={h}"); }
                    }
                }
                // 2. walk straight out at running speed, from 4 m inside
                Vector2 m2 = (a + b) * 0.5f + inward * 4f;
                if (GroundAt(new Vector3(m2.x, 0, m2.y), out var gm))
                {
                    walks++; Place(walker, gm.point);
                    for (int s = 0; s < 120; s++) walker.Move(outDir * 0.117f + Vector3.down * 0.1f);
                    if (fr.OutsideBy(walker.transform.position) > 0.05f) { escaped++; if (escAt.Count < 8) escAt.Add("straight " + walker.transform.position.ToString("F1")); }
                    // 3. slide along the wall while pushing outward (finds seams between boxes)
                    slides++; Place(walker, gm.point);
                    Vector3 tang = new Vector3(along.x, 0, along.y);
                    for (int s = 0; s < 260; s++) walker.Move((outDir * 0.6f + tang * 0.8f).normalized * 0.117f + Vector3.down * 0.1f);
                    if (fr.OutsideBy(walker.transform.position) > 0.05f) { slideEsc++; if (escAt.Count < 8) escAt.Add("slide " + walker.transform.position.ToString("F1")); }
                }
            }
            Object.DestroyImmediate(wgo); Physics.SyncTransforms();
            // 4. wall height above the highest ground just inside
            float minClear = float.MaxValue;
            foreach (var bc in boxes)
            {
                var t = bc.transform;
                Vector3 sa = t.position + t.right * (Thickness * 0.5f + 1f), sb2 = t.position - t.right * (Thickness * 0.5f + 1f);
                Vector3 inner = fr.OutsideBy(sa) < fr.OutsideBy(sb2) ? sa : sb2; // 1 m inside the inner face
                if (GroundAt(inner, out var g2)) minClear = Mathf.Min(minClear, t.position.y + bc.size.y * 0.5f - g2.point.y);
            }
            R.AppendLine($"[boundary] boxes={boxes.Length} polygon={poly.Length} pts; inside rays={rays} missed={missed} {string.Join(" ", missAt)}");
            R.AppendLine($"[boundary] CharacterController walks: straight-out={walks} escaped={escaped}; slide-along={slides} escaped={slideEsc} {string.Join(" ", escAt)}; min box top above inner ground={minClear:F2} m");
        }

        static void Recovery(StringBuilder R)
        {
            var fr = Object.FindFirstObjectByType<CwpFallRecovery>();
            var spawn = fr.fallbackSpawn ? fr.fallbackSpawn.position : Vector3.zero;
            float sIn = fr.OutsideBy(spawn), far = fr.OutsideBy(new Vector3(0, 0, 90)), corner = fr.OutsideBy(new Vector3(64, 0, 64));
            bool spawnGround = GroundAt(spawn, out var g);
            R.AppendLine($"[recovery] wired: player={(fr.player ? fr.player.name : "NULL")} movement={(fr.movement ? "ok" : "NULL")} camera={(fr.followCamera ? "ok" : "NULL")} fallback={(fr.fallbackSpawn ? fr.fallbackSpawn.name : "NULL")} killHeight={fr.killHeight}");
            R.AppendLine($"[recovery] polygon test: spawn {sIn:F1} m (inside<0), (0,0,90) {far:F1} m, corner (64,64) {corner:F1} m; spawn ground={(spawnGround ? g.collider.name + " gap " + (spawn.y - g.point.y).ToString("F2") : "NONE")}; lowest heightfield y={Root.GetComponentsInChildren<TerrainCollider>().Select(t => t.bounds.min.y).DefaultIfEmpty(0).Min():F2}");
        }

        static void CameraChecks(StringBuilder R)
        {
            var cam = Object.FindFirstObjectByType<CwpThirdPersonCamera>();
            var follow = cam.GetComponent<CameraFollow>();
            var fr = Object.FindFirstObjectByType<CwpFallRecovery>();
            var player = cam.target; var proto = player.GetComponent<CharacterController>();
            // test positions: 5 m grid inside the boundary + positions hugging structural colliders and trunks
            var pts = new List<Vector3>();
            for (float x = -78; x <= 78; x += 5f)
                for (float z = -78; z <= 78; z += 5f)
                    if (fr.OutsideBy(new Vector3(x, 0, z)) < -1.5f && StandAt(new Vector3(x, 0, z), proto, out var p)) pts.Add(p);
            int grid = pts.Count;
            var structural = Root.Find("Collision").GetComponentsInChildren<Collider>().Where(c => c is BoxCollider && !c.name.StartsWith("P5_") && c.bounds.size.y > 1f)
                .Concat(Root.Find("Environment").GetComponentsInChildren<CapsuleCollider>().Where((c, i) => i % 3 == 0))
                .Concat(Root.Find("Environment").GetComponentsInChildren<MeshCollider>().Where(c => c.convex && c.bounds.size.y > 1.2f));
            foreach (var c in structural)
            {
                var bc = c.bounds.center; float r = Mathf.Max(c.bounds.extents.x, c.bounds.extents.z) + 0.7f;
                for (int k = 0; k < 4; k++)
                {
                    var d = Quaternion.Euler(0, k * 90 + 45, 0) * Vector3.forward;
                    var q = new Vector3(bc.x, 0, bc.z) + d * r;
                    if (fr.OutsideBy(q) < -1.5f && StandAt(q, proto, out var p)) pts.Add(p);
                }
            }
            // Drop positions under a water surface (stream bed, pond, below the bridge): the water blockers keep the
            // player out of them. Temporary colliders copy the water meshes and are removed before any camera query.
            int beforeWater = pts.Count;
            var temps = new List<GameObject>();
            foreach (var mr in Root.Find("Environment").GetComponentsInChildren<MeshRenderer>())
            {
                if (mr.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                var mf = mr.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                var tgo = new GameObject("_P5_tmp_water"); tgo.hideFlags = HideFlags.HideAndDontSave;
                tgo.transform.SetPositionAndRotation(mr.transform.position, mr.transform.rotation); tgo.transform.localScale = mr.transform.lossyScale;
                tgo.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; temps.Add(tgo);
            }
            Physics.SyncTransforms();
            var waterCols = new HashSet<Collider>(temps.Select(t => t.GetComponent<Collider>()));
            pts = pts.Where(p => !Physics.RaycastAll(p + Vector3.up * 30f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore).Any(h => waterCols.Contains(h.collider) && h.point.y > p.y + 0.05f)).ToList();
            foreach (var t in temps) Object.DestroyImmediate(t);
            Physics.SyncTransforms();
            int waterSkipped = beforeWater - pts.Count;
            int oldUnder = 0, oldInside = 0, newUnder = 0, newInside = 0, newLos = 0, obstructed = 0, evals = 0;
            var bad = new List<string>();
            float[] pitches = { follow.minPitch, 0f, 20f, 45f, follow.maxPitch };
            foreach (var p in pts)
                for (int y = 0; y < 360; y += 30)
                    foreach (var pitch in pitches)
                    {
                        evals++;
                        var pivot = p + Vector3.up * cam.height;
                        var oldPos = pivot + Quaternion.Euler(pitch, y, 0) * new Vector3(0, 0, -follow.distance);
                        if (BelowGround(oldPos, cam)) oldUnder++;
                        else if (InsideObstacle(oldPos, cam)) oldInside++;
                        var np = cam.EvaluatePose(p, y, pitch, out bool obs);
                        if (obs) obstructed++;
                        bool under = BelowGround(np, cam), inside = InsideObstacle(np, cam);
                        bool los = Physics.Linecast(np, pivot, out var lh, ~0, QueryTriggerInteraction.Ignore) && cam.IsObstacle(lh.collider);
                        if (under) newUnder++; if (inside) newInside++; if (los) newLos++;
                        if ((under || inside || los) && bad.Count < 10) bad.Add($"target {p:F1} yaw {y} pitch {pitch} cam {np:F2} under={under} inside={inside} los={(los ? lh.collider.name : "-")}");
                    }
            R.AppendLine($"[camera] positions={pts.Count} (grid {grid} + beside structures/trunks, minus {waterSkipped} under water surfaces), poses={evals} (12 yaws x 5 pitches)");
            R.AppendLine($"[camera] old CameraFollow: near plane under ground={oldUnder} ({100f * oldUnder / evals:F1}%), inside obstacle={oldInside} ({100f * oldInside / evals:F1}%)");
            R.AppendLine($"[camera] new CwpThirdPersonCamera: under ground={newUnder}, inside obstacle={newInside}, line of sight blocked={newLos}; shortened by obstacle/ground={obstructed} ({100f * obstructed / evals:F1}%)");
            foreach (var s in bad) R.AppendLine("   " + s);
        }

        static bool StandAt(Vector3 xz, CharacterController proto, out Vector3 p)
        {
            p = default;
            if (!GroundAt(xz, out var g) || g.normal.y < 0.7f || g.collider is CharacterController) return false;
            p = g.point;
            Vector3 a = p + Vector3.up * (proto.radius + 0.1f), b = p + Vector3.up * (proto.height - proto.radius);
            return !Physics.OverlapCapsule(a, b, proto.radius, ~0, QueryTriggerInteraction.Ignore).Any(c => !(c is CharacterController));
        }

        static bool BelowGround(Vector3 camPos, CwpThirdPersonCamera cam)
        {
            // near plane reaches the ground: the ground directly under/at the camera is within 0.05 m above or higher
            var hits = Physics.RaycastAll(camPos + Vector3.up * 3f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
                if (h.collider is TerrainCollider && h.point.y > camPos.y - 0.05f && h.point.y < camPos.y + 3f)
                {
                    // only surfaces that are ground (upward facing) and that the camera is under
                    if (h.normal.y > 0.3f) return true;
                }
            return false;
        }

        static bool InsideObstacle(Vector3 camPos, CwpThirdPersonCamera cam) =>
            Physics.OverlapSphere(camPos, 0.12f, ~0, QueryTriggerInteraction.Ignore).Any(c => cam.IsObstacle(c) && !(c is TerrainCollider));

        [System.Serializable] class PathEntry { public string name; public float[] pts; }
        [System.Serializable] class PathFile { public PathEntry[] paths; }

        static Vector3 Marker(string name) => GameObject.Find(name).transform.position;

        static void Routes(StringBuilder R)
        {
            var file = JsonUtility.FromJson<PathFile>(File.ReadAllText("Assets/Development/EnvironmentV2/Production/Data/cwp_paths.json"));
            var paths = file.paths.ToDictionary(p => p.name, p => Enumerable.Range(0, p.pts.Length / 3).Select(i => B.B2U(p.pts[i * 3], p.pts[i * 3 + 1], p.pts[i * 3 + 2])).ToList());
            var player = GameObject.Find("CWP_Player_Wizard_TestOnly");
            var sp = player.transform.position;
            var dais = B.B2U(0, 4.5f, 0); var plazaS = B.B2U(0, -6f, 0);
            var routes = new Dictionary<string, List<Vector3>>();
            var ent = paths["P1_Path_Entrance"];
            int si = ent.Select((v, i) => (d: Vector3.Distance(v, sp), i)).OrderBy(x => x.d).First().i;
            routes["Spawn->Bridge->Plaza->Dais"] = ent.Skip(si).Concat(new[] { plazaS, B.B2U(0, -2f, 0), dais }).ToList();
            foreach (var s in new[] { "Skyward", "Tidewell", "Sealed" })
            {
                var st = Marker("P2_MK_" + s + "_TeleportStone"); var ar = Marker("P2_MK_" + s + "_PlayerArrival");
                var front = st + (ar - st).normalized * 2.6f;
                routes["Dais->" + s + " entrance->stone front"] = new[] { dais, B.B2U(0, 1.5f, 0) }.Concat(paths["P1_Path_" + s]).Concat(new[] { Marker("P2_MK_" + s + "_ApproachDirection"), ar, front }).ToList();
            }
            routes["Dais->AncientTree clearing"] = new[] { dais, B.B2U(0, 1.5f, 0) }.Concat(paths["P1_Path_AncientTree"]).Concat(new[] { B.B2U(-28f, 30f, 0) }).ToList();
            routes["Plaza ring (r 13 m, crosses moved apron)"] = Enumerable.Range(0, 33).Select(i => B.B2U(13f * Mathf.Cos(i * Mathf.PI / 16f), 12f + 13f * Mathf.Sin(i * Mathf.PI / 16f), 0)).ToList();
            player.SetActive(false); Physics.SyncTransforms();
            try { foreach (var kv in routes) R.AppendLine("[walk] " + kv.Key + ": " + Walk(kv.Value)); }
            finally { player.SetActive(true); Physics.SyncTransforms(); }
        }

        static string Walk(List<Vector3> pts)
        {
            var cc = NewWalker(out var go);
            GroundAt(pts[0], out var g0); Place(cc, g0.point + Vector3.up * 0.05f);
            float maxDrop = 0, maxClimb = 0, dist = 0; string blocked = null; int wp = 1; float vy = 0; int guard = 0;
            float lastY = go.transform.position.y;
            while (wp < pts.Count && guard++ < 40000)
            {
                var pos = go.transform.position; var to = pts[wp] - pos; to.y = 0;
                if (to.magnitude < 0.35f) { wp++; continue; }
                vy = cc.isGrounded ? -1f : Mathf.Max(vy - 0.4f, -8f);
                cc.Move(to.normalized * 0.12f + Vector3.up * vy * 0.02f);
                var after = go.transform.position; var moved = after - pos; moved.y = 0; dist += moved.magnitude;
                if (cc.isGrounded) { float dy = after.y - lastY; maxClimb = Mathf.Max(maxClimb, dy); maxDrop = Mathf.Max(maxDrop, -dy); lastY = after.y; }
                if (moved.magnitude < 0.01f)
                {
                    cc.Move(Vector3.Cross(Vector3.up, to.normalized) * 0.12f); cc.Move(to.normalized * 0.12f);
                    var a2 = go.transform.position - after; a2.y = 0;
                    if (a2.magnitude < 0.02f)
                    {
                        var hits = Physics.OverlapSphere(after + Vector3.up * 0.6f + to.normalized * 0.45f, 0.4f, ~0, QueryTriggerInteraction.Ignore).Where(c => c != cc).Select(c => c.name).Distinct();
                        blocked = $"BLOCKED at {after:F1} by [{string.Join(",", hits)}]"; break;
                    }
                }
            }
            var end = go.transform.position; Object.DestroyImmediate(go); Physics.SyncTransforms();
            return (blocked ?? "reached") + $" dist={dist:F0} m, max step-up={maxClimb:F2} m, max drop={maxDrop:F2} m, end {end:F1}";
        }

        /// <summary>User-moved placements (vs the P4 layout): collider attachment and ground contact.</summary>
        static void MovedObjects(StringBuilder R)
        {
            var lay = JsonUtility.FromJson<B.Layout>(File.ReadAllText("Assets/Development/EnvironmentV2/Production/Data/cwp_layout.json"));
            var env = Root.Find("Environment");
            var byName = new Dictionary<string, Transform>();
            foreach (var t in env.GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            var tmp = new GameObject("_P5_tmp").transform;
            int moved = 0, withColliders = 0, colMisaligned = 0, floating = 0, buried = 0; var notes = new List<string>();
            try
            {
                foreach (var p in lay.placements)
                {
                    if (!byName.TryGetValue(p.name, out var t)) continue;
                    B.ApplyBlenderMatrix(tmp, p.m);
                    if (Vector3.Distance(tmp.position, t.position) < 0.01f && Quaternion.Angle(tmp.rotation, t.rotation) < 0.5f) continue;
                    moved++;
                    var rends = t.GetComponentsInChildren<MeshRenderer>().Where(r => !r.name.EndsWith("_LOD1")).ToList();
                    if (rends.Count == 0) continue;
                    var rb = rends[0].bounds; foreach (var r in rends) rb.Encapsulate(r.bounds);
                    var cols = t.GetComponentsInChildren<Collider>();
                    if (cols.Length > 0)
                    {
                        withColliders++;
                        foreach (var c in cols)
                        {
                            float d = Vector3.Distance(new Vector3(c.bounds.center.x, 0, c.bounds.center.z), new Vector3(rb.center.x, 0, rb.center.z));
                            if (d > 0.3f) { colMisaligned++; notes.Add($"collider offset {p.name} {d:F2} m"); }
                        }
                    }
                    // ground contact of the visual base vs walkable ground under its centre (other colliders on the object ignored)
                    var hits = Physics.RaycastAll(new Vector3(rb.center.x, 60, rb.center.z), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore).Where(h => !h.collider.transform.IsChildOf(t)).OrderByDescending(h => h.point.y).ToList();
                    if (hits.Count == 0) { notes.Add("no ground under " + p.name); continue; }
                    float gap = rb.min.y - hits[0].point.y;
                    if (gap > 0.08f) { floating++; notes.Add($"floating {p.name} base {gap:F2} m above {hits[0].collider.name}"); }
                    else if (rb.max.y < hits[0].point.y - 0.01f) { buried++; notes.Add($"buried {p.name} top {rb.max.y - hits[0].point.y:F2} m"); }
                }
            }
            finally { Object.DestroyImmediate(tmp.gameObject); }
            R.AppendLine($"[moved] user-moved placements={moved}, with colliders={withColliders}, collider misaligned={colMisaligned}, floating >8 cm={floating}, fully buried={buried}");
            foreach (var n in notes.Take(20)) R.AppendLine("   " + n);
        }
    }
}
