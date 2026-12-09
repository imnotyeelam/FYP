// Ruin III environment ("The Guardian's Trial", open-air magical library) assembly into CozyWoodland_Production.unity (editor-only).
// Source: E:\FYP_Environment\Blender\Ruin03_Production.blend -> ruin03_build.py / ruin03_export_unity.py -> Region_Ruin03/{Data,Models}.
// Same pipeline as Ruin I / Ruin II: mesh-local FBX, hub material remap by name, prefabs; hub / farm / Ruin I / Ruin II modules are
// reused, never copied. Build() creates or refills Region_Ruin03 at (0, 0, -1500); nothing else in the scene is touched.
// Environment only (Phase A): no gameplay, teleport, interaction, story or reward components are added.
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

namespace Fyp.Development.EnvironmentV2.Production.Ruin03
{
    public static class Ruin03RegionBuilder
    {
        public const string RegionName = "Region_Ruin03";
        public static readonly Vector3 Origin = new Vector3(0f, 0f, -1500f);
        public const string Dir = B.Root + "/Region_Ruin03";
        const string ModelDir = Dir + "/Models", PrefabDir = Dir + "/Prefabs";
        const string HubPrefabDir = B.Root + "/Prefabs/Modules", HubMatDir = B.Root + "/Materials", FarmPrefabDir = B.Root + "/Region_MagicFarm/Prefabs",
            R1PrefabDir = R1.Dir + "/Prefabs", R2PrefabDir = B.Root + "/Region_Ruin02/Prefabs";
        const int IgnoreRaycast = 2;
        public static R1.Layout Load() => JsonUtility.FromJson<R1.Layout>(File.ReadAllText(Dir + "/Data/ruin03_layout.json"));
        static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);

