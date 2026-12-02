using System.Collections.Generic;
using System.Linq;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class SimulationPerformanceRegressionTests
    {
        [Test]
        public void PublishedAgentsAndMemoriesSurviveBufferReuseRegistrationAndReset()
        {
            var world = SimulationWorld.CreateRenewable();
            var runtime = new SimulationRuntime(world);
            world.Step();

            var historical = world.GetSnapshot();
            var agents = historical.Agents.ToArray();
            int inspected = historical.Agents.First(agent => agent.MemoryCount > 0).Id;
            var memory = historical.GetAgentMemory(inspected).ToArray();
            var presentation = runtime.GetPresentationSnapshot(inspected);
            Assert.That(presentation.Agents, Is.EqualTo(agents));
            Assert.That(presentation.GetAgentMemory(inspected), Is.EqualTo(memory));
            Assert.That(presentation.GetAgentMemory(0), Is.Empty);

            world.RegisterAgent(900, new WorldPosition(51, 49));
            for (int step = 0; step < 7; step++)
                world.Step();
            Assert.That(world.GetSnapshot().Agents.Last().Id, Is.EqualTo(900));
            world.Reset();
            for (int step = 0; step < 5; step++)
                world.Step();

            Assert.That(historical.Tick, Is.EqualTo(1));
            Assert.That(historical.Agents, Is.EqualTo(agents));
            Assert.That(historical.GetAgentMemory(inspected), Is.EqualTo(memory));
            Assert.That(presentation.Agents, Is.EqualTo(agents));
            Assert.That(presentation.GetAgentMemory(inspected), Is.EqualTo(memory));
            Assert.That(world.GetSnapshot().Agents.Count, Is.EqualTo(agents.Length));
        }

        [Test]
        public void GridPreservesCellTraversalReverseRegistrationAndCandidateLimit()
        {
            var grid = new LocalSpatialGrid();
            var agents = new[]
            {
                CreateAgent(80, 9, 5),
                CreateAgent(9, 11, 5),
                CreateAgent(4, 8, 5),
                CreateAgent(70, 12, 5),
                CreateAgent(2, 1, 7),
                CreateAgent(21, 2, 5)
            };
            grid.Rebuild(agents, 30, 30, 10);
            var peers = new List<PeerObservation>();
            grid.QueryPeers(0, agents[0].Position, 8, agents, peers, 3);
            Assert.That(peers.ConvertAll(peer => peer.PeerId), Is.EqualTo(new[] { 21, 4, 70 }));

            agents[5] = CreateAgent(21, 1, 9);
            peers.Clear();
            grid.QueryPeers(0, agents[0].Position, 8, agents, peers, 8);
            Assert.That(peers.ConvertAll(peer => peer.PeerId), Is.EqualTo(new[] { 4, 70, 9 }));

            agents = agents.Take(2).ToArray();
            grid.Rebuild(agents, 30, 30, 10);
            peers.Clear();
            grid.QueryPeers(0, agents[0].Position, 8, agents, peers, 8);
            Assert.That(peers.ConvertAll(peer => peer.PeerId), Is.EqualTo(new[] { 9 }));
        }
        private static AgentState CreateAgent(int id, double x, double y)
        {
            var world = new SimulationWorld(population: 0);
            world.RegisterAgent(id, new WorldPosition(x, y));
            return world.GetSnapshot().Agents[0];
        }
    }
}