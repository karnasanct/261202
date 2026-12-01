using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class BootstrapCheckpointTests
    {
        [Test]
        public void CheckpointIdentifiesItsSceneAndIndicator()
        {
            var checkpoint = new BootstrapCheckpoint();

            Assert.That(checkpoint.SceneName, Is.EqualTo("R0_Bootstrap"));
            Assert.That(checkpoint.IndicatorName, Is.EqualTo("R0.1 Bootstrap Indicator"));
        }
    }
}
