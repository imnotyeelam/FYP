// Ruin II environment (crystal cave / Ritual Chamber) assembly directly into CozyWoodland_Production.unity (editor-only).
// Source: E:\FYP_Environment\Blender\Ruin02_Production.blend -> ruin02_export_unity.py -> Region_Ruin02/{Data,Models}.
// Same pipeline as Ruin I: mesh-local FBX, hub material remap, prefabs; hub / farm / Ruin I modules are reused, never copied.
// Build() fills the reserved Region_Ruin02_Reserved root (renamed Region_Ruin02) at (1500, 0, 0); nothing else is touched.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using B = Fyp.Development.EnvironmentV2.Production.CozyWoodlandProductionBuilder;
using R1 = Fyp.Development.EnvironmentV2.Production.Ruin01.Ruin01RegionBuilder;

namespace Fyp.Development.EnvironmentV2.Production.Ruin02
{
    public static class Ruin02RegionBuilder
    {
        public const string RegionName = "Region_Ruin02", ReservedName = "Region_Ruin02_Reserved";
        public static readonly Vector3 Origin = new Vector3(1500f, 0f, 0f);
        public const string Dir = B.Root + "/Region_Ruin02";
        const string ModelDir = Dir + "/Models", PrefabDir = Dir + "/Prefabs";
        const string HubPrefabDir = B.Root + "/Prefabs/Modules", HubMatDir = B.Root + "/Materials", FarmPrefabDir = B.Root + "/Region_MagicFarm/Prefabs", R1PrefabDir = R1.Dir + "/Prefabs";
        const int IgnoreRaycast = 2;
        public static R1.Layout Load() => JsonUtility.FromJson<R1.Layout>(File.ReadAllText(Dir + "/Data/ruin02_layout.json"));
        static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);

