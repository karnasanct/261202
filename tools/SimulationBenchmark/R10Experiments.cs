using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Game.Simulation.Core;

internal static class R10Experiments
{
    private static readonly CognitiveResearchMode[] Modes = { CognitiveResearchMode.Baseline, CognitiveResearchMode.Adaptive };
    private static readonly WorldPosition FoodA = new WorldPosition(60, 60);
    private static readonly WorldPosition FoodB = new WorldPosition(61, 62);

    internal static void Run(string mapPath)
    {
        var scenario = SettlementScenario.Read(File.ReadAllBytes(mapPath));
        foreach (int seed in new[] { 42, -17, 415 })
        {
            Console.WriteLine($"\nSEED {seed}");
            foreach (var mode in Modes)
            {
                Supply(seed, mode);
                Social(seed, mode);
                SocialFeedback(seed, mode);
                Route(seed, mode);
                Urgency(seed, mode);
            }
        }

        foreach (var mode in new[] { CognitiveResearchMode.Off, CognitiveResearchMode.Baseline, CognitiveResearchMode.Adaptive })
            Workload(scenario, mode);
    }

    internal static void ProposalReplay(string mapPath)
    {
        SimulationWorld Trial()
        {
            var world = Fixture(42, CognitiveResearchMode.Assisted);
            world.RegisterAgent(10, FoodA, new AgentNeeds(0.70, 0.1, 1),
                new AgentWeights(1.15, 0.85, 1, 0.15, 0.5));
            world.SetFoodSources(new FoodSourceState(1, new WorldPosition(68, 60), 6, 24),
                new FoodSourceState(2, new WorldPosition(60, 68), 6, 24));
            world.Step();
            return world;
        }

        var control = Trial();
        var proposed = Trial();
        var replay = Trial();
        var stale = Trial();
        foreach (var world in new[] { proposed, replay, stale })
        {
            var context = world.GetReasoningContext(10);
            int index = Enumerable.Range(1, context.Options.Count).Single(n => context.Options[n - 1].Evidence.EntityId == 2);
            Check(!world.QueueReasoning(context, 5, world.ResearchEpoch), "Invented option accepted");
            Check(world.QueueReasoning(context, index, world.ResearchEpoch), "Matching option rejected");
            Check(!world.QueueReasoning(context, index, world.ResearchEpoch), "Duplicate enqueued");
        }
        stale.RemoveFoodSource(2);
        foreach (var world in new[] { control, proposed, replay, stale })
            world.Step();
        Check(Decision(control, 10).TargetEntityId == 1 && Decision(proposed, 10).TargetEntityId == 2,
            "Recorded proposal did not change the actual target");
        Check(proposed.GetAppliedReasoning(10).AppliedTick == 2 && replay.GetAppliedReasoning(10).AppliedTick == 2 &&
            Decision(proposed, 10).Equals(Decision(replay, 10)), "Recorded option replay diverged");
        Check(stale.GetAppliedReasoning(10).AppliedTick == 0, "Superseded evidence applied");
        var previous = proposed.GetReasoningContext(10);
        proposed.Reset();
        Check(!proposed.QueueReasoning(previous, 1, proposed.ResearchEpoch), "Prior epoch accepted");
        Console.WriteLine("Four matched runs: control chose SeekFood/1; proposed and replay chose SeekFood/2 at tick 2; removed evidence rejected.");

        var scenario = SettlementScenario.Read(File.ReadAllBytes(mapPath));
        var settlement = SimulationWorld.CreateSettlementResearch(scenario, mode: CognitiveResearchMode.Assisted);
        int accepted = 0;
        settlement.Step();
        while (settlement.Tick <= 100 && accepted == 0)
        {
            var requests = Enumerable.Range(1, 50).Select(settlement.GetReasoningContext)
                .Where(context => context != null).Take(3).ToArray();
            foreach (var request in requests)
                settlement.QueueReasoning(request, 1, settlement.ResearchEpoch);
            settlement.Step();
            accepted = requests.Select(request => request.Trace.AgentId)
                .FirstOrDefault(id => settlement.GetAppliedReasoning(id).AppliedTick > 0);
        }
        Check(accepted > 0, "No accepted proposal to persist");
        var applied = settlement.GetAppliedReasoning(accepted);
        byte[] save = settlement.CaptureSave();
        var restored = SimulationWorld.RestoreSave(save, scenario, CognitiveResearchMode.Assisted);
        Check(save.SequenceEqual(restored.CaptureSave()), "Assisted slot changed during load");
        Check(restored.GetAppliedReasoning(accepted).Equals(applied), "Applied provenance did not survive load");
        for (int i = 0; i < 30; i++)
        {
            settlement.Step();
            restored.Step();
        }
        Check(settlement.CaptureSave().SequenceEqual(restored.CaptureSave()), "Assisted continuation diverged");
        Console.WriteLine($"50-resident Assisted slot and 30-tick continuation byte-identical, with applied provenance for NPC {accepted} at tick {applied.AppliedTick}.");
    }

