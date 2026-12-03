using System;
using System.IO;
using System.Linq;
using Game.Simulation.Unity;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Game.Simulation.Editor
{
    public static partial class V12SettlementAssembly
    {
        [MenuItem("Game/Simulation/V1.2/Capture Settlement Evidence")]
        public static void Capture()
        {
            if (SceneManager.GetActiveScene().path != V12PlacementGuides.ScenePath ||
                GameObject.Find(RootName) == null)
                throw new InvalidOperationException("Open the assembled settlement in Edit Mode.");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Unity graphics are required for screenshots.");

            var terrain = Terrain.activeTerrain;
            var camera = new GameObject("V1.2c evidence camera", typeof(Camera)).GetComponent<Camera>();
            camera.gameObject.hideFlags = HideFlags.HideAndDontSave;
            camera.enabled = false;
            camera.nearClipPlane = 0.12f;
            camera.farClipPlane = 2900f;
            try
            {
                PlanCapture(camera);
                Eye(camera, terrain, "02-square-north-ridge", new Vector2(500,700), new Vector2(618,1370));
                Eye(camera, terrain, "03-northeast-residential-lane", new Vector2(512,765), new Vector2(580,766));
                Eye(camera, terrain, "04-workshop-service-lane", new Vector2(588,637.5f), new Vector2(524,646));
                Transform house = FindSite("A01");
                LocalView(camera, house, "05-residence-threshold", new Vector3(0.20f, 1.65f, 6.8f),
                    new Vector3(0, 1.35f, 2.0f));
                Transform town = FindSite("A02");
                LocalView(camera, town, "06-townhouse-stair", new Vector3(2.80f, 1.65f, -3.39f),
                    new Vector3(3.38f, 3.30f, 2.25f));
                Transform lodging = FindSite("Lodging");
                LocalView(camera, lodging, "07-lodging-upper-floor", new Vector3(5.86f, 4.71f, 3.85f),
                    new Vector3(-3f, 4.22f, -0.4f));
                LocalView(camera, town, "08-townhouse-upper-floor", new Vector3(2.55f, 4.71f, 3.1f),
                    new Vector3(-2f, 4.35f, -2f));
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
            }
        }

        private static Transform FindSite(string id) => GameObject.Find(RootName).transform
            .Find("Editable prefab instances").Cast<Transform>()
            .First(item => item.name.StartsWith(id + " - ", StringComparison.Ordinal));

        private static void PlanCapture(Camera camera)
        {
            const int width = 1600;
            const int height = 1200;
            camera.orthographic = true;
            camera.orthographicSize = 151;
            camera.aspect = (float)width / height;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(29, 36, 35, 255);
            camera.transform.SetPositionAndRotation(new Vector3(506, 420, 694), Quaternion.Euler(90, 0, 0));
            var root = new GameObject("Survey annotations", typeof(RectTransform), typeof(Canvas));
            root.hideFlags = HideFlags.HideAndDontSave;
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            var rect = (RectTransform)canvas.transform;
            rect.SetParent(camera.transform, false);
            rect.localPosition = 4 * Vector3.forward;
            rect.localScale = Vector3.one * camera.orthographicSize * 2f / height;
            rect.sizeDelta = new Vector2(width, height);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/Game/Simulation/Unity/UI/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            Color cream = new Color32(246, 233, 195, 255);
            Color blue = new Color32(165, 220, 226, 255);
            Color shade = new Color32(29, 39, 36, 235);

            Vector2 Screen(Vector3 point)
            {
                Vector3 v = camera.WorldToViewportPoint(point);
                return new Vector2((v.x - 0.5f) * width, (v.y - 0.5f) * height);
            }

            void Box(Vector2 center, Vector2 size, Color color)
            {
                var graphic = new GameObject("Rule", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                graphic.transform.SetParent(rect, false);
                graphic.rectTransform.anchoredPosition = center;
                graphic.rectTransform.sizeDelta = size;
                graphic.color = color;
                graphic.raycastTarget = false;
            }

            void Label(Vector2 corner, string value, float fontSize, Color color)
            {
                var text = new GameObject("Map label", typeof(RectTransform), typeof(TextMeshProUGUI))
                    .GetComponent<TextMeshProUGUI>();
                text.transform.SetParent(rect, false);
                text.rectTransform.pivot = new Vector2(0, 1);
                text.rectTransform.anchoredPosition = corner;
                text.rectTransform.sizeDelta = new Vector2(310, 32);
                text.font = font;
                text.fontSize = fontSize;
                text.color = color;
                text.text = value;
                text.raycastTarget = false;
            }

            try
            {
                Box(new Vector2(-592, 502), new Vector2(360, 130), shade);
                Label(new Vector2(-753, 549), "V1.2c  /  SETTLEMENT", 26, cream);
                Label(new Vector2(-753, 510), "NORTH UP   ·   24 SITES   ·   METERS", 17, cream);
                Label(new Vector2(695, 541), "N", 25, cream);
                Box(new Vector2(728, 526), new Vector2(2, 21), cream);
                Box(new Vector2(728, 537), new Vector2(9, 2), cream);
                float bar = 25f * height / (camera.orthographicSize * 2);
                Box(new Vector2(-753 + bar / 2, 468), new Vector2(bar, 3), cream);
                Box(new Vector2(-753, 468), new Vector2(2, 11), cream);
                Box(new Vector2(-753 + bar, 468), new Vector2(2, 11), cream);
                Label(new Vector2(-753 + bar + 12, 480), "25 m", 17, cream);

                var guides = GameObject.Find("Placement Guides (Editor)").transform;
                foreach (Transform anchor in guides)
                {
                    Vector2 p = Screen(anchor.position);
                    bool well = anchor.name.StartsWith("Well", StringComparison.Ordinal);
                    float labelWidth = Mathf.Max(42, 8f * anchor.name.Length + (well ? 68 : 3));
                    Box(p + new Vector2(0, 28), new Vector2(labelWidth, 20), shade);
                    Label(p + new Vector2(-labelWidth / 2 + 4, 39),
                        anchor.name + (well ? " reserved" : ""), 16, well ? blue : cream);
                }
                Canvas.ForceUpdateCanvases();
                Save(camera, "01-settlement-plan", width, height);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void Eye(Camera camera, Terrain terrain, string filename, Vector2 start, Vector2 aim)
        {
            Vector3 origin = At(start, Ground(terrain, start) + V11Layout.EyeHeight);
            Vector3 target = At(aim, Ground(terrain, aim) + 2.1f);
            SetPerspective(camera, origin, target);
            Save(camera, filename, 1600, 900);
        }

        private static void LocalView(Camera camera, Transform root, string filename, Vector3 start, Vector3 aim)
        {
            SetPerspective(camera, root.TransformPoint(start), root.TransformPoint(aim));
            Save(camera, filename, 1600, 900);
        }

        private static void SetPerspective(Camera camera, Vector3 from, Vector3 to)
        {
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.orthographic = false;
            camera.aspect = 1600f / 900;
            camera.fieldOfView = 58f;
            camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
        }

        private static void Save(Camera camera, string filename, int width, int height)
        {
            Directory.CreateDirectory(Evidence);
            var surface = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = surface });
                RenderTexture.active = surface;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(Evidence, filename + ".png"), image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                surface.Release();
                Object.DestroyImmediate(surface);
                Object.DestroyImmediate(image);
            }
        }
    }
}
