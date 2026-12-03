using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class SocialCognitionTests
    {
        [Test]
        public void ReversedTradeCompletionLearnsBothAndRejectsReplayAcrossSave()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            Register(world, 2, 60, 60, 0.52, 0.15, 3, 3);
            Register(world, 3, 61, 60, 0.10, 0.15, 3, 3);
            var older = world.PublishOffer(2, ResourceKind.Food, 1, ResourceKind.Fuel, 1);
            var newer = world.PublishOffer(3, ResourceKind.Food, 1, ResourceKind.Fuel, 1);
            Assert.That(world.TryCommitOffer(2, newer), Is.EqualTo(TradeOutcomeReason.AcceptedAndCommitted));
            world = SimulationWorld.RestoreSave(world.CaptureSave());
            Assert.That(world.TryCommitOffer(2, newer), Is.EqualTo(TradeOutcomeReason.RefusedExpiredOrStale));
            Assert.That(world.TryCommitOffer(3, older), Is.EqualTo(TradeOutcomeReason.AcceptedAndCommitted));
            var first = world.GetRelationship(2, 3);
            var second = world.GetRelationship(3, 2);
            Assert.That(first.RecentEvidence.Select(e => e.EventId), Is.EqualTo(new[] { newer.OfferId, older.OfferId }));
            Assert.That(second.RecentEvidence.Select(e => e.EventId), Is.EqualTo(new[] { newer.OfferId, older.OfferId }));
            Assert.That(first.Affinity, Is.GreaterThan(second.Affinity));
            Assert.That(world.GetLedgerSnapshot().CompletedTrades, Is.EqualTo(2));
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void ReversedHelpCompletionAndQueuedReplyContinueExactlyAcrossSave()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            world.SetFoodSources(new FoodSourceState(8, world.Player.Position, 2, 2));
            world.SetFuelSources();
            world.SetRestLocations();
            world.QueuePlayerCommand(PlayerCommand.GatherFood, 8);
            for (int i = 0; i < 10; ++i) world.Step();
            Register(world, 2, 29, 27, 0.28, 0.12, 0, 0);
            SeedIncomingRequest(world, 2);
            var older = world.GetIncomingHelp(2);
            Assert.That(world.CommunicateHelp(HelpKind.OfferFood, 2), Is.True);
            world.Step();
            world.Step();
            Assert.That(world.Player.Inventory.Food, Is.EqualTo(1));
            var first = world.GetRelationship(2, 1).RecentEvidence.Single();
            Assert.That(first.EventId, Is.GreaterThan(older.Id));
            Assert.That(first.Outcome, Is.EqualTo(SocialExperience.Help));

            Assert.That(world.ReplyToHelp(2, older.Id, true), Is.True);
            Assert.That(world.ReplyToHelp(2, older.Id, true), Is.False);
            var restored = SimulationWorld.RestoreSave(world.CaptureSave());
            world.Step();
            restored.Step();
            Assert.That(world.Player.Inventory.Food, Is.Zero);
            Assert.That(world.GetRelationship(2, 1).RecentEvidence.Select(e => e.EventId),
                Is.EqualTo(new[] { first.EventId, older.Id }));
            Assert.That(world.GetRelationship(1, 2), Is.Null);
            Assert.That(world.CaptureSave(), Is.EqualTo(restored.CaptureSave()));
            Assert.That(restored.ReplyToHelp(2, older.Id, true), Is.True);
            restored.Step();
            Assert.That(restored.PlayerFeedback, Does.Contain("expired or changed"));
            Assert.That(restored.Player.Inventory.Food, Is.Zero);
            Assert.That(restored.GetRelationship(2, 1).RecentEvidence, Has.Count.EqualTo(2));
            Assert.That(restored.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void BusyMovingInvalidAndExpiredHelpCommandsCannotTransfer()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            world.SetFoodSources();
            world.SetFuelSources();
            world.SetRestLocations(new RestLocationState(4, world.Player.Position, 3));
            Register(world, 2, 29, 27, 0.29, 0.12, 0, 0);
            Register(world, 3, 70, 70, 0.29, 0.12, 0, 0);
            SeedIncomingRequest(world, 2);
            long id = world.GetIncomingHelp(2).Id;

            world.QueuePlayerCommand(PlayerCommand.Rest, 4);
            world.Step();
            world.ReplyToHelp(2, id, true);
            world.Step();
            Assert.That(world.PlayerFeedback, Does.Contain("current action"));
            Assert.That(world.Player.CurrentAction, Is.EqualTo(AgentActionType.Rest));
            Assert.That(world.GetIncomingHelp(2).Id, Is.EqualTo(id));

            world.SetPlayerMovement(new WorldPosition(0.1, 0));
            world.CommunicateHelp(HelpKind.OfferFood, 2);
            world.Step();
            Assert.That(world.PlayerFeedback, Does.Contain("Stop moving"));
            Assert.That(world.PlayerActionTicksRemaining, Is.Zero);
            world.SetPlayerMovement(default);
            world.CommunicateHelp(HelpKind.OfferFood, 3);
            world.Step();
            Assert.That(world.PlayerFeedback, Does.Contain("check range"));
            world.ReplyToHelp(2, id + 10, true);
            world.Step();
            Assert.That(world.PlayerFeedback, Does.Contain("expired or changed"));

            while (world.Tick < 23) world.Step();
            world.ReplyToHelp(2, id, true);
            world.Step();
            Assert.That(world.PlayerFeedback, Does.Contain("expired or changed"));
            Assert.That(world.Player.Inventory.Food, Is.EqualTo(1));
            Assert.That(world.GetRelationship(2, 1), Is.Null);
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void PlayerRefusalIsLocalAndConsumesThePendingHelpOnlyOnce()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            Register(world, 2, 29, 27, 0.28, 0.12, 0, 0);
            SeedIncomingRequest(world, 2);
            long id = world.GetIncomingHelp(2).Id;
            Assert.That(world.ReplyToHelp(2, id, false), Is.True);
            Assert.That(world.GetIncomingHelp(2).Id, Is.EqualTo(id));
            world.Step();
            Assert.That(world.GetIncomingHelp(2).Id, Is.Zero);
            Assert.That(world.GetRelationship(2, 1).RecentEvidence.Single().Outcome,
                Is.EqualTo(SocialExperience.Declined));
            Assert.That(world.GetRelationship(1, 2), Is.Null);
            world.ReplyToHelp(2, id, false);
            world.Step();
            Assert.That(world.GetRelationship(2, 1).RecentEvidence, Has.Count.EqualTo(1));
            Assert.That(world.Player.Inventory.Food, Is.EqualTo(1));
        }

        [Test]
        public void DensePerceptionSelectsNearestPeersByDistanceAndThenStableId()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            for (int id = 2; id <= 15; ++id)
                Register(world, id, 10, 16 + id % 8, 0.1, 0.1, 0, 0);
            Register(world, 42, 29, 27, 0.1, 0.1, 0, 0);
            Register(world, 41, 28, 28, 0.1, 0.1, 0, 0);
            Register(world, 16, 55, 27, 0.1, 0.1, 0, 0);
            var agents = world.GetSnapshot().Agents.ToArray();
            var grid = new LocalSpatialGrid();
            grid.Rebuild(agents, world.WorldWidth, world.WorldHeight, PerceptionSystem.DefaultPerceptionRadius);
            var peers = new List<PeerObservation>(AgentObservationBuffer.MaxObservedPeers);
            grid.QueryNearestPeers(0, world.Player.Position, 22, agents, peers, AgentObservationBuffer.MaxObservedPeers);
            Assert.That(peers, Has.Count.EqualTo(12));
            Assert.That(peers.Take(2).Select(peer => peer.PeerId), Is.EqualTo(new[] { 41, 42 }));
            Assert.That(peers.Select(peer => peer.PeerId), Has.No.Member(16));
            world.Step();
            Assert.That(world.GetAgentMemory(world.HumanPlayerId).Where(entry => entry.Kind == WorldEntityKind.Peer)
                .Select(entry => entry.EntityId), Is.EqualTo(new[] { 41, 42 }));
        }

        [Test]
        public void AddressedPlayerOfferIsVisibleToItsRecipientAndPrivateBeforeMemoryUpdates()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            world.SetFoodSources();
            world.SetFuelSources();
            world.SetRestLocations();
            Register(world, 2, 29, 27, 0.10, 0.12, 0, 0);
            Register(world, 3, 27, 27, 0.10, 0.12, 0, 0);
            world.QueuePlayerCommand(PlayerCommand.ProposeFood, 2);
            world.Step();
            var id = world.Player.ActiveOffer.OfferId;
            Assert.That(id, Is.Positive);
            world.Step();
            MemoryEntry Belief(int owner) => world.GetAgentMemory(owner).Single(e =>
                e.Kind == WorldEntityKind.Peer && e.EntityId == world.HumanPlayerId);
            Assert.That(Belief(2).LastKnownValue, Is.EqualTo(id));
            Assert.That(Belief(3).LastKnownValue, Is.Zero);
        }

        [Test]
        public void R9NpcPaceVariesByAgentAndActionAtTenTicksPerSecond()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            world.SetFoodSources();
            world.SetFuelSources();
            world.SetRestLocations();
            world.RegisterAgent(2, new WorldPosition(60, 60), AgentNeeds.Default,
                new AgentWeights(1, 1, 1, 0.5, 0.5), 22, AgentInventory.Empty(), AgentSkills.Default);
            world.RegisterAgent(3, new WorldPosition(65, 60), AgentNeeds.Default,
                new AgentWeights(1, 1, 1, 0.9, 0.5), 22, AgentInventory.Empty(), AgentSkills.Default);
            world.SetPlayerMovement(new WorldPosition(0.65, 0));
            var before = world.GetSnapshot();
            world.Step();
            var walking = world.GetSnapshot();

            Assert.That(world.TicksPerSecond, Is.EqualTo(10));
            Assert.That(walking.Agents[1].CurrentAction, Is.EqualTo(AgentActionType.Explore));
            Assert.That(walking.Agents[2].CurrentAction, Is.EqualTo(AgentActionType.Explore));
            Assert.That(Speed(before.Agents[0], walking.Agents[0]), Is.EqualTo(6.5).Within(1e-8));
            Assert.That(Speed(before.Agents[1], walking.Agents[1]), Is.EqualTo(2.25).Within(1e-8));
            Assert.That(Speed(before.Agents[2], walking.Agents[2]), Is.EqualTo(2.52).Within(1e-8));

            world.AddOrMoveDanger(1, new WorldPosition(60, 60), 16, 1);
            world.Step();
            var fleeing = world.GetSnapshot();
            Assert.That(fleeing.Agents[1].CurrentAction, Is.EqualTo(AgentActionType.Flee));
            Assert.That(Speed(walking.Agents[1], fleeing.Agents[1]), Is.EqualTo(4.125).Within(1e-8));

            double Speed(AgentState from, AgentState to)
            {
                double x = to.Position.X - from.Position.X;
                double y = to.Position.Y - from.Position.Y;
                return System.Math.Sqrt(x * x + y * y) * world.TicksPerSecond;
            }
        }

        [Test]
        public void LearnedHistoryChangesAutonomousChoiceWithMatchedStateAndOffers()
        {
            var learned = SimulationWorld.CreateSocial(npcCount: 0);
            Register(learned, 2, 60, 60, 0.48, 0.15, 1, 3);
            Register(learned, 3, 58, 60, 0.10, 0.65, 3, 1);
            Register(learned, 4, 62, 60, 0.10, 0.30, 2, 2);
            Assert.That(learned.GetRelationship(2, 4), Is.Null);
            var training = learned.PublishOffer(4, ResourceKind.Fuel, 1, ResourceKind.Food, 1);
            Assert.That(learned.TryCommitOffer(2, training), Is.EqualTo(TradeOutcomeReason.AcceptedAndCommitted));
            var opinion = learned.GetRelationship(2, 4);
            Assert.That(opinion.Trust, Is.EqualTo(1));
            Assert.That(opinion.Affinity, Is.Not.EqualTo(learned.GetRelationship(4, 2).Affinity));

            var fixture = SimulationWorld.CreatePlayable(npcCount: 0);
            Register(fixture, 2, 60, 60, 0.48, 0.15, 0, 4);
            var self = fixture.GetSnapshot().Agents.Single(a => a.Id == 2);
            var peers = new[]
            {
                new PeerObservation(3, new WorldPosition(58, 60), new TradeOffer(2, 3, ResourceKind.Food, 1, ResourceKind.Fuel, 1, 0, 20)),
                new PeerObservation(4, new WorldPosition(62, 60), new TradeOffer(3, 4, ResourceKind.Food, 1, ResourceKind.Fuel, 1, 0, 20))
            };
            var policy = new UtilityCognitionPolicy(enableResourceCirculation: true);
            AgentIntent Decide(IReadOnlyDictionary<int, SocialRelationship> ties) => policy.Decide(self,
                new AgentPerceptionView(System.Array.Empty<FoodSourceState>(), System.Array.Empty<FuelSourceState>(),
                    System.Array.Empty<RestLocationState>(), System.Array.Empty<DangerSourceState>(), peers, ties),
                System.Array.Empty<MemoryEntry>(), new WorldBounds(100, 100), 42, 1, false, default);

            var neutral = Decide(null);
            var influenced = Decide(new Dictionary<int, SocialRelationship> { [4] = opinion });
            Assert.That(neutral.Action, Is.EqualTo(AgentActionType.Trade));
            Assert.That(influenced.Action, Is.EqualTo(AgentActionType.Trade));
            Assert.That(neutral.TargetEntityId, Is.EqualTo(3));
            Assert.That(influenced.TargetEntityId, Is.EqualTo(4));
            TestContext.WriteLine($"Seed 42, one prior exchange at tick 0. Identical tick-1 offers: neutral -> {neutral.TargetEntityId}, learned -> {influenced.TargetEntityId}.");
        }

        [TestCase(0.12, true)]
        [TestCase(0.44, false)]
        public void RequestRespectsNpcNeedsAndTransfersExactlyOneFood(double hunger, bool expected)
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            Register(world, 2, 29, 27, hunger, 0.12, 4, 0);
            world.SetFoodSources();
            world.SetRestLocations();
            int playerBefore = world.Player.Inventory.Food;
            Assert.That(world.CommunicateHelp(HelpKind.RequestFood, 2), Is.True);
            Assert.That(world.CommunicateHelp(HelpKind.RequestFood, 2), Is.False);
            Assert.That(world.GetRelationship(2, 1), Is.Null);
            Assert.That(world.SocialFeedback, Is.Empty);
            var saved = world.CaptureSave();
            var restored = SimulationWorld.RestoreSave(saved);
            world.Step();
            restored.Step();
            Assert.That(world.Player.Inventory.Food, Is.EqualTo(playerBefore));
            Assert.That(world.GetRelationship(2, 1), Is.Null);
            world.Step();
            restored.Step();
            Assert.That(restored.CaptureSave(), Is.EqualTo(world.CaptureSave()));
            Assert.That(world.Player.Inventory.Food, Is.EqualTo(playerBefore + (expected ? 1 : 0)));
            var relationship = world.GetRelationship(2, 1);
            Assert.That(relationship.RecentEvidence.Single().Outcome, Is.EqualTo(expected ? SocialExperience.Help : SocialExperience.Declined));
            Assert.That(relationship.Trust, Is.EqualTo(expected ? 2 : 0));
            Assert.That(world.GetRelationship(1, 2), Is.Null);
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
            TestContext.WriteLine($"Tick {world.Tick}, hunger {hunger:F2}: {world.SocialFeedback} Traveler food {playerBefore} -> {world.Player.Inventory.Food}.");
        }

        [Test]
        public void AcquaintedHungryNpcAsksForHelpWhileNeutralControlDoesNot()
        {
            SimulationWorld Trial(bool influence)
            {
                var world = SimulationWorld.CreateSocial(npcCount: 0, influence: influence);
                world.SetFoodSources();
                world.SetFuelSources();
                world.SetRestLocations();
                Register(world, 2, 60, 60, 0.62, 0.12, 1, 1);
                Register(world, 3, 61, 60, 0.10, 0.12, 3, 1);
                var training = world.PublishOffer(3, ResourceKind.Fuel, 1, ResourceKind.Food, 1);
                Assert.That(world.TryCommitOffer(2, training), Is.EqualTo(TradeOutcomeReason.AcceptedAndCommitted));
                return world;
            }
            var neutral = Trial(false);
            var learned = Trial(true);
            Assert.That(learned.GetSnapshot().Agents, Is.EqualTo(neutral.GetSnapshot().Agents));
            for (int i = 0; i < 2; ++i)
            {
                learned.Step();
                neutral.Step();
            }
            int FoodAt(SimulationWorld world, int id) => world.GetSnapshot().Agents.Single(a => a.Id == id).Inventory.Food;
            Assert.That(FoodAt(neutral, 2), Is.Zero);
            Assert.That(FoodAt(learned, 2), Is.EqualTo(1));
            Assert.That(FoodAt(neutral, 3) - FoodAt(learned, 3), Is.EqualTo(1));
            Assert.That(learned.GetRelationship(2, 3).RecentEvidence.Last().Outcome, Is.EqualTo(SocialExperience.Help));
            Assert.That(learned.GetSnapshot().VerifyConservation(out _, out _), Is.True);
            TestContext.WriteLine("Seed 42, ticks 0–2. Learned NPC 2 asked NPC 3, who gave 1 food. Neutral influence control made no request.");
        }

        [Test]
        public void UrgentDangerInterruptsHelpWithoutTransferOrBetrayalEvidence()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            Register(world, 2, 29, 27, 0.10, 0.08, 4, 0);
            world.AddOrMoveDanger(1, new WorldPosition(29, 27), 16, 0.95);
            Assert.That(world.CommunicateHelp(HelpKind.RequestFood, 2), Is.True);
            world.Step();
            world.Step();
            Assert.That(world.GetSnapshot().Agents.Single(a => a.Id == 2).CurrentAction, Is.EqualTo(AgentActionType.Flee));
            Assert.That(world.Player.Inventory.Food, Is.EqualTo(1));
            Assert.That(world.GetRelationship(2, 1), Is.Null);
            Assert.That(world.SocialFeedback, Does.Contain("Danger interrupted"));
        }

        [Test]
        public void GiftKnowledgeIsLocalAndSurvivesDepartureAndRestore()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            Register(world, 2, 29, 27, 0.28, 0.12, 0, 0);
            Register(world, 3, 30, 27, 0.28, 0.12, 0, 0);
            world.SetFoodSources();
            Assert.That(world.CommunicateHelp(HelpKind.OfferFood, 2), Is.True);
            world.Step();
            Assert.That(world.Player.Inventory.Food, Is.EqualTo(1));
            world.Step();
            Assert.That(world.Player.Inventory.Food, Is.Zero);
            Assert.That(world.GetSnapshot().Agents.Single(a => a.Id == 2).Inventory.Food, Is.EqualTo(1));
            Assert.That(world.GetRelationship(3, 1), Is.Null);
            var tie = world.GetRelationship(2, 1);
            Assert.That(world.TryDepart(out _), Is.True);
            var restored = SimulationWorld.RestoreSave(world.CaptureSave());
            for (int i = 0; i < 50; ++i)
            {
                world.Step();
                restored.Step();
                Assert.That(restored.CaptureSave(), Is.EqualTo(world.CaptureSave()));
            }
            Assert.That(restored.GetRelationship(2, 1).Trust, Is.EqualTo(tie.Trust));
            Assert.That(restored.TryReturn(out _), Is.True);
            Assert.That(restored.Player.Id, Is.EqualTo(1));
            Assert.That(restored.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void EvidenceIsBoundedSnapshotsStayStableAndRepeatedFailureIsDeduplicated()
        {
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            Register(world, 2, 60, 60, 0.1, 0.1, 6, 0);
            Register(world, 3, 61, 60, 0.1, 0.1, 0, 6);
            var first = world.PublishOffer(2, ResourceKind.Food, 1, ResourceKind.Fuel, 1);
            Assert.That(world.TryCommitOffer(3, first), Is.EqualTo(TradeOutcomeReason.AcceptedAndCommitted));
            var old = world.GetRelationship(2, 3);
            for (int i = 0; i < 10; ++i)
            {
                int sender = i % 2 == 0 ? 3 : 2;
                var offer = world.PublishOffer(sender, ResourceKind.Food, 1, ResourceKind.Fuel, 1);
                Assert.That(world.TryCommitOffer(5 - sender, offer), Is.EqualTo(TradeOutcomeReason.AcceptedAndCommitted));
            }
            Assert.That(old.RecentEvidence, Has.Count.EqualTo(1));
            Assert.That(world.GetRelationship(2, 3).RecentEvidence, Has.Count.EqualTo(6));
            var failure = world.PublishOffer(2, ResourceKind.Food, 7, ResourceKind.Fuel, 1);
            world.TryCommitOffer(3, failure);
            world = SimulationWorld.RestoreSave(world.CaptureSave());
            world.TryCommitOffer(3, failure);
            Assert.That(world.GetRelationship(2, 3).Misses, Is.EqualTo(1));
            Assert.That(world.GetRelationship(2, 3).RecentEvidence.Count(e => e.Outcome == SocialExperience.Unfulfilled), Is.EqualTo(1));
        }

        [Test]
        public void VersionThreeImportsQueuedReplyAndLiveRefusalWithoutInventingEvidence()
        {
            // Gzip of a slot emitted by the audited 5704c6b codec, with a live trade failure
            // and a queued reply to an NPC request. The old bytes stay available for replay.
            const string fixture = "H4sIAAAAAAACCgsJMrNgZmBgOMXKwHBs2pI7t79EB0ocfnd1ltTilSI793X7LFymz/IldZLDjQgPLQZUwAjFIMCMxGZgsHGA0NYOZ8+AwB37WTNB4KY9RPwDThqmDqYPYZuZAwM9AMxTXHARdEeSBgRAOolRyARn2cJDDxIaJ+13yLW+DtyxDy2UXuIIvZ1Q/gP6hx4MYAs9RiSPwkKZCSXZMDDIkRt6zHCW3fAMPZqmPWyZAJ3NhJTLUaKOGY9mciwkR56wBYxoJjEyovkN3QoJJA0geV0ktUxkepuRiHBmhmImGpoPAMbwpqn2BQAA";
            using var zip = new GZipStream(new MemoryStream(Convert.FromBase64String(fixture)),
                CompressionMode.Decompress);
            using var bytes = new MemoryStream();
            zip.CopyTo(bytes);
            byte[] original = bytes.ToArray();
            Assert.That(original[4], Is.EqualTo(3));
            var world = SimulationWorld.RestoreSave(original);
            var restored = SimulationWorld.RestoreSave(world.CaptureSave());
            Assert.That(restored.CaptureSave()[4], Is.EqualTo(4));
            var failed = world.GetSnapshot().Agents.Single(a => a.Id == 2).ActiveOffer;
            foreach (var run in new[] { world, restored })
            {
                Assert.That(run.TryCommitOffer(3, failed), Is.EqualTo(TradeOutcomeReason.RefusedInsufficientStock));
                Assert.That(run.GetRelationship(2, 3).RecentEvidence, Has.Count.EqualTo(1));
                Assert.That(run.Player.Inventory.Food, Is.EqualTo(1));
                run.Step();
                Assert.That(run.Player.Inventory.Food, Is.Zero);
                Assert.That(run.GetSnapshot().VerifyConservation(out _, out _), Is.True);
            }
            Assert.That(world.CaptureSave(), Is.EqualTo(restored.CaptureSave()));
            Assert.That(bytes.ToArray(), Is.EqualTo(original));
        }

        private static void SeedIncomingRequest(SimulationWorld world, int sender)
        {
            // Fix the initial pending offer so resolution tests do not depend on stochastic
            // exploration or on when the NPC independently decides to ask.
            typeof(SimulationWorld).GetMethod("Communicate", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(world, new object[] { sender, world.HumanPlayerId, HelpKind.RequestFood, world.Tick });
        }

        [Test]
        public void WorldVersionOneLoadsExactlyAndCanBeUpgradedWithNeutralRelationships()
        {
            var original = SimulationWorld.CreatePlayable(seed: -17);
            original.Step();
            byte[] v1 = original.CaptureSave();
            Assert.That(v1[4], Is.EqualTo(1));
            var migrated = SimulationWorld.RestoreSave(v1);
            Assert.That(migrated.CaptureSave(), Is.EqualTo(v1));
            migrated.EnableSocialForLegacySave();
            Assert.That(migrated.DirectedRelationshipCount, Is.Zero);
            Assert.That(migrated.GetSnapshot().Agents, Is.EqualTo(original.GetSnapshot().Agents));
            byte[] social = migrated.CaptureSave();
            Assert.That(social[4], Is.EqualTo(4));
            Assert.That(SimulationWorld.RestoreSave(social).CaptureSave(), Is.EqualTo(social));
            social[4] = 2;
            Assert.Throws<InvalidDataException>(() => SimulationWorld.RestoreSave(social));
        }

        private static void Register(SimulationWorld world, int id, double x, double y, double hunger,
            double fatigue, int food, int fuel) =>
            world.RegisterAgent(id, new WorldPosition(x, y), new AgentNeeds(hunger, fatigue, 1),
                new AgentWeights(0.8, 1, 1, 0.1, 0.5), 22, new AgentInventory(food, fuel), AgentSkills.Default);
    }
}
