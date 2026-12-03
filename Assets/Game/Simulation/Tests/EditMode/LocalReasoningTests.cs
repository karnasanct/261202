using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class LocalReasoningTests
    {
        [TestCase("{\"evidence\":2,\"rationale\":\"Known, nearby.\",\"option\":2}", true)]
        [TestCase("{\"option\":0,\"evidence\":0,\"rationale\":\"No change.\"}", true)]
        [TestCase("{\"option\":2,\"evidence\":1,\"rationale\":\"Mismatch.\"}", false)]
        [TestCase("{\"option\":5,\"evidence\":5,\"rationale\":\"Unknown.\"}", false)]
        [TestCase("{\"option\":2,\"option\":2,\"rationale\":\"Duplicate.\"}", false)]
        [TestCase("{\"option\":2,\"evidence\":2,\"rationale\":\"Truncated.", false)]
        [TestCase("{\"option\":2,\"evidence\":2,\"rationale\":\"Extra.\",\"command\":0}", false)]
        public void ClosedProposalSchema(string json, bool valid) =>
            Assert.That(LocalReasoningProvider.TryParseProposal(json, out _, out _, out _), Is.EqualTo(valid));

        [TestCase("http://192.168.0.7:8080", true)]
        [TestCase("http://example.net:8080", false)]
        [TestCase("http://8.8.8.8:8080", false)]
        [TestCase("http://user@192.168.0.7:8080", false)]
        [TestCase("http://192.168.0.7:8080?secret=x", false)]
        public void OnlyExplicitPrivateEndpoints(string uri, bool valid) =>
            Assert.That(LocalReasoningProvider.IsPrivateEndpoint(uri, out _), Is.EqualTo(valid));

        [Test]
        public void DelayedProviderKeepsWorldRunningAndResetDiscardsResponse()
        {
            var world = Create(CognitiveResearchMode.Assisted);
            var provider = new DelayedProvider();
            using var scheduler = new LocalReasoningScheduler(world, provider, new[] { 43, 45, 47 }, 60);
            world.Step();
            scheduler.Pump(0);
            Assert.That(provider.Calls, Is.EqualTo(1));
            Assert.That(scheduler.InFlight, Is.True);
            Assert.That(scheduler.Pending, Is.InRange(0, 2));
            for (int i = 0; i < 10; ++i)
            {
                world.Step();
                scheduler.Pump(i + 1);
            }
            Assert.That(world.Tick, Is.EqualTo(11));
            Assert.That(provider.Calls, Is.EqualTo(1));
            Assert.That(world.GetCognitiveTrace(1), Is.Not.Empty);
            world.Reset();
            scheduler.Pump(12);
            Assert.That(provider.Token.IsCancellationRequested, Is.True);
            provider.Result.SetResult(new LocalReasoningResult("Validated JSON", 1, 1, "Use known supplies."));
            scheduler.Pump(13);
            Assert.That(world.GetAppliedReasoning(43).AppliedTick, Is.Zero);
        }

        [Test]
        public void TimeoutAndUnknownOptionsFallBack()
        {
            var world = Create(CognitiveResearchMode.Assisted);
            var delayed = new DelayedProvider();
            using var scheduler = new LocalReasoningScheduler(world, delayed, new[] { 43 }, 60);
            world.Step(); scheduler.Pump(0); scheduler.Pump(46);
            Assert.That(delayed.Token.IsCancellationRequested, Is.True);
            Assert.That(scheduler.Inspect(43).Any(line => line.Contains("deadline exceeded")), Is.True);
            var other = Create(CognitiveResearchMode.Assisted);
            var invalid = new DelayedProvider();
            using var second = new LocalReasoningScheduler(other, invalid, new[] { 43 }, 60);
            other.Step(); second.Pump(0);
            invalid.Result.SetResult(new LocalReasoningResult("Validated JSON", 4, 4, "Unknown option."));
            second.Pump(1);
            other.Step();
            Assert.That(other.GetAppliedReasoning(43).AppliedTick, Is.Zero);
            var baseline = Create(CognitiveResearchMode.Adaptive);
            using var off = new LocalReasoningScheduler(baseline, invalid, new[] { 43 }, 60);
            baseline.Step(); off.Pump(0);
            Assert.That(invalid.Calls, Is.EqualTo(1));
        }

        private static SimulationWorld Create(CognitiveResearchMode mode) => SimulationWorld.CreateSettlementResearch(
            SettlementScenario.Read(File.ReadAllBytes(LivingSettlementTests.MapPath)), mode: mode);

        private sealed class DelayedProvider : ILocalReasoningProvider
        {
            internal int Calls;
            internal CancellationToken Token;
            internal readonly TaskCompletionSource<LocalReasoningResult> Result = new TaskCompletionSource<LocalReasoningResult>();
            public Task<LocalReasoningResult> RequestAsync(string prompt, CancellationToken cancellation)
            {
                ++Calls;
                Token = cancellation;
                return Result.Task;
            }
        }
    }
}
