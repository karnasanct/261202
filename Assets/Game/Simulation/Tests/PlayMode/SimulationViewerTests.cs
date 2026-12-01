using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Game.Simulation.Unity;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class SimulationViewerTests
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
        public IEnumerator SceneStartsPausedWithBoundTextAndNewInputActions()
        {
            var viewer = Object.FindAnyObjectByType<SimulationViewer>();
            Assert.That(viewer, Is.Not.Null);
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(ScenePath));
            Assert.That(Camera.allCamerasCount, Is.EqualTo(1));
            Assert.That(viewer.IsRunning, Is.False);
            Assert.That(viewer.Snapshot.Tick, Is.Zero);
            Assert.That(viewer.Snapshot.Agents, Has.Count.EqualTo(8));
            Assert.That(viewer.Speed, Is.EqualTo(1));
            Assert.That(viewer.SelectedAgentId, Is.Null);
            Assert.That(viewer.Backlog, Is.Zero);

            var input = EventSystem.current.GetComponent<InputSystemUIInputModule>();
            Assert.That(input, Is.Not.Null);
            Assert.That(input.point.action.enabled, Is.True);
            Assert.That(input.leftClick.action.enabled, Is.True);
            var labels = viewer.GetComponentsInChildren<TMP_Text>();
            Assert.That(labels.Length, Is.GreaterThan(20));
            Assert.That(labels.All(label => label.font != null && label.fontSharedMaterial != null), Is.True);
            Assert.That(Find<TMP_Text>("Status").text, Is.EqualTo("PAUSED"));
            yield return null;
            Assert.That(viewer.Snapshot.Tick, Is.Zero);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator PlaybackButtonsStepRunPauseResumeAndReset()
        {
            var viewer = Object.FindAnyObjectByType<SimulationViewer>();
            var initial = viewer.Snapshot;
            Click("Step Button");
            Assert.That(viewer.Snapshot.Tick, Is.EqualTo(1));
            var firstStep = viewer.Snapshot;
            Assert.That(Find<TMP_Text>("Label", "Run Pause Button").text, Is.EqualTo("Run"));
            Click("Speed 2 Button");
            Assert.That(viewer.Speed, Is.EqualTo(2));
            Click("Speed 5 Button");
            Assert.That(viewer.Speed, Is.EqualTo(5));
            Click("Run Pause Button");
            Assert.That(viewer.IsRunning, Is.True);
            Assert.That(Find<Button>("Step Button").interactable, Is.False);
            yield return WaitForTick(viewer, 2);

            Click("Run Pause Button");
            var pausedTick = viewer.Snapshot.Tick;
            Assert.That(viewer.IsRunning, Is.False);
            Assert.That(Find<TMP_Text>("Label", "Run Pause Button").text, Is.EqualTo("Resume"));
            yield return new WaitForSecondsRealtime(0.12f);
            Assert.That(viewer.Snapshot.Tick, Is.EqualTo(pausedTick));

            Click("Run Pause Button");
            yield return WaitForTick(viewer, pausedTick + 1);
            Click("Reset Button");
            Assert.That(viewer.IsRunning, Is.False);
            Assert.That(viewer.Speed, Is.EqualTo(1));
            Assert.That(viewer.Backlog, Is.Zero);
            Assert.That(viewer.Snapshot.Tick, Is.Zero);
            Assert.That(viewer.Snapshot.Agents, Is.EqualTo(initial.Agents));

            Click("Step Button");
            Assert.That(viewer.Snapshot.Agents, Is.EqualTo(firstStep.Agents));
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator SettingsSelectionAndEventLogAreWired()
        {
            var viewer = Object.FindAnyObjectByType<SimulationViewer>();
            Find<TMP_InputField>("Population Input").text = "20";
            Find<TMP_InputField>("Width Input").text = "40.5";
            Find<TMP_InputField>("Height Input").text = "60";
            Find<TMP_InputField>("Seed Input").text = "-17";
            Click("Apply Settings Button");
            Assert.That(viewer.IsRunning, Is.False);
            Assert.That(viewer.Snapshot.Tick, Is.Zero);
            Assert.That(viewer.Snapshot.Agents, Has.Count.EqualTo(20));
            Assert.That(viewer.Snapshot.Width, Is.EqualTo(40.5));
            Assert.That(viewer.Snapshot.Height, Is.EqualTo(60));
            Assert.That(viewer.Snapshot.Seed, Is.EqualTo(-17));

            yield return null;
            var plot = Find<AgentPlot>("Agent Plot");
            Assert.That(plot.canvasRenderer.materialCount, Is.GreaterThan(0));
            var agent = viewer.Snapshot.Agents[2];
            var point = plot.transform.TransformPoint(plot.GetAgentLocalPosition(agent.Position));
            var click = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, point)
            };
            var results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(click, results);
            Assert.That(results, Is.Not.Empty);
            Assert.That(results[0].gameObject, Is.SameAs(plot.gameObject));
            ExecuteEvents.Execute(results[0].gameObject, click, ExecuteEvents.pointerClickHandler);
            Assert.That(viewer.SelectedAgentId, Is.EqualTo(agent.Id));
            Assert.That(Find<TMP_Text>("Selected Agent").text, Does.Contain("Agent 0003"));

            Click("Next Agent Button");
            Assert.That(viewer.SelectedAgentId, Is.EqualTo(4));
            Click("Previous Agent Button");
            Assert.That(viewer.SelectedAgentId, Is.EqualTo(3));

            for (int index = 0; index < 10; index++)
                Click(index % 2 == 0 ? "Speed 2 Button" : "Speed 1 Button");
            Assert.That(Find<TMP_Text>("Event Log").text.Split('\n'), Has.Length.EqualTo(SimulationViewer.EventCapacity));

            Find<TMP_InputField>("Population Input").text = "10001";
            Click("Apply Settings Button");
            Assert.That(viewer.Snapshot.Agents, Has.Count.EqualTo(20));
            Assert.That(Find<TMP_Text>("Validation").text, Does.Contain("0-10,000"));
            Find<TMP_InputField>("Population Input").text = "0";
            Click("Apply Settings Button");
            Assert.That(viewer.Snapshot.Agents, Is.Empty);
            Assert.That(viewer.SelectedAgentId, Is.Null);
            Assert.That(Find<Button>("Next Agent Button").interactable, Is.False);
            LogAssert.NoUnexpectedReceived();
        }

        private static IEnumerator WaitForTick(SimulationViewer viewer, long tick)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 4;
            while (viewer.Snapshot.Tick < tick && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;

            Assert.That(viewer.Snapshot.Tick, Is.GreaterThanOrEqualTo(tick));
        }

        private static void Click(string name) => Find<Button>(name).onClick.Invoke();

        private static T Find<T>(string name, string parentName = null) where T : Component
        {
            return Object.FindObjectsByType<T>().Single(component =>
                component.name == name && (parentName == null || component.transform.parent.name == parentName));
        }
    }
}
