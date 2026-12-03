using System.Linq;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class ResourceRenewalTests
    {
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void TickZeroReplacementKeepsActualStockAndEarlierInterventions(bool injectFood, bool injectFuel)
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            var location = new WorldPosition(70, 70);
            world.SetFoodSources(new FoodSourceState(7, location, 3, 10));
            world.SetFuelSources(new FuelSourceState(7, location, 5, 10));
            if (injectFood) world.ReplenishFoodSource(7, 2);
            else world.RemoveFoodSource(7);
            if (injectFuel) world.ReplenishFuelSource(7, 2);
            else world.RemoveFuelSource(7);
            world.SetFoodSources(new FoodSourceState(8, location, 1, 8));
            world.SetFuelSources(new FuelSourceState(8, location, 6, 8));

            var ledger = world.GetLedgerSnapshot();
            Assert.That(ledger.InitialWorldFood, Is.EqualTo(3));
            Assert.That(ledger.InitialInventoryFood, Is.EqualTo(1));
            Assert.That(ledger.DebugFoodInjections, Is.EqualTo(injectFood ? 2 : 1));
            Assert.That(ledger.DebugFoodRemovals, Is.EqualTo(injectFood ? 4 : 3));
            Assert.That(ledger.InitialWorldFuel, Is.EqualTo(5));
            Assert.That(ledger.InitialInventoryFuel, Is.EqualTo(1));
            Assert.That(ledger.DebugFuelInjections, Is.EqualTo(injectFuel ? 2 : 6));
            Assert.That(ledger.DebugFuelRemovals, Is.EqualTo(injectFuel ? 1 : 5));
            var restored = SimulationWorld.RestoreSave(world.CaptureSave());
            for (int tick = 0; tick <= 12; ++tick)
            {
                Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
                Assert.That(world.CaptureSave(), Is.EqualTo(restored.CaptureSave()));
                world.Step();
                restored.Step();
            }
        }

        [Test]
        public void RecreatingAllFoodSitesRestartsUsableRenewalClocksAndSavesPartialProgress()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            var sites = world.GetSnapshot().FoodSources;
            foreach (var site in sites)
                Assert.That(world.RemoveFoodSource(site.Id), Is.True);
            world.Step();
            world.ReplenishAllFoodSources();
            Assert.That(world.GetSnapshot().SourceOperations.Count(source => source.Kind == ResourceKind.Food),
                Is.EqualTo(sites.Count));
            var siteId = sites[0].Id;
            Assert.That(world.DepleteSource(ResourceKind.Food, siteId), Is.True);
            world.Step();
            var restored = SimulationWorld.RestoreSave(world.CaptureSave());
            for (int tick = 2; tick <= 5; ++tick)
            {
                Assert.That(world.GetSnapshot().FoodSources.Single(site => site.Id == siteId).Quantity,
                    Is.EqualTo(tick == 5 ? 1 : 0));
                Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
                Assert.That(world.CaptureSave(), Is.EqualTo(restored.CaptureSave()));
                world.Step();
                restored.Step();
            }
        }

        [Test]
        public void DisabledSuspendedAndFullSitesDoNotBankProduction()
        {
            var world = SimulationWorld.CreateRenewable(population: 0,
                settings: new RenewalSettings(foodCapacity: 2, fuelCapacity: 2));
            for (int i = 0; i < 20; i++) world.Step();
            world.DepleteSource(ResourceKind.Food, 1);
            world.DepleteSource(ResourceKind.Fuel, 1);
            world.SetSourceDisabled(ResourceKind.Fuel, 1, true);
            world.SetRenewalSuspended(ResourceKind.Food, 1, true);
            for (int i = 0; i < 20; i++) world.Step();
            Assert.That(world.GetLedgerSnapshot().NaturalFoodRegrowth, Is.Zero);
            Assert.That(world.GetLedgerSnapshot().NaturalFuelRegrowth, Is.Zero);
            world.SetSourceDisabled(ResourceKind.Fuel, 1, false);
            world.SetRenewalSuspended(ResourceKind.Food, 1, false);
            for (int i = 0; i < 3; i++) world.Step();
            Assert.That(world.GetSnapshot().FoodSources[0].Quantity, Is.Zero);
            world.Step();
            Assert.That(world.GetSnapshot().FoodSources[0].Quantity, Is.EqualTo(1));
            for (int i = 0; i < 20; i++) world.Step();
            Assert.That(world.GetSnapshot().FoodSources[0].Quantity, Is.EqualTo(2));
            Assert.That(world.GetSnapshot().FuelSources[0].Quantity, Is.EqualTo(2));
            world.RemoveFoodSource(1);
            world.RemoveFuelSource(1);
            Assert.That(world.SetRenewalSuspended(ResourceKind.Food, 1, false), Is.False);
            Assert.That(world.SetSourceDisabled(ResourceKind.Fuel, 1, false), Is.False);
            world.Step();
            Assert.That(world.GetSnapshot().SourceOperations.Count, Is.EqualTo(4));
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void SupplyConfigurationIsIndependentOfPopulation()
        {
            var small = SimulationWorld.CreateRenewable(population: 2).GetSnapshot();
            var large = SimulationWorld.CreateRenewable(population: 20).GetSnapshot();
            Assert.That(large.FoodSources, Is.EqualTo(small.FoodSources));
            Assert.That(large.FuelSources, Is.EqualTo(small.FuelSources));
        }

        [Test]
        public void DisabledSourceIsLearnedLocally()
        {
            var world = SimulationWorld.CreateRenewable(population: 0);
            world.SetFoodSources(new FoodSourceState(1, new WorldPosition(50, 50), 10, 10));
            world.RegisterAgent(1, new WorldPosition(50, 50), AgentNeeds.Default, AgentWeights.Default, 2);
            world.RegisterAgent(2, new WorldPosition(90, 90), AgentNeeds.Default, AgentWeights.Default, 2);
            world.Step();
            Assert.That(world.GetAgentMemory(1).Any(x => x.Kind == WorldEntityKind.Food), Is.True);
            Assert.That(world.GetAgentMemory(2).Any(x => x.Kind == WorldEntityKind.Food), Is.False);
            world.SetSourceDisabled(ResourceKind.Food, 1, true);
            Assert.That(world.GetAgentMemory(1).Any(x => x.Kind == WorldEntityKind.Food), Is.True);
            Assert.That(world.GetSnapshot().FoodSources.Single().Quantity, Is.GreaterThan(0));
            world.Step();
            Assert.That(world.GetAgentMemory(1).Any(x => x.Kind == WorldEntityKind.Food), Is.False);
            Assert.That(world.GetAgentMemory(2).Any(x => x.Kind == WorldEntityKind.Food), Is.False);
        }

        [Test]
        public void SeededShockReplayConservesResourcesAndSupportsRecurringLateActivity()
        {
            var world = SimulationWorld.CreateRenewable();
            var first = Replay(world);
            world.Reset();
            var second = Replay(world);
            Assert.That(second, Is.EqualTo(first));
        }

        private static ResourceLedgerSnapshot Replay(SimulationWorld world)
        {
            ResourceLedgerSnapshot last = default;
            for (int tick = 1; tick <= 3000; tick++)
            {
                if (tick == 1001 || tick == 2001)
                {
                    for (int id = 1; id <= 3; id++)
                        Assert.That(world.SetRenewalSuspended(ResourceKind.Food, id, tick == 1001), Is.True);
                }
                world.Step();
                if (tick % 500 != 0)
                    continue;
                var snapshot = world.GetSnapshot();
                Assert.That(snapshot.VerifyConservation(out double food, out int fuel), Is.True);
                Assert.That(food, Is.Zero);
                Assert.That(fuel, Is.Zero);
                if (tick >= 2500)
                {
                    Assert.That(snapshot.Ledger.FoodHarvested, Is.GreaterThan(last.FoodHarvested));
                    Assert.That(snapshot.Ledger.FoodConsumed, Is.GreaterThan(last.FoodConsumed));
                }
                last = snapshot.Ledger;
            }


            Assert.That(last.DebugFoodInjections, Is.Zero);
            Assert.That(last.DebugFuelInjections, Is.Zero);
            return last;
        }
    }
}
