using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Game.Simulation.Unity;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class ResourceCirculationViewerTests
    {
        private const string ScenePath = "Assets/Game/Simulation/Scenes/R0_Simulation.unity";
        private readonly List<string> warnings = new List<string>();

        [UnitySetUp]
        public IEnumerator LoadViewer()
        {
            warnings.Clear();
            Application.logMessageReceived += CaptureWarnings;
            yield return SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            yield return null;
        }

        [TearDown]
        public void CheckWarnings()
        {
            Application.logMessageReceived -= CaptureWarnings;
            Assert.That(warnings, Is.Empty);
        }

        private void CaptureWarnings(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Warning)
                warnings.Add(message);
        }

        [UnityTest]
        public IEnumerator ViewerExposesInventoryLedgerFuelDepletionAndConservation()
        {
            var viewer = Object.FindAnyObjectByType<SimulationViewer>();
            Assert.That(viewer, Is.Not.Null);
            Assert.That(viewer.Snapshot.FuelSources, Has.Count.EqualTo(3));
            Assert.That(viewer.Snapshot.VerifyConservation(out _, out _), Is.True);

            Click("Step Button");
            Click("Next Agent Button");

            string cognitionText = Find<TMP_Text>("Cognition Details").text;
            Assert.That(cognitionText, Does.Contain("Inventory: Food"));
            Assert.That(cognitionText, Does.Contain("Offer:"));

            string worldTruthText = Find<TMP_Text>("World Truth").text;
            Assert.That(worldTruthText, Does.Contain("Fuel 3"));
            Assert.That(worldTruthText, Does.Contain("Trades:"));

            // Deplete Fuel 1 button works and maintains conservation
            Click("Deplete Fuel Button");
            Assert.That(viewer.Snapshot.FuelSources[0].Quantity, Is.Zero);
            Assert.That(viewer.Snapshot.VerifyConservation(out _, out _), Is.True);

            // Replenish restores fuel and food sources while preserving conservation
            Click("Replenish Food Button");
            Assert.That(viewer.Snapshot.FuelSources.All(f => f.Quantity == f.MaxQuantity), Is.True);
            Assert.That(viewer.Snapshot.VerifyConservation(out _, out _), Is.True);

            // Reset restores initial ledger and fuel stocks
            Click("Reset Button");
            Assert.That(viewer.Snapshot.Tick, Is.Zero);
            Assert.That(viewer.Snapshot.Ledger.DebugFuelRemovals, Is.Zero);
            Assert.That(viewer.Snapshot.Ledger.DebugFuelInjections, Is.Zero);
            Assert.That(viewer.Snapshot.VerifyConservation(out _, out _), Is.True);

            yield return null;
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator ViewerControlsRenewalAccessAndScenario()
        {
            var viewer = Object.FindAnyObjectByType<SimulationViewer>();
            Click("Renewal Button");
            Click("Deplete Site Button");
            for (int i = 0; i < 5; i++) Click("Step Button");
            Assert.That(viewer.Snapshot.FoodSources[0].Quantity, Is.Zero);
            Assert.That(Find<TMP_Text>("Ecology").text, Does.Contain("suspended"));

            Click("Access Button");
            Click("Renewal Button");
            Assert.That(Find<TMP_Text>("Ecology").text, Does.Contain("disabled"));
            Click("Access Button");
            for (int i = 0; i < 4; i++) Click("Step Button");
            Assert.That(viewer.Snapshot.FoodSources[0].Quantity, Is.EqualTo(1));
            Assert.That(Find<TMP_Text>("Ecology").text, Does.Contain("Since reset: renewal"));
            Click("Scenario Button");
            Assert.That(viewer.Snapshot.Tick, Is.Zero);
            Assert.That(viewer.Snapshot.SourceOperations, Is.Empty);
            Assert.That(Find<TMP_Text>("Ecology").text, Does.Contain("Finite reference"));
            yield return null;
        }

        private static void Click(string name) => Find<Button>(name).onClick.Invoke();

        [UnityTest]
        public IEnumerator InspectorFollowsSelectionWithoutChangingPublishedFullSnapshot()
        {
            var viewer = Object.FindAnyObjectByType<SimulationViewer>();
            Click("Step Button");
            var captured = viewer.Snapshot;
            Assert.That(captured.Agents.Count(agent => captured.GetAgentMemory(agent.Id).Count > 0), Is.GreaterThan(1));

            Click("Next Agent Button");
            Assert.That(viewer.SelectedAgentId, Is.EqualTo(1));
            Assert.That(Find<TMP_Text>("Selected Agent").text, Does.Contain("Agent 0001"));
            Assert.That(viewer.Snapshot, Is.SameAs(captured));
            Click("Next Agent Button");
            Click("Step Button");
            Assert.That(viewer.SelectedAgentId, Is.EqualTo(2));
            Assert.That(Find<TMP_Text>("Selected Agent").text, Does.Contain("Agent 0002"));
            Assert.That(viewer.Snapshot.Tick, Is.EqualTo(2));
            Assert.That(captured.Tick, Is.EqualTo(1));
            yield return null;
        }

        private static T Find<T>(string name, string parentName = null) where T : Component
        {
            return Object.FindObjectsByType<T>().Single(component =>
                component.name == name && (parentName == null || component.transform.parent.name == parentName));
        }
    }
}
