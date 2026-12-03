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

namespace Game.Environment.Architecture.Editor
{
    public static class ArchitectureStudio
    {
        private const string Root = "Assets/Game/Environment/Architecture";
        private const string Kit = "Assets/ThirdParty/Environment/Medieval Village MegaKit[Standard]";
        private const string Sample = "Assets/Game/Simulation/Scenes/V1_2_SampleHouse";
        private const string Evidence = "Logs/Architecture";
        private const float Storey = 3.06f;
        private const float Opening = 1.16f;
        private const float DoorHeight = 2.22f;
        private const float StairWidth = 1.18f;
        private const float FlightStart = -2.72f;
        private const float Tread = 0.28f;
        private const int Risers = 17;
        private const float FlightEnd = FlightStart + Risers * Tread;

        private enum Plan { Hearth, Gable, Longhouse, Townhouse, Lodging, Workshop, Store, Hall }

        private sealed class Design
        {
            public readonly Plan Layout;
            public readonly float Width, Depth, Eaves, Pitch, Door;
            public readonly bool CrossRidge, Brick, TwoFloors;

            public Design(Plan layout, float width, float depth, float eaves, float pitch, float door,
                bool crossRidge = false, bool brick = false, bool twoFloors = false)
            {
                Layout = layout;
                Width = width;
                Depth = depth;
                Eaves = eaves;
                Pitch = pitch;
                Door = door;
                CrossRidge = crossRidge;
                Brick = brick;
                TwoFloors = twoFloors;
            }

            public string Name => Layout.ToString();
            public float RoofBase => Eaves + (TwoFloors ? Storey : 0);
            public float StairX => Width / 2 - 1.04f;
        }

        private static readonly Design[] Designs =
        {
            new Design(Plan.Hearth, 7, 7.8f, 2.75f, 1.55f, -1, true),
            new Design(Plan.Gable, 7.8f, 7.8f, 2.95f, 2.50f, 0, brick: true),
            new Design(Plan.Longhouse, 9, 7.8f, 2.85f, 1.85f, 1.9f, true),
            new Design(Plan.Townhouse, 8.8f, 7.8f, 2.75f, 2.20f, -1, twoFloors: true),
            new Design(Plan.Lodging, 13.8f, 11.8f, 2.85f, 2.75f, -0.65f, true, twoFloors: true),
            new Design(Plan.Workshop, 11.8f, 9.8f, 3.28f, 1.78f, 0, true, true),
            new Design(Plan.Store, 9.8f, 9.8f, 2.90f, 2.35f, -0.9f, brick: true),
            new Design(Plan.Hall, 11.8f, 9.8f, 3.65f, 3.05f, 0),
        };

        private static Material timber, joinery, plaster, stone, tile, floor, brick, paving;

        [MenuItem("Game/Architecture/Rebuild Studio Assets")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Run the studio builder in Edit Mode.");
            string showcasePath = $"{Root}/ArchitectureShowcase.unity";
            if (SceneManager.GetSceneByPath(showcasePath).isLoaded)
                throw new InvalidOperationException("Close the showcase before rebuilding its generated assets.");

            var original = SceneManager.GetActiveScene();
            var staging = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(staging);
            var preview = EditorSceneManager.NewPreviewScene();
            var saved = new Dictionary<Plan, GameObject>();
            var measurements = new List<string> { "Type,Width,Depth,MinX,MaxX,MinY,MaxY,MinZ,MaxZ,Floors,EntryWidth" };
            try
            {
                LoadMaterials();
                if (!AssetDatabase.IsValidFolder(Root + "/Prefabs"))
                    AssetDatabase.CreateFolder(Root, "Prefabs");

                foreach (var design in Designs)
                {
                    var building = Group(null, design.Name, Vector3.zero, preview);
                    BuildBuilding(building, design);
                    Verify(building, design, preview.GetPhysicsScene());
                    measurements.Add(Measure(building, design.Name, design.Width, design.Depth,
                        design.TwoFloors ? 2 : 1, EntranceWidth(design)));
                    var prefab = PrefabUtility.SaveAsPrefabAsset(building.gameObject,
                        $"{Root}/Prefabs/{design.Name}.prefab");
                    if (prefab == null)
                        throw new IOException("Failed to save " + design.Name);
                    saved.Add(design.Layout, prefab);
                    Object.DestroyImmediate(building.gameObject);
                }

                var sample = AssetDatabase.LoadAssetAtPath<GameObject>($"{Sample}/Sample House C02.prefab");
                var baseline = (GameObject)PrefabUtility.InstantiatePrefab(sample, preview);
                baseline.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Physics.SyncTransforms();
                var physics = preview.GetPhysicsScene();
                RequireClear(physics, baseline.transform, new Vector3(-1, 0, 5.2f),
                    new Vector3(-1, 0, -2.4f));
                RequireFloor(physics, new Vector3(0, 0, 0), 0.045f);
                RequireWall(physics, new Vector3(0, 1.25f, -2.4f), Vector3.right, 4.25f);
                measurements.Add(Measure(baseline.transform, "Sample House C02", 8, 8, 1, 0));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
                SceneManager.SetActiveScene(original);
                EditorSceneManager.CloseScene(staging, true);
            }

            var showcase = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(showcase);
                PopulateShowcase(showcase, saved);
                if (!EditorSceneManager.SaveScene(showcase, showcasePath))
                    throw new IOException("Failed to save ArchitectureShowcase.");
            }
            finally
            {
                EditorSceneManager.CloseScene(showcase, true);
                if (original.IsValid() && original.isLoaded)
                    SceneManager.SetActiveScene(original);
            }

