// Migrates the existing Ruin I gameplay and the shared UI/managers from MagicWorld_Development.unity into
// CozyWoodland_Production.unity (editor-only, run once on the integrated production scene).
// - MagicWorld_Development.unity is opened additively, the listed objects are MOVED out of the in-memory copy and the
//   scene is closed WITHOUT saving, so the reference scene file stays byte-identical.
// - Ruin I gameplay is translated by the established relocation offset (old world -> Region_Ruin01), then rebound to the
//   approved environment: bridge MotionRoots (+ pose markers), jump start surface, hub gateway / return destination.
// - References to objects that stay in the reference scene are remapped to the production Player / Main Camera
//   (CameraFollow -> CwpThirdPersonCamera) or cleared and reported (Ruin II / farm / Final Portal: later regions).
// - Adds region-aware fall recovery (Ruin I recovery + router) without changing the hub's or farm's recovery data.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fyp.Development.Recursion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = Fyp.Development.EnvironmentV2.Production.CozyWoodlandProductionBuilder;
using F = Fyp.Development.EnvironmentV2.Production.MagicFarm.MagicFarmRegionBuilder;
using R = Fyp.Development.EnvironmentV2.Production.Ruin01.Ruin01RegionBuilder;

namespace Fyp.Development.EnvironmentV2.Production.Ruin01
{
    public static class Ruin01GameplayMigration
    {
        public const string SourceScene = "Assets/Scenes/MagicWorld_Development.unity";
        public const string SharedRoot = "Production_Gameplay";
        static readonly string[] SharedRoots = { "Canvas", "EventSystem", "GameManager", "InteractionHintManager", "FragmentProgressTracker", "AIFeedbackManager", "AncientSpellbookManager" };
        static readonly string[] RuinChildren = { "Ruin01_Area", "Magic Book", "Ruin01JumpRoute" };

