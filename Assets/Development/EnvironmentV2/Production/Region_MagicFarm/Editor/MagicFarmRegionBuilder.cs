// Magic Farm region assembly (editor-only). Adds Region_MagicFarm at world (1500, 0, 1500) to the CURRENT
// CozyWoodland_Production.unity from Region_MagicFarm/Data/farm_layout.json + Region_MagicFarm/Models.
// Only the Region_MagicFarm root and assets under Region_MagicFarm/ are created or replaced. The Main Hub
// (CWP_Production), the test player, the camera and their settings are never modified; hub module prefabs
// and materials are referenced, not edited. Gameplay is NOT migrated: crops, labels, the status board and the
// Return Stone are placeholders grouped under Gameplay_Placeholders for the later gameplay migration.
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

namespace Fyp.Development.EnvironmentV2.Production.MagicFarm
{
    public static class MagicFarmRegionBuilder
    {
        public const string RegionName = "Region_MagicFarm";
        public static readonly Vector3 Origin = new Vector3(1500f, 0f, 1500f);
        public const string Dir = B.Root + "/Region_MagicFarm";
        const string ModelDir = Dir + "/Models", PrefabDir = Dir + "/Prefabs", MatDir = Dir + "/Materials";
        const string HubPrefabDir = B.Root + "/Prefabs/Modules", HubMatDir = B.Root + "/Materials";
        const string StonePrefab = "Assets/FantasyForest/Prefabs/Landscape/MagicRock_02.prefab";
        public const string OutDir = "E:/FYP/LocalBackups/MagicFarm_Integration";
        public const string RecoveryName = "FARM_FallRecovery_TestOnly";

        // ------------------------------------------------------------------ data (farm_layout.json)
        [System.Serializable] public class Placement { public string name, module, group; public float[] m; public bool hub, inside; }
        [System.Serializable] public class Soil { public int row, plot; public float[] m, size; public bool carrot; }
        [System.Serializable] public class Named { public string name; public float[] m; }
        [System.Serializable] public class Txt { public string name, text; public float size; public float[] m; }
        [System.Serializable] public class Boxed { public float[] m, size; }
        [System.Serializable] public class Placeholders { public Soil[] soil; public Named[] carrots; public Txt[] texts; public Boxed status_board, return_stone; }
        [System.Serializable] public class Marker { public string name; public float[] pos, euler; public bool has_carrot; public float fov_16x9, fov_4x3, viewport_width; }
        [System.Serializable] public class Col { public string name, group; public float[] m, size; }
        [System.Serializable] public class Sign { public string sign, text; public float[] pos; public float width, height; }
        [System.Serializable] public class Layout { public Placement[] placements; public Placeholders placeholders; public Marker[] markers; public Col[] collision; public Sign[] signs; public B.MatDef[] materials; }
        public static Layout Load() => JsonUtility.FromJson<Layout>(File.ReadAllText(Dir + "/Data/farm_layout.json"));
        static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);

        // Boundary polygon (region-local XZ), the inner line of the 40 boundary boxes (same as the Blender plan).
        public static Vector2[] BoundaryLocal()
        {
            var pts = new Vector2[40];
            for (int i = 0; i < 40; i++) { float a = i * 2f * Mathf.PI / 40f; pts[i] = new Vector2(Mathf.Cos(a) * 33f * 1.12f, Mathf.Sin(a) * 33f + 1.5f); }
            return pts;
        }

