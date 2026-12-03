using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Game.Simulation.Editor
{
    public static class LivingSettlementBuilder
    {
        private const string Source = "Assets/Game/Simulation/Scenes/V1_2_Settlement.unity";
        public const string ScenePath = "Assets/Game/Simulation/Scenes/V1_LivingSettlement.unity";
        public const string NavigationPath = "Assets/Game/Simulation/Scenes/V1_LivingSettlementNavigation.bytes";

        [MenuItem("Game/Simulation/Settlement/Open Living Settlement")]
        public static void Compose()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Save scene edits before composing the settlement.");
            var navigation = AssetDatabase.LoadAssetAtPath<TextAsset>(NavigationPath);
            _ = SettlementScenario.Read(navigation.bytes);
            if (!File.Exists(ScenePath) && !AssetDatabase.CopyAsset(Source, ScenePath))
                throw new IOException("Could not create a separate settlement scene.");
            var scene = EditorSceneManager.OpenScene(ScenePath);
            if (!scene.GetRootGameObjects().Any(root => root.GetComponent<R8Host>() != null))
            {
                var roots = scene.GetRootGameObjects();
                var research = roots.Select(root => root.GetComponent<V11Observer>()).Single(item => item != null);
                research.enabled = false;
                research.GetComponent<CharacterController>().enabled = false;
                var participant = research.gameObject.AddComponent<R7Player>();
                var camera = research.ViewCamera;
                research.gameObject.name = "Traveler";
                research.transform.rotation = Quaternion.identity;
                camera.transform.localRotation = Quaternion.identity;
                camera.transform.localPosition = new Vector3(0, 1.63f, 0);
                var canvas = roots.Select(root => root.GetComponentInChildren<Canvas>())
                    .First(item => item != null && item.renderMode == RenderMode.ScreenSpaceOverlay);
                foreach (var text in canvas.GetComponentsInChildren<TMP_Text>())
                    text.gameObject.SetActive(false);
                var rect = (RectTransform)canvas.transform;
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                    "Assets/Game/Simulation/Unity/UI/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
                var status = R6SceneBuilder.Panel(rect, font, "Traveler Status", new Vector2(0, 1),
                    new Vector2(20, -20), new Vector2(470, 170), 18);
                var context = R6SceneBuilder.Panel(rect, font, "Interaction", new Vector2(1, 1),
                    new Vector2(-20, -20), new Vector2(420, 270), 18);
                var controls = R6SceneBuilder.Panel(rect, font, "Settlement Controls", Vector2.zero,
                    new Vector2(20, 20), new Vector2(660, 112), 17);
                controls.text = "TAB  capture mouse   WASD  walk   E  gather / rest   I  pack   X  cancel\n" +
                    "L / K  depart / return   F5 / F9  save / load\n" +
                    "B / V  request / offer food   H / J  accept / decline help";
                var cross = R6SceneBuilder.Label(R6SceneBuilder.Rect(rect, "Aim", Vector2.one * 0.5f,
                    Vector2.one * 0.5f, Vector2.zero, new Vector2(28, 28)), font, 20,
                    TextAlignmentOptions.Center, Color.white);
                cross.text = "+";
                var host = new GameObject("Settlement Simulation Host").AddComponent<R8Host>();
                host.BindSettlement(navigation);
                var presentation = new GameObject("Settlement Presentation").AddComponent<R6World>();
                var marker = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Simulation/Scenes/R6Materials/Markers.mat");
                presentation.Bind(null, status, context, marker);
                presentation.BindHost(host);
                presentation.BindPlayer(participant);
                participant.Bind(camera, status, context);
                participant.BindLifecycle(host);
                EditorSceneManager.SaveScene(scene);
            }
            if (!EditorBuildSettings.scenes.Any(item => item.path == ScenePath))
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Append(new EditorBuildSettingsScene(ScenePath, true)).ToArray();
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Game/Simulation/Settlement/Bake Walkable Settlement")]
        public static void Bake()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Bake from saved scenes in Edit Mode.");

            bool opened = !SceneManager.GetSceneByPath(Source).isLoaded;
            var scene = opened ? EditorSceneManager.OpenScene(Source, OpenSceneMode.Additive)
                : SceneManager.GetSceneByPath(Source);
            var previousScene = SceneManager.GetActiveScene();
            try
            {
                SceneManager.SetActiveScene(scene);
                BakeGeometry(scene);
            }
            finally
            {
                if (previousScene != scene && previousScene.isLoaded)
                    SceneManager.SetActiveScene(previousScene);
                if (opened)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void BakeGeometry(Scene scene)
        {
            var sources = new List<NavMeshBuildSource>();
            var bounds = new Bounds(new Vector3(390, 24, 706), new Vector3(430, 55, 247));
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent<Terrain>(out var terrain))
                {
                    sources.Add(new NavMeshBuildSource
                    {
                        shape = NavMeshBuildSourceShape.Terrain,
                        sourceObject = terrain.terrainData,
                        transform = terrain.transform.localToWorldMatrix
                    });
                    continue;
                }
                if (root.name == "Placement Guides (Editor)")
                    continue;
                var parts = new List<NavMeshBuildSource>();
                NavMeshBuilder.CollectSources(root.transform, ~0, NavMeshCollectGeometry.PhysicsColliders, 0,
                    new List<NavMeshBuildMarkup>(), parts);
                sources.AddRange(parts.Where(part => part.component != null && part.component.gameObject.scene == scene &&
                    (part.shape == NavMeshBuildSourceShape.Terrain ||
                     (part.component is Collider collider && !collider.isTrigger && collider.bounds.Intersects(bounds)))));
            }

            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = 0.24f;
            settings.agentHeight = 1.68f;
            settings.agentClimb = 0.37f;
            settings.agentSlope = 45f;
            settings.overrideVoxelSize = true;
            settings.overrideTileSize = true;
            settings.tileSize = 1024;
            settings.minRegionArea = 0;
            foreach (float voxel in new[] { 0.09f, 0.10f, 0.08f, 0.11f })
            {
                settings.voxelSize = voxel;
                if (TryExport(scene, sources, bounds, settings))
                    return;
            }
            throw new InvalidOperationException("No bake covered all approved homes and stairs; see the anchor survey.");
        }

        private static bool TryExport(Scene scene, List<NavMeshBuildSource> sources, Bounds bounds, NavMeshBuildSettings settings)
        {
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data == null)
                throw new InvalidOperationException("No walkable data was baked from the approved collision geometry.");

            var instance = NavMesh.AddNavMeshData(data);
            try
            {
                var mesh = NavMesh.CalculateTriangulation();
                var vertices = mesh.vertices;
                // The triangulation may include collinear seam faces. They have no walkable
                // area. Removing them lets the Core join the overlapping edges on either side.
                var indices = WalkableIndices(vertices, mesh.indices);
                if (indices.Length == 0)
                    throw new InvalidOperationException("The settlement bake exported no walkable faces.");
                var map = new SettlementMap(vertices.Select(v => new System.Numerics.Vector3(v.x, v.y, v.z)).ToArray(), indices);
                var start = new Vector3(500, Terrain.activeTerrain.SampleHeight(new Vector3(500, 0, 700)), 700);
                var converted = new System.Numerics.Vector3(start.x, start.y, start.z);
                Directory.CreateDirectory("Logs/V1-Living");
                var unityFound = NavMesh.SamplePosition(start, out var unityHit, 5f, NavMesh.AllAreas);
                File.WriteAllText("Logs/V1-Living/bake.txt",
                    $"Square: {start}, native hit: {unityFound} {unityHit.position}, shapes: " +
                    string.Join(", ", sources.GroupBy(source => source.shape).Select(group => $"{group.Key}={group.Count()}")));
                if (!map.TryProject(converted, 1f, out var spawn))
                    throw new InvalidOperationException("No walkable settlement square.");
                var reached = new HashSet<int> { spawn.Surface };
                var search = new Queue<int>();
                search.Enqueue(spawn.Surface);
                while (search.Count > 0)
                {
                    int current = search.Dequeue();
                    foreach (int next in map.Connections(current))
                        if (reached.Add(next))
                            search.Enqueue(next);
                }
                File.AppendAllText("Logs/V1-Living/bake.txt",
                    $"\nCollider sources: {sources.Count}, faces: {map.Count}, square component: {reached.Count}\n");
                using var buffer = new MemoryStream();
                using var writer = new BinaryWriter(buffer);
                writer.Write(0x31534C56);
                writer.Write(vertices.Length);
                foreach (var vertex in vertices)
                {
                    writer.Write(vertex.x);
                    writer.Write(vertex.y);
                    writer.Write(vertex.z);
                }
                writer.Write(indices.Length);
                foreach (int index in indices)
                    writer.Write(index);
                if (!ExportAnchors(scene, map, reached, writer, settings.voxelSize))
                    return false;
                File.WriteAllBytes(NavigationPath, buffer.ToArray());
                AssetDatabase.ImportAsset(NavigationPath, ImportAssetOptions.ForceUpdate);
                return true;
            }
            finally
            {
                instance.Remove();
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        private static int[] WalkableIndices(Vector3[] vertices, int[] indices)
        {
            var result = new List<int>(indices.Length);
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = vertices[indices[i]];
                var b = vertices[indices[i + 1]] - a;
                var c = vertices[indices[i + 2]] - a;
                if (Mathf.Abs(b.x * c.z - c.x * b.z) <= 0.000001f)
                    continue;
                result.Add(indices[i]);
                result.Add(indices[i + 1]);
                result.Add(indices[i + 2]);
            }
            return result.ToArray();
        }

        private static bool ExportAnchors(Scene scene, SettlementMap map, HashSet<int> reached, BinaryWriter writer,
            float voxel)
        {
            var assembly = scene.GetRootGameObjects().Single(root => root.name == "Settlement Assembly").transform;
            var authored = scene.GetRootGameObjects().Single(root => root.name == "Director Authored Content");
            var groundTerrain = scene.GetRootGameObjects().Select(root => root.GetComponent<Terrain>()).First(item => item != null);
            var instances = assembly.Find("Editable prefab instances").Cast<Transform>().ToArray();
            var sample = authored.GetComponentsInChildren<Transform>().First(item =>
                PrefabUtility.IsAnyPrefabInstanceRoot(item.gameObject) &&
                Vector3.Distance(item.position, new Vector3(451, 18, 621)) < 4f);
            var rows = new List<string>();
            var homes = new List<SurfacePose[]>();
            var resources = new List<(WorldEntityKind Kind, int Id, SurfacePose Pose)>();

            Transform Building(string id) => id == "C02" ? sample :
                instances.Single(item => item.name.StartsWith(id + " - ", StringComparison.Ordinal));

            for (char row = 'A'; row <= 'C'; ++row)
            for (int number = 1; number <= 6; ++number)
            {
                string id = $"{row}{number:00}";
                var building = Building(id);
                var ground = UsablePoints(building, 0.1f, map, reached).Take(4).ToArray();
                var upper = id is "A02" or "B05"
                    ? UsablePoints(building, 3.1f, map, reached).Take(2).ToArray()
                    : Array.Empty<SurfacePose>();
                var entry = building.TransformPoint(0, 0, 7f);
                entry.y = groundTerrain.SampleHeight(entry) + groundTerrain.transform.position.y;
                bool exterior = map.TryProject(Numeric(entry), 0.8f, out var outside) && reached.Contains(outside.Surface);
                rows.Add($"{id} ground={ground.Length} upper={upper.Length} outside={exterior} native-ground={Native(building.TransformPoint(0, 0.1f, 0))} native-upper={Native(building.TransformPoint(0, 3.1f, 0))}");
                if (id == "A06" && ground.Length < 3)
                {
                    var target = building.TransformPoint(0, 0.1f, 0);
                    var path = new NavMeshPath();
                    NavMesh.SamplePosition(target, out var hit, 0.45f, NavMesh.AllAreas);
                    NavMesh.CalculatePath(new Vector3(500, 18.55f, 700), hit.position, NavMesh.AllAreas, path);
                    rows.AddRange(path.corners.Select(corner =>
                        $"A06 native corner {corner.ToString("F4")} exported=" +
                        (map.TryProject(Numeric(corner), 0.15f, out var pose) ? $"{pose.Surface}/{reached.Contains(pose.Surface)}" : "no")));
                }
                homes.Add(exterior ? upper.Concat(ground).Append(outside).ToArray() : Array.Empty<SurfacePose>());
            }

            void AddResource(WorldEntityKind kind, int id, string location, float floor)
            {
                var candidates = UsablePoints(Building(location), floor, map, reached).Take(1).ToArray();
                rows.Add($"{kind}/{id} {location} accessible={candidates.Length}");
                if (candidates.Length == 1)
                    resources.Add((kind, id, candidates[0]));
            }
            AddResource(WorldEntityKind.Food, 1, "Store1", 0.1f);
            AddResource(WorldEntityKind.Food, 2, "Store2", 0.1f);
            AddResource(WorldEntityKind.Fuel, 1, "Workshop1", 0.1f);
            AddResource(WorldEntityKind.Fuel, 2, "Workshop2", 0.1f);
            AddResource(WorldEntityKind.Rest, 100, "Hall", 0.1f);
            AddResource(WorldEntityKind.Rest, 101, "Lodging", 3.1f);
            var bridge = new Vector3(V11Layout.BridgeX, V11Layout.BridgeY, V11Layout.CrossingZ);
            rows.Add($"Bridge: {map.TryProject(Numeric(bridge), 0.8f, out var bridged) && reached.Contains(bridged.Surface)}, native={Native(bridge)}");
            var west = bridge - Vector3.right * 23;
            west.y = groundTerrain.SampleHeight(west) + groundTerrain.transform.position.y;
            bool westBank = map.TryProject(Numeric(west), 1f, out var westPose) && reached.Contains(westPose.Surface);
            rows.Add($"West bank: {westBank}");
            File.WriteAllLines(FormattableString.Invariant($"Logs/V1-Living/anchors-{voxel:F2}.txt"), rows);

            if (homes.Any(home => home.Length < 4) || resources.Count != 6 || !westBank ||
                !map.TryProject(Numeric(bridge), 0.8f, out bridged) || !reached.Contains(bridged.Surface) ||
                homes[1].Max(pose => pose.Point.Y) - homes[1].Min(pose => pose.Point.Y) < 2 ||
                homes[10].Max(pose => pose.Point.Y) - homes[10].Min(pose => pose.Point.Y) < 2)
                return false;
            File.WriteAllLines("Logs/V1-Living/anchors.txt", rows);
            writer.Write(homes.Count);
            foreach (var home in homes)
            {
                writer.Write(home.Length);
                foreach (var pose in home)
                    WritePose(writer, pose);
            }
            writer.Write(resources.Count);
            foreach (var (kind, id, pose) in resources)
            {
                writer.Write((int)kind);
                writer.Write(id);
                WritePose(writer, pose);
            }

            string Native(Vector3 target)
            {
                var origin = new Vector3(500, Terrain.activeTerrain.SampleHeight(new Vector3(500, 0, 700)), 700);
                var path = new NavMeshPath();
                if (!NavMesh.SamplePosition(target, out var hit, 0.45f, NavMesh.AllAreas))
                    return "missing";
                NavMesh.CalculatePath(origin, hit.position, NavMesh.AllAreas, path);
                return $"{path.status}/{hit.position.y:F2}";
            }
            return true;
        }

        private static IEnumerable<SurfacePose> UsablePoints(Transform building, float floor, SettlementMap map,
            HashSet<int> reached)
        {
            var chosen = new List<SurfacePose>();
            for (int z = -3; z <= 3; ++z)
            for (int x = -3; x <= 3; ++x)
            {
                var point = building.TransformPoint(x * 0.74f, floor, z * 0.74f);
                if (!map.TryProject(Numeric(point), 0.38f, out var pose) || !reached.Contains(pose.Surface) ||
                    chosen.Any(other => System.Numerics.Vector3.DistanceSquared(other.Point, pose.Point) < 0.8f))
                    continue;
                chosen.Add(pose);
                yield return pose;
            }
        }

        private static System.Numerics.Vector3 Numeric(Vector3 v) => new System.Numerics.Vector3(v.x, v.y, v.z);

        private static void WritePose(BinaryWriter writer, SurfacePose pose)
        {
            writer.Write(pose.Surface);
            writer.Write(pose.Point.X);
            writer.Write(pose.Point.Y);
            writer.Write(pose.Point.Z);
        }
    }
}
