// Migrates the existing Ruin II (Magic Staff / Ritual Chamber) gameplay, the Magical Farm gameplay and the editor Developer Mode
// from MagicWorld_Development.unity into CozyWoodland_Production.unity (editor-only, run once). Same method as Ruin I:
// - the reference scene is opened additively, objects are MOVED out of the in-memory copy and the scene is closed WITHOUT saving;
// - Ruin II gameplay keeps its exact layout (one translation: region-local = old world - (800, 10, 200));
// - the farm simulation is re-rooted at FARM_MK_CoreOrigin and drives the approved placeholder rows (identical plot grid);
// - references into the reference scene are remapped by path to the production shared systems / player / camera / Ruin I, hub
//   destinations go to the new Tidewell gateway, anything else (Final Portal) is cleared and reported.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fyp.Development.Recursion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = Fyp.Development.EnvironmentV2.Production.CozyWoodlandProductionBuilder;
using Sig = Fyp.Development.EnvironmentV2.Production.Ruin01.Ruin01ProductionIntegration;

namespace Fyp.Development.EnvironmentV2.Production.Ruin02
{
    public static class Ruin02GameplayMigration
    {
        const string SourceScene = "Assets/Scenes/MagicWorld_Development.unity";
        static readonly string[] SharedRoots = { "Canvas", "EventSystem", "GameManager", "InteractionHintManager", "FragmentProgressTracker", "AIFeedbackManager", "AncientSpellbookManager" };
        static string Path(Transform t) { var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }
        static string Rel(Transform root, Transform t) { var s = t.name; while (t.parent != null && t.parent != root) { t = t.parent; s = t.name + "/" + s; } return s; }
        // Scene-scoped path lookup that includes inactive objects (GameObject.Find skips inactive panels and may hit the source scene).
        static Transform FindIn(Scene sc, string path)
        {
            var parts = path.Split(new[] { '/' }, 2); var r = sc.GetRootGameObjects().FirstOrDefault(g => g.name == parts[0]);
            return r == null ? null : parts.Length == 1 ? r.transform : r.transform.Find(parts[1]);
        }

