using System.Collections.Generic;
using Fyp.Development.Recursion;
using Fyp.Development.Story;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace Fyp.Development.Wayfinding.EditorTools
{
    /// <summary>
    /// Creates or updates the Main Hub objective trail in the open production scene (Undo-able; does not save the scene).
    /// Builds a Hub-only NavMesh (bounds below; nothing outside the Hub) from the existing non-trigger colliders plus the
    /// hub heightfield, using the player's size, slope and step limits, and stores it as an asset. Terrain, paths and
    /// environment are only read. The scene keeps no baked navigation data; TrailNavRegion loads the asset at runtime.
    /// Re-run after changing hub colliders. Another region: same pattern with its own bounds, asset and destinations.
    /// </summary>
    public static class HubTrailInstaller
    {
        const string RootPath = "Production_Gameplay";
        const string TrailName = "Hub_ObjectiveTrail";
        const string MotesMaterial = "Assets/Hovl Studio/HSFiles/Materials/Point11bcg.mat";   // Ruin III gate motes
        const string NavMeshAsset = "Assets/Development/Wayfinding/HubTrailNavMesh.asset";
        const string HubGround = "P4_COL_Terrain_Walkable_Heightfield";
        static readonly Bounds HubBounds = new Bounds(new Vector3(0f, 8f, 0f), new Vector3(150f, 40f, 150f));

        // destination id (StoryDirector.TrailDestination), ground point within interaction range, arrival radius
        static readonly (string, float, float, float)[] Destinations =
        {
            ("Portal", 0f, -7.5f, 4f), ("Ruin1", 2.6f, -51f, 2.5f), ("Ruin2", -42.5f, -25.2f, 2.5f),
            ("Ruin3", 45.3f, 5.8f, 2.5f), ("AncientTree", 29f, -30f, 4f),
        };

        [MenuItem("Tools/FYP/Wayfinding/Install Hub Objective Trail")]
        static void Menu() => Debug.Log(Install());

        public static string Install()
        {
            var root = GameObject.Find(RootPath);
            var story = Object.FindFirstObjectByType<StoryDirector>(FindObjectsInactive.Include);
            var gate3 = GameObject.Find(RootPath + "/Hub_Ruin03_Gateway");
            var ruin3Gate = gate3 != null ? gate3.GetComponent<Ruin03TravelStone>() : null;
            var ground = GameObject.Find(HubGround);
            if (root == null || story == null || story.player == null || ruin3Gate == null || ground == null)
                return "Hub trail: missing Production_Gameplay, StoryDirector/player, Hub_Ruin03_Gateway or hub ground; nothing changed.";
            const string U = "Install Hub Objective Trail";

            var data = BuildHubNavMesh(story.player, ground.GetComponent<TerrainCollider>(), out int sourceCount);

            var trailT = root.transform.Find(TrailName);
            if (trailT == null)
            {
                var go = new GameObject(TrailName);
                Undo.RegisterCreatedObjectUndo(go, U);
                go.transform.SetParent(root.transform, false);
                trailT = go.transform;
            }
            var ps = trailT.GetComponent<ParticleSystem>();
            if (ps == null) ps = Undo.AddComponent<ParticleSystem>(trailT.gameObject);
            Undo.RecordObject(ps, U);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.duration = 5f;
            main.startLifetime = 10f; main.startSpeed = 0f; main.startSize = .34f;
            main.maxParticles = 48; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var psr = trailT.GetComponent<ParticleSystemRenderer>();
            Undo.RecordObject(psr, U);
            psr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MotesMaterial);
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; psr.receiveShadows = false;
            psr.maxParticleSize = 1f;

            // The earlier authored waypoint network (HubRoute) is replaced by the NavMesh region.
            var oldRoute = trailT.Find("HubRoute");
            if (oldRoute != null) Undo.DestroyObjectImmediate(oldRoute.gameObject);

            var regionT = trailT.Find("HubNav");
            if (regionT == null)
            {
                var go = new GameObject("HubNav");
                Undo.RegisterCreatedObjectUndo(go, U);
                go.transform.SetParent(trailT, false);
                regionT = go.transform;
            }
            var region = regionT.GetComponent<TrailNavRegion>();
            if (region == null) region = Undo.AddComponent<TrailNavRegion>(regionT.gameObject);
            Undo.RecordObject(region, U);
            region.regionId = "Hub";
            region.navMesh = data;
            region.destinations = new TrailNavRegion.Destination[Destinations.Length];
            for (int i = 0; i < Destinations.Length; i++)
            {
                var (id, x, z, radius) = Destinations[i];
                string name = "Dest_" + id;
                var p = regionT.Find(name);
                if (p == null)
                {
                    var go = new GameObject(name);
                    Undo.RegisterCreatedObjectUndo(go, U);
                    go.transform.SetParent(regionT, false);
                    p = go.transform;
                }
                Undo.RecordObject(p, U);
                p.position = new Vector3(x, GroundY(x, z, story.player), z);
                region.destinations[i] = new TrailNavRegion.Destination
                { id = id, point = p, arriveRadius = radius, gate = id == "Ruin3" ? ruin3Gate : null };
            }
            EditorUtility.SetDirty(region);

            var trail = trailT.GetComponent<ObjectiveTrail>();
            if (trail == null) trail = Undo.AddComponent<ObjectiveTrail>(trailT.gameObject);
            Undo.RecordObject(trail, U);
            trail.story = story; trail.player = story.player; trail.regions = new[] { region };
            EditorUtility.SetDirty(trail); EditorUtility.SetDirty(ps); EditorUtility.SetDirty(psr);
            EditorSceneManager.MarkSceneDirty(root.scene);
            return $"Hub trail installed: NavMesh from {sourceCount} colliders -> {NavMeshAsset}; {Destinations.Length} destinations (scene not saved).";
        }

        /// <summary>Hub-only NavMesh using the player's CharacterController limits (radius 0.3 + margin, slope 45, step 0.3).</summary>
        static NavMeshData BuildHubNavMesh(Transform player, TerrainCollider hubGround, out int sourceCount)
        {
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(HubBounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            sources.RemoveAll(s => s.component is Collider c && (c.isTrigger || c.transform.IsChildOf(player)));
            // The hub heightfield is a bare TerrainCollider (no Terrain component), which the collector skips.
            if (hubGround != null && hubGround.terrainData != null)
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Terrain, sourceObject = hubGround.terrainData,
                    transform = Matrix4x4.TRS(hubGround.transform.position, Quaternion.identity, Vector3.one), area = 0,
                });
            sourceCount = sources.Count;

            var settings = NavMesh.GetSettingsByID(0);   // copy; project navigation settings are not changed
            settings.agentRadius = .4f; settings.agentHeight = 1.9f; settings.agentSlope = 45f; settings.agentClimb = .35f;
            settings.overrideVoxelSize = true; settings.voxelSize = .15f;
            settings.overrideTileSize = true; settings.tileSize = 128;
            var built = NavMeshBuilder.BuildNavMeshData(settings, sources, HubBounds, Vector3.zero, Quaternion.identity);
            built.name = "HubTrailNavMesh";

            var existing = AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAsset);
            if (existing == null) { AssetDatabase.CreateAsset(built, NavMeshAsset); existing = built; }
            else { EditorUtility.CopySerialized(built, existing); Object.DestroyImmediate(built); EditorUtility.SetDirty(existing); }
            AssetDatabase.SaveAssets();
            return existing;
        }

        static float GroundY(float x, float z, Transform player)
        {
            float best = 0f; bool found = false;
            foreach (var h in Physics.RaycastAll(new Vector3(x, 40f, z), Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (player != null && h.collider.transform.IsChildOf(player)) continue;
                if (!found || h.point.y > best) { best = h.point.y; found = true; }
            }
            return best;
        }
    }
}
