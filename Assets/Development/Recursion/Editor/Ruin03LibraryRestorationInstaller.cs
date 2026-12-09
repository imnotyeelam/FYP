using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Fyp.Development.EnvironmentV2.Production;
using Fyp.Development.Story;

namespace Fyp.Development.Recursion.EditorTools
{
    /// <summary>Ruin III Phase 2 installer (Library Restoration). Rebuilds Region_Ruin03/R3_LibraryRestoration: twelve loose
    /// closed books scattered in front of their shelves (visual only: no colliders, non-static), reserved slots in the real
    /// gaps of the shelf meshes, camera shots and the formation pivot; wires the simulation and the StoryDirector. Existing
    /// environment objects are only referenced. Refuses Play Mode, a dirty scene or the wrong scene.</summary>
    public static class Ruin03LibraryRestorationInstaller
    {
        const string ScenePath = "Assets/Scenes/CozyWoodland_Production.unity";
        const string Mat = "Assets/Development/EnvironmentV2/Production/Materials/";
        const string GlowDir = "Assets/Development/Recursion/Materials";
        const string GlowMaterial = GlowDir + "/M_R3_RestorationGlow.mat";
        const string GlowTexture = GlowDir + "/T_R3_SoftBand.png";

        // Gaps measured from the shelf meshes (shelf-local x along the shelf, board-top y; the front is local -Z).
        sealed class Group { public string shelf; public Vector2 near; public float row, gapStart; public int count; }

        static readonly Group[] Groups =
        {
            // departure order: the side shelves first, then the two north shelves framed by the close shot
            new Group { shelf = "R3_Bookshelf_Tall_B", near = new Vector2(12.12f, -1489f), row = 2.25f, gapStart = .14f, count = 2 },
            new Group { shelf = "R3_Bookshelf_Tall_B", near = new Vector2(-12.12f, -1489f), row = 2.25f, gapStart = .14f, count = 2 },
            new Group { shelf = "R3_Bookshelf_Low_B", near = new Vector2(-11.55f, -1504.2f), row = .12f, gapStart = -.02f, count = 2 },
            new Group { shelf = "R3_Bookshelf_Mid_B", near = new Vector2(4.79f, -1482.84f), row = 1.48f, gapStart = .08f, count = 3 },
            new Group { shelf = "R3_Bookshelf_Mid_B", near = new Vector2(-4.79f, -1482.84f), row = 1.48f, gapStart = .08f, count = 3 },
        };

        // Dormant disorder, in book order: world (x, z), yaw; stacked = lies on the previous book. Prominent spots: beside the
        // arrival path, on the reading benches, on the grass flanking the platform and on the ritual platform itself.
        static readonly Vector3[] Scatter =
        {
            new Vector3(9.4f, 15f, -1505.9f), new Vector3(7f, 110f, -1500.5f),
            new Vector3(-7.2f, -30f, -1500f), new Vector3(-6.6f, 70f, -1502.4f),
            new Vector3(-9.4f, 10f, -1505.95f), new Vector3(-10.2f, 45f, -1503.6f),
            new Vector3(2.6f, 30f, -1493.2f), new Vector3(2.3f, 100f, -1509.5f), new Vector3(2.3f, 72f, -1509.5f),
            new Vector3(-2.8f, -20f, -1493.6f), new Vector3(-2f, 60f, -1507.6f), new Vector3(-2f, 135f, -1507.6f),
        };
        static readonly bool[] Stacked = { false, false, false, false, false, false, false, false, true, false, false, true };

        static readonly string[] Covers = { "M_CW_Mushroom_Cap", "M_CW_Flower_Blue", "M_CW_Leaf_B", "M_CW_Rune_Band_Amber", "M_CW_Flower_Pink", "M_CW_Wood_Dark" };
        static readonly float[] Heights = { .50f, .46f, .54f, .48f, .48f, .46f, .52f, .49f, .55f, .48f, .50f, .45f };
        static readonly float[] Thick = { .10f, .12f, .09f, .13f, .11f, .10f, .115f, .125f, .095f, .11f, .12f, .10f };
        const float Depth = .34f;   // shelf interior is ~.42 deep; rows leave >= .6 clearance (low shelf bottom row: books capped at .48)

