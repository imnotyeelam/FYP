// Ruin I environment assembly (editor-only). Builds the ISOLATED preview scene Assets/Scenes/Ruin01_Environment_Preview.unity
// from Region_Ruin01/Data/ruin01_layout.json + Region_Ruin01/Models (exported from Ruin01_Production_R2_1.blend).
// Creates only assets under Region_Ruin01/ and the new scene. Never opens, edits or saves MagicWorld_Development.unity or
// CozyWoodland_Production.unity, never edits hub / Magic Farm prefabs or materials (they are referenced), never touches
// Build Settings, global URP assets or gameplay scripts. Gameplay is NOT migrated: the scene holds environment, collision,
// the three motion-ready bridge spans (broken pose), sign text and the placement / recovery markers for the next phase.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using B = Fyp.Development.EnvironmentV2.Production.CozyWoodlandProductionBuilder;

namespace Fyp.Development.EnvironmentV2.Production.Ruin01
{
    public static class Ruin01RegionBuilder
    {
        public const string RegionName = "Region_Ruin01";
        public static readonly Vector3 Origin = new Vector3(-1500f, 0f, 0f);
        public const string Dir = B.Root + "/Region_Ruin01";
        public const string ScenePath = "Assets/Scenes/Ruin01_Environment_Preview.unity";
        const string ModelDir = Dir + "/Models", PrefabDir = Dir + "/Prefabs";
        const string HubPrefabDir = B.Root + "/Prefabs/Modules", HubMatDir = B.Root + "/Materials", FarmPrefabDir = B.Root + "/Region_MagicFarm/Prefabs";
        const string VolumePath = B.Root + "/Settings/CWP_Production_Volume.asset";
        public const string ShotDir = "E:/FYP/LocalBackups/Ruin01_Integration";
        const int IgnoreRaycast = 2;
        // Play-space outer ring (region-local): continuous walls closing all three plateaus and both ravines.
        public const float OuterX = 44.5f, OuterZ0 = -178.5f, OuterZ1 = 202.5f, RimHeight = 2.4f, RimDepth = 10f;

