using System.Numerics;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class SettlementNavigationTests
    {
        [Test]
        public void StackedSurfacesRemainDistinctAndWallsStopMovementAndInteraction()
        {
            var map = new SettlementMap(new[]
            {
                new Vector3(0, 0, 0), new Vector3(2, 0, 0), new Vector3(0, 0, 2),
                new Vector3(0, 3, 0), new Vector3(2, 3, 0), new Vector3(0, 3, 2),
                new Vector3(2.5f, 0, 0), new Vector3(4, 0, 0), new Vector3(2.5f, 0, 2)
            }, new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 });
            Assert.That(map.TryProject(new Vector3(0.5f, 0, 0.5f), 0.1f, out var ground), Is.True);
            Assert.That(map.TryProject(new Vector3(0.5f, 3, 0.5f), 0.1f, out var upper), Is.True);
            Assert.That(map.TryProject(new Vector3(3, 0, 0.5f), 0.1f, out var across), Is.True);
            Assert.That(ground.Plan, Is.EqualTo(upper.Plan));
            Assert.That(map.CanReachDirectly(ground, upper, 6), Is.False);
            Assert.That(map.CanReachDirectly(ground, across, 6), Is.False);
            Assert.That(map.Move(ground, across.Plan).Surface, Is.EqualTo(ground.Surface));
        }

        [Test]
        public void SharedRampEdgeChangesHeightOnlyThroughAnOpenConnection()
        {
            var map = new SettlementMap(new[]
            {
                new Vector3(0, 0, 0), new Vector3(2, 0, 0), new Vector3(0, 0, 2),
                new Vector3(2, 1, 2)
            }, new[] { 0, 1, 2, 1, 3, 2 });
            Assert.That(map.TryOnSurface(0, 0.5f, 0.5f, out var start), Is.True);
            Assert.That(map.TryOnSurface(1, 1.7f, 1.7f, out var finish), Is.True);
            Assert.That(map.Move(start, finish.Plan).Point.Y, Is.EqualTo(0.7f).Within(1e-5));
            Assert.That(map.SetConnectionBlocked(0, 1, true), Is.True);
            Assert.That(map.Move(start, finish.Plan).Surface, Is.Zero);
            Assert.That(map.CanReachDirectly(start, finish, 5), Is.False);
            Assert.That(map.SetConnectionBlocked(0, 1, false), Is.True);
            Assert.That(map.Version, Is.EqualTo(2));
            Assert.That(map.CanReachDirectly(start, finish, 5), Is.True);
        }
    }
}
