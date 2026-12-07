// Moves the validated Region_Ruin01 hierarchy from the isolated preview scene into CozyWoodland_Production.unity (editor-only).
// - The preview scene is opened additively, its Region_Ruin01 root is MOVED (prefab connections kept), and the preview scene is
//   closed WITHOUT saving, so Ruin01_Environment_Preview.unity stays byte-identical as the development checkpoint.
// - Preview lighting, the preview camera and scene settings are not transferred (the production scene keeps its shared systems).
// - Main Hub (CWP_Production, player, Main Camera) and Region_MagicFarm are verified unchanged by signature before/after.
// - Adds an empty, renderer-free Region_Ruin02_Reserved root at the planned Ruin II origin (1500, 0, 0).
// Gameplay is not migrated. Build Settings are not touched.
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = Fyp.Development.EnvironmentV2.Production.CozyWoodlandProductionBuilder;
using F = Fyp.Development.EnvironmentV2.Production.MagicFarm.MagicFarmRegionBuilder;

namespace Fyp.Development.EnvironmentV2.Production.Ruin01
{
    public static class Ruin01ProductionIntegration
    {
        public const string Ruin02Reserved = "Region_Ruin02_Reserved";
        public static readonly Vector3 Ruin02Origin = new Vector3(1500f, 0f, 0f);

        public static string RegionSignature(string rootName)
        {
            var g = GameObject.Find(rootName); if (g == null) return rootName + ":missing";
            var sb = new StringBuilder();
            foreach (var t in g.GetComponentsInChildren<Transform>(true))
                sb.Append(t.name).Append(t.position.ToString("F4")).Append(t.rotation.ToString("F4")).Append(t.lossyScale.ToString("F4"))
                  .Append(t.gameObject.activeSelf).Append(t.gameObject.layer).Append(t.GetComponents<Component>().Length).Append(';');
            using (var sha = System.Security.Cryptography.SHA1.Create())
                return System.BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", "").Substring(0, 16);
        }

        public static string Integrate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Leave Play Mode first.");
            var prod = SceneManager.GetActiveScene();
            if (prod.path != B.ScenePath) throw new System.InvalidOperationException("Open " + B.ScenePath + " first.");
            if (prod.isDirty) throw new System.InvalidOperationException("Production scene has unsaved changes.");
            if (prod.GetRootGameObjects().Any(g => g.name == Ruin01RegionBuilder.RegionName)) throw new System.InvalidOperationException("Region_Ruin01 already present; restore the checkpoint before re-integrating.");
            var log = new StringBuilder();
            string hub0 = F.HubSignature(), farm0 = RegionSignature(F.RegionName);

            var preview = EditorSceneManager.OpenScene(Ruin01RegionBuilder.ScenePath, OpenSceneMode.Additive);
            var region = preview.GetRootGameObjects().First(g => g.name == Ruin01RegionBuilder.RegionName);
            var skipped = preview.GetRootGameObjects().Where(g => g != region).Select(g => g.name).ToArray();
            SceneManager.MoveGameObjectToScene(region, prod);
            EditorSceneManager.CloseScene(preview, true);   // discard: the preview file on disk is not rewritten
            SceneManager.SetActiveScene(prod);
            log.AppendLine($"moved {region.name} at {region.transform.position}; not transferred: [{string.Join(", ", skipped)}]");

            log.AppendLine("rim balustrade yaw corrected: " + Ruin01RegionBuilder.CorrectRimVisualYaw(region.transform, Ruin01RegionBuilder.Load()));

            var res = new GameObject(Ruin02Reserved); SceneManager.MoveGameObjectToScene(res, prod);
            res.transform.position = Ruin02Origin;
            new GameObject("RESERVED_Ruin02_MagicStaff_RitualChamber_NoContent").transform.SetParent(res.transform, false);
            log.AppendLine($"reserved {Ruin02Reserved} at {Ruin02Origin} (empty)");

            Physics.SyncTransforms();
            log.AppendLine($"hub signature unchanged: {hub0 == F.HubSignature()}; farm signature unchanged: {farm0 == RegionSignature(F.RegionName)}");
            EditorSceneManager.MarkSceneDirty(prod);
            EditorSceneManager.SaveScene(prod);
            log.AppendLine("saved " + prod.path);
            return log.ToString();
        }

