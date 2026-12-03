using System;
using System.Collections.Generic;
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
    public static class V12SampleHouse
    {
        private const string Kit = "Assets/ThirdParty/Environment/Medieval Village MegaKit[Standard]";
        private const string Data = "Assets/Game/Simulation/Scenes/V1_2_SampleHouse";
        private const string House = "Sample House C02";
        private const string Evidence = "Logs/V1.2a";
        private const float Height = 3.1f;
        private static readonly Vector3 Site = new Vector3(451, 0, 621);

        [MenuItem("Game/Simulation/V1.2/Build or Frame Sample House")]
        public static void Build()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != V12PlacementGuides.ScenePath)
                throw new InvalidOperationException("Open V1_2_Settlement in Edit Mode first.");
            bool hadUnsavedChanges = scene.isDirty;
            var roots = scene.GetRootGameObjects();
            var parent = roots.Single(item => item.name == "Director Authored Content").transform;
            var previous = parent.Find(House);
            if (previous != null)
            {
                Frame(previous);
                return;
            }
            var terrain = roots.Select(item => item.GetComponent<Terrain>()).First(item => item != null);
            if (roots.SelectMany(item => item.GetComponentsInChildren<Renderer>())
                .Any(item => item.bounds.min.x < Site.x + 4.8f && item.bounds.max.x > Site.x - 4.8f &&
                    item.bounds.min.z < Site.z + 4.8f && item.bounds.max.z > Site.z - 4.8f))
                throw new InvalidOperationException("C02 is occupied. Existing placements were preserved.");
            float ground = float.MinValue;
            for (int x = -4; x <= 4; x++)
            for (int z = -4; z <= 4; z++)
                ground = Mathf.Max(ground, terrain.SampleHeight(Site + new Vector3(x, 0, z)) + terrain.transform.position.y);
            if (!AssetDatabase.IsValidFolder(Data))
                AssetDatabase.CreateFolder("Assets/Game/Simulation/Scenes", "V1_2_SampleHouse");

            var look = new Dictionary<string, Material>
            {
                ["wood"] = MaterialFor("Timber", "WoodTrim", Color.white),
                ["plaster"] = MaterialFor("Plaster", "Plaster", Color.white),
                ["rock"] = MaterialFor("Stone", "RockTrim", Color.white),
                ["tile"] = MaterialFor("Roof Tile", "RoundTiles", Color.white),
                ["floor"] = MaterialFor("Floorboards", "WoodTrim", new Color(0.74f, 0.69f, 0.60f)),
            };
            var root = new GameObject(House).transform;
            root.SetParent(parent, false);
            root.position = Site + Vector3.up * (ground + 0.065f);
            try
            {
                Block(root, "Stone footing and continuous walking surface", new Vector3(0,-0.22f,0),
                    new Vector3(8,0.42f,8), look["rock"]);
                for (int i = -3; i <= 3; i += 2)
                {
                    for (int j = -3; j <= 3; j += 2)
                        Part(root, look, "Floor_WoodDark", new Vector3(i, -0.013f, j), 0, new Vector3(2, 0.024f, 2), false);
                    if (i != -1)
                        Part(root, look, i == 1 ? "Wall_Plaster_Window_Wide_Flat" : "Wall_Plaster_Straight",
                            new Vector3(i, 0, 3.91f), 180, new Vector3(2, Height, 0.41f), true);
                    Part(root, look, i == 1 ? "Wall_Plaster_Window_Wide_Flat" : "Wall_Plaster_Straight",
                        new Vector3(i, 0, -3.91f), 0, new Vector3(2, Height, 0.41f), true);
                    Part(root, look, i == 1 ? "Wall_Plaster_Window_Wide_Flat" : "Wall_Plaster_Straight",
                        new Vector3(-3.91f, 0, i), 90, new Vector3(2, Height, 0.41f), true);
                    Part(root, look, i == -1 ? "Wall_Plaster_Window_Wide_Flat" : "Wall_Plaster_Straight",
                        new Vector3(3.91f, 0, i), -90, new Vector3(2, Height, 0.41f), true);
                }
                foreach (float side in new[] { -1f, 1f })
                    Block(root, "Door jamb infill", new Vector3(-1f + side * 0.83f, Height / 2f, 3.91f),
                        new Vector3(0.34f, Height, 0.38f), look["plaster"]);
                Block(root, "Door lintel infill", new Vector3(-1f, 2.65f, 3.91f),
                    new Vector3(1.32f, 0.90f, 0.38f), look["wood"]);
                Part(root, look, "DoorFrame_Flat_WoodDark", new Vector3(-1, 0, 3.93f),
                    180, new Vector3(1.61f, 2.27f, 0.42f), false);
                Part(root, look, "Roof_RoundTiles_8x8", new Vector3(0, Height - 0.39f, 0), 0,
                    new Vector3(9.35f, 2.94f, 9.3f), false);
                foreach (float side in new[] { -1f, 1f })
                    Part(root, look, "Roof_Front_Brick8", new Vector3(0, Height - 0.02f, side * 3.91f),
                        side > 0 ? 180 : 0, new Vector3(8.08f, 2.43f, 0.40f), false);
                Block(root, "Entry landing", new Vector3(-1, -0.15f, 4.30f),
                    new Vector3(1.65f, 0.29f, 0.85f), look["rock"]);
                Part(root, look, "Prop_Crate", new Vector3(2.65f, 0f, -2.65f), 13,
                    new Vector3(0.67f, 0.66f, 0.67f), true);
                Physics.SyncTransforms();
                Verify(root);
                var prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(root.gameObject, $"{Data}/{House}.prefab",
                    InteractionMode.AutomatedAction);
                if (prefab == null)
                    throw new IOException("Could not save the reusable sample prefab.");
                if (!hadUnsavedChanges && !EditorSceneManager.SaveScene(scene))
                    throw new IOException("Could not save the sample house.");
                AssetDatabase.SaveAssets();
                Frame(root);
            }
            catch
            {
                Object.DestroyImmediate(root.gameObject);
                throw;
            }
        }

        private static void Part(Transform parent, Dictionary<string, Material> palette, string name,
            Vector3 basePoint, float yaw, Vector3 dimensions, bool collision)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{Kit}/FBX/{name}.fbx");
            if (asset == null)
                throw new FileNotFoundException(name);
            var placement = new GameObject(name).transform;
            placement.SetParent(parent, false);
            placement.SetLocalPositionAndRotation(basePoint, Quaternion.Euler(0, yaw, 0));
            var fit = new GameObject("Fit").transform;
            fit.SetParent(placement, false);
            var model = Object.Instantiate(asset, fit, false);
            model.name = "Imported geometry";
            var filters = model.GetComponentsInChildren<MeshFilter>();
            var bounds = new Bounds();
            bool first = true;
            foreach (var filter in filters)
            {
                var meshBounds = filter.sharedMesh.bounds;
                Matrix4x4 toFit = fit.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 offset = Vector3.Scale(meshBounds.extents, new Vector3(x, y, z));
                    Vector3 point = toFit.MultiplyPoint3x4(meshBounds.center + offset);
                    if (first)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        first = false;
                    }
                    else bounds.Encapsulate(point);
                }

                var renderer = filter.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = renderer.sharedMaterials.Select(material =>
                {
                    string key = material != null ? material.name.ToLowerInvariant() : "";
                    if (name.StartsWith("Floor_", StringComparison.Ordinal)) return palette["floor"];
                    if (key.Contains("tile")) return palette["tile"];
                    if (key.Contains("plaster")) return palette["plaster"];
                    if (key.Contains("rock") || key.Contains("brick")) return palette["rock"];
                    if (key.Contains("wood") || name == "Prop_Crate") return palette["wood"];
                    return palette[name.StartsWith("Roof_Round", StringComparison.Ordinal) ? "tile" : "plaster"];
                }).ToArray();
                if (collision && name != "Wall_Plaster_Straight")
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            }
            fit.localScale = new Vector3(dimensions.x / bounds.size.x, dimensions.y / bounds.size.y,
                dimensions.z / bounds.size.z);
            fit.localPosition = -Vector3.Scale(fit.localScale,
                new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
            if (collision && name == "Wall_Plaster_Straight")
            {
                var solidWall = placement.gameObject.AddComponent<BoxCollider>();
                solidWall.center = Vector3.up * dimensions.y * 0.5f;
                solidWall.size = dimensions;
            }
        }
        private static Material MaterialFor(string name, string texture, Color tint)
        {
            string path = $"{Data}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var result = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            result.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Kit}/Textures/T_{texture}_BaseColor.png"));
            result.SetColor("_BaseColor", tint);
            result.SetFloat("_Smoothness", 0.10f);
            result.SetFloat("_Cull", (float)CullMode.Off);
            AssetDatabase.CreateAsset(result, path);
            return result;
        }

        private static void Block(Transform parent, string name, Vector3 center, Vector3 size, Material material)
        {
            var item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = center;
            item.transform.localScale = size;
            item.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static void Verify(Transform root)
        {
            Vector3 front = root.TransformPoint(-1f, 0f, 5.3f);
            Vector3 foot = front + Vector3.up * 0.34f;
            if (Physics.CapsuleCast(foot, foot + Vector3.up * 1.24f, 0.28f, Vector3.back,
                    out var obstruction, 7.5f))
                throw new InvalidOperationException($"The observer capsule hit {obstruction.collider.name} at {obstruction.distance:F2} m.");
            if (!Physics.Raycast(root.TransformPoint(0, 1, 0), Vector3.down, out var floor, 1.2f) ||
                !floor.collider.transform.IsChildOf(root))
                throw new InvalidOperationException("The interior floor has no support collider.");
            if (!Physics.Raycast(root.TransformPoint(0, 1, -2.4f), Vector3.right, out var wall, 4.3f) ||
                !wall.collider.transform.IsChildOf(root))
                throw new InvalidOperationException("The side wall has no blocking collision.");

            Directory.CreateDirectory(Evidence);
            File.WriteAllText(Path.Combine(Evidence, "sample-house.txt"),
                $"scene={SceneManager.GetActiveScene().path}\nsite={root.position}\nfootprint=8 x 8 m\n" +
                "entrance capsule sweep=clear\ninterior support collider=pass\nside wall collision=pass\n");
        }

        private static void Frame(Transform root)
        {
            Selection.activeTransform = root;
            SceneView.lastActiveSceneView?.LookAt(root.position + Vector3.up * 2.2f,
                Quaternion.Euler(19f, 202f, 0f), 12f, false, true);
        }
    }
}