            Directory.CreateDirectory(Evidence);
            File.WriteAllLines($"{Evidence}/dimensions.csv", measurements);
            Debug.Log("ARCHITECTURE: nine prefabs verified, including the C02 reference.");
            CaptureGallery();
        }

        private static void BuildBuilding(Transform root, Design d)
        {
            var baseLevel = Group(root, "Ground floor");
            var shell = Group(baseLevel, "Replaceable exterior panels");
            var fittings = Group(baseLevel, "Interior partitions and fittings");
            Deck(baseLevel, "Ground deck", -d.Width / 2, d.Width / 2, -d.Depth / 2, d.Depth / 2, 0,
                d.Layout is Plan.Workshop or Plan.Store or Plan.Hall);
            float w = d.Width / 2 - 0.18f;
            float z = d.Depth / 2 - 0.18f;
            float doorWidth = EntranceWidth(d);
            float wallHeight = d.TwoFloors ? Storey : d.Eaves;
            WallRun(shell, d, new Vector3(0, 0, z), 180, d.Width, wallHeight, true, d.Door, doorWidth);
            WallRun(shell, d, new Vector3(0, 0, -z), 0, d.Width, wallHeight, d.Layout != Plan.Store);
            WallRun(shell, d, new Vector3(-w, 0, 0), 90, d.Depth - 0.36f, wallHeight, true);
            WallRun(shell, d, new Vector3(w, 0, 0), -90, d.Depth - 0.36f, wallHeight, d.Layout != Plan.Townhouse);
            Block(baseLevel, "Entrance threshold", new Vector3(d.Door, -0.105f, d.Depth / 2 + 0.24f),
                new Vector3(doorWidth + 0.36f, 0.20f, 0.48f), stone);

            FurnishGround(fittings, d);

            if (d.TwoFloors)
            {
                var upper = Group(root, "Upper floor and stairwell", Vector3.up * Storey);
                BuildUpper(upper, d);
                var stair = Group(root, "Stair flight and balustrade", new Vector3(d.StairX, 0, 0));
                BuildStair(stair);
            }

            var roof = Group(root, "Roof and gable infill", Vector3.up * d.RoofBase);
            float span = d.CrossRidge ? d.Depth : d.Width;
            float length = d.CrossRidge ? d.Width : d.Depth;
            float yaw = d.CrossRidge ? 90 : 0;
            roof.localRotation = Quaternion.Euler(0, yaw, 0);
            string roofModel = d.Layout switch
            {
                Plan.Lodging => "Roof_RoundTiles_8x14",
                Plan.Workshop or Plan.Hall => "Roof_RoundTiles_8x12",
                Plan.Store or Plan.Longhouse => "Roof_RoundTiles_8x10",
                _ => "Roof_RoundTiles_8x8"
            };
            Part(roof, roofModel, new Vector3(0, -0.24f, 0), 0,
                new Vector3(span + 0.60f, d.Pitch + 0.24f, length + 0.54f));
            foreach (float end in new[] { -1f, 1f })
            {
                Part(roof, "Roof_Front_Brick8", new Vector3(0, -0.08f, end * (length / 2 - 0.18f)),
                    end > 0 ? 180 : 0, new Vector3(span - 0.12f, d.Pitch * 0.93f, 0.35f));
            }
            if (d.Layout is Plan.Hearth or Plan.Longhouse or Plan.Workshop)
            {
                float x = d.Width * (d.Layout == Plan.Hearth ? 0.31f : -0.31f);
                float back = -d.Depth * 0.22f;
                float join = d.RoofBase + d.Pitch * 0.36f;
                Block(fittings, "Masonry chimney breast", new Vector3(x, join / 2, back),
                    new Vector3(0.72f, join, 0.72f), brick);
                Part(root, "Prop_Chimney", new Vector3(x, join - 0.04f, back), 0,
                    new Vector3(0.78f, d.Pitch * 0.64f + 0.54f, 0.82f));
            }

            if (d.Layout is Plan.Hall or Plan.Store)
                Portico(root, d);
        }