        [MenuItem("Tools/FYP/Ruin III/Install Library Restoration (Phase 2)")]
        static void Menu() => Debug.Log(Install());

        public static string Install()
        {
            if (Application.isPlaying) return "Refused: exit Play Mode first.";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) return "Refused: active scene is " + scene.path;
            if (scene.isDirty) return "Refused: scene has unsaved changes.";
            var region = GameObject.Find("Region_Ruin03");
            var env = region != null ? region.transform.Find("Environment") : null;
            var sim = Object.FindFirstObjectByType<Ruin03CrystalSimulation>(FindObjectsInactive.Include);
            var director = Object.FindFirstObjectByType<StoryDirector>(FindObjectsInactive.Include);
            var ambient = region != null ? region.GetComponentInChildren<AmbientMotionGroup>(true) : null;
            var wave = EnsureGlowMaterial();
            if (env == null || sim == null || sim.platformCentre == null || director == null || ambient == null || wave == null)
                return "Refused: Ruin III environment, simulation, StoryDirector, ambient motion or wave material missing.";
            var library = env.Find("R3_Library"); var ritual = env.Find("R3_Ritual"); var magic = env.Find("R3_Magic");
            if (library == null || ritual == null || magic == null) return "Refused: R3_Library / R3_Ritual / R3_Magic missing.";
            var log = new StringBuilder();

            var old = region.transform.Find("R3_LibraryRestoration");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var root = new GameObject("R3_LibraryRestoration").transform;
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Ruin III library restoration");
            root.SetParent(region.transform, false);
            var booksRoot = Child(root, "LooseBooks"); var slotsRoot = Child(root, "BookSlots"); var shotsRoot = Child(root, "Shots");
            var pivot = Child(root, "FormationPivot");
            Vector3 c = sim.platformCentre.position;
            pivot.position = new Vector3(c.x, 5.2f, c.z);

            var restoration = root.gameObject.AddComponent<Ruin03LibraryRestoration>();
            var books = new List<Ruin03LibraryRestoration.LooseBook>();
            int index = 0;
            foreach (var g in Groups)
            {
                var shelf = library.Cast<Transform>().Where(t => t.name.StartsWith(g.shelf))
                    .OrderBy(t => (new Vector2(t.position.x, t.position.z) - g.near).sqrMagnitude).FirstOrDefault();
                if (shelf == null || (new Vector2(shelf.position.x, shelf.position.z) - g.near).magnitude > 1f) return "Refused: shelf " + g.shelf + " near " + g.near + " not found.";
                float x = g.gapStart + .012f;
                Vector3 lastGround = Vector3.zero; float lastThick = 0f;
                for (int k = 0; k < g.count; k++, index++)
                {
                    float h = Heights[index % Heights.Length], th = Thick[index % Thick.Length];
                    if (g.row < .5f) h = Mathf.Min(h, .48f);
                    var book = BuildBook(booksRoot, index, h, th);
                    var slot = Child(slotsRoot, "Slot_" + (index + 1).ToString("00") + "_" + shelf.name.Replace(".R3", ""));
                    slot.SetPositionAndRotation(shelf.TransformPoint(new Vector3(x + th / 2f, g.row + h / 2f + .004f, -.25f + Depth / 2f + .006f)), shelf.rotation);
                    x += th + .006f;

                    var s = Scatter[index];
                    bool stack = Stacked[index];
                    Vector3 xz = new Vector3(s.x, 0f, s.z);
                    Vector3 ground;
                    if (stack) ground = lastGround + Vector3.up * lastThick;
                    else if (!Ground(xz, out ground)) return "Refused: no ground under scatter point " + xz;
                    // lying on its cover (thickness axis up) at a loose angle
                    var rot = Quaternion.Euler(0f, s.y, 0f) * Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(Random(index) * 6f - 3f, 0f, 0f);
                    var pos = ground + Vector3.up * (th / 2f + .003f);
                    book.SetPositionAndRotation(pos, rot);
                    lastGround = ground; lastThick = th;
                    books.Add(new Ruin03LibraryRestoration.LooseBook { book = book, slot = slot, scatterPosition = pos, scatterRotation = rot });
                    log.AppendLine($"  book {index + 1}: {shelf.name} row {g.row:F2} slot {slot.position:F2}  scatter {pos:F2}");
                }
            }

