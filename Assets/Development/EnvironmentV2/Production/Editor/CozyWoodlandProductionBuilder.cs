// P4 production assembly (editor-only). Builds the isolated scene Assets/Scenes/CozyWoodland_Production.unity
// from the validated P3 export in Assets/Development/EnvironmentV2/Production (Data/*.json + Models/*).
// Creates only new assets under Production/ (materials, prefabs, settings) and the new scene.
// Never opens/saves MagicWorld_Development.unity, MagicWorld_V2.unity or CozyWoodland_VisualTest.unity,
// never edits shared prefabs (portal / teleport stone instances are overridden in this scene only),
// and never touches Build Settings, global URP assets or production gameplay scripts.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Fyp.Development.EnvironmentV2.Production
{
    public static class CozyWoodlandProductionBuilder
    {
        public const string Root = "Assets/Development/EnvironmentV2/Production";
        public const string ScenePath = "Assets/Scenes/CozyWoodland_Production.unity";
        public const string ShotDir = "E:/FYP/LocalBackups/CozyWoodland_Production_P4";
        const string MatDir = Root + "/Materials";
        const string PrefabDir = Root + "/Prefabs/Modules";
        const string ModDir = Root + "/Models/Modules";
        const string ColDir = Root + "/Models/Collision";
        const string PortalPrefab = "Assets/Development/Environment/PortalPrototype/Prefabs/Portal_Broken_V03.prefab";
        const string StonePrefab = "Assets/FantasyForest/Prefabs/Landscape/MagicRock_02.prefab";
        const string WizardPrefab = "Assets/WizardPolyArt/Prefabs/PolyArtWizardStandardMat.prefab";

        // ------------------------------------------------------------------ data
        [System.Serializable] public class MatDef { public string name; public float[] @base; public float rough; public float alpha; public float[] emit; public float strength; }
        [System.Serializable] public class MatFile { public MatDef[] materials; }
        [System.Serializable] public class Placement { public string name; public string module; public string group; public string chunk; public float[] m; public int lod; public string lod0; public bool inside; }
        [System.Serializable] public class CamDef { public string name; public float[] m; public float lens; public string type; public float ortho; public float sensor; }
        [System.Serializable] public class Named { public string name; public float[] m; }
        [System.Serializable] public class Layout { public Placement[] placements; public float[] portal; public Named[] stones; public CamDef[] cameras; public float[] sun; public float[] sun_color; public float sun_energy; public float[] fill; public float[] fill_color; public float fill_energy; }
        [System.Serializable] public class ColDef { public string name; public string kind; public string role; public string group; public float[] center; public float[] axes_flat; public string fbx; }
        [System.Serializable] public class ColFile { public ColDef[] colliders; }
        [System.Serializable] public class MarkFile { public Named[] markers; }
        [System.Serializable] public class SignText { public string sign; public string text; public float size; public float width; public float height; public string face; public float[] m; }
        [System.Serializable] public class SignFile { public SignText[] texts; }
        static T Load<T>(string f) => JsonUtility.FromJson<T>(File.ReadAllText(Root + "/Data/" + f));

        // ------------------------------------------------------------------ coordinates (validated in FYP_HANDOVER s38)
        static readonly Matrix4x4 P = new Matrix4x4(new Vector4(-1, 0, 0, 0), new Vector4(0, 0, -1, 0), new Vector4(0, 1, 0, 0), new Vector4(0, 0, 0, 1));
        static Matrix4x4 BM(float[] a) { var m = new Matrix4x4(); for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) m[i, j] = a[i * 4 + j]; return m; }
        public static Vector3 B2U(float x, float y, float z) => new Vector3(-x, z, -y);
        public static Vector3 B2U(Vector3 b) => new Vector3(-b.x, b.z, -b.y);
        public static void ApplyBlenderMatrix(Transform t, float[] a)
        {
            var mu = P * BM(a) * P.inverse;
            t.position = mu.GetColumn(3);
            Vector3 cx = mu.GetColumn(0), cy = mu.GetColumn(1), cz = mu.GetColumn(2);
            t.localScale = new Vector3(cx.magnitude, cy.magnitude, cz.magnitude);
            t.rotation = Quaternion.LookRotation(cz.normalized, cy.normalized);
        }
        static Vector3 MapDir(float[] a, Vector3 blenderLocal) { var mu = P * BM(a) * P.inverse; return mu.MultiplyVector(P.MultiplyVector(blenderLocal)).normalized; }

        // ------------------------------------------------------------------ step 1: materials
        static readonly HashSet<string> DoubleSided = new HashSet<string> {
            "M_CW_Stem","M_CW_Flower_Pink","M_CW_Flower_White","M_CW_Flower_Yellow","M_CW_Flower_Blue","M_CW_Grass_B","M_CW_Grass_Dry",
            "M_CW_Leaf_A","M_CW_Leaf_C","M_CW_Wood_Dark","M_CW_Water","M_CW_Water_Deep","M_CW_Water_Shallow","M_CW_Water_Fall","M_CW_Water_Highlight",
            "M_CW_Water_Foam","M_CW_Sign_Ink","M_CW_Stone_Crack","M_CW_Rune_Engrave_Amber","M_CW_Rune_Engrave_Blue","M_CW_Rune_Engrave_Violet" };
        // Blender emission strength -> URP HDR multiplier, retuned for the P3 (lowered) strengths so accents stay coloured under bloom.
        public static float EmissionScale = 0.32f;
        public static string BuildMaterials()
        {
            Directory.CreateDirectory(MatDir);
            var lit = Shader.Find("Universal Render Pipeline/Lit"); int n = 0;
            foreach (var d in Load<MatFile>("cwp_materials.json").materials)
            {
                string path = MatDir + "/" + d.name + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
                m.shader = lit;
                var c = new Color(d.@base[0], d.@base[1], d.@base[2]).gamma; c.a = d.alpha;
                m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", 0f);
                m.SetFloat("_Smoothness", Mathf.Clamp01(1f - d.rough) * 0.85f);
                m.SetFloat("_EnvironmentReflections", d.rough < 0.3f ? 1f : 0f);
                m.SetFloat("_SpecularHighlights", d.rough < 0.5f ? 1f : 0f);
                if (d.strength > 0.01f)
                {
                    m.SetColor("_EmissionColor", new Color(d.emit[0], d.emit[1], d.emit[2]).gamma * Mathf.Clamp(d.strength * EmissionScale, 0.03f, 0.9f));
                    m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                else { m.SetColor("_EmissionColor", Color.black); m.DisableKeyword("_EMISSION"); }
                bool tr = d.alpha < 0.999f;
                m.SetFloat("_Surface", tr ? 1f : 0f); m.SetFloat("_Blend", 0f);
                m.SetFloat("_Cull", DoubleSided.Contains(d.name) ? 0f : 2f);
                if (tr)
                {
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    int q = 3000;
                    if (d.name.EndsWith("_Deep")) q = 3001; else if (d.name == "M_CW_Water") q = 3002; else if (d.name.EndsWith("_Shallow")) q = 3003;
                    else if (d.name.EndsWith("_Fall")) q = 3005; else if (d.name.EndsWith("_Highlight")) q = 3006;
                    m.renderQueue = q; m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("ShadowCaster", false);
                }
                else
                {
                    m.SetOverrideTag("RenderType", "Opaque");
                    m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.Zero);
                    m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.Zero);
                    m.SetFloat("_ZWrite", 1f); m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = -1;
                    m.SetShaderPassEnabled("DepthOnly", true); m.SetShaderPassEnabled("ShadowCaster", true);
                }
                m.enableInstancing = true;
                EditorUtility.SetDirty(m); n++;
            }
            // scene-local accent copies for the visual-only teleport stones (shared FantasyForest material untouched)
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(StonePrefab).GetComponentInChildren<Renderer>().sharedMaterials[1];
            foreach (var (nm, col) in new[] { ("Amber", new Color(1.0f, 0.62f, 0.18f)), ("Blue", new Color(0.25f, 0.62f, 1.0f)), ("Violet", new Color(0.62f, 0.36f, 1.0f)) })
            {
                string path = MatDir + "/CWP_TeleportStone_Accent_" + nm + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
                m.CopyPropertiesFromMaterial(src);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                if (m.HasProperty("_Color")) m.SetColor("_Color", col);
                m.SetColor("_EmissionColor", col * 1.1f); m.EnableKeyword("_EMISSION");
                EditorUtility.SetDirty(m);
            }
            AssetDatabase.SaveAssets();
            return n + " materials (+3 stone accents)";
        }

        // ------------------------------------------------------------------ step 2: importers
        static bool NeedsReadable(string n) => IsSolidModule(n) || n.StartsWith("P4_Sign_");
        public static string ConfigureImporters()
        {
            var mats = AssetDatabase.FindAssets("t:Material", new[] { MatDir }).Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).ToDictionary(m => m.name);
            int n = 0; var missing = new HashSet<string>();
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { ModDir, ColDir }))
            {
                var path = AssetDatabase.GUIDToAssetPath(g); bool col = path.StartsWith(ColDir);
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                mi.globalScale = 1f; mi.useFileScale = true; mi.bakeAxisConversion = false;
                mi.importCameras = false; mi.importLights = false; mi.importVisibility = false; mi.importBlendShapes = false;
                mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
                mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.None;
                mi.weldVertices = false; mi.meshCompression = ModelImporterMeshCompression.Off;
                mi.isReadable = col || NeedsReadable(Path.GetFileNameWithoutExtension(path));
                mi.addCollider = false; mi.preserveHierarchy = true;
                mi.materialImportMode = col ? ModelImporterMaterialImportMode.None : ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.SaveAndReimport();
                if (!col)
                {
                    foreach (var r in AssetDatabase.LoadAllAssetsAtPath(path).OfType<GameObject>().SelectMany(go => go.GetComponentsInChildren<Renderer>(true)))
                        foreach (var sm in r.sharedMaterials)
                        {
                            if (sm == null) continue;
                            var nm = sm.name.Split('.')[0];
                            if (mats.TryGetValue(nm, out var target)) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), sm.name), target);
                            else missing.Add(sm.name);
                        }
                    mi.SaveAndReimport();
                }
                n++;
            }
            return n + " models configured; unmapped materials: [" + string.Join(",", missing) + "]";
        }

        // ------------------------------------------------------------------ step 3: module prefabs (render only; colliders are per instance)
        static readonly string[] NoShadow = { "Water", "Foam", "Ripples", "Cracks", "Moss_Patch", "LilyPads", "Glyph", "Flowers", "Grass_Tuft", "SpringPool",
                                              "WaveInlay", "RuneRing", "Flagstone", "P1_Path_", "Plaza_Paving", "Forecourt", "Fern_A" };
        public static string BuildPrefabs()
        {
            Directory.CreateDirectory(PrefabDir); int n = 0;
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { ModDir }))
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (NoShadow.Any(k => model.name.Contains(k))) mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
                PrefabUtility.SaveAsPrefabAsset(inst, PrefabDir + "/" + model.name + ".prefab");
                Object.DestroyImmediate(inst); n++;
            }
            AssetDatabase.SaveAssets();
            return n + " prefabs";
        }

        // ------------------------------------------------------------------ collision rules for render instances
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

        // ------------------------------------------------------------------ step 4: scene
        public static Dictionary<string, int> Stats = new Dictionary<string, int>();
        public static string BuildScene()
        {
            var lay = Load<Layout>("cwp_layout.json");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("CWP_Production").transform;
            var env = new GameObject("Environment").transform; env.SetParent(root);
            var groups = new Dictionary<string, Transform>();
            Transform Group(string g, string chunk)
            {
                string key = g + "/" + chunk;
                if (groups.TryGetValue(key, out var t)) return t;
                if (!groups.TryGetValue(g + "/", out var gt)) { gt = new GameObject(g).transform; gt.SetParent(env); groups[g + "/"] = gt; }
                if (string.IsNullOrEmpty(chunk)) return gt;
                t = new GameObject(chunk).transform; t.SetParent(gt); groups[key] = t; return t;
            }
            var prefabs = new Dictionary<string, GameObject>();
            GameObject Pf(string m) { if (!prefabs.TryGetValue(m, out var p)) { p = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + m + ".prefab"); prefabs[m] = p; } return p; }
            int placed = 0, lodGroups = 0, capsules = 0, convex = 0; var missing = new HashSet<string>();
            foreach (var p in lay.placements)
            {
                var pf = Pf(p.module); if (pf == null) { missing.Add(p.module); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, Group(p.group, p.chunk)); go.name = p.name;
                ApplyBlenderMatrix(go.transform, p.m); placed++;
                // LODGroup only where switching pays off: full-detail broadleaf/birch trees in and near the playable area
                bool lodCandidate = IsTree(p.module) && p.lod <= 0 && !p.module.Contains("Fir") && !p.module.Contains("Ancient") && !p.module.EndsWith("_LOD1") && !p.module.EndsWith("_LOD2");
                if (lodCandidate)
                {
                    var l1 = Pf(p.module + "_LOD1");
                    if (l1 != null)
                    {
                        var c = (GameObject)PrefabUtility.InstantiatePrefab(l1, go.transform); c.name = p.name + "_LOD1";
                        c.transform.localPosition = Vector3.zero; c.transform.localRotation = Quaternion.identity; c.transform.localScale = Vector3.one;
                        var lg = go.AddComponent<LODGroup>();
                        lg.SetLODs(new[] { new LOD(0.16f, go.GetComponents<Renderer>()), new LOD(0.0f, c.GetComponentsInChildren<Renderer>()) });
                        lg.RecalculateBounds(); lodGroups++;
                    }
                }
                if (!p.inside || p.group == "P2_Shrines") continue;   // beyond containment, or shrines (P3 proxies)
                if (IsTree(p.module)) { TreeCapsule(go, p.module); capsules++; }
                else if (IsSolidModule(p.module))
                {
                    var mf = go.GetComponentInChildren<MeshFilter>();
                    if (mf.sharedMesh.bounds.size.y * go.transform.lossyScale.y > 0.35f)
                    { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; mc.convex = true; convex++; }
                }
                else if (p.module.StartsWith("P4_Sign_"))
                {
                    var mf = go.GetComponentInChildren<MeshFilter>(); var bc = go.AddComponent<BoxCollider>();
                    bc.center = mf.sharedMesh.bounds.center; bc.size = mf.sharedMesh.bounds.size;
                }
            }
            Stats["placed"] = placed; Stats["lodGroups"] = lodGroups; Stats["treeCapsules"] = capsules; Stats["convexColliders"] = convex;

            BuildSignText(root);
            BuildCollision(root);
            AdjustSigns();
            BuildReferences(root, lay);
            BuildMarkers(root);
            BuildLighting(root, lay);
            BuildCameras(root, lay);
            BuildPlayer(root);
            EditorSceneManager.SaveScene(scene, ScenePath);
            return "placed=" + placed + " lodGroups=" + lodGroups + " capsules=" + capsules + " convex=" + convex + " missing=[" + string.Join(",", missing) + "]";
        }

        // ------------------------------------------------------------------ signage text (World Space TextMeshPro)
        public static Color InkColor = new Color(0.20f, 0.12f, 0.06f);
        public static TMP_FontAsset SignFont()
        {
            var f = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Font/Vanilla Caramel SDF.asset");
            const string need = "Ruin I — Skyward Shrine II Tidewell III Sealed (Optional) Central Sanctuary Ancient Tree";
            if (f != null && f.HasCharacters(need, out List<char> miss) && (miss == null || miss.Count == 0)) return f;
            return TMP_Settings.defaultFontAsset;
        }
        static void BuildSignText(Transform root)
        {
            var font = SignFont(); int n = 0;
            foreach (var s in Load<SignFile>("cwp_signs.json").texts)
            {
                var sign = GameObject.Find(s.sign); if (sign == null) continue;
                var go = new GameObject("Text_" + s.face + "_" + s.text.Replace(" ", "_"));
                var mu = P * BM(s.m) * P.inverse;
                Vector3 n_ = mu.MultiplyVector(P.MultiplyVector(new Vector3(0, 0, 1))).normalized;   // Blender text normal (+Z) faces the reader
                Vector3 up = mu.MultiplyVector(P.MultiplyVector(new Vector3(0, 1, 0))).normalized;
                go.transform.position = (Vector3)mu.GetColumn(3);
                go.transform.rotation = Quaternion.LookRotation(-n_, up);
                go.transform.SetParent(sign.transform, true);
                var t = go.AddComponent<TextMeshPro>();
                t.font = font; t.text = s.text; t.color = InkColor;
                t.alignment = TextAlignmentOptions.Center; t.textWrappingMode = TextWrappingModes.NoWrap;
                t.rectTransform.sizeDelta = new Vector2(s.width, s.height);
                t.enableAutoSizing = true; t.fontSizeMax = s.size * 10f * 1.05f; t.fontSizeMin = s.size * 10f * 0.55f;
                t.overflowMode = TextOverflowModes.Overflow; t.margin = Vector4.zero;
                var mr = t.GetComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                n++;
            }
            Stats["signTexts"] = n;
        }

        // ------------------------------------------------------------------ P4 sign deviations from P3 (documented in the P4 report)
        // Blender-space XY offsets; the sign is re-grounded on the walkable terrain collider and keeps its P3 facing.
        public static readonly Dictionary<string, Vector2> SignOffsets = new Dictionary<string, Vector2> {
            { "P4_Sign_PlazaSouth", new Vector2(2.77f, 0f) },   // (3.73,-17.69) -> (6.50,-17.69): out of the spawn/entrance sightline to the portal and dais
        };
        static void AdjustSigns()
        {
            Physics.SyncTransforms();
            foreach (var kv in SignOffsets)
            {
                var s = GameObject.Find(kv.Key); if (s == null) continue;
                var col = s.GetComponent<Collider>(); if (col) col.enabled = false;
                var pos = s.transform.position + B2U(kv.Value.x, kv.Value.y, 0f);
                if (Physics.Raycast(pos + Vector3.up * 30f, Vector3.down, out var hit, 60f)) pos.y = hit.point.y;
                s.transform.position = pos;
                if (col) col.enabled = true;
            }
            Physics.SyncTransforms();
        }

        // ------------------------------------------------------------------ collision proxies
        static void BuildCollision(Transform root)
        {
            var colRoot = new GameObject("Collision").transform; colRoot.SetParent(root);
            var sub = new Dictionary<string, Transform>(); int boxes = 0, meshes = 0;
            foreach (var c in Load<ColFile>("cwp_collision.json").colliders)
            {
                if (!sub.TryGetValue(c.group, out var g)) { g = new GameObject(c.group).transform; g.SetParent(colRoot); sub[c.group] = g; }
                var go = new GameObject(c.name); go.transform.SetParent(g, false);
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                if (c.kind == "box")
                {
                    var a0 = B2U(c.axes_flat[0], c.axes_flat[1], c.axes_flat[2]); var a1 = B2U(c.axes_flat[3], c.axes_flat[4], c.axes_flat[5]); var a2 = B2U(c.axes_flat[6], c.axes_flat[7], c.axes_flat[8]);
                    // choose the most vertical axis as local Y
                    var ax = new[] { a0, a1, a2 }.OrderBy(v => -Mathf.Abs(v.normalized.y)).ToArray();
                    var yv = ax[0].y < 0 ? -ax[0] : ax[0];
                    go.transform.position = B2U(c.center[0], c.center[1], c.center[2]);
                    go.transform.rotation = Quaternion.LookRotation(ax[2].normalized, yv.normalized);
                    var bc = go.AddComponent<BoxCollider>();
                    var lx = go.transform.InverseTransformDirection(ax[1]); var ly = go.transform.InverseTransformDirection(yv); var lz = go.transform.InverseTransformDirection(ax[2]);
                    bc.size = new Vector3(Mathf.Abs(lx.x) + Mathf.Abs(ly.x) + Mathf.Abs(lz.x), Mathf.Abs(lx.y) + Mathf.Abs(ly.y) + Mathf.Abs(lz.y), Mathf.Abs(lx.z) + Mathf.Abs(ly.z) + Mathf.Abs(lz.z));
                    boxes++;
                }
                else
                {
                    var mesh = AssetDatabase.LoadAllAssetsAtPath(Root + "/" + c.fbx).OfType<Mesh>().FirstOrDefault();
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mesh; meshes++;
                }
            }
            Stats["proxyBoxes"] = boxes; Stats["proxyMeshes"] = meshes;
            BuildWalkableHeightfield(colRoot);
        }

        // P4 deviation: the P1 smoothed terrain proxy (3 m grid) deviates up to ~1.2 m from the approved render terrain
        // (e.g. it averages the Tidewell terrace into the pond bank). It is kept for reference but disabled, and replaced by a
        // TerrainCollider heightfield sampled from the render terrain + path ribbons (0.55 m spacing, collider only, no rendering).
        public const float HfHalf = 70f; public const int HfRes = 257;
        static void BuildWalkableHeightfield(Transform colRoot)
        {
            var env = GameObject.Find("CWP_Production").transform.Find("Environment");
            var temp = new List<MeshCollider>();
            foreach (var mf in env.GetComponentsInChildren<MeshFilter>(true))
            {
                var n = mf.sharedMesh ? mf.sharedMesh.name : "";
                if (n.StartsWith("P1_Terrain_Main") || n.StartsWith("P1_Path_")) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; temp.Add(mc); }
            }
            Physics.SyncTransforms();
            var hs = new float[HfRes, HfRes]; float lo = float.MaxValue, hi = float.MinValue; float step = 2 * HfHalf / (HfRes - 1);
            for (int iz = 0; iz < HfRes; iz++)
                for (int ix = 0; ix < HfRes; ix++)
                {
                    var o = new Vector3(-HfHalf + ix * step, 80f, -HfHalf + iz * step); float h = -10f;
                    foreach (var mc in temp) if (mc.Raycast(new Ray(o, Vector3.down), out var hit, 200f)) h = Mathf.Max(h, hit.point.y);
                    hs[iz, ix] = h; lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
                }
            foreach (var mc in temp) Object.DestroyImmediate(mc);
            Physics.SyncTransforms();
            float range = Mathf.Max(0.01f, hi - lo);
            for (int iz = 0; iz < HfRes; iz++) for (int ix = 0; ix < HfRes; ix++) hs[iz, ix] = (hs[iz, ix] - lo) / range;
            Directory.CreateDirectory(Root + "/Terrain");
            string path = Root + "/Terrain/CWP_Walkable_Heightfield.asset";
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            if (td == null) { td = new TerrainData(); AssetDatabase.CreateAsset(td, path); }
            td.heightmapResolution = HfRes; td.size = new Vector3(2 * HfHalf, range, 2 * HfHalf); td.SetHeights(0, 0, hs);
            EditorUtility.SetDirty(td); AssetDatabase.SaveAssets();
            var go = new GameObject("P4_COL_Terrain_Walkable_Heightfield"); go.transform.SetParent(colRoot.Find("P1_Collision_Plan") ?? colRoot, false);
            go.transform.position = new Vector3(-HfHalf, lo, -HfHalf);
            var tc = go.AddComponent<TerrainCollider>(); tc.terrainData = td;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            var old = GameObject.Find("P1_COL_Terrain_Walkable"); if (old) old.SetActive(false);
            Physics.SyncTransforms();
            Stats["heightfieldRes"] = HfRes;
        }

        // ------------------------------------------------------------------ visual-only references: Final Portal + teleport stones
        static void BuildReferences(Transform root, Layout lay)
        {
            var refRoot = new GameObject("VisualOnly_References").transform; refRoot.SetParent(root);
            var portal = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PortalPrefab), refRoot);
            portal.name = "FinalPortal_V03_VisualOnly";
            ApplyBlenderMatrix(portal.transform, lay.portal);                      // (0, 0.79, -12) at scale 1.9, as the hub instance
            foreach (var mb in portal.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);   // PortalReconstruction: no gameplay here
            // structural BoxColliders (pillars, threshold) from the prefab are kept on this instance.
            var accents = new Dictionary<string, string> { { "Skyward", "Amber" }, { "Tidewell", "Blue" }, { "Sealed", "Violet" } };
            foreach (var s in lay.stones)
            {
                var st = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(StonePrefab), refRoot);
                st.name = s.name + "_VisualOnly";
                ApplyBlenderMatrix(st.transform, s.m); st.transform.localScale = Vector3.one * 0.9f;   // P2 reference scale (~1.7 m)
                string key = accents.Keys.First(k => s.name.Contains(k));
                var acc = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/CWP_TeleportStone_Accent_" + accents[key] + ".mat");
                foreach (var r in st.GetComponentsInChildren<Renderer>(true))
                {
                    var ms = r.sharedMaterials; if (ms.Length > 1) { ms[1] = acc; r.sharedMaterials = ms; }
                }
                var glow = new GameObject("AccentGlow_" + accents[key]); glow.transform.SetParent(st.transform, false); glow.transform.localPosition = new Vector3(0, 1.2f, 0);
                var l = glow.AddComponent<Light>(); l.type = LightType.Point; l.shadows = LightShadows.None; l.range = 4.5f; l.intensity = 1.2f;
                var ec = acc.GetColor("_EmissionColor"); l.color = ec / Mathf.Max(0.01f, ec.maxColorComponent);
            }
        }

        static void BuildMarkers(Transform root)
        {
            var mr = new GameObject("Markers_PlanningOnly").transform; mr.SetParent(root);
            foreach (var m in Load<MarkFile>("cwp_markers.json").markers)
            {
                var go = new GameObject(m.name); go.transform.SetParent(mr); ApplyBlenderMatrix(go.transform, m.m);
            }
        }

        // ------------------------------------------------------------------ lighting / post-processing (scene-local)
        public static string BuildLighting(Transform root, Layout lay)
        {
            var lr = new GameObject("Lighting").transform; lr.SetParent(root);
            var sunGo = new GameObject("CWP_Sun_Warm"); sunGo.transform.SetParent(lr);
            var sun = sunGo.AddComponent<Light>(); sun.type = LightType.Directional;
            sunGo.transform.rotation = Quaternion.LookRotation(MapDir(lay.sun, new Vector3(0, 0, -1)), Vector3.up);
            sun.color = new Color(lay.sun_color[0], lay.sun_color[1], lay.sun_color[2]).gamma; sun.intensity = 1.45f;
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.78f; sun.shadowBias = 0.04f; sun.shadowNormalBias = 0.3f;
            RenderSettings.sun = sun;
            var fillGo = new GameObject("CWP_Sun_Fill"); fillGo.transform.SetParent(lr);
            var fill = fillGo.AddComponent<Light>(); fill.type = LightType.Directional; fill.shadows = LightShadows.None;
            fillGo.transform.rotation = Quaternion.LookRotation(MapDir(lay.fill, new Vector3(0, 0, -1)), Vector3.up);
            fill.color = new Color(lay.fill_color[0], lay.fill_color[1], lay.fill_color[2]).gamma; fill.intensity = 0.22f;
            var sky = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/CWP_Skybox_Procedural.mat");
            if (sky == null) { sky = new Material(Shader.Find("Skybox/Procedural")); AssetDatabase.CreateAsset(sky, MatDir + "/CWP_Skybox_Procedural.mat"); }
            sky.SetFloat("_SunSize", 0.03f); sky.SetFloat("_AtmosphereThickness", 0.9f);
            sky.SetColor("_SkyTint", new Color(0.52f, 0.56f, 0.60f)); sky.SetColor("_GroundColor", new Color(0.45f, 0.52f, 0.36f)); sky.SetFloat("_Exposure", 1.2f);
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.86f) * 0.95f;
            RenderSettings.ambientEquatorColor = new Color(0.66f, 0.66f, 0.56f) * 0.85f;
            RenderSettings.ambientGroundColor = new Color(0.34f, 0.30f, 0.22f) * 0.8f;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = new Color(0.80f, 0.86f, 0.90f);
            RenderSettings.fogStartDistance = 95f; RenderSettings.fogEndDistance = 430f;
            Directory.CreateDirectory(Root + "/Settings");
            string vpPath = Root + "/Settings/CWP_Production_Volume.asset";
            var vp = AssetDatabase.LoadAssetAtPath<VolumeProfile>(vpPath);
            if (vp == null) { vp = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(vp, vpPath); }
            T Comp<T>() where T : VolumeComponent { if (!vp.TryGet<T>(out var c)) { c = vp.Add<T>(true); AssetDatabase.AddObjectToAsset(c, vp); } c.active = true; return c; }
            var tm = Comp<Tonemapping>(); tm.mode.Override(TonemappingMode.Neutral);
            var ca = Comp<ColorAdjustments>(); ca.postExposure.Override(0.05f); ca.contrast.Override(10f); ca.saturation.Override(4f);
            var bl = Comp<Bloom>(); bl.intensity.Override(0.3f); bl.threshold.Override(1.0f); bl.scatter.Override(0.5f);
            var vg = Comp<Vignette>(); vg.intensity.Override(0.14f); vg.smoothness.Override(0.5f);
            EditorUtility.SetDirty(vp); AssetDatabase.SaveAssets();
            var volGo = new GameObject("CWP_PostProcess_Volume"); volGo.transform.SetParent(lr);
            var vol = volGo.AddComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = vp;
            return "lighting";
        }

        static void BuildCameras(Transform root, Layout lay)
        {
            var cr = new GameObject("ReferenceCameras_FromBlender").transform; cr.SetParent(root);
            foreach (var cd in lay.cameras)
            {
                var cg = new GameObject(cd.name.Replace("PRV_", "CWP_Ref_")); cg.transform.SetParent(cr);
                var cam = cg.AddComponent<Camera>(); cg.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
                cg.transform.position = (P * BM(cd.m) * P.inverse).GetColumn(3);
                cg.transform.rotation = Quaternion.LookRotation(MapDir(cd.m, new Vector3(0, 0, -1)), MapDir(cd.m, new Vector3(0, 1, 0)));
                float aspect = cd.name.Contains("TopDown") ? 1f : 16f / 9f;
                if (cd.type == "ORTHO") { cam.orthographic = true; cam.orthographicSize = cd.ortho * 0.5f / aspect; }
                else { float hf = 2f * Mathf.Atan(cd.sensor * 0.5f / cd.lens); cam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(hf * 0.5f) / aspect) * Mathf.Rad2Deg; }
                cam.nearClipPlane = 0.1f; cam.farClipPlane = 700f; cam.enabled = false;
            }
        }

        // ------------------------------------------------------------------ isolated player (unmodified production movement/animation/camera scripts)
        static void BuildPlayer(Transform root)
        {
            var mk = Load<MarkFile>("cwp_markers.json").markers.First(m => m.name == "P1_MK_Entrance_Spawn");
            var spawn = B2U(mk.m[3], mk.m[7], mk.m[11]);
            var player = new GameObject("CWP_Player_Wizard_TestOnly");
            player.transform.position = spawn + Vector3.up * 0.05f;
            var look = B2U(0f, 12f, 0f) - spawn; look.y = 0;
            player.transform.rotation = Quaternion.LookRotation(look, Vector3.up);
            var cc = player.AddComponent<CharacterController>(); cc.height = 1.95f; cc.radius = 0.3f; cc.stepOffset = 0.3f; cc.slopeLimit = 45f; cc.center = new Vector3(0, 1.05f, 0);
            var wiz = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(WizardPrefab), player.transform);
            wiz.transform.localPosition = Vector3.zero; wiz.transform.localRotation = Quaternion.identity;
            foreach (var cap in wiz.GetComponents<Collider>()) Object.DestroyImmediate(cap);
            var anim = wiz.GetComponent<Animator>(); anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animation/PlayerAnimator.controller"); anim.applyRootMotion = false;
            var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
            var mainCam = camGo.AddComponent<Camera>(); mainCam.fieldOfView = 60f; mainCam.nearClipPlane = 0.1f; mainCam.farClipPlane = 700f;
            var acd = camGo.AddComponent<UniversalAdditionalCameraData>(); acd.renderPostProcessing = true; acd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.AddComponent<AudioListener>();
            var follow = camGo.AddComponent<CameraFollow>(); follow.target = player.transform; follow.distance = 6f; follow.height = 1.5f;
            camGo.transform.position = player.transform.position - player.transform.forward * 6f + Vector3.up * 3.5f;
            camGo.transform.LookAt(player.transform.position + Vector3.up * 1.5f);
            var pm = player.AddComponent<PlayerMovement>(); pm.cameraTransform = camGo.transform;
            var pa = player.AddComponent<PlayerAnimation>(); pa.animator = anim;
            player.AddComponent<Fyp.Development.EnvironmentV2.VisualTest.VisualTestCursorLock>();
        }

        // ------------------------------------------------------------------ captures
        public static string Capture(Camera cam, string file, int w, int h)
        {
            Directory.CreateDirectory(ShotDir);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var prevT = cam.targetTexture; bool prevE = cam.enabled;
            cam.targetTexture = rt; cam.enabled = true; cam.Render();
            var prevA = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prevA; cam.targetTexture = prevT; cam.enabled = prevE;
            var path = ShotDir + "/" + file; File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
            return path;
        }
    }
}