        private static void Portico(Transform root, Design d)
        {
            var porch = Group(root, "Covered entrance", new Vector3(d.Door, 0, d.Depth / 2 + 0.49f));
            float width = d.Layout == Plan.Hall ? 3.85f : 3.05f;
            float height = d.Layout == Plan.Hall ? 2.63f : 2.34f;
            Block(porch, "Porch landing", new Vector3(0, -0.107f, -0.05f),
                new Vector3(width - 0.12f, 0.19f, 0.90f), stone);
            foreach (float side in new[] { -1f, 1f })
                Block(porch, "Porch post", new Vector3(side * (width / 2 - 0.28f), height / 2, 0.29f),
                    new Vector3(0.19f, height, 0.19f), joinery);
            Block(porch, "Porch beam", new Vector3(0, height, 0.29f),
                new Vector3(width - 0.18f, 0.16f, 0.20f), joinery);
            Part(porch, "Roof_RoundTiles_4x4", new Vector3(0, height - 0.08f, -0.12f), 0,
                new Vector3(width, d.Layout == Plan.Hall ? 0.86f : 0.60f, 1.33f));
        }

        private static float EntranceWidth(Design d) =>
            d.Layout is Plan.Workshop or Plan.Hall or Plan.Store ? 1.56f : Opening;

        private static void WallRun(Transform parent, Design d, Vector3 center, float yaw, float length,
            float height, bool windows, float door = float.NaN, float doorWidth = 0)
        {
            var run = Group(parent, "Wall run", center);
            run.localRotation = Quaternion.Euler(0, yaw, 0);
            if (float.IsNaN(door))
            {
                Panels(run, d, -length / 2, length / 2, height, windows);
                return;
            }

            // Front run faces +Z and its local X axis is reversed.
            float x = -door;
            Panels(run, d, -length / 2, x - doorWidth / 2 - 0.14f, height, windows);
            Panels(run, d, x + doorWidth / 2 + 0.14f, length / 2, height, windows);
            Block(run, "Left structural jamb", new Vector3(x - doorWidth / 2 - 0.07f, height / 2, 0),
                new Vector3(0.14f, height, 0.37f), joinery);
            Block(run, "Right structural jamb", new Vector3(x + doorWidth / 2 + 0.07f, height / 2, 0),
                new Vector3(0.14f, height, 0.37f), joinery);
            Block(run, "Structural lintel", new Vector3(x, (height + DoorHeight) / 2, 0),
                new Vector3(doorWidth, height - DoorHeight, 0.37f), joinery);
        }

        private static void Panels(Transform parent, Design d, float left, float right, float height, bool windows)
        {
            float length = right - left;
            int count = Mathf.Max(1, Mathf.RoundToInt(length / 2.05f));
            float width = length / count;
            string material = d.Brick ? "UnevenBrick" : "Plaster";
            for (int bay = 0; bay < count; bay++)
            {
                float x = left + (bay + 0.5f) * width;
                bool window = windows && width >= 1.35f &&
                    (d.Layout == Plan.Hall || bay % 2 == (count > 1 ? 1 : 0));
                string suffix = window ? (d.Layout == Plan.Store ? "_Window_Thin_Round" : "_Window_Wide_Flat") : "_Straight";
                var panel = Part(parent, $"Wall_{material}{suffix}", new Vector3(x, 0, 0), 0,
                    new Vector3(width, height, 0.36f), window);
                if (!window)
                {
                    var box = panel.gameObject.AddComponent<BoxCollider>();
                    box.size = new Vector3(width, height, 0.36f);
                    box.center = Vector3.up * height / 2;
                }
            }
        }

        private static void Deck(Transform parent, string name, float left, float right, float back, float front,
            float y, bool masonry = false)
        {
            var deck = Group(parent, name);
            var center = new Vector3((left + right) / 2, y - 0.11f, (back + front) / 2);
            Block(deck, "Continuous floor support", center,
                new Vector3(right - left, 0.19f, front - back), masonry ? stone : timber);
            int columns = Mathf.CeilToInt((right - left) / 2.5f);
            int rows = Mathf.CeilToInt((front - back) / 2.5f);
            float width = (right - left) / columns;
            float depth = (front - back) / rows;
            for (int x = 0; x < columns; x++)
            for (int z = 0; z < rows; z++)
                Part(deck, masonry ? "Floor_UnevenBrick" : "Floor_WoodDark",
                    new Vector3(left + (x + 0.5f) * width, y - 0.022f, back + (z + 0.5f) * depth),
                    0, new Vector3(width, 0.025f, depth));
        }

