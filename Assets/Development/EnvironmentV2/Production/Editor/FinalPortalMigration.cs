// Migrates the Final Portal gameplay (BrokenPortal: FinalPortalInteraction + PortalReconstruction, PortalRestorationManager:
// PortalRestorationController + FinalPortalSequence) from MagicWorld_Development.unity into CozyWoodland_Production.unity, aligned
// onto the hub's existing V03 portal (the visual-only copy is deactivated, not deleted). The legacy base-case quiz becomes an
// OPTIONAL trial on its own stone beside the portal: it grants nothing and never touches the fragment gate or the restoration.
// Same method as the region migrations: source opened additively, objects moved, scene closed WITHOUT saving. Editor-only, run once.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fyp.Development.Progress;
using Fyp.Development.Recursion;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Sig = Fyp.Development.EnvironmentV2.Production.Ruin01.Ruin01ProductionIntegration;

namespace Fyp.Development.EnvironmentV2.Production
{
    public static class FinalPortalMigration
    {
        const string SourceScene = "Assets/Scenes/MagicWorld_Development.unity";
        static readonly string[] SharedRoots = { "Canvas", "EventSystem", "GameManager", "InteractionHintManager", "FragmentProgressTracker", "AIFeedbackManager", "AncientSpellbookManager" };
        static string Path(Transform t) { var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }
        static string Rel(Transform root, Transform t) { var s = t.name; while (t.parent != null && t.parent != root) { t = t.parent; s = t.name + "/" + s; } return s; }
        static Transform FindIn(Scene sc, string path)
        {
            var parts = path.Split(new[] { '/' }, 2); var r = sc.GetRootGameObjects().FirstOrDefault(g => g.name == parts[0]);
            return r == null ? null : parts.Length == 1 ? r.transform : r.transform.Find(parts[1]);
        }

        public static string Migrate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Leave Play Mode first.");
            var prod = SceneManager.GetActiveScene();
            if (prod.path != CozyWoodlandProductionBuilder.ScenePath || prod.isDirty) throw new System.InvalidOperationException("Open the saved production scene first.");
            var shared = FindIn(prod, "Production_Gameplay");
            if (shared.Find("Hub_FinalPortal") != null) throw new System.InvalidOperationException("Already migrated; restore the checkpoint first.");
            var visual = FindIn(prod, "CWP_Production/VisualOnly_References/FinalPortal_V03_VisualOnly") ?? throw new System.InvalidOperationException("hub portal visual missing");
            var sigs = new[] { "Region_Ruin01", "Region_Ruin02", "Region_MagicFarm" }.ToDictionary(n => n, Sig.RegionSignature);
            var log = new StringBuilder();
            var player = FindIn(prod, "CWP_Player_Wizard_TestOnly").gameObject; var cam = FindIn(prod, "Main Camera").gameObject;
            var tpc = cam.GetComponent<CwpThirdPersonCamera>();