            restoration.cam = sim.cam; restoration.platformCentre = sim.platformCentre; restoration.effects = sim.effects;
            restoration.books = books.ToArray();
            restoration.lateGroupStart = 6;
            restoration.floatingBooks = magic.Cast<Transform>().Where(t => t.name.StartsWith("R3_Book_Open")).ToArray();
            restoration.ambient = ambient;
            restoration.formationPivot = pivot;
            var inner = ritual.Find("R3_Platform_RuneRing_Inner"); var outer = ritual.Find("R3_Platform_RuneRing_Outer");
            restoration.ringRenderers = new[] { inner, outer }.Where(t => t != null).SelectMany(t => t.GetComponentsInChildren<Renderer>(true)).ToArray();
            var ringSet = new HashSet<Renderer>(restoration.ringRenderers);
            restoration.runeRenderers = env.GetComponentsInChildren<Renderer>(true)
                .Where(r => !ringSet.Contains(r) && !r.transform.IsChildOf(library) &&
                            (r.name.Contains("Rune") || (r.transform.parent != null && r.transform.parent.name.Contains("Rune")))).ToArray();
            restoration.waveMaterial = wave;
            restoration.shots = new[]
            {
                // inside the entrance gate (its lintel blocks anything further south)
                Shot(shotsRoot, "Shot1_Wave", 2.0f, new Vector3(0f, 7.6f, -1508.8f), new Vector3(0f, .6f, -1494.5f)),
                Shot(shotsRoot, "Shot2_WaveDrift", 3.3f, new Vector3(1f, 8f, -1508.2f), new Vector3(0f, .6f, -1494.5f)),
                Shot(shotsRoot, "Shot3_Swirl", 4.6f, new Vector3(-6f, 4f, -1505f), new Vector3(0f, 3f, -1495.5f)),
                Shot(shotsRoot, "Shot4_SwirlDrift", 8.4f, new Vector3(-4.6f, 4.6f, -1506.5f), new Vector3(.5f, 3f, -1495f)),
                Shot(shotsRoot, "Shot5_Shelves", 9.6f, new Vector3(0f, 6.8f, -1493f), new Vector3(0f, 1.6f, -1483.5f)),
                Shot(shotsRoot, "Shot6_ShelvesPush", 12.4f, new Vector3(0f, 6.2f, -1491.8f), new Vector3(0f, 1.6f, -1483.5f)),
                Shot(shotsRoot, "Shot7_Formation", 13.8f, new Vector3(0f, 5.4f, -1505.5f), new Vector3(0f, 4.8f, -1494.5f)),
                Shot(shotsRoot, "Shot8_Restored", 17f, new Vector3(0f, 8.2f, -1509f), new Vector3(0f, 3.4f, -1493.5f)),
            };
            EditorUtility.SetDirty(restoration);

            Undo.RecordObject(sim, "Ruin III restoration link"); sim.restoration = restoration; EditorUtility.SetDirty(sim);
            Undo.RecordObject(director, "Ruin III restoration link"); director.ruin3Restoration = restoration; EditorUtility.SetDirty(director);

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            return $"Ruin III Library Restoration installed: books={books.Count} floating={restoration.floatingBooks.Length} rings={restoration.ringRenderers.Length} " +
                   $"runes={restoration.runeRenderers.Length} shots={restoration.shots.Length}; saved={saved}\n" + log;
        }