        static string Path(Transform t) { var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }
        static Transform Find(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        public static string Migrate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Leave Play Mode first.");
            var prod = SceneManager.GetActiveScene();
            if (prod.path != B.ScenePath || prod.isDirty) throw new System.InvalidOperationException("Open the saved production scene first.");
            var region = GameObject.Find(R.RegionName)?.transform ?? throw new System.InvalidOperationException("Region_Ruin01 missing.");
            if (region.Find("Gameplay") != null || prod.GetRootGameObjects().Any(g => SharedRoots.Contains(g.name)))
                throw new System.InvalidOperationException("Gameplay already migrated; restore the checkpoint first.");
            var log = new StringBuilder();
            string hub0 = Ruin01ProductionIntegration.RegionSignature("CWP_Production"), farm0 = Ruin01ProductionIntegration.RegionSignature(F.RegionName);

            var player = GameObject.Find("CWP_Player_Wizard_TestOnly");
            var cam = GameObject.Find("Main Camera");
            var tpc = cam.GetComponent<CwpThirdPersonCamera>();
            var markers = region.Find("Markers_GameplayMigration");
            Transform M(string n) => markers.Find(n) ?? throw new System.InvalidOperationException("marker " + n);

            var src = EditorSceneManager.OpenScene(SourceScene, OpenSceneMode.Additive);
            var moved = new List<GameObject>();
            try
            {
                var roots = src.GetRootGameObjects();
                GameObject SrcRoot(string n) => roots.First(r => r.name == n);
                var relocation = SrcRoot("Ruin01_RelocationRoot").transform;
                if (PrefabUtility.IsPartOfPrefabInstance(relocation)) PrefabUtility.UnpackPrefabInstance(relocation.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                var area = relocation.Find("Ruin01_Area");
                area.Find("Environment").SetParent(null, true);   // old Ruin I scenery stays in the reference scene

                // established mapping old world -> region (validated against all markers)
                Vector3 delta = M("R1_MK_PlayerArrival").position - area.Find("SpawnPoints/L1_Spawnpoint").position;
                float worst = new[] { ("Magic Book", "R1_MK_AncientSpellbook"), ("Ruin01_Area/Interactables/BridgePracticeInteractionPoint", "R1_MK_BridgePracticeInteraction"),
                                      ("Ruin01JumpRoute/JumpStartPoint", "R1_MK_JumpStart"), ("Ruin01JumpRoute/JumpLandingPoint", "R1_MK_JumpDestination_05"),
                                      ("Ruin01_Area/Interactables/FragmentOfCalling/CollectionPoint", "R1_MK_FragmentCollection") }
                    .Max(p => Vector3.Distance(relocation.Find(p.Item1).position + delta, M(p.Item2).position));
                log.AppendLine($"relocation offset {delta.ToString("F3")}; max marker error {worst:F3} m");
                if (worst > 0.05f) throw new System.InvalidOperationException("relocation offset does not match the markers");

                var gameplay = new GameObject("Gameplay").transform; SceneManager.MoveGameObjectToScene(gameplay.gameObject, prod);
                gameplay.SetParent(region, false);
                foreach (var n in RuinChildren)
                {
                    var t = relocation.Find(n); t.SetParent(null, true); t.position += delta;
                    SceneManager.MoveGameObjectToScene(t.gameObject, prod); t.SetParent(gameplay, true); moved.Add(t.gameObject);
                }
                var shared = new GameObject(SharedRoot); SceneManager.MoveGameObjectToScene(shared, prod);
                foreach (var n in SharedRoots) { var g = SrcRoot(n); SceneManager.MoveGameObjectToScene(g, prod); moved.Add(g); }

                // hub gateway (Skyward stone = Ruin I) and the hub return destination
                var gate = new GameObject("Hub_Ruin01_Gateway").transform; gate.SetParent(shared.transform, false);
                gate.position = GameObject.Find("CWP_Production/Markers_PlanningOnly/P2_MK_Skyward_TeleportStone").transform.position;
                var hubReturn = new GameObject("HubReturnDestination").transform; hubReturn.SetParent(gate, false);
                hubReturn.position = GameObject.Find("CWP_Production/Markers_PlanningOnly/P2_MK_Skyward_PlayerArrival").transform.position;
                var away = hubReturn.position - gate.position; away.y = 0; hubReturn.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);

                // jump start terrace surface: the old supported surface was the whole start island (rock + start point)
                var jumpSurface = BuildJumpTerrace(region, gameplay, log);

                // ---- remap references that still point into the reference scene
                var srcPlayer = SrcRoot("Player"); var srcCam = SrcRoot("Main Camera");
                var hubDest = SrcRoot("MainHub").transform.Find("Ruin1/Destination");
                var cleared = new SortedDictionary<string, int>(); int remapped = 0;
                foreach (var go in moved) foreach (var c in go.GetComponentsInChildren<Component>(true))
                    {
                        if (c == null || c is Transform) continue;
                        var so = new SerializedObject(c); var p = so.GetIterator(); bool dirty = false;
                        while (p.Next(true))
                        {
                            if (p.propertyType != SerializedPropertyType.ObjectReference || p.objectReferenceValue == null) continue;
                            var o = p.objectReferenceValue;
                            var t = o is Component oc ? oc.transform : o is GameObject og ? og.transform : null;
                            if (t == null || t.gameObject.scene != src) continue;
                            Object target = null;
                            if (t.root.gameObject == srcPlayer)
                            {
                                var pt = t == srcPlayer.transform ? player.transform : player.transform.Find(t.name == srcPlayer.name ? "" : RelPath(srcPlayer.transform, t));
                                target = pt == null ? null : o is GameObject ? pt.gameObject : (Object)pt.GetComponent(o.GetType());
                            }
                            else if (t.root.gameObject == srcCam)
                                target = o is CameraFollow ? tpc : o is GameObject ? cam : (Object)cam.GetComponent(o.GetType());
                            else if (t == hubDest) target = hubReturn;
                            else if (t.name == "flying_stone_003" && o is MeshCollider) target = jumpSurface;
                            if (target != null)
                            {
                                p.objectReferenceValue = target;
                                if (p.objectReferenceValue != target) throw new System.InvalidOperationException($"type mismatch {Path(c.transform)}.{p.propertyPath}");
                                remapped++;
                            }
                            else
                            {
                                p.objectReferenceValue = null;
                                var k = c.GetType().Name + "." + p.propertyPath.Split('.')[0] + " -> " + Path(t);
                                cleared[k] = cleared.TryGetValue(k, out var v) ? v + 1 : 1;
                            }
                            dirty = true;
                        }
                        if (dirty) so.ApplyModifiedPropertiesWithoutUndo();
                    }
                log.AppendLine($"references remapped to production player/camera/hub: {remapped}; cleared (left in reference scene): {cleared.Values.Sum()}");
                foreach (var kv in cleared) log.AppendLine("   cleared " + kv.Key + (kv.Value > 1 ? " x" + kv.Value : ""));

                // ---- bridge: approved MotionRoots + independent pose markers
                var rig = gameplay.GetComponentInChildren<FloatingBridgeMotionRig>(true);
                var spans = region.Find("BridgeSpans_MotionReady");
                FloatingIslandMotion Span(string label)
                {
                    var mr = spans.Find("R1_BridgeSpan_" + label + "_MotionRoot");
                    var broken = M("R1_MK_BridgeSpan_" + label + "_Broken"); var repaired = M("R1_MK_BridgeSpan_" + label + "_Repaired");
                    if (Vector3.Distance(mr.position, broken.position) > 0.01f || Quaternion.Angle(mr.rotation, broken.rotation) > 0.1f)
                        throw new System.InvalidOperationException(label + " MotionRoot is not at its broken marker");
                    var f = mr.gameObject.AddComponent<FloatingIslandMotion>();
                    f.brokenPose = broken; f.repairedPose = repaired; f.startBroken = true; f.moveDuration = 4f;
                    f.walkableColliders = mr.GetComponentsInChildren<Collider>(true);
                    return f;
                }
                rig.placeStone3 = Span("1_placeStone3"); rig.placeStone2 = Span("2_placeStone2"); rig.placeStone1 = Span("3_placeStone1");
                rig.fixedStartingSection = Find(region, "R1_Bridge_NearPaving") ?? Find(region, "_x_R1_Bridge_NearPaving");
                rig.destinationIsland = Find(region, "R1_Bridge_FarPaving") ?? Find(region, "_x_R1_Bridge_FarPaving");
                EditorUtility.SetDirty(rig);
                log.AppendLine($"bridge rig: 3/2/1 -> approved MotionRoots (broken->repaired markers, 4 s), fixed={rig.fixedStartingSection?.name}, destination={rig.destinationIsland?.name}");

                // ---- jump
                var jump = gameplay.GetComponentInChildren<Ruin01MagicJumpController>(true);
                jump.jumpStartSurface = jumpSurface; EditorUtility.SetDirty(jump);
                log.AppendLine($"jump: start surface={jump.jumpStartSurface.name}, start point->{Vector3.Distance(jump.jumpStartPoint.position, M("R1_MK_JumpStart").position):F3} m from marker, camera={jump.cameraFollow?.GetType().Name}");

                // ---- travel: hub -> Ruin I arrival, fragment collection point -> hub
                var tm = Object.FindFirstObjectByType<TeleportManager>();
                var arrival = gameplay.Find("Ruin01_Area/SpawnPoints/L1_Spawnpoint");
                var entrance = gate.gameObject.AddComponent<RuinEntrance>();
                entrance.player = player.transform; entrance.destination = arrival; entrance.teleportManager = tm;
                entrance.interactionDistance = 3f; entrance.useSharedInteraction = true; entrance.sharedHint = "Press [E] to Travel to Ruin I";
                int returns = 0;
                foreach (var re in gameplay.GetComponentsInChildren<RuinEntrance>(true)) if (re.destination == hubReturn) returns++;
                log.AppendLine($"travel: hub gateway at Skyward stone -> {arrival.name}; Ruin I entrances returning to the hub: {returns}");

                // ---- shared interaction registry: Ruin I targets + hub gateway (Ruin II/farm/portal come with their regions)
                var ihm = Object.FindFirstObjectByType<InteractionHintManager>();
                var iso = new SerializedObject(ihm); var arr = iso.FindProperty("interactionTargets");
                var keep = new List<Object>();
                for (int i = 0; i < arr.arraySize; i++) { var v = arr.GetArrayElementAtIndex(i).objectReferenceValue; if (v != null) keep.Add(v); }
                keep.Insert(2, entrance);
                arr.arraySize = keep.Count; for (int i = 0; i < keep.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = keep[i];
                iso.ApplyModifiedPropertiesWithoutUndo();
                log.AppendLine("interaction targets: " + string.Join(", ", keep.Select(k => ((Component)k).name)));

                // ---- player: managers own the cursor now; the visual-test click-lock helper is disabled (kept)
                var vtl = player.GetComponent<Fyp.Development.EnvironmentV2.VisualTest.VisualTestCursorLock>();
                if (vtl != null) { vtl.enabled = false; EditorUtility.SetDirty(vtl); }
                if (player.tag != srcPlayer.tag) { player.tag = srcPlayer.tag; }
                log.AppendLine($"player tag={player.tag}; VisualTestCursorLock disabled");

                // ---- practice camera matches the gameplay camera's render settings
                var practice = gameplay.GetComponentInChildren<BridgePracticeCamera>(true).practiceCamera;
                practice.farClipPlane = Mathf.Max(practice.farClipPlane, 700f);
                var mainData = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                var pData = practice.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                if (mainData != null && pData != null) { pData.renderPostProcessing = mainData.renderPostProcessing; pData.antialiasing = mainData.antialiasing; EditorUtility.SetDirty(pData); }

                // ---- fall recovery: Ruin I profile + router across Hub / Farm / Ruin I
                BuildRecovery(region, gameplay, player, tpc, arrival, shared.transform, log);
            }
            finally { EditorSceneManager.CloseScene(src, true); }   // discard: the reference scene file is not rewritten
            SceneManager.SetActiveScene(prod);

            Physics.SyncTransforms();
            log.AppendLine($"hub unchanged: {hub0 == Ruin01ProductionIntegration.RegionSignature("CWP_Production")}; farm unchanged: {farm0 == Ruin01ProductionIntegration.RegionSignature(F.RegionName)}");
            EditorSceneManager.MarkSceneDirty(prod);
            EditorSceneManager.SaveScene(prod);
            log.AppendLine("saved " + prod.path);
            return log.ToString();
        }

        static string RelPath(Transform root, Transform t) { var s = t.name; while (t.parent != null && t.parent != root) { t = t.parent; s = t.name + "/" + s; } return s; }

        // Invisible, buried MeshCollider covering the jump-start terrace (Jump Rock + start plinth). The jump controller only
        // ray-tests this collider (Collider.Raycast), so it gates "standing on the start terrace" without affecting physics.
        static MeshCollider BuildJumpTerrace(Transform region, Transform gameplay, StringBuilder log)
        {
            var o = region.position; float x0 = -7.5f, x1 = 4.5f, z0 = 17.5f, z1 = 33f;   // flat terrace (2.0..2.2); the gorge edge starts at z 33.5
            var ys = new List<float>();
            for (float x = x0; x <= x1; x += 0.5f) for (float z = z0; z <= z1; z += 0.5f)
                {
                    var hits = Physics.RaycastAll(o + new Vector3(x, 30f, z), Vector3.down, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                        .Where(h => h.collider.name.Contains("Terrain") || h.collider.name.Contains("Plinth")).OrderBy(h => h.distance).ToArray();
                    if (hits.Length > 0) ys.Add(hits[0].point.y - o.y);
                }
            float lo = ys.Min(), hi = ys.Max();
            var go = new GameObject("R1_JumpStartSurface_Terrace"); go.layer = 2;
            go.transform.SetParent(gameplay, false);
            go.transform.position = o + new Vector3((x0 + x1) * 0.5f, lo - 0.03f, (z0 + z1) * 0.5f);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(x1 - x0, z1 - z0, 1f);
            var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            log.AppendLine($"jump start terrace surface: x {x0}..{x1} z {z0}..{z1}, ground {lo:F2}..{hi:F2} ({ys.Count} samples), surface at {lo - 0.03f:F2}");
            if (hi - lo > 0.9f) log.AppendLine("WARNING terrace ground varies more than the jump surface probe reach");
            return mc;
        }

        static void BuildRecovery(Transform region, Transform gameplay, GameObject player, CwpThirdPersonCamera tpc, Transform arrival, Transform shared, StringBuilder log)
        {
            var col = region.Find("Collision");
            Bounds W(string n) => Find(col, n).GetComponent<Collider>().bounds;
            float xMin = W("R1_COL_Outer_W").max.x, xMax = W("R1_COL_Outer_E").min.x, zMin = W("R1_COL_Outer_S").max.z, zMax = W("R1_COL_Outer_N").min.z;
            var go = new GameObject("R1_FallRecovery"); go.transform.SetParent(gameplay, false);
            var rec = go.AddComponent<CwpFallRecovery>();
            rec.player = player.GetComponent<CharacterController>(); rec.movement = player.GetComponent<PlayerMovement>(); rec.followCamera = tpc;
            rec.fallbackSpawn = arrival; rec.killHeight = region.position.y - 5f;
            rec.boundary = new[] { new Vector2(xMin, zMin), new Vector2(xMax, zMin), new Vector2(xMax, zMax), new Vector2(xMin, zMax) };
            rec.fallZones = col.GetComponentsInChildren<Collider>(true).Where(c => c.name.StartsWith("R1_FallZone_")).ToArray();
            rec.enabled = false;
            var router = new GameObject("RegionRecoveryRouter").AddComponent<CwpRegionRecoveryRouter>();
            router.transform.SetParent(shared, false);
            router.player = rec.player;
            router.regions = Object.FindObjectsByType<CwpFallRecovery>(FindObjectsInactive.Include, FindObjectsSortMode.None).OrderBy(r => r.transform.position.x).ToArray();
            log.AppendLine($"Ruin I recovery: boundary x {xMin:F1}..{xMax:F1} z {zMin:F1}..{zMax:F1}, kill y {rec.killHeight}, fall zones {rec.fallZones.Length}, fallback {arrival.name}; router over {router.regions.Length} regions ({string.Join(", ", router.regions.Select(r => r.name))})");
        }
    }
}
