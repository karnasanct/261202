using System;
using System.IO;
using System.Linq;
using Game.Simulation.Unity;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Game.Simulation.Editor
{
    public static class V11SceneBuilder
    {
        public const string DataFolder = "Assets/Game/Simulation/Scenes/V1_1_Data";
        public const string TerrainPath = DataFolder + "/Region Terrain.asset";
        private const string Scenes = "Assets/Game/Simulation/Scenes";
        private const string FontPath = "Assets/Game/Simulation/Unity/UI/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        private static readonly (string Name, Color32 Color)[] SurfaceTypes =
        {
            ("Grassland", new Color32(113, 124, 79, 255)),
            ("Flood Meadow", new Color32(145, 145, 91, 255)),
            ("Woodland Ground", new Color32(78, 101, 74, 255)),
            ("Exposed Stone", new Color32(143, 139, 125, 255)),
            ("River Gravel", new Color32(137, 126, 99, 255)),
            ("Packed Track", new Color32(179, 153, 112, 255)),
        };

        [MenuItem("Game/Simulation/V1.1/Rebuild Region")]
        private static void RebuildFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                Build();
        }

        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(DataFolder))
                AssetDatabase.CreateFolder(Scenes, "V1_1_Data");

            var terrain = BuildTerrain();
            var river = BuildRiver();
            var water = MaterialAsset("River", new Color32(63, 121, 134, 255), 0.16f);
            var bankStone = MaterialAsset("Crossing Stone", new Color32(122, 114, 100, 255), 0f);
            var paving = MaterialAsset("Deck and Portal", new Color32(155, 144, 122, 255), 0f);
            var recess = MaterialAsset("Portal Shadow", new Color32(43, 44, 40, 255), 0f);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assemble(scene, terrain, river, water, bankStone, paving, recess);
            if (!EditorSceneManager.SaveScene(scene, V11Observer.ScenePath))
                throw new IOException("Could not save the V1.1 regional scene.");
            RegisterScene();
            AssetDatabase.SaveAssets();
        }

        public static void AssembleFromAssets(Scene scene)
        {
            Assemble(scene, AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainPath),
                AssetDatabase.LoadAssetAtPath<Mesh>(DataFolder + "/River Surface.asset"),
                LoadMaterial("River"), LoadMaterial("Crossing Stone"), LoadMaterial("Deck and Portal"),
                LoadMaterial("Portal Shadow"));
        }

        private static void Assemble(Scene scene, TerrainData data, Mesh riverMesh, Material water, Material stone,
            Material paving, Material recess)
        {
            var terrain = Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();
            SceneManager.MoveGameObjectToScene(terrain.gameObject, scene);
            terrain.name = "Region Terrain (2000 m x 2000 m)";
            terrain.heightmapPixelError = 2f;
            terrain.drawInstanced = true;
            terrain.materialTemplate = LoadMaterial("Terrain URP");

            var river = Root(scene, "River | north to south", typeof(MeshFilter), typeof(MeshRenderer));
            river.GetComponent<MeshFilter>().sharedMesh = riverMesh;
            var riverRenderer = river.GetComponent<MeshRenderer>();
            riverRenderer.sharedMaterial = water;
            riverRenderer.shadowCastingMode = ShadowCastingMode.Off;

            BuildCrossing(scene, stone, paving);
            BuildPortal(scene, terrain, stone, paving, recess);
            BuildObserver(scene, terrain);
            BuildLight(scene);
        }

        private static TerrainData BuildTerrain()
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainPath);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, TerrainPath);
            }

            int resolution = V11Layout.HeightResolution;
            data.heightmapResolution = resolution;
            data.size = new Vector3(V11Layout.Extent, V11Layout.TerrainHeight, V11Layout.Extent);
            float spacing = V11Layout.Extent / (resolution - 1);
            var heights = new float[resolution, resolution];
            for (int z = 0; z < resolution; ++z)
            for (int x = 0; x < resolution; ++x)
                heights[z, x] = V11Layout.GroundHeight(x * spacing, z * spacing) / V11Layout.TerrainHeight;
            data.SetHeights(0, 0, heights);

            data.terrainLayers = SurfaceTypes.Select(type => SurfaceLayer(type.Name, type.Color)).ToArray();
            data.alphamapResolution = 1024;
            BakeSurface(data);
            EditorUtility.SetDirty(data);
            GetMaterial("Terrain URP", "Universal Render Pipeline/Terrain/Lit");
            return data;
        }

        private static void BakeSurface(TerrainData data)
        {
            int resolution = data.alphamapResolution;
            var alpha = new float[resolution, resolution, SurfaceTypes.Length];
            for (int row = 0; row < resolution; ++row)
            for (int column = 0; column < resolution; ++column)
            {
                float u = (column + 0.5f) / resolution;
                float v = (row + 0.5f) / resolution;
                float x = u * V11Layout.Extent;
                float z = v * V11Layout.Extent;
                float y = data.GetInterpolatedHeight(u, v);
                float slope = data.GetSteepness(u, v);
                var point = new Vector2(x, z);
                float river = Mathf.Abs(x - V11Layout.RiverX(z));
                float road = V11Layout.RoadDistance(point);
                float square = V11Layout.SquareDistance(point);
                float halfWidth = V11Layout.RoadWidth * 0.5f;
                float track = 1f - V11Layout.Smooth(halfWidth - 1.1f, halfWidth + 1.1f, road);
                if (V11Layout.Square.Contains(point))
                    track = 1f;
                else if (square < 1.5f)
                    track = Mathf.Max(track, 1f - V11Layout.Smooth(0f, 1.5f, square));
                track *= V11Layout.Smooth(10f, 13.5f, river);

                float gravel = (1f - V11Layout.Smooth(10.5f, 18.5f, river)) * (1f - track);
                float available = 1f - track - gravel;
                float noise = Mathf.PerlinNoise(x * 0.008f, z * 0.008f);
                float rock = Mathf.Max(V11Layout.Smooth(18f, 28f, slope + noise * 4f),
                    V11Layout.Smooth(69f, 105f, y + noise * 18f)) * available;
                available -= rock;
                float woodlandNorth = V11Layout.Smooth(850f, 1130f, z + 95f * noise);
                float woodlandEast = V11Layout.Smooth(1110f, 1480f, x) *
                    V11Layout.Smooth(1000f, 1370f, z + 110f * noise);
                float woods = Mathf.Max(woodlandNorth, woodlandEast) *
                    V11Layout.Smooth(0.28f, 0.70f, noise + y * 0.003f) * available;
                available -= woods;
                float floodplain = (1f - V11Layout.Smooth(65f, 188f, river + 32f * noise)) *
                    (1f - V11Layout.Smooth(940f, 1240f, z));
                float eastMeadow = (1f - V11Layout.Smooth(72f, 232f, Vector2.Distance(point,
                    new Vector2(790f, 566f)))) * V11Layout.Smooth(0.22f, 0.60f, noise);
                float openGround = V11Layout.Smooth(0.4f, 0.77f, noise) *
                    (1f - V11Layout.Smooth(5f, 14f, slope)) * 0.65f;
                float meadow = Mathf.Max(floodplain, eastMeadow, openGround) * available;

                alpha[row, column, 0] = available - meadow;
                alpha[row, column, 1] = meadow;
                alpha[row, column, 2] = woods;
                alpha[row, column, 3] = rock;
                alpha[row, column, 4] = gravel;
                alpha[row, column, 5] = track;
            }
            data.SetAlphamaps(0, 0, alpha);
        }

        private static TerrainLayer SurfaceLayer(string name, Color color)
        {
            string layerPath = DataFolder + "/" + name + ".terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, layerPath);
            }
            const int side = 64;
            var pixels = new Color[side * side];
            for (int z = 0; z < side; ++z)
            for (int x = 0; x < side; ++x)
            {
                float variation = 1f + 0.15f * (TileNoise(x, z, side, 4) - 0.5f) +
                    0.12f * (TileNoise(x, z, side, 11) - 0.5f) +
                    0.10f * (TileNoise(x, z, side, 29) - 0.5f);
                pixels[z * side + x] = new Color(color.r * variation, color.g * variation, color.b * variation, 1);
            }

            string texturePath = DataFolder + "/" + name + " Tile.asset";
            var tile = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (tile == null)
            {
                tile = new Texture2D(side, side, TextureFormat.RGBA32, true) { name = name + " Tile" };
                AssetDatabase.CreateAsset(tile, texturePath);
            }
            else if (tile.width != side || tile.height != side)
            {
                tile.Reinitialize(side, side, TextureFormat.RGBA32, true);
            }
            tile.wrapMode = TextureWrapMode.Repeat;
            tile.anisoLevel = 8;
            tile.SetPixels(pixels);
            tile.Apply();
            layer.diffuseTexture = tile;
            layer.tileSize = new Vector2(12, 12);
            layer.smoothness = 0f;
            layer.smoothnessSource = TerrainLayerSmoothnessSource.ConstantOnly;
            EditorUtility.SetDirty(tile);
            EditorUtility.SetDirty(layer);
            return layer;
        }

        private static float TileNoise(int x, int z, int side, float period)
        {
            float u = (float)x / side;
            float v = (float)z / side;
            float east = 20f + period * u;
            float north = 35f + period * v;
            float southBand = Mathf.Lerp(Mathf.PerlinNoise(east, north),
                Mathf.PerlinNoise(east - period, north), u);
            float northBand = Mathf.Lerp(Mathf.PerlinNoise(east, north - period),
                Mathf.PerlinNoise(east - period, north - period), u);
            return Mathf.Lerp(southBand, northBand, v);
        }

        private static Mesh BuildRiver()
        {
            const int segments = 500;
            var vertices = new Vector3[(segments + 1) * 2];
            var triangles = new int[segments * 6];
            for (int i = 0; i <= segments; ++i)
            {
                float z = i * V11Layout.Extent / segments;
                float x = V11Layout.RiverX(z);
                float y = V11Layout.WaterY(z);
                vertices[2 * i] = new Vector3(x - 13f, y, z);
                vertices[2 * i + 1] = new Vector3(x + 13f, y, z);
                if (i == segments)
                    continue;
                int v = i * 2;
                int t = i * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 2;
                triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1;
                triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }
            string path = DataFolder + "/River Surface.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = "River Surface" };
                AssetDatabase.CreateAsset(mesh, path);
            }
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static void BuildCrossing(Scene scene, Material stone, Material paving)
        {
            var root = Root(scene, "West crossing | 5 m clear").transform;
            root.position = new Vector3(V11Layout.BridgeX, V11Layout.BridgeY, V11Layout.CrossingZ);
            float deckLength = V11Layout.BridgeHalfSpan * 2f;
            Block("Deck", root, new Vector3(0, -0.14f, 0), new Vector3(deckLength, 0.28f, 5.6f), paving);
            foreach (float side in new[] { -1f, 1f })
            {
                Block("Low parapet", root, new Vector3(0, 0.43f, side * 2.65f),
                    new Vector3(deckLength - 2f, 0.86f, 0.3f), stone);
                Block("Stone pier", root, new Vector3(side * 5.9f, -2.5f, 0),
                    new Vector3(1.35f, 4.7f, 3.7f), stone);
                Block("Bank seat", root, new Vector3(side * 14.5f, -0.55f, 0),
                    new Vector3(2.8f, 0.78f, 5.2f), stone);
            }
        }

        private static void BuildPortal(Scene scene, Terrain terrain, Material stone, Material paving, Material recess)
        {
            var root = Root(scene, "Entrance survey marker | closed recess").transform;
            Vector3 position = V11Layout.At(V11Layout.Portal, 0f);
            position.y = terrain.SampleHeight(position);
            root.position = position;
            Vector2 towardPath = V11Layout.BeforePortal(20f) - V11Layout.Portal;
            root.rotation = Quaternion.LookRotation(V11Layout.At(towardPath, 0f));
            Block("Recess back", root, new Vector3(0, 0.95f, -0.25f),
                new Vector3(2.55f, 2.15f, 0.35f), recess);
            foreach (float side in new[] { -1f, 1f })
            {
                Block("Jamb", root, new Vector3(side * 1.33f, 0.96f, 0.25f),
                    new Vector3(0.42f, 2.4f, 1.35f), stone);
                var shoulder = Block("Rock shoulder", root, new Vector3(side * 2.05f, 0.3f, -0.25f),
                    new Vector3(1.45f, 1.6f, 2.5f), stone);
                shoulder.transform.localRotation = Quaternion.Euler(6, side * 19f, side * 16f);
            }
            Block("Lintel", root, new Vector3(0, 2.22f, 0.24f),
                new Vector3(3.08f, 0.42f, 1.32f), paving);
        }

        private static void BuildObserver(Scene scene, Terrain terrain)
        {
            var root = Root(scene, "V1.1 Research Observer", typeof(V11Observer));
            var motor = root.GetComponent<CharacterController>();
            motor.height = 1.8f;
            motor.radius = 0.28f;
            motor.center = 0.9f * Vector3.up;
            motor.slopeLimit = 42f;
            motor.stepOffset = 0.30f;
            motor.skinWidth = 0.035f;
            Vector3 start = V11Layout.At(V11Layout.Square.center, 0);
            start.y = terrain.SampleHeight(start) + 0.04f;
            root.transform.SetPositionAndRotation(start,
                Quaternion.LookRotation(V11Layout.At(V11Layout.Portal - V11Layout.Square.center, 0)));
            var camera = Root(scene, "Observer Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.GetUniversalAdditionalCameraData();
            camera.tag = "MainCamera";
            camera.transform.SetParent(root.transform, false);
            camera.transform.localPosition = V11Layout.EyeHeight * Vector3.up;
            camera.fieldOfView = 62;
            camera.nearClipPlane = 0.12f;
            camera.farClipPlane = 3100;
            root.GetComponent<V11Observer>().Bind(camera, terrain);

            var hud = Root(scene, "Research controls", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            hud.renderMode = RenderMode.ScreenSpaceOverlay;
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null || font.material == null)
                throw new InvalidOperationException("V1.1 requires the shared research TMP font.");
            var label = Root(scene, "Observer keyboard help", typeof(RectTransform), typeof(TextMeshProUGUI))
                .GetComponent<TextMeshProUGUI>();
            label.transform.SetParent(hud.transform, false);
            label.rectTransform.anchorMin = new Vector2(0, 0);
            label.rectTransform.anchorMax = new Vector2(1, 0);
            label.rectTransform.pivot = new Vector2(0, 0);
            label.rectTransform.offsetMin = new Vector2(18, 14);
            label.rectTransform.offsetMax = new Vector2(-18, 76);
            label.font = font;
            label.fontSize = 16;
            label.enableAutoSizing = true;
            label.fontSizeMin = 9;
            label.fontSizeMax = 16;
            label.color = new Color32(251, 242, 220, 255);
            label.text = "RESEARCH OBSERVER   |   Click / Tab to capture   ·   Esc to release   ·   WASD + mouse\n" +
                "QA WAYPOINTS   1 Square   ·   2 North exit   ·   3 Upper path   ·   4 Entrance   ·   5 River   ·   6 Trade";
            label.raycastTarget = false;
        }

        private static void BuildLight(Scene scene)
        {
            var sun = Root(scene, "Afternoon Light", typeof(Light)).GetComponent<Light>();
            sun.GetUniversalAdditionalLightData();
            sun.transform.rotation = Quaternion.Euler(40f, -48f, 0f);
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.85f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            if (scene != SceneManager.GetActiveScene())
                return;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.65f, 0.70f, 0.76f);
            RenderSettings.fog = false;
        }

        private static GameObject Root(Scene scene, string name, params Type[] components)
        {
            var item = new GameObject(name, components);
            SceneManager.MoveGameObjectToScene(item, scene);
            return item;
        }

        private static GameObject Block(string name, Transform root, Vector3 position, Vector3 size, Material material)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            SceneManager.MoveGameObjectToScene(block, root.gameObject.scene);
            block.transform.SetParent(root, false);
            block.transform.localPosition = position;
            block.transform.localScale = size;
            block.GetComponent<MeshRenderer>().sharedMaterial = material;
            return block;
        }

        private static Material MaterialAsset(string name, Color color, float smoothness)
        {
            var material = GetMaterial(name, "Universal Render Pipeline/Lit");
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material LoadMaterial(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>(DataFolder + "/" + name + ".mat");

        private static Material GetMaterial(string name, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null)
                throw new InvalidOperationException("Missing shader " + shaderName);
            var material = LoadMaterial(name);
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, DataFolder + "/" + name + ".mat");
            }
            material.shader = shader;
            return material;
        }

        private static void RegisterScene()
        {
            var existing = EditorBuildSettings.scenes;
            if (existing.Count(item => item.path == V11Observer.ScenePath) == 1 &&
                existing.Any(item => item.path == V11Observer.ScenePath && item.enabled))
                return;
            EditorBuildSettings.scenes = existing.Where(item => item.path != V11Observer.ScenePath)
                .Append(new EditorBuildSettingsScene(V11Observer.ScenePath, true)).ToArray();
        }
    }
}
