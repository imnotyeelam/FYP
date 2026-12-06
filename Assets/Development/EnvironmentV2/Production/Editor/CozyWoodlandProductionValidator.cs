// P4 production validation + captures (editor-only, Edit Mode). Operates on the open CozyWoodland_Production scene.
// Temporary objects/colliders it creates are destroyed before returning; it never saves the scene.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using B = Fyp.Development.EnvironmentV2.Production.CozyWoodlandProductionBuilder;

namespace Fyp.Development.EnvironmentV2.Production
{
    public static class CozyWoodlandProductionValidator
    {
        [System.Serializable] public class PathDef { public string name; public float[] pts; }
        [System.Serializable] public class PathFile { public PathDef[] paths; }
        static Vector3 U(float x, float y, float z) => B.B2U(x, y, z);
        static Transform Find(string n) { var g = GameObject.Find(n); return g ? g.transform : null; }
        static B.Named Marker(string n) => JsonUtility.FromJson<B.MarkFile>(File.ReadAllText(B.Root + "/Data/cwp_markers.json")).markers.First(m => m.name == n);
        static Vector3 MarkerPos(string n) { var m = Marker(n); return U(m.m[3], m.m[7], m.m[11]); }

        // ------------------------------------------------------------------ captures
        static Camera TempCam(out GameObject go)
        {
            go = new GameObject("_P4_CaptureCam"); var c = go.AddComponent<Camera>(); c.fieldOfView = 60f; c.nearClipPlane = 0.1f; c.farClipPlane = 700f;
            var a = go.AddComponent<UniversalAdditionalCameraData>(); a.renderPostProcessing = true; a.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            return c;
        }
        // Reproduces CameraFollow: lookTarget = player + 1.5 up; camera = lookTarget + Euler(pitch, yaw, 0) * (0,0,-6)
        public static string GameplayShot(Vector3 playerPos, float yaw, string file, float pitch = 20f)
        {
            var player = Find("CWP_Player_Wizard_TestOnly"); var oldP = player.position; var oldR = player.rotation;
            player.position = playerPos; player.rotation = Quaternion.Euler(0, yaw, 0);
            var cam = TempCam(out var go);
            var look = playerPos + Vector3.up * 1.5f;
            go.transform.position = look + Quaternion.Euler(pitch, yaw, 0) * new Vector3(0, 0, -6f); go.transform.LookAt(look);
            var path = B.Capture(cam, file, 1920, 1080);
            Object.DestroyImmediate(go); player.position = oldP; player.rotation = oldR;
            return path;
        }
        public static string RefShot(string cam, string file, int w = 1920, int h = 1080)
        {
            var c = Find("ReferenceCameras_FromBlender").Find(cam).GetComponent<Camera>(); return B.Capture(c, file, w, h);
        }
        static float YawTo(Vector3 from, Vector3 to) { var d = to - from; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }
        static Vector3 Ground(Vector3 p) { Physics.SyncTransforms(); return Physics.Raycast(p + Vector3.up * 40f, Vector3.down, out var h, 80f, ~0, QueryTriggerInteraction.Ignore) ? h.point : p; }

