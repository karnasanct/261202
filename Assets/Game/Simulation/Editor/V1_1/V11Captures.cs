using System;
using System.IO;
using Game.Simulation.Unity;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Game.Simulation.Editor
{
    public static class V11Captures
    {
        private const string FontPath = "Assets/Game/Simulation/Unity/UI/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private static readonly Color Ink = new Color32(242, 234, 211, 255);
        private static readonly Color Muted = new Color32(173, 193, 181, 255);
        private static readonly Color Trade = new Color32(238, 192, 107, 255);
        private static readonly Color Water = new Color32(117, 210, 227, 255);
        private static readonly Color Living = new Color32(190, 212, 154, 255);

        [MenuItem("Game/Simulation/V1.1/Capture Survey and Evidence")]
        public static void Capture()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("V1.1 screenshots require a Unity Editor with graphics enabled.");
            if (SceneManager.GetActiveScene().path != V11Observer.ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
                EditorSceneManager.OpenScene(V11Observer.ScenePath);
            }

            var terrain = Terrain.activeTerrain;
            V11Survey.WriteEvidence(terrain);
            var camera = new GameObject("Survey capture camera", typeof(Camera)).GetComponent<Camera>();
            camera.gameObject.hideFlags = HideFlags.HideAndDontSave;
            camera.enabled = false;
            camera.farClipPlane = 3200f;
            camera.nearClipPlane = 0.12f;
            try
            {
                Plan(camera, true);
                Plan(camera, false);
                Perspective(camera, terrain, "03-square-north-ridge", V11Layout.Square.center, new Vector2(613, 1370), 0.5f);
                Perspective(camera, terrain, "04-north-exit", V11Layout.Dungeon[0], new Vector2(560, 1140), 3.5f);
                Perspective(camera, terrain, "05-upper-path-105m", V11Layout.BeforePortal(105), V11Layout.Portal, 2.5f);
                Perspective(camera, terrain, "06-entrance-28m", V11Layout.BeforePortal(28), V11Layout.Portal, 0f);
                Perspective(camera, terrain, "07-west-river-crossing",
                    new Vector2(V11Layout.BridgeX + 23f, V11Layout.CrossingZ + 8f),
                    new Vector2(V11Layout.BridgeX - 17f, V11Layout.CrossingZ - 4f), -1.5f);
                Perspective(camera, terrain, "08-trade-road",
                    new Vector2(1134, 684), V11Layout.Trade[3], -1.2f);
                camera.transform.SetPositionAndRotation(new Vector3(495, 255, 455),
                    Quaternion.LookRotation(new Vector3(680, 46, 1180) - new Vector3(495, 255, 455)));
                Save(camera, "09-regional-relief", 1600, 900);
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
            }
        }

        private static void Perspective(Camera camera, Terrain terrain, string filename, Vector2 origin,
            Vector2 facing, float pitchUp)
        {
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.orthographic = false;
            camera.fieldOfView = 53f;
            camera.aspect = 1600f / 900f;
            camera.transform.SetPositionAndRotation(V11Survey.Eye(terrain, origin),
                Quaternion.LookRotation(V11Layout.At(facing - origin, 0)) * Quaternion.Euler(-pitchUp, 0, 0));
            Save(camera, filename, 1600, 900);
        }

        private static void Plan(Camera camera, bool regional)
        {
            const int width = 1840;
            const int height = 1320;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(25, 35, 36, 255);
            camera.orthographic = true;
            camera.aspect = (float)width / height;
            camera.orthographicSize = regional ? 1080f : 402f;
            camera.transform.SetPositionAndRotation(regional ? new Vector3(1230, 500, 1000) :
                new Vector3(625, 500, 700), Quaternion.Euler(90, 0, 0));

            var map = new PlanOverlay(camera, width, height);
            try
            {
                map.Box(new Vector2(689, 0), new Vector2(390, 1188), new Color32(26, 36, 37, 255));
                map.Label(new Vector2(522, 555), "261202   /   V1.1", 20, Muted);
                map.Label(new Vector2(522, 496), regional ? "REGIONAL\nTERRAIN" : "MAIN VILLAGE\nRESERVE", 39, Ink);
                map.Label(new Vector2(522, 393), "NORTH-UP ORTHOGRAPHIC SURVEY\nX east  /  Z north  /  meters", 17, Muted);
                map.Box(new Vector2(684, 335), new Vector2(324, 1), Muted);
                map.Label(new Vector2(522, 308), regional
                    ? "2,000 × 2,000 m regional extent\n36 × 36 m central square"
                    : "330 × 350 m built reserve\n700 × 700 m living reserve\n36 × 36 m central square", 23, Ink);
                map.Key(190, Ink, regional ? "Dungeon path" : "Main roads · 5 m");
                map.Key(141, Trade, "Trade corridor");
                map.Key(92, Water, "River and crossing");
                map.Key(43, Ink, "Built envelope");
                map.Key(-6, Living, "Living envelope");
                map.Label(new Vector2(522, -136), regional
                    ? "Dungeon (650, 1320)\nSquare (500, 700)\nNeighbor (1750, 1000)"
                    : "Square (500, 700)\nN exit (500, 875)\nE exit (665, 700)\nS exit (500, 525)\nW exit (335, 700)", 21, Muted);

                map.Scale(regional ? 250 : 100);
                map.Label(new Vector2(799, -422), "N", 22, Ink);
                map.Line(new Vector2(824, -470), new Vector2(824, -427), 1.5f, Ink);
                map.Line(new Vector2(817, -438), new Vector2(824, -427), 1.5f, Ink);
                map.Line(new Vector2(831, -438), new Vector2(824, -427), 1.5f, Ink);

                if (regional)
                {
                    map.Envelope(V11Layout.Region, Ink);
                    for (int meter = 0; meter <= 2000; meter += 500)
                    {
                        var east = map.Project(new Vector2(meter, 0));
                        map.Line(east, east - new Vector2(0f, 10f), 1f, Ink);
                        map.Label(east + new Vector2(-14f, -14f), meter.ToString(), 18, Ink);
                        var north = map.Project(new Vector2(0, meter));
                        map.Line(north, north - new Vector2(10f, 0f), 1f, Ink);
                        map.Label(north + new Vector2(-65f, 12f), meter.ToString(), 18, Ink);
                    }
                    map.Envelope(V11Layout.NeighborBuilt, Ink);
                }

                map.Envelope(V11Layout.MainLiving, Living);
                map.Envelope(V11Layout.MainBuilt, Ink);
                map.Envelope(V11Layout.Square, Ink);
                for (int i = 0; i < V11Layout.Roads.Count; ++i)
                {
                    Color color = i == 5 || i == 6 ? Trade : Ink;
                    if (!regional && i == 6)
                        continue;
                    if (!regional && i == 4)
                    {
                        map.Line(map.Project(V11Layout.Dungeon[0]), map.Project(V11Layout.Dungeon[1]), 1.8f, Ink);
                        continue;
                    }
                    var road = V11Layout.Roads[i];
                    for (int j = 1; j < road.Count; ++j)
                    {
                        Vector2 from = road[j - 1];
                        Vector2 to = road[j];
                        if (!regional)
                        {
                            if (from.x > 900f)
                                break;
                            if (to.x > 900f)
                                to = Vector2.Lerp(from, to, (900f - from.x) / (to.x - from.x));
                        }
                        map.Line(map.Project(from), map.Project(to), 1.8f, color);
                    }
                }

                map.Anchor(new Vector2(V11Layout.BridgeX, V11Layout.CrossingZ), "WEST CROSSING", new Vector2(-124, -20), Water);
                map.Anchor(V11Layout.Square.center, "MAIN SQUARE", new Vector2(15, 35), Ink);
                if (regional)
                {
                    map.Anchor(V11Layout.Portal, "ENTRANCE", new Vector2(16, 29), Ink);
                    map.Anchor(V11Layout.NeighborCenter, "NEIGHBOR", new Vector2(-12, 78), Trade);
                }
                else
                {
                    map.Anchor(V11Layout.Dungeon[0], "N EXIT", new Vector2(15, 25), Ink);
                    map.Anchor(V11Layout.Trade[0], "E EXIT", new Vector2(14, -19), Trade);
                    map.Anchor(new Vector2(500, 525), "S EXIT", new Vector2(13, -11), Ink);
                    map.Anchor(new Vector2(335, 700), "W EXIT", new Vector2(-14, 32), Ink);
                }
                Canvas.ForceUpdateCanvases();
                Save(camera, regional ? "01-region-plan" : "02-main-settlement-plan", width, height);
            }
            finally
            {
                map.Dispose();
            }
        }

        private static void Save(Camera camera, string filename, int width, int height)
        {
            var destination = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var screenshot = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                var request = new RenderPipeline.StandardRequest { destination = destination };
                if (!RenderPipeline.SupportsRenderRequest(camera, request))
                    throw new InvalidOperationException("The active pipeline cannot capture the survey camera.");
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = destination;
                screenshot.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                screenshot.Apply();
                File.WriteAllBytes(Path.Combine(V11Survey.EvidenceFolder, filename + ".png"), screenshot.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                destination.Release();
                Object.DestroyImmediate(destination);
                Object.DestroyImmediate(screenshot);
            }
        }

        private sealed class PlanOverlay : IDisposable
        {
            private readonly Camera camera;
            private readonly int width;
            private readonly int height;
            private readonly RectTransform root;
            private readonly TMP_FontAsset font;

            public PlanOverlay(Camera camera, int width, int height)
            {
                this.camera = camera;
                this.width = width;
                this.height = height;
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
                var canvas = new GameObject("Survey annotation overlay", typeof(RectTransform), typeof(Canvas))
                    .GetComponent<Canvas>();
                canvas.gameObject.hideFlags = HideFlags.HideAndDontSave;
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                root = (RectTransform)canvas.transform;
                root.SetParent(camera.transform, false);
                root.sizeDelta = new Vector2(width, height);
                root.localPosition = 4f * Vector3.forward;
                root.localScale = Vector3.one * camera.orthographicSize * 2f / height;
            }

            public void Dispose() => Object.DestroyImmediate(root.gameObject);

            public Vector2 Project(Vector2 point)
            {
                Vector3 viewport = camera.WorldToViewportPoint(V11Layout.At(point, 0));
                return new Vector2((viewport.x - 0.5f) * width, (viewport.y - 0.5f) * height);
            }

            public void Box(Vector2 center, Vector2 size, Color color)
            {
                var graphic = new GameObject("Rule", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                graphic.transform.SetParent(root, false);
                graphic.rectTransform.anchoredPosition = center;
                graphic.rectTransform.sizeDelta = size;
                graphic.color = color;
                graphic.raycastTarget = false;
            }

            public void Line(Vector2 from, Vector2 to, float weight, Color color)
            {
                Vector2 delta = to - from;
                Box((from + to) / 2f, new Vector2(delta.magnitude, weight), color);
                root.GetChild(root.childCount - 1).localRotation =
                    Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            }

            public void Label(Vector2 topLeft, string text, float size, Color color)
            {
                var label = new GameObject("Annotation", typeof(RectTransform), typeof(TextMeshProUGUI))
                    .GetComponent<TextMeshProUGUI>();
                label.transform.SetParent(root, false);
                label.rectTransform.pivot = new Vector2(0, 1);
                label.rectTransform.anchoredPosition = topLeft;
                label.rectTransform.sizeDelta = new Vector2(350, 145);
                label.font = font;
                label.fontSize = size;
                label.text = text;
                label.color = color;
                label.alignment = TextAlignmentOptions.TopLeft;
                label.raycastTarget = false;
            }

            public void Envelope(Rect bounds, Color color)
            {
                Vector2 a = Project(bounds.min);
                Vector2 b = Project(bounds.max);
                var lowerRight = new Vector2(b.x, a.y);
                var upperLeft = new Vector2(a.x, b.y);
                Line(a, upperLeft, 1.6f, color);
                Line(upperLeft, b, 1.6f, color);
                Line(b, lowerRight, 1.6f, color);
                Line(lowerRight, a, 1.6f, color);
            }

            public void Anchor(Vector2 point, string name, Vector2 offset, Color color)
            {
                Vector2 p = Project(point);
                Box(p, new Vector2(8, 8), color);
                Vector2 label = p + offset;
                Line(p, label - new Vector2(0, 8), 1f, color);
                Label(label + new Vector2(3, 1), name, 17, color);
            }

            public void Key(float y, Color color, string label)
            {
                Line(new Vector2(522, y), new Vector2(551, y), 2, color);
                Label(new Vector2(567, y + 15), label, 21, Ink);
            }

            public void Scale(int meters)
            {
                var start = new Vector2(522, -470);
                Vector2 end = start + Vector2.right * (Project(new Vector2(meters, 0)) - Project(Vector2.zero)).x;
                Line(start, end, 3, Ink);
                Line(start + Vector2.down * 5, start + Vector2.up * 8, 2, Ink);
                Line(end + Vector2.down * 5, end + Vector2.up * 8, 2, Ink);
                Label(start + Vector2.down * 12, meters + " m", 22, Ink);
            }
        }
    }
}
