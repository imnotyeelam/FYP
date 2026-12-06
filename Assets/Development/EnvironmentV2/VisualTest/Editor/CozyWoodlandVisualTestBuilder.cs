// TEST-ONLY editor utility for the Cozy Woodland Blender -> Unity visual compatibility test.
// Builds materials, prefabs and the isolated scene
// Assets/Development/EnvironmentV2/VisualTest/CozyWoodland_VisualTest.unity.
// It never opens, edits or saves MagicWorld_Development.unity or MagicWorld_V2.unity,
// and does not touch global URP / project settings or vendor materials.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Fyp.Development.EnvironmentV2.VisualTest
{
    public static class CozyWoodlandVisualTestBuilder
    {
        public const string Root = "Assets/Development/EnvironmentV2/VisualTest";
        public const string ScenePath = Root + "/CozyWoodland_VisualTest.unity";
        const string MatDir = Root + "/Materials";
        const string PrefabDir = Root + "/Prefabs";

        [System.Serializable] public class MatDef { public string name; public float[] @base; public float rough; public float alpha; public float[] emit; public float strength; }
        [System.Serializable] public class MatFile { public MatDef[] materials; }
        [System.Serializable] public class Placement { public string name; public string module; public string group; public float[] m; }
        [System.Serializable] public class CamDef { public string name; public float[] m; public float lens; public string type; public float ortho; public float sensor; }
        [System.Serializable] public class LightDef { public string name; public float[] pos; public float[] color; public float energy; }
        [System.Serializable] public class Layout { public float[] region; public Placement[] placements; public float[] portal; public CamDef[] cameras; public float[] sun; public float sun_energy; public float[] sun_color; public LightDef[] lights; }

        // Blender (Z-up, right-handed) -> Unity (Y-up, left-handed), matching the FBX export
        // (forward -Z, up Y, baked space transform). Verified against imported mesh bounds.
        public static Vector3 MapSign = new Vector3(-1, 1, -1);
        public static Vector3 B2U(float x, float y, float z) => new Vector3(MapSign.x * x, z, MapSign.z * y);

        static readonly HashSet<string> DoubleSided = new HashSet<string> {
            "M_CW_Stem","M_CW_Flower_Pink","M_CW_Flower_White","M_CW_Flower_Yellow","M_CW_Flower_Blue",
            "M_CW_Grass_B","M_CW_Grass_Dry","M_CW_Leaf_A","M_CW_Leaf_C","M_CW_Wood_Dark",
            "M_CW_Water","M_CW_Water_Deep","M_CW_Water_Shallow","M_CW_Water_Fall","M_CW_Water_Highlight" };

        // ---------- Step 1: materials ----------
        public static string BuildMaterials()
        {
            Directory.CreateDirectory(MatDir);
            var json = File.ReadAllText(Root + "/Data/cw_materials.json");
            var defs = JsonUtility.FromJson<MatFile>(json).materials;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            int n = 0;
            foreach (var d in defs)
            {
                string path = MatDir + "/" + d.name + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
                m.shader = lit;
                var baseLin = new Color(d.@base[0], d.@base[1], d.@base[2], d.alpha);
                var baseCol = baseLin.gamma; baseCol.a = d.alpha;
                m.SetColor("_BaseColor", baseCol);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_Smoothness", Mathf.Clamp01(1f - d.rough) * 0.85f);
                m.SetFloat("_EnvironmentReflections", d.rough < 0.3f ? 1f : 0f);
                m.SetFloat("_SpecularHighlights", d.rough < 0.5f ? 1f : 0f);
                if (d.strength > 0.01f)
                {
                    // Blender emission strength -> URP HDR intensity (empirically matched; keeps glows coloured, not white)
                    var e = new Color(d.emit[0], d.emit[1], d.emit[2]).gamma * (d.strength < 2f ? d.strength * 0.5f : Mathf.Clamp(d.strength * 0.12f, 0.24f, 1.4f));
                    m.SetColor("_EmissionColor", e);
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                else { m.SetColor("_EmissionColor", Color.black); m.DisableKeyword("_EMISSION"); }
                bool transparent = d.alpha < 0.999f;
                m.SetFloat("_Surface", transparent ? 1f : 0f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_Cull", DoubleSided.Contains(d.name) ? 0f : 2f);
                if (transparent)
                {
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_ZWrite", 0f);
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    // deep < mid < shallow < highlights/fall so layered water sorts predictably
                    int q = 3000;
                    if (d.name.EndsWith("_Deep")) q = 3001; else if (d.name == "M_CW_Water") q = 3002; else if (d.name.EndsWith("_Shallow")) q = 3003;
                    else if (d.name.EndsWith("_Fall")) q = 3005; else if (d.name.EndsWith("_Highlight")) q = 3006;
                    m.renderQueue = q;
                    m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("ShadowCaster", false);
                }
                else
                {
                    m.SetOverrideTag("RenderType", "Opaque");
                    m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.Zero);
                    m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.Zero);
                    m.SetFloat("_ZWrite", 1f);
                    m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.renderQueue = -1;
                    m.SetShaderPassEnabled("DepthOnly", true); m.SetShaderPassEnabled("ShadowCaster", true);
                }
                EditorUtility.SetDirty(m); n++;
            }
            AssetDatabase.SaveAssets();
            return n + " materials";
        }

        // ---------- Step 2: model importers ----------
        public static string ConfigureImporters()
        {
            var mats = AssetDatabase.FindAssets("t:Material", new[] { MatDir })
                .Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).ToDictionary(m => m.name);
            var guids = AssetDatabase.FindAssets("t:Model", new[] { Root + "/Models" });
            int n = 0; var missing = new HashSet<string>();
            foreach (var g in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(g);
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                mi.globalScale = 1f; mi.useFileScale = true; mi.bakeAxisConversion = false;
                mi.importCameras = false; mi.importLights = false; mi.importVisibility = false;
                mi.importBlendShapes = false; mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
                mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.None;
                mi.weldVertices = false; mi.meshCompression = ModelImporterMeshCompression.Off; mi.isReadable = false;
                mi.addCollider = false; mi.preserveHierarchy = true; mi.sortHierarchyByName = true;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.SaveAndReimport();
                // remap embedded material names to our URP materials
                var objs = AssetDatabase.LoadAllAssetsAtPath(path);
                foreach (var r in objs.OfType<GameObject>().SelectMany(go => go.GetComponentsInChildren<Renderer>(true)))
                    foreach (var sm in r.sharedMaterials)
                    {
                        if (sm == null) continue;
                        string nm = sm.name;
                        if (mats.TryGetValue(nm, out var target)) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), nm), target);
                        else missing.Add(nm);
                    }
                mi.SaveAndReimport(); n++;
            }
            return n + " models configured; unmapped materials: " + string.Join(",", missing);
        }

        // ---------- Step 3: prefabs ----------
        enum Col { None, Capsule, Convex, Mesh }
        static Col ColliderFor(string n, out float r, out float h)
        {
            r = 0.35f; h = 4f;
            if (n.StartsWith("CW_Tree_"))
            {
                if (n.Contains("Ancient")) { r = 1.05f; h = 5.5f; }
                else if (n.Contains("Birch")) { r = 0.18f; h = 4f; }
                else if (n.Contains("Fir")) { r = 0.32f; h = 3f; }
                else if (n.Contains("Blossom") || n.Contains("Golden")) { r = 0.28f; h = 3f; }
                return Col.Capsule;
            }
            if (n.StartsWith("CW_Rock_") && !n.Contains("Pebble")) return Col.Convex;
            if (n.StartsWith("CW_Column") || n.StartsWith("CW_Ruin_Wall") || n.StartsWith("CW_Balustrade") || n.StartsWith("CW_Step_Fragment")
                || n.StartsWith("CW_Fallen_Capital") || n.StartsWith("CW_Stone_Lantern")) return Col.Convex;
            if (n.StartsWith("CW_Bridge") || n.StartsWith("CW_Flagstone") || n.StartsWith("CW_Stepping_Stone")) return Col.Mesh;
            return Col.None;
        }

        public static string BuildPrefabs()
        {
            Directory.CreateDirectory(PrefabDir + "/Modules"); Directory.CreateDirectory(PrefabDir + "/Sets");
            int n = 0;
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { Root + "/Models/Modules" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(g); var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                var c = ColliderFor(model.name, out float r, out float h);
                var mf = inst.GetComponentInChildren<MeshFilter>();
                if (c == Col.Capsule) { var cap = inst.AddComponent<CapsuleCollider>(); cap.radius = r; cap.height = h; cap.center = new Vector3(0, h * 0.5f, 0); }
                else if (c == Col.Convex) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; mc.convex = true; }
                else if (c == Col.Mesh) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; }
                inst.isStatic = true; foreach (Transform t in inst.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
                PrefabUtility.SaveAsPrefabAsset(inst, PrefabDir + "/Modules/" + model.name + ".prefab");
                Object.DestroyImmediate(inst); n++;
            }
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { Root + "/Models/Sets" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(g); var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
                {
                    var nm = mf.gameObject.name; var mr = mf.GetComponent<MeshRenderer>();
                    bool col = model.name.Contains("Terrain") || (model.name.Contains("Sanctuary") && (nm.StartsWith("CW_Dais_R") && !nm.StartsWith("CW_Dais_RuneRing_") || nm == "CW_Dais_Centre" || nm == "CW_Dais_RuneRing_Bed"));
                    if (col) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; }
                    if (model.name.Contains("Water") || model.name.Contains("MagicFX") || nm.Contains("Glyph") || nm.Contains("Cracks")) mr.shadowCastingMode = ShadowCastingMode.Off;
                    mf.gameObject.isStatic = !model.name.Contains("MagicFX");
                }
                PrefabUtility.SaveAsPrefabAsset(inst, PrefabDir + "/Sets/" + model.name + ".prefab");
                Object.DestroyImmediate(inst); n++;
            }
            AssetDatabase.SaveAssets();
            return n + " prefabs";
        }

        // ---------- Step 4: scene ----------
        static Matrix4x4 BM(float[] a) { var m = new Matrix4x4(); for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) m[i, j] = a[i * 4 + j]; return m; }
        static readonly Matrix4x4 P = new Matrix4x4(new Vector4(-1, 0, 0, 0), new Vector4(0, 0, -1, 0), new Vector4(0, 1, 0, 0), new Vector4(0, 0, 0, 1)); // columns
        public static void ApplyBlenderMatrix(Transform t, float[] a)
        {
            var mu = P * BM(a) * P.inverse;
            t.position = mu.GetColumn(3);
            Vector3 cx = mu.GetColumn(0), cy = mu.GetColumn(1), cz = mu.GetColumn(2);
            t.localScale = new Vector3(cx.magnitude, cy.magnitude, cz.magnitude);
            t.rotation = Quaternion.LookRotation(cz.normalized, cy.normalized);
        }
        static Vector3 Dir(float[] a, Vector3 blenderLocal) { var mu = P * BM(a) * P.inverse; var lu = P.MultiplyVector(blenderLocal); return mu.MultiplyVector(lu).normalized; }

        public const string ShotDir = "E:/FYP/LocalBackups/CozyWoodland_VisualTest";
        public static string Capture(Camera cam, string file, int w, int h)
        {
            Directory.CreateDirectory(ShotDir);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var prevT = cam.targetTexture; bool prevE = cam.enabled;
            bool prevFog = RenderSettings.fog; if (cam.orthographic) RenderSettings.fog = false;
            cam.targetTexture = rt; cam.enabled = true; cam.Render();
            RenderSettings.fog = prevFog;
            var prevA = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prevA; cam.targetTexture = prevT; cam.enabled = prevE;
            var path = ShotDir + "/" + file; File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
            return path;
        }

        public static string BuildScene()
        {
            var lay = JsonUtility.FromJson<Layout>(File.ReadAllText(Root + "/Data/cw_layout.json"));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("CW_VisualTest").transform;
            var env = new GameObject("Environment").transform; env.SetParent(root);
            var sets = new GameObject("Sets").transform; sets.SetParent(env);
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir + "/Sets" }))
                PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)), sets);
            foreach (var t in sets.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("CW_Water_Outflow_Spill")) t.gameObject.SetActive(false); // diorama-base cascade, presentation only
            var groups = new Dictionary<string, Transform>(); int placed = 0; var missing = new HashSet<string>();
            foreach (var p in lay.placements)
            {
                if (!groups.TryGetValue(p.group, out var gt)) { gt = new GameObject(p.group).transform; gt.SetParent(env); groups[p.group] = gt; }
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Modules/" + p.module + ".prefab");
                if (pf == null) { missing.Add(p.module); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, gt); go.name = p.name;
                ApplyBlenderMatrix(go.transform, p.m); placed++;
            }
            // visual-only portal copy (production prefab, components stripped on this instance only)
            var portalPf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Development/Environment/PortalPrototype/Prefabs/Portal_Broken_V03.prefab");
            var portal = (GameObject)PrefabUtility.InstantiatePrefab(portalPf, root); portal.name = "FinalPortal_V03_VisualOnly";
            ApplyBlenderMatrix(portal.transform, lay.portal); portal.transform.localScale = Vector3.one;
            foreach (var c in portal.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var mb in portal.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            // lighting
            var lightRoot = new GameObject("Lighting").transform; lightRoot.SetParent(root);
            var sunGo = new GameObject("VT_Sun_Warm"); sunGo.transform.SetParent(lightRoot);
            var sun = sunGo.AddComponent<Light>(); sun.type = LightType.Directional;
            sunGo.transform.rotation = Quaternion.LookRotation(Dir(lay.sun, new Vector3(0, 0, -1)), Vector3.up);
            sun.color = new Color(lay.sun_color[0], lay.sun_color[1], lay.sun_color[2]).gamma; sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.82f; sun.shadowBias = 0.04f; sun.shadowNormalBias = 0.3f;
            RenderSettings.sun = sun;
            foreach (var l in lay.lights)
            {
                var lg = new GameObject(l.name.Replace("PRV_", "VT_")); lg.transform.SetParent(lightRoot);
                lg.transform.position = B2U(l.pos[0], l.pos[1], l.pos[2]);
                var pl = lg.AddComponent<Light>(); pl.type = LightType.Point; pl.shadows = LightShadows.None;
                pl.color = new Color(l.color[0], l.color[1], l.color[2]).gamma;
                bool portalGlow = l.name.Contains("Portal"); bool lantern = l.name.Contains("Lantern");
                pl.range = portalGlow ? 7f : lantern ? 5.5f : 3.2f;
                pl.intensity = portalGlow ? l.energy / 45f : lantern ? 1.6f : 0.9f;
            }
            // environment: scene-local ambient, skybox, fog
            var sky = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/CW_Skybox_Procedural.mat");
            if (sky == null) { sky = new Material(Shader.Find("Skybox/Procedural")); AssetDatabase.CreateAsset(sky, MatDir + "/CW_Skybox_Procedural.mat"); }
            sky.SetFloat("_SunSize", 0.03f); sky.SetFloat("_AtmosphereThickness", 1.0f);
            sky.SetColor("_SkyTint", new Color(0.50f, 0.52f, 0.56f)); sky.SetColor("_GroundColor", new Color(0.45f, 0.52f, 0.36f)); sky.SetFloat("_Exposure", 1.25f);
            // presentation-only backdrop so the cropped test region does not end in a void
            var back = GameObject.CreatePrimitive(PrimitiveType.Cylinder); back.name = "VT_Backdrop_Ground_PresentationOnly";
            Object.DestroyImmediate(back.GetComponent<Collider>());
            back.transform.SetParent(root); back.transform.position = new Vector3(-3f, -1.6f, 2f); back.transform.localScale = new Vector3(220f, 0.3f, 220f);
            back.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/M_CW_Grass_C.mat");
            back.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.86f) * 0.95f;
            RenderSettings.ambientEquatorColor = new Color(0.66f, 0.66f, 0.56f) * 0.85f;
            RenderSettings.ambientGroundColor = new Color(0.34f, 0.30f, 0.22f) * 0.8f;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = new Color(0.86f, 0.84f, 0.78f);
            RenderSettings.fogStartDistance = 45f; RenderSettings.fogEndDistance = 160f;
            // local post-processing volume
            Directory.CreateDirectory(Root + "/Settings");
            string vpPath = Root + "/Settings/CW_VisualTest_Volume.asset";
            var vp = AssetDatabase.LoadAssetAtPath<VolumeProfile>(vpPath);
            if (vp == null) { vp = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(vp, vpPath); }
            T Comp<T>() where T : VolumeComponent { if (!vp.TryGet<T>(out var c)) { c = vp.Add<T>(true); AssetDatabase.AddObjectToAsset(c, vp); } c.active = true; return c; }
            var tm = Comp<Tonemapping>(); tm.mode.overrideState = true; tm.mode.value = TonemappingMode.Neutral;
            var ca = Comp<ColorAdjustments>(); ca.postExposure.Override(0.0f); ca.contrast.Override(12f); ca.saturation.Override(2f);
            var bl = Comp<Bloom>(); bl.intensity.Override(0.35f); bl.threshold.Override(1.05f); bl.scatter.Override(0.55f);
            var vg = Comp<Vignette>(); vg.intensity.Override(0.16f); vg.smoothness.Override(0.5f);
            EditorUtility.SetDirty(vp); AssetDatabase.SaveAssets();
            var volGo = new GameObject("VT_PostProcess_Volume"); volGo.transform.SetParent(lightRoot);
            var vol = volGo.AddComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = vp;
            // reference cameras reproduced from the Blender preview cameras (disabled)
            var camRoot = new GameObject("ReferenceCameras_FromBlender").transform; camRoot.SetParent(root);
            foreach (var cd in lay.cameras)
            {
                var cg = new GameObject(cd.name.Replace("PRV_", "VT_Ref_")); cg.transform.SetParent(camRoot);
                var cam = cg.AddComponent<Camera>(); cg.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
                cg.transform.position = (P * BM(cd.m) * P.inverse).GetColumn(3);
                cg.transform.rotation = Quaternion.LookRotation(Dir(cd.m, new Vector3(0, 0, -1)), Dir(cd.m, new Vector3(0, 1, 0)));
                bool square = cd.name.Contains("TopDown"); bool hero = cd.name.Contains("Hero");
                float aspect = square ? 1f : hero ? 1920f / 1200f : 16f / 9f;
                if (cd.type == "ORTHO") { cam.orthographic = true; cam.orthographicSize = cd.ortho * 0.5f / aspect; }
                else { float hf = 2f * Mathf.Atan(cd.sensor * 0.5f / cd.lens); cam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(hf * 0.5f) / aspect) * Mathf.Rad2Deg; }
                cam.nearClipPlane = 0.1f; cam.farClipPlane = 600f; cam.enabled = false;
            }
            // test-only player: production movement/animation scripts on a fresh copy of the wizard
            var player = new GameObject("VT_Player_Wizard_TestOnly");
            var spawn = B2U(1.6f, -10.2f, 0f); player.transform.position = spawn + Vector3.up * 1.0f;
            player.transform.rotation = Quaternion.LookRotation(B2U(0f, 5f, 0f) - spawn, Vector3.up);
            var cc = player.AddComponent<CharacterController>(); cc.height = 1.95f; cc.radius = 0.3f; cc.stepOffset = 0.3f; cc.slopeLimit = 45f; cc.center = new Vector3(0, 1.05f, 0);
            var wiz = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/WizardPolyArt/Prefabs/PolyArtWizardStandardMat.prefab"), player.transform);
            wiz.transform.localPosition = Vector3.zero; wiz.transform.localRotation = Quaternion.identity;
            foreach (var cap in wiz.GetComponents<Collider>()) Object.DestroyImmediate(cap);
            var anim = wiz.GetComponent<Animator>(); anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animation/PlayerAnimator.controller"); anim.applyRootMotion = false;
            var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
            var mainCam = camGo.AddComponent<Camera>(); mainCam.fieldOfView = 60f; mainCam.nearClipPlane = 0.1f; mainCam.farClipPlane = 600f;
            var acd = camGo.AddComponent<UniversalAdditionalCameraData>(); acd.renderPostProcessing = true; acd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.AddComponent<AudioListener>();
            var follow = camGo.AddComponent<CameraFollow>(); follow.target = player.transform; follow.distance = 6f; follow.height = 1.5f;
            camGo.transform.position = player.transform.position - player.transform.forward * 6f + Vector3.up * 3.5f;
            camGo.transform.LookAt(player.transform.position + Vector3.up * 1.5f);
            var pm = player.AddComponent<PlayerMovement>(); pm.cameraTransform = camGo.transform;
            var pa = player.AddComponent<PlayerAnimation>(); pa.animator = anim;
            player.AddComponent<VisualTestCursorLock>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            return "placed=" + placed + " missing=" + string.Join(",", missing) + " groups=" + groups.Count + " scene=" + ScenePath;
        }
    }
}