    private static SimulationWorld Fixture(int seed, CognitiveResearchMode mode)
    {
        var world = SimulationWorld.CreateSocial(seed, npcCount: 0);
        world.SetFoodSources();
        world.SetFuelSources();
        world.SetRestLocations();
        world.EnableCognitiveResearch(mode);
        return world;
    }

    private static SimulationWorld SupplyCase(int seed, CognitiveResearchMode mode, double initialStock = 1)
    {
        var world = Fixture(seed, mode);
        var needs = new AgentNeeds(0.64, 0.04, 1);
        var weights = new AgentWeights(1.05, 0.5, 1, 0.05, 0.50);
        world.RegisterAgent(10, new WorldPosition(59.9, 60), new AgentNeeds(0.32, 0.04, 1), weights);
        world.RegisterAgent(11, new WorldPosition(61, 60), needs, weights, 22, AgentInventory.Empty(), new AgentSkills(1.4, 1));
        world.SetFoodSources(new FoodSourceState(1, FoodA, initialStock, 24));
        return world;
    }

    private static void Supply(int seed, CognitiveResearchMode mode)
    {
        var world = SupplyCase(seed, mode);
        var omitted = SupplyCase(seed, mode);
        var irrelevant = SupplyCase(seed, mode);
        for (int i = 0; i < 2; ++i)
        {
            foreach (var trial in new[] { world, omitted, irrelevant })
            {
                trial.ReplenishFoodSource(1, 1 - trial.GetSnapshot().FoodSources[0].Quantity);
                trial.Step();
            }
        }
        CognitiveTrace[] before = world.GetCognitiveTrace(11).ToArray();
        bool removed = omitted.FixtureRemoveBelief(11, CognitiveEvidenceKind.Supply, WorldEntityKind.Food, 1);
        if (mode == CognitiveResearchMode.Adaptive)
            irrelevant.FixtureAddBelief(11, new CognitiveBelief(CognitiveEvidenceKind.Supply, WorldEntityKind.Fuel, 77, 0.1, 2));
        foreach (var trial in new[] { world, omitted, irrelevant })
        {
            trial.SetFoodSources(new FoodSourceState(1, FoodA, 1, 24), new FoodSourceState(2, FoodB, 1, 24));
            trial.Step();
        }
        Console.WriteLine($"SUPPLY {mode}; first failure attempts={before.Count(x => x.Outcome == CognitiveOutcome.Failed)}; removed relevant entry={removed}");
        foreach (var trial in new[] { ("as observed", world), ("relevant belief removed", omitted), ("irrelevant fuel belief", irrelevant) })
        {
            Print(trial.Item1, trial.Item2, 11, 3);
            Check(trial.Item2.GetSnapshot().VerifyConservation(out _, out _), "Supply conservation");
        }
        Check(Decision(world, 11).Equals(Decision(irrelevant, 11)), "Irrelevant belief changed choice");
        Check(before.Count(x => x.Outcome == CognitiveOutcome.Failed) == 2, "Expected the same two contention failures");
        bool adaptive = mode == CognitiveResearchMode.Adaptive;
        var observed = world.GetCognitiveTrace(11).Last();
        var counterfactual = omitted.GetCognitiveTrace(11).Last();
        Check(observed.Decision.TargetEntityId == (adaptive ? 2 : 1) &&
            observed.Outcome == (adaptive ? CognitiveOutcome.Success : CognitiveOutcome.Failed), "Unexpected contention outcome");
        Check(removed == adaptive && counterfactual.Decision.TargetEntityId == 1 &&
            counterfactual.Outcome == CognitiveOutcome.Failed, "Relevant belief removal did not isolate the decision");
        var partial = SupplyCase(seed, mode, 2);
        partial.Step();
        Print("partial yield", partial, 11, 1);
        var partialOutcome = partial.GetCognitiveTrace(11).Single();
        Check(partialOutcome.Outcome == CognitiveOutcome.Partial && partialOutcome.ActualAmount == 1 &&
            (!adaptive || partialOutcome.ExpectedAmount == 2), "Partial outcome did not match the committed harvest");
    }

