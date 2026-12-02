using System;
using System.Linq;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class CognitionAndDecisionTests
    {
        [Test]
        public void NeedsStayBoundedAndRecoverThroughAuthoritativeEatingAndResting()
        {
            var world = SimulationWorld.CreateAutonomous(seed: 10, population: 0, populateDefaultWorld: false);
            world.SetFoodSources(new FoodSourceState(1, new WorldPosition(20, 20), 20, 60));
            world.SetRestLocations(new RestLocationState(1, new WorldPosition(60, 60), 6));

            world.RegisterAgent(1, new WorldPosition(21, 20),
                new AgentNeeds(0.85, 0.10, 1.0),
                new AgentWeights(1.2, 0.9, 1.0, 0.2, 0.5));
            world.RegisterAgent(2, new WorldPosition(60, 60),
                new AgentNeeds(0.10, 0.85, 1.0),
                new AgentWeights(0.9, 1.2, 1.0, 0.2, 0.5));

            double foodBefore = world.GetSnapshot().FoodSources[0].Quantity;
            double hungerBefore = world.GetSnapshot().Agents[0].Needs.Hunger;
            double fatigueBefore = world.GetSnapshot().Agents[1].Needs.Fatigue;

            for (int t = 0; t < 5; t++)
                world.Step();

            var after = world.GetSnapshot();
            var eater = after.Agents.Single(a => a.Id == 1);
            var rester = after.Agents.Single(a => a.Id == 2);

            Assert.That(eater.CurrentAction, Is.EqualTo(AgentActionType.Eat));
            Assert.That(eater.Needs.Hunger, Is.LessThan(hungerBefore));
            Assert.That(after.FoodSources[0].Quantity, Is.LessThan(foodBefore));
            Assert.That(after.FoodSources[0].Quantity, Is.GreaterThanOrEqualTo(0d));

            Assert.That(rester.CurrentAction, Is.EqualTo(AgentActionType.Rest));
            Assert.That(rester.Needs.Fatigue, Is.LessThan(fatigueBefore));

            foreach (var agent in after.Agents)
            {
                Assert.That(agent.Needs.Hunger, Is.InRange(0d, 1d));
                Assert.That(agent.Needs.Fatigue, Is.InRange(0d, 1d));
                Assert.That(agent.Needs.PerceivedSafety, Is.InRange(0d, 1d));
            }
        }

        [Test]
        public void PerceptionRadiusLimitsObservationsAndPreventsOmniscientKnowledge()
        {
            var world = SimulationWorld.CreateAutonomous(seed: 7, population: 0, populateDefaultWorld: false);
            world.SetFoodSources(
                new FoodSourceState(1, new WorldPosition(30, 50), 50, 60),
                new FoodSourceState(2, new WorldPosition(90, 50), 50, 60));

            world.RegisterAgent(1, new WorldPosition(20, 50),
                new AgentNeeds(0.5, 0.2, 1.0),
                AgentWeights.Default,
                perceptionRadius: 15.0);

            world.Step();

            var memory = world.GetSnapshot().GetAgentMemory(1);
            Assert.That(memory.Any(m => m.Kind == WorldEntityKind.Food && m.EntityId == 1), Is.True);
            Assert.That(memory.Any(m => m.Kind == WorldEntityKind.Food && m.EntityId == 2), Is.False);
        }

        [Test]
        public void MemoryExpiresOverTimeAndRemainsStaleUntilContradictoryEvidenceIsObserved()
        {
            var world = SimulationWorld.CreateAutonomous(seed: 12, population: 0, populateDefaultWorld: false);
            var originalFoodPos = new WorldPosition(25, 50);
            world.SetFoodSources(new FoodSourceState(1, originalFoodPos, 50, 60));
            world.RegisterAgent(1, new WorldPosition(15, 50),
                new AgentNeeds(0.2, 0.2, 1.0),
                new AgentWeights(1.0, 1.0, 1.0, 0.05, 0.5),
                perceptionRadius: 12.0);

            // Tick 1: agent observes Food#1 at (25, 50).
            world.Step();
            var mem1 = world.GetSnapshot().GetAgentMemory(1).Single(m => m.Kind == WorldEntityKind.Food && m.EntityId == 1);
            Assert.That(mem1.LastSeenPosition, Is.EqualTo(originalFoodPos));
            Assert.That(mem1.Confidence, Is.EqualTo(1.0d));

            // Move Food#1 far away outside perception radius, and move agent out of range by testing via AgentMemory directly + world revisit.
            // First verify outside-perception move does NOT update memory when agent is not looking at old location.
            var worldStale = SimulationWorld.CreateAutonomous(seed: 12, population: 0, populateDefaultWorld: false);
            worldStale.SetFoodSources(new FoodSourceState(1, new WorldPosition(50, 50), 50, 60));
            worldStale.RegisterAgent(1, new WorldPosition(40, 50),
                new AgentNeeds(0.05, 0.05, 1.0),
                new AgentWeights(1.0, 1.0, 1.0, 0.0, 0.5),
                perceptionRadius: 12.0);
            worldStale.Step(); // Observes Food#1 at (50, 50).

            // Now remove Food#1 while agent is still within 12 units of (50, 50) -> revisit/observation contradicts memory!
            worldStale.RemoveFoodSource(1);
            worldStale.Step();
            Assert.That(worldStale.GetSnapshot().GetAgentMemory(1)
                .Any(m => m.Kind == WorldEntityKind.Food && m.EntityId == 1), Is.False,
                "Observing the remembered location without the food must clear the stale belief.");

            // Verify stale knowledge persists when the remembered location is OUTSIDE perception radius, and decays/expires over time.
            var mem = new AgentMemory(capacity: 4, maxAgeTicks: 10);
            var obs = new AgentObservationBuffer();
            var foods = new[] { new FoodSourceState(1, new WorldPosition(80, 80), 40, 60) };
            PerceptionSystem.ObserveAndUpdateMemory(new WorldPosition(75, 80), 10.0, 1,
                foods, Array.Empty<RestLocationState>(), Array.Empty<DangerSourceState>(), mem, obs);
            Assert.That(mem.Count, Is.EqualTo(1));

            // Move food away and place agent far from (80, 80): memory stays stale at (80, 80) and decays.
            var movedFoods = new[] { new FoodSourceState(1, new WorldPosition(5, 5), 40, 60) };
            PerceptionSystem.ObserveAndUpdateMemory(new WorldPosition(50, 50), 10.0, 2,
                movedFoods, Array.Empty<RestLocationState>(), Array.Empty<DangerSourceState>(), mem, obs);
            Assert.That(mem.Count, Is.EqualTo(1));
            Assert.That(mem.Entries[0].LastSeenPosition, Is.EqualTo(new WorldPosition(80, 80)));
            Assert.That(mem.Entries[0].Confidence, Is.LessThan(1.0d));

            // After maxAgeTicks, stale entry expires.
            PerceptionSystem.ObserveAndUpdateMemory(new WorldPosition(50, 50), 10.0, 12,
                movedFoods, Array.Empty<RestLocationState>(), Array.Empty<DangerSourceState>(), mem, obs);
            Assert.That(mem.Count, Is.Zero);
        }

        [Test]
        public void DistinctWeightsProduceDifferentFeasibleChoicesInMatchedConditions()
        {
            var world = SimulationWorld.CreateAutonomous(seed: 99, population: 0, populateDefaultWorld: false);
            world.SetFoodSources(new FoodSourceState(1, new WorldPosition(35, 50), 50, 60));
            world.SetRestLocations(new RestLocationState(1, new WorldPosition(65, 50), 5));

            var matchedNeeds = new AgentNeeds(0.55, 0.55, 1.0);
            var matchedPos = new WorldPosition(50, 50);

            // Agent 1 values hunger heavily; Agent 2 values fatigue heavily.
            world.RegisterAgent(1, matchedPos, matchedNeeds, new AgentWeights(1.6, 0.6, 1.0, 0.2, 0.5), perceptionRadius: 25.0);
            world.RegisterAgent(2, matchedPos, matchedNeeds, new AgentWeights(0.6, 1.6, 1.0, 0.2, 0.5), perceptionRadius: 25.0);

            world.Step();
            var snap = world.GetSnapshot();
            var a1 = snap.Agents.Single(a => a.Id == 1);
            var a2 = snap.Agents.Single(a => a.Id == 2);

            Assert.That(a1.CurrentAction, Is.EqualTo(AgentActionType.SeekFood));
            Assert.That(a2.CurrentAction, Is.EqualTo(AgentActionType.SeekRest));
        }

        [Test]
        public void CommitmentHoldsSteadyWhileUrgentDangerInterruptsImmediately()
        {
            var world = SimulationWorld.CreateAutonomous(seed: 21, population: 0, populateDefaultWorld: false);
            world.SetFoodSources(new FoodSourceState(1, new WorldPosition(30, 50), 60, 60));
            world.RegisterAgent(1, new WorldPosition(29, 50),
                new AgentNeeds(0.75, 0.20, 1.0),
                new AgentWeights(1.1, 0.9, 1.2, 0.2, 0.2),
                perceptionRadius: 22.0);

            world.Step();
            var eating = world.GetSnapshot().Agents[0];
            Assert.That(eating.CurrentAction, Is.EqualTo(AgentActionType.Eat));
            Assert.That(eating.Decision.CommitmentTicksRemaining, Is.GreaterThan(0));

            // Introduce urgent danger right next to the eating agent -> must interrupt immediately.
            world.AddOrMoveDanger(1, new WorldPosition(31, 50), radius: 16.0, intensity: 0.95);
            world.Step();

            var fleeing = world.GetSnapshot().Agents[0];
            Assert.That(fleeing.CurrentAction, Is.EqualTo(AgentActionType.Flee));
            Assert.That(fleeing.Decision.Reason, Is.EqualTo(DecisionReason.UrgentThreatInterrupt));
            Assert.That(fleeing.Needs.PerceivedSafety, Is.LessThan(0.5d));
            Assert.That(fleeing.Position.X, Is.LessThan(eating.Position.X), "Agent should move away from danger on +X.");
        }

        [Test]
        public void FiniteSharedFoodConflictResolvesDeterministicallyWithoutCreatingResourcesOrNegativeQuantity()
        {
            var world = SimulationWorld.CreateAutonomous(seed: 33, population: 0, populateDefaultWorld: false);
            // Only 2.0 food units remain; EatAmountPerTick is 1.5 -> Agent 1 (closest) gets 1.5, Agent 2 gets 0.5, Agent 3 gets 0.
            world.SetFoodSources(new FoodSourceState(1, new WorldPosition(50, 50), 2.0, 60.0));

            var hungry = new AgentNeeds(0.90, 0.10, 1.0);
            var foodWeights = new AgentWeights(1.5, 0.5, 1.0, 0.1, 0.5);

            // Agent 3 is farthest (dist 2.0), Agent 2 and Agent 1 are equidistant (dist 1.0) -> Agent 1 wins tie by lowest ID.
            world.RegisterAgent(3, new WorldPosition(52, 50), hungry, foodWeights);
            world.RegisterAgent(2, new WorldPosition(51, 50), hungry, foodWeights);
            world.RegisterAgent(1, new WorldPosition(49, 50), hungry, foodWeights);

            world.Step();
            var snap = world.GetSnapshot();
            var a1 = snap.Agents.Single(a => a.Id == 1);
            var a2 = snap.Agents.Single(a => a.Id == 2);
            var a3 = snap.Agents.Single(a => a.Id == 3);

            Assert.That(snap.FoodSources[0].Quantity, Is.EqualTo(0d).Within(1e-9));
            Assert.That(a1.Needs.Hunger, Is.LessThan(a2.Needs.Hunger), "Agent 1 (lowest ID tie-break) consumes full bite.");
            Assert.That(a2.Needs.Hunger, Is.LessThan(a3.Needs.Hunger), "Agent 2 consumes remaining 0.5; Agent 3 gets none.");
            Assert.That(a3.Needs.Hunger, Is.GreaterThan(0.90d), "Agent 3 received no food so hunger drifted up.");
        }

        [Test]
        public void ResetAndTickStampedInterventionsReplayIdenticallyIndependentOfFramePartitioning()
        {
            var runtimeA = new SimulationRuntime(SimulationWorld.CreateAutonomous(seed: 42), maxTicksPerAdvance: 2);
            var runtimeB = new SimulationRuntime(SimulationWorld.CreateAutonomous(seed: 42), maxTicksPerAdvance: 8);

            // Run A in fine-grained 20ms frames, applying interventions at tick 5 and tick 10.
            runtimeA.Run();
            bool movedA = false;
            bool dangerA = false;
            while (runtimeA.GetSnapshot().Tick < 15)
            {
                runtimeA.Advance(TimeSpan.FromMilliseconds(20));
                long tick = runtimeA.GetSnapshot().Tick;
                if (!movedA && tick == 5)
                {
                    runtimeA.MoveFoodSource(1, new WorldPosition(85, 85));
                    movedA = true;
                }
                if (!dangerA && tick == 10)
                {
                    runtimeA.AddOrMoveDanger(1, new WorldPosition(50, 50));
                    dangerA = true;
                }
            }

            // Run B with single-steps and exact same tick-stamped interventions.
            for (int t = 1; t <= 15; t++)
            {
                runtimeB.StepOnce();
                if (t == 5)
                    runtimeB.MoveFoodSource(1, new WorldPosition(85, 85));
                if (t == 10)
                    runtimeB.AddOrMoveDanger(1, new WorldPosition(50, 50));
            }

            var snapA = runtimeA.GetSnapshot();
            var snapB = runtimeB.GetSnapshot();
            Assert.That(snapA.Tick, Is.EqualTo(15));
            Assert.That(snapA.Agents, Is.EqualTo(snapB.Agents));
            Assert.That(snapA.FoodSources, Is.EqualTo(snapB.FoodSources));
            Assert.That(snapA.DangerSources, Is.EqualTo(snapB.DangerSources));

            // Reset restores initial world & cognition cleanly.
            var initial = SimulationWorld.CreateAutonomous(seed: 42).GetSnapshot();
            runtimeA.Reset();
            var resetSnap = runtimeA.GetSnapshot();
            Assert.That(resetSnap.Tick, Is.Zero);
            Assert.That(resetSnap.Agents, Is.EqualTo(initial.Agents));
            Assert.That(resetSnap.FoodSources, Is.EqualTo(initial.FoodSources));
            Assert.That(resetSnap.DangerSources, Is.Empty);
        }

        [Test]
        public void FleeingAgentDoesNotOscillateBackIntoRememberedDanger()
        {
            var world = SimulationWorld.CreateAutonomous(seed: 55, population: 0, populateDefaultWorld: false);
            var dangerPos = new WorldPosition(50, 50);
            world.SetFoodSources(new FoodSourceState(1, new WorldPosition(52, 50), 60, 60));
            world.AddOrMoveDanger(1, dangerPos, radius: 16.0, intensity: 0.90);

            // Moderately hungry, cautious agent starts near food & danger.
            world.RegisterAgent(1, new WorldPosition(42, 50),
                new AgentNeeds(0.55, 0.20, 1.0),
                new AgentWeights(1.0, 0.9, 1.25, 0.45, 0.25),
                perceptionRadius: 22.0);

            int fleeEntries = 0;
            AgentActionType prevAction = AgentActionType.Idle;
            bool leftDangerZone = false;
            bool reenteredDangerZone = false;

            for (int t = 0; t < 35; t++)
            {
                world.Step();
                var agent = world.GetSnapshot().Agents[0];
                double dist = PerceptionSystem.Distance(agent.Position, dangerPos);

                if (agent.CurrentAction == AgentActionType.Flee && prevAction != AgentActionType.Flee)
                    fleeEntries++;

                if (dist > 16.0)
                    leftDangerZone = true;
                else if (leftDangerZone)
                    reenteredDangerZone = true;

                prevAction = agent.CurrentAction;
            }

            Assert.That(leftDangerZone, Is.True, "Agent should escape outside the danger radius.");
            Assert.That(reenteredDangerZone, Is.False, "Cautious agent should not oscillate back inside remembered danger.");
            Assert.That(fleeEntries, Is.LessThanOrEqualTo(1), "Agent should not repeatedly re-trigger Flee in a ping-pong loop.");
        }

        [Test]
        public void HighNeedRiskTolerantAgentStillTakesIntentionalRiskNearModerateDanger()
        {
            var world = SimulationWorld.CreateAutonomous(seed: 77, population: 0, populateDefaultWorld: false);
            world.SetFoodSources(new FoodSourceState(1, new WorldPosition(40, 50), 60, 60));
            world.AddOrMoveDanger(1, new WorldPosition(49, 50), radius: 16.0, intensity: 0.65);

            var starving = new AgentNeeds(0.95, 0.15, 1.0);
            var startPos = new WorldPosition(38, 50);

            // Agent 1: bold, starving, low safety weight -> intentional risk-taking to eat.
            world.RegisterAgent(1, startPos, starving,
                new AgentWeights(1.45, 0.8, 0.70, 0.25, 0.85), perceptionRadius: 22.0);
            // Agent 2: cautious, high safety weight in identical position & needs -> flees.
            world.RegisterAgent(2, startPos, starving,
                new AgentWeights(1.0, 0.8, 1.35, 0.25, 0.15), perceptionRadius: 22.0);

            world.Step();
            var snap = world.GetSnapshot();
            var bold = snap.Agents.Single(a => a.Id == 1);
            var cautious = snap.Agents.Single(a => a.Id == 2);

            Assert.That(bold.CurrentAction, Is.EqualTo(AgentActionType.Eat),
                "High-need, high-risk-tolerance agent should still intentionally eat despite moderate danger.");
            Assert.That(cautious.CurrentAction, Is.EqualTo(AgentActionType.Flee),
                "Cautious agent in the same moderate danger should flee.");
        }
    }
}
