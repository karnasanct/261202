using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using NUnit.Framework;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class CognitiveObservatoryTests
    {
        [Test]
        public async Task AllResidentsAreCapturedWithoutChangingReplay()
        {
            var a = Create(CognitiveResearchMode.Adaptive);
            var b = Create(CognitiveResearchMode.Adaptive);
            var archive = new CognitiveObservatory(a, null, Folder());
            try
            {
                for (int i = 0; i < 80; ++i) { a.Step(); b.Step(); }
                Assert.That(a.CaptureSave(), Is.EqualTo(b.CaptureSave()));
                Assert.That(archive.ResidentCoverage, Is.EqualTo(50));
                for (int id = 1; id <= 50; ++id)
                {
                    var rows = archive.Rows(id);
                    Assert.That(rows.Count, Is.InRange(1, CognitiveObservatory.ResidentHistoryLimit + 1));
                    Assert.That(rows.Sum(row => row.Count), Is.EqualTo(80));
                    Assert.That(rows.All(row => !row.Activity.Discrete || row.Count == 1), Is.True);
                }
                var events = archive.Rows(43).Where(row => row.Activity.Discrete && row.Detail != null).ToArray();
                Assert.That(events.Any(row => row.Detail.Decision.Action == AgentActionType.GatherFood &&
                    row.Detail.Outcome == CognitiveOutcome.Success && row.Detail.AfterBelief.HasValue), Is.True);
            }
            finally
            {
                archive.Dispose();
                await archive.Completion;
            }
            Assert.That(archive.Dropped, Is.Zero);
            var lines = File.ReadAllLines(archive.ArchivePath);
            Assert.That(lines.First(), Does.Contain("SessionStart"));
            Assert.That(lines.Last(), Does.Contain("SessionEnd"));
            Assert.That(lines.Any(line => line.Contains("\"resident\":50")), Is.True);
        }

        [Test]
        public async Task ExchangeUsesOneRequestIdAndMarksTestSource()
        {
            var world = Create(CognitiveResearchMode.Assisted);
            var fake = new TestProvider();
            using var scheduler = new LocalReasoningScheduler(world, fake, new[] { 43 }, 60);
            var archive = new CognitiveObservatory(world, scheduler, Folder());
            try
            {
                world.Step();
                scheduler.Pump(0);
                fake.Reply.SetResult(new LocalReasoningResult("Validated JSON", 4, 4, "Try this candidate.", 100, 20, 30,
                    response: "{\"option\":4,\"evidence\":4,\"rationale\":\"Try this candidate.\"}"));
                scheduler.Pump(1);
                var events = archive.Rows(43, llm: true).Select(item => item.Exchange).ToArray();
                Assert.That(events.Select(item => item.RequestId).Distinct().Count(), Is.EqualTo(1));
                Assert.That(events.Select(item => item.Stage), Is.EqualTo(
                    new[] { "Trigger", "Queued", "Sent", "Completed", "Validated", "Rejected" }));
                Assert.That(events.All(item => item.Source == "Test provider"), Is.True);
                Assert.That(archive.Rows(12, llm: true), Is.Empty);
            }
            finally
            {
                archive.Dispose();
                await archive.Completion;
            }
            Assert.That(File.ReadAllText(archive.ArchivePath), Does.Contain("Try this candidate."));
        }

        [Test]
        public void PayloadRedactionRemovesConfiguredSecretAndBearerPatterns()
        {
            var type = typeof(CognitiveObservatory).Assembly.GetType("Game.Simulation.Unity.ObservatoryText");
            var method = type.GetMethod("Redact", BindingFlags.Static | BindingFlags.NonPublic);
            var result = (string)method.Invoke(null, new object[] { "input toy-secret / bearer token-other", "toy-secret" });
            Assert.That(result, Is.EqualTo("input [redacted] / Bearer [redacted]"));
        }

        private static string Folder() => Path.Combine(Path.GetTempPath(), "261202-observatory-tests", Guid.NewGuid().ToString("N"));

        private static SimulationWorld Create(CognitiveResearchMode mode) =>
            SimulationWorld.CreateSettlementResearch(SettlementScenario.Read(File.ReadAllBytes(LivingSettlementTests.MapPath)), mode: mode);

        private sealed class TestProvider : ILocalReasoningProvider
        {
            internal readonly TaskCompletionSource<LocalReasoningResult> Reply = new TaskCompletionSource<LocalReasoningResult>();
            public Task<LocalReasoningResult> RequestAsync(string prompt, CancellationToken cancellation) => Reply.Task;
        }
    }
}