        private static void FurnishGround(Transform room, Design d)
        {
            float west = -d.Width / 2 + 0.92f;
            float east = d.Width / 2 - 0.94f;
            float back = -d.Depth / 2 + 0.95f;
            switch (d.Layout)
            {
                case Plan.Hearth:
                    Bed(room, west, back + 0.65f);
                    Partition(room, "Sleeping screen", west + 0.95f, back + 0.7f, 1.90f, 1.95f, 90);
                    Table(room, 1.9f, 0.05f, 0.8f, 1.45f);
                    break;
                case Plan.Gable:
                    Bed(room, east, back + 0.70f);
                    Partition(room, "Sleeping alcove return", east - 0.85f, back + 0.62f, 2.1f, 2.45f, 90);
                    Table(room, west, 0, 0.8f, 1.45f);
                    break;
                case Plan.Longhouse:
                    Bed(room, west, back + 0.70f);
                    Partition(room, "Living and sleeping division", -2.58f, -1.85f, 2.24f, 2.44f, 90);
                    Partition(room, "Living and sleeping division", -2.58f, 2.25f, 2.66f, 2.44f, 90);
                    Table(room, 0.15f, -0.95f, 0.9f, 2.05f);
                    break;
                case Plan.Townhouse:
                    Table(room, west + 0.25f, -0.60f, 1.1f, 1.7f);
                    Crate(room, -1.75f, back);
                    break;
                case Plan.Lodging:
                    for (int n = 0; n < 2; n++)
                    {
                        float x = -3.7f + 3.3f * n;
                        Table(room, x, -0.95f, 1.05f, 2.6f);
                        Bench(room, x - 0.82f, -0.95f, 0.36f, 2.4f);
                        Bench(room, x + 0.82f, -0.95f, 0.36f, 2.4f);
                    }
                    Table(room, 0, back, 2.6f, 0.62f);
                    break;
                case Plan.Workshop:
                    Table(room, west + 0.28f, -0.8f, 0.82f, 3.3f);
                    Table(room, 0.8f, back, 3.4f, 0.75f);
                    Crate(room, east, back);
                    Crate(room, east, back + 1.1f);
                    break;
                case Plan.Store:
                    for (int n = 0; n < 4; n++)
                    {
                        Crate(room, west, back + 1.65f * n);
                        Crate(room, east, back + 1.65f * n);
                    }
                    Table(room, 0, back - 0.05f, 3.2f, 0.7f);
                    break;
                case Plan.Hall:
                    Table(room, 0, back + 0.27f, 3.3f, 0.8f);
                    for (int n = 0; n < 3; n++)
                    {
                        Bench(room, -2.55f, -2.0f + n * 1.65f, 2.9f, 0.43f);
                        Bench(room, 2.55f, -2.0f + n * 1.65f, 2.9f, 0.43f);
                    }
                    break;
            }
        }

        private static void BuildUpper(Transform upper, Design d)
        {
            float halfW = d.Width / 2;
            float halfD = d.Depth / 2;
            float holeL = d.StairX - StairWidth / 2 - 0.07f;
            float holeR = d.StairX + StairWidth / 2 + 0.07f;
            float holeBack = FlightStart + Tread;
            Deck(upper, "Main upper deck", -halfW, holeL, -halfD, halfD, 0);
            Deck(upper, "Outer stair rim", holeR, halfW, -halfD, halfD, 0);
            Deck(upper, "Rear deck", holeL, holeR, -halfD, holeBack, 0);
            Deck(upper, "Top landing", holeL, holeR, FlightEnd, halfD, 0);
            Guard(upper, holeL - 0.045f, (holeBack + FlightEnd) / 2, FlightEnd - holeBack, 90);
            Guard(upper, holeR + 0.045f, (holeBack + FlightEnd) / 2, FlightEnd - holeBack, 90);
            Guard(upper, d.StairX, holeBack - 0.05f, StairWidth + 0.20f, 0);

            var shell = Group(upper, "Replaceable upper exterior panels");
            WallRun(shell, d, new Vector3(0, 0, halfD - 0.18f), 180, d.Width, d.Eaves, true);
            WallRun(shell, d, new Vector3(0, 0, -halfD + 0.18f), 0, d.Width, d.Eaves, true);
            WallRun(shell, d, new Vector3(-halfW + 0.18f, 0, 0), 90, d.Depth - 0.36f, d.Eaves, true);
            WallRun(shell, d, new Vector3(halfW - 0.18f, 0, 0), -90, d.Depth - 0.36f, d.Eaves, true);

            var rooms = Group(upper, "Upper sleeping rooms");
            float rear = -halfD + 1.38f;
            if (d.Layout == Plan.Lodging)
            {
                for (int i = 0; i < 3; i++)
                {
                    float left = -halfW + 0.36f + 3.45f * i;
                    Bed(rooms, left + 0.90f, rear);
                    Crate(rooms, left + 2.64f, rear - 0.35f);
                    Partition(rooms, "Guest room front", left + 0.95f, -1.55f, 1.90f, 2.6f, 0);
                    Partition(rooms, "Guest room front return", left + 3.26f, -1.55f, 0.38f, 2.6f, 0);
                    Partition(rooms, "Guest room side", left + 3.45f, (-halfD - 1.55f) / 2,
                        halfD - 1.55f, 2.6f, 90);
                }
            }
            else
            {
                Bed(rooms, -halfW + 1.14f, rear + 0.15f);
                Crate(rooms, 0.55f, -halfD + 0.77f);
                Partition(rooms, "Bedroom front", -2.68f, -0.54f, 2.64f, 2.45f, 0);
            }
        }