        static bool IsStaticMeshCollider(string m) => m == "R3_Ground" || m == "R3_Platform_Lower" || m == "R3_Platform_Upper";
        static bool Readable(string n) => IsStaticMeshCollider(n);
        static bool IsSolid(string m) =>
            m.StartsWith("KIT_Wall") || m.StartsWith("LIB_Ruin_Wall") || m.StartsWith("KIT_Pillar") || m.StartsWith("KIT_Column") || m.StartsWith("LIB_Column") ||
            m.StartsWith("R3_Bookshelf") || m.StartsWith("R3_Lectern") || m.StartsWith("R3_SpellConsole") || m.StartsWith("R3_Reading_Bench") ||
            m.StartsWith("R3_CrystalPlinth") || m.StartsWith("LIB_Stone_Lantern") || m.StartsWith("LIB_Rune_Monolith") ||
            m.StartsWith("LIB_Rock_Mossy") || m.StartsWith("LIB_Rock_Boulder") || m.StartsWith("LIB_Step_Fragment") || m.StartsWith("LIB_Column_Fallen");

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
                    if (name.Contains("Rune") || name.Contains("Numeral") || name.Contains("Spoke") || name.Contains("Path_Main") || name.Contains("Plaza")) mr.shadowCastingMode = ShadowCastingMode.Off;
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
            var lay = Load(); var log = new StringBuilder();
            var rootGo = scene.GetRootGameObjects().FirstOrDefault(g => g.name == RegionName) ?? new GameObject(RegionName);
            var root = rootGo.transform; root.position = Vector3.zero; root.rotation = Quaternion.identity;   // assembled at the origin, moved at the end
            foreach (Transform c in root.Cast<Transform>().ToList()) Object.DestroyImmediate(c.gameObject);
            var env = new GameObject("Environment").transform; env.SetParent(root, false);
            var groups = new Dictionary<string, Transform>();
            Transform Group(string g) { if (!groups.TryGetValue(g, out var t)) { t = new GameObject(g).transform; t.SetParent(env, false); groups[g] = t; } return t; }
            var cache = new Dictionary<string, GameObject>(); var missing = new HashSet<string>();
            int placed = 0, boxes = 0, meshCols = 0;
            var decorative = new List<Transform>();
            foreach (var p in lay.placements)
            {
                string dir = p.src == "hub" ? HubPrefabDir : p.src == "farm" ? FarmPrefabDir : p.src == "ruin01" ? R1PrefabDir : p.src == "ruin02" ? R2PrefabDir : PrefabDir;
                string path = dir + "/" + p.module + ".prefab";
                if (!cache.TryGetValue(path, out var pf)) { pf = AssetDatabase.LoadAssetAtPath<GameObject>(path); cache[path] = pf; }
                if (pf == null) { missing.Add(path); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, Group(p.group)); go.name = p.name;
                B.ApplyBlenderMatrix(go.transform, p.m); placed++;
                var mf = go.GetComponentInChildren<MeshFilter>();
                if (p.decorative) { if (!p.name.StartsWith("R3_Crystal_")) decorative.Add(go.transform); continue; }
                if (mf == null) continue;
                if (IsStaticMeshCollider(p.module)) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; meshCols++; continue; }
                bool step = p.module.StartsWith("KIT_Teleport_Plinth");                                  // low walkable step (< 0.3 m step offset)
                if (!p.inside || !(IsSolid(p.module) || step) || (!step && mf.sharedMesh.bounds.size.y * go.transform.lossyScale.y <= 0.35f)) continue;
                var bc = mf.gameObject.AddComponent<BoxCollider>(); bc.center = mf.sharedMesh.bounds.center; bc.size = mf.sharedMesh.bounds.size; boxes++;
            }
            log.AppendLine($"environment: placed={placed} staticMesh={meshCols} boxes={boxes} missing=[{string.Join(",", missing)}]");

            // walkable ellipse boundary (Ignore Raycast so the camera is not pushed by it); consecutive boxes always join
            var col = new GameObject("Collision").transform; col.SetParent(root, false);
            var ring = new GameObject("R3_COL_Boundary").transform; ring.SetParent(col, false);
            var centers = lay.collision.Select(c => { var t = new GameObject("tmp").transform; B.ApplyBlenderMatrix(t, c.m); var q = t.position; Object.DestroyImmediate(t.gameObject); return q; }).ToList();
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

            // approved V2 ambience: gentle float for the floating books / shards, sparse motes that follow the restoration of magic
            var amb = new GameObject("Ambient_V2"); amb.transform.SetParent(root, false);
            var motion = amb.AddComponent<AmbientMotionGroup>();
            foreach (var t in decorative)
            {
                foreach (var c in t.GetComponentsInChildren<Transform>(true))
                { var f = GameObjectUtility.GetStaticEditorFlags(c.gameObject); GameObjectUtility.SetStaticEditorFlags(c.gameObject, f & ~StaticEditorFlags.BatchingStatic); }
                bool book = t.name.StartsWith("R3_Book");
                motion.items.Add(new AmbientMotionGroup.Item { target = t, amplitude = book ? .14f : .15f, period = book ? 5f : 4.5f, spinSpeed = book ? 0f : 10f, swayDegrees = book ? 4f : 3f });
            }
            var atmos = Object.FindFirstObjectByType<WorldMagicVisualController>(FindObjectsInactive.Include);
            var mote = AssetDatabase.LoadAssetAtPath<Material>("Assets/Hovl Studio/HSFiles/Materials/Point11bcg.mat");
            var motes = new[] { ("Motes_RitualPlatform", new Vector3(0f, 1.8f, 6f), new Vector3(18f, 3f, 14f), new Color(1f, .88f, .6f, .8f), 1.2f, 5f),
                                ("Motes_LibraryEntrance", new Vector3(0f, 2.2f, -12f), new Vector3(9f, 4f, 7f), new Color(1f, .82f, .5f, .8f), .8f, 3.5f) };
            foreach (var (n, pos, size, c, r0, r1) in motes)
            {
                var go = new GameObject(n); go.transform.SetParent(amb.transform, false); go.transform.localPosition = pos;
                var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main; main.loop = true; main.prewarm = true; main.playOnAwake = true; main.duration = 10f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 9f); main.startSpeed = new ParticleSystem.MinMaxCurve(.02f, .12f);
                main.startSize = new ParticleSystem.MinMaxCurve(.05f, .11f); main.startColor = c; main.gravityModifier = -.004f;
                main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 80;
                var em = ps.emission; em.rateOverTime = r0; var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = size;
                var noise = ps.noise; noise.enabled = true; noise.strength = .15f; noise.frequency = .25f; noise.scrollSpeed = .1f; noise.quality = ParticleSystemNoiseQuality.Low;
                var col2 = ps.colorOverLifetime; col2.enabled = true; var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .25f), new GradientAlphaKey(1f, .7f), new GradientAlphaKey(0f, 1f) });
                col2.color = grad;
                var pr = go.GetComponent<ParticleSystemRenderer>(); pr.sharedMaterial = mote; pr.shadowCastingMode = ShadowCastingMode.Off; pr.receiveShadows = false; pr.maxParticleSize = .05f;
                var amp = go.AddComponent<AmbientMagicParticles>(); amp.atmosphere = atmos; amp.dormantRate = r0; amp.restoredRate = r1;
            }
            log.AppendLine($"ambient: floating={motion.items.Count} motes={motes.Length}");

            root.position = Origin;
            Physics.SyncTransforms();
            log.AppendLine(Fyp.Development.Recursion.EditorTools.Ruin03SpellConsoleInstaller.EnsureFallRecovery());   // teleport/fall safety for this region
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            log.AppendLine("saved " + scene.path);
            return log.ToString();
        }
    }
}
