// TEMPORARY, editor-only test helpers for Region_MagicFarm in CozyWoodland_Production.unity.
// - Play Mode teleport of the existing test player between the Main Hub and the Magic Farm. Teleporting also
//   switches which region's CwpFallRecovery runs, so the hub recovery never acts on a player in the farm
//   (a minimal stand-in for the later region manager; see the integration report).
// - Edit Mode validation of the assembled region (writes a report to LocalBackups only; changes no scene object).
// Nothing here grants progression or touches gameplay. Remove or replace during gameplay migration.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = Fyp.Development.EnvironmentV2.Production.CozyWoodlandProductionBuilder;
using F = Fyp.Development.EnvironmentV2.Production.MagicFarm.MagicFarmRegionBuilder;

namespace Fyp.Development.EnvironmentV2.Production.MagicFarm
{
    public static class MagicFarmTestTools
    {
        const string Menu = "Tools/FYP/Magic Farm (Test Only)/";

        // ------------------------------------------------------------------ Play Mode teleport
        [MenuItem(Menu + "Teleport Player to Magic Farm")] static void ToFarm() => Teleport(true);
        [MenuItem(Menu + "Teleport Player to Main Hub")] static void ToHub() => Teleport(false);
        [MenuItem(Menu + "Teleport Player to Magic Farm", true)] [MenuItem(Menu + "Teleport Player to Main Hub", true)]
        static bool CanTeleport() => EditorApplication.isPlaying;

        static CwpFallRecovery HubRecovery() => GameObject.Find("CWP_Production/P5_Runtime")?.GetComponent<CwpFallRecovery>();
        static CwpFallRecovery FarmRecovery() => GameObject.Find(F.RegionName + "/TestOnly/" + F.RecoveryName)?.GetComponent<CwpFallRecovery>();

        public static void Teleport(bool toFarm)
        {
            var hub = HubRecovery(); var farm = FarmRecovery();
            if (hub == null || farm == null) { Debug.LogError("Magic Farm test teleport: hub or farm recovery not found."); return; }
            var cc = hub.player; var from = toFarm ? hub : farm; var to = toFarm ? farm : hub;
            Vector3 dest; Quaternion rot;
            if (toFarm)
            {
                var mk = GameObject.Find(F.RegionName + "/Markers_GameplayMigration/FARM_MK_PlayerArrival").transform;
                dest = mk.position; rot = Quaternion.LookRotation(Vector3.forward);
            }
            else
            {
                dest = hub.fallbackSpawn.position;
                var look = new Vector3(0f, 0f, -12f) - dest; look.y = 0f; rot = Quaternion.LookRotation(look);   // as the hub builder's spawn
            }
            from.enabled = false;   // the old region's recovery must not see the player leave its boundary
            cc.enabled = false; cc.transform.SetPositionAndRotation(dest + Vector3.up * 0.05f, rot); cc.enabled = true;
            Physics.SyncTransforms();
            if (hub.movement != null) hub.movement.ResetVerticalVelocity();
            if (hub.followCamera != null) { hub.followCamera.ResetBehindTarget(); hub.followCamera.SnapToTarget(); }
            to.enabled = true;
            Debug.Log($"Magic Farm test teleport: player moved to {(toFarm ? "Magic Farm" : "Main Hub")} at {dest:F1}; active fall recovery: {to.name}.");
        }

        // ------------------------------------------------------------------ Edit Mode validation
        [MenuItem(Menu + "Validate Region (writes report only)")] static void ValidateMenu() => Debug.Log(Validate());

