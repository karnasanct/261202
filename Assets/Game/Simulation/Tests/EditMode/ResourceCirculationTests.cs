using System;
using System.Linq;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class ResourceCirculationTests
    {
        [Test]
        public void InventoryFoodEatingAwayFromSourceAndFuelEnhancedRestPreserveExactConservation()
        {
            var world = SimulationWorld.CreateResourceCirculation(seed: 11, population: 0, populateDefaultWorld: false);
            world.SetFoodSources(new FoodSourceState(1, new WorldPosition(90, 90), 25, 40));
            world.SetRestLocations(new RestLocationState(1, new WorldPosition(20, 20), 6));

            // Agent 1 is far from food source (90,90) but carries 2 food -> eats from inventory without touching world source.
            world.RegisterAgent(1, new WorldPosition(10, 50),
                new AgentNeeds(0.80, 0.15, 1.0),
                new AgentWeights(1.2, 0.9, 1.0, 0.2, 0.5),
                perceptionRadius: 22.0,
                inventory: new AgentInventory(food: 2, fuel: 0),
                skills: AgentSkills.Default);

            // Agent 2 is tired at RestLocation with 1 fuel -> burns 1 fuel for enhanced rest.
            world.RegisterAgent(2, new WorldPosition(20, 20),
                new AgentNeeds(0.15, 0.85, 1.0),
                new AgentWeights(0.9, 1.3, 1.0, 0.2, 0.5),
                perceptionRadius: 22.0,
                inventory: new AgentInventory(food: 0, fuel: 1),
                skills: AgentSkills.Default);

            // Agent 3 is tired at RestLocation with 0 fuel -> basic rest still works without fuel.
            world.RegisterAgent(3, new WorldPosition(21, 20),
                new AgentNeeds(0.15, 0.85, 1.0),
                new AgentWeights(0.9, 1.3, 1.0, 0.2, 0.5),
                perceptionRadius: 22.0,
                inventory: new AgentInventory(food: 0, fuel: 0),
                skills: AgentSkills.Default);

            world.Step();
            var snap = world.GetSnapshot();
            var a1 = snap.Agents.Single(a => a.Id == 1);
            var a2 = snap.Agents.Single(a => a.Id == 2);
            var a3 = snap.Agents.Single(a => a.Id == 3);

            Assert.That(a1.CurrentAction, Is.EqualTo(AgentActionType.EatFromInventory));
            Assert.That(a1.Inventory.Food, Is.EqualTo(1));
            Assert.That(a1.Needs.Hunger, Is.LessThan(0.55d));
            Assert.That(snap.FoodSources[0].Quantity, Is.EqualTo(25d), "Eating owned food must not decrement world food source.");

            Assert.That(a2.CurrentAction, Is.EqualTo(AgentActionType.Rest));
            Assert.That(a2.Inventory.Fuel, Is.EqualTo(0), "Fuel-enhanced rest explicitly consumes 1 fuel.");
            Assert.That(a3.CurrentAction, Is.EqualTo(AgentActionType.Rest));
            Assert.That(a3.Needs.Fatigue, Is.LessThan(0.85d), "Basic rest works without fuel.");
            Assert.That(a2.Needs.Fatigue, Is.LessThan(a3.Needs.Fatigue), "Consuming fuel improves rest recovery over basic rest.");

            Assert.That(snap.VerifyConservation(out double foodErr, out int fuelErr), Is.True,
                $"Conservation failed: foodErr={foodErr}, fuelErr={fuelErr}");
        }

        [Test]
        public void FiniteGatheringContentionResolvesDeterministicallyWithoutNegativeStockOrOverflow()
        {
            var world = SimulationWorld.CreateResourceCirculation(seed: 19, population: 0, populateDefaultWorld: false);
            // Only 2 units of fuel exist; high-skill agents want 2 each.
            world.SetFuelSources(new FuelSourceState(1, new WorldPosition(50, 50), 2, 40));

            var highFuelSkill = new AgentSkills(0.8, 1.35); // yield 2
            var weights = new AgentWeights(0.8, 1.3, 1.0, 0.1, 0.5);
            var needs = new AgentNeeds(0.15, 0.45, 1.0);

            // Agent 2 and Agent 1 are equidistant (dist 1.0) -> Agent 1 wins tie-break by lowest ID.
            world.RegisterAgent(2, new WorldPosition(51, 50), needs, weights, 22.0, AgentInventory.Empty(), highFuelSkill);
            world.RegisterAgent(1, new WorldPosition(49, 50), needs, weights, 22.0, AgentInventory.Empty(), highFuelSkill);

            world.Step();
            var snap = world.GetSnapshot();
            var a1 = snap.Agents.Single(a => a.Id == 1);
            var a2 = snap.Agents.Single(a => a.Id == 2);

            Assert.That(snap.FuelSources[0].Quantity, Is.EqualTo(0));
            Assert.That(a1.Inventory.Fuel, Is.EqualTo(2));
            Assert.That(a2.Inventory.Fuel, Is.EqualTo(0));
            Assert.That(snap.VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void AtomicBarterRejectsInvalidSelfStaleOutOfRangeInsufficientStockAndCapacityOverflow()
        {
            var world = SimulationWorld.CreateResourceCirculation(seed: 23, population: 0, populateDefaultWorld: false);
            world.RegisterAgent(1, new WorldPosition(50, 50), AgentNeeds.Default, AgentWeights.Default,
                22.0, new AgentInventory(food: 3, fuel: 0, capacity: 4), AgentSkills.Default);
            world.RegisterAgent(2, new WorldPosition(53, 50), AgentNeeds.Default, AgentWeights.Default,
                22.0, new AgentInventory(food: 0, fuel: 3, capacity: 4), AgentSkills.Default);
            world.RegisterAgent(3, new WorldPosition(80, 80), AgentNeeds.Default, AgentWeights.Default,
                22.0, new AgentInventory(food: 0, fuel: 3, capacity: 4), AgentSkills.Default);
            world.RegisterAgent(4, new WorldPosition(52, 50), AgentNeeds.Default, AgentWeights.Default,
                22.0, new AgentInventory(food: 0, fuel: 0, capacity: 4), AgentSkills.Default);

            var offer = world.PublishOffer(1, ResourceKind.Food, 1, ResourceKind.Fuel, 1, lifetimeTicks: 2);

            // Self-trade rejected
            Assert.That(world.TryCommitOffer(1, offer), Is.EqualTo(TradeOutcomeReason.RefusedSelfTrade));

            // Out-of-range rejected
            Assert.That(world.TryCommitOffer(3, offer), Is.EqualTo(TradeOutcomeReason.RefusedOutOfRange));

            // Insufficient stock rejected
            Assert.That(world.TryCommitOffer(4, offer), Is.EqualTo(TradeOutcomeReason.RefusedInsufficientStock));

            // Valid atomic commit succeeds
            Assert.That(world.TryCommitOffer(2, offer), Is.EqualTo(TradeOutcomeReason.AcceptedAndCommitted));

            // Duplicate execution on already-committed offer rejected as stale
            Assert.That(world.TryCommitOffer(2, offer), Is.EqualTo(TradeOutcomeReason.RefusedExpiredOrStale));

            var afterCommit = world.GetSnapshot();
            Assert.That(afterCommit.Agents.Single(a => a.Id == 1).Inventory, Is.EqualTo(new AgentInventory(2, 1, 4)));
            Assert.That(afterCommit.Agents.Single(a => a.Id == 2).Inventory, Is.EqualTo(new AgentInventory(1, 2, 4)));
            Assert.That(afterCommit.VerifyConservation(out _, out _), Is.True);

            // Capacity overflow rejected (Agent 1 has 3/4 items; giving 1 Food for 3 Fuel would total 5 > 4)
            var overflowOffer = world.PublishOffer(1, ResourceKind.Food, 1, ResourceKind.Fuel, 3, lifetimeTicks: 5);
            Assert.That(world.TryCommitOffer(2, overflowOffer), Is.EqualTo(TradeOutcomeReason.RefusedInsufficientStock));

            // Give Agent 2 a valid stock for overflow test via a fresh world
            var capWorld = SimulationWorld.CreateResourceCirculation(seed: 24, population: 0, populateDefaultWorld: false);
            capWorld.RegisterAgent(1, new WorldPosition(50, 50), AgentNeeds.Default, AgentWeights.Default,
                22.0, new AgentInventory(food: 3, fuel: 0, capacity: 4), AgentSkills.Default);
            capWorld.RegisterAgent(2, new WorldPosition(52, 50), AgentNeeds.Default, AgentWeights.Default,
                22.0, new AgentInventory(food: 0, fuel: 3, capacity: 4), AgentSkills.Default);
            var capOffer = capWorld.PublishOffer(1, ResourceKind.Food, 1, ResourceKind.Fuel, 3, lifetimeTicks: 5);
            Assert.That(capWorld.TryCommitOffer(2, capOffer), Is.EqualTo(TradeOutcomeReason.RefusedInsufficientCapacity));
            Assert.That(capWorld.GetSnapshot().Agents.Single(a => a.Id == 1).Inventory.Food, Is.EqualTo(3));

            // Expired offer rejected
            var expOffer = capWorld.PublishOffer(1, ResourceKind.Food, 1, ResourceKind.Fuel, 1, lifetimeTicks: 1);
            capWorld.Step();
            capWorld.Step();
            Assert.That(capWorld.TryCommitOffer(2, expOffer), Is.EqualTo(TradeOutcomeReason.RefusedExpiredOrStale));
        }

        [Test]
        public void VoluntaryRefusalOccursWhenOfferDoesNotBenefitResponder()
        {
            var world = SimulationWorld.CreateResourceCirculation(seed: 31, population: 0, populateDefaultWorld: false);
            // Agent 1 advertises 1 Food for 1 Fuel.
            world.RegisterAgent(1, new WorldPosition(50, 50),
                new AgentNeeds(0.15, 0.50, 1.0),
                new AgentWeights(1.0, 1.0, 1.0, 0.1, 0.5),
                22.0, new AgentInventory(food: 3, fuel: 0), AgentSkills.Default);

            // Agent 2 is well-fed (Hunger 0.05) and exhausted (Fatigue 0.90) with only 1 Fuel -> must refuse giving away its only fuel.
            world.RegisterAgent(2, new WorldPosition(52, 50),
                new AgentNeeds(0.05, 0.90, 1.0),
                new AgentWeights(0.8, 1.4, 1.0, 0.1, 0.5),
                22.0, new AgentInventory(food: 1, fuel: 1), AgentSkills.Default);

            world.PublishOffer(1, ResourceKind.Food, 1, ResourceKind.Fuel, 1, lifetimeTicks: 10);
            world.Step();

            var snap = world.GetSnapshot();
            Assert.That(snap.Ledger.CompletedTrades, Is.EqualTo(0));
            Assert.That(snap.Ledger.RefusedTrades, Is.GreaterThanOrEqualTo(1));
            Assert.That(snap.RecentTrades.Any(r => !r.Accepted && r.Reason == TradeOutcomeReason.RefusedInsufficientUtility), Is.True);
            Assert.That(snap.Agents.Single(a => a.Id == 2).Inventory.Fuel, Is.EqualTo(1));
        }

        [Test]
        public void PeerPerceptionIsRadiusBoundedAndDangerInterruptsPendingBarter()
        {
            var world = SimulationWorld.CreateResourceCirculation(seed: 41, population: 0, populateDefaultWorld: false);
            world.RegisterAgent(1, new WorldPosition(20, 50),
                new AgentNeeds(0.20, 0.45, 1.0),
                new AgentWeights(1.0, 1.0, 1.3, 0.1, 0.2),
                perceptionRadius: 15.0,
                inventory: new AgentInventory(food: 3, fuel: 0), skills: AgentSkills.Default);
            // Far peer outside perception radius (dist 60 > 15)
            world.RegisterAgent(2, new WorldPosition(80, 50),
                new AgentNeeds(0.45, 0.20, 1.0),
                new AgentWeights(1.0, 1.0, 1.3, 0.1, 0.2),
                perceptionRadius: 15.0,
                inventory: new AgentInventory(food: 0, fuel: 3), skills: AgentSkills.Default);

            world.PublishOffer(1, ResourceKind.Food, 1, ResourceKind.Fuel, 1, lifetimeTicks: 10);
            world.Step();
            Assert.That(world.GetSnapshot().GetAgentMemory(2).Any(m => m.Kind == WorldEntityKind.Peer && m.EntityId == 1), Is.False,
                "Peers outside perception radius must not be known.");

            // Place urgent danger right next to two close trading partners -> interrupts trade with Flee.
            var dangerWorld = SimulationWorld.CreateResourceCirculation(seed: 42, population: 0, populateDefaultWorld: false);
            dangerWorld.RegisterAgent(1, new WorldPosition(50, 50),
                new AgentNeeds(0.20, 0.50, 1.0),
                new AgentWeights(1.0, 1.0, 1.35, 0.1, 0.15),
                22.0, new AgentInventory(food: 3, fuel: 0), AgentSkills.Default);
            dangerWorld.RegisterAgent(2, new WorldPosition(52, 50),
                new AgentNeeds(0.50, 0.20, 1.0),
                new AgentWeights(1.0, 1.0, 1.35, 0.1, 0.15),
                22.0, new AgentInventory(food: 0, fuel: 3), AgentSkills.Default);
            dangerWorld.PublishOffer(1, ResourceKind.Food, 1, ResourceKind.Fuel, 1, lifetimeTicks: 10);
            dangerWorld.AddOrMoveDanger(1, new WorldPosition(51, 51), radius: 16.0, intensity: 0.95);

            dangerWorld.Step();
            var snap = dangerWorld.GetSnapshot();
            Assert.That(snap.Ledger.CompletedTrades, Is.EqualTo(0));
            Assert.That(snap.Agents.Single(a => a.Id == 1).CurrentAction, Is.EqualTo(AgentActionType.Flee));
            Assert.That(snap.Agents.Single(a => a.Id == 2).CurrentAction, Is.EqualTo(AgentActionType.Flee));
        }

        [Test]
        public void AutonomousCirculationDemonstratesGatheringVoluntaryBarterConsumptionAndConservation()
        {
            // Fully autonomous end-to-end integration test: NO manually injected trades or inventories.
            var world = SimulationWorld.CreateResourceCirculation(seed: 42, population: 8);

            for (int t = 0; t < 350; t++)
            {
                world.Step();
                if (t % 25 == 0)
                {
                    var mid = world.GetSnapshot();
                    Assert.That(mid.VerifyConservation(out double midFoodErr, out int midFuelErr), Is.True,
                        $"Conservation violated at tick {mid.Tick}: foodErr={midFoodErr}, fuelErr={midFuelErr}");
                }
            }

            var finalSnap = world.GetSnapshot();
            var ledger = finalSnap.Ledger;

            Assert.That(ledger.FoodHarvested, Is.GreaterThan(0d), "Agents should autonomously gather food.");
            Assert.That(ledger.FuelHarvested, Is.GreaterThan(0), "Agents should autonomously gather fuel.");
            Assert.That(ledger.CompletedTrades, Is.GreaterThanOrEqualTo(1), "Agents should autonomously complete voluntary barter.");
            Assert.That(ledger.FoodConsumed, Is.GreaterThan(0d), "Agents should consume acquired food.");
            Assert.That(ledger.FuelConsumed, Is.GreaterThan(0), "Agents should consume acquired fuel for enhanced rest.");
            Assert.That(finalSnap.VerifyConservation(out double foodErr, out int fuelErr), Is.True,
                $"Final conservation failed: foodErr={foodErr}, fuelErr={fuelErr}");

            // Verify reset and deterministic replay of the full R3 scenario.
            world.Reset();
            var afterReset = world.GetSnapshot();
            Assert.That(afterReset.Tick, Is.Zero);
            Assert.That(afterReset.Ledger.CompletedTrades, Is.Zero);
            Assert.That(afterReset.Ledger.FoodHarvested, Is.Zero);
            Assert.That(afterReset.Ledger.FuelHarvested, Is.Zero);
            Assert.That(afterReset.RecentTrades, Is.Empty);

            for (int t = 0; t < 350; t++)
                world.Step();

            var replayed = world.GetSnapshot();
            Assert.That(replayed.Ledger, Is.EqualTo(ledger));
            Assert.That(replayed.Agents, Is.EqualTo(finalSnap.Agents));
        }

        [Test]
        public void DepletingFuelSourceUpdatesLedgerAndCausesLocalAdaptation()
        {
            var world = SimulationWorld.CreateResourceCirculation(seed: 42, population: 8);
            for (int t = 0; t < 20; t++)
                world.Step();

            Assert.That(world.DepleteFuelSource(1), Is.True);
            var afterDeplete = world.GetSnapshot();
            Assert.That(afterDeplete.FuelSources.Single(f => f.Id == 1).Quantity, Is.EqualTo(0));
            Assert.That(afterDeplete.Ledger.DebugFuelRemovals, Is.GreaterThan(0));
            Assert.That(afterDeplete.VerifyConservation(out _, out _), Is.True);

            for (int t = 0; t < 40; t++)
                world.Step();

            // Explicit replenish restores stock and records debug injection accurately.
            world.ReplenishAllFoodSources();
            var afterReplenish = world.GetSnapshot();
            Assert.That(afterReplenish.FuelSources.All(f => f.Quantity == f.MaxQuantity), Is.True);
            Assert.That(afterReplenish.Ledger.DebugFuelInjections, Is.GreaterThan(0));
            Assert.That(afterReplenish.VerifyConservation(out _, out _), Is.True);
        }
    }
}