        static bool Readable(string n) => n == "R2_Cave_Shell" || n.EndsWith("_Dais") || (n.StartsWith("R2_StaffPedestal_") && !n.EndsWith("_Rune")) || n.StartsWith("KIT_Crystal_Cluster");
        static bool IsStaticMeshCollider(string m) => m == "R2_Cave_Shell" || m.EndsWith("_Dais") || (m.StartsWith("R2_StaffPedestal_") && !m.EndsWith("_Rune"));
        static bool IsSolid(string m) =>
            m.StartsWith("LIB_Rock_Boulder") || m.StartsWith("LIB_Rock_Tall") || m.StartsWith("LIB_Rock_Mossy") || m.StartsWith("LIB_Stone_Lantern") ||
            m.StartsWith("LIB_Rune_Monolith") || m.StartsWith("KIT_Pillar") || m.StartsWith("KIT_Crystal_Cluster");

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
                foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (name.Contains("Rune") || name.Contains("RitualCircle")) mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
                PrefabUtility.SaveAsPrefabAsset(inst, PrefabDir + "/" + model.name + ".prefab");
                Object.DestroyImmediate(inst);
            }
            AssetDatabase.SaveAssets();
            return $"models/prefabs={models}, unmapped materials=[{string.Join(",", missing)}]";
        }

        public static string Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Leave Play Mode first.");
            var scene = SceneManager.GetActiveScene();
            if (scene.path != B.ScenePath || scene.isDirty) throw new System.InvalidOperationException("Open the saved production scene first.");
            var reserved = scene.GetRootGameObjects().FirstOrDefault(g => g.name == ReservedName) ?? throw new System.InvalidOperationException("reserved root missing");
            var lay = Load(); var log = new StringBuilder();
            var root = reserved.transform; root.name = RegionName; root.position = Vector3.zero;   // assembled at the origin, moved at the end
            foreach (Transform c in root.Cast<Transform>().ToList()) Object.DestroyImmediate(c.gameObject);
            var env = new GameObject("Environment").transform; env.SetParent(root, false);
            var groups = new Dictionary<string, Transform>();
            Transform Group(string g) { if (!groups.TryGetValue(g, out var t)) { t = new GameObject(g).transform; t.SetParent(env, false); groups[g] = t; } return t; }
            var cache = new Dictionary<string, GameObject>(); var missing = new HashSet<string>();
            int placed = 0, convex = 0, boxes = 0, meshCols = 0;
            foreach (var p in lay.placements)
            {
                string dir = p.src == "hub" ? HubPrefabDir : p.src == "farm" ? FarmPrefabDir : p.src == "ruin01" ? R1PrefabDir : PrefabDir, path = dir + "/" + p.module + ".prefab";
                if (!cache.TryGetValue(path, out var pf)) { pf = AssetDatabase.LoadAssetAtPath<GameObject>(path); cache[path] = pf; }
                if (pf == null) { missing.Add(path); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, Group(p.group)); go.name = p.name;
                B.ApplyBlenderMatrix(go.transform, p.m); placed++;
                var mf = go.GetComponentInChildren<MeshFilter>();
                if (p.decorative || mf == null) continue;
                if (IsStaticMeshCollider(p.module)) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; meshCols++; continue; }
                if (!p.inside || !IsSolid(p.module) || mf.sharedMesh.bounds.size.y * go.transform.lossyScale.y <= 0.35f) continue;
                if (mf.sharedMesh.isReadable) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; mc.convex = true; convex++; }
                else { var bc = mf.gameObject.AddComponent<BoxCollider>(); bc.center = mf.sharedMesh.bounds.center; bc.size = mf.sharedMesh.bounds.size; boxes++; }
            }
            log.AppendLine($"environment: placed={placed} staticMesh={meshCols} convex={convex} boxes={boxes} missing=[{string.Join(",", missing)}]");

            // boundary ring at the wall foot (Ignore Raycast: the camera collides with the cave shell instead). Box yaw is taken from
            // the ring order (each box spans from its predecessor towards its successor), so consecutive boxes always join.
            var col = new GameObject("Collision").transform; col.SetParent(root, false);
            var ring = new GameObject("R2_COL_Boundary").transform; ring.SetParent(col, false);
            var centers = lay.collision.Select(c => { var t = new GameObject("tmp").transform; B.ApplyBlenderMatrix(t, c.m); var p = t.position; Object.DestroyImmediate(t.gameObject); return p; }).ToList();
            for (int i = 0; i < centers.Count; i++)
            {
                var a = centers[(i - 1 + centers.Count) % centers.Count]; var b = centers[(i + 1) % centers.Count]; var d = b - a; d.y = 0;
                var go = new GameObject(lay.collision[i].name); go.transform.SetParent(ring, false); go.transform.localPosition = centers[i];
                go.transform.localRotation = Quaternion.FromToRotation(Vector3.right, d.normalized); go.layer = IgnoreRaycast;
                var bc = go.AddComponent<BoxCollider>(); var s = V(lay.collision[i].size); bc.size = new Vector3(s.x, s.y, 1.6f);
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }
            log.AppendLine($"boundary ring boxes={centers.Count}");

            var mk = new GameObject("Markers_GameplayMigration").transform; mk.SetParent(root, false);
            foreach (var m in lay.markers)
            {
                var go = new GameObject(m.name); go.transform.SetParent(mk, false); go.transform.localPosition = V(m.pos);
                if (m.euler != null && m.euler.Length == 3) go.transform.localRotation = Quaternion.Euler(m.euler[0], m.euler[1], m.euler[2]);
            }
            // cave ambience: a few unshadowed blue / violet point lights at the crystal walls and the ritual circle
            var lights = new GameObject("Lighting_Local").transform; lights.SetParent(root, false);
            var lp = new[] { (new Vector3(0f, 4.5f, 6f), new Color(0.45f, 0.7f, 1f), 14f, 2.2f), (new Vector3(-11f, 3f, 6f), new Color(0.65f, 0.45f, 1f), 10f, 1.6f),
                             (new Vector3(11f, 3f, 6f), new Color(0.45f, 0.7f, 1f), 10f, 1.6f), (new Vector3(0f, 3f, -11f), new Color(0.6f, 0.5f, 1f), 10f, 1.4f),
                             (new Vector3(0f, 3.5f, 14f), new Color(0.45f, 0.7f, 1f), 10f, 1.6f) };
            foreach (var (pos, c, range, intensity) in lp)
            {
                var l = new GameObject("R2_Light_Crystal").AddComponent<Light>(); l.transform.SetParent(lights, false); l.transform.localPosition = pos;
                l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
            }
            root.position = Origin;
            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            log.AppendLine("saved " + scene.path);
            return log.ToString();
        }
    }
}
