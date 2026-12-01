using System;
using System.Collections.Generic;
using System.Linq;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class SimulationWorldTests
    {
        [Test]
        public void InitializationCreatesEightStableIdentitiesAtBoundedPositions()
        {
            var world = new SimulationWorld(seed: 42);
            var initial = world.GetSnapshot();
            var ids = initial.Agents.Select(agent => agent.Id).ToArray();

            Assert.That(initial.Tick, Is.Zero);
            Assert.That(ids, Is.EqualTo(Enumerable.Range(1, 8)));
            foreach (var agent in initial.Agents)
            {
                Assert.That(agent.Position.X, Is.InRange(0d, 100d));
                Assert.That(agent.Position.Y, Is.InRange(0d, 100d));
            }

            world.Step();

            Assert.That(world.GetSnapshot().Agents.Select(agent => agent.Id), Is.EqualTo(ids));
            Assert.That(world.ElapsedSeconds, Is.EqualTo(0.1d));
        }

        [Test]
        public void DuplicateRegistrationDoesNotReplaceTheOriginalAgent()
        {
            var world = new SimulationWorld();
            var original = new WorldPosition(12.5, 87.25);
            world.RegisterAgent(9, original);

            Assert.Throws<ArgumentException>(() => world.RegisterAgent(9, new WorldPosition(1, 2)));
            Assert.Throws<ArgumentException>(() => world.RegisterAgent(1, original));

            var agents = world.GetSnapshot().Agents;
            Assert.That(agents, Has.Count.EqualTo(9));
            Assert.That(agents.Single(agent => agent.Id == 9).Position, Is.EqualTo(original));
        }

        [Test]
        public void AReplaceablePolicyMovesOnlyTheSelectedAgentAtTheRequestedTick()
        {
            var world = new SimulationWorld(seed: 42, policy: new MoveAgentTwoAtTickTwo());
            var before = world.GetSnapshot();
            var start = before.Agents[1].Position;

            world.Step();
            Assert.That(world.GetSnapshot().Agents, Is.EqualTo(before.Agents));

            world.Step();

            var current = world.GetSnapshot();
            Assert.That(current.Tick, Is.EqualTo(2));
            Assert.That(current.Agents[1].Position, Is.EqualTo(new WorldPosition(start.X, start.Y + 0.5)));
            Assert.That(current.Agents.Where(agent => agent.Id != 2),
                Is.EqualTo(before.Agents.Where(agent => agent.Id != 2)));
            Assert.That(before.Agents[1].Position, Is.EqualTo(start));
        }

        [Test]
        public void SnapshotCannotMutateTheRosterAndSurvivesLaterChanges()
        {
            var world = new SimulationWorld();
            var snapshot = world.GetSnapshot();
            var original = snapshot.Agents[0];
            var list = (IList<AgentState>)snapshot.Agents;

            Assert.Throws<NotSupportedException>(() => list[0] = default);
            world.RegisterAgent(9, new WorldPosition(5, 5));
            world.Step();

            Assert.That(snapshot.Tick, Is.Zero);
            Assert.That(snapshot.Agents, Has.Count.EqualTo(8));
            Assert.That(snapshot.Agents[0], Is.EqualTo(original));
            Assert.That(world.GetSnapshot().Agents, Has.Count.EqualTo(9));
        }

        [Test]
        public void SameSeedAndRegistrationReplayEveryTickExactly()
        {
            var first = new SimulationWorld(seed: -17);
            var second = new SimulationWorld(seed: -17);
            var different = new SimulationWorld(seed: -18);

            Assert.That(first.GetSnapshot().Agents, Is.EqualTo(second.GetSnapshot().Agents));
            Assert.That(first.GetSnapshot().Agents, Is.Not.EqualTo(different.GetSnapshot().Agents));

            var extraPosition = new WorldPosition(11.75, 2.125);
            first.RegisterAgent(9, extraPosition);
            second.RegisterAgent(9, extraPosition);

            for (int step = 1; step <= 12; step++)
            {
                first.Step();
                second.Step();

                Assert.That(first.Tick, Is.EqualTo(step));
                Assert.That(second.Tick, Is.EqualTo(first.Tick));
                Assert.That(second.GetSnapshot().Agents, Is.EqualTo(first.GetSnapshot().Agents));
            }

            var extra = first.GetSnapshot().Agents.Single(agent => agent.Id == 9);
            Assert.That(extra.Position, Is.EqualTo(new WorldPosition(14.75, 2.125)));
        }

        [Test]
        public void ResetRestoresConstructorStateAndReplaysTheSameInputs()
        {
            var world = new SimulationWorld(seed: 202, ticksPerSecond: 20);
            var initial = world.GetSnapshot();
            var position = new WorldPosition(70.5, 50);
            world.RegisterAgent(90, position);
            world.Step();
            world.Step();
            var beforeReset = world.GetSnapshot();

            world.Reset();

            Assert.That(world.Tick, Is.Zero);
            Assert.That(world.ElapsedSeconds, Is.Zero);
            Assert.That(world.TicksPerSecond, Is.EqualTo(20));
            Assert.That(world.GetSnapshot().Seed, Is.EqualTo(initial.Seed));
            Assert.That(world.GetSnapshot().Agents, Is.EqualTo(initial.Agents));

            world.RegisterAgent(90, position);
            world.Step();
            world.Step();
            Assert.That(world.GetSnapshot().Agents, Is.EqualTo(beforeReset.Agents));
        }

        [Test]
        public void DecisionsAreClampedToTheWorldAndInvalidRegistrationsAreRejected()
        {
            var world = new SimulationWorld(policy: new OutsideBoundsPolicy());
            Assert.Throws<ArgumentOutOfRangeException>(() => world.RegisterAgent(9, new WorldPosition(-1, 50)));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.RegisterAgent(9, new WorldPosition(50, 101)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WorldPosition(double.NaN, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WorldPosition(0, double.PositiveInfinity));
            world.RegisterAgent(9, new WorldPosition(0, 100));

            world.Step();

            Assert.That(world.GetSnapshot().Agents, Has.Count.EqualTo(9));
            foreach (var agent in world.GetSnapshot().Agents)
                Assert.That(agent.Position, Is.EqualTo(new WorldPosition(100, 0)));
        }

        [Test]
        public void AFailedDecisionLeavesTheWholeTickUnpublished()
        {
            var world = new SimulationWorld(policy: new FailsOnSecondAgent());
            var initial = world.GetSnapshot();

            Assert.Throws<InvalidOperationException>(() => world.Step());

            Assert.That(world.Tick, Is.Zero);
            Assert.That(world.GetSnapshot().Agents, Is.EqualTo(initial.Agents));
        }

        private sealed class MoveAgentTwoAtTickTwo : IAgentDecisionPolicy
        {
            public WorldPosition Decide(AgentState agent, long nextTick)
            {
                if (agent.Id == 2 && nextTick == 2)
                    return new WorldPosition(agent.Position.X, agent.Position.Y + 0.5);

                return agent.Position;
            }
        }

        private sealed class OutsideBoundsPolicy : IAgentDecisionPolicy
        {
            public WorldPosition Decide(AgentState agent, long nextTick)
            {
                return new WorldPosition(110, -5);
            }
        }

        private sealed class FailsOnSecondAgent : IAgentDecisionPolicy
        {
            public WorldPosition Decide(AgentState agent, long nextTick)
            {
                if (agent.Id == 2)
                    throw new InvalidOperationException("Decision failed.");

                return new WorldPosition(0, 0);
            }
        }
    }
}