        public static string CaptureAll()
        {
            var o = new StringBuilder();
            o.AppendLine(RefShot("CWP_Ref_Cam_02_Aerial", "01_Aerial_Overview.png"));
            var spawn = MarkerPos("P1_MK_Entrance_Spawn");
            o.AppendLine(GameplayShot(spawn, YawTo(spawn, U(0, 12, 0)), "02_Gameplay_Spawn_View.png"));
            var bridgeS = Ground(U(-3.6f, -40f, 0)); o.AppendLine(GameplayShot(bridgeS, YawTo(bridgeS, U(-5f, -26f, 0)), "03a_Bridge_Approach.png"));
            o.AppendLine(RefShot("CWP_Ref_Cam_03_Entrance_Bridge", "03b_Entrance_Bridge_Reference.png"));
            var plaza = Ground(U(0.3f, -13f, 0)); o.AppendLine(GameplayShot(plaza, YawTo(plaza, U(0, 12, 0)), "04a_Sanctuary_Gameplay.png"));
            o.AppendLine(RefShot("CWP_Ref_P3_Cam_Sanctuary_High", "04b_Sanctuary_High.png"));
            foreach (var s in new[] { "Skyward", "Tidewell", "Sealed" })
            {
                var a = MarkerPos("P2_MK_" + s + "_ApproachDirection"); var st = MarkerPos("P2_MK_" + s + "_TeleportStone");
                var back = Ground(a + (a - st).normalized * 4f);
                o.AppendLine(GameplayShot(back, YawTo(back, st), "05" + (s == "Skyward" ? "a" : s == "Tidewell" ? "b" : "c") + "_" + s + "_Approach.png", 14f));
            }
            o.AppendLine(RefShot("CWP_Ref_Cam_09_Waterfall_Pond", "06_Pond_Waterfall.png"));
            o.AppendLine(RefShot("CWP_Ref_Cam_05_AncientTree", "07_Ancient_Tree.png"));
            var sg = Ground(U(-1.4f, -25.5f, 0)); o.AppendLine(GameplayShot(sg, YawTo(sg, U(6.5f, -17.69f, 0)), "08_Signage_Gameplay_Distance.png", 12f));
            o.AppendLine(RefShot("CWP_Ref_Cam_Cinematic_Reference", "09_Cinematic_Reference_Camera.png"));
            o.AppendLine(RefShot("CWP_Ref_Cam_TopDown", "10_TopDown.png", 1600, 1600));
            return o.ToString();
        }

