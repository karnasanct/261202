using Game.Simulation.Core;
using Game.Simulation.Unity;
using NUnit.Framework;
using UnityEngine;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class R6ProjectionTests
    {
        [TestCase(0, 0, 0.6f, 0f, 0f)]
        [TestCase(12.5, 92.5, 0.4f, 5f, 37f)]
        [TestCase(100, 100, 0.6f, 60f, 60f)]
        public void CoreCoordinatesMapToGroundPlane(double x, double y, float scale, float expectedX, float expectedZ)
        {
            var ground = R6World.ToGround(new WorldPosition(x, y), scale);
            Assert.That(ground.x, Is.EqualTo(expectedX).Within(0.001));
            Assert.That(ground.y, Is.Zero);
            Assert.That(ground.z, Is.EqualTo(expectedZ).Within(0.001));
        }
    }
}
