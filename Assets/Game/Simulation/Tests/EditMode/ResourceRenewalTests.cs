using System.Linq;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class ResourceRenewalTests
    {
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
