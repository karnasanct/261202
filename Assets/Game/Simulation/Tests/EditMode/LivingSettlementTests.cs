using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class LivingSettlementTests
    {
        internal const string MapPath = "Assets/Game/Simulation/Scenes/V1_LivingSettlementNavigation.bytes";

        [TestCase(451, 22.75f, 751)]
        [TestCase(552, 22.69f, 780)]
        [TestCase(537.78f, 21.44f, 677.78f)]
        [TestCase(224, 11.1f, 700)]
        public void BakedPortalsSupportContinuousWalkingFromSquareToExistingFloors(
            float x, float elevation, float z)
        {
            var map = SettlementScenario.Read(File.ReadAllBytes(MapPath)).Map;
            Assert.That(map.TryProject(new Vector3(500, 18.5f, 700), 0.4f, out var origin), Is.True);
            Assert.That(map.TryProject(new Vector3(x, elevation, z), 0.5f, out var goal), Is.True);
            var visited = new Dictionary<int, int> { [origin.Surface] = -1 };
            var frontier = new Queue<int>();
            frontier.Enqueue(origin.Surface);
            while (frontier.Count > 0 && !visited.ContainsKey(goal.Surface))
            {
                int here = frontier.Dequeue();
                foreach (int link in map.Connections(here))
                    if (visited.TryAdd(link, here))
                        frontier.Enqueue(link);
            }
            Assert.That(visited.ContainsKey(goal.Surface), Is.True);
            var route = new Stack<int>();
            for (int surface = goal.Surface; surface != origin.Surface; surface = visited[surface])
                route.Push(surface);
            var pose = origin;
            foreach (int surface in route)
            {
                var gate = map.Crossing(pose.Surface, surface);
                for (int step = 0; step < 1200 && pose.Surface != surface; ++step)
                {
                    var next = map.MoveThrough(pose, surface, 0.14f);
                    Assert.That(Vector2.Distance(new Vector2(pose.Point.X, pose.Point.Z),
                        new Vector2(next.Point.X, next.Point.Z)), Is.LessThanOrEqualTo(0.1402f));
                    pose = next;
                }
                Assert.That(pose.Surface, Is.EqualTo(surface), $"Portal at {gate} stopped at {pose.Point}");
            }
            Assert.That(map.Move(pose, goal.Plan).Point.Y, Is.EqualTo(goal.Point.Y).Within(0.02f));
        }

        [Test]
        public void SeededResidentsAreIndividualWithLocalKnowledgeAndConservedInventory()
        {
            var world = SimulationWorld.CreateSettlement(SettlementScenario.Read(File.ReadAllBytes(MapPath)));
            var before = world.GetSnapshot();
            Assert.That(before.Agents.Select(a => a.Id), Is.EqualTo(Enumerable.Range(1, 51)));
            Assert.That(before.Agents.Take(50).Select(a => world.GetSettlementHome(a.Id)).Distinct().Count(), Is.EqualTo(18));
            foreach (var agent in before.Agents)
            {
                Assert.That(world.GetKnownSettlementSurfaces(agent.Id).Count, Is.InRange(1, 48));
                foreach (var peer in before.Agents.Where(a => a.Id > agent.Id))
                    Assert.That(Vector3.DistanceSquared(world.GetSettlementPose(agent.Id).Point,
                        world.GetSettlementPose(peer.Id).Point), Is.GreaterThan(0.24f));
            }
            for (int i = 0; i < 120; ++i)
                world.Step();
            var after = world.GetSnapshot();
            Assert.That(after.Agents.Where((agent, index) => !agent.Position.Equals(before.Agents[index].Position)).Count(),
                Is.GreaterThan(12));
            Assert.That(after.VerifyConservation(out _, out _), Is.True);
        }

        [Test]
        public void PhysiologicalTargetsUseSimulatedSecondsAndNormalShortRestIsPartial()
        {
            const double tick = 0.1;
            double hunger = 0, fatigue = 0;
            for (int i = 0; i < 14 * 36000; ++i)
            {
                if (i < 6 * 36000) hunger += SettlementPhysiology.Hunger(tick);
                fatigue += SettlementPhysiology.AwakeFatigue(tick, false, false);
            }
            Assert.That(hunger, Is.EqualTo(0.8).Within(1e-10));
            Assert.That(fatigue, Is.EqualTo(0.75).Within(1e-10));
            Assert.That(SettlementPhysiology.RestRecovery(60, fatigue), Is.EqualTo(0.002).Within(1e-10));
            for (int i = 0; i < 7 * 36000; ++i)
                fatigue -= SettlementPhysiology.RestRecovery(tick, fatigue);
            Assert.That(fatigue, Is.LessThan(0.07));
        }

        [Test]
        public void RegionalSaveContinuesMovingAgentsAndAnAbsentTravelerExactly()
        {
            var scenario = SettlementScenario.Read(File.ReadAllBytes(MapPath));
            var world = SimulationWorld.CreateSettlement(scenario);
            world.SetPlayerMovement(new WorldPosition(0.14, 0));
            for (int i = 0; i < 25; ++i) world.Step();
            var moving = world.CaptureSave();
            Assert.That(moving[4], Is.EqualTo(5));
            Assert.Throws<InvalidDataException>(() => SimulationWorld.RestoreSave(moving));
            var copy = SimulationWorld.RestoreSave(moving, scenario);
            Assert.That(copy.GetSettlementPose(world.HumanPlayerId).Point, Is.EqualTo(world.GetSettlementPose(world.HumanPlayerId).Point));
            for (int i = 0; i < 25; ++i) { world.Step(); copy.Step(); }
            Assert.That(copy.CaptureSave(), Is.EqualTo(world.CaptureSave()));
            world.SetPlayerMovement(default);
            Assert.That(world.TryDepart(out _), Is.True);
            var leftAt = world.GetSettlementPose(world.HumanPlayerId);
            copy = SimulationWorld.RestoreSave(world.CaptureSave(), scenario);
            Assert.That(copy.IsTravelerPresent, Is.False);
            for (int i = 0; i < 25; ++i) { world.Step(); copy.Step(); }
            Assert.That(copy.CaptureSave(), Is.EqualTo(world.CaptureSave()));
            Assert.That(copy.TryReturn(out _), Is.True);
            Assert.That(copy.GetSettlementPose(world.HumanPlayerId).Point, Is.EqualTo(leftAt.Point));
            Assert.That(copy.GetSnapshot().VerifyConservation(out _, out _), Is.True);
            var damaged = copy.CaptureSave();
            damaged[^1] ^= 1;
            Assert.Throws<InvalidDataException>(() => SimulationWorld.RestoreSave(damaged, scenario));
        }
    }
}
