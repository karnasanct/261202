using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Game.Simulation.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Simulation.Unity
{
    [DefaultExecutionOrder(-50)]
    public sealed class SimulationViewer : MonoBehaviour
    {
        public const int EventCapacity = 6;
        public const int MaxViewerPopulation = 10_000;
        private const double MaxViewerDimension = 10_000;
        private static readonly CultureInfo DisplayCulture = CultureInfo.InvariantCulture;
        private static readonly Color ActiveColor = new Color32(102, 220, 198, 255);
        private static readonly Color IdleColor = new Color32(156, 178, 192, 255);

        [Serializable]
        public sealed class Bindings
        {
            public AgentPlot Plot;
            public TMP_Text Status;
            public TMP_Text SimTime;
            public TMP_Text Tick;
            public TMP_Text Population;
            public TMP_Text Speed;
            public TMP_Text Processing;
            public TMP_Text Backlog;
            public TMP_Text Dimensions;
            public TMP_Text Selection;
            public TMP_Text Events;
            public TMP_Text Validation;
            public TMP_Text RunLabel;
            public TMP_Text Speed1Label;
            public TMP_Text Speed2Label;
            public TMP_Text Speed5Label;
            public Button RunPause;
            public Button Step;
            public Button Reset;
            public Button Speed1;
            public Button Speed2;
            public Button Speed5;
            public Button Previous;
            public Button Next;
            public Button Apply;
            public TMP_InputField PopulationField;
            public TMP_InputField WidthField;
            public TMP_InputField HeightField;
            public TMP_InputField SeedField;
        }

        [SerializeField] private Bindings ui;
        [SerializeField] private int initialSeed = 42;
        [SerializeField] private int initialPopulation = SimulationWorld.InitialAgentCount;
        [SerializeField] private float initialWidth = (float)SimulationWorld.Width;
        [SerializeField] private float initialHeight = (float)SimulationWorld.Height;

        private readonly Stopwatch frameClock = new Stopwatch();
        private readonly Stopwatch processingClock = new Stopwatch();
        private readonly Queue<string> events = new Queue<string>();
        private SimulationRuntime runtime;
        private TimeSpan previousFrame;
        private double lastTickMilliseconds;
        private bool hasRun;

        public WorldSnapshot Snapshot { get; private set; }
        public int? SelectedAgentId { get; private set; }
        public bool IsRunning => runtime.IsRunning;
        public int Speed => runtime.Speed;
        public long Backlog => runtime.Backlog;

        public void Bind(Bindings bindings) => ui = bindings;

        private void Awake()
        {
            ui.RunPause.onClick.AddListener(ToggleRunning);
            ui.Step.onClick.AddListener(SingleStep);
            ui.Reset.onClick.AddListener(ResetWorld);
            ui.Speed1.onClick.AddListener(() => ChangeSpeed(1));
            ui.Speed2.onClick.AddListener(() => ChangeSpeed(2));
            ui.Speed5.onClick.AddListener(() => ChangeSpeed(5));
            ui.Previous.onClick.AddListener(() => MoveSelection(-1));
            ui.Next.onClick.AddListener(() => MoveSelection(1));
            ui.Apply.onClick.AddListener(ApplyConfiguration);
            ui.Plot.AgentClicked += SelectAgent;

            CreateWorld(initialPopulation, initialWidth, initialHeight, initialSeed);
            frameClock.Start();
        }

        private void OnDestroy()
        {
            if (ui?.Plot != null)
                ui.Plot.AgentClicked -= SelectAgent;
        }

        private void Update()
        {
            var elapsed = ReadElapsed();
            if (!runtime.IsRunning)
                return;

            processingClock.Restart();
            int processed = runtime.Advance(elapsed);
            processingClock.Stop();
            if (processed > 0)
            {
                lastTickMilliseconds = processingClock.Elapsed.TotalMilliseconds / processed;
                PublishSnapshot();
                RefreshTelemetry();
            }
        }

        private TimeSpan ReadElapsed()
        {
            var now = frameClock.Elapsed;
            var elapsed = now - previousFrame;
            previousFrame = now;
            return elapsed;
        }

        private void ToggleRunning()
        {
            if (runtime.IsRunning)
            {
                runtime.Accrue(ReadElapsed());
                runtime.Pause();
                AddEvent("Paused");
            }
            else
            {
                runtime.Run();
                previousFrame = frameClock.Elapsed;
                AddEvent(hasRun ? "Resumed" : "Started");
                hasRun = true;
            }

            RefreshControls();
            RefreshTelemetry();
        }

        private void SingleStep()
        {
            processingClock.Restart();
            bool stepped = runtime.StepOnce();
            processingClock.Stop();
            if (!stepped)
                return;

            lastTickMilliseconds = processingClock.Elapsed.TotalMilliseconds;
            PublishSnapshot();
            RefreshTelemetry();
            AddEvent("Single step");
        }

        private void ChangeSpeed(int speed)
        {
            if (runtime.Speed == speed)
                return;

            runtime.Accrue(ReadElapsed());
            runtime.SetSpeed(speed);
            AddEvent("Speed " + speed + "x");
            RefreshControls();
            RefreshTelemetry();
        }

        private void ResetWorld()
        {
            runtime.Reset();
            ResetPresentation();
        }

        private void CreateWorld(int population, double width, double height, int seed)
        {
            runtime = new SimulationRuntime(new SimulationWorld(
                seed: seed, population: population, width: width, height: height));
            ResetPresentation();
        }

        private void ResetPresentation()
        {
            events.Clear();
            SelectedAgentId = null;
            hasRun = false;
            lastTickMilliseconds = 0;
            ui.Validation.text = string.Empty;

            PublishSnapshot();
            ui.PopulationField.SetTextWithoutNotify(Snapshot.Agents.Count.ToString(DisplayCulture));
            ui.WidthField.SetTextWithoutNotify(Snapshot.Width.ToString("G", DisplayCulture));
            ui.HeightField.SetTextWithoutNotify(Snapshot.Height.ToString("G", DisplayCulture));
            ui.SeedField.SetTextWithoutNotify(Snapshot.Seed.ToString(DisplayCulture));
            ui.Dimensions.text = FormattableString.Invariant(
                $"X 0 to {Snapshot.Width:G} / Y 0 to {Snapshot.Height:G}");

            RefreshControls();
            RefreshTelemetry();
            AddEvent("World reset / seed " + Snapshot.Seed.ToString(DisplayCulture));
        }

        private void ApplyConfiguration()
        {
            if (!int.TryParse(ui.PopulationField.text, NumberStyles.Integer, DisplayCulture, out int population) ||
                population < 0 || population > MaxViewerPopulation ||
                !TryReadDimension(ui.WidthField, out double width) ||
                !TryReadDimension(ui.HeightField, out double height) ||
                !int.TryParse(ui.SeedField.text, NumberStyles.Integer, DisplayCulture, out int seed))
            {
                ui.Validation.text = "Use 0-10,000 agents, dimensions 1-10,000, and a whole-number seed.";
                return;
            }

            CreateWorld(population, width, height, seed);
        }

        private static bool TryReadDimension(TMP_InputField field, out double number)
        {
            return double.TryParse(field.text, NumberStyles.Float, DisplayCulture, out number) &&
                   double.IsFinite(number) && number >= 1 && number <= MaxViewerDimension;
        }

        private void SelectAgent(int? id)
        {
            if (id == SelectedAgentId)
                return;

            SelectedAgentId = id;
            RefreshSelection();
            AddEvent(id.HasValue ? "Selected agent " + id.Value : "Selection cleared");
        }

        private void MoveSelection(int direction)
        {
            int count = Snapshot.Agents.Count;
            if (count == 0)
                return;

            // The viewer's world only contains the initial roster, ordered by ID.
            int index = SelectedAgentId.HasValue ? SelectedAgentId.Value - 1 : direction > 0 ? -1 : 0;
            SelectAgent(Snapshot.Agents[(index + direction + count) % count].Id);
        }

        private void PublishSnapshot()
        {
            Snapshot = runtime.GetSnapshot();
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            ui.Plot.Present(Snapshot, SelectedAgentId);
            ui.Selection.text = Snapshot.Agents.Count > 0 ? "No agent selected" : "No agents in this world";
            if (SelectedAgentId.HasValue)
            {
                var agent = Snapshot.Agents[SelectedAgentId.Value - 1];
                ui.Selection.text = FormattableString.Invariant(
                    $"Agent {agent.Id:0000}    X {agent.Position.X:F2}   Y {agent.Position.Y:F2}");
            }
            ui.Previous.interactable = Snapshot.Agents.Count > 0;
            ui.Next.interactable = Snapshot.Agents.Count > 0;
        }

        private void RefreshControls()
        {
            ui.Status.text = runtime.IsRunning ? "RUNNING" : "PAUSED";
            ui.Status.color = runtime.IsRunning ? ActiveColor : IdleColor;
            ui.RunLabel.text = runtime.IsRunning ? "Pause" : hasRun ? "Resume" : "Run";
            ui.Step.interactable = !runtime.IsRunning;
            ui.Speed1Label.color = runtime.Speed == 1 ? ActiveColor : IdleColor;
            ui.Speed2Label.color = runtime.Speed == 2 ? ActiveColor : IdleColor;
            ui.Speed5Label.color = runtime.Speed == 5 ? ActiveColor : IdleColor;
        }

        private void RefreshTelemetry()
        {
            ui.SimTime.text = FormattableString.Invariant($"{runtime.ElapsedSeconds:F2} s");
            ui.Tick.text = Snapshot.Tick.ToString("N0", DisplayCulture);
            ui.Population.text = Snapshot.Agents.Count.ToString("N0", DisplayCulture);
            ui.Speed.text = runtime.Speed.ToString(DisplayCulture) + "x";
            ui.Processing.text = FormattableString.Invariant($"{lastTickMilliseconds:F3} ms");
            ui.Backlog.text = runtime.Backlog.ToString("N0", DisplayCulture);
        }

        private void AddEvent(string description)
        {
            if (events.Count == EventCapacity)
                events.Dequeue();

            events.Enqueue(FormattableString.Invariant($"T{Snapshot.Tick,5}  {description}"));
            ui.Events.text = string.Join("\n", events.Reverse());
        }
    }
}