        // Repair after Migrate(): re-binds every reference that the reference scene's moved components held into the shared roots
        // (Canvas, GameManager, ...) to the same path in the production scene. Components are matched by relative path + type order.
        public static string RepairSharedRefs()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Leave Play Mode first.");
            var prod = SceneManager.GetActiveScene();
            if (prod.path != B.ScenePath || prod.isDirty) throw new System.InvalidOperationException("Open the saved production scene first.");
            var map = new[] { ("Ruin02_Area", "Region_Ruin02/Gameplay/Ruin02_Area"), ("Ruin02_MagicalFarm", "Region_MagicFarm/Gameplay/Ruin02_MagicalFarm"), ("EditorDeveloperMode", "Production_Gameplay/EditorDeveloperMode") };
            var src = EditorSceneManager.OpenScene(SourceScene, OpenSceneMode.Additive);
            int fixedRefs = 0, crossFixed = 0; var missing = new List<string>();
            try
            {
                foreach (var (s, d) in map)
                {
                    var sRoot = FindIn(src, s); var dRoot = FindIn(prod, d);
                    foreach (var sc in sRoot.GetComponentsInChildren<Component>(true))
                    {
                        if (sc == null || sc is Transform) continue;
                        var rel = sc.transform == sRoot ? null : Rel(sRoot, sc.transform);
                        var dt = rel == null ? dRoot : dRoot.Find(rel);
                        if (dt == null) { missing.Add(d + "/" + rel); continue; }
                        int idx = System.Array.IndexOf(sc.GetComponents(sc.GetType()), sc); var dcs = dt.GetComponents(sc.GetType());
                        if (idx < 0 || idx >= dcs.Length) { missing.Add(d + "/" + rel + ":" + sc.GetType().Name); continue; }
                        var dso = new SerializedObject(dcs[idx]); var p = new SerializedObject(sc).GetIterator(); bool dirty = false;
                        while (p.Next(true))
                        {
                            if (p.propertyType != SerializedPropertyType.ObjectReference || p.objectReferenceValue == null) continue;
                            var o = p.objectReferenceValue; var t = o is Component oc ? oc.transform : o is GameObject og ? og.transform : null;
                            if (t == null || !SharedRoots.Contains(t.root.name)) continue;
                            var dp = dso.FindProperty(p.propertyPath); if (dp == null) continue;
                            var cur = dp.objectReferenceValue; var curT = cur is Component cc ? cc.transform : cur is GameObject cg ? cg.transform : null;
                            if (curT != null && curT.gameObject.scene == prod && Path(curT) == Path(t)) continue;   // already correct
                            var pt = FindIn(prod, Path(t)); if (pt == null) { missing.Add("target " + Path(t)); continue; }
                            Object target = o is GameObject ? pt.gameObject : o is Transform ? pt : (Object)pt.GetComponent(o.GetType());
                            if (target == null) { missing.Add("target " + Path(t) + ":" + o.GetType().Name); continue; }
                            if (cur != null) crossFixed++;
                            dp.objectReferenceValue = target; fixedRefs++; dirty = true;
                        }
                        if (dirty) dso.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
            }
            finally { EditorSceneManager.CloseScene(src, true); }
            SceneManager.SetActiveScene(prod);
            EditorSceneManager.MarkSceneDirty(prod); EditorSceneManager.SaveScene(prod);
            return $"shared refs re-bound: {fixedRefs} (of which {crossFixed} previously wrong/cross-scene); unresolved: {missing.Count}\n" + string.Join("\n", missing.Distinct().Take(30));
        }

        public static string Migrate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Leave Play Mode first.");
            var prod = SceneManager.GetActiveScene();
            if (prod.path != B.ScenePath || prod.isDirty) throw new System.InvalidOperationException("Open the saved production scene first.");
            var region = GameObject.Find(Ruin02RegionBuilder.RegionName)?.transform ?? throw new System.InvalidOperationException("Region_Ruin02 missing (run the builder).");
            var farm = GameObject.Find("Region_MagicFarm").transform;
            if (region.Find("Gameplay") != null || farm.Find("Gameplay") != null) throw new System.InvalidOperationException("Already migrated; restore the checkpoint first.");
            var log = new StringBuilder();
            string hub0 = Sig.RegionSignature("CWP_Production"), r10 = Sig.RegionSignature("Region_Ruin01");

            var player = GameObject.Find("CWP_Player_Wizard_TestOnly"); var cam = GameObject.Find("Main Camera");
            var tpc = cam.GetComponent<CwpThirdPersonCamera>();
            var shared = GameObject.Find("Production_Gameplay").transform;
            Transform RMK(string n) => region.Find("Markers_GameplayMigration/" + n) ?? throw new System.InvalidOperationException(n);
            Transform FMK(string n) => farm.Find("Markers_GameplayMigration/" + n) ?? throw new System.InvalidOperationException(n);
            Transform HMK(string n) => GameObject.Find("CWP_Production/Markers_PlanningOnly/" + n).transform;

            var src = EditorSceneManager.OpenScene(SourceScene, OpenSceneMode.Additive);
            var moved = new List<GameObject>();
            try
            {
                var roots = src.GetRootGameObjects(); GameObject SrcRoot(string n) => roots.First(r => r.name == n);
                // ---- Ruin II gameplay (old Environment ground/boundaries stay behind)
                var area = SrcRoot("Ruin02_Area").transform;
                area.Find("Environment").SetParent(null, true);
                Vector3 delta = RMK("R2_MK_CoreOrigin").position - area.position;
                float worst = new[] { ("SpawnPoints/EntrySpawn", "R2_MK_PlayerArrival"), ("Interactables/ReturnInteractionPoint", "R2_MK_ReturnStone"),
                                      ("Gameplay/RitualChamber/FragmentCollectionPoint", "R2_MK_FragmentCollection"), ("Gameplay/RitualChamber/Staffs/Ice staff", "R2_MK_Staff_Ice") }
                    .Max(p => Vector3.Distance(area.Find(p.Item1).position + delta, RMK(p.Item2).position));
                log.AppendLine($"Ruin II offset {delta}; max marker error {worst:F3} m");
                if (worst > 0.08f) throw new System.InvalidOperationException("Ruin II offset does not match the markers");
                var gameplay = new GameObject("Gameplay").transform; SceneManager.MoveGameObjectToScene(gameplay.gameObject, prod); gameplay.SetParent(region, false);
                area.position += delta; SceneManager.MoveGameObjectToScene(area.gameObject, prod); area.SetParent(gameplay, true); moved.Add(area.gameObject);

                // ---- farm gameplay re-rooted at the approved farm's core origin
                var farmOld = SrcRoot("Ruin02_MagicalFarm").transform;
                var fg = new GameObject("Gameplay").transform; SceneManager.MoveGameObjectToScene(fg.gameObject, prod); fg.SetParent(farm, false);
                farmOld.position = FMK("FARM_MK_CoreOrigin").position; SceneManager.MoveGameObjectToScene(farmOld.gameObject, prod); farmOld.SetParent(fg, true); moved.Add(farmOld.gameObject);

                // ---- Developer Mode (editor-only shortcuts)
                var dev = SrcRoot("EditorDeveloperMode"); SceneManager.MoveGameObjectToScene(dev, prod); dev.transform.SetParent(shared, true); moved.Add(dev);

                // ---- hub Tidewell gateway (Ruin II) + its return destination
                var gate = new GameObject("Hub_Ruin02_Gateway").transform; gate.SetParent(shared, false); gate.position = HMK("P2_MK_Tidewell_TeleportStone").position;
                var hubReturn = new GameObject("HubReturnDestination").transform; hubReturn.SetParent(gate, false); hubReturn.position = HMK("P2_MK_Tidewell_PlayerArrival").position;
                var away = hubReturn.position - gate.position; away.y = 0; hubReturn.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);

                // ---- remap references that still point into the reference scene
                var srcPlayer = SrcRoot("Player"); var srcCam = SrcRoot("Main Camera");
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
                            string rootName = t.root.name; Transform pt = null; Object target = null;
                            if (t.root.gameObject == srcPlayer) pt = t == srcPlayer.transform ? player.transform : player.transform.Find(Rel(srcPlayer.transform, t));
                            else if (t.root.gameObject == srcCam) target = o is CameraFollow ? tpc : o is GameObject ? cam : (Object)cam.GetComponent(o.GetType());
                            else if (SharedRoots.Contains(rootName)) pt = FindIn(prod, Path(t));
                            else if (rootName == "Ruin01_RelocationRoot") pt = FindIn(prod, "Region_Ruin01/Gameplay/" + Rel(t.root, t));
                            else if (rootName == "MainHub" && o is Transform && t.GetComponents<Component>().Length == 1 && !t.name.Contains("Portal")) target = hubReturn;
                            if (pt != null) target = o is GameObject ? pt.gameObject : o is Transform ? pt : (Object)pt.GetComponent(o.GetType());
                            if (target != null)
                            {
                                p.objectReferenceValue = target;
                                if (p.objectReferenceValue != target) throw new System.InvalidOperationException($"type mismatch {Path(c.transform)}.{p.propertyPath}");
                                remapped++;
                            }
                            else { p.objectReferenceValue = null; var k = c.GetType().Name + "." + p.propertyPath.Split('.')[0] + " -> " + Path(t); cleared[k] = cleared.TryGetValue(k, out var v) ? v + 1 : 1; }
                            dirty = true;
                        }
                        if (dirty) so.ApplyModifiedPropertiesWithoutUndo();
                    }
                log.AppendLine($"references remapped: {remapped}; cleared: {cleared.Values.Sum()}");
                foreach (var kv in cleared) log.AppendLine("   cleared " + kv.Key + (kv.Value > 1 ? " x" + kv.Value : ""));

