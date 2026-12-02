using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class CognitionViewerTests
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
        public IEnumerator ViewerDisplaysCognitionInspectionWorldTruthAndInterventions()
        {
            var viewer = Object.FindAnyObjectByType<SimulationViewer>();
            Assert.That(viewer, Is.Not.Null);
            Assert.That(viewer.Snapshot.FoodSources, Has.Count.EqualTo(3));
            Assert.That(viewer.Snapshot.RestLocations, Has.Count.EqualTo(2));
            Assert.That(viewer.Snapshot.DangerSources, Is.Empty);

            // Step once and select Agent 1 to verify cognition details & world truth separation.
            Click("Step Button");
            Click("Next Agent Button");
            Assert.That(viewer.SelectedAgentId, Is.EqualTo(1));

            string cognitionText = Find<TMP_Text>("Cognition Details").text;
            Assert.That(cognitionText, Does.Contain("Reason:"));
            Assert.That(cognitionText, Does.Contain("Needs:"));
            Assert.That(cognitionText, Does.Contain("Values:"));
            Assert.That(cognitionText, Does.Contain("Scores:"));
            Assert.That(cognitionText, Does.Contain("Agent Memory"));

            string worldTruthText = Find<TMP_Text>("World Truth").text;
            Assert.That(worldTruthText, Does.Contain("World Truth: Food 3"));

            // Move Food 1 intervention
            var originalFoodPos = viewer.Snapshot.FoodSources[0].Position;
            Click("Move Food Button");
            Assert.That(viewer.Snapshot.FoodSources[0].Position, Is.Not.EqualTo(originalFoodPos));

            // Place and remove danger intervention
            Click("Toggle Danger Button");
            Assert.That(viewer.Snapshot.DangerSources, Has.Count.EqualTo(1));
            Assert.That(Find<TMP_Text>("Label", "Toggle Danger Button").text, Is.EqualTo("Remove Danger"));

            // Step once while danger is near selected agent -> verify perceived safety responds
            Click("Step Button");
            var agentWithDanger = viewer.Snapshot.Agents[0];
            Assert.That(agentWithDanger.Needs.PerceivedSafety, Is.LessThan(1.0d));

            Click("Toggle Danger Button");
            Assert.That(viewer.Snapshot.DangerSources, Is.Empty);

            // Remove Food 1 and replenish
            Click("Remove Food Button");
            Assert.That(viewer.Snapshot.FoodSources, Has.Count.EqualTo(2));
            Click("Replenish Food Button");
            Assert.That(viewer.Snapshot.FoodSources.All(f => f.Quantity == f.MaxQuantity), Is.True);

            // Reset restores all food sources, clears danger, and resets tick to 0
            Click("Reset Button");
            Assert.That(viewer.Snapshot.Tick, Is.Zero);
            Assert.That(viewer.Snapshot.FoodSources, Has.Count.EqualTo(3));
            Assert.That(viewer.Snapshot.FoodSources[0].Position, Is.EqualTo(originalFoodPos));
            Assert.That(viewer.Snapshot.DangerSources, Is.Empty);

            yield return null;
            LogAssert.NoUnexpectedReceived();
        }

        private static void Click(string name) => Find<Button>(name).onClick.Invoke();

        private static T Find<T>(string name, string parentName = null) where T : Component
        {
            return Object.FindObjectsByType<T>().Single(component =>
                component.name == name && (parentName == null || component.transform.parent.name == parentName));
        }
    }
}