        // ------------------------------------------------------------------ validation
        static readonly string[] WalkableProxy = { "_COL_Terrain_Walkable", "P1_COL_Dais_Steps", "P1_COL_Bridge_Deck", "_Platform_Tier", "_Plinth_Tier", "Sealed_Floor", "Sealed_Threshold" };
        static readonly string[] WalkableRenderPrefix = { "P1_Terrain_Main", "P1_Path_", "P1_Sanctuary_", "LIB_Bridge_Wood_Wide", "P2_Skyward_Platform", "P2_Skyward_Forecourt", "P2_Tidewell_Platform",
                                                          "P2_Sealed_Floor", "KIT_Teleport_Plinth", "P2_Skyward_RuneRing" };
        public static string Validate()
        {
            var R = new StringBuilder(); Physics.SyncTransforms();
            var root = Find("CWP_Production");
            // 1. references
            var rends = root.GetComponentsInChildren<Renderer>(true);
            int nullMesh = root.GetComponentsInChildren<MeshFilter>(true).Count(f => f.sharedMesh == null);
            int nullMat = rends.Sum(r => r.sharedMaterials.Count(m => m == null));
            int pink = rends.Sum(r => r.sharedMaterials.Count(m => m != null && (m.shader == null || m.shader.name.Contains("Error"))));
            int missingScripts = root.GetComponentsInChildren<Transform>(true).Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
            int brokenPrefab = root.GetComponentsInChildren<Transform>(true).Count(t => PrefabUtility.IsPrefabAssetMissing(t.gameObject));
            R.AppendLine($"[refs] renderers={rends.Length} nullMesh={nullMesh} nullMaterial={nullMat} errorShader={pink} missingScripts={missingScripts} missingPrefabAssets={brokenPrefab}");
            var foreignMats = rends.SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => AssetDatabase.GetAssetPath(m)).Distinct()
                .Where(p => !p.StartsWith(B.Root)).ToList();
            R.AppendLine("[refs] materials outside Production/: " + string.Join(", ", foreignMats));
            // 2. flat normals (per mesh: share of triangles whose 3 vertex normals equal the face normal)
            var meshes = root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(m => m != null).Distinct().ToList();
            int nonFlat = 0; var nonFlatNames = new List<string>(); int unread = 0;
            foreach (var m in meshes)
            {
                if (!m.isReadable) { unread++; continue; }
                var v = m.vertices; var n = m.normals; var t = m.triangles; int bad = 0;
                for (int i = 0; i < t.Length; i += 3)
                {
                    var fn = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).normalized;
                    if (Mathf.Abs(Vector3.Dot(fn, n[t[i]])) < 0.995f) bad++;
                }
                if (bad > t.Length / 3 * 0.02f) { nonFlat++; nonFlatNames.Add(m.name); }
            }
            R.AppendLine($"[normals] readable meshes checked={meshes.Count - unread} nonFlat={nonFlat} {string.Join(",", nonFlatNames.Take(8))} (non-readable skipped={unread}; all modules verified flat at export re-import)");
            // 3. layout accuracy vs JSON
            var lay = JsonUtility.FromJson<B.Layout>(File.ReadAllText(B.Root + "/Data/cwp_layout.json"));
            var env = root.Find("Environment"); var byName = new Dictionary<string, Transform>();
            foreach (Transform g in env) foreach (var t in g.GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            float maxPos = 0, maxRot = 0, maxScl = 0; int found = 0; var moved = new List<string>();
            var tmp = new GameObject("_P4_tmp").transform;
            foreach (var p in lay.placements)
            {
                if (!byName.TryGetValue(p.name, out var t)) continue; found++;
                B.ApplyBlenderMatrix(tmp, p.m);
                float dp = Vector3.Distance(tmp.position, t.position);
                if (B.SignOffsets.ContainsKey(p.name)) { moved.Add(p.name + " moved " + dp.ToString("F2") + " m"); continue; }
                maxPos = Mathf.Max(maxPos, dp); maxRot = Mathf.Max(maxRot, Quaternion.Angle(tmp.rotation, t.rotation)); maxScl = Mathf.Max(maxScl, (tmp.localScale - t.localScale).magnitude);
            }
            Object.DestroyImmediate(tmp.gameObject);
            R.AppendLine($"[layout] placements in JSON={lay.placements.Length} found={found} maxPosDev={maxPos:F5} m maxRotDev={maxRot:F3} deg maxScaleDev={maxScl:F5}; deviations: {string.Join("; ", moved)}");
            var portal = Find("FinalPortal_V03_VisualOnly");
            R.AppendLine($"[layout] portal pos={portal.position} scale={portal.lossyScale} scripts={portal.GetComponentsInChildren<MonoBehaviour>(true).Length} colliders={string.Join(",", portal.GetComponentsInChildren<Collider>().Select(c => c.name))}");
            foreach (var s in new[] { "Skyward", "Tidewell", "Sealed" })
            {
                var st = Find("P2_" + s + "_TeleportStone_VisualOnly"); var mk = MarkerPos("P2_MK_" + s + "_TeleportStone");
                R.AppendLine($"[layout] stone {s} pos={st.position} marker={mk} dXZ={Vector2.Distance(new Vector2(st.position.x, st.position.z), new Vector2(mk.x, mk.z)):F3} accent={st.GetComponentInChildren<Renderer>().sharedMaterials.Last().name}");
            }
            // 4. hierarchy + exclusion of preview content
            R.AppendLine("[hierarchy] " + string.Join(" | ", root.Cast<Transform>().Select(t => t.name + ":" + t.GetComponentsInChildren<Transform>(true).Length)));
            R.AppendLine("[hierarchy] env groups: " + string.Join(", ", env.Cast<Transform>().Select(t => t.name + "=" + t.GetComponentsInChildren<MeshRenderer>(true).Length)));
            var all = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            var preview = all.Where(t => t.name.StartsWith("PRV_") || t.name.Contains("_REF") || t.name.StartsWith("P1_Sign_") || t.name.StartsWith("P1_Shrine_Footprint") || t.name.Contains("Placeholder")
                                   || t.name.Contains("Clearance") || t.name.StartsWith("PRV_Compare") || t.name.StartsWith("LIB_Tree_LOD_SRC")).Select(t => t.name).ToList();
            int wizards = all.Count(t => t.name.StartsWith("PolyArtWizard"));
            R.AppendLine($"[exclusion] preview-named objects={preview.Count} {string.Join(",", preview.Take(10))}; wizard instances={wizards} (player only); scene cameras enabled={Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.enabled)}");
            // 5. collider alignment (temporary MeshColliders on walkable render meshes, removed afterwards)
            var temp = new List<MeshCollider>();
            foreach (var mf in env.GetComponentsInChildren<MeshFilter>(true))
            {
                var top = mf.transform; while (top.parent != null && top.parent.parent != env && top.parent != env) top = top.parent;
                string nm = mf.transform.name;
                var owner = mf.GetComponentInParent<LODGroup>() ? null : mf.transform;
                string tn = mf.sharedMesh ? mf.sharedMesh.name : "";
                if (WalkableRenderPrefix.Any(pfx => tn.StartsWith(pfx)) && !tn.Contains("_LOD"))
                { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; temp.Add(mc); }
            }
            Physics.SyncTransforms();
            var tempSet = new HashSet<Collider>(temp);
            var proxies = Find("Collision").GetComponentsInChildren<Collider>().Where(c => WalkableProxy.Any(k => c.name.Contains(k))).ToList();
            var proxySet = new HashSet<Collider>(proxies);
            var diffs = new List<float>(); var areas = new Dictionary<string, List<float>>(); int high = 0, low = 0; var highPts = new List<string>(); var lowPts = new List<string>();
            for (float bx = -64; bx <= 64; bx += 1f)
                for (float by = -66; by <= 62; by += 1f)
                {
                    var o = U(bx, by, 0) + Vector3.up * 40f;
                    var hits = Physics.RaycastAll(o, Vector3.down, 90f, ~0, QueryTriggerInteraction.Ignore);
                    float? rh = null, ph = null;
                    foreach (var h in hits) { if (tempSet.Contains(h.collider)) rh = Mathf.Max(rh ?? -999, h.point.y); else if (proxySet.Contains(h.collider)) ph = Mathf.Max(ph ?? -999, h.point.y); }
                    if (rh == null || ph == null) continue;
                    float d = ph.Value - rh.Value; diffs.Add(d);
                    string area = Mathf.Abs(bx) < 17 && by > -5 && by < 29 ? "sanctuary" : bx < -36 && by < 4 && by > -16 ? "sealed" : bx > 36 && by > 15 ? "tidewell" : by > 43 && bx < 6 && bx > -12 ? "skyward" : Mathf.Abs(bx + 5) < 3 && Mathf.Abs(by + 33) < 6 ? "bridge" : "terrain/paths";
                    if (!areas.ContainsKey(area)) areas[area] = new List<float>(); areas[area].Add(d);
                    if (d > 0.25f) { high++; if (highPts.Count < 12) highPts.Add($"({bx},{by}) +{d:F2}"); }
                    if (d < -0.25f) { low++; if (lowPts.Count < 12) lowPts.Add($"({bx},{by}) {d:F2}"); }
                }
            foreach (var mc in temp) Object.DestroyImmediate(mc);
            Physics.SyncTransforms();
            string Q(List<float> l, float q) { var s = l.Select(Mathf.Abs).OrderBy(x => x).ToList(); return s.Count == 0 ? "-" : s[Mathf.Min(s.Count - 1, (int)(q * s.Count))].ToString("F3"); }
            R.AppendLine($"[collision-align] samples={diffs.Count} |d| median={Q(diffs, 0.5f)} p95={Q(diffs, 0.95f)} proxyAbove>0.25m={high} proxyBelow>0.25m={low}");
            foreach (var kv in areas) R.AppendLine($"   {kv.Key}: n={kv.Value.Count} median={Q(kv.Value, 0.5f)} p95={Q(kv.Value, 0.95f)} max={kv.Value.Select(Mathf.Abs).Max():F2}");
            if (highPts.Count > 0) R.AppendLine("   proxy above render (blender xy): " + string.Join(" ", highPts));
            if (lowPts.Count > 0) R.AppendLine("   proxy below render (blender xy): " + string.Join(" ", lowPts));
            // 6. invisible obstructions: structural colliders with no visible geometry around them
            var visible = env.GetComponentsInChildren<Renderer>().Where(r => !r.name.StartsWith("P1_Terrain")).Select(r => r.bounds).ToList();
            var invisible = new List<string>();
            foreach (var c in Find("Collision").GetComponentsInChildren<Collider>())
            {
                if (proxySet.Contains(c) || c.name.Contains("Water_Blockers") || c.name.Contains("Boundary_Wall") || c.name.Contains("ChannelBlocker") || c.name.Contains("RillBlocker")) continue;
                var b = c.bounds; b.Expand(0.1f); if (!visible.Any(v => v.Intersects(b))) invisible.Add(c.name);
            }
            R.AppendLine($"[collision] structural proxies without visible geometry: {invisible.Count} {string.Join(",", invisible)}; intentional invisible barriers: Water_Blockers, Boundary_Wall, Tidewell Channel/Rill blockers");
            // 7. spawn safety
            var sp = MarkerPos("P1_MK_Entrance_Spawn"); var player = Find("CWP_Player_Wizard_TestOnly"); var cc = player.GetComponent<CharacterController>();
            player.gameObject.SetActive(false); Physics.SyncTransforms();
            var p0 = player.position + Vector3.up * 0.425f; var p1 = player.position + Vector3.up * 1.725f;
            var overl = Physics.OverlapCapsule(p0, p1, cc.radius, ~0, QueryTriggerInteraction.Ignore).Select(c => c.name).ToList();
            bool groundOk = Physics.Raycast(player.position + Vector3.up * 0.5f, Vector3.down, out var gh, 2f, ~0, QueryTriggerInteraction.Ignore);
            R.AppendLine($"[spawn] player={player.position} marker={sp} overlaps=[{string.Join(",", overl)}] ground={(groundOk ? gh.collider.name + " gap " + (player.position.y - gh.point.y).ToString("F2") + " m" : "NONE")}");
            // 8. route walks with a kinematic CharacterController (edit-mode simulation, not a Play Mode test)
            var paths = JsonUtility.FromJson<PathFile>(File.ReadAllText(B.Root + "/Data/cwp_paths.json")).paths.ToDictionary(p => p.name, p => Enumerable.Range(0, p.pts.Length / 3).Select(i => U(p.pts[i * 3], p.pts[i * 3 + 1], p.pts[i * 3 + 2])).ToList());
            List<Vector3> Rev(List<Vector3> l) { var r = new List<Vector3>(l); r.Reverse(); return r; }
            var dais = U(0, 4.5f, 0); var plazaS = U(0, -6f, 0);
            var routes = new Dictionary<string, List<Vector3>>();
            var ent = paths["P1_Path_Entrance"]; int si = ent.Select((v, i) => (d: Vector3.Distance(v, sp), i)).OrderBy(x => x.d).First().i;
            routes["Spawn->Bridge->Plaza->Dais"] = ent.Skip(si).Concat(new[] { plazaS, U(0, -2f, 0), dais }).ToList();
            foreach (var s in new[] { "Skyward", "Tidewell", "Sealed" })
            {
                var st = MarkerPos("P2_MK_" + s + "_TeleportStone"); var ar = MarkerPos("P2_MK_" + s + "_PlayerArrival");
                var front = st + (ar - st).normalized * 2.6f;
                routes["Dais->" + s + " stone front"] = new[] { dais, U(0, 1.5f, 0) }.Concat(paths["P1_Path_" + s]).Concat(new[] { MarkerPos("P2_MK_" + s + "_ApproachDirection"), ar, front }).ToList();
            }
            routes["Dais->AncientTree clearing"] = new[] { dais, U(0, 1.5f, 0) }.Concat(paths["P1_Path_AncientTree"]).Concat(new[] { U(-28f, 30f, 0) }).ToList();
            routes["Plaza ring walk (r 13 m)"] = Enumerable.Range(0, 33).Select(i => U(13f * Mathf.Cos(i * Mathf.PI / 16f), 12f + 13f * Mathf.Sin(i * Mathf.PI / 16f), 0)).ToList();
            foreach (var kv in routes) R.AppendLine("[walk] " + kv.Key + ": " + Walk(kv.Value, cc));
            player.gameObject.SetActive(true);
            // 9. cinematic clearance (portal-relative volume from handover s35)
            var cine = new List<string>(); var camZone = new List<string>(); var ring = new List<string>();
            foreach (var r in env.GetComponentsInChildren<Renderer>())
            {
                var c = r.bounds.center; float bx = -c.x, by = -c.z; var b = r.bounds;
                var g = Ground(new Vector3(c.x, 0, c.z)).y; float h = b.max.y - g;
                string grp = r.transform.parent ? r.transform.parent.name : "";
                bool flat = h < 0.35f || r.name.StartsWith("P1_Sanctuary") || r.name.StartsWith("P1_Terrain") || r.name.StartsWith("P1_Path") || r.name.StartsWith("P3_Sanct");
                if (Mathf.Abs(bx) <= 14.5f && by >= -15.6f && by <= 18.4f && !flat) cine.Add(r.name);
                if (Mathf.Abs(bx) <= 6.5f && by >= -15.6f && by <= -5.6f && !flat) camZone.Add(r.name);
                if (new Vector2(bx, by - 12f).magnitude < 24f && (r.name.StartsWith("LIB_Tree") || r.name.StartsWith("LIB_Rock_B") || r.name.StartsWith("LIB_Rock_T") || r.name.StartsWith("LIB_Column") || r.name.StartsWith("LIB_Ruin"))) ring.Add(r.name);
            }
            R.AppendLine($"[cinematic] raised renderers inside volume={cine.Count} [{string.Join(",", cine.Distinct().Take(12))}] cameraZone={camZone.Count} [{string.Join(",", camZone)}] trees/rocks/ruins inside r24={ring.Count}");
            // 10. statistics
            var mrs = env.GetComponentsInChildren<MeshRenderer>(true).Concat(Find("VisualOnly_References").GetComponentsInChildren<MeshRenderer>(true)).ToList();
            var lods = root.GetComponentsInChildren<LODGroup>(true);
            var lod1Renderers = new HashSet<Renderer>(lods.SelectMany(l => l.GetLODs().Skip(1).SelectMany(x => x.renderers)));
            long Tris(MeshRenderer r) { var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) return 0; long t = 0; for (int i = 0; i < mf.sharedMesh.subMeshCount; i++) t += mf.sharedMesh.GetIndexCount(i) / 3; return t; }
            long trisAll = mrs.Where(r => !lod1Renderers.Contains(r)).Sum(Tris);
            var tmps = root.GetComponentsInChildren<TMPro.TextMeshPro>(true);
            var cols = root.GetComponentsInChildren<Collider>(true);
            R.AppendLine($"[stats] gameObjects={root.GetComponentsInChildren<Transform>(true).Length} meshRenderers={mrs.Count} (LOD1 child renderers={lod1Renderers.Count}) tmpTexts={tmps.Length} uniqueMeshes={mrs.Select(r => r.GetComponent<MeshFilter>()?.sharedMesh).Where(m => m).Distinct().Count()} materials={mrs.SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().Count()} tris(LOD0 view, excl. TMP)={trisAll}");
            R.AppendLine($"[stats] colliders total={cols.Length} box={cols.Count(c => c is BoxCollider)} capsule={cols.Count(c => c is CapsuleCollider)} meshConvex={cols.Count(c => c is MeshCollider m && m.convex)} meshConcave={cols.Count(c => c is MeshCollider m && !m.convex)} CharacterController={cols.Count(c => c is CharacterController)}");
            R.AppendLine($"[stats] lights={Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length} (directional={Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.type == LightType.Directional)}) lodGroups={lods.Length} monobehaviours={root.GetComponentsInChildren<MonoBehaviour>(true).Length + Find("CWP_Player_Wizard_TestOnly").GetComponentsInChildren<MonoBehaviour>(true).Length} batchingStatic={env.GetComponentsInChildren<Transform>(true).Count(t => GameObjectUtility.GetStaticEditorFlags(t.gameObject).HasFlag(StaticEditorFlags.BatchingStatic))}");
            var groupTris = env.Cast<Transform>().Select(g => g.name + "=" + g.GetComponentsInChildren<MeshRenderer>(true).Where(r => !lod1Renderers.Contains(r)).Sum(Tris)).ToList();
            R.AppendLine("[stats] tris by group: " + string.Join(", ", groupTris));
            return R.ToString();
        }

        static string Walk(List<Vector3> pts, CharacterController proto)
        {
            var go = new GameObject("_P4_Walker"); var cc = go.AddComponent<CharacterController>();
            cc.height = proto.height; cc.radius = proto.radius; cc.stepOffset = proto.stepOffset; cc.slopeLimit = proto.slopeLimit; cc.center = proto.center; cc.skinWidth = proto.skinWidth;
            go.transform.position = Ground(pts[0]) + Vector3.up * 0.1f; Physics.SyncTransforms();
            float maxDrop = 0, maxClimb = 0, dist = 0; string blocked = null; int wp = 1; float vy = 0; int guard = 0;
            float lastY = go.transform.position.y;
            while (wp < pts.Count && guard++ < 40000)
            {
                var target = pts[wp]; var pos = go.transform.position; var to = target - pos; to.y = 0;
                if (to.magnitude < 0.35f) { wp++; continue; }
                vy = cc.isGrounded ? -1f : Mathf.Max(vy - 0.4f, -8f);
                var before = pos; cc.Move(to.normalized * 0.12f + Vector3.up * vy * 0.02f);
                var after = go.transform.position; var moved = after - before; moved.y = 0;
                dist += moved.magnitude;
                float dy = after.y - lastY; if (cc.isGrounded) { maxClimb = Mathf.Max(maxClimb, dy); maxDrop = Mathf.Max(maxDrop, -dy); lastY = after.y; }
                if (moved.magnitude < 0.01f)
                {
                    // try to slide around once before declaring a block
                    var side = Vector3.Cross(Vector3.up, to.normalized) * 0.12f; cc.Move(side); cc.Move(to.normalized * 0.12f);
                    var a2 = go.transform.position - after; a2.y = 0;
                    if (a2.magnitude < 0.02f)
                    {
                        var hits = Physics.OverlapSphere(after + Vector3.up * 0.6f + to.normalized * 0.45f, 0.4f, ~0, QueryTriggerInteraction.Ignore).Where(c => c != cc).Select(c => c.name).Distinct();
                        blocked = $"BLOCKED at blender({-after.x:F1},{-after.z:F1}) by [{string.Join(",", hits)}]"; break;
                    }
                }
            }
            var end = go.transform.position; Object.DestroyImmediate(go);
            return (blocked ?? "reached") + $" dist={dist:F0} m, max step-up per 0.12 m={maxClimb:F2} m, max drop={maxDrop:F2} m, end blender({-end.x:F1},{-end.z:F1},{end.y:F2})";
        }
    }
}
