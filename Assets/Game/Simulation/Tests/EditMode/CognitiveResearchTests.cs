using System;
using System.IO;
using System.Linq;
using Game.Simulation.Core;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class CognitiveResearchTests
    {
        [Test]
        public void BaselineCaptureLeavesExistingSettlementBehaviorUnchanged()
        {
            var scenario = SettlementScenario.Read(File.ReadAllBytes(LivingSettlementTests.MapPath));
            var existing = SimulationWorld.CreateSettlement(scenario);
            var baseline = SimulationWorld.CreateSettlementResearch(scenario, mode: CognitiveResearchMode.Baseline);
            for (int tick = 0; tick < 80; ++tick)
            {
                existing.Step();
                baseline.Step();
            }
            var a = existing.GetSnapshot();
            var b = baseline.GetSnapshot();
            Assert.That(b.Agents, Is.EqualTo(a.Agents));
            Assert.That(b.FoodSources, Is.EqualTo(a.FoodSources));
            Assert.That(b.FuelSources, Is.EqualTo(a.FuelSources));
            Assert.That(b.VerifyConservation(out _, out _), Is.True);
            Assert.That(existing.GetCognitiveTrace(1), Is.Empty);
            Assert.That(baseline.GetCognitiveTrace(1).Last().Forecast, Is.EqualTo(CognitiveExpectation.NotImplemented));
            Assert.That(baseline.GetCognitiveTrace(1).Last().Alternatives.Any(s => s.Stage == "Action arbitration"), Is.True);
            Assert.That(baseline.GetCognitiveBeliefs(1), Is.Empty);
            byte[] v5 = existing.CaptureSave();
            Assert.That(v5[4], Is.EqualTo(5));
            Assert.That(SimulationWorld.RestoreSave(v5, scenario).CaptureSave(), Is.EqualTo(v5));
            Assert.Throws<InvalidDataException>(() => SimulationWorld.RestoreSave(v5, scenario, CognitiveResearchMode.Adaptive));
        }

        [Test]
        public void AdaptiveSlotPreservesEveryResidentAcrossReplayWithReadOnlyInspection()
        {
            var scenario = SettlementScenario.Read(File.ReadAllBytes(LivingSettlementTests.MapPath));
            var original = SimulationWorld.CreateSettlementResearch(scenario);
            for (int tick = 0; tick < 180; ++tick)
                original.Step();
            Assert.That(original.TryDepart(out _), Is.True);
            byte[] slot = original.CaptureSave();
            Assert.That(slot[4], Is.EqualTo(7));
            Assert.Throws<InvalidDataException>(() => SimulationWorld.RestoreSave(slot, scenario));
            Assert.Throws<InvalidDataException>(() => SimulationWorld.RestoreSave(slot, scenario, CognitiveResearchMode.Baseline));
            var restored = SimulationWorld.RestoreSave(slot, scenario, CognitiveResearchMode.Adaptive);
            Assert.That(restored.IsTravelerPresent, Is.False);
            Assert.That(restored.CaptureSave(), Is.EqualTo(slot));
            int activeBeliefs = 0;
            for (int id = 1; id <= SettlementScenario.ResidentCount; ++id)
            {
                var trace = original.GetCognitiveTrace(id);
                Assert.That(trace.Count, Is.InRange(1, SimulationWorld.CognitiveTraceCapacity));
                Assert.That(trace.All(record => record.AgentId == id && record.Forecast != CognitiveExpectation.NotImplemented), Is.True);
                Assert.That(restored.GetCognitiveTrace(id), Is.Empty);
                var beliefs = original.GetCognitiveBeliefs(id);
                activeBeliefs += beliefs.Count;
                Assert.That(beliefs.Count, Is.LessThanOrEqualTo(SimulationWorld.CognitiveBeliefCapacity));
                Assert.That(restored.GetCognitiveBeliefs(id), Is.EqualTo(beliefs));
            }
            Assert.That(activeBeliefs, Is.Positive);
            Assert.That(original.GetCognitiveTrace(SettlementScenario.TravelerId), Is.Empty);
            Assert.That(original.CaptureSave(), Is.EqualTo(slot));
            for (int tick = 0; tick < 24; ++tick)
            {
                original.Step();
                restored.Step();
                Assert.That(restored.CaptureSave(), Is.EqualTo(original.CaptureSave()));
            }
            Assert.That(restored.TryReturn(out _), Is.True);
            Assert.That(restored.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }

        [TestCase(CognitiveResearchMode.Adaptive)]
        [TestCase(CognitiveResearchMode.Assisted)]
        public void Seed42RecoversRestAndRetainsBoundedPursuitWithoutInference(CognitiveResearchMode mode)
        {
            var scenario = SettlementScenario.Read(File.ReadAllBytes(LivingSettlementTests.MapPath));
            var world = SimulationWorld.CreateSettlementResearch(scenario, 42, mode);
            long recoveredRest = 0;
            double maxStep = 0;
            bool usedObservedOffer = false;
            int switches = 0;
            var previous = AgentActionType.Idle;
            world.CognitiveActivityRecorded += activity =>
            {
                var trace = activity.Trace;
                if (trace != null)
                {
                    double dx = trace.PositionAfter.X - trace.PositionBefore.X;
                    double dy = trace.PositionAfter.Y - trace.PositionBefore.Y;
                    maxStep = Math.Max(maxStep, Math.Sqrt(dx * dx + dy * dy));
                }
                if (activity.AgentId == 42 && activity.Action == AgentActionType.Rest &&
                    activity.Target == 14 && activity.Outcome == CognitiveOutcome.Success && recoveredRest == 0)
                    recoveredRest = activity.Tick;
                if (activity.AgentId != 43) return;
                if (activity.Intent == AgentActionType.ApproachPeer && previous == AgentActionType.Explore ||
                    activity.Intent == AgentActionType.Explore && previous == AgentActionType.ApproachPeer)
                    ++switches;
                previous = activity.Intent;
                if (trace?.Alternatives.Any(score => score.Stage == "Last observed offer" &&
                    score.Target == 47 && activity.Tick - score.EvidenceTick is > 0 and <= 15) == true)
                    usedObservedOffer = true;
            };
            for (int i = 0; i < 900; ++i) world.Step();
            Assert.That(recoveredRest, Is.InRange(1L, 900L));
            Assert.That(usedObservedOffer, Is.True);
            Assert.That(switches, Is.LessThan(30));
            Assert.That(maxStep, Is.LessThanOrEqualTo(0.206));
            Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
        }
    }
}
