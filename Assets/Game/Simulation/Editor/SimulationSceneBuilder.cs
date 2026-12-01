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
    public static class SimulationSceneBuilder
    {
        public const string ScenePath = "Assets/Game/Simulation/Scenes/R0_Simulation.unity";
        private const string FontPath = "Assets/Game/Simulation/Unity/UI/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        private static readonly Color Background = new Color32(10, 18, 26, 255);
        private static readonly Color Card = new Color32(19, 32, 43, 255);
        private static readonly Color Field = new Color32(11, 24, 34, 255);
        private static readonly Color ButtonFace = new Color32(32, 53, 66, 255);
        private static readonly Color Ink = new Color32(229, 240, 246, 255);
        private static readonly Color Muted = new Color32(151, 175, 189, 255);
        private static readonly Color Teal = new Color32(102, 220, 198, 255);
        private static readonly Color Amber = new Color32(255, 199, 112, 255);

        [MenuItem("Game/Simulation/Rebuild R0 Simulation Scene")]
        private static void RebuildFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                Build();
        }

        public static void Build()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null || font.material == null || !font.material.shader.isSupported)
                throw new InvalidOperationException("The simulation viewer needs a supported TMP font asset.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera", typeof(Camera));
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(0, 0, -10);
            camera.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor;
            camera.GetComponent<Camera>().backgroundColor = Background;
            camera.GetComponent<Camera>().orthographic = true;

            var canvasObject = new GameObject("Simulation Canvas", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var view = new ViewLayout(font);
            var ui = new SimulationViewer.Bindings();
            view.Build(canvasObject.GetComponent<RectTransform>(), ui);
            canvasObject.AddComponent<SimulationViewer>().Bind(ui);

            var input = new GameObject("Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
            input.GetComponent<EventSystem>().firstSelectedGameObject = ui.RunPause.gameObject;

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save " + ScenePath);

            var scenes = EditorBuildSettings.scenes;
            var existing = scenes.FirstOrDefault(entry => entry.path == ScenePath);
            if (existing == null)
                EditorBuildSettings.scenes = scenes.Append(new EditorBuildSettingsScene(ScenePath, true)).ToArray();
            else if (!existing.enabled)
            {
                existing.enabled = true;
                EditorBuildSettings.scenes = scenes;
            }

            AssetDatabase.SaveAssets();
        }

        private sealed class ViewLayout
        {
            private readonly TMP_FontAsset font;

            public ViewLayout(TMP_FontAsset font) => this.font = font;

            public void Build(RectTransform canvas, SimulationViewer.Bindings ui)
            {
                var backdrop = Block(canvas, "Background", Background);
                var content = Place(backdrop, "Content", Vector2.zero, Vector2.one,
                    new Vector2(24, 24), new Vector2(-24, -12));
                BuildHeader(content, ui);

                var map = Place(content, "World Map", Vector2.zero, Vector2.one,
                    Vector2.zero, new Vector2(-394, -151));
                Paint(map, Card);
                BuildMap(map, ui);

                var sidebar = Place(content, "Controls and Inspection", Vector2.right, Vector2.one,
                    new Vector2(-378, 0), new Vector2(0, -151));
                Paint(sidebar, Card);
                BuildSidebar(sidebar, ui);
            }

            private void BuildHeader(RectTransform parent, SimulationViewer.Bindings ui)
            {
                Text(Top(parent, "Title", 1, 40), "World Simulation", 34, Ink, FontStyles.Bold);
                Text(Top(parent, "Subtitle", 42, 20), "10 logical ticks per simulated second", 16, Muted);

                var state = Place(parent, "Playback Status", Vector2.one, Vector2.one,
                    new Vector2(-126, -47), new Vector2(0, -11));
                Paint(state, Card);
                ui.Status = Text(Fill(state, "Status"), "PAUSED", 16, Muted, FontStyles.Bold, true);

                var strip = Top(parent, "Telemetry", 76, 58);
                ui.SimTime = Metric(strip, 0, "SIM TIME", "0.00 s");
                ui.Tick = Metric(strip, 1, "TICK", "0");
                ui.Population = Metric(strip, 2, "POPULATION", "8");
                ui.Speed = Metric(strip, 3, "SPEED", "1x");
                ui.Processing = Metric(strip, 4, "TICK COST", "0.000 ms");
                ui.Backlog = Metric(strip, 5, "BACKLOG", "0");
            }

            private TMP_Text Metric(RectTransform parent, int index, string label, string value)
            {
                var cell = Place(parent, label + " Metric", new Vector2(index / 6f, 0),
                    new Vector2((index + 1) / 6f, 1), Vector2.zero,
                    new Vector2(index == 5 ? 0 : -8, 0));
                Paint(cell, Card);
                Text(Top(cell, "Caption", 5, 20, 12), label, 13, Muted, FontStyles.Bold);
                return Text(Top(cell, "Value", 24, 28, 12), value, 23, Ink, FontStyles.Bold);
            }

            private void BuildMap(RectTransform map, SimulationViewer.Bindings ui)
            {
                Text(Top(map, "Map Title", 12, 30, 16), "World map", 24, Ink, FontStyles.Bold);
                Text(Top(map, "Map Help", 45, 20, 16), "Click an agent to inspect its current position.", 15, Muted);
                var plot = Place(map, "Agent Plot", Vector2.zero, Vector2.one,
                    new Vector2(7, 49), new Vector2(-7, -73));
                ui.Plot = plot.gameObject.AddComponent<AgentPlot>();

                ui.Dimensions = Text(Place(map, "Bounds", Vector2.zero, Vector2.right,
                    new Vector2(16, 14), new Vector2(-190, 39)), "", 15, Muted);
                Text(Place(map, "Agent Legend", Vector2.right, Vector2.right,
                    new Vector2(-169, 14), new Vector2(-104, 39)), "Agent", 15, Teal, FontStyles.Bold);
                Text(Place(map, "Selection Legend", Vector2.right, Vector2.right,
                    new Vector2(-91, 14), new Vector2(-14, 39)), "Selected", 15, Amber, FontStyles.Bold);
            }

            private void BuildSidebar(RectTransform sidebar, SimulationViewer.Bindings ui)
            {
                Section(sidebar, 14, "Playback");
                var row = Top(sidebar, "Playback Controls", 49, 38, 16);
                ui.RunPause = MakeButton(Cell(row, 0, 3, "Run Pause Button"), "Run", out ui.RunLabel, true);
                ui.Step = MakeButton(Cell(row, 1, 3, "Step Button"), "Step", out _);
                ui.Reset = MakeButton(Cell(row, 2, 3, "Reset Button"), "Reset", out _);

                row = Top(sidebar, "Speed Controls", 95, 34, 16);
                ui.Speed1 = MakeButton(Cell(row, 0, 3, "Speed 1 Button"), "1x", out ui.Speed1Label);
                ui.Speed2 = MakeButton(Cell(row, 1, 3, "Speed 2 Button"), "2x", out ui.Speed2Label);
                ui.Speed5 = MakeButton(Cell(row, 2, 3, "Speed 5 Button"), "5x", out ui.Speed5Label);

                Divider(sidebar, 150);
                Section(sidebar, 162, "Agent inspection");
                ui.Selection = Text(Top(sidebar, "Selected Agent", 193, 32, 16), "No agent selected", 17, Amber);
                row = Top(sidebar, "Selection Controls", 232, 33, 16);
                ui.Previous = MakeButton(Cell(row, 0, 2, "Previous Agent Button"), "Previous", out _);
                ui.Next = MakeButton(Cell(row, 1, 2, "Next Agent Button"), "Next", out _);

                Divider(sidebar, 284);
                Section(sidebar, 296, "World settings");
                row = Top(sidebar, "Population and Seed", 332, 58, 16);
                ui.PopulationField = MakeField(Cell(row, 0, 2, "Population"), "Population", "8", false);
                ui.SeedField = MakeField(Cell(row, 1, 2, "Seed"), "Seed", "42", false);
                row = Top(sidebar, "Dimensions", 396, 58, 16);
                ui.WidthField = MakeField(Cell(row, 0, 2, "Width"), "Width", "100", true);
                ui.HeightField = MakeField(Cell(row, 1, 2, "Height"), "Height", "100", true);
                ui.Apply = MakeButton(Top(sidebar, "Apply Settings Button", 467, 37, 16), "Apply & reset", out _);
                ui.Validation = Text(Top(sidebar, "Validation", 505, 39, 16), "", 14, Amber);
                ui.Validation.textWrappingMode = TextWrappingModes.Normal;

                Divider(sidebar, 551);
                Section(sidebar, 563, "Recent events");
                ui.Events = Text(Top(sidebar, "Event Log", 600, 112, 16), "", 14, Muted);
                ui.Events.alignment = TextAlignmentOptions.TopLeft;
            }

            private void Section(RectTransform parent, float top, string title)
            {
                Text(Top(parent, title, top, 26, 16), title, 20, Ink, FontStyles.Bold);
            }

            private static void Divider(RectTransform parent, float top)
            {
                Paint(Top(parent, "Divider", top, 1, 16), ButtonFace);
            }

            private Button MakeButton(RectTransform target, string title, out TMP_Text label, bool primary = false)
            {
                var face = Paint(target, primary ? Teal : ButtonFace);
                face.raycastTarget = true;
                var button = target.gameObject.AddComponent<Button>();
                button.targetGraphic = face;
                var colors = button.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = new Color32(223, 235, 239, 255);
                colors.pressedColor = new Color32(171, 188, 195, 255);
                colors.selectedColor = new Color32(210, 230, 233, 255);
                colors.disabledColor = new Color32(128, 142, 150, 255);
                button.colors = colors;
                label = Text(Fill(target, "Label"), title, 16, primary ? Background : Ink, FontStyles.Bold, true);
                return button;
            }

            private TMP_InputField MakeField(RectTransform target, string title, string value, bool fractional)
            {
                Text(Top(target, "Caption", 0, 20), title, 14, Muted);
                var frame = Place(target, title + " Input", Vector2.zero, Vector2.right,
                    Vector2.zero, new Vector2(0, 35));
                var face = Paint(frame, Field);
                face.raycastTarget = true;
                var viewport = Place(frame, "Text Area", Vector2.zero, Vector2.one,
                    new Vector2(8, 2), new Vector2(-8, -2));
                viewport.gameObject.AddComponent<RectMask2D>();
                var text = Text(Fill(viewport, "Value"), "", 17, Ink);
                var field = frame.gameObject.AddComponent<TMP_InputField>();
                field.targetGraphic = face;
                field.textViewport = viewport;
                field.textComponent = text;
                field.lineType = TMP_InputField.LineType.SingleLine;
                field.contentType = fractional ? TMP_InputField.ContentType.DecimalNumber : TMP_InputField.ContentType.IntegerNumber;
                field.SetTextWithoutNotify(value);
                return field;
            }

            private TMP_Text Text(RectTransform target, string value, float size, Color tint,
                FontStyles style = FontStyles.Normal, bool centered = false)
            {
                var label = target.gameObject.AddComponent<TextMeshProUGUI>();
                label.font = font;
                label.fontSize = size;
                label.fontStyle = style;
                label.color = tint;
                label.alignment = centered ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Truncate;
                label.richText = false;
                label.raycastTarget = false;
                label.text = value;
                return label;
            }

            private static RectTransform Cell(RectTransform parent, int index, int count, string name)
            {
                return Place(parent, name, new Vector2((float)index / count, 0),
                    new Vector2((float)(index + 1) / count, 1), Vector2.zero,
                    new Vector2(index == count - 1 ? 0 : -8, 0));
            }

            private static RectTransform Top(RectTransform parent, string name, float top, float height, float inset = 0)
            {
                return Place(parent, name, Vector2.up, Vector2.one,
                    new Vector2(inset, -top - height), new Vector2(-inset, -top));
            }

            private static RectTransform Fill(RectTransform parent, string name)
            {
                return Place(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            }

            private static RectTransform Block(RectTransform parent, string name, Color tint)
            {
                var rect = Fill(parent, name);
                Paint(rect, tint);
                return rect;
            }

            private static Image Paint(RectTransform target, Color tint)
            {
                var image = target.gameObject.AddComponent<Image>();
                image.color = tint;
                image.raycastTarget = false;
                return image;
            }

            private static RectTransform Place(RectTransform parent, string name, Vector2 minimum,
                Vector2 maximum, Vector2 offsetMin, Vector2 offsetMax)
            {
                var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
                rect.SetParent(parent, false);
                rect.anchorMin = minimum;
                rect.anchorMax = maximum;
                rect.offsetMin = offsetMin;
                rect.offsetMax = offsetMax;
                return rect;
            }
        }
    }
}