    private static void Social(int seed, CognitiveResearchMode mode)
    {
        foreach (var prior in new[] { "trusted", "refused", "irrelevant refusal" })
        {
            var world = Fixture(seed, mode);
            var weights = new AgentWeights(1, 0.5, 1, 0.78, 0.5);
            world.RegisterAgent(10, new WorldPosition(62, 60), new AgentNeeds(0.10, 0, 1), weights, 22,
                new AgentInventory(3, 0), AgentSkills.Default);
            world.RegisterAgent(11, new WorldPosition(62, 61), new AgentNeeds(0.10, 0, 1), weights, 22,
                new AgentInventory(3, 0), AgentSkills.Default);
            world.RegisterAgent(12, new WorldPosition(60, 60), new AgentNeeds(0.58, 0, 1), weights);
            // Seed matched directed history at t0. Replay actual task arbitration and contact afterwards.
            world.FixtureExperience(12, 10, 100, SocialExperience.Help);
            world.FixtureExperience(12, 11, 101, SocialExperience.Help);
            world.FixtureExperience(10, 12, 100, SocialExperience.Help);
            world.FixtureExperience(11, 12, 101, SocialExperience.Help);
            if (prior != "trusted")
                world.FixtureExperience(12, prior == "refused" ? 10 : 99, 102, SocialExperience.Declined);
            world.Step();
            world.Step();
            Console.WriteLine($"SOCIAL {mode}; prior={prior}");
            Print("request and resolution", world, 12, 1);
            var help = world.GetCognitiveTrace(12);
            int expectedPeer = mode == CognitiveResearchMode.Adaptive && prior == "refused" ? 11 : 10;
            Check(help[0].HelpPeer == expectedPeer && help[1].SocialEvents.Any(e => e.Peer == expectedPeer &&
                e.Outcome == CognitiveOutcome.Success), "Social evidence did not yield the matched target and transfer");
            Check(world.GetSnapshot().VerifyConservation(out _, out _), "Help conservation");
        }
    }

