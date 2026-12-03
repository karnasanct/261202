using System;
using System.Linq;
using Game.Simulation.Unity;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.Simulation.Editor
{
    public static class R6SceneBuilder
    {
        public const string ScenePath = "Assets/Game/Simulation/Scenes/R6_World.unity";
        public const string PlayableScenePath = "Assets/Game/Simulation/Scenes/R7_World.unity";
        public const string PersistentScenePath = "Assets/Game/Simulation/Scenes/R8_World.unity";
        public const string SocialScenePath = "Assets/Game/Simulation/Scenes/R9_World.unity";
        private const string Scenes = "Assets/Game/Simulation/Scenes";
        private const string Materials = Scenes + "/R6Materials";
        private const string FontPath = "Assets/Game/Simulation/Unity/UI/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private static readonly Color Ink = new Color32(235, 244, 243, 255);
        private static readonly Color Mint = new Color32(150, 235, 206, 255);

        [MenuItem("Game/Simulation/Rebuild R6 World")]
        private static void RebuildFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                Build();
        }

        public static void Build() => BuildWorld(false);

        [MenuItem("Game/Simulation/Rebuild R7 World")]
        private static void RebuildPlayableFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                BuildPlayable();
        }

        public static void BuildPlayable() => BuildWorld(true);

        [MenuItem("Game/Simulation/Rebuild R8 World")]
        private static void RebuildPersistentFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                BuildPersistent();
        }

        public static void BuildPersistent() => BuildWorld(true, persistent: true);

        [MenuItem("Game/Simulation/Rebuild R9 World")]
        private static void RebuildSocialFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                BuildSocial();
        }

        public static void BuildSocial() => BuildWorld(true, persistent: true, social: true);

        private static void BuildWorld(bool playable, bool persistent = false, bool social = false)
        {
            string scenePath = social ? SocialScenePath : persistent ? PersistentScenePath :
                playable ? PlayableScenePath : ScenePath;
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null || font.material == null)
                throw new InvalidOperationException("The R6 TMP font is missing.");
            if (!AssetDatabase.IsValidFolder(Materials))
                AssetDatabase.CreateFolder(Scenes, "R6Materials");

            var surface = GetMaterial("Ground", new Color(0.22f, 0.28f, 0.29f), playable);
            var lines = GetMaterial("Survey Lines", new Color(0.37f, 0.45f, 0.44f), playable);
            var markers = GetMaterial("Markers", Color.white, playable);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            const float side = 100 * R6World.SceneScale;
            Block("Ground", null, new Vector3(side / 2, -0.5f, side / 2),
                new Vector3(side, 1f, side), surface, true);
            var survey = new GameObject("Survey grid and boundary").transform;
            for (int i = 0; i <= 10; i++)
            {
                float offset = i * side / 10;
                float width = i == 0 || i == 10 ? 0.18f : 0.035f;
                Block("Survey X", survey, new Vector3(offset, 0f, side / 2),
                    new Vector3(width, 0.025f, side), lines);
                Block("Survey Z", survey, new Vector3(side / 2, 0f, offset),
                    new Vector3(side, 0.025f, width), lines);
            }

            var sun = new GameObject("Sun", typeof(Light));
            sun.transform.rotation = Quaternion.Euler(48, -34, 0);
            var light = sun.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.7f;
            light.color = new Color(1, 0.92f, 0.80f);
            light.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.61f, 0.68f, 0.76f);

            var world = new GameObject(playable ? "R7 Renewable World" : "R6 Renewable World").AddComponent<R6World>();
            if (persistent)
                world.name = social ? "R9 World Presentation" : "R8 World Presentation";
            var player = playable ? new GameObject("Player", typeof(R7Player))
                : new GameObject("Research Observer", typeof(CharacterController), typeof(R6Observer));
            player.transform.SetPositionAndRotation(new Vector3(17, 0.055f, 16), Quaternion.Euler(0, 35, 0));
            var controller = player.GetComponent<CharacterController>();
            if (controller != null)
            {
                controller.height = 1.8f;
                controller.center = new Vector3(0, 0.9f, 0);
                controller.radius = 0.28f;
            }
            var cameraObject = new GameObject("Observer Camera", typeof(Camera));
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(player.transform, false);
            cameraObject.transform.localPosition = new Vector3(0, 1.63f, 0);
            var camera = cameraObject.GetComponent<Camera>();
            camera.fieldOfView = 65;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 120;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.44f, 0.61f, 0.68f);
            var observer = player.GetComponent<R6Observer>();
            if (observer != null)
                observer.Bind(camera, world);

            var canvasObject = new GameObject("Research Overlay", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var canvas = canvasObject.GetComponent<RectTransform>();
            var telemetry = Panel(canvas, font, "World Status", new Vector2(0, 1),
                new Vector2(20, -20), new Vector2(525, 159), 18);
            telemetry.text = "RENEWABLE RESEARCH / SEED 42";
            var info = Panel(canvas, font, "Inspection", new Vector2(1, 1),
                new Vector2(-20, -20), new Vector2(368, 220), 18);
            info.text = "INSPECT";
            var controls = Panel(canvas, font, "Observer Controls", new Vector2(0, 0),
                new Vector2(20, 20), new Vector2(700, 110), 17);
            controls.text = "TAB  capture mouse     ESC  release     WASD  walk     E  inspect\nSPACE  run / pause     .  step     1 / 2 / 5  speed     R  reset\nGreen food  /  Amber fuel  /  Blue rest  /  Red danger";
            var crosshair = Label(Rect(canvas, "Aim", Vector2.one * 0.5f, Vector2.one * 0.5f,
                Vector2.zero, new Vector2(28, 28)), font, 22, TextAlignmentOptions.Center, Mint);
            crosshair.text = "+";
            new GameObject("Research Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
            world.Bind(observer, telemetry, info, markers);
            if (playable)
            {
                var participant = player.GetComponent<R7Player>();
                participant.Bind(camera, telemetry, info);
                world.BindPlayer(participant);
                telemetry.text = "EVERYDAY LIFE";
                info.text = "Approach and aim at a site or NPC.";
                controls.text = "TAB  capture mouse     ESC  release     WASD  walk\nE  gather / rest     I  pack     X  cancel action / offer";
                if (persistent)
                {
                    var host = new GameObject("Independent Simulation Host").AddComponent<R8Host>();
                    if (social)
                        host.EnableSocialScenario();
                    world.BindHost(host);
                    participant.BindLifecycle(host);
                    controls.text += "\nL  leave     K  return     F5 / F9  admin save / load";
                    if (social)
                        controls.text += "\nR9: B / V  ask / offer food     H / J  accept / decline help";
                }
            }

            if (!EditorSceneManager.SaveScene(scene, scenePath))
                throw new InvalidOperationException("Could not save " + scenePath);
            var scenes = EditorBuildSettings.scenes;
            var existing = scenes.FirstOrDefault(item => item.path == scenePath);
            if (existing == null)
                EditorBuildSettings.scenes = scenes.Append(new EditorBuildSettingsScene(scenePath, true)).ToArray();
            else if (!existing.enabled)
            {
                existing.enabled = true;
                EditorBuildSettings.scenes = scenes;
            }
            AssetDatabase.SaveAssets();
        }

        internal static TMP_Text Panel(RectTransform canvas, TMP_FontAsset font, string name, Vector2 anchor,
            Vector2 offset, Vector2 size, float fontSize)
        {
            var panel = Rect(canvas, name + " Panel", anchor, anchor, offset, size);
            var backdrop = panel.gameObject.AddComponent<Image>();
            backdrop.color = new Color32(13, 24, 30, 232);
            backdrop.raycastTarget = false;
            var topLeft = new Vector2(0, 1);
            var title = Rect(panel, name, topLeft, topLeft, new Vector2(14, -10),
                new Vector2(size.x - 28, size.y - 20));
            return Label(title, font, fontSize, TextAlignmentOptions.TopLeft, Ink);
        }

        internal static TMP_Text Label(RectTransform rect, TMP_FontAsset font, float size,
            TextAlignmentOptions alignment, Color color)
        {
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = size;
            label.alignment = alignment;
            label.color = color;
            label.overflowMode = TextOverflowModes.Truncate;
            label.raycastTarget = false;
            return label;
        }

        internal static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot,
            Vector2 offset, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
            return rect;
        }

        private static void Block(string name, Transform parent, Vector3 position, Vector3 scale,
            Material material, bool solid = false)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = scale;
            box.GetComponent<Renderer>().sharedMaterial = material;
            if (!solid)
                UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
        }

        private static Material GetMaterial(string name, Color color, bool reuse)
        {
            string path = Materials + "/" + name + ".mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("URP Lit shader is missing.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (reuse)
                return material != null ? material : throw new InvalidOperationException("Missing R6 material: " + path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.15f);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
