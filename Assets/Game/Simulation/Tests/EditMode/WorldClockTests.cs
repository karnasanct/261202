using System;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class WorldClockTests
    {
        [Test]
        public void DefaultClockAdvancesOneLogicalTickPerStep()
        {
            var clock = new WorldClock();

            Assert.That(clock.Tick, Is.Zero);
            Assert.That(clock.TicksPerSecond, Is.EqualTo(10));

            for (int step = 1; step <= 10; step++)
                Assert.That(clock.Step(), Is.EqualTo(step));

            Assert.That(clock.ElapsedSeconds, Is.EqualTo(1d));
        }

        [Test]
        public void ConfiguredRateIsRetainedAfterReset()
        {
            var clock = new WorldClock(4);
            clock.Step();
            Assert.That(clock.ElapsedSeconds, Is.EqualTo(0.25));

            clock.Reset();

            Assert.That(clock.Tick, Is.Zero);
            Assert.That(clock.ElapsedSeconds, Is.Zero);
            Assert.That(clock.TicksPerSecond, Is.EqualTo(4));
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void NonPositiveTickRateIsRejected(int ticksPerSecond)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new WorldClock(ticksPerSecond));
        }
    }
}