        // ------------------------------------------------------------------ data
        [System.Serializable] public class Placement { public string name, module, group, src; public float[] m; public bool inside, decorative; }
        [System.Serializable] public class Span { public string label, module; public float[] m, repaired_pivot, broken_pivot, broken_euler, local_min, local_max; public float repaired_yaw; }
        [System.Serializable] public class SignDef { public string sign, text; public float size; public float[] m, board_m, board_size; }
        [System.Serializable] public class Marker { public string name, note; public float[] pos, euler; public float fov; }
        [System.Serializable] public class Col { public string name, group; public float[] m, size; }
        [System.Serializable] public class Zone { public string name; public float[] center, size; }
        [System.Serializable] public class Layout { public string source; public Placement[] placements; public Span[] spans; public SignDef[] signs; public Marker[] markers; public Col[] collision; public Zone[] fall_zones; }
        public static Layout Load() => JsonUtility.FromJson<Layout>(File.ReadAllText(Dir + "/Data/ruin01_layout.json"));
        static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);
        static readonly Matrix4x4 P = new Matrix4x4(new Vector4(-1, 0, 0, 0), new Vector4(0, 0, -1, 0), new Vector4(0, 1, 0, 0), new Vector4(0, 0, 0, 1));
        static Matrix4x4 BM(float[] a) { var m = new Matrix4x4(); for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) m[i, j] = a[i * 4 + j]; return m; }
        static Vector3 MapDir(float[] a, Vector3 bl) { var mu = P * BM(a) * P.inverse; return mu.MultiplyVector(P.MultiplyVector(bl)).normalized; }

        static bool Readable(string n) => n == "R1_Terrain_Main" || n.StartsWith("R1_Bridge_") || n == "R1_Spellbook_Dais" ||
                                          n.StartsWith("LIB_Stone_Lantern") || n.StartsWith("KIT_Column") || n.StartsWith("KIT_Pillar");
        static readonly string[] NoShadow = { "R1_River", "R1_Waterfall", "Paving", "R1_Spellbook_Dais" };

        // ------------------------------------------------------------------ step 1: importers, material remap, prefabs
        public static string BuildAssets()
        {
            Directory.CreateDirectory(PrefabDir);
            var mats = new Dictionary<string, Material>();
            foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { HubMatDir }))
            { var mm = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g)); mats[mm.name] = mm; }
            var missing = new HashSet<string>(); int models = 0;
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { ModelDir }))
            {
                var path = AssetDatabase.GUIDToAssetPath(g); var name = Path.GetFileNameWithoutExtension(path);
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                mi.globalScale = 1f; mi.useFileScale = true; mi.bakeAxisConversion = false;
                mi.importCameras = false; mi.importLights = false; mi.importVisibility = false; mi.importBlendShapes = false;
                mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
                mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.None;
                mi.weldVertices = false; mi.meshCompression = ModelImporterMeshCompression.Off;
                mi.isReadable = Readable(name); mi.addCollider = false; mi.preserveHierarchy = true;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.SaveAndReimport();
                foreach (var r in AssetDatabase.LoadAllAssetsAtPath(path).OfType<GameObject>().SelectMany(go => go.GetComponentsInChildren<Renderer>(true)))
                    foreach (var sm in r.sharedMaterials)
                    {
                        if (sm == null) continue; var nm = sm.name.Split('.')[0];
                        if (mats.TryGetValue(nm, out var target)) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), sm.name), target); else missing.Add(sm.name);
                    }
                mi.SaveAndReimport(); models++;
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                bool moving = name.StartsWith("R1_BridgeSpan_");
                foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (NoShadow.Any(k => name.Contains(k))) mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, moving ? 0 : (StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic));
                PrefabUtility.SaveAsPrefabAsset(inst, PrefabDir + "/" + model.name + ".prefab");
                Object.DestroyImmediate(inst);
            }
            AssetDatabase.SaveAssets();
            return $"models/prefabs={models}, unmapped materials=[{string.Join(",", missing)}]";
        }

        // ------------------------------------------------------------------ collision rules (hub rules + Ruin I structures)
        static bool IsTree(string m) => m.StartsWith("LIB_Tree_");
        static bool IsSolidModule(string m) =>
            m.StartsWith("LIB_Rock_Boulder") || m.StartsWith("LIB_Rock_Tall") || m.StartsWith("LIB_Rock_Mossy") ||
            m.StartsWith("LIB_Column_") || m.StartsWith("LIB_Fallen_Capital") || m.StartsWith("LIB_Ruin_Wall") || m.StartsWith("LIB_Balustrade") ||
            m.StartsWith("LIB_Step_Fragment") || m.StartsWith("LIB_Stone_Lantern") || m.StartsWith("LIB_Rune_Monolith") || m == "KIT_Step_Block" ||
            m.StartsWith("KIT_Pillar") || m.StartsWith("KIT_Column") || m.StartsWith("KIT_Wall");
        static bool IsStaticMeshCollider(string m) => m == "R1_Terrain_Main" || m.StartsWith("R1_Bridge_") || m == "R1_Spellbook_Dais" || m.StartsWith("KIT_Teleport_Plinth");
        static void TreeCapsule(GameObject go, string m)
        {
            float r = 0.35f, h = 4f;
            if (m.Contains("Ancient")) { r = 1.05f; h = 5.5f; }
            else if (m.Contains("Birch")) { r = 0.18f; h = 4f; }
            else if (m.Contains("Fir")) { r = 0.32f; h = 3f; }
            else if (m.Contains("Blossom") || m.Contains("Golden")) { r = 0.28f; h = 3f; }
            var cap = go.AddComponent<CapsuleCollider>(); cap.radius = r; cap.height = h; cap.center = new Vector3(0, h * 0.5f, 0);
        }

        // ------------------------------------------------------------------ step 2: isolated scene
        public static string BuildScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Leave Play Mode first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty && SceneManager.GetSceneAt(i).path != ScenePath) throw new System.InvalidOperationException("Unsaved changes in " + SceneManager.GetSceneAt(i).path + "; save or discard them first.");
            var lay = Load(); var log = new StringBuilder();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject(RegionName).transform;   // assembled at the origin, moved to the region origin at the end
            var env = new GameObject("Environment").transform; env.SetParent(root);
            var groups = new Dictionary<string, Transform>();
            Transform Group(string g) { if (!groups.TryGetValue(g, out var t)) { t = new GameObject(g).transform; t.SetParent(env); groups[g] = t; } return t; }
            var cache = new Dictionary<string, GameObject>();
            GameObject Pf(string src, string module)
            {
                string dir = src == "hub" ? HubPrefabDir : src == "farm" ? FarmPrefabDir : PrefabDir, path = dir + "/" + module + ".prefab";
                if (!cache.TryGetValue(path, out var pf)) { pf = AssetDatabase.LoadAssetAtPath<GameObject>(path); cache[path] = pf; }
                return pf;
            }
            int placed = 0, caps = 0, convex = 0, boxes = 0, meshCols = 0; var missing = new HashSet<string>();
            foreach (var p in lay.placements)
            {
                var pf = Pf(p.src, p.module); if (pf == null) { missing.Add(p.src + ":" + p.module); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, Group(p.group)); go.name = p.name;
                B.ApplyBlenderMatrix(go.transform, p.m); placed++;
                var mf = go.GetComponentInChildren<MeshFilter>();
                if (p.decorative || mf == null) continue;                                  // floating ruins / magic stones: never colliders
                if (IsStaticMeshCollider(p.module)) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; meshCols++; continue; }
                if (!p.inside) continue;
                if (IsTree(p.module)) { TreeCapsule(go, p.module); caps++; }
                else if (p.group == "R1_Signs" || IsSolidModule(p.module))
                {
                    if (mf.sharedMesh.bounds.size.y * go.transform.lossyScale.y <= 0.35f) continue;
                    if (mf.sharedMesh.isReadable && p.group != "R1_Signs") { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; mc.convex = true; convex++; }
                    else { var bc = mf.gameObject.AddComponent<BoxCollider>(); bc.center = mf.sharedMesh.bounds.center; bc.size = mf.sharedMesh.bounds.size; boxes++; }
                }
            }
            log.AppendLine($"environment: placed={placed} treeCapsules={caps} convex={convex} boxes={boxes} staticMeshColliders={meshCols} missingModules=[{string.Join(",", missing)}]");

            Physics.SyncTransforms();
            log.AppendLine("settled floating props: " + SettleFloating(env));
            log.AppendLine("rim balustrade yaw corrected: " + CorrectRimVisualYaw(root, lay));
            BuildSpans(root, lay, log);
            BuildCollision(root, lay, log);
            BuildSignText(root, lay, log);
            BuildMarkers(root, lay, log);
            NameJumpStartSurface(root, lay, log);

            root.position = Origin;
            BuildLighting(log);
            BuildPreviewCamera(root);
            Physics.SyncTransforms();
            EditorSceneManager.SaveScene(scene, ScenePath);
            log.AppendLine("saved " + ScenePath);
            return log.ToString();
        }

        // Props whose renderer bottom hangs > 0.6 m above the surface below (terrain interpolation on the cliffs) are lowered onto it.
        // Intentionally floating pieces (ruins, shards, crystals, float stones, vines, lintels) and water / terrain / bridge are excluded.
        public static readonly string[] FloatOk = { "Crystal_Floating", "Rune_Shard", "FloatStone", "R1_LeapRuin", "Vine", "Lintel", "R1_River", "R1_Waterfall", "R1_Terrain", "R1_Bridge_" };
        public static float FloatGap(Transform t, Vector3 origin)
        {
            if (FloatOk.Any(k => t.name.Contains(k))) return 0f;
            var r = t.GetComponentInChildren<Renderer>(); if (r == null) return 0f;
            var bb = r.bounds; var lc = bb.center - origin;
            if (Mathf.Abs(lc.x) > 176f || lc.z < -212f || lc.z > 236f) return 0f;
            var surf = Physics.RaycastAll(new Vector3(bb.center.x, origin.y + 120f, bb.center.z), Vector3.down, 250f, ~0, QueryTriggerInteraction.Ignore)
                              .Where(h => !h.collider.transform.IsChildOf(t) && !(h.collider is CapsuleCollider) && h.collider.gameObject.layer != IgnoreRaycast).Select(h => h.point.y).ToArray();
            var below = surf.Where(y => y <= bb.max.y + 0.1f).ToArray();
            if (below.Length == 0 || surf.Any(y => y > bb.min.y && y <= bb.max.y + 0.1f)) return 0f;
            return bb.min.y - below.Max();
        }
        static int SettleFloating(Transform env)
        {
            int n = 0;
            foreach (Transform g in env) foreach (Transform t in g)
                {
                    float gap = FloatGap(t, t.root.position);
                    if (gap > 0.6f) { t.position += Vector3.down * (gap + 0.15f); n++; }
                }
            Physics.SyncTransforms(); return n;
        }

        // The ravine-rim balustrades / low walls were authored with the same mirrored yaw as the rim collision boxes. Mirror them back so
        // they follow the rim (render instances only; their own small prop colliders turn with them, the rim/boundary boxes are untouched).
        // NOT idempotent: apply exactly once to a freshly built or transferred region.
        public static int CorrectRimVisualYaw(Transform region, Layout lay)
        {
            var origin = region.position;
            var rims = lay.collision.Where(c => c.group == "Rim").Select(c => new Vector2(-c.m[3], -c.m[7])).ToList();   // Blender (x, y) -> Unity local (x, z)
            var ruins = region.Find("Environment/R1_Ruins"); int n = 0;
            if (ruins == null) return 0;
            foreach (Transform t in ruins)
            {
                if (!(t.name.StartsWith("LIB_Balustrade_Broken") || t.name.StartsWith("KIT_Wall_Low_C"))) continue;
                var l = t.position - origin;
                if (!rims.Any(r => Mathf.Abs(r.x - l.x) < 0.05f && Mathf.Abs(r.y - l.z) < 0.05f)) continue;
                var right = t.rotation * Vector3.right;
                t.rotation = Quaternion.FromToRotation(right, new Vector3(right.x, right.y, -right.z)) * t.rotation; n++;
            }
            Physics.SyncTransforms(); return n;
        }

        // Bridge spans: MotionRoot (pivot) + Visual child; placed in the BROKEN pose (initial gameplay state).
        // Visual local rotation = inverse(repaired yaw) so that MotionRoot at (repaired pivot, (0, yaw, 0)) reproduces the approved repaired mesh.
        static void BuildSpans(Transform root, Layout lay, StringBuilder log)
        {
            var g = new GameObject("BridgeSpans_MotionReady").transform; g.SetParent(root);
            foreach (var s in lay.spans)
            {
                var mr = new GameObject("R1_BridgeSpan_" + s.label + "_MotionRoot").transform; mr.SetParent(g, false);
                mr.localPosition = V(s.repaired_pivot); mr.localRotation = Quaternion.Euler(0f, s.repaired_yaw, 0f);
                var vis = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + s.module + ".prefab"), mr);
                vis.name = "Visual"; B.ApplyBlenderMatrix(vis.transform, s.m);   // world pose at the repaired position
                vis.transform.SetParent(mr, true);
                // walkable deck collider (moves with the span): top = DECK_TOP 0.35 region-local, 0.6 m thick
                float pivY = s.repaired_pivot[1]; var bc = vis.AddComponent<BoxCollider>();
                Vector3 lo = V(s.local_min), hi = V(s.local_max);
                bc.center = new Vector3((lo.x + hi.x) * 0.5f, 0.35f - pivY - 0.3f, (lo.z + hi.z) * 0.5f);
                bc.size = new Vector3(Mathf.Min(5.2f, hi.x - lo.x), 0.6f, hi.z - lo.z);
                mr.localPosition = V(s.broken_pivot); mr.localRotation = Quaternion.Euler(V(s.broken_euler));
            }
            log.AppendLine($"bridge spans: {lay.spans.Length} MotionRoots in broken pose, separate deck BoxColliders, not static");
        }

        static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Quaternion rot, int layer, bool trigger = false)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = center; go.transform.localRotation = rot;
            var bc = go.AddComponent<BoxCollider>(); bc.size = size; bc.isTrigger = trigger; go.layer = layer;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }
        static void BuildCollision(Transform root, Layout lay, StringBuilder log)
        {
            var colRoot = new GameObject("Collision").transform; colRoot.SetParent(root);
            var gs = new Dictionary<string, Transform>();
            Transform G(string n) { if (!gs.TryGetValue(n, out var t)) { t = new GameObject("R1_COL_" + n).transform; t.SetParent(colRoot); gs[n] = t; } return t; }
            foreach (var c in lay.collision)
            {
                var go = new GameObject(c.name); go.transform.SetParent(G(c.group), false); B.ApplyBlenderMatrix(go.transform, c.m); go.transform.localScale = Vector3.one;
                if (c.group == "Rim")
                {   // the authored rim boxes carry a mirrored yaw (zig-zag gaps on curved rims): mirror it back so consecutive boxes join end to end
                    var r = go.transform.right; go.transform.rotation = Quaternion.FromToRotation(Vector3.right, new Vector3(r.x, 0f, -r.z).normalized);
                }
                var bc = go.AddComponent<BoxCollider>(); var size = V(c.size);
                if (c.group == "Rim") { bc.center = new Vector3(0, (RimHeight - size.y) * 0.5f - RimDepth * 0.5f, 0); size.y = RimHeight + RimDepth; }   // 2.4 m above the authored bottom, 10 m down into the lip (R2 lips sit below the authored boxes)
                bc.size = size;
                if (c.group == "Boundary" || c.group == "Rim") go.layer = IgnoreRaycast;   // invisible walls: the camera passes
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }
            // continuous outer ring through the plateaus and the ravines (stops walking around either challenge or leaving the map)
            var outer = G("OuterBoundary"); float zc = (OuterZ0 + OuterZ1) * 0.5f, zl = OuterZ1 - OuterZ0;
            Box(outer, "R1_COL_Outer_W", new Vector3(-OuterX - 0.5f, -16f, zc), new Vector3(1f, 60f, zl + 2f), Quaternion.identity, IgnoreRaycast);
            Box(outer, "R1_COL_Outer_E", new Vector3(OuterX + 0.5f, -16f, zc), new Vector3(1f, 60f, zl + 2f), Quaternion.identity, IgnoreRaycast);
            Box(outer, "R1_COL_Outer_S", new Vector3(0f, -16f, OuterZ0 - 0.5f), new Vector3(2f * OuterX + 2f, 60f, 1f), Quaternion.identity, IgnoreRaycast);
            Box(outer, "R1_COL_Outer_N", new Vector3(0f, -16f, OuterZ1 + 0.5f), new Vector3(2f * OuterX + 2f, 60f, 1f), Quaternion.identity, IgnoreRaycast);
            // ravine fall zones: triggers for the later recovery integration (intentional fall areas stay open)
            var fz = G("FallZones_Trigger");
            foreach (var z in lay.fall_zones) Box(fz, z.name, V(z.center), V(z.size), Quaternion.identity, IgnoreRaycast, true);
            log.AppendLine($"collision: proxies={lay.collision.Length} (rim {RimHeight} m high, extended {RimDepth} m down), outer ring=4, fall-zone triggers={lay.fall_zones.Length}");
        }

        static Quaternion TextRotation(float[] m)
        {
            var mu = P * BM(m) * P.inverse;
            Vector3 n = mu.MultiplyVector(P.MultiplyVector(Vector3.forward)).normalized, up = mu.MultiplyVector(P.MultiplyVector(Vector3.up)).normalized;
            return Quaternion.LookRotation(-n, up);
        }
        static void BuildSignText(Transform root, Layout lay, StringBuilder log)
        {
            int n = 0;
            foreach (var s in lay.signs)
            {
                var sign = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == s.sign); if (sign == null) continue;
                var go = new GameObject("Text_" + s.sign.Replace("R1_Sign_", "")); go.transform.SetParent(sign, true);
                var rot = TextRotation(s.m);
                go.transform.position = B.B2U(s.m[3], s.m[7], s.m[11]) + rot * Vector3.back * 0.015f;
                go.transform.rotation = rot;
                var t = go.AddComponent<TextMeshPro>(); t.font = B.SignFont(); t.text = s.text; t.color = B.InkColor;
                t.alignment = TextAlignmentOptions.Center; t.textWrappingMode = TextWrappingModes.NoWrap;
                // fit inside the 2.5 x 0.75 m plank with a margin (fixes the overflow seen in the Blender preview)
                t.rectTransform.sizeDelta = new Vector2(s.board_size[0] - 0.7f, s.board_size[1] - 0.2f);   // 0.35 m side margin (posts) and 0.1 m top/bottom
                t.enableAutoSizing = true; t.fontSizeMax = s.size * 10f * 0.85f; t.fontSizeMin = 0.8f; t.lineSpacing = -12f;
                t.overflowMode = TextOverflowModes.Truncate; t.margin = Vector4.zero;
                var mr = t.GetComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                n++;
            }
            log.AppendLine($"sign texts={n} (auto-sized to the board)");
        }

        static void BuildMarkers(Transform root, Layout lay, StringBuilder log)
        {
            var mr = new GameObject("Markers_GameplayMigration").transform; mr.SetParent(root);
            foreach (var m in lay.markers)
            {
                var go = new GameObject(m.name); go.transform.SetParent(mr, false); go.transform.localPosition = V(m.pos);
                if (m.euler != null && m.euler.Length == 3) go.transform.localRotation = Quaternion.Euler(m.euler[0], m.euler[1], m.euler[2]);
                if (m.fov > 0)
                {
                    var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.fieldOfView = m.fov; cam.nearClipPlane = 0.1f; cam.farClipPlane = 700f;
                    go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
                }
            }
            log.AppendLine($"markers={lay.markers.Length}");
        }

        // The plinth under the jump start becomes the obvious rebinding target for Ruin01MagicJumpController.jumpStartSurface.
        static void NameJumpStartSurface(Transform root, Layout lay, StringBuilder log)
        {
            var js = V(lay.markers.First(m => m.name == "R1_MK_JumpStart").pos);
            var plinth = root.GetComponentsInChildren<MeshCollider>(true).Where(c => c.name.StartsWith("KIT_Teleport_Plinth"))
                             .OrderBy(c => Vector2.Distance(new Vector2(c.transform.position.x, c.transform.position.z), new Vector2(js.x, js.z))).FirstOrDefault();
            if (plinth != null)
            {
                var inst = PrefabUtility.GetOutermostPrefabInstanceRoot(plinth.gameObject) ?? plinth.gameObject;
                inst.name = "R1_JumpStartSurface_Plinth";
            }
            log.AppendLine("jump start surface candidate: " + (plinth ? plinth.name + " d=" + Vector3.Distance(plinth.transform.position, js).ToString("F2") : "NOT FOUND"));
        }

        static void BuildLighting(StringBuilder log)
        {
            var hub = JsonUtility.FromJson<B.Layout>(File.ReadAllText(B.Root + "/Data/cwp_layout.json"));
            var lr = new GameObject("Lighting").transform;
            var sunGo = new GameObject("R1_Sun_Warm"); sunGo.transform.SetParent(lr);
            var sun = sunGo.AddComponent<Light>(); sun.type = LightType.Directional;
            sunGo.transform.rotation = Quaternion.LookRotation(MapDir(hub.sun, new Vector3(0, 0, -1)), Vector3.up);
            sun.color = new Color(hub.sun_color[0], hub.sun_color[1], hub.sun_color[2]).gamma; sun.intensity = 1.45f;
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.78f; sun.shadowBias = 0.04f; sun.shadowNormalBias = 0.3f;
            RenderSettings.sun = sun;
            var fillGo = new GameObject("R1_Sun_Fill"); fillGo.transform.SetParent(lr);
            var fill = fillGo.AddComponent<Light>(); fill.type = LightType.Directional; fill.shadows = LightShadows.None;
            fillGo.transform.rotation = Quaternion.LookRotation(MapDir(hub.fill, new Vector3(0, 0, -1)), Vector3.up);
            fill.color = new Color(hub.fill_color[0], hub.fill_color[1], hub.fill_color[2]).gamma; fill.intensity = 0.22f;
            RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(HubMatDir + "/CWP_Skybox_Procedural.mat");   // shared, not modified
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.86f) * 0.95f;
            RenderSettings.ambientEquatorColor = new Color(0.66f, 0.66f, 0.56f) * 0.85f;
            RenderSettings.ambientGroundColor = new Color(0.34f, 0.30f, 0.22f) * 0.8f;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = new Color(0.80f, 0.86f, 0.90f);
            RenderSettings.fogStartDistance = 95f; RenderSettings.fogEndDistance = 430f;
            var vp = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);                                         // shared, not modified
            if (vp != null) { var vol = new GameObject("R1_PostProcess_Volume"); vol.transform.SetParent(lr); var v = vol.AddComponent<Volume>(); v.isGlobal = true; v.sharedProfile = vp; }
            log.AppendLine("lighting: hub sun/fill/sky/fog, shared volume " + (vp != null));
        }

        // Game View camera (preview only; gameplay cameras stay as markers).
        static void BuildPreviewCamera(Transform root)
        {
            var camGo = new GameObject("Main Camera_PreviewOnly"); camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 55f; cam.nearClipPlane = 0.3f; cam.farClipPlane = 900f;
            var acd = camGo.AddComponent<UniversalAdditionalCameraData>(); acd.renderPostProcessing = true; acd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.transform.position = Origin + new Vector3(-38f, 34f, -196f);
            camGo.transform.LookAt(Origin + new Vector3(0f, -6f, -40f));
        }

        // ------------------------------------------------------------------ captures (Game-View style renders from fixed viewpoints)
        public static readonly (string name, Vector3 pos, Vector3 look, float fov)[] Views = {
            ("01_Overview_Arrival", new Vector3(-38f, 34f, -196f), new Vector3(0f, -6f, -40f), 55f),
            ("02_Arrival_Spellbook", new Vector3(-3.4f, 1.6f, -162f), new Vector3(2f, 0.5f, -120f), 60f),
            ("03_ShatteredBridge", new Vector3(22f, 8f, -104f), new Vector3(1.5f, -4f, -55f), 60f),
            ("04_MagicLeap_Approach", new Vector3(0f, 6.5f, 8f), new Vector3(0f, 2f, 90f), 60f),
            ("05_FloatingRuins_Closeup", new Vector3(17f, 10.5f, 66f), new Vector3(5f, 6f, 80f), 50f),
            ("06_FragmentShrine", new Vector3(4f, 6.5f, 139f), new Vector3(0f, 3f, 162f), 60f),
            ("07_Aerial", new Vector3(-90f, 120f, -210f), new Vector3(0f, -10f, 0f), 50f) };
        public static string Capture(int w, int h, string suffix = "")
        {
            Directory.CreateDirectory(ShotDir); var sb = new StringBuilder();
            var go = new GameObject("_R1_CaptureCam"); go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>(); cam.nearClipPlane = 0.2f; cam.farClipPlane = 900f;
            var acd = go.AddComponent<UniversalAdditionalCameraData>(); acd.renderPostProcessing = true; acd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            try
            {
                foreach (var v in Views)
                {
                    go.transform.position = Origin + v.pos; go.transform.LookAt(Origin + v.look); cam.fieldOfView = v.fov;
                    sb.AppendLine(Shot(cam, $"R1_Unity_{v.name}{suffix}.png", w, h));
                }
            }
            finally { Object.DestroyImmediate(go); }
            return sb.ToString();
        }
        public static string Shot(Camera cam, string file, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev; cam.targetTexture = null;
            var path = ShotDir + "/" + file; File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
            return path;
        }
    }
}
