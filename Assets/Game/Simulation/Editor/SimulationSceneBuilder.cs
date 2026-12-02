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
        private static readonly Color Green = new Color32(118, 214, 114, 255);
        private static readonly Color Orange = new Color32(236, 152, 74, 255);
        private static readonly Color Blue = new Color32(98, 178, 238, 255);
        private static readonly Color Red = new Color32(238, 92, 88, 255);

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
                    new Vector2(20, 16), new Vector2(-20, -10));
                BuildHeader(content, ui);

                const float sidebarWidth = 448f;
                const float headerHeight = 138f;

                var map = Place(content, "World Map", Vector2.zero, Vector2.one,
                    Vector2.zero, new Vector2(-(sidebarWidth + 14f), -headerHeight));
                Paint(map, Card);
                BuildMap(map, ui);

                var sidebar = Place(content, "Controls and Inspection", Vector2.right, Vector2.one,
                    new Vector2(-sidebarWidth, 0), new Vector2(0, -headerHeight));
                Paint(sidebar, Card);
                BuildSidebar(sidebar, ui);
            }

            private void BuildHeader(RectTransform parent, SimulationViewer.Bindings ui)
            {
                Text(Top(parent, "Title", 0, 36), "World Simulation — R4 Renewable Resources", 28, Ink, FontStyles.Bold);
                Text(Top(parent, "Subtitle", 36, 18), "10 logical ticks/s · Autonomous production, inventory, voluntary barter & risk-aware cognition", 14, Muted);

                var state = Place(parent, "Playback Status", Vector2.one, Vector2.one,
                    new Vector2(-126, -44), new Vector2(0, -8));
                Paint(state, Card);
                ui.Status = Text(Fill(state, "Status"), "PAUSED", 16, Muted, FontStyles.Bold, true);

                var strip = Top(parent, "Telemetry", 64, 56);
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
                Text(Top(cell, "Caption", 4, 18, 12), label, 12, Muted, FontStyles.Bold);
                return Text(Top(cell, "Value", 22, 28, 12), value, 22, Ink, FontStyles.Bold);
            }

            private void BuildMap(RectTransform map, SimulationViewer.Bindings ui)
            {
                Text(Top(map, "Map Title", 10, 28, 16), "World map", 22, Ink, FontStyles.Bold);
                Text(Top(map, "Map Help", 38, 18, 16),
                    "Click an agent to inspect perception range, memory ghosts (+), needs, and decision scores.", 14, Muted);
                var ecologyControls = Top(map, "Ecology Controls", 60, 28, 14);
                ui.Scenario = MakeButton(Cell(ecologyControls, 0, 5, "Scenario Button"), "Switch Scenario", out _);
                ui.SelectSite = MakeButton(Cell(ecologyControls, 1, 5, "Select Site Button"), "Next Site", out _);
                ui.SuspendRenewal = MakeButton(Cell(ecologyControls, 2, 5, "Renewal Button"), "Toggle Renewal", out _);
                ui.Access = MakeButton(Cell(ecologyControls, 3, 5, "Access Button"), "Toggle Access", out _);
                ui.DepleteSite = MakeButton(Cell(ecologyControls, 4, 5, "Deplete Site Button"), "Deplete Site", out _);
                ui.Ecology = Text(Top(map, "Ecology", 94, 68, 14), "", 13, Ink);
                ui.Ecology.alignment = TextAlignmentOptions.TopLeft;
                var plot = Place(map, "Agent Plot", Vector2.zero, Vector2.one,
                    new Vector2(7, 46), new Vector2(-7, -166));
                ui.Plot = plot.gameObject.AddComponent<AgentPlot>();

                ui.Dimensions = Text(Place(map, "Bounds", Vector2.zero, Vector2.right,
                    new Vector2(16, 12), new Vector2(-478, 36)), "", 14, Muted);

                Text(Place(map, "Agent Legend", Vector2.right, Vector2.right,
                    new Vector2(-468, 12), new Vector2(-412, 36)), "Agent", 13.5f, Teal, FontStyles.Bold);
                Text(Place(map, "Selection Legend", Vector2.right, Vector2.right,
                    new Vector2(-406, 12), new Vector2(-334, 36)), "Selected", 13.5f, Amber, FontStyles.Bold);
                Text(Place(map, "Food Legend", Vector2.right, Vector2.right,
                    new Vector2(-326, 12), new Vector2(-280, 36)), "Food", 13.5f, Green, FontStyles.Bold);
                Text(Place(map, "Fuel Legend", Vector2.right, Vector2.right,
                    new Vector2(-274, 12), new Vector2(-232, 36)), "Fuel", 13.5f, Orange, FontStyles.Bold);
                Text(Place(map, "Rest Legend", Vector2.right, Vector2.right,
                    new Vector2(-224, 12), new Vector2(-180, 36)), "Rest", 13.5f, Blue, FontStyles.Bold);
                Text(Place(map, "Danger Legend", Vector2.right, Vector2.right,
                    new Vector2(-172, 12), new Vector2(-108, 36)), "Danger", 13.5f, Red, FontStyles.Bold);
                Text(Place(map, "Memory Legend", Vector2.right, Vector2.right,
                    new Vector2(-100, 12), new Vector2(-12, 36)), "+Memory", 13.5f, Amber, FontStyles.Bold);
            }

            private void BuildSidebar(RectTransform sidebar, SimulationViewer.Bindings ui)
            {
                // Playback (top: 10..112)
                Section(sidebar, 10, "Playback");
                var row = Top(sidebar, "Playback Controls", 36, 32, 14);
                ui.RunPause = MakeButton(Cell(row, 0, 3, "Run Pause Button"), "Run", out ui.RunLabel, true);
                ui.Step = MakeButton(Cell(row, 1, 3, "Step Button"), "Step", out _);
                ui.Reset = MakeButton(Cell(row, 2, 3, "Reset Button"), "Reset", out _);

                row = Top(sidebar, "Speed Controls", 74, 28, 14);
                ui.Speed1 = MakeButton(Cell(row, 0, 3, "Speed 1 Button"), "1x", out ui.Speed1Label);
                ui.Speed2 = MakeButton(Cell(row, 1, 3, "Speed 2 Button"), "2x", out ui.Speed2Label);
                ui.Speed5 = MakeButton(Cell(row, 2, 3, "Speed 5 Button"), "5x", out ui.Speed5Label);

                // Agent inspection (top: 106..308)
                Divider(sidebar, 106);
                Section(sidebar, 110, "Agent inspection");
                ui.Selection = Text(Top(sidebar, "Selected Agent", 134, 22, 14), "No agent selected", 14.5f, Amber, FontStyles.Bold);
                ui.CognitionDetails = Text(Top(sidebar, "Cognition Details", 158, 114, 14),
                    "Select an agent to inspect inventory, needs, values, memory, offers, and scores.", 11.5f, Ink);
                ui.CognitionDetails.alignment = TextAlignmentOptions.TopLeft;
                ui.CognitionDetails.textWrappingMode = TextWrappingModes.Normal;

                row = Top(sidebar, "Selection Controls", 276, 26, 14);
                ui.Previous = MakeButton(Cell(row, 0, 2, "Previous Agent Button"), "Previous", out _);
                ui.Next = MakeButton(Cell(row, 1, 2, "Next Agent Button"), "Next", out _);

                // World truth & interventions (top: 308..438)
                Divider(sidebar, 308);
                Section(sidebar, 312, "World ledger & interventions");
                ui.WorldTruth = Text(Top(sidebar, "World Truth", 336, 46, 14), "", 11.5f, Green);
                ui.WorldTruth.alignment = TextAlignmentOptions.TopLeft;
                ui.WorldTruth.textWrappingMode = TextWrappingModes.Normal;

                row = Top(sidebar, "Food Interventions", 386, 26, 14);
                ui.MoveFood = MakeButton(Cell(row, 0, 3, "Move Food Button"), "Move Food", out _);
                ui.RemoveFood = MakeButton(Cell(row, 1, 3, "Remove Food Button"), "Rem Food", out _);
                ui.DepleteFuel = MakeButton(Cell(row, 2, 3, "Deplete Fuel Button"), "Depl Fuel", out _);

                row = Top(sidebar, "Scenario Interventions", 416, 26, 14);
                ui.ReplenishFood = MakeButton(Cell(row, 0, 2, "Replenish Food Button"), "Replenish All", out _);
                ui.ToggleDanger = MakeButton(Cell(row, 1, 2, "Toggle Danger Button"), "Place Danger", out ui.ToggleDangerLabel);

                // World settings (top: 448..618)
                Divider(sidebar, 448);
                Section(sidebar, 452, "World settings");
                row = Top(sidebar, "Population and Seed", 476, 44, 14);
                ui.PopulationField = MakeField(Cell(row, 0, 2, "Population"), "Population", "8", false);
                ui.SeedField = MakeField(Cell(row, 1, 2, "Seed"), "Seed", "42", false);
                row = Top(sidebar, "Dimensions", 524, 44, 14);
                ui.WidthField = MakeField(Cell(row, 0, 2, "Width"), "Width", "100", true);
                ui.HeightField = MakeField(Cell(row, 1, 2, "Height"), "Height", "100", true);
                ui.Apply = MakeButton(Top(sidebar, "Apply Settings Button", 574, 28, 14), "Apply & reset", out _);
                ui.Validation = Text(Top(sidebar, "Validation", 604, 20, 14), "", 12, Amber);
                ui.Validation.textWrappingMode = TextWrappingModes.Normal;

                // Recent events (top: 628..732)
                Divider(sidebar, 628);
                Section(sidebar, 632, "Recent events");
                ui.Events = Text(Top(sidebar, "Event Log", 656, 84, 14), "", 11.5f, Muted);
                ui.Events.alignment = TextAlignmentOptions.TopLeft;
            }

            private void Section(RectTransform parent, float top, string title)
            {
                Text(Top(parent, title, top, 22, 14), title, 16.5f, Ink, FontStyles.Bold);
            }

            private static void Divider(RectTransform parent, float top)
            {
                Paint(Top(parent, "Divider", top, 1, 14), ButtonFace);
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
                label = Text(Fill(target, "Label"), title, 14, primary ? Background : Ink, FontStyles.Bold, true);
                return button;
            }

            private TMP_InputField MakeField(RectTransform target, string title, string value, bool fractional)
            {
                Text(Top(target, "Caption", 0, 16), title, 12.5f, Muted);
                var frame = Place(target, title + " Input", Vector2.zero, Vector2.right,
                    Vector2.zero, new Vector2(0, 28));
                var face = Paint(frame, Field);
                face.raycastTarget = true;
                var viewport = Place(frame, "Text Area", Vector2.zero, Vector2.one,
                    new Vector2(6, 2), new Vector2(-6, -2));
                viewport.gameObject.AddComponent<RectMask2D>();
                var text = Text(Fill(viewport, "Value"), "", 15, Ink);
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
                    new Vector2(index == count - 1 ? 0 : -6, 0));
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