        public static string Validate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Leave Play Mode first.");
            var R = new StringBuilder(); var root = GameObject.Find(F.RegionName).transform; var lay = F.Load();
            Physics.SyncTransforms();
            // 1. dependencies
            var rends = root.GetComponentsInChildren<Renderer>(true);
            int nullMats = rends.Count(r => r.sharedMaterials.Any(m => m == null));
            int missScripts = root.GetComponentsInChildren<Transform>(true).Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
            int missMeshes = root.GetComponentsInChildren<MeshFilter>(true).Count(f => f.sharedMesh == null);
            int brokenPrefabs = root.GetComponentsInChildren<Transform>(true).Count(t => PrefabUtility.IsPrefabAssetMissing(t.gameObject));
            int envCount = root.Find("Environment").GetComponentsInChildren<Transform>(true).Count(t => PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject));
            R.AppendLine($"[deps] environment instances={envCount}/{lay.placements.Length}, renderers={rends.Length}, null materials={nullMats}, missing meshes={missMeshes}, missing scripts={missScripts}, missing prefab assets={brokenPrefabs}");
            // 2. crops
            var expect = new Dictionary<int, int[]> { { 1, new[] { 1, 3, 4, 7, 9 } }, { 2, new[] { 2, 5, 6, 8, 10 } }, { 3, new[] { 1, 2, 6, 9, 10 } } };
            var field = root.Find("Gameplay_Placeholders/HarvestField_Placeholder"); int soil = 0, carrots = 0; bool distOk = true; var pitchErr = 0f;
            for (int r = 1; r <= 3; r++)
                for (int p = 1; p <= 10; p++)
                {
                    var plot = field.Find($"Row{r:00}/Plot{p:00}"); if (plot == null || plot.Find("Soil") == null) { distOk = false; continue; }
                    soil++; bool has = plot.Find("Carrot") != null; if (has) carrots++;
                    if (has != expect[r].Contains(p)) distOk = false;
                    var local = plot.position - F.Origin;
                    pitchErr = Mathf.Max(pitchErr, Mathf.Abs(local.x - (-9.9f + 2.2f * (p - 1))), Mathf.Abs(local.z - new[] { -1.8f, 1.0f, 3.8f }[r - 1]));
                }
            R.AppendLine($"[crops] Row01..03/Plot01..10/Soil = {soil}/30, carrots = {carrots}/15, distribution matches = {distOk}, max plot position error = {pitchErr:F3} m");
            // 3. regional overlap
            Bounds Union(IEnumerable<Renderer> rs) { var b = new Bounds(); bool first = true; foreach (var r in rs) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); } return b; }
            var hubB = Union(GameObject.Find("CWP_Production").GetComponentsInChildren<Renderer>(true)); var farmB = Union(rends);
            R.AppendLine($"[overlap] hub renderer bounds {hubB.min:F0}..{hubB.max:F0}; farm {farmB.min:F0}..{farmB.max:F0}; intersect = {hubB.Intersects(farmB)}; gap X = {farmB.min.x - hubB.max.x:F0} m, gap Z = {farmB.min.z - hubB.max.z:F0} m");
            R.AppendLine($"[hub] signature {F.HubSignature()}");
            // 4. simulation camera
            SimCamera(R, root);
            // 5. walkability + containment
            Walk(R, root);
            File.WriteAllText(F.OutDir + "/farm_validation_results.txt", R.ToString());
            return R.ToString();
        }

        static void SimCamera(StringBuilder R, Transform root)
        {
            var camGo = root.Find("Markers_GameplayMigration/FARM_MK_SimCamera"); var cam = camGo.GetComponent<Camera>();
            var field = root.Find("Gameplay_Placeholders/HarvestField_Placeholder");
            var targets = new List<(string, Vector3)>();
            foreach (var soil in field.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Soil"))
            {
                var c = soil.position + Vector3.up * 0.09f; string n = soil.parent.parent.name + "/" + soil.parent.name;
                targets.Add((n, c)); foreach (var dx in new[] { -0.8f, 0.8f }) foreach (var dz in new[] { -0.8f, 0.8f }) targets.Add((n + " corner", c + new Vector3(dx, 0, dz)));
                if (soil.parent.Find("Carrot")) targets.Add((n + " raised carrot", soil.parent.position + new Vector3(0.03f, 1.81f, 0.02f)));
                var num = soil.parent.Find("PlotNumber"); if (num) targets.Add((n + " number", num.position));
            }
            var bd = root.Find("Gameplay_Placeholders/StatusBoard_Placeholder/Backdrop");
            foreach (var sx in new[] { -0.5f, 0.5f }) foreach (var sy in new[] { -0.5f, 0.5f }) targets.Add(("board corner", bd.TransformPoint(new Vector3(sx, sy, 0))));
            // temporary colliders on environment renderers inside the camera's view region (removed below)
            var temp = new List<Component>();
            foreach (var mf in root.Find("Environment").GetComponentsInChildren<MeshFilter>(true))
            {
                var l = mf.transform.position - F.Origin; if (Mathf.Abs(l.x) > 30 || l.z < -25 || l.z > 14) continue;
                if (mf.GetComponent<Collider>()) continue; var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; temp.Add(mc);
            }
            var placeholderCols = root.Find("Gameplay_Placeholders").GetComponentsInChildren<Collider>(true).Where(c => c.enabled).ToList();
            foreach (var c in placeholderCols) c.enabled = false;
            var boundary = root.Find("Collision").GetComponentsInChildren<Collider>(true).ToList(); foreach (var c in boundary) c.enabled = false;
            Physics.SyncTransforms();
            try
            {
                foreach (var (fov, w, h) in new[] { (52f, 1920, 1080), (66f, 1024, 768) })
                {
                    cam.fieldOfView = fov; cam.aspect = cam.rect.width * w / h;
                    int outN = 0, blocked = 0; var ex = new List<string>();
                    foreach (var (n, p) in targets)
                    {
                        var v = cam.WorldToViewportPoint(p);
                        if (v.z <= 0 || v.x < 0.01f || v.x > 0.99f || v.y < 0.01f || v.y > 0.99f) { outN++; if (ex.Count < 5) ex.Add("out:" + n); continue; }
                        var d = p - cam.transform.position;
                        if (Physics.Raycast(cam.transform.position, d.normalized, out var hit, d.magnitude - 0.12f, ~0, QueryTriggerInteraction.Ignore)) { blocked++; if (ex.Count < 5) ex.Add("blocked:" + n + " by " + hit.collider.name); }
                    }
                    R.AppendLine($"[simcam {w}x{h} FOV {fov}, left {cam.rect.width:P0} viewport] targets={targets.Count} outside={outN} blocked={blocked} {string.Join(" ", ex)}");
                    cam.ResetAspect();
                    B.Capture(cam, $"../MagicFarm_Integration/Unity_SimCamera_{w}x{h}.png", w, h);
                }
            }
            finally
            {
                foreach (var c in temp) Object.DestroyImmediate(c);
                foreach (var c in placeholderCols) c.enabled = true; foreach (var c in boundary) c.enabled = true;
                cam.fieldOfView = 52f; cam.ResetAspect(); Physics.SyncTransforms();
            }
        }

        // reachability flood fill (1 m grid) with a CharacterController using the test player's settings
        static void Walk(StringBuilder R, Transform root)
        {
            var player = GameObject.Find("CWP_Player_Wizard_TestOnly").GetComponent<CharacterController>();
            var go = new GameObject("_FarmWalker"); go.transform.position = F.Origin + Vector3.up * 50f;
            var cc = go.AddComponent<CharacterController>(); cc.height = player.height; cc.radius = player.radius; cc.center = player.center;
            cc.stepOffset = player.stepOffset; cc.slopeLimit = player.slopeLimit; cc.skinWidth = player.skinWidth;
            var poly = F.BoundaryLocal();
            float Outside(Vector3 w)
            {
                var q = new Vector2(w.x - F.Origin.x, w.z - F.Origin.z); bool inside = false; float near = float.MaxValue;
                for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                {
                    Vector2 a = poly[i], b = poly[j];
                    if ((a.y > q.y) != (b.y > q.y) && q.x < (b.x - a.x) * (q.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
                    var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude); near = Mathf.Min(near, (a + ab * t - q).magnitude);
                }
                return inside ? -near : near;
            }
            bool Ground(Vector3 xz, out Vector3 g)
            {
                g = xz;
                foreach (var h in Physics.RaycastAll(new Vector3(xz.x, 80f, xz.z), Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                { if (h.collider is CharacterController) continue; g = h.point; return true; }
                return false;
            }
            const int X0 = -50, X1 = 50, Z0 = -45, Z1 = 50; int nz = Z1 - Z0 + 1;
            var reached = new Dictionary<int, Vector3>(); var queue = new Queue<int>();
            int escaped = 0; float maxOut = float.MinValue; var escWhere = new List<string>();
            try
            {
                var seed = GameObject.Find(F.RegionName + "/Markers_GameplayMigration/FARM_MK_PlayerArrival").transform.position;
                go.SetActive(false); Ground(seed, out var s0); go.SetActive(true);
                int k0 = (Mathf.RoundToInt(seed.x - F.Origin.x) - X0) * nz + (Mathf.RoundToInt(seed.z - F.Origin.z) - Z0);
                reached[k0] = s0; queue.Enqueue(k0);
                while (queue.Count > 0)
                {
                    int k = queue.Dequeue(); int i = k / nz, j = k % nz; var from = reached[k];
                    for (int di = -1; di <= 1; di++)
                        for (int dj = -1; dj <= 1; dj++)
                        {
                            int ni = i + di, nj = j + dj; if ((di == 0 && dj == 0) || ni < 0 || nj < 0 || ni > X1 - X0 || nj > Z1 - Z0) continue;
                            int nk = ni * nz + nj; if (reached.ContainsKey(nk)) continue;
                            var target = F.Origin + new Vector3(X0 + ni, 0, Z0 + nj);
                            cc.enabled = false; go.transform.position = from + Vector3.up * 0.02f; cc.enabled = true;
                            for (int step = 0; step < 16; step++)
                            {
                                var to = target - go.transform.position; to.y = 0; if (to.magnitude < 0.1f) break;
                                cc.Move(to.normalized * Mathf.Min(0.117f, to.magnitude) + Vector3.down * 0.1f);
                            }
                            var e = go.transform.position;
                            if (new Vector2(e.x - target.x, e.z - target.z).magnitude > 0.35f) continue;
                            reached[nk] = e; float o = Outside(e); maxOut = Mathf.Max(maxOut, o);
                            if (o > 0f) { escaped++; if (escWhere.Count < 6) escWhere.Add((e - F.Origin).ToString("F1")); continue; }
                            queue.Enqueue(nk);
                        }
                }
            }
            finally { Object.DestroyImmediate(go); Physics.SyncTransforms(); }
            R.AppendLine($"[walk] reachable cells={reached.Count}; cells beyond the boundary line={escaped} (max {maxOut:F2} m outside; boxes are 2 m thick) {string.Join(" ", escWhere)}");
            var dests = new (string, Vector2)[] {
                ("arrival", new Vector2(0, -11)), ("harvest console front", new Vector2(-3, -7.6f)), ("guide lectern front", new Vector2(-7.5f, -9.4f)),
                ("return stone front", new Vector2(6.5f, -12.6f)), ("plaza sign / Magic Farm sign", new Vector2(-2.6f, -16.5f)), ("bench", new Vector2(2.6f, -17.5f)),
                ("south gate", new Vector2(0, -4.6f)), ("field centre (Row02)", new Vector2(0, 1.0f)), ("field Row03 Plot10", new Vector2(9.9f, 3.8f)),
                ("west gate", new Vector2(-13.5f, 1.1f)), ("shelter interior", new Vector2(-20, -2)), ("wheelbarrow / shelter yard", new Vector2(-16, -4.5f)),
                ("well", new Vector2(19.5f, -6.2f)), ("scarecrow / north loop", new Vector2(12, 10)), ("north path behind board", new Vector2(0, 10.5f)),
                ("orchard path", new Vector2(22, 14)) };
            var missing = new List<string>();
            foreach (var (n, p) in dests)
            {
                var w = F.Origin + new Vector3(p.x, 0, p.y);
                if (!reached.Values.Any(r => new Vector2(r.x - w.x, r.z - w.z).magnitude < 1.3f)) missing.Add(n);
            }
            R.AppendLine($"[walk] key destinations reachable: {dests.Length - missing.Count}/{dests.Length}" + (missing.Count > 0 ? " MISSING: " + string.Join(", ", missing) : ""));
            // fence: field reachable only through the gates (walk straight at the fence from outside)
            int crossed = 0; var crossWhere = new List<string>();
            var w2 = new GameObject("_FenceWalker"); var c2 = w2.AddComponent<CharacterController>();
            c2.height = player.height; c2.radius = player.radius; c2.center = player.center; c2.stepOffset = player.stepOffset; c2.slopeLimit = player.slopeLimit;
            try
            {
                var tests = new List<(Vector3, Vector3)>();
                foreach (var x in new[] { -11f, -7f, -4f, 4f, 8f, 12f }) { tests.Add((new Vector3(x, 0, -6.5f), Vector3.forward)); tests.Add((new Vector3(x, 0, 10.5f), Vector3.back)); }
                foreach (var z in new[] { -3f, -1f, 4f, 7f }) { tests.Add((new Vector3(-15.5f, 0, z), Vector3.right)); tests.Add((new Vector3(15.5f, 0, z), Vector3.left)); }
                foreach (var (start, dir) in tests)
                {
                    c2.enabled = false; w2.transform.position = F.Origin + start + Vector3.up * 0.1f; c2.enabled = true;
                    for (int s = 0; s < 40; s++) c2.Move(dir * 0.117f + Vector3.down * 0.1f);
                    var l = w2.transform.position - F.Origin;
                    if (l.x > -13.4f && l.x < 13.4f && l.z > -4.5f && l.z < 8.1f) { crossed++; crossWhere.Add(start.ToString("F0")); }
                }
                R.AppendLine($"[fence] straight pushes into the fence from outside: {tests.Count}, got inside the field: {crossed} {string.Join(" ", crossWhere)}");
            }
            finally { Object.DestroyImmediate(w2); Physics.SyncTransforms(); }
        }
    }
}
