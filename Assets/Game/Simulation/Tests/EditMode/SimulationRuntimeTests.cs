using System;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class SimulationRuntimeTests
    {
        [Test]
        public void PausedTimeDoesNotAdvanceAndSingleStepWorksOnlyWhilePaused()
        {
            var runtime = new SimulationRuntime(new SimulationWorld());
            Assert.That(runtime.IsRunning, Is.False);
            Assert.That(runtime.Advance(TimeSpan.FromSeconds(20)), Is.Zero);
            Assert.That(runtime.StepOnce(), Is.True);
            runtime.Run();
            Assert.That(runtime.StepOnce(), Is.False);
            Assert.That(runtime.Advance(TimeSpan.FromMilliseconds(100)), Is.EqualTo(1));

            runtime.Pause();
            runtime.Advance(TimeSpan.FromSeconds(20));
            Assert.That(runtime.GetSnapshot().Tick, Is.EqualTo(2));
            runtime.Run();
            runtime.Advance(TimeSpan.FromMilliseconds(100));
            Assert.That(runtime.GetSnapshot().Tick, Is.EqualTo(3));
        }

        [TestCase(1, 2)]
        [TestCase(2, 4)]
        [TestCase(5, 10)]
        public void SpeedsGenerateFixedTicks(int speed, int expected)
        {
            var runtime = new SimulationRuntime(new SimulationWorld(), maxTicksPerAdvance: 20);
            runtime.SetSpeed(speed);
            runtime.Run();
            Assert.That(runtime.Advance(TimeSpan.FromMilliseconds(200)), Is.EqualTo(expected));
            Assert.That(runtime.ElapsedSeconds, Is.EqualTo(expected / 10d));
        }

        [Test]
        public void FrameCapKeepsAllBacklogThroughPauseAndSpeedChanges()
        {
            var runtime = new SimulationRuntime(new SimulationWorld(), maxTicksPerAdvance: 3);
            runtime.Run();
            Assert.That(runtime.Advance(TimeSpan.FromMilliseconds(950)), Is.EqualTo(3));
            Assert.That(runtime.Backlog, Is.EqualTo(6));

            runtime.Pause();
            runtime.Advance(TimeSpan.FromSeconds(1));
            Assert.That(runtime.StepOnce(), Is.True);
            Assert.That(runtime.Backlog, Is.EqualTo(6));

            runtime.SetSpeed(5);
            runtime.Run();
            Assert.That(runtime.Advance(TimeSpan.Zero), Is.EqualTo(3));
            Assert.That(runtime.Advance(TimeSpan.Zero), Is.EqualTo(3));
            Assert.That(runtime.Advance(TimeSpan.FromMilliseconds(10)), Is.EqualTo(1));
            Assert.That(runtime.GetSnapshot().Tick, Is.EqualTo(11));
            Assert.That(runtime.Backlog, Is.Zero);
        }

        [Test]
        public void AccruedTimeIsChargedAtTheSpeedInEffectBeforeTheControlChange()
        {
            var runtime = new SimulationRuntime(new SimulationWorld());
            runtime.Run();
            runtime.Accrue(TimeSpan.FromMilliseconds(50));
            runtime.SetSpeed(5);
            runtime.Accrue(TimeSpan.FromMilliseconds(10));
            Assert.That(runtime.Backlog, Is.EqualTo(1));
            Assert.That(runtime.GetSnapshot().Tick, Is.Zero);
            Assert.That(runtime.Advance(TimeSpan.Zero), Is.EqualTo(1));
        }

        [Test]
        public void ResetAndFramePartitioningProduceTheSameLogicalResults()
        {
            var runtime = new SimulationRuntime(new SimulationWorld(seed: 15), maxTicksPerAdvance: 2);
            var initial = runtime.GetSnapshot();
            runtime.Run();
            for (int frame = 0; frame < 100; frame++)
                runtime.Advance(TimeSpan.FromMilliseconds(10));
            var expected = runtime.GetSnapshot();

            runtime.SetSpeed(5);
            runtime.Advance(TimeSpan.FromSeconds(1));
            Assert.That(runtime.Backlog, Is.GreaterThan(0));
            runtime.Reset();

            Assert.That(runtime.IsRunning, Is.False);
            Assert.That(runtime.Speed, Is.EqualTo(1));
            Assert.That(runtime.Backlog, Is.Zero);
            Assert.That(runtime.GetSnapshot().Tick, Is.Zero);
            Assert.That(runtime.GetSnapshot().Agents, Is.EqualTo(initial.Agents));
            runtime.Run();
            runtime.Advance(TimeSpan.FromSeconds(1));
            while (runtime.Backlog > 0)
                runtime.Advance(TimeSpan.Zero);

            Assert.That(runtime.GetSnapshot().Tick, Is.EqualTo(expected.Tick));
            Assert.That(runtime.GetSnapshot().Agents, Is.EqualTo(expected.Agents));
        }

        [Test]
        public void CustomWorldUsesItsOwnPopulationBoundsAndSeed()
        {
            var world = new SimulationWorld(seed: 18, population: 100, width: 3.5, height: 7);
            var initial = world.GetSnapshot();
            Assert.That(initial.Width, Is.EqualTo(3.5));
            Assert.That(initial.Height, Is.EqualTo(7));
            Assert.That(initial.Agents, Has.Count.EqualTo(100));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.RegisterAgent(101, new WorldPosition(4, 6)));
            world.RegisterAgent(101, new WorldPosition(3.5, 7));

            world.Step();

            var stepped = world.GetSnapshot();
            Assert.That(stepped.Agents[100].Id, Is.EqualTo(101));
            foreach (var agent in stepped.Agents)
            {
                Assert.That(agent.Position.X, Is.InRange(0d, 3.5d));
                Assert.That(agent.Position.Y, Is.InRange(0d, 7d));
            }

            world.Reset();
            Assert.That(world.GetSnapshot().Seed, Is.EqualTo(18));
            Assert.That(world.GetSnapshot().Agents, Is.EqualTo(initial.Agents));
            Assert.That(new SimulationWorld(population: 0).GetSnapshot().Agents, Is.Empty);
            Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationWorld(population: -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationWorld(width: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationWorld(height: double.NaN));
        }
    }
}