        // ------------------------------------------------------------------ assets
        public static string BuildAssets()
        {
            var lay = Load(); var log = new StringBuilder();
            Directory.CreateDirectory(MatDir); Directory.CreateDirectory(PrefabDir);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (var d in lay.materials)
            {
                string path = MatDir + "/" + d.name + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
                var c = new Color(d.@base[0], d.@base[1], d.@base[2]).gamma; c.a = 1f;   // same conversion as the hub builder (opaque only)
                m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", Mathf.Clamp01(1f - d.rough) * 0.85f);
                m.SetFloat("_EnvironmentReflections", 0f); m.SetFloat("_SpecularHighlights", d.rough < 0.5f ? 1f : 0f);
                m.SetColor("_EmissionColor", Color.black); m.DisableKeyword("_EMISSION"); m.enableInstancing = true;
                EditorUtility.SetDirty(m);
            }
            AssetDatabase.SaveAssets();
            var mats = new Dictionary<string, Material>();
            foreach (var dir in new[] { HubMatDir, MatDir })
                foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { dir }))
                { var mm = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g)); mats[mm.name] = mm; }
            var missing = new HashSet<string>(); int models = 0;
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { ModelDir }))
            {
                var path = AssetDatabase.GUIDToAssetPath(g); var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                mi.globalScale = 1f; mi.useFileScale = true; mi.bakeAxisConversion = false;
                mi.importCameras = false; mi.importLights = false; mi.importVisibility = false; mi.importBlendShapes = false;
                mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
                mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.None;
                mi.weldVertices = false; mi.meshCompression = ModelImporterMeshCompression.Off;
                mi.isReadable = Path.GetFileNameWithoutExtension(path) == "FARM_Terrain_Main";   // MeshCollider source
                mi.addCollider = false; mi.preserveHierarchy = true;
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
                bool flatGround = model.name.StartsWith("FARM_Path") || model.name == "FARM_Plaza" || model.name.StartsWith("LIB_Stepping_Stone");
                foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (flatGround) mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                bool isStatic = model.name != "FARM_Carrot_Placeholder";   // placeholder crops move during the simulation
                foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, isStatic ? (StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic) : 0);
                PrefabUtility.SaveAsPrefabAsset(inst, PrefabDir + "/" + model.name + ".prefab");
                Object.DestroyImmediate(inst);
            }
            AssetDatabase.SaveAssets();
            log.Append($"farm materials={lay.materials.Length}, models/prefabs={models}, unmapped materials=[{string.Join(",", missing)}]");
            return log.ToString();
        }

        // ------------------------------------------------------------------ collision rules (same as the hub builder)
        static bool IsTree(string m) => m.StartsWith("LIB_Tree_");
        static bool IsSolidModule(string m) =>
            m.StartsWith("LIB_Rock_Boulder") || m.StartsWith("LIB_Rock_Tall") || m.StartsWith("LIB_Rock_Mossy") ||
            m.StartsWith("LIB_Column_") || m.StartsWith("LIB_Fallen_Capital") || m.StartsWith("LIB_Ruin_Wall") || m.StartsWith("LIB_Balustrade") ||
            m.StartsWith("LIB_Step_Fragment") || m.StartsWith("LIB_Stone_Lantern") || m.StartsWith("LIB_Rune_Monolith") || m == "KIT_Step_Block";
        static void TreeCapsule(GameObject go, string m)
        {
            float r = 0.35f, h = 4f;
            if (m.Contains("Ancient")) { r = 1.05f; h = 5.5f; }
            else if (m.Contains("Birch")) { r = 0.18f; h = 4f; }
            else if (m.Contains("Fir")) { r = 0.32f; h = 3f; }
            else if (m.Contains("Blossom") || m.Contains("Golden")) { r = 0.28f; h = 3f; }
            var cap = go.AddComponent<CapsuleCollider>(); cap.radius = r; cap.height = h; cap.center = new Vector3(0, h * 0.5f, 0);
        }
        // Farm props get a bounds box; joined structures (fence, shelter, well, board frame, scarecrow, signs) use the explicit boxes.
        static readonly string[] NoBoundsBox = { "FARM_Scarecrow", "FARM_WateringCan", "FARM_Tool_Fence" };
        static bool PropBox(Placement p) => (p.group == "FARM_Props" && !NoBoundsBox.Any(k => p.module.StartsWith(k))) || p.module == "FARM_Trough";

        // ------------------------------------------------------------------ scene assembly
        public static string Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Leave Play Mode first.");
            var scene = SceneManager.GetActiveScene();
            if (scene.path != B.ScenePath) throw new System.InvalidOperationException("Open " + B.ScenePath + " first.");
            string hubBefore = HubSignature();
            var lay = Load(); var log = new StringBuilder();
            var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == RegionName); if (old) Object.DestroyImmediate(old);

            var root = new GameObject(RegionName).transform;   // assembled at the origin, moved to the region origin at the end
            var env = new GameObject("Environment").transform; env.SetParent(root);
            var groups = new Dictionary<string, Transform>();
            Transform Group(string g) { if (!groups.TryGetValue(g, out var t)) { t = new GameObject(g).transform; t.SetParent(env); groups[g] = t; } return t; }
            var cache = new Dictionary<string, GameObject>();
            GameObject Pf(Placement p)
            {
                string path = (p.hub ? HubPrefabDir : PrefabDir) + "/" + p.module + ".prefab";
                if (!cache.TryGetValue(path, out var pf)) { pf = AssetDatabase.LoadAssetAtPath<GameObject>(path); cache[path] = pf; }
                return pf;
            }
            int placed = 0, caps = 0, convex = 0, boxes = 0, meshCols = 0; var missing = new HashSet<string>();
            foreach (var p in lay.placements)
            {
                var pf = Pf(p); if (pf == null) { missing.Add(p.module); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, Group(p.group)); go.name = p.name;
                B.ApplyBlenderMatrix(go.transform, p.m); placed++;
                if (p.module == "FARM_Terrain_Main") { var mf = go.GetComponentInChildren<MeshFilter>(); var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; meshCols++; continue; }
                if (!p.inside) continue;
                if (IsTree(p.module)) { TreeCapsule(go, p.module); caps++; }
                else if (IsSolidModule(p.module))
                {
                    var mf = go.GetComponentInChildren<MeshFilter>();
                    if (mf.sharedMesh.bounds.size.y * go.transform.lossyScale.y > 0.35f) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; mc.convex = true; convex++; }
                }
                else if (p.module.StartsWith("KIT_Teleport_Plinth")) { var mf = go.GetComponentInChildren<MeshFilter>(); var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; meshCols++; }
                else if (PropBox(p))
                {
                    var mf = go.GetComponentInChildren<MeshFilter>(); var bc = mf.gameObject.AddComponent<BoxCollider>();
                    bc.center = mf.sharedMesh.bounds.center; bc.size = mf.sharedMesh.bounds.size; boxes++;
                }
            }
            log.AppendLine($"environment: placed={placed} treeCapsules={caps} convex={convex} propBoxes={boxes} meshColliders={meshCols} missingModules=[{string.Join(",", missing)}]");

            // explicit collision boxes (boundary ring on Ignore Raycast so the camera passes, like the hub's ignored boundary)
            var colRoot = new GameObject("Collision").transform; colRoot.SetParent(root);
            var colGroups = new Dictionary<string, Transform>();
            foreach (var c in lay.collision)
            {
                if (!colGroups.TryGetValue(c.group, out var g)) { g = new GameObject("FARM_COL_" + c.group).transform; g.SetParent(colRoot); colGroups[c.group] = g; }
                var go = new GameObject(c.name); go.transform.SetParent(g, false); B.ApplyBlenderMatrix(go.transform, c.m); go.transform.localScale = Vector3.one;
                go.AddComponent<BoxCollider>().size = V(c.size);
                if (c.group == "Boundary") go.layer = 2;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }
            log.AppendLine($"collision boxes={lay.collision.Length} (boundary {lay.collision.Count(c => c.group == "Boundary")})");

            BuildSignText(root, lay);
            BuildPlaceholders(root, lay, log);
            BuildMarkers(root, lay);
            BuildTestRecovery(root);

            root.position = Origin;
            Physics.SyncTransforms();
            string hubAfter = HubSignature();
            log.AppendLine("hub signature unchanged: " + (hubBefore == hubAfter));
            EditorSceneManager.MarkSceneDirty(scene);
            return log.ToString();
        }

        static TextMeshPro Label(Transform parent, string name, string text, Vector3 pos, Quaternion rot, float fontSize, Color color, Vector2 rect, bool auto = false)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.position = pos; go.transform.rotation = rot;
            var t = go.AddComponent<TextMeshPro>(); t.font = B.SignFont(); t.text = text; t.color = color;
            t.alignment = TextAlignmentOptions.Center; t.textWrappingMode = TextWrappingModes.NoWrap; t.rectTransform.sizeDelta = rect;
            t.fontSize = fontSize; t.overflowMode = TextOverflowModes.Overflow; t.margin = Vector4.zero;
            if (auto) { t.enableAutoSizing = true; t.fontSizeMax = fontSize; t.fontSizeMin = fontSize * 0.5f; }
            var mr = t.GetComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            return t;
        }

        static void BuildSignText(Transform root, Layout lay)
        {
            foreach (var s in lay.signs)
            {
                var sign = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == s.sign); if (sign == null) continue;
                int lines = s.text.Split('\n').Length;
                // world-space TMP at the plank face (+z forward: readable from the south / arrival side)
                Label(sign, "Text_" + s.sign.Replace("FARM_Sign_", ""), s.text, V(s.pos), Quaternion.identity,
                      Mathf.Min(2.6f, s.height / lines * 10f * 0.85f), B.InkColor, new Vector2(s.width, s.height), true);
            }
        }

        static Quaternion TextRotation(float[] m)
        {
            // Blender text: normal +Z faces the reader, +Y is up (same rule as the hub sign text)
            var P = new Matrix4x4(new Vector4(-1, 0, 0, 0), new Vector4(0, 0, -1, 0), new Vector4(0, 1, 0, 0), new Vector4(0, 0, 0, 1));
            var bm = new Matrix4x4(); for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) bm[i, j] = m[i * 4 + j];
            var mu = P * bm * P.inverse;
            Vector3 n = mu.MultiplyVector(P.MultiplyVector(Vector3.forward)).normalized, up = mu.MultiplyVector(P.MultiplyVector(Vector3.up)).normalized;
            return Quaternion.LookRotation(-n, up);
        }
        static Vector3 Pos(float[] m) => B.B2U(m[3], m[7], m[11]);

        static void BuildPlaceholders(Transform root, Layout lay, StringBuilder log)
        {
            var ph = new GameObject("Gameplay_Placeholders").transform; ph.SetParent(root);
            var field = new GameObject("HarvestField_Placeholder").transform; field.SetParent(ph);
            var soilMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/M_CWF_Placeholder_Soil_Gameplay.mat");
            var boardMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/M_CWF_Placeholder_StatusBoard.mat");
            var carrotPf = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/FARM_Carrot_Placeholder.prefab");
            var labelColor = new Color(0.97f, 0.94f, 0.84f);
            var carrots = lay.placeholders.carrots.ToDictionary(c => c.name);
            var texts = lay.placeholders.texts.ToDictionary(t => t.name);
            int soilN = 0, carrotN = 0;
            foreach (var s in lay.placeholders.soil.OrderBy(s => s.row).ThenBy(s => s.plot))
            {
                string rowName = $"Row{s.row:00}", plotName = $"Plot{s.plot:00}";
                var row = field.Find(rowName); if (row == null) { row = new GameObject(rowName).transform; row.SetParent(field); }
                var plot = new GameObject(plotName).transform; plot.SetParent(row);
                var c = Pos(s.m); plot.position = new Vector3(c.x, 0f, c.z);
                var soil = GameObject.CreatePrimitive(PrimitiveType.Cube); soil.name = "Soil"; soil.transform.SetParent(plot, false);
                soil.transform.localPosition = new Vector3(0, c.y, 0); soil.transform.localScale = V(s.size);
                soil.GetComponent<MeshRenderer>().sharedMaterial = soilMat; soilN++;
                string key = $"REF_Row{s.row:00}_Plot{s.plot:00}";
                if (s.carrot && carrots.TryGetValue(key + "_Carrot", out var cr))
                {
                    var car = (GameObject)PrefabUtility.InstantiatePrefab(carrotPf, plot); car.name = "Carrot";
                    B.ApplyBlenderMatrix(car.transform, cr.m); carrotN++;
                }
                if (texts.TryGetValue(key + "_Num", out var tx))
                    Label(plot, "PlotNumber", tx.text, Pos(tx.m), TextRotation(tx.m), tx.size * 10f, labelColor, new Vector2(1.2f, 0.6f));
            }
            for (int r = 1; r <= 3; r++)
                if (texts.TryGetValue($"REF_Row{r:00}_Label", out var tx))
                    Label(field.Find($"Row{r:00}"), "RowLabel", tx.text, Pos(tx.m), TextRotation(tx.m), tx.size * 10f, labelColor, new Vector2(2f, 0.8f));
            // status board placeholder: backdrop + editable text
            var board = new GameObject("StatusBoard_Placeholder").transform; board.SetParent(ph);
            var bd = GameObject.CreatePrimitive(PrimitiveType.Cube); bd.name = "Backdrop"; Object.DestroyImmediate(bd.GetComponent<Collider>());
            bd.transform.SetParent(board, false); B.ApplyBlenderMatrix(bd.transform, lay.placeholders.status_board.m);
            bd.transform.localScale = V(lay.placeholders.status_board.size); bd.GetComponent<MeshRenderer>().sharedMaterial = boardMat;
            if (texts.TryGetValue("REF_StatusBoard_Text", out var bt))
                Label(board, "StatusText", bt.text, Pos(bt.m), TextRotation(bt.m), bt.size * 10f, labelColor, new Vector2(15.5f, 2f));
            // Return Stone placeholder: the hub's visual-only MagicRock_02 treatment with the Ruin II blue accent
            var st = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(StonePrefab), ph);
            st.name = "ReturnStone_Placeholder_VisualOnly";
            var sp = Pos(lay.placeholders.return_stone.m); st.transform.position = sp; st.transform.rotation = Quaternion.identity; st.transform.localScale = Vector3.one * 0.9f;
            var acc = AssetDatabase.LoadAssetAtPath<Material>(HubMatDir + "/CWP_TeleportStone_Accent_Blue.mat");
            foreach (var r in st.GetComponentsInChildren<Renderer>(true)) { var ms = r.sharedMaterials; if (ms.Length > 1) { ms[1] = acc; r.sharedMaterials = ms; } }
            foreach (var mb in st.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            var glow = new GameObject("AccentGlow_Blue"); glow.transform.SetParent(st.transform, false); glow.transform.localPosition = new Vector3(0, 1.2f, 0);
            var l = glow.AddComponent<Light>(); l.type = LightType.Point; l.shadows = LightShadows.None; l.range = 4.5f; l.intensity = 1.2f;
            var ec = acc.GetColor("_EmissionColor"); l.color = ec / Mathf.Max(0.01f, ec.maxColorComponent);
            log.AppendLine($"placeholders: soil={soilN} carrots={carrotN} labels={texts.Count}");
        }

        static void BuildMarkers(Transform root, Layout lay)
        {
            var mr = new GameObject("Markers_GameplayMigration").transform; mr.SetParent(root);
            var plots = new GameObject("PlotMarkers").transform; plots.SetParent(mr);
            foreach (var m in lay.markers)
            {
                var go = new GameObject(m.name); go.transform.SetParent(m.name.Contains("_Plot") ? plots : mr, false);
                go.transform.position = V(m.pos);
                if (m.name == "FARM_MK_PlayerArrival" || m.name == "FARM_MK_HarvestConsole" || m.name == "FARM_MK_GuideStation" || m.name == "FARM_MK_ReturnStone")
                    go.transform.rotation = Quaternion.identity;   // facing +z (towards the field)
                if (m.euler != null && m.euler.Length == 3 && m.fov_16x9 > 0)
                {
                    go.transform.rotation = Quaternion.Euler(m.euler[0], m.euler[1], m.euler[2]);
                    var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.fieldOfView = m.fov_16x9; cam.nearClipPlane = 0.1f; cam.farClipPlane = 700f;
                    cam.rect = new Rect(0f, 0f, m.viewport_width, 1f);
                    go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
                }
            }
        }

        static void BuildTestRecovery(Transform root)
        {
            var hub = GameObject.Find("CWP_Production/P5_Runtime").GetComponent<CwpFallRecovery>();
            var t = new GameObject("TestOnly").transform; t.SetParent(root);
            var go = new GameObject(RecoveryName); go.transform.SetParent(t, false);
            var r = go.AddComponent<CwpFallRecovery>();
            r.player = hub.player; r.movement = hub.movement; r.followCamera = hub.followCamera;
            r.fallbackSpawn = root.Find("Markers_GameplayMigration/FARM_MK_PlayerArrival");
            r.killHeight = -10f;
            r.boundary = BoundaryLocal().Select(p => new Vector2(p.x + Origin.x, p.y + Origin.z)).ToArray();   // world XZ
            r.enabled = false;   // only the active region's recovery runs; the test teleport switches them
        }

        // ------------------------------------------------------------------ hub integrity signature
        public static string HubSignature()
        {
            var sb = new StringBuilder();
            foreach (var name in new[] { "CWP_Production", "CWP_Player_Wizard_TestOnly", "Main Camera" })
            {
                var g = GameObject.Find(name); if (g == null) { sb.Append(name + ":missing;"); continue; }
                foreach (var t in g.GetComponentsInChildren<Transform>(true))
                    sb.Append(t.name).Append(t.position.ToString("F4")).Append(t.rotation.ToString("F4")).Append(t.lossyScale.ToString("F4"))
                      .Append(t.gameObject.activeSelf).Append(t.GetComponents<Component>().Length).Append(';');
                foreach (var r in g.GetComponentsInChildren<CwpFallRecovery>(true)) sb.Append("rec").Append(r.enabled).Append(r.boundary.Length).Append(r.killHeight);
                foreach (var c in g.GetComponentsInChildren<CwpThirdPersonCamera>(true)) sb.Append("cam").Append(c.ignoredColliders.Length).Append(c.obstructionMask.value);
            }
            using (var sha = System.Security.Cryptography.SHA1.Create())
                return System.BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", "").Substring(0, 16);
        }
    }
}