        private static void BuildStair(Transform stair)
        {
            float rise = Storey / Risers;
            for (int i = 0; i < Risers; i++)
            {
                float top = (i + 1) * rise;
                float z = FlightStart + (i + 0.5f) * Tread;
                Block(stair, $"Tread {i + 1:00}", new Vector3(0, top - rise * 0.5f, z),
                    new Vector3(StairWidth, rise, Tread), joinery, false);
            }
            // The walking surface follows the nominal pitch, under the tread faces.
            float run = FlightEnd - FlightStart;
            float angle = -Mathf.Atan2(Storey, run) * Mathf.Rad2Deg;
            var ramp = Group(stair, "Continuous stair collision",
                new Vector3(0, Storey / 2, (FlightStart + FlightEnd) / 2));
            ramp.localRotation = Quaternion.Euler(angle, 0, 0);
            var collider = ramp.gameObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(0, -0.06f, 0);
            collider.size = new Vector3(StairWidth, 0.12f, Mathf.Sqrt(run * run + Storey * Storey));

            foreach (float x in new[] { -StairWidth / 2 - 0.035f, StairWidth / 2 + 0.035f })
            {
                var stringer = Group(stair, "Stair stringer", new Vector3(x, Storey / 2 - 0.14f,
                    (FlightStart + FlightEnd) / 2));
                stringer.localRotation = Quaternion.Euler(angle, 0, 0);
                Block(stringer, "Side board", Vector3.zero,
                    new Vector3(0.105f, 0.22f, Mathf.Sqrt(run * run + Storey * Storey)), joinery, false);
                var rail = Group(stair, "Sloped timber guard", new Vector3(x, Storey / 2 + 0.88f,
                    (FlightStart + FlightEnd) / 2));
                rail.localRotation = Quaternion.Euler(angle, 0, 0);
                Block(rail, "Handrail", Vector3.zero,
                    new Vector3(0.075f, 0.075f, Mathf.Sqrt(run * run + Storey * Storey)), joinery);
                var barrier = Group(stair, "Stair edge collision", new Vector3(x, 0, FlightStart));
                for (int i = 0; i < Risers; i++)
                {
                    var segment = barrier.gameObject.AddComponent<BoxCollider>();
                    segment.center = new Vector3(0, (i + 0.5f) * rise + 0.44f, (i + 0.5f) * Tread);
                    segment.size = new Vector3(0.075f, 0.88f + rise, Tread);
                }
                for (int i = 1; i < Risers; i += 3)
                {
                    float z = FlightStart + i * Tread;
                    Block(stair, "Baluster", new Vector3(x, i * rise + 0.45f, z),
                        new Vector3(0.064f, 0.9f, 0.064f), joinery, false);
                }
            }
        }

        private static void Guard(Transform parent, float x, float z, float length, float yaw)
        {
            var guard = Group(parent, "Upper stairwell guard", new Vector3(x, 0, z));
            guard.localRotation = Quaternion.Euler(0, yaw, 0);
            Block(guard, "Guard cap", new Vector3(0, 0.96f, 0), new Vector3(length, 0.09f, 0.09f), joinery);
            var collider = guard.gameObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(0, 0.50f, 0);
            collider.size = new Vector3(length, 1, 0.09f);
            int posts = Mathf.CeilToInt(length / 0.5f);
            for (int i = 0; i <= posts; i++)
                Block(guard, "Guard post", new Vector3(length * (i / (float)posts - 0.5f), 0.48f, 0),
                    new Vector3(0.065f, 0.96f, 0.065f), joinery, false);
        }

        private static void Partition(Transform parent, string name, float x, float z, float width, float height, float yaw)
        {
            var partition = Group(parent, name, new Vector3(x, 0, z));
            partition.localRotation = Quaternion.Euler(0, yaw, 0);
            Block(partition, "Plaster panel", Vector3.up * height / 2,
                new Vector3(width, height, 0.12f), plaster);
            foreach (float side in new[] { -1f, 1f })
                Block(partition, "Timber edge", new Vector3(side * width / 2, height / 2, 0),
                    new Vector3(0.09f, height, 0.15f), joinery);
        }

        private static void Bed(Transform parent, float x, float z)
        {
            var bed = Group(parent, "Sleeping cot", new Vector3(x, 0, z));
            Block(bed, "Bed frame", new Vector3(0, 0.23f, 0), new Vector3(0.88f, 0.46f, 1.92f), joinery);
            Block(bed, "Pallet", new Vector3(0, 0.49f, 0), new Vector3(0.81f, 0.12f, 1.80f), plaster);
        }

        private static void Table(Transform parent, float x, float z, float width, float depth) =>
            Furniture(parent, "Table and work surface", x, z, width, depth, 0.78f);