    private static void SocialFeedback(int seed, CognitiveResearchMode mode)
    {
        var world = Fixture(seed, mode);
        var weights = new AgentWeights(0.15, 0.4, 1, 0.03, 0.5);
        world.RegisterAgent(12, new WorldPosition(60, 60), new AgentNeeds(0.58, 0, 1), weights);
        for (int peer = 10; peer <= 11; ++peer)
        {
            world.RegisterAgent(peer, new WorldPosition(62, 60 + peer - 10), new AgentNeeds(0.1, 0, 1),
                weights, 22, new AgentInventory(peer - 8, 0), AgentSkills.Default);
            world.FixtureExperience(12, peer, 100 + peer, SocialExperience.Help);
            world.FixtureExperience(peer, 12, 100 + peer, SocialExperience.Help);
        }
        var requests = new System.Collections.Generic.List<CognitiveTrace>();
        var replies = new System.Collections.Generic.List<CognitiveSocialEvent>();
        for (int i = 0; i < 48; ++i)
        {
            world.Step();
            var latest = world.GetCognitiveTrace(12).Last();
            if (latest.Tick != world.Tick)
                continue;
            if (latest.HelpRequestId > 0)
                requests.Add(latest);
            replies.AddRange(latest.SocialEvents.Where(e => e.Kind == "Help"));
        }
        Console.WriteLine($"LIVE REFUSAL {mode}; requests={string.Join(", ", requests.Select(r => $"{r.Id} #{r.HelpRequestId} to {r.HelpPeer}"))}; replies={string.Join(", ", replies)}");
        Check(requests.Count == 2 && requests[0].HelpPeer == 10 && replies.Count == 2 &&
            replies[0].Id == requests[0].HelpRequestId && replies[0].Outcome == CognitiveOutcome.Refused, "Missing actual initial refusal");
        int nextPeer = mode == CognitiveResearchMode.Adaptive ? 11 : 10;
        Check(requests[1].HelpPeer == nextPeer && replies[1].Id == requests[1].HelpRequestId &&
            replies[1].Outcome == (nextPeer == 11 ? CognitiveOutcome.Success : CognitiveOutcome.Refused),
            "Actual refusal did not carry through to the next attempt");
        Check(world.GetSnapshot().VerifyConservation(out _, out _), "Live refusal conservation");
    }

    private static void Route(int seed, CognitiveResearchMode mode)
    {
        var world = Fixture(seed, mode);
        world.RegisterAgent(10, new WorldPosition(5.6, 5.6), new AgentNeeds(0.75, 0, 1),
            new AgentWeights(1.4, 0.8, 1, 0.12, 0.55));
        world.FixtureAttachRoute();
        world.Step();
        world.FixtureCloseRoute();
        for (int i = 0; i < 35; ++i)
            world.Step();
        var records = world.GetCognitiveTrace(10);
        var stall = records.FirstOrDefault(record => record.Outcome == CognitiveOutcome.Blocked);
        var replan = records.FirstOrDefault(record => record.Decision.TargetEntityId == 2);
        Console.WriteLine($"ROUTE {mode}; portal closes after first tick; stall={stall?.Tick}, alternative={replan?.Tick}, final surface {world.GetSettlementPose(10).Surface}");
        Check(stall != null && replan != null && replan.Tick > stall.Tick, "Missing blocked path or replan");
        if (mode == CognitiveResearchMode.Adaptive)
            Check(stall.AfterBelief?.Kind == CognitiveEvidenceKind.Route && replan.Alternatives.Any(score =>
                score.EvidenceTick == stall.Tick && score.Target == 1 && score.Adjustment < 0), "No causal route evidence in the replan");
        Print("after closure", world, 10, 1);
        Check(world.GetSettlementPose(10).Surface == 0, "Blocked route was traversed");
    }

    private static void Urgency(int seed, CognitiveResearchMode mode)
    {
        var world = Fixture(seed, mode);
        world.RegisterAgent(10, new WorldPosition(60, 60), new AgentNeeds(0.70, 0.09, 1),
            new AgentWeights(1.15, 0.85, 2.6, 0.15, 0.15));
        world.SetFoodSources(new FoodSourceState(1, new WorldPosition(68, 60), 6, 24));
        for (int i = 0; i < 5; ++i)
            world.Step();
        world.AddOrMoveDanger(22, new WorldPosition(60, 60), 16, 0.96);
        world.Step();
        Console.WriteLine($"URGENCY {mode}; danger appears at tick 6");
        Print("seek and interrupt", world, 10, 1);
        Check(Decision(world, 10).Action == AgentActionType.Flee, "Urgent danger failed to interrupt");
    }

    private static AgentDecisionSummary Decision(SimulationWorld world, int resident) =>
        world.GetSnapshot().Agents.Single(agent => agent.Id == resident).Decision;

    private static void Print(string label, SimulationWorld world, int resident, int from)
    {
        Console.WriteLine($"  {label}");
        foreach (var run in world.GetCognitiveTrace(resident).Where(x => x.Tick >= from))
        {
            Console.WriteLine($"  {run.Id}: {run.Decision.Action}/{run.Decision.TargetEntityId} -> {run.Executed} / {run.Outcome}; " +
                $"goal {run.GoalBefore} -> {run.GoalAfter}; {run.Forecast} expected={run.ExpectedAmount}, actual={run.ActualAmount}; " +
                $"hunger {run.NeedBefore.Hunger:F4}->{run.NeedAfter.Hunger:F4}; pack food {run.InventoryBefore.Food}->{run.InventoryAfter.Food}");
            if (run.AfterBelief.HasValue)
                Console.WriteLine($"    {run.BeforeBelief?.ToString() ?? "prior 0.75"} -> {run.AfterBelief}");
            if (run.HelpRequestId > 0)
                Console.WriteLine($"    Help #{run.HelpRequestId} to {run.HelpPeer}");
            foreach (var social in run.SocialEvents)
                Console.WriteLine($"    {social}");
            foreach (var score in run.Alternatives.Where(s => s.Adjustment != 0 || s.Stage.StartsWith("Help") ||
                s.Action == AgentActionType.GatherFood || s.Action == AgentActionType.SeekFood))
                Console.WriteLine($"    {score}");
        }
    }

    private static void Workload(SettlementScenario scenario, CognitiveResearchMode mode)
    {
        const int warmup = 300, ticks = 3000;
        long retainedBeforeWorld = GC.GetTotalMemory(true);
        var world = SimulationWorld.CreateSettlementResearch(scenario, mode: mode);
        for (int i = 0; i < warmup; ++i) world.Step();
        var start = world.GetSnapshot();
        long retainedBefore = GC.GetTotalMemory(true);
        var timings = new double[ticks];
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < ticks; ++i)
        {
            var stamp = Stopwatch.GetTimestamp();
            world.Step();
            timings[i] = Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        long retainedAfter = GC.GetTotalMemory(true) - ticks * sizeof(double);
        long retainedDelta = retainedAfter - retainedBefore;
        long worldRetained = retainedAfter - retainedBeforeWorld;
        Array.Sort(timings);
        var end = world.GetSnapshot();
        Check(end.VerifyConservation(out _, out _), "50-resident conservation");
        Console.WriteLine($"\nWORKLOAD {mode} {RuntimeInformation.FrameworkDescription}; residents=50, traveler=present, 10Hz, seed=42, warmup={warmup}, ticks={ticks}");
        Console.WriteLine($"  median {timings[ticks / 2]:F4} ms; P95 {timings[(int)(ticks * 0.95) - 1]:F4} ms; {allocated / (double)ticks:F1} B/tick; managed retained {worldRetained} B from setup, {retainedDelta:+0;-0;0} B since warmup");
        Console.WriteLine($"  harvested food={end.Ledger.FoodHarvested - start.Ledger.FoodHarvested}, consumed food={end.Ledger.FoodConsumed - start.Ledger.FoodConsumed}, trades={end.Ledger.CompletedTrades - start.Ledger.CompletedTrades}, average resident hunger {start.Agents.Take(50).Average(a => a.Needs.Hunger):F4}->{end.Agents.Take(50).Average(a => a.Needs.Hunger):F4}");
        var traces = Enumerable.Range(1, 50).Select(world.GetCognitiveTrace).ToArray();
        var beliefs = Enumerable.Range(1, 50).Select(world.GetCognitiveBeliefs).ToArray();
        const int residentCount = 50;
        long traceArrayUpperBound = residentCount * SimulationWorld.CognitiveTraceCapacity;
        Console.WriteLine($"  history record bound={traceArrayUpperBound}; local evidence and arbitration arrays are bounded per recorded tick");
        Console.WriteLine($"  records={traces.Sum(x => x.Count)} (peak {traces.Max(x => x.Count)}/resident), beliefs={beliefs.Sum(x => x.Count)} (peak {beliefs.Max(x => x.Count)}/resident), omitted evaluations={traces.SelectMany(x => x).Sum(x => x.ScoresOmitted)}; save={world.CaptureSave().Length} B");
        var slot = world.CaptureSave();
        var restored = SimulationWorld.RestoreSave(slot, scenario, mode);
        Check(slot.SequenceEqual(restored.CaptureSave()), "Save is not canonical");
        Check(traces.All(x => x.Count <= SimulationWorld.CognitiveTraceCapacity), "Trace bound");
        Check(beliefs.All(x => x.Count <= SimulationWorld.CognitiveBeliefCapacity), "Belief bound");
        if (mode == CognitiveResearchMode.Baseline)
        {
            var control = SimulationWorld.CreateSettlement(scenario, 42);
            for (int i = 0; i < warmup + ticks; ++i) control.Step();
            Check(control.GetSnapshot().Agents.SequenceEqual(end.Agents), "Baseline recorder changed agent state");
            Check(control.GetSnapshot().FoodSources.SequenceEqual(end.FoodSources), "Baseline recorder changed food sites");
        }
        if (mode == CognitiveResearchMode.Adaptive)
        {
            var repeat = SimulationWorld.CreateSettlementResearch(scenario);
            for (int i = 0; i < warmup + ticks; ++i) repeat.Step();
            Check(slot.SequenceEqual(repeat.CaptureSave()), "Same-seed independent execution diverged");
            Console.WriteLine("  Independent seeded replay: byte-identical at tick 3300");
        }
        for (int i = 0; i < 30; ++i)
        {
            world.Step();
            restored.Step();
            Check(world.CaptureSave().SequenceEqual(restored.CaptureSave()), "Restored decision diverged");
        }
        Console.WriteLine("  Slot continuation: byte-identical at all 30 subsequent ticks");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}

namespace Game.Simulation.Core
{
    // These controls compile only into the headless experiment binary.
    public sealed partial class SimulationWorld
    {
        internal bool FixtureRemoveBelief(int agent, CognitiveEvidenceKind kind, WorldEntityKind entity, int target) =>
            FindResearchResident(agent).Beliefs.RemoveAll(value => value.Kind == kind && value.Entity == entity && value.Target == target) > 0;

        internal void FixtureAddBelief(int agent, CognitiveBelief belief) => FindResearchResident(agent).Beliefs.Add(belief);
        internal void FixtureExperience(int owner, int peer, long id, SocialExperience outcome) => Learn(owner, peer, Tick, id, outcome);

        internal void FixtureAttachRoute()
        {
            var map = new SettlementMap(new[]
            {
                new Vector3(0, 0, 0), new Vector3(12, 0, 0), new Vector3(0, 0, 12),
                new Vector3(12, 0, 12), new Vector3(40, 0, 0), new Vector3(0, 0, 40)
            }, new[] { 0, 1, 2, 1, 3, 2, 0, 4, 5 });
            settlement = new SettlementNavigation(map);
            map.TryOnSurface(0, 5.6f, 5.6f, out var resident);
            map.TryOnSurface(0, 0.5f, 0.5f, out var traveler);
            // Use the same registered positions as the navigation poses.
            var oldPlayer = Player;
            agents[FindAgentIndex(HumanPlayerId)] = new AgentState(HumanPlayerId, traveler.Plan, oldPlayer.Needs, oldPlayer.Weights,
                oldPlayer.CurrentAction, oldPlayer.PerceptionRadius, oldPlayer.Decision, 0, oldPlayer.Inventory, oldPlayer.Skills,
                oldPlayer.ActiveOffer, oldPlayer.LastTradeReason, oldPlayer.TradeCooldownTicks);
            settlement.Add(HumanPlayerId, traveler, 0);
            settlement.Add(10, resident, 0);
            map.TryOnSurface(1, 8, 8, out var otherSide);
            map.TryOnSurface(0, 0.4f, 5.6f, out var onThisSide);
            settlement.Anchor(WorldEntityKind.Food, 1, otherSide);
            settlement.Anchor(WorldEntityKind.Food, 2, onThisSide);
            SetFoodSources(new FoodSourceState(1, otherSide.Plan, 12, 24), new FoodSourceState(2, onThisSide.Plan, 12, 24));
        }

        internal void FixtureCloseRoute() => settlement.Map.SetConnectionBlocked(0, 1, true);
    }
}