                var devPanel = dev.GetComponent<RuinDeveloperPanel>();
                devPanel.mainHubSpawn = HMK("P1_MK_Entrance_Spawn"); EditorUtility.SetDirty(devPanel);
                log.AppendLine($"developer panel: hub={devPanel.mainHubSpawn?.name} ruin01={devPanel.ruin01JumpStart?.name} ruin02={devPanel.ruin02EntrySpawn?.name} farm={devPanel.farmEntrySpawn?.name} jump={devPanel.jumpController?.name} finalPortal={(devPanel.finalPortalSpawn ? devPanel.finalPortalSpawn.name : "none (Final Portal not migrated)")}");

                // ---- farm: drive the approved placeholder rows; real return stone / console / status replace the visual placeholders
                var ph = farm.Find("Gameplay_Placeholders/HarvestField_Placeholder");
                var legacy = new GameObject("_LegacyRows_Inactive").transform; legacy.SetParent(farmOld, false); legacy.gameObject.SetActive(false);
                foreach (var rn in new[] { "Row01", "Row02", "Row03" })
                {
                    var oldRow = farmOld.Find(rn); oldRow.name = rn + "_Legacy"; oldRow.SetParent(legacy, true);
                    ph.Find(rn).SetParent(farmOld, true);
                }
                farmOld.Find("FarmPlatform").gameObject.SetActive(false);
                var stone = farmOld.Find("FarmReturnPoint/TeleportStone"); var rp = farmOld.Find("FarmReturnPoint");
                var sd = FMK("FARM_MK_ReturnStone").position - stone.position; sd.y = 0; rp.position += sd;
                farm.Find("Gameplay_Placeholders/ReturnStone_Placeholder_VisualOnly").gameObject.SetActive(false);
                var entry = farmOld.Find("FarmEntrySpawn"); entry.position = FMK("FARM_MK_PlayerArrival").position + Vector3.up * 0.12f; entry.rotation = Quaternion.identity;
                var console = farmOld.Find("HarvestConsole"); var cv = console.Find("ConsoleVisual");
                var cd = FMK("FARM_MK_HarvestConsole").position - console.position; cd.y = 0; console.position += cd;
                bool cvReferenced = farmOld.GetComponentsInChildren<Component>(true).Any(c => c != null && !(c is Transform) && !c.transform.IsChildOf(cv) && References(c, cv));
                if (!cvReferenced) cv.gameObject.SetActive(false);
                farm.Find("Gameplay_Placeholders/StatusBoard_Placeholder/StatusText").gameObject.SetActive(false);
                var sim = farmOld.GetComponent<Ruin02FarmSimulation>();
                int soils = 0, carrots = 0;
                for (int r = 1; r <= 3; r++) for (int k = 1; k <= 10; k++) { var pl = farmOld.Find($"Row{r:00}/Plot{k:00}"); if (pl?.Find("Soil")?.GetComponent<MeshRenderer>() != null) soils++; if (pl?.Find("Carrot") != null) carrots++; }
                log.AppendLine($"farm: rows re-rooted (soil {soils}/30, carrots {carrots}/15), console at marker (old visual {(cvReferenced ? "kept, referenced" : "hidden, workbench is the visual")}), return stone at marker, entry at arrival marker");