        /// <summary>Additive two-sided glow for the wave lines and book trails (URP Particles/Unlit + a soft band texture).</summary>
        static Material EnsureGlowMaterial()
        {
            if (!AssetDatabase.IsValidFolder(GlowDir)) AssetDatabase.CreateFolder("Assets/Development/Recursion", "Materials");
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(GlowTexture) == null)
            {
                var tex = new Texture2D(4, 64, TextureFormat.RGBA32, false);
                for (int y = 0; y < 64; y++)
                {
                    float d = ((y + .5f) / 64f - .5f) / .5f, a = Mathf.Clamp01(Mathf.Exp(-d * d * 4.5f) * 1.08f - .04f);
                    for (int x = 0; x < 4; x++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                System.IO.File.WriteAllBytes(GlowTexture, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(GlowTexture);
                var imp = (TextureImporter)AssetImporter.GetAtPath(GlowTexture);
                imp.wrapMode = TextureWrapMode.Clamp; imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
                imp.textureCompression = TextureImporterCompression.Uncompressed; imp.SaveAndReimport();
            }
            var m = AssetDatabase.LoadAssetAtPath<Material>(GlowMaterial);
            if (m != null) return m;
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) return null;
            m = new Material(shader);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(GlowTexture));
            m.SetColor("_BaseColor", new Color(2.4f, 1.7f, .55f, 1f));
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 2f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = 3000;
            AssetDatabase.CreateAsset(m, GlowMaterial);
            return m;
        }

        static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); return t;
        }

        static Ruin03LibraryRestoration.Shot Shot(Transform parent, string name, float at, Vector3 pos, Vector3 look)
        {
            var t = Child(parent, name); t.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
            return new Ruin03LibraryRestoration.Shot { pose = t, at = at };
        }

        static float Random(int i) { uint h = (uint)(i * 2654435761u); return (h % 1000u) / 1000f; }

        static bool Ground(Vector3 xz, out Vector3 point)
        {
            point = xz;
            var hits = Physics.RaycastAll(new Vector3(xz.x, xz.y + 8f, xz.z), Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore);
            if (hits.Length == 0) return false;
            point = hits.OrderBy(h => h.distance).First().point;
            return true;
        }

        /// <summary>Closed book: two cover boards, spine (local -Z, faces out of the shelf), page block and a gold band. No colliders.</summary>
        static Transform BuildBook(Transform parent, int i, float h, float th)
        {
            var root = new GameObject("R3_LooseBook_" + (i + 1).ToString("00")).transform;
            root.SetParent(parent, false);
            var cover = AssetDatabase.LoadAssetAtPath<Material>(Mat + Covers[i % Covers.Length] + ".mat");
            var pages = AssetDatabase.LoadAssetAtPath<Material>(Mat + "M_CW_Flower_White.mat");
            var band = AssetDatabase.LoadAssetAtPath<Material>(Mat + (Covers[i % Covers.Length] == "M_CW_Rune_Band_Amber" ? "M_CW_Wood_Dark" : "M_CW_Rune_Band_Amber") + ".mat");
            const float board = .012f;
            Box(root, "CoverL", new Vector3(-th / 2f + board / 2f, 0f, 0f), new Vector3(board, h, Depth), cover);
            Box(root, "CoverR", new Vector3(th / 2f - board / 2f, 0f, 0f), new Vector3(board, h, Depth), cover);
            Box(root, "Spine", new Vector3(0f, 0f, -Depth / 2f + .007f), new Vector3(th, h, .014f), cover);
            Box(root, "Pages", new Vector3(0f, 0f, .006f), new Vector3(th - 2f * board, h - .022f, Depth - .026f), pages);
            Box(root, "BandTop", new Vector3(0f, h * .3f, -Depth / 2f + .004f), new Vector3(th + .004f, .028f, .012f), band);
            Box(root, "BandLow", new Vector3(0f, -h * .3f, -Depth / 2f + .004f), new Vector3(th + .004f, .028f, .012f), band);
            return root;
        }

        static void Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
        }
    }
}
