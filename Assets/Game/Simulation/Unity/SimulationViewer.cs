using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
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
        public const int PrimaryDangerId = 1;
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
            public TMP_Text CognitionDetails;
            public TMP_Text WorldTruth;
            public TMP_Text Events;
            public TMP_Text Validation;
            public TMP_Text RunLabel;
            public TMP_Text Speed1Label;
            public TMP_Text Speed2Label;
            public TMP_Text Speed5Label;
            public TMP_Text ToggleDangerLabel;
            public Button RunPause;
            public Button Step;
            public Button Reset;
            public Button Speed1;
            public Button Speed2;
            public Button Speed5;
            public Button Previous;
            public Button Next;
            public Button MoveFood;
            public Button RemoveFood;
            public Button DepleteFuel;
            public Button ReplenishFood;
            public Button ToggleDanger;
            public Button Apply;
            public Button Scenario;
            public Button SelectSite;
            public Button SuspendRenewal;
            public Button Access;
            public Button DepleteSite;
            public TMP_Text Ecology;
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

        private bool renewable = true;
        private int selectedSite;
        private long sampleTick;
        private ResourceLedgerSnapshot sampleLedger;
        private string lastWindow;
        private readonly Stopwatch frameClock = new Stopwatch();
        private readonly Stopwatch processingClock = new Stopwatch();
        private readonly Queue<string> events = new Queue<string>();
        private readonly StringBuilder inspectorBuilder = new StringBuilder(768);
        private SimulationRuntime runtime;
        private TimeSpan previousFrame;
        private double lastTickMilliseconds;
        private bool hasRun;
        private int lastReportedCompletedTrades;

        private WorldSnapshot presentationSnapshot;
        private WorldSnapshot fullSnapshot;

        // External consumers can still inspect every agent's captured memory.
        public WorldSnapshot Snapshot => runtime == null ? null : (fullSnapshot ??= runtime.GetSnapshot());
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
            if (ui.MoveFood != null) ui.MoveFood.onClick.AddListener(MovePrimaryFood);
            if (ui.RemoveFood != null) ui.RemoveFood.onClick.AddListener(RemovePrimaryFood);
            if (ui.DepleteFuel != null) ui.DepleteFuel.onClick.AddListener(DepletePrimaryFuel);
            if (ui.ReplenishFood != null) ui.ReplenishFood.onClick.AddListener(ReplenishAllFood);
            if (ui.ToggleDanger != null) ui.ToggleDanger.onClick.AddListener(TogglePrimaryDanger);
            ui.Plot.AgentClicked += SelectAgent;

            ui.Scenario?.onClick.AddListener(ToggleScenario);
            ui.SelectSite?.onClick.AddListener(CycleSite);
            ui.SuspendRenewal?.onClick.AddListener(() => ChangeSource(0));
            ui.Access?.onClick.AddListener(() => ChangeSource(1));
            ui.DepleteSite?.onClick.AddListener(() => ChangeSource(2));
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
                ReportNewTrades();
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
            ReportNewTrades();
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

        private void MovePrimaryFood()
        {
            if (presentationSnapshot.FoodSources.Count == 0)
            {
                AddEvent("No food source to move");
                return;
            }

            var target = presentationSnapshot.FoodSources[0];
            double nextX = Math.Clamp(presentationSnapshot.Width - target.Position.X, 8d, Math.Max(8d, presentationSnapshot.Width - 8d));
            double nextY = Math.Clamp(presentationSnapshot.Height - target.Position.Y, 8d, Math.Max(8d, presentationSnapshot.Height - 8d));
            var dest = new WorldPosition(nextX, nextY);
            if (runtime.MoveFoodSource(target.Id, dest))
            {
                PublishSnapshot();
                AddEvent(FormattableString.Invariant($"Moved Food#{target.Id} to ({dest.X:F0},{dest.Y:F0})"));
            }
        }

        private void RemovePrimaryFood()
        {
            if (presentationSnapshot.FoodSources.Count == 0)
            {
                AddEvent("No food source to remove");
                return;
            }

            int id = presentationSnapshot.FoodSources[0].Id;
            if (runtime.RemoveFoodSource(id))
            {
                PublishSnapshot();
                AddEvent(FormattableString.Invariant($"Removed Food#{id}"));
            }
        }

        private void DepletePrimaryFuel()
        {
            for (int i = 0; i < presentationSnapshot.FuelSources.Count; i++)
            {
                if (!presentationSnapshot.FuelSources[i].IsDepleted)
                {
                    int id = presentationSnapshot.FuelSources[i].Id;
                    if (runtime.DepleteFuelSource(id))
                    {
                        PublishSnapshot();
                        AddEvent(FormattableString.Invariant($"Depleted Fuel#{id}"));
                        return;
                    }
                }
            }

            AddEvent("All fuel sources already depleted");
        }

        private void ReplenishAllFood()
        {
            runtime.ReplenishAllFoodSources();
            PublishSnapshot();
            AddEvent("Replenished food & fuel sources");
        }

        private void TogglePrimaryDanger()
        {
            bool exists = presentationSnapshot.DangerSources.Any(d => d.Id == PrimaryDangerId);
            if (exists)
            {
                runtime.RemoveDanger(PrimaryDangerId);
                PublishSnapshot();
                RefreshControls();
                AddEvent("Removed Danger#1");
                return;
            }

            WorldPosition pos;
            if (SelectedAgentId.HasValue)
            {
                var agent = presentationSnapshot.Agents[SelectedAgentId.Value - 1];
                double offsetX = agent.Position.X + 8d <= presentationSnapshot.Width - 4d ? 8d : -8d;
                pos = new WorldPosition(
                    Math.Clamp(agent.Position.X + offsetX, 0d, presentationSnapshot.Width),
                    Math.Clamp(agent.Position.Y, 0d, presentationSnapshot.Height));
            }
            else
            {
                pos = new WorldPosition(presentationSnapshot.Width * 0.5d, presentationSnapshot.Height * 0.5d);
            }

            runtime.AddOrMoveDanger(PrimaryDangerId, pos);
            PublishSnapshot();
            RefreshControls();
            AddEvent(FormattableString.Invariant($"Placed Danger#1 at ({pos.X:F0},{pos.Y:F0})"));
        }

        private void CreateWorld(int population, double width, double height, int seed)
        {
            runtime = new SimulationRuntime(renewable
                ? SimulationWorld.CreateRenewable(seed, population, width, height)
                : SimulationWorld.CreateResourceCirculation(seed, population, width, height));
            ResetPresentation();
        }

        private void ResetPresentation()
        {
            events.Clear();
            selectedSite = 0;
            sampleTick = 0;
            sampleLedger = default;
            lastWindow = "Sampling the first 100 ticks";
            SelectedAgentId = null;
            hasRun = false;
            lastTickMilliseconds = 0;
            lastReportedCompletedTrades = 0;
            ui.Validation.text = string.Empty;

            PublishSnapshot();
            ui.PopulationField.SetTextWithoutNotify(presentationSnapshot.Agents.Count.ToString(DisplayCulture));
            ui.WidthField.SetTextWithoutNotify(presentationSnapshot.Width.ToString("G", DisplayCulture));
            ui.HeightField.SetTextWithoutNotify(presentationSnapshot.Height.ToString("G", DisplayCulture));
            ui.SeedField.SetTextWithoutNotify(presentationSnapshot.Seed.ToString(DisplayCulture));
            ui.Dimensions.text = FormattableString.Invariant(
                $"X 0 to {presentationSnapshot.Width:G} / Y 0 to {presentationSnapshot.Height:G}");

            RefreshControls();
            RefreshTelemetry();
            AddEvent("World reset / seed " + presentationSnapshot.Seed.ToString(DisplayCulture));
        }

        private void ReportNewTrades()
        {
            int completed = presentationSnapshot.Ledger.CompletedTrades;
            if (completed <= lastReportedCompletedTrades)
                return;

            lastReportedCompletedTrades = completed;
            for (int i = presentationSnapshot.RecentTrades.Count - 1; i >= 0; i--)
            {
                var t = presentationSnapshot.RecentTrades[i];
                if (t.Accepted)
                {
                    AddEvent(FormattableString.Invariant(
                        $"Trade A{t.ProposerId}<->A{t.ResponderId}: {t.OfferedQuantity}{ShortRes(t.OfferedKind)}/{t.RequestedQuantity}{ShortRes(t.RequestedKind)}"));
                    break;
                }
            }
        }

        private static string ShortRes(ResourceKind kind) =>
            kind == ResourceKind.Food ? "F" : kind == ResourceKind.Fuel ? "W" : "?";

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
            presentationSnapshot = runtime.GetPresentationSnapshot(id);
            RefreshSelection();
            AddEvent(id.HasValue ? "Selected agent " + id.Value : "Selection cleared");
        }

        private void MoveSelection(int direction)
        {
            int count = presentationSnapshot.Agents.Count;
            if (count == 0)
                return;

            int index = SelectedAgentId.HasValue ? SelectedAgentId.Value - 1 : direction > 0 ? -1 : 0;
            SelectAgent(presentationSnapshot.Agents[(index + direction + count) % count].Id);
        }

        private void PublishSnapshot()
        {
            fullSnapshot = null;
            presentationSnapshot = runtime.GetPresentationSnapshot(SelectedAgentId);
            RefreshEcology();
            RefreshSelection();
            RefreshWorldTruth();
        }

        private void RefreshWorldTruth()
        {
            if (ui.WorldTruth == null)
                return;

            double totalFood = 0d;
            double maxFood = 0d;
            for (int i = 0; i < presentationSnapshot.FoodSources.Count; i++)
            {
                totalFood += presentationSnapshot.FoodSources[i].Quantity;
                maxFood += presentationSnapshot.FoodSources[i].MaxQuantity;
            }

            int totalFuel = 0;
            int maxFuel = 0;
            for (int i = 0; i < presentationSnapshot.FuelSources.Count; i++)
            {
                totalFuel += presentationSnapshot.FuelSources[i].Quantity;
                maxFuel += presentationSnapshot.FuelSources[i].MaxQuantity;
            }

            int invFood = 0;
            int invFuel = 0;
            for (int i = 0; i < presentationSnapshot.Agents.Count; i++)
            {
                invFood += presentationSnapshot.Agents[i].Inventory.Food;
                invFuel += presentationSnapshot.Agents[i].Inventory.Fuel;
            }

            var ledger = presentationSnapshot.Ledger;
            inspectorBuilder.Clear();
            inspectorBuilder.Append("World Truth: Food ").Append(presentationSnapshot.FoodSources.Count)
                .Append(" (").Append(totalFood.ToString("F0", DisplayCulture)).Append('/')
                .Append(maxFood.ToString("F0", DisplayCulture)).Append(") | Fuel ")
                .Append(presentationSnapshot.FuelSources.Count).Append(" (").Append(totalFuel).Append('/').Append(maxFuel)
                .Append(") | D ").Append(presentationSnapshot.DangerSources.Count);

            inspectorBuilder.Append("\nInv F:").Append(invFood).Append(" W:").Append(invFuel)
                .Append(" | Harv F:").Append(ledger.FoodHarvested.ToString("F0", DisplayCulture))
                .Append(" W:").Append(ledger.FuelHarvested)
                .Append(" | Cons F:").Append(ledger.FoodConsumed.ToString("F0", DisplayCulture))
                .Append(" W:").Append(ledger.FuelConsumed);

            inspectorBuilder.Append("\nTrades: ").Append(ledger.CompletedTrades).Append(" OK / ")
                .Append(ledger.RefusedTrades).Append(" Refused");

            if (presentationSnapshot.RecentTrades.Count > 0)
            {
                var last = presentationSnapshot.RecentTrades[presentationSnapshot.RecentTrades.Count - 1];
                inspectorBuilder.Append(" | Last: A").Append(last.ProposerId).Append("->A").Append(last.ResponderId)
                    .Append(' ').Append(last.Accepted ? "OK" : last.Reason.ToString());
            }

            ui.WorldTruth.text = inspectorBuilder.ToString();
        }

        private void RefreshSelection()
        {
            ui.Plot.Present(presentationSnapshot, SelectedAgentId);
            ui.Previous.interactable = presentationSnapshot.Agents.Count > 0;
            ui.Next.interactable = presentationSnapshot.Agents.Count > 0;

            if (!SelectedAgentId.HasValue)
            {
                ui.Selection.text = presentationSnapshot.Agents.Count > 0 ? "No agent selected" : "No agents in this world";
                if (ui.CognitionDetails != null)
                    ui.CognitionDetails.text = "Select an agent to inspect inventory, needs, values, memory, offers, and scores.";
                return;
            }

            var agent = presentationSnapshot.Agents[SelectedAgentId.Value - 1];
            ui.Selection.text = FormattableString.Invariant(
                $"Agent {agent.Id:0000}    X {agent.Position.X:F1}   Y {agent.Position.Y:F1}   [{agent.CurrentAction}]");

            if (ui.CognitionDetails == null)
                return;

            inspectorBuilder.Clear();
            inspectorBuilder.Append("Reason: ").Append(agent.Decision.Reason)
                .Append("  (range ").Append(agent.PerceptionRadius.ToString("F0", DisplayCulture)).Append(")\n");

            inspectorBuilder.Append("Inventory: Food ").Append(agent.Inventory.Food)
                .Append(" | Fuel ").Append(agent.Inventory.Fuel)
                .Append(" / ").Append(agent.Inventory.Capacity)
                .Append("  (Skill F:").Append(agent.Skills.FoodGatherEfficiency.ToString("F2", DisplayCulture))
                .Append(" W:").Append(agent.Skills.FuelGatherEfficiency.ToString("F2", DisplayCulture)).Append(")\n");

            inspectorBuilder.Append("Needs:  H ").Append(agent.Needs.Hunger.ToString("F2", DisplayCulture))
                .Append(" | F ").Append(agent.Needs.Fatigue.ToString("F2", DisplayCulture))
                .Append(" | Safe ").Append(agent.Needs.PerceivedSafety.ToString("F2", DisplayCulture)).Append('\n');

            inspectorBuilder.Append("Values: wH ").Append(agent.Weights.HungerWeight.ToString("F2", DisplayCulture))
                .Append(" wF ").Append(agent.Weights.FatigueWeight.ToString("F2", DisplayCulture))
                .Append(" wS ").Append(agent.Weights.SafetyWeight.ToString("F2", DisplayCulture))
                .Append(" | Cur ").Append(agent.Weights.Curiosity.ToString("F2", DisplayCulture))
                .Append(" Risk ").Append(agent.Weights.RiskTolerance.ToString("F2", DisplayCulture)).Append('\n');

            inspectorBuilder.Append("Offer: ");
            if (agent.ActiveOffer.IsValid)
            {
                inspectorBuilder.Append("Give ").Append(agent.ActiveOffer.OfferedQuantity)
                    .Append(' ').Append(agent.ActiveOffer.OfferedKind)
                    .Append(" for ").Append(agent.ActiveOffer.RequestedQuantity)
                    .Append(' ').Append(agent.ActiveOffer.RequestedKind);
            }
            else
            {
                inspectorBuilder.Append("none");
            }
            if (agent.LastTradeReason != TradeOutcomeReason.None)
                inspectorBuilder.Append(" | Last: ").Append(agent.LastTradeReason);

            inspectorBuilder.Append("\nScores: ");
            if (agent.Decision.ScoreCount == 0)
            {
                inspectorBuilder.Append("none yet");
            }
            else
            {
                for (int i = 0; i < agent.Decision.ScoreCount; i++)
                {
                    if (i > 0) inspectorBuilder.Append(" | ");
                    var sc = agent.Decision.GetTopScore(i);
                    inspectorBuilder.Append(sc.Action);
                    if (sc.TargetEntityId > 0)
                        inspectorBuilder.Append('#').Append(sc.TargetEntityId);
                    inspectorBuilder.Append(' ').Append(sc.Score.ToString("F2", DisplayCulture));
                }
            }

            var mems = presentationSnapshot.GetAgentMemory(agent.Id);
            inspectorBuilder.Append("\nAgent Memory (").Append(mems.Count).Append("): ");
            if (mems.Count == 0)
            {
                inspectorBuilder.Append("none observed");
            }
            else
            {
                int shown = Math.Min(3, mems.Count);
                for (int i = 0; i < shown; i++)
                {
                    if (i > 0) inspectorBuilder.Append("; ");
                    var m = mems[i];
                    string tag = m.Kind == WorldEntityKind.Food ? "F"
                        : m.Kind == WorldEntityKind.Fuel ? "W"
                        : m.Kind == WorldEntityKind.Rest ? "R"
                        : m.Kind == WorldEntityKind.Peer ? "P" : "D";
                    inspectorBuilder.Append(tag).Append(m.EntityId).Append("@(")
                        .Append(m.LastSeenPosition.X.ToString("F0", DisplayCulture)).Append(',')
                        .Append(m.LastSeenPosition.Y.ToString("F0", DisplayCulture)).Append(") c")
                        .Append(m.Confidence.ToString("F2", DisplayCulture));
                }
            }

            ui.CognitionDetails.text = inspectorBuilder.ToString();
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
            if (ui.ToggleDangerLabel != null)
            {
                bool hasDanger = presentationSnapshot != null && presentationSnapshot.DangerSources.Any(d => d.Id == PrimaryDangerId);
                ui.ToggleDangerLabel.text = hasDanger ? "Remove Danger" : "Place Danger";
            }
        }

        private void ToggleScenario()
        {
            renewable = !renewable;
            CreateWorld(presentationSnapshot.Agents.Count, presentationSnapshot.Width, presentationSnapshot.Height, presentationSnapshot.Seed);
        }

        private void CycleSite()
        {
            if (presentationSnapshot.SourceOperations.Count == 0)
                return;
            selectedSite = (selectedSite + 1) % presentationSnapshot.SourceOperations.Count;
            RefreshEcology();
        }

        private void ChangeSource(int operation)
        {
            if (presentationSnapshot.SourceOperations.Count == 0)
                return;
            var site = presentationSnapshot.SourceOperations[Math.Min(selectedSite, presentationSnapshot.SourceOperations.Count - 1)];
            bool changed;
            string label;
            switch (operation)
            {
                case 0:
                    changed = runtime.SetRenewalSuspended(site.Kind, site.Id, !site.Suspended);
                    label = site.Suspended ? "Restored renewal" : "Suspended renewal";
                    break;
                case 1:
                    changed = runtime.SetSourceDisabled(site.Kind, site.Id, !site.Disabled);
                    label = site.Disabled ? "Restored access" : "Disabled access";
                    break;
                default:
                    changed = runtime.DepleteSource(site.Kind, site.Id);
                    label = "Depleted stock";
                    break;
            }
            if (!changed)
                return;
            PublishSnapshot();
            RefreshTelemetry();
            AddEvent($"{label}: {site.Kind} {site.Id}");
        }

        private void RefreshEcology()
        {
            if (ui.Ecology == null)
                return;
            var sites = presentationSnapshot.SourceOperations;
            string detail = "Finite reference";
            bool hasSites = sites.Count > 0;
            ui.SelectSite.interactable = hasSites;
            ui.SuspendRenewal.interactable = hasSites;
            ui.Access.interactable = hasSites;
            ui.DepleteSite.interactable = hasSites;
            if (hasSites)
            {
                var site = sites[Math.Min(selectedSite, sites.Count - 1)];
                double stock, capacity;
                if (site.Kind == ResourceKind.Food)
                {
                    var source = presentationSnapshot.FoodSources.First(item => item.Id == site.Id);
                    stock = source.Quantity;
                    capacity = source.MaxQuantity;
                }
                else
                {
                    var source = presentationSnapshot.FuelSources.First(item => item.Id == site.Id);
                    stock = source.Quantity;
                    capacity = source.MaxQuantity;
                }
                string status = site.Disabled ? "disabled" : site.Suspended ? "renewal suspended" : "active";
                detail = $"{site.Kind} {site.Id} {stock}/{capacity} | +1/{site.Interval} eligible ticks | {status}";
            }
            var ledger = presentationSnapshot.Ledger;
            int unmet = presentationSnapshot.Agents.Count(agent => agent.Needs.Hunger >= 0.8);
            double fatigue = presentationSnapshot.Agents.Count == 0 ? 0 : presentationSnapshot.Agents.Average(agent => agent.Needs.Fatigue);
            if (presentationSnapshot.Tick - sampleTick >= 100)
            {
                lastWindow = FormattableString.Invariant(
                    $"T{sampleTick + 1}-{presentationSnapshot.Tick}: +F/W {ledger.NaturalFoodRegrowth - sampleLedger.NaturalFoodRegrowth}/{ledger.NaturalFuelRegrowth - sampleLedger.NaturalFuelRegrowth} | harvest {ledger.FoodHarvested - sampleLedger.FoodHarvested}/{ledger.FuelHarvested - sampleLedger.FuelHarvested} | use {ledger.FoodConsumed - sampleLedger.FoodConsumed}/{ledger.FuelConsumed - sampleLedger.FuelConsumed} | trade OK/no {ledger.CompletedTrades - sampleLedger.CompletedTrades}/{ledger.RefusedTrades - sampleLedger.RefusedTrades}");
                sampleTick = presentationSnapshot.Tick;
                sampleLedger = ledger;
            }
            ui.Ecology.text = FormattableString.Invariant(
                $"World truth | {detail}\nSince reset: renewal F/W {ledger.NaturalFoodRegrowth}/{ledger.NaturalFuelRegrowth} | debug in {ledger.DebugFoodInjections}/{ledger.DebugFuelInjections}\nHunger >= 0.8: {unmet}/{presentationSnapshot.Agents.Count} | mean fatigue {fatigue:F2}\n{lastWindow}");
        }

        private void RefreshTelemetry()
        {
            ui.SimTime.text = FormattableString.Invariant($"{runtime.ElapsedSeconds:F2} s");
            ui.Tick.text = presentationSnapshot.Tick.ToString("N0", DisplayCulture);
            ui.Population.text = presentationSnapshot.Agents.Count.ToString("N0", DisplayCulture);
            ui.Speed.text = runtime.Speed.ToString(DisplayCulture) + "x";
            ui.Processing.text = FormattableString.Invariant($"{lastTickMilliseconds:F3} ms");
            ui.Backlog.text = runtime.Backlog.ToString("N0", DisplayCulture);
        }

        private void AddEvent(string description)
        {
            if (events.Count == EventCapacity)
                events.Dequeue();

            events.Enqueue(FormattableString.Invariant($"T{presentationSnapshot.Tick,5}  {description}"));
            ui.Events.text = string.Join("\n", events.Reverse());
        }
    }
}
