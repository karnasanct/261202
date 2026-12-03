using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Game.Simulation.Editor
{
    public static partial class V12SettlementAssembly
    {
        private const string Prefabs = "Assets/Game/Environment/Architecture/Prefabs/";
        private const string Sample = "Assets/Game/Simulation/Scenes/V1_2_SampleHouse/Sample House C02.prefab";
        private const string Folder = "Assets/Game/Simulation/Scenes/V1_2_SettlementData";
        private const string RootName = "Settlement Assembly";
        private const string C02 = "Sample House C02";
        public const string Evidence = "Logs/V1.2c";
        private static readonly (string Id, string Type)[] Schedule =
        {
            ("A01","Gable"), ("A02","Townhouse"), ("A03","Hearth"),
            ("A04","Gable"), ("A05","Longhouse"), ("A06",C02),
            ("B01",C02), ("B02","Hearth"), ("B03","Longhouse"),
            ("B04","Gable"), ("B05","Townhouse"), ("B06","Gable"),
            ("C01","Gable"), ("C02",C02), ("C03","Hearth"),
            ("C04","Gable"), ("C05","Longhouse"), ("C06",C02),
            ("Hall","Hall"), ("Lodging","Lodging"), ("Workshop1","Workshop"),
            ("Workshop2","Workshop"), ("Store1","Store"), ("Store2","Store"),
        };
        private static readonly Dictionary<string, (float Width, float Depth, float Door, float Base)> Dimensions = new()
        {
            ["Hearth"] = (7,7.8f,-1,0.205f), ["Gable"] = (7.8f,7.8f,0,0.205f),
            [C02] = (8,8,-1,0.430f), ["Longhouse"] = (9,7.8f,1.9f,0.205f),
            ["Townhouse"] = (8.8f,7.8f,-1,0.205f), ["Lodging"] = (13.8f,11.8f,-0.65f,0.205f),
            ["Workshop"] = (11.8f,9.8f,0,0.205f), ["Store"] = (9.8f,9.8f,-0.9f,0.205f),
            ["Hall"] = (11.8f,9.8f,0,0.205f),
        };

        [MenuItem("Game/Simulation/V1.2/Assemble Settlement Once")]
        public static void Assemble()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Use Edit Mode.");
            if (Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("The Director must save the open scene edits first.");
            var scene = SceneManager.GetActiveScene();
            if (scene.path != V12PlacementGuides.ScenePath)
                scene = EditorSceneManager.OpenScene(V12PlacementGuides.ScenePath);
            var roots = scene.GetRootGameObjects();
            if (roots.Any(item => item.name == RootName))
                throw new InvalidOperationException("The assembly already exists. Edit its prefab instances directly.");
            var terrain = roots.Select(item => item.GetComponent<Terrain>()).First(item => item != null);
            var guides = roots.Single(item => item.name == "Placement Guides (Editor)").transform;
            var authored = roots.Single(item => item.name == "Director Authored Content");
            var savedSample = authored.GetComponentsInChildren<Transform>().FirstOrDefault(item =>
                PrefabUtility.IsAnyPrefabInstanceRoot(item.gameObject) &&
                PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(item.gameObject) == Sample &&
                Vector2.Distance(Plan(item.position), Plan(guides.Find("C02").position)) < 3f);
            var reserved = ExistingBuildings(roots, authored, savedSample).ToList();
            var assembly = new GameObject(RootName).transform;
            var structures = Group(assembly, "Editable prefab instances");
            var surfaces = Group(assembly, "Local routes and foundation infill");
            var placed = new List<Placement>();
            var paths = MainPaths();
            var foundation = new Surface();
            var conflicts = new List<string>();
            try
            {
                foreach (var (id, type) in Schedule)
                {
                    Transform guide = guides.Find(id);
                    if (guide == null)
                        throw new InvalidOperationException("Missing approved anchor " + id);
                    Transform building;
                    bool retained = id == "C02" && savedSample != null;
                    if (retained)
                        building = savedSample;
                    else
                    {
                        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(type == C02 ? Sample : Prefabs + type + ".prefab");
                        if (prefab == null)
                            throw new InvalidOperationException("Missing approved prefab " + type);
                        building = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).transform;
                        building.SetParent(structures, true);
                        building.SetPositionAndRotation(guide.position, guide.rotation);
                        building.name = id + " - " + type;
                    }

                    Bounds extents = BoundsOf(building);
                    Rect footprint = Rect.MinMaxRect(extents.min.x, extents.min.z, extents.max.x, extents.max.z);
                    if (!retained && reserved.Any(taken => taken.Bounds.Overlaps(footprint)))
                    {
                        var obstruction = reserved.First(taken => taken.Bounds.Overlaps(footprint));
                        conflicts.Add($"{id},{obstruction.Name}");
                        Object.DestroyImmediate(building.gameObject);
                        continue;
                    }
                    var dimensions = Dimensions[type];
                    if (Vector3.Dot(building.forward, guide.forward) < 0.999f)
                    {
                        if (retained)
                            conflicts.Add($"{id},retained front differs from guide");
                    }
                    var bed = SurveyGround(terrain, building, dimensions.Width, dimensions.Depth);
                    float floor = FloorOffset(building, type);
                    if (!retained)
                        building.position += Vector3.up * (bed.Max + 0.03f - building.position.y - floor);
                    Vector3 door = building.TransformPoint(dimensions.Door, floor, dimensions.Depth / 2f);
                    var branch = AddDoorRoute(paths, id, door, building.forward);
                    AddFoundation(foundation, terrain, building, dimensions.Width, dimensions.Depth,
                        building.position.y - dimensions.Base + 0.015f);
                    reserved.Add((building.name, footprint));
                    placed.Add(new Placement(id, type, building, retained, footprint, door, branch, bed));
                }

                if (!AssetDatabase.IsValidFolder(Folder))
                    AssetDatabase.CreateFolder("Assets/Game/Simulation/Scenes", "V1_2_SettlementData");
                var roadMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                    "Assets/Game/Simulation/Scenes/V1_1_Data/Deck and Portal.mat");
                var stone = AssetDatabase.LoadAssetAtPath<Material>(
                    "Assets/Game/Simulation/Scenes/V1_2_SampleHouse/Stone.mat");
                StoreMesh(surfaces, "Local lanes and threshold approaches", BuildPaths(terrain, paths, placed),
                    roadMaterial, true);
                StoreMesh(surfaces, "Terrain-fitted foundation infill", foundation, stone, false);
                Physics.SyncTransforms();
                WriteSurvey(terrain, placed, conflicts);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new IOException("The settlement scene could not be saved.");
                AssetDatabase.SaveAssets();
                Selection.activeTransform = assembly;
                SceneView.lastActiveSceneView?.LookAt(new Vector3(500, 19, 700),
                    Quaternion.Euler(88, 0, 0), 152, true, true);
            }
            catch
            {
                Object.DestroyImmediate(assembly.gameObject);
                throw;
            }
        }

        private static IEnumerable<(string Name, Rect Bounds)> ExistingBuildings(GameObject[] roots,
            GameObject authored, Transform savedSample)
        {
            foreach (var child in roots.Select(item => item.transform)
                .Where(item => item.name != "Placement Guides (Editor)" && item.name != "Director Authored Content")
                .Concat(authored.transform.Cast<Transform>()))
            {
                if (child == savedSample || child.GetComponent<Terrain>() != null)
                    continue;
                if (!child.GetComponentsInChildren<MeshRenderer>().Any())
                    continue;
                var bounds = BoundsOf(child);
                yield return (child.name, Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z));
            }
        }

        private static Bounds BoundsOf(Transform item)
        {
            var meshes = item.GetComponentsInChildren<MeshRenderer>();
            Bounds bounds = meshes.First().bounds;
            foreach (var mesh in meshes.Skip(1))
                bounds.Encapsulate(mesh.bounds);
            return bounds;
        }

        private static float FloorOffset(Transform building, string type)
        {
            var deck = type == C02
                ? building.Find("Stone footing and continuous walking surface").GetComponent<BoxCollider>()
                : building.Find("Ground floor/Ground deck/Continuous floor support").GetComponent<BoxCollider>();
            return deck.transform.TransformPoint(deck.center + Vector3.up * (deck.size.y / 2f)).y
                - building.position.y;
        }

        public static void RefreshApproaches()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != V12PlacementGuides.ScenePath || scene.isDirty || EditorApplication.isPlaying)
                throw new InvalidOperationException("Open the saved settlement in Edit Mode.");
            var assembly = GameObject.Find(RootName).transform;
            var guides = GameObject.Find("Placement Guides (Editor)").transform;
            var terrain = Terrain.activeTerrain;
            var structures = assembly.Find("Editable prefab instances");
            var surfaces = assembly.Find("Local routes and foundation infill");
            var paths = MainPaths();
            var placements = new List<Placement>();
            foreach (var (id, type) in Schedule)
            {
                Transform building = id == "C02"
                    ? GameObject.Find("Director Authored Content").transform.Find(C02)
                    : structures.Find(id + " - " + type);
                if (building == null)
                    continue;
                var dimensions = Dimensions[type];
                var bounds = BoundsOf(building);
                var plan = Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
                var door = building.TransformPoint(dimensions.Door, FloorOffset(building, type), dimensions.Depth / 2f);
                var ramp = AddDoorRoute(paths, id, door, building.forward);
                placements.Add(new Placement(id, type, building, id == "C02", plan, door, ramp,
                    SurveyGround(terrain, building, dimensions.Width, dimensions.Depth)));
            }
            var material = surfaces.Find("Local lanes and threshold approaches").GetComponent<MeshRenderer>().sharedMaterial;
            StoreMesh(surfaces, "Local lanes and threshold approaches", BuildPaths(terrain, paths, placements), material, true);
            Physics.SyncTransforms();
            var conflicts = File.ReadAllLines(Path.Combine(Evidence, "conflicts.csv")).Skip(1).ToList();
            WriteSurvey(terrain, placements, conflicts);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        private static Transform Group(Transform parent, string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        private static (float Min, float Max) SurveyGround(Terrain terrain, Transform root, float width, float depth)
        {
            float min = float.PositiveInfinity;
            float max = float.NegativeInfinity;
            for (int row = 0; row <= 16; row++)
            for (int col = 0; col <= 16; col++)
            {
                float y = Ground(terrain, Plan(root.TransformPoint((col / 16f - 0.5f) * width, 0,
                    (row / 16f - 0.5f) * depth)));
                min = Mathf.Min(min, y);
                max = Mathf.Max(max, y);
            }
            return (min, max);
        }

        private static void AddFoundation(Surface mesh, Terrain terrain, Transform root, float w, float d, float y)
        {
            float x = w / 2 - 0.015f, z = d / 2 - 0.015f;
            var corners = new[] { new Vector2(-x,-z), new Vector2(-x,z), new Vector2(x,z), new Vector2(x,-z) };
            for (int edge = 0; edge < 4; edge++)
            {
                Vector2 start = Plan(root.TransformPoint(corners[edge].x, 0, corners[edge].y));
                Vector2 end = Plan(root.TransformPoint(corners[(edge + 1) % 4].x, 0, corners[(edge + 1) % 4].y));
                for (int i = 0; i < 16; i++)
                {
                    Vector2 a = Vector2.Lerp(start, end, i / 16f);
                    Vector2 b = Vector2.Lerp(start, end, (i + 1) / 16f);
                    float lowA = Mathf.Min(y, Ground(terrain, a) - 0.045f);
                    float lowB = Mathf.Min(y, Ground(terrain, b) - 0.045f);
                    if (y - Mathf.Min(lowA, lowB) < 0.02f)
                        continue;
                    mesh.Quad(At(a, lowA), At(b, lowB), At(b, y), At(a, y));
                }
            }
        }

        private static List<Rect> MainPaths() => new()
        {
            Rect.MinMaxRect(418,763.5f,585,766.5f),
            Rect.MinMaxRect(418,633.5f,500,636.5f),
            Rect.MinMaxRect(500,635.5f,604,639.5f),
            Rect.MinMaxRect(458.9f,699,461.1f,722),
            Rect.MinMaxRect(439.9f,589,442.1f,635),
            Rect.MinMaxRect(440,589,451,591),
        };

        private static Vector2 AddDoorRoute(List<Rect> paths, string id, Vector3 door, Vector3 forward)
        {
            float laneZ = id[0] == 'A' || id.Length == 3 && id[0] == 'B' ? 765f :
                id.Length == 3 && id[0] == 'C' ? 635f :
                id == "Hall" || id == "Lodging" ? 700f : 637.5f;
            float north = Mathf.Sign(forward.z);
            float endRamp = door.z + north * Mathf.Min(3f, Mathf.Abs(laneZ - door.z) - 0.5f);
            paths.Add(Rect.MinMaxRect(door.x - 0.85f, Mathf.Min(door.z, laneZ), door.x + 0.85f,
                Mathf.Max(door.z, laneZ)));
            return new Vector2(door.x, endRamp);
        }

        private static Surface BuildPaths(Terrain terrain, List<Rect> paths, List<Placement> sites)
        {
            float[] xs = Grid(paths.SelectMany(r => new[] { r.xMin, r.xMax }));
            float[] zs = Grid(paths.SelectMany(r => new[] { r.yMin, r.yMax })
                .Concat(sites.Select(site => site.RampEnd.y)));
            var mesh = new Surface();
            var heights = new Dictionary<Vector2, float>();
            Vector3 Vertex(float x, float z)
            {
                var p = new Vector2(x, z);
                if (!heights.TryGetValue(p, out float y))
                {
                    y = Ground(terrain, p) + 0.029f;
                    foreach (var site in sites)
                    {
                        float t = (z - site.Door.z) / (site.RampEnd.y - site.Door.z);
                        if (t < -0.001f || t > 1.001f || Mathf.Abs(x - site.Door.x) > 0.851f)
                            continue;
                        float flat = site.Type == C02 ? 0.77f : site.Type is "Hall" or "Store" ? 0.94f : 0.54f;
                        float span = Mathf.Abs(site.RampEnd.y - site.Door.z);
                        float progress = Mathf.InverseLerp(flat, span, t * span);
                        float ramp = Mathf.Lerp(site.Door.y - 0.006f, Ground(terrain, site.RampEnd) + 0.029f, progress);
                        y = Mathf.Max(y, ramp);
                    }
                    heights.Add(p, y);
                }
                return At(p, y);
            }

            for (int x = 1; x < xs.Length; x++)
            for (int z = 1; z < zs.Length; z++)
            {
                var center = new Vector2((xs[x - 1] + xs[x]) / 2, (zs[z - 1] + zs[z]) / 2);
                if (!paths.Any(rect => rect.Contains(center)))
                    continue;
                mesh.Quad(Vertex(xs[x - 1], zs[z - 1]), Vertex(xs[x - 1], zs[z]),
                    Vertex(xs[x], zs[z]), Vertex(xs[x], zs[z - 1]));
            }
            return mesh;
        }

        private static float[] Grid(IEnumerable<float> breakpoints)
        {
            var values = breakpoints.Distinct().OrderBy(value => value).ToArray();
            var result = new List<float> { values[0] };
            for (int i = 1; i < values.Length; i++)
            {
                int steps = Mathf.CeilToInt((values[i] - values[i - 1]) / 0.65f);
                for (int step = 1; step <= steps; step++)
                    result.Add(Mathf.Lerp(values[i - 1], values[i], (float)step / steps));
            }
            return result.ToArray();
        }

        private static void StoreMesh(Transform parent, string name, Surface data, Material material, bool collider)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(data.Positions);
            mesh.SetTriangles(data.Triangles, 0);
            mesh.RecalculateNormals();
            string path = $"{Folder}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                mesh = existing;
            }
            else
                AssetDatabase.CreateAsset(mesh, path);
            var surface = parent.Find(name);
            if (surface == null)
                surface = Group(parent, name);
            (surface.GetComponent<MeshFilter>() ?? surface.gameObject.AddComponent<MeshFilter>()).sharedMesh = mesh;
            (surface.GetComponent<MeshRenderer>() ?? surface.gameObject.AddComponent<MeshRenderer>()).sharedMaterial = material;
            if (collider)
            {
                var collision = surface.GetComponent<MeshCollider>() ?? surface.gameObject.AddComponent<MeshCollider>();
                collision.sharedMesh = null;
                collision.sharedMesh = mesh;
            }
        }

        private static void WriteSurvey(Terrain terrain, List<Placement> placed, List<string> conflicts)
        {
            Directory.CreateDirectory(Evidence);
            var rows = new List<string>
            {
                "Site,Prefab,Status,X,Y,Z,Yaw,MinX,MaxX,MinZ,MaxZ,FootprintGroundMin,FootprintGroundMax,FullExtentGroundMin,FullExtentGroundMax,FloorY,EntryProbe,RouteGradeMaxPct"
            };
            foreach (var item in placed)
            {
                Vector3 start = item.Door + item.Building.forward * 1.4f;
                float route = MaxRouteGrade(item, terrain);
                Vector3 lower = start + Vector3.up * 0.38f;
                Vector3 upper = start + Vector3.up * 1.50f;
                bool blocked = Physics.CapsuleCast(lower, upper, 0.28f, -item.Building.forward,
                    out var hit, 2.8f, ~0, QueryTriggerInteraction.Ignore);
                Vector3 pos = item.Building.position;
                string status = item.Retained ? "retained" : "placed";
                string entry = blocked ? hit.collider.name.Replace(",", "") : "clear";
                var extent = SurveyExtent(terrain, item.Bounds);
                rows.Add(FormattableString.Invariant($"{item.Id},{item.Type},{status},{pos.x:F3},{pos.y:F3},{pos.z:F3},{item.Building.eulerAngles.y:F1},{item.Bounds.xMin:F2},{item.Bounds.xMax:F2},{item.Bounds.yMin:F2},{item.Bounds.yMax:F2},{item.Ground.Min:F3},{item.Ground.Max:F3},{extent.Min:F3},{extent.Max:F3},{item.Door.y:F3},{entry},{route:F1}"));
            }
            File.WriteAllLines(Path.Combine(Evidence, "placements.csv"), rows);
            File.WriteAllLines(Path.Combine(Evidence, "conflicts.csv"), new[] { "Site,Obstruction" }.Concat(conflicts));
        }

        private static (float Min, float Max) SurveyExtent(Terrain terrain, Rect bounds)
        {
            float min = float.PositiveInfinity;
            float max = float.NegativeInfinity;
            for (int x = 0; x <= 16; x++)
            for (int z = 0; z <= 16; z++)
            {
                float y = Ground(terrain, new Vector2(Mathf.Lerp(bounds.xMin, bounds.xMax, x / 16f),
                    Mathf.Lerp(bounds.yMin, bounds.yMax, z / 16f)));
                min = Mathf.Min(min, y);
                max = Mathf.Max(max, y);
            }
            return (min, max);
        }

        private static float MaxRouteGrade(Placement item, Terrain terrain)
        {
            float max = 0f;
            Vector2 door = Plan(item.Door);
            float length = Vector2.Distance(door, item.RampEnd);
            float previous = item.Door.y;
            for (int i = 1; i <= 12; i++)
            {
                Vector2 pos = Vector2.Lerp(door, item.RampEnd, i / 12f);
                float y = Physics.Raycast(At(pos, item.Door.y + 0.3f), Vector3.down, out var hit, 2f)
                    ? hit.point.y : Ground(terrain, pos);
                max = Mathf.Max(max, Mathf.Abs(previous - y) / (length / 12f) * 100);
                previous = y;
            }
            return max;
        }

        private static Vector3 At(Vector2 p, float y) => new Vector3(p.x, y, p.y);
        private static Vector2 Plan(Vector3 p) => new Vector2(p.x, p.z);
        private static float Ground(Terrain terrain, Vector2 p) =>
            terrain.SampleHeight(At(p, 0)) + terrain.transform.position.y;

        private sealed class Surface
        {
            public readonly List<Vector3> Positions = new();
            public readonly List<int> Triangles = new();
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int index = Positions.Count;
                Positions.Add(a); Positions.Add(b); Positions.Add(c); Positions.Add(d);
                Triangles.Add(index); Triangles.Add(index + 1); Triangles.Add(index + 2);
                Triangles.Add(index); Triangles.Add(index + 2); Triangles.Add(index + 3);
            }
        }

        private readonly struct Placement
        {
            public readonly string Id, Type;
            public readonly Transform Building;
            public readonly bool Retained;
            public readonly Rect Bounds;
            public readonly Vector3 Door;
            public readonly Vector2 RampEnd;
            public readonly (float Min, float Max) Ground;

            public Placement(string id, string type, Transform building, bool retained, Rect bounds, Vector3 door,
                Vector2 rampEnd, (float Min, float Max) ground)
            {
                Id = id; Type = type; Building = building; Retained = retained; Bounds = bounds;
                Door = door; RampEnd = rampEnd; Ground = ground;
            }
        }
    }
}
