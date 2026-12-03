using System.Linq;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class PlayerParticipationTests
    {
        [Test]
        public void IdleHumanIsNotDrivenByAutonomyAndMovementIsClamped()
        {
            var world = SimulationWorld.CreatePlayable();
            var before = world.GetSnapshot();
            Advance(world, 10);
            Assert.That(world.Player.Position, Is.EqualTo(before.Agents.Last().Position));
            Assert.That(world.GetSnapshot().Agents.First().Position, Is.Not.EqualTo(before.Agents.First().Position));
            var position = world.Player.Position;
            world.SetPlayerMovement(new WorldPosition(double.MaxValue, double.MaxValue));
            world.Step();
            var moved = world.Player.Position;
            Assert.That(System.Math.Sqrt(System.Math.Pow(moved.X - position.X, 2) +
                System.Math.Pow(moved.Y - position.Y, 2)), Is.EqualTo(2).Within(1e-10));
            Advance(world, 100);
            Assert.That(world.Player.Position, Is.EqualTo(new WorldPosition(100, 100)));
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void GatherCompletesOnlyAfterTenTicksAndMovementCancels()
        {
            var world = CreateLocal();
            world.QueuePlayerCommand(PlayerCommand.GatherFood, 9);
            Advance(world, 9);
            Assert.That(world.Player.Inventory.Food, Is.EqualTo(1));
            world.SetPlayerMovement(new WorldPosition(0.1, 0));
            world.Step();
            Assert.That(world.Player.Inventory.Food, Is.EqualTo(1));
            Assert.That(world.PlayerFeedback, Does.Contain("cancelled"));
            world.SetPlayerMovement(default);

            world.QueuePlayerCommand(PlayerCommand.GatherFood, 9);
            Advance(world, 10);
            Assert.That(world.Player.Inventory.Food, Is.EqualTo(2));
            Assert.That(world.GetSnapshot().FoodSources.Single().Quantity, Is.Zero);
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
            world.QueuePlayerCommand(PlayerCommand.GatherFood, 999);
            world.Step();
            Assert.That(world.PlayerFeedback, Does.Contain("Unavailable"));
        }

        [Test]
        public void PlayerAndNpcCompeteForOneUnitByExistingDistanceRule()
        {
            var world = CreateLocal();
            world.SetFoodSources(new FoodSourceState(9, new WorldPosition(29, 27), 1, 1));
            world.QueuePlayerCommand(PlayerCommand.GatherFood, 9);
            Advance(world, 9);
            world.RegisterAgent(2, new WorldPosition(29, 27), new AgentNeeds(0.85, 0.05, 1),
                AgentWeights.Default, 22, AgentInventory.Empty(), AgentSkills.Default);
            world.Step();
            Assert.That(world.Player.Inventory.Food, Is.EqualTo(1));
            Assert.That(world.GetSnapshot().Agents.Single(a => a.Id == 2).Inventory.Food, Is.EqualTo(1));
            Assert.That(world.PlayerFeedback, Does.Contain("Another agent"));
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void EatingAndRestUseSharedNeedsAndInventoryRules()
        {
            var world = CreateLocal();
            var before = world.Player.Needs;
            world.QueuePlayerCommand(PlayerCommand.Eat);
            Advance(world, 10);
            Assert.That(world.Player.Inventory.Food, Is.Zero);
            Assert.That(world.Player.Needs.Hunger, Is.LessThan(before.Hunger));
            world.QueuePlayerCommand(PlayerCommand.Rest, 9);
            Advance(world, 10);
            Assert.That(world.Player.Inventory.Fuel, Is.EqualTo(1));
            Assert.That(world.Player.Needs.Fatigue, Is.LessThan(before.Fatigue));
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void RestRecoversAtNpcRateAndMovementOrLostSiteInterruptsIt()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            var position = world.Player.Position;
            world.SetFoodSources();
            world.SetFuelSources();
            world.SetRestLocations(new RestLocationState(9, position, 4));
            world.RegisterAgent(2, position, world.Player.Needs, new AgentWeights(0.1, 2.0, 1, 0.1, 0.5),
                22, AgentInventory.Empty(), AgentSkills.Default);
            world.QueuePlayerCommand(PlayerCommand.Rest, 9);
            double start = world.Player.Needs.Fatigue;
            for (int tick = 1; tick <= 3; ++tick)
            {
                world.Step();
                var npc = world.GetSnapshot().Agents.Single(a => a.Id == 2);
                Assert.That(npc.CurrentAction, Is.EqualTo(AgentActionType.Rest));
                Assert.That(world.Player.CurrentAction, Is.EqualTo(AgentActionType.Rest));
                Assert.That(world.Player.Needs.Fatigue, Is.EqualTo(npc.Needs.Fatigue));
                Assert.That(world.Player.Needs.Fatigue,
                    Is.EqualTo(start - tick * SimulationWorld.FatigueRecoveryPerTick).Within(1e-12));
                Assert.That(world.GetLedgerSnapshot().FuelConsumed, Is.Zero);
            }
            double recovered = world.Player.Needs.Fatigue;
            world.SetPlayerMovement(new WorldPosition(0.1, 0));
            world.Step();
            Assert.That(world.PlayerActionTicksRemaining, Is.Zero);
            Assert.That(world.Player.Needs.Fatigue, Is.GreaterThan(recovered));

            world.SetPlayerMovement(default);
            world.QueuePlayerCommand(PlayerCommand.Rest, 9);
            world.Step();
            var saved = SimulationWorld.RestoreSave(world.CaptureSave());
            world.SetRestLocations(new RestLocationState(9, new WorldPosition(80, 80), 4));
            saved.SetRestLocations(new RestLocationState(9, new WorldPosition(80, 80), 4));
            recovered = world.Player.Needs.Fatigue;
            world.Step();
            saved.Step();
            Assert.That(world.PlayerActionTicksRemaining, Is.Zero);
            Assert.That(world.Player.Needs.Fatigue, Is.GreaterThan(recovered));
            Assert.That(world.CaptureSave(), Is.EqualTo(saved.CaptureSave()));
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void RestSpendsAtMostOneFuelOnCompletionAndOnlyAboveTheSharedThreshold()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            var position = world.Player.Position;
            world.SetRestLocations(new RestLocationState(9, position, 4));
            world.SetFuelSources(new FuelSourceState(9, position, 2, 2));
            world.QueuePlayerCommand(PlayerCommand.GatherFuel, 9);
            Advance(world, 10);
            int fuel = world.Player.Inventory.Fuel;
            Assert.That(fuel, Is.GreaterThan(1));
            Advance(world, 280);

            world.QueuePlayerCommand(PlayerCommand.Rest, 9);
            Advance(world, 9);
            Assert.That(world.Player.Inventory.Fuel, Is.EqualTo(fuel));
            Assert.That(world.Player.Needs.Fatigue - SimulationWorld.FatigueRecoveryPerTick, Is.GreaterThan(0.35));
            world.Step();
            Assert.That(world.Player.Inventory.Fuel, Is.EqualTo(fuel - 1));
            Assert.That(world.GetLedgerSnapshot().FuelConsumed, Is.EqualTo(1));
            Assert.That(world.PlayerActionTicksRemaining, Is.Zero);
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NpcIndependentlyAcceptsOrRefusesPlayerOffer(bool receptive)
        {
            var world = CreateLocal();
            world.SetFoodSources();
            world.SetRestLocations();
            world.RegisterAgent(2, new WorldPosition(29, 27),
                receptive ? new AgentNeeds(0.5, 0.2, 1) : new AgentNeeds(0.05, 0.9, 1),
                receptive ? new AgentWeights(1, 1, 1.35, 0.1, 0.15) : new AgentWeights(0.8, 1.4, 1, 0.1, 0.5),
                22, receptive ? new AgentInventory(0, 3) : new AgentInventory(1, 1), AgentSkills.Default);
            world.QueuePlayerCommand(PlayerCommand.ProposeFood, 2);
            world.Step();
            Assert.That(world.Player.Inventory, Is.EqualTo(new AgentInventory(1, 1)));
            world.Step();
            Assert.That(world.Player.Inventory, Is.EqualTo(receptive ? new AgentInventory(0, 2) : new AgentInventory(1, 1)));
            Assert.That(world.GetSnapshot().RecentTrades.Single().Accepted, Is.EqualTo(receptive));
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void PlayerDeclinesAndStaleAcceptanceNeverTransfersStock()
        {
            var world = CreateLocal();
            world.RegisterAgent(2, new WorldPosition(29, 27), new AgentNeeds(0.2, 0.45, 1),
                new AgentWeights(1, 1, 1.35, 0.1, 0.15), 22, new AgentInventory(3, 0), AgentSkills.Default);
            var offer = world.PublishOffer(2, ResourceKind.Food, 1, ResourceKind.Fuel, 1);
            Assert.That(world.TryCommitOffer(world.Player.Id, offer), Is.EqualTo(TradeOutcomeReason.RefusedConsentRequired));
            world.QueuePlayerCommand(PlayerCommand.Refuse, 2, offer.OfferId);
            world.Step();
            Assert.That(world.PlayerFeedback, Does.Contain("declined"));
            world.QueuePlayerCommand(PlayerCommand.Accept, 2, offer.OfferId + 100);
            world.Step();
            Assert.That(world.PlayerFeedback, Does.Contain("expired or changed"));
            Assert.That(world.Player.Inventory, Is.EqualTo(new AgentInventory(1, 1)));
            world.QueuePlayerCommand(PlayerCommand.Accept, 2, offer.OfferId);
            world.Step();
            Assert.That(world.Player.Inventory, Is.EqualTo(new AgentInventory(2, 0)));
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void OutOfRangeGatherAndInsufficientTradeStockAreRejected()
        {
            var world = CreateLocal();
            world.SetFoodSources(new FoodSourceState(9, new WorldPosition(45, 27), 1, 1));
            world.QueuePlayerCommand(PlayerCommand.GatherFood, 9);
            world.Step();
            Assert.That(world.GetSnapshot().FoodSources.Single().Quantity, Is.EqualTo(1));
            Assert.That(world.PlayerFeedback, Does.Contain("range"));
            world.RegisterAgent(2, new WorldPosition(29, 27), new AgentNeeds(0.2, 0.45, 1),
                AgentWeights.Default, 22, new AgentInventory(3, 0), AgentSkills.Default);
            var offer = world.PublishOffer(2, ResourceKind.Food, 1, ResourceKind.Fuel, 2);
            world.QueuePlayerCommand(PlayerCommand.Accept, 2, offer.OfferId);
            world.Step();
            Assert.That(world.GetSnapshot().RecentTrades.Single().Reason, Is.EqualTo(TradeOutcomeReason.RefusedInsufficientStock));
            Assert.That(world.Player.Inventory, Is.EqualTo(new AgentInventory(1, 1)));
            Assert.That(world.GetSnapshot().Agents.Single(a => a.Id == 2).Inventory, Is.EqualTo(new AgentInventory(3, 0)));
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void ResetAndReplayRestoreIdentityStocksAndExactResults()
        {
            var world = SimulationWorld.CreatePlayable();
            Replay(world);
            var first = world.GetSnapshot();
            var history = world.GetPlayerHistory();
            world.Reset();
            Assert.That(world.Tick, Is.Zero);
            Assert.That(world.Player.Id, Is.EqualTo(9));
            Assert.That(world.Player.Inventory, Is.EqualTo(new AgentInventory(1, 1)));
            Assert.That(world.GetPlayerHistory(), Is.Empty);
            Replay(world);
            var second = world.GetSnapshot();
            Assert.That(second.Agents, Is.EqualTo(first.Agents));
            Assert.That(second.FoodSources, Is.EqualTo(first.FoodSources));
            Assert.That(second.FuelSources, Is.EqualTo(first.FuelSources));
            Assert.That(second.Ledger, Is.EqualTo(first.Ledger));
            Assert.That(world.GetPlayerHistory(), Is.EqualTo(history));
            Assert.That(second.VerifyConservation(out _, out _), Is.True);
        }

        private static SimulationWorld CreateLocal()
        {
            var world = SimulationWorld.CreatePlayable(npcCount: 0);
            world.SetFoodSources(new FoodSourceState(9, world.Player.Position, 1, 1));
            world.SetRestLocations(new RestLocationState(9, world.Player.Position, 4));
            return world;
        }

        private static void Replay(SimulationWorld world)
        {
            world.SetPlayerMovement(new WorldPosition(0.4, -0.2));
            Advance(world, 7);
            world.SetPlayerMovement(default);
            world.QueuePlayerCommand(PlayerCommand.Eat);
            Advance(world, 45);
        }

        private static void Advance(SimulationWorld world, int count)
        {
            for (int i = 0; i < count; ++i)
                world.Step();
        }
    }
}

