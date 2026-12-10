using System.Collections.Generic;
using System.Linq;
using Fyp.Development.EnvironmentV2.Production;
using Fyp.Development.Progress;
using Fyp.Development.Story;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Fyp.Development.Recursion.EditorTools
{
    /// <summary>
    /// Ruin III Phase 3: hub gateway at the Sealed shrine stone (locked until the main story is completed), the Ruin III
    /// Return Stone (always available), the hub return arrival, interaction registry entries and the ending panel's
    /// optional reminder. Idempotent; refuses in Play Mode, on a dirty scene or another scene; saves the scene.
    /// </summary>
    public static class Ruin03TravelInstaller
    {
        const string ScenePath = "Assets/Scenes/CozyWoodland_Production.unity";
        const string ReminderText = "An additional trial awaits in Ruin III. Complete the Guardian's Trial to unlock a special blessing from the Ancient Tree.";

        [MenuItem("Tools/FYP/Ruin III/Install Travel and Unlock (Phase 3)")]
        static void Menu() => Debug.Log(Install());

        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Refused: Play Mode.";
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) return "Refused: open " + ScenePath;
            if (scene.isDirty) return "Refused: save the scene first.";

            var gameplay = GameObject.Find("Production_Gameplay")?.transform;
            var r2Gate = gameplay != null ? gameplay.Find("Hub_Ruin02_Gateway")?.GetComponent<RuinEntrance>() : null;
            var stone = GameObject.Find("CWP_Production/VisualOnly_References/P2_Sealed_TeleportStone_VisualOnly")?.transform;
            var stoneMarker = GameObject.Find("CWP_Production/Markers_PlanningOnly/P2_MK_Sealed_TeleportStone")?.transform;
            var hubArrival = GameObject.Find("CWP_Production/Markers_PlanningOnly/P2_MK_Sealed_PlayerArrival")?.transform;
            var hubApproach = GameObject.Find("CWP_Production/Markers_PlanningOnly/P2_MK_Sealed_ApproachDirection")?.transform;
            var region = GameObject.Find("Region_Ruin03")?.transform;
            var markers = region != null ? region.Find("Markers_GameplayMigration") : null;
            var r3Arrival = markers != null ? markers.Find("R3_MK_PlayerArrival") : null;
            var r3Return = markers != null ? markers.Find("R3_MK_ReturnStone") : null;
            var portal = Object.FindFirstObjectByType<FinalPortalInteraction>(FindObjectsInactive.Include);
            var tracker = Object.FindFirstObjectByType<FragmentProgressTracker>(FindObjectsInactive.Include);
            var story = Object.FindFirstObjectByType<StoryDirector>(FindObjectsInactive.Include);
            var sim = Object.FindFirstObjectByType<Ruin03CrystalSimulation>(FindObjectsInactive.Include);
            var restoration = Object.FindFirstObjectByType<Ruin03LibraryRestoration>(FindObjectsInactive.Include);
            var hints = Object.FindFirstObjectByType<InteractionHintManager>(FindObjectsInactive.Include);
            var effects = restoration != null ? restoration.effects : null;
            var missing = new List<string>();
            void Need(Object o, string n) { if (o == null) missing.Add(n); }
            Need(gameplay, "Production_Gameplay"); Need(r2Gate, "Hub_Ruin02_Gateway"); Need(stone, "P2_Sealed_TeleportStone_VisualOnly");
            Need(stoneMarker, "P2_MK_Sealed_TeleportStone"); Need(hubArrival, "P2_MK_Sealed_PlayerArrival"); Need(hubApproach, "P2_MK_Sealed_ApproachDirection");
            Need(r3Arrival, "R3_MK_PlayerArrival"); Need(r3Return, "R3_MK_ReturnStone"); Need(portal, "FinalPortalInteraction");
            Need(tracker, "FragmentProgressTracker"); Need(story, "StoryDirector"); Need(sim, "Ruin03CrystalSimulation");
            Need(restoration, "Ruin03LibraryRestoration"); Need(hints, "InteractionHintManager");
            if (missing.Count > 0) return "Refused, missing: " + string.Join(", ", missing);

            // ---- hub gateway at the Sealed shrine stone
            var gate = Child(gameplay, "Hub_Ruin03_Gateway");
            Undo.RecordObject(gate, "Ruin III gateway");
            gate.position = stoneMarker.position; gate.rotation = Quaternion.identity;
            var hubReturn = Child(gate, "HubReturnDestination");
            Undo.RecordObject(hubReturn, "Ruin III hub return");
            Vector3 arrive = Ground(hubArrival.position);
            Vector3 face = hubApproach.position - hubArrival.position; face.y = 0f;   // out through the shrine gate
            hubReturn.SetPositionAndRotation(arrive, Quaternion.LookRotation(face.normalized, Vector3.up));

            var motes = BuildMotes(gate, stone.position, effects);
            var gateStone = Get<Ruin03TravelStone>(gate.gameObject);
            Undo.RecordObject(gateStone, "Ruin III gateway");
            Common(gateStone, r2Gate, story, sim, restoration);
            gateStone.destination = r3Arrival;
            gateStone.interactionDistance = 3f;
            gateStone.travelHint = "Press [E] to Travel to Ruin III";
            gateStone.requireMainStory = true;
            gateStone.progress = tracker;
            gateStone.toast = portal.toast;
            gateStone.runeRenderers = stone.GetComponentsInChildren<Renderer>(true);
            gateStone.runeLight = stone.GetComponentInChildren<Light>(true);
            gateStone.unlockedMotes = motes;
            EditorUtility.SetDirty(gateStone);

            // ---- Ruin III Return Stone (always available)
            var ret = Child(region, "R3_ReturnStone");
            Undo.RecordObject(ret, "Ruin III return stone");
            ret.SetPositionAndRotation(r3Return.position, Quaternion.identity);
            var retStone = Get<Ruin03TravelStone>(ret.gameObject);
            Undo.RecordObject(retStone, "Ruin III return stone");
            Common(retStone, r2Gate, story, sim, restoration);
            retStone.destination = hubReturn;
            retStone.interactionDistance = 3f;   // as the Ruin II return stone
            retStone.travelHint = "Press [E] to return to Hub";
            retStone.requireMainStory = false;
            retStone.progress = null; retStone.toast = null;
            retStone.runeRenderers = new Renderer[0]; retStone.runeLight = null; retStone.unlockedMotes = null;
            EditorUtility.SetDirty(retStone);
            string label = BuildReturnVisual(ret, r3Arrival.position);

            // ---- interaction registry
            Undo.RecordObject(hints, "Ruin III targets");
            var targets = (hints.interactionTargets ?? new MonoBehaviour[0]).Where(t => t != null).ToList();
            foreach (var t in new MonoBehaviour[] { gateStone, retStone }) if (!targets.Contains(t)) targets.Add(t);
            hints.interactionTargets = targets.ToArray();
            EditorUtility.SetDirty(hints);

            // ---- ending panel reminder. The text needs two lines: the single-line footer gives up 0.03 of its
            // lower edge so the reminder strip grows; title, chips, story, button and panel stay where they are.
            string reminder = "not found";
            foreach (var t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name != "Ruin3OptionalReminder") continue;
                Undo.RecordObject(t, "Ruin III reminder"); Undo.RecordObject(t.gameObject, "Ruin III reminder");
                Undo.RecordObject(t.rectTransform, "Ruin III reminder");
                t.text = ReminderText;
                t.textWrappingMode = TextWrappingModes.Normal;
                t.enableAutoSizing = true; t.fontSizeMin = 18f; t.fontSizeMax = 22f;
                t.rectTransform.anchorMin = new Vector2(.08f, .178f); t.rectTransform.anchorMax = new Vector2(.92f, .272f);
                t.gameObject.SetActive(true);
                EditorUtility.SetDirty(t); EditorUtility.SetDirty(t.rectTransform);
                var footer = t.transform.parent.Find("Footer") as RectTransform;
                if (footer != null)
                {
                    Undo.RecordObject(footer, "Ruin III reminder");
                    footer.anchorMin = new Vector2(.08f, .275f); footer.anchorMax = new Vector2(.92f, .335f);
                    EditorUtility.SetDirty(footer);
                }
                reminder = "active, two-line strip";
            }

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            return $"Ruin III travel installed: gateway at {gate.position:F1} -> {r3Arrival.name}; hub return {hubReturn.position:F2} yaw {hubReturn.eulerAngles.y:F0}; " +
                   $"return stone at {ret.position:F1} label={label}; targets={hints.interactionTargets.Length}; reminder={reminder}; saved={saved}";
        }

        static void Common(Ruin03TravelStone s, RuinEntrance template, StoryDirector story, Ruin03CrystalSimulation sim, Ruin03LibraryRestoration restoration)
        {
            s.player = template.player;
            s.teleportManager = template.teleportManager;
            s.alignCameraOnArrival = template.alignCameraOnArrival;
            s.story = story; s.simulation = sim; s.restoration = restoration;
        }

        /// <summary>Subtle gold motes rising around the unlocked stone (same particle material as the shared magic moments).</summary>
        static ParticleSystem BuildMotes(Transform gate, Vector3 at, MagicMomentEffects effects)
        {
            var t = Child(gate, "UnlockedMotes");
            t.SetPositionAndRotation(at + Vector3.up * .2f, Quaternion.Euler(-90f, 0f, 0f));
            var ps = Get<ParticleSystem>(t.gameObject);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.duration = 4f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.25f, .6f);
            main.startSize = new ParticleSystem.MinMaxCurve(.07f, .16f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .78f, .3f, .9f), new Color(1f, .62f, .18f, .7f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;
            var em = ps.emission; em.rateOverTime = 9f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = .9f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .25f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var noise = ps.noise; noise.enabled = true; noise.strength = .25f; noise.frequency = .6f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (effects != null && effects.burst != null) r.sharedMaterial = effects.burst.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        const string Ruin02Return = "Region_Ruin02/Gameplay/Ruin02_Area/Interactables/ReturnInteractionPoint";

        /// <summary>
        /// The same return stone as Ruin II (and Ruin I): FantasyForest MagicRock_01 prefab instance at the same scale with
        /// its box collider, the cyan FypEmissionTint, the cyan TeleportGlow light and the billboard "Magic Return Stone"
        /// label. Settings are copied from the live Ruin II stone so the two stay identical. The label's Ruin II state
        /// component is not copied (it would rename this stone from Ruin II progress).
        /// </summary>
        static string BuildReturnVisual(Transform parent, Vector3 faceToward)
        {
            var srcRoot = GameObject.Find(Ruin02Return)?.transform;
            var srcRock = srcRoot != null ? srcRoot.Find("ReturnMagicRock") : null;
            var srcLabel = srcRoot != null ? srcRoot.Find("DestinationLabel") : null;
            var prefab = srcRock != null ? PrefabUtility.GetCorrespondingObjectFromSource(srcRock.gameObject) : null;
            if (srcRock == null || srcLabel == null || prefab == null) return "Ruin II template missing";

            // Keep the owner's in-scene size/label height adjustments (9 Dec: rock 0.95, label y 2.07) on a rerun.
            var oldRock = parent.Find("ReturnMagicRock"); var oldLabel = parent.Find("DestinationLabel");
            Vector3? keepScale = oldRock != null ? oldRock.localScale : (Vector3?)null;
            float? keepLabelY = oldRock != null && oldLabel != null ? oldLabel.localPosition.y : (float?)null;
            // Replace any earlier Ruin III visual (the Phase 3 label-only version included).
            foreach (var n in new[] { "ReturnMagicRock", "DestinationLabel" })
            {
                var old = parent.Find(n);
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            }

            var rockGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            Undo.RegisterCreatedObjectUndo(rockGo, "Ruin III return stone");
            rockGo.name = "ReturnMagicRock";
            var rock = rockGo.transform;
            rock.localPosition = Vector3.zero;
            rock.localScale = keepScale ?? srcRock.localScale;
            // Ruin II's rune side faces the approach: keep its yaw relative to the direction from the stone to where the
            // player arrives (Ruin II: toward its entry spawn); here, toward the Ruin III arrival point.
            Vector3 toArrival = faceToward - parent.position; toArrival.y = 0f;
            var srcEntry = GameObject.Find("Region_Ruin02/Gameplay/Ruin02_Area/SpawnPoints/EntrySpawn")?.transform;
            float yawOffset = 0f;
            if (srcEntry != null)
            {
                Vector3 srcTo = srcEntry.position - srcRock.position; srcTo.y = 0f;
                yawOffset = srcRock.eulerAngles.y - Quaternion.LookRotation(srcTo).eulerAngles.y;
            }
            rock.rotation = Quaternion.Euler(0f, Quaternion.LookRotation(toArrival).eulerAngles.y + yawOffset, 0f);

            var srcBox = srcRock.GetComponent<BoxCollider>();
            if (srcBox != null) EditorUtility.CopySerialized(srcBox, Get<BoxCollider>(rockGo));
            var srcTint = srcRock.GetComponent<Fyp.Development.UI.FypEmissionTint>();
            if (srcTint != null)
            {
                var tint = Get<Fyp.Development.UI.FypEmissionTint>(rockGo);
                tint.emission = srcTint.emission;
                tint.targets = rockGo.GetComponentsInChildren<MeshRenderer>(true);
                EditorUtility.SetDirty(tint);
            }
            // Ruin II keeps the LOD mesh collider off and uses the box only.
            foreach (var mc in rockGo.GetComponentsInChildren<MeshCollider>(true))
            {
                var srcMc = srcRock.GetComponentsInChildren<MeshCollider>(true).FirstOrDefault(m => m.name == mc.name);
                if (srcMc != null) { mc.enabled = srcMc.enabled; EditorUtility.SetDirty(mc); }
            }
            var srcGlow = srcRock.Find("TeleportGlow");
            if (srcGlow != null)
            {
                var glow = Object.Instantiate(srcGlow.gameObject, rock);
                Undo.RegisterCreatedObjectUndo(glow, "Ruin III return glow");
                glow.name = "TeleportGlow";
                glow.transform.localPosition = srcGlow.localPosition; glow.transform.localRotation = srcGlow.localRotation;
                glow.transform.localScale = srcGlow.localScale;
            }

            var labelGo = Object.Instantiate(srcLabel.gameObject, parent);
            Undo.RegisterCreatedObjectUndo(labelGo, "Ruin III return label");
            labelGo.name = "DestinationLabel";
            foreach (var c in labelGo.GetComponents<Ruin02ReturnStoneLabel>()) Object.DestroyImmediate(c);
            labelGo.transform.localPosition = new Vector3(0f, keepLabelY ?? srcLabel.localPosition.y, 0f);
            labelGo.transform.localRotation = srcLabel.localRotation;
            labelGo.transform.localScale = srcLabel.localScale;
            var tmp = labelGo.GetComponent<TMP_Text>();
            if (tmp != null) { tmp.text = "Magic Return Stone"; EditorUtility.SetDirty(tmp); }
            labelGo.SetActive(true);
            return "MagicRock_01 x" + rock.localScale.x.ToString("F1") + " yaw " + rock.eulerAngles.y.ToString("F0");
        }

        static Vector3 Ground(Vector3 p)
        {
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 4f, Vector3.down, 10f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                return h.point + Vector3.up * .05f;
            return p;
        }

        static Transform Child(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t != null) return t;
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Ruin III travel");
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static T Get<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : Undo.AddComponent<T>(go);
        }
    }
}