        // Read-only checks for the integrated production scene.
        public static string Check()
        {
            var s = SceneManager.GetActiveScene(); var sb = new StringBuilder();
            var roots = s.GetRootGameObjects();
            sb.AppendLine("roots: " + string.Join(", ", roots.Select(r => r.name + "@" + r.transform.position.ToString("F0"))));
            foreach (var dup in roots.GroupBy(r => r.name).Where(g => g.Count() > 1)) sb.AppendLine("DUPLICATE root: " + dup.Key);
            sb.AppendLine($"cameras tagged MainCamera={GameObject.FindGameObjectsWithTag("MainCamera").Length}, enabled cameras={Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.enabled)}, " +
                          $"directional lights={Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.type == LightType.Directional)}, " +
                          $"volumes={Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None).Length}, CharacterControllers={Object.FindObjectsByType<CharacterController>(FindObjectsSortMode.None).Length}, " +
                          $"AudioListeners={Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length}");
            // region extents and separation (renderers + colliders)
            var boxes = roots.Where(r => r.GetComponentsInChildren<Renderer>(true).Length > 0).Select(r =>
            {
                var rs = r.GetComponentsInChildren<Renderer>(true); var b = rs[0].bounds; foreach (var x in rs) b.Encapsulate(x.bounds);
                foreach (var c in r.GetComponentsInChildren<Collider>(true)) b.Encapsulate(c.bounds);
                return (r.name, b);
            }).Where(x => x.b.size.x > 50f).ToList();
            foreach (var (n, b) in boxes) sb.AppendLine($"extent {n}: x {b.min.x:F0}..{b.max.x:F0} z {b.min.z:F0}..{b.max.z:F0} y {b.min.y:F0}..{b.max.y:F0}");
            for (int i = 0; i < boxes.Count; i++) for (int j = i + 1; j < boxes.Count; j++)
                {
                    var a = boxes[i].b; var c = boxes[j].b;
                    float gx = Mathf.Max(0, Mathf.Max(a.min.x - c.max.x, c.min.x - a.max.x)), gz = Mathf.Max(0, Mathf.Max(a.min.z - c.max.z, c.min.z - a.max.z));
                    sb.AppendLine($"gap {boxes[i].name} <-> {boxes[j].name}: {Mathf.Sqrt(gx * gx + gz * gz):F0} m{(a.Intersects(c) ? " OVERLAP" : "")}");
                }
            var ruin02 = new Bounds(Ruin02Origin, new Vector3(540f, 200f, 540f));   // same footprint as the hub terrain (+-270 m)
            foreach (var (n, b) in boxes) if (b.Intersects(ruin02)) sb.AppendLine($"WARNING {n} intersects the reserved Ruin II footprint");
            // missing references inside Region_Ruin01
            var reg = GameObject.Find(Ruin01RegionBuilder.RegionName);
            var all = reg.GetComponentsInChildren<Transform>(true);
            int missingPrefab = all.Count(t => PrefabUtility.IsPrefabAssetMissing(t.gameObject));
            int missingScripts = all.Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
            int nullMesh = reg.GetComponentsInChildren<MeshFilter>(true).Count(f => f.sharedMesh == null);
            int nullMat = reg.GetComponentsInChildren<Renderer>(true).Sum(r => r.sharedMaterials.Count(m => m == null));
            int nullCol = reg.GetComponentsInChildren<MeshCollider>(true).Count(c => c.sharedMesh == null);
            int instances = all.Count(t => PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject));
            sb.AppendLine($"Region_Ruin01: objects={all.Length} prefabInstances={instances} missingPrefabs={missingPrefab} missingScripts={missingScripts} nullMeshes={nullMesh} nullMaterials={nullMat} nullMeshColliders={nullCol}");
            sb.AppendLine($"Region_Ruin01 children: {string.Join(", ", reg.transform.Cast<Transform>().Select(t => t.name))}");
            var spans = reg.transform.Find("BridgeSpans_MotionReady");
            sb.AppendLine($"bridge MotionRoots: {string.Join(", ", spans.Cast<Transform>().Select(t => t.name + " " + t.localPosition.ToString("F2") + " " + t.localEulerAngles.ToString("F1")))}");
            var js = reg.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "R1_JumpStartSurface_Plinth");
            sb.AppendLine("jumpStartSurface candidate: " + (js ? js.name + " MeshCollider=" + (js.GetComponentInChildren<MeshCollider>() != null) : "missing"));
            sb.AppendLine($"build settings scenes: {string.Join(", ", EditorBuildSettings.scenes.Select(x => x.path + (x.enabled ? "" : " (disabled)")))}");
            return sb.ToString();
        }
    }
}
