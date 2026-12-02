using System;
using System.IO;
using System.Linq;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class PersistentWorldTests
    {
        [TestCase(42, false)]
        [TestCase(-17, false)]
        [TestCase(415, true)]
        [TestCase(42, true)]
        public void RestoredHostMatchesEachUninterruptedTick(int seed, bool absent)
        {
            var world = SimulationWorld.CreatePlayable(seed);
            world.AddOrMoveDanger(12, new WorldPosition(50, 50));
            Advance(world, 30);
            var site = world.GetSnapshot().FoodSources[0];
            world.DepleteSource(ResourceKind.Food, site.Id);
            world.PublishOffer(1, ResourceKind.Food, 1, ResourceKind.Fuel, 1, lifetimeTicks: 8);
            Advance(world, 2);
            Assert.That(world.GetSnapshot().Agents.Any(a => a.MemoryCount > 0), Is.True);
            if (absent)
                Assert.That(world.TryDepart(out _), Is.True);
            else
                Assert.That(world.QueuePlayerCommand(PlayerCommand.Eat), Is.True);

            var save = world.CaptureSave();
            var restored = SimulationWorld.RestoreSave(save);
            Assert.That(restored.CaptureSave(), Is.EqualTo(save));
            Assert.That(restored.IsTravelerPresent, Is.EqualTo(!absent));

            for (int i = 0; i < 65; ++i)
            {
                if (i == 25 && absent)
                {
                    Assert.That(world.TryReturn(out _), Is.True);
                    Assert.That(restored.TryReturn(out _), Is.True);
                }
                world.Step();
                restored.Step();
                Assert.That(restored.CaptureSave(), Is.EqualTo(world.CaptureSave()), $"Tick {world.Tick}");
                Assert.That(restored.GetSnapshot().VerifyConservation(out _, out _), Is.True);
            }
            TestContext.WriteLine($"Seed {seed}, absent at save {absent}: restored tick 32 matched through tick {restored.Tick}.");
        }

        [Test]
        public void DepartureFreezesPersonalStateAndLetsWorldEvolve()
        {
            var world = SimulationWorld.CreatePlayable();
            Advance(world, 20);
            world.SetPlayerMovement(new WorldPosition(0.2, 0));
            Assert.That(world.TryDepart(out _), Is.False);
            world.SetPlayerMovement(default);
            world.QueuePlayerCommand(PlayerCommand.Eat);
            Assert.That(world.TryDepart(out _), Is.False);
            world.QueuePlayerCommand(PlayerCommand.Cancel);
            world.Step();

            var before = world.GetSnapshot();
            var player = world.Player;
            Assert.That(world.TryDepart(out _), Is.True);
            var frozen = world.Player;
            Assert.That(world.TryDepart(out _), Is.False);
            Assert.That(world.QueuePlayerCommand(PlayerCommand.Eat), Is.False);
            Assert.That(world.GetNearbyOffer(1).IsValid, Is.False);
            Assert.That(world.GetSnapshot().Agents.Select(a => a.Id), Has.None.EqualTo(player.Id));
            Advance(world, 100);
            var evolved = world.GetSnapshot();
            Assert.That(world.Player, Is.EqualTo(frozen));
            Assert.That(evolved.AbsentTraveler.Value.Inventory, Is.EqualTo(player.Inventory));
            Assert.That(evolved.VerifyConservation(out _, out _), Is.True);
            Assert.That(evolved.Agents.Select(a => a.Position), Is.Not.EqualTo(before.Agents.Take(8).Select(a => a.Position)));
            Assert.That(evolved.Ledger, Is.Not.EqualTo(before.Ledger));
            Assert.That(world.TryReturn(out _), Is.True);
            Assert.That(world.TryReturn(out _), Is.False);
            Assert.That(world.Player, Is.EqualTo(frozen));
            Assert.That(world.GetSnapshot().Agents.Count(a => a.Id == player.Id), Is.EqualTo(1));
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
            TestContext.WriteLine(FormattableString.Invariant(
                $"Tick {before.Tick} to {evolved.Tick}, traveler {frozen.Id}: ({frozen.Position.X}, {frozen.Position.Y}), food {frozen.Inventory.Food}, fuel {frozen.Inventory.Fuel}, hunger {frozen.Needs.Hunger:R}, fatigue {frozen.Needs.Fatigue:R}."));
            TestContext.WriteLine($"Harvested food {before.Ledger.FoodHarvested} -> {evolved.Ledger.FoodHarvested}, " +
                $"trades {before.Ledger.CompletedTrades} -> {evolved.Ledger.CompletedTrades}.");
        }

        [Test]
        public void DepartureDoesNotRewritePeerMemoryAndRemovesLiveTarget()
        {
            var world = SimulationWorld.CreatePlayable(npcCount: 0);
            int traveler = world.Player.Id;
            world.RegisterAgent(2, world.Player.Position, new AgentNeeds(0.2, 0.2, 1),
                AgentWeights.Default, 22, AgentInventory.Empty(), AgentSkills.Default);
            world.Step();
            var memory = world.GetAgentMemory(2).ToArray();
            Assert.That(memory.Any(m => m.Kind == WorldEntityKind.Peer && m.EntityId == traveler), Is.True);
            Assert.That(world.TryDepart(out _), Is.True);
            Assert.That(world.GetAgentMemory(2), Is.EqualTo(memory));
            world.Step();
            Assert.That(world.GetAgentMemory(2).Any(m => m.Kind == WorldEntityKind.Peer && m.EntityId == traveler), Is.False);
        }

        [Test]
        public void InProgressActionAndQueuedCancelSurviveLoadAndReset()
        {
            var world = SimulationWorld.CreatePlayable();
            world.QueuePlayerCommand(PlayerCommand.Eat);
            Advance(world, 4);
            Assert.That(world.PlayerActionTicksRemaining, Is.EqualTo(6));
            var restored = SimulationWorld.RestoreSave(world.CaptureSave());
            Advance(restored, 6);
            Assert.That(restored.Player.Inventory.Food, Is.Zero);
            world.QueuePlayerCommand(PlayerCommand.Cancel);
            restored = SimulationWorld.RestoreSave(world.CaptureSave());
            Advance(restored, 6);
            Assert.That(restored.Player.Inventory.Food, Is.EqualTo(1));
            Assert.That(restored.TryDepart(out _), Is.True);
            restored.Reset();
            Assert.That(restored.CaptureSave(), Is.EqualTo(SimulationWorld.CreatePlayable().CaptureSave()));
        }

        [Test]
        public void TruncationVersionAndMutationAreRejected()
        {
            var world = SimulationWorld.CreatePlayable();
            var save = world.CaptureSave();
            Assert.Throws<InvalidDataException>(() => SimulationWorld.RestoreSave(save.Take(save.Length - 1).ToArray()));
            var version = (byte[])save.Clone();
            version[4] = 2;
            Assert.That(Assert.Throws<InvalidDataException>(() => SimulationWorld.RestoreSave(version)).Message,
                Does.Contain("version"));
            var mutation = (byte[])save.Clone();
            mutation[mutation.Length - 1] ^= 1;
            Assert.Throws<InvalidDataException>(() => SimulationWorld.RestoreSave(mutation));
            Assert.That(world.CaptureSave(), Is.EqualTo(save));
        }

        private static void Advance(SimulationWorld world, int ticks)
        {
            for (int i = 0; i < ticks; ++i)
                world.Step();
        }
    }
}