        private static void Bench(Transform parent, float x, float z, float width, float depth) =>
            Furniture(parent, "Bench", x, z, width, depth, 0.43f);

        private static void Furniture(Transform parent, string name, float x, float z, float width, float depth, float height)
        {
            var item = Group(parent, name, new Vector3(x, 0, z));
            Block(item, "Top", new Vector3(0, height - 0.055f, 0), new Vector3(width, 0.11f, depth), joinery);
            foreach (float a in new[] { -1f, 1f })
            foreach (float b in new[] { -1f, 1f })
                Block(item, "Leg", new Vector3(a * (width / 2 - 0.10f), height / 2, b * (depth / 2 - 0.10f)),
                    new Vector3(0.10f, height - 0.10f, 0.10f), joinery);
        }

        private static void Crate(Transform parent, float x, float z) =>
            Part(parent, "Prop_Crate", new Vector3(x, 0, z), 0, new Vector3(0.68f, 0.62f, 0.67f), true);

        private static void LoadMaterials()
        {
            timber = Load("Timber");
            plaster = Load("Plaster");
            stone = Load("Stone");
            tile = Load("Roof Tile");
            floor = Load("Floorboards");
            brick = StudioMaterial("Warm Brick", stone, new Color(0.73f, 0.58f, 0.47f));
            joinery = StudioMaterial("Solid Timber", timber, new Color(0.32f, 0.19f, 0.11f), false);
            paving = StudioMaterial("Showcase Ground", stone, new Color(0.42f, 0.44f, 0.38f), false);
        }

        private static Material Load(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>($"{Sample}/{name}.mat");

        private static Material StudioMaterial(string name, Material source, Color tint, bool useTexture = true)
        {
            string path = $"{Root}/{name}.mat";
            var result = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (result == null)
            {
                result = new Material(source) { name = name };
                AssetDatabase.CreateAsset(result, path);
            }
            result.color = tint;
            result.SetTexture("_BaseMap", useTexture ? source.GetTexture("_BaseMap") : null);
            EditorUtility.SetDirty(result);
            AssetDatabase.SaveAssetIfDirty(result);
            return result;
        }

        private static Transform Part(Transform parent, string name, Vector3 origin, float yaw,
            Vector3 size, bool meshCollision = false)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{Kit}/FBX/{name}.fbx");
            if (source == null)
                throw new FileNotFoundException(name);
            var placement = Group(parent, name, origin);
            placement.localRotation = Quaternion.Euler(0, yaw, 0);
            var fit = Group(placement, "Fit");
            var model = Object.Instantiate(source, fit, false);
            var meshes = model.GetComponentsInChildren<MeshFilter>();
            var bounds = new Bounds();
            bool first = true;
            foreach (var filter in meshes)
            {
                var meshBounds = filter.sharedMesh.bounds;
                Matrix4x4 toFit = fit.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 point = toFit.MultiplyPoint3x4(meshBounds.center +
                        Vector3.Scale(meshBounds.extents, new Vector3(x, y, z)));
                    if (first)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        first = false;
                    }
                    else
                        bounds.Encapsulate(point);
                }