            var src = EditorSceneManager.OpenScene(SourceScene, OpenSceneMode.Additive);
            var moved = new List<GameObject>(); PortalInteraction optional = null;
            try
            {
                var roots = src.GetRootGameObjects(); GameObject SrcRoot(string n) => roots.First(r => r.name == n);
                var mainHub = SrcRoot("MainHub").transform;
                var portal = mainHub.Find("BrokenPortal"); var mgr = SrcRoot("PortalRestorationManager");
                var seq = mgr.GetComponent<FinalPortalSequence>();
                var focus = seq.portalFocus; var testSpawn = mainHub.Find("FinalPortalTestSpawn");
                if (focus != null && focus.IsChildOf(mainHub) && !focus.IsChildOf(portal)) focus.SetParent(portal, true);
                testSpawn.SetParent(portal, true);
                portal.SetParent(null, true);

                // align the gameplay portal onto the hub's V03 portal (same prefab, same scale)
                var broken = portal.Find("FinalPortal_V03_Broken");
                var rot = visual.rotation * Quaternion.Inverse(broken.rotation);
                portal.rotation = rot * portal.rotation; portal.position += visual.position - broken.position;
                log.AppendLine($"portal aligned: position error {Vector3.Distance(broken.position, visual.position):F3} m, angle error {Quaternion.Angle(broken.rotation, visual.rotation):F2} deg, scale {broken.lossyScale.x:F2} vs {visual.lossyScale.x:F2}");

                var root = new GameObject("Hub_FinalPortal").transform; root.SetParent(shared, false);
                SceneManager.MoveGameObjectToScene(portal.gameObject, prod); portal.SetParent(root, true); moved.Add(portal.gameObject);
                SceneManager.MoveGameObjectToScene(mgr, prod); mgr.transform.SetParent(root, true); moved.Add(mgr);
                visual.gameObject.SetActive(false);

                // remap references into the reference scene (player, camera, shared roots); old hub ruins (glow targets) are cleared
                var srcPlayer = SrcRoot("Player"); var srcCam = SrcRoot("Main Camera");
                var cleared = new SortedDictionary<string, int>(); int remapped = 0;
                foreach (var go in moved) foreach (var c in go.GetComponentsInChildren<Component>(true))
                    {
                        if (c == null || c is Transform) continue;
                        var so = new SerializedObject(c); var p = so.GetIterator(); bool dirty = false;
                        while (p.Next(true))
                        {
                            if (p.propertyType != SerializedPropertyType.ObjectReference || p.objectReferenceValue == null) continue;
                            var o = p.objectReferenceValue; var t = o is Component oc ? oc.transform : o is GameObject og ? og.transform : null;
                            if (t == null || t.gameObject.scene != src) continue;
                            Transform pt = null; Object target = null;
                            if (t.root.gameObject == srcPlayer) pt = t == srcPlayer.transform ? player.transform : player.transform.Find(Rel(srcPlayer.transform, t));
                            else if (t.root.gameObject == srcCam) target = o is CameraFollow ? tpc : o is GameObject ? cam : (Object)cam.GetComponent(o.GetType());
                            else if (SharedRoots.Contains(t.root.name)) pt = FindIn(prod, Path(t));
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

                // ---- optional base-case trial on its own stone beside the portal (never part of the gate)
                var side = visual.right; side.y = 0; side.Normalize(); var fwd = visual.forward; fwd.y = 0; fwd.Normalize();
                var spot = visual.position + side * 6.5f + fwd * 2.5f;
                if (Physics.Raycast(spot + Vector3.up * 30f, Vector3.down, out var hit, 60f, ~0, QueryTriggerInteraction.Ignore)) spot.y = hit.point.y;
                var trial = new GameObject("FinalPortal_OptionalChallenge").transform; trial.SetParent(root, false); trial.position = spot;
                var face = visual.position - spot; face.y = 0; trial.rotation = Quaternion.LookRotation(-side, Vector3.up);
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>(CozyWoodlandProductionBuilder.Root + "/Prefabs/Modules/LIB_Rune_Monolith_Amber.prefab");
                if (pf != null)
                {
                    var vis = (GameObject)PrefabUtility.InstantiatePrefab(pf, trial); vis.name = "TrialStone_Visual"; vis.transform.localPosition = Vector3.zero; vis.transform.localRotation = Quaternion.identity;
                    var mf = vis.GetComponentInChildren<MeshFilter>();
                    if (mf != null) { var bc = mf.gameObject.AddComponent<BoxCollider>(); bc.center = mf.sharedMesh.bounds.center; bc.size = mf.sharedMesh.bounds.size; }
                }
                optional = trial.gameObject.AddComponent<PortalInteraction>();
                var canvas = FindIn(prod, "Canvas"); var panel = canvas.Find("ChallengePanel").gameObject;
                optional.player = player.transform; optional.challengePanel = panel; optional.cursorManager = FindIn(prod, "GameManager").GetComponent<CursorManager>();
                optional.useSharedInteraction = true; optional.interactionDistance = 3f;
                optional.sharedHint = "Optional Trial: Base Case Spell\nPress [E] to Begin";
                var bcc = panel.GetComponent<BaseCaseChallenge>(); bcc.portalInteraction = optional; EditorUtility.SetDirty(bcc);
                // Continue only closes the trial (CompletePortal = trial done); it no longer calls RestoreMagic (the gate owns restoration)
                void Rebind(string button, UnityAction action)
                {
                    var b = panel.transform.Find(button).GetComponent<UnityEngine.UI.Button>();
                    for (int i = b.onClick.GetPersistentEventCount() - 1; i >= 0; i--) UnityEventTools.RemovePersistentListener(b.onClick, i);
                    UnityEventTools.AddVoidPersistentListener(b.onClick, action); EditorUtility.SetDirty(b);
                }
                Rebind("ContinueButton", optional.CompletePortal); Rebind("CloseButton", optional.CloseChallenge);
                log.AppendLine($"optional trial at {spot:F1} ({Vector3.Distance(spot, visual.position):F1} m from the portal), Continue -> CompletePortal, Close -> CloseChallenge");

                // ---- developer shortcut + interaction registry
                var dev = FindIn(prod, "Production_Gameplay/EditorDeveloperMode").GetComponent<RuinDeveloperPanel>();
                var spawn = portal.Find("FinalPortalTestSpawn");
                dev.finalPortalSpawn = spawn; EditorUtility.SetDirty(dev);
                log.AppendLine($"developer: finalPortalSpawn={spawn.position:F1} button={(dev.finalPortalButton ? dev.finalPortalButton.name : "MISSING")} fragmentProgress={(dev.fragmentProgress ? "ok" : "MISSING")}");
                var ihm = Object.FindFirstObjectByType<InteractionHintManager>();
                var iso = new SerializedObject(ihm); var arr = iso.FindProperty("interactionTargets");
                var keep = new List<Object>(); for (int i = 0; i < arr.arraySize; i++) { var v = arr.GetArrayElementAtIndex(i).objectReferenceValue; if (v != null) keep.Add(v); }
                foreach (var a in new Object[] { portal.GetComponent<FinalPortalInteraction>(), optional }) if (a != null && !keep.Contains(a)) keep.Add(a);
                arr.arraySize = keep.Count; for (int i = 0; i < keep.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = keep[i];
                iso.ApplyModifiedPropertiesWithoutUndo();
                var legacy = portal.GetComponent<PortalInteraction>();
                log.AppendLine($"interaction targets: {keep.Count}; gate PortalInteraction (legacy quiz) enabled={(legacy != null && legacy.enabled)}");
            }
            finally { EditorSceneManager.CloseScene(src, true); }
            SceneManager.SetActiveScene(prod);
            foreach (var kv in sigs) log.AppendLine($"{kv.Key} unchanged: {kv.Value == Sig.RegionSignature(kv.Key)}");
            EditorSceneManager.MarkSceneDirty(prod); EditorSceneManager.SaveScene(prod);
            log.AppendLine("saved " + prod.path);
            return log.ToString();
        }
    }
}