                // ---- rock orientation: rune faces the approach
                log.AppendLine("Ruin II return stone: " + FaceRune(area.Find("Interactables/ReturnInteractionPoint/ReturnMagicRock"), RMK("R2_MK_FragmentCollection").position));
                log.AppendLine("farm return stone: " + FaceRune(stone, FMK("FARM_MK_PlayerArrival").position));

                // ---- travel: hub -> Ruin II entry; Ruin II stone -> hub / farm (existing state machine)
                var entrance = gate.gameObject.AddComponent<RuinEntrance>();
                entrance.player = player.transform; entrance.destination = area.Find("SpawnPoints/EntrySpawn"); entrance.teleportManager = Object.FindFirstObjectByType<TeleportManager>();
                entrance.interactionDistance = 3f; entrance.useSharedInteraction = true; entrance.sharedHint = "Press [E] to Travel to Ruin II";
                int toHub = moved.SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true)).Count(m => m != null && References(m, hubReturn));
                log.AppendLine($"travel: hub Tidewell gateway -> EntrySpawn; components returning to the hub: {toHub}");

                // ---- shared interaction registry
                var ihm = Object.FindFirstObjectByType<InteractionHintManager>();
                var iso = new SerializedObject(ihm); var arr = iso.FindProperty("interactionTargets");
                var keep = new List<Object>(); for (int i = 0; i < arr.arraySize; i++) { var v = arr.GetArrayElementAtIndex(i).objectReferenceValue; if (v != null) keep.Add(v); }
                var add = new List<Object> { entrance, area.GetComponentInChildren<Ruin02ReturnGate>(true), area.GetComponentInChildren<Ruin02BookInteraction>(true),
                    area.GetComponentInChildren<Ruin02PracticeController>(true), area.GetComponentInChildren<Ruin02FragmentReveal>(true),
                    farmOld.GetComponentInChildren<Ruin02HarvestConsole>(true), farmOld.Find("FarmReturnPoint").GetComponent<Ruin02FarmAccess>() };
                foreach (var a in add) if (a != null && !keep.Contains(a)) keep.Add(a);
                arr.arraySize = keep.Count; for (int i = 0; i < keep.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = keep[i];
                iso.ApplyModifiedPropertiesWithoutUndo();
                log.AppendLine($"interaction targets ({keep.Count}): " + string.Join(", ", keep.Select(k => ((Component)k).name)));

                // ---- fall recovery: Ruin II profile (inside the boundary ring), router includes it
                var ringBoxes = region.Find("Collision/R2_COL_Boundary").Cast<Transform>().Select(t => t.position).ToList();
                var ctr = region.position + new Vector3(0, 0, 1);
                var rgo = new GameObject("R2_FallRecovery"); rgo.transform.SetParent(gameplay, false);
                var rec = rgo.AddComponent<CwpFallRecovery>();
                rec.player = player.GetComponent<CharacterController>(); rec.movement = player.GetComponent<PlayerMovement>(); rec.followCamera = tpc;
                rec.fallbackSpawn = area.Find("SpawnPoints/EntrySpawn"); rec.killHeight = region.position.y - 5f;
                rec.boundary = ringBoxes.Select(p => { var d = ctr - p; d.y = 0; var q = p + d.normalized * 1.0f; return new Vector2(q.x, q.z); }).ToArray();
                rec.enabled = false;
                var router = shared.GetComponentInChildren<CwpRegionRecoveryRouter>(true);
                router.regions = Object.FindObjectsByType<CwpFallRecovery>(FindObjectsInactive.Include, FindObjectsSortMode.None).OrderBy(r => r.transform.position.x).ToArray();
                EditorUtility.SetDirty(router);
                log.AppendLine($"Ruin II recovery: {rec.boundary.Length}-point boundary, kill y {rec.killHeight}, fallback EntrySpawn; router regions: {string.Join(", ", router.regions.Select(r => r.name))}");
            }
            finally { EditorSceneManager.CloseScene(src, true); }
            SceneManager.SetActiveScene(prod);
            Physics.SyncTransforms();
            log.AppendLine($"hub unchanged: {hub0 == Sig.RegionSignature("CWP_Production")}; Ruin I unchanged: {r10 == Sig.RegionSignature("Region_Ruin01")}");
            EditorSceneManager.MarkSceneDirty(prod); EditorSceneManager.SaveScene(prod);
            log.AppendLine("saved " + prod.path);
            return log.ToString();
        }

        static bool References(Component c, Transform target)
        {
            var p = new SerializedObject(c).GetIterator();
            while (p.Next(true))
                if (p.propertyType == SerializedPropertyType.ObjectReference && p.objectReferenceValue != null)
                {
                    var o = p.objectReferenceValue; var t = o is Component oc ? oc.transform : o is GameObject og ? og.transform : null;
                    if (t != null && t.IsChildOf(target)) return true;
                }
            return false;
        }

        // Rotates a MagicRock visual about its own pivot so the emissive rune submesh faces 'toward' (position unchanged).
        public static string FaceRune(Transform rock, Vector3 toward)
        {
            var mr = rock.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.sharedMaterials.Any(m => m != null && m.name.Contains("Emission")));
            if (mr == null) return "no rune submesh";
            var mesh = mr.GetComponent<MeshFilter>().sharedMesh; int si = System.Array.FindIndex(mr.sharedMaterials, m => m != null && m.name.Contains("Emission"));
            if (si >= mesh.subMeshCount) return "rune submesh index out of range";
            var v = mesh.vertices; var idx = mesh.GetTriangles(si); var c = Vector3.zero; foreach (var i in idx) c += v[i]; c /= Mathf.Max(1, idx.Length);
            Vector3 Rune() { var d = mr.transform.TransformPoint(c) - rock.position; d.y = 0; return d; }
            var want = toward - rock.position; want.y = 0; var pos = rock.position; float before = Vector3.Angle(Rune(), want);
            rock.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(Rune(), want, Vector3.up), Vector3.up) * rock.rotation; rock.position = pos;
            return $"rune angle {before:F0} -> {Vector3.Angle(Rune(), want):F0} deg";
        }
    }
}