                var renderer = filter.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = renderer.sharedMaterials.Select(material => ChooseMaterial(name, material)).ToArray();
                if (meshCollision)
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            }

            fit.localScale = new Vector3(size.x / bounds.size.x, size.y / bounds.size.y, size.z / bounds.size.z);
            fit.localPosition = -Vector3.Scale(fit.localScale,
                new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
            return placement;
        }

        private static Material ChooseMaterial(string part, Material material)
        {
            string key = material != null ? material.name.ToLowerInvariant() : "";
            if (part.StartsWith("Floor_Wood", StringComparison.Ordinal)) return floor;
            if (part.StartsWith("Floor_", StringComparison.Ordinal)) return stone;
            if (key.Contains("tile")) return tile;
            if (key.Contains("wood") || part == "Prop_Crate") return timber;
            if (key.Contains("rock") || key.Contains("brick") || part.Contains("UnevenBrick")) return brick;
            if (part.StartsWith("Roof_Round", StringComparison.Ordinal)) return tile;
            return plaster;
        }

        private static Transform Group(Transform parent, string name, Vector3 offset = default, Scene scene = default)
        {
            var item = new GameObject(name);
            if (scene.IsValid()) SceneManager.MoveGameObjectToScene(item, scene);
            item.transform.SetParent(parent, false);
            item.transform.localPosition = offset;
            return item.transform;
        }

        private static void Block(Transform parent, string name, Vector3 center, Vector3 size, Material material,
            bool collision = true)
        {
            var item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = center;
            item.transform.localScale = size;
            item.GetComponent<Renderer>().sharedMaterial = material;
            if (!collision) Object.DestroyImmediate(item.GetComponent<BoxCollider>());
        }

        private static void Verify(Transform root, Design d, PhysicsScene physics)
        {
            Physics.SyncTransforms();
            RequireClear(physics, root, new Vector3(d.Door, 0, d.Depth / 2 + 1.0f),
                new Vector3(d.Door, 0, d.Depth / 2 - 1.35f));
            RequireFloor(physics, new Vector3(d.Door, 0, d.Depth / 2 - 1.35f));
            RequireWall(physics, new Vector3(d.Width / 2 + 0.65f, 0.75f, 0), Vector3.left, 1.3f);

            switch (d.Layout)
            {
                case Plan.Hearth:
                    Route(physics, root, 0, new Vector2(d.Door, 2.4f), new Vector2(-1, 0.1f),
                        new Vector2(-2.52f, 0.1f), new Vector2(-2.52f, -0.92f));
                    break;
                case Plan.Gable:
                    Route(physics, root, 0, new Vector2(d.Door, 2.4f), new Vector2(2.85f, 0.1f),
                        new Vector2(2.75f, -0.84f));
                    break;
                case Plan.Longhouse:
                    Route(physics, root, 0, new Vector2(d.Door, 2.4f), new Vector2(0, 0.50f),
                        new Vector2(-3.65f, 0.50f), new Vector2(-3.65f, -0.45f));
                    break;
                case Plan.Hall:
                    Route(physics, root, 0, new Vector2(0, 3.55f), new Vector2(0, -2.7f));
                    break;
                case Plan.Workshop:
                case Plan.Store:
                    Route(physics, root, 0, new Vector2(d.Door, 3.55f), new Vector2(d.Door, -2.5f));
                    break;
            }

            if (!d.TwoFloors)
                return;

            float x = d.StairX;
            float approachZ = FlightStart - 0.46f;
            float aisleX = d.Layout == Plan.Lodging ? 1.30f : 0.05f;
            float entryZ = d.Depth / 2 - 1.35f;
            Route(physics, root, 0, new Vector2(d.Door, entryZ), new Vector2(aisleX, entryZ),
                new Vector2(aisleX, approachZ), new Vector2(x, approachZ));
            for (int i = 0; i <= 32; i++)
            {
                float t = i / 32f;
                var point = new Vector3(x, t * Storey, Mathf.Lerp(FlightStart, FlightEnd, t));
                RequireFloor(physics, point, 0.045f);
                RequireClear(physics, root, point, point + Vector3.up * 0.01f, height: 2.10f);
            }

            RequireWall(physics, new Vector3(x - 1.1f, Storey + 0.55f, 0), Vector3.right, 1.05f);
            float landing = FlightEnd + 0.58f;
            Route(physics, root, Storey, new Vector2(x, landing), new Vector2(0, landing),
                new Vector2(0, 0.15f));
            if (d.Layout == Plan.Townhouse)
                Route(physics, root, Storey, new Vector2(0, 0.15f), new Vector2(-0.85f, -2.25f));
            else
            {
                for (int i = 0; i < 3; i++)
                {
                    float aisle = -d.Width / 2 + 0.36f + 3.45f * i + 2.48f;
                    Route(physics, root, Storey, new Vector2(0, 0.15f), new Vector2(aisle, -0.48f),
                        new Vector2(aisle, -3.75f));
                }
            }
        }

        private static void Route(PhysicsScene physics, Transform root, float y, params Vector2[] points)
        {
            for (int i = 0; i < points.Length; i++)
            {
                var point = new Vector3(points[i].x, y, points[i].y);
                RequireFloor(physics, point);
                if (i == 0) continue;
                var previous = new Vector3(points[i - 1].x, y, points[i - 1].y);
                RequireClear(physics, root, previous, point);
                for (int sample = 1; sample < 8; sample++)
                    RequireFloor(physics, Vector3.Lerp(previous, point, sample / 8f));
            }
        }

        private static void RequireFloor(PhysicsScene physics, Vector3 point, float tolerance = 0.028f)
        {
            if (!physics.Raycast(point + Vector3.up * 0.12f, Vector3.down, out var hit, 0.23f)
                || Mathf.Abs(hit.point.y - point.y) > tolerance)
                throw new InvalidOperationException($"Missing floor at {point}. Hit: {hit.collider}, {hit.point}.");
        }

        private static void RequireWall(PhysicsScene physics, Vector3 point, Vector3 direction, float distance)
        {
            if (!physics.Raycast(point, direction, out _, distance))
                throw new InvalidOperationException($"Missing wall or guard from {point}.");
        }

        private static void RequireClear(PhysicsScene physics, Transform root, Vector3 start, Vector3 end,
            float height = 1.83f)
        {
            const float radius = 0.27f;
            Vector3 lower = start + Vector3.up * (radius + 0.095f);
            Vector3 upper = start + Vector3.up * (height - radius);
            var delta = end - start;
            var hits = new Collider[12];
            int count = physics.OverlapCapsule(lower, upper, radius, hits, ~0, QueryTriggerInteraction.Ignore);
            if (count != 0)
                throw new InvalidOperationException($"{root.name}: capsule starts inside {hits[0].name} at {start}.");
            if (physics.CapsuleCast(lower, upper, radius, delta.normalized, out var hit, delta.magnitude))
                throw new InvalidOperationException($"{root.name}: route {start} toward {end} intersects {hit.collider.name}.");
        }

        private static string Measure(Transform root, string name, float w, float d, int floors, float door)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers)
                bounds.Encapsulate(renderer.bounds);
            return string.Join(",", name, F(w), F(d), F(bounds.min.x), F(bounds.max.x), F(bounds.min.y),
                F(bounds.max.y), F(bounds.min.z), F(bounds.max.z), floors.ToString(), door == 0 ? "" : F(door));
        }

        private static string F(float value) => value.ToString("0.000", CultureInfo.InvariantCulture);

        private static void PopulateShowcase(Scene scene, Dictionary<Plan, GameObject> prefabs)
        {
            var site = Group(null, "Architectural gallery");
            Block(site, "Courtyard", new Vector3(0, -0.29f, 0), new Vector3(57, 0.19f, 54), paving);
            Place(site, scene, prefabs[Plan.Hearth], -18, -17);
            Place(site, scene, prefabs[Plan.Gable], 0, -17);
            Place(site, scene, AssetDatabase.LoadAssetAtPath<GameObject>($"{Sample}/Sample House C02.prefab"), 18, -17);
            Place(site, scene, prefabs[Plan.Longhouse], -18, 0);
            Place(site, scene, prefabs[Plan.Townhouse], 0, 0);
            Place(site, scene, prefabs[Plan.Store], 18, 0);
            Place(site, scene, prefabs[Plan.Workshop], -18, 17);
            Place(site, scene, prefabs[Plan.Lodging], 0, 17);
            Place(site, scene, prefabs[Plan.Hall], 18, 17);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.58f, 0.63f, 0.71f);
            var sun = Group(null, "Gallery sunlight").gameObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.75f;
            sun.color = new Color(1f, 0.89f, 0.74f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(44, -28, 0);
            RenderSettings.sun = sun;

            var cameras = Group(null, "Review cameras");
            var overview = CameraAt(cameras, "01 Gallery", new Vector3(32, 41, 49), new Vector3(0, 1.3f, 0), 29);
            overview.tag = "MainCamera";
            overview.gameObject.AddComponent<AudioListener>();
            CameraAt(cameras, "02 Residences", new Vector3(-31, 13, -2), new Vector3(-1, 2.5f, -17), 16);
            CameraAt(cameras, "03 Civic buildings", new Vector3(-32, 13, 38), new Vector3(0, 2.8f, 17), 23);
            CameraAt(cameras, "04 Townhouse stairs", new Vector3(1.08f, 1.66f, -3.04f), new Vector3(3.25f, 1.75f, 0.4f));
            CameraAt(cameras, "05 Lodging guest floor", new Vector3(4.4f, 4.69f, 20.5f), new Vector3(-2.4f, 4.3f, 14.5f));
            CameraAt(cameras, "06 Workshop interior", new Vector3(-14.85f, 1.65f, 20.7f), new Vector3(-20.7f, 1.08f, 14.5f));
            CameraAt(cameras, "07 Hall interior", new Vector3(18, 1.65f, 21.1f), new Vector3(18, 1.3f, 13.65f));
            foreach (var camera in cameras.GetComponentsInChildren<Camera>())
                camera.enabled = camera == overview;
        }

        private static void Place(Transform parent, Scene scene, GameObject prefab, float x, float z)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.transform.SetParent(parent, false);
            instance.transform.SetLocalPositionAndRotation(new Vector3(x, 0, z), Quaternion.identity);
        }

        private static Camera CameraAt(Transform parent, string name, Vector3 eye, Vector3 target, float orthographic = 0)
        {
            var camera = Group(parent, name, eye).gameObject.AddComponent<Camera>();
            camera.transform.LookAt(target);
            camera.orthographic = orthographic > 0;
            camera.orthographicSize = orthographic;
            camera.fieldOfView = 68;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 180;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.22f, 0.30f, 0.38f);
            return camera;
        }

        private static void CaptureGallery()
        {
            var scene = EditorSceneManager.OpenPreviewScene($"{Root}/ArchitectureShowcase.unity");
            try
            {
                foreach (var camera in scene.GetRootGameObjects().Single(item => item.name == "Review cameras")
                             .GetComponentsInChildren<Camera>())
                {
                    camera.scene = scene;
                    Capture(camera);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static void Capture(Camera camera)
        {
            const int width = 1440;
            const int height = 900;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (RenderPipeline.SupportsRenderRequest(camera, request))
                    RenderPipeline.SubmitRenderRequest(camera, request);
                else
                {
                    camera.targetTexture = target;
                    camera.Render();
                }
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                File.WriteAllBytes($"{Evidence}/{camera.name.Replace(' ', '-')}.png", image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
            }
        }
    }
}
