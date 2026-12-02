using System;
using System.Collections;
using System.Linq;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class R6WorldTests
    {
        private const string ScenePath = "Assets/Game/Simulation/Scenes/R6_World.unity";

        [UnitySetUp]
        public IEnumerator LoadResearchWorld()
        {
            yield return SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            yield return null;
        }

        [UnityTest]
        public IEnumerator StartupHasGroundObserverInputAndOneVisualPerStateEntity()
        {
            var world = Object.FindAnyObjectByType<R6World>();
            var observer = Object.FindAnyObjectByType<R6Observer>();
            var snapshot = world.CaptureWorld();
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(ScenePath));
            Assert.That(Camera.main, Is.SameAs(observer.ViewCamera));
            Assert.That(observer.GetComponent<CharacterController>(), Is.Not.Null);
            Assert.That(EventSystem.current.GetComponent<InputSystemUIInputModule>(), Is.Not.Null);
            Assert.That(Physics.Raycast(observer.transform.position + Vector3.up, Vector3.down, out var hit, 5,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider.name, Is.EqualTo("Ground"));
            Assert.That(world.Tick, Is.Zero);
            Assert.That(world.IsRunning, Is.False);
            Assert.That(snapshot.Agents, Has.Count.EqualTo(8));
            Assert.That(world.VisualCount, Is.EqualTo(16));
            Assert.That(Object.FindObjectsByType<TMP_Text>().All(label =>
                label.font != null && label.fontSharedMaterial != null), Is.True);
            var labelCorners = new Vector3[4];
            foreach (var label in Object.FindObjectsByType<TMP_Text>().Where(label =>
                label.transform.parent.name.EndsWith(" Panel", StringComparison.Ordinal)))
            {
                var panel = (RectTransform)label.transform.parent;
                label.rectTransform.GetWorldCorners(labelCorners);
                Assert.That(labelCorners.All(corner => panel.rect.Contains(panel.InverseTransformPoint(corner))),
                    Is.True, label.name);
            }

            Assert.That(world.Step(), Is.True);
            Assert.That(world.Tick, Is.EqualTo(1));
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator SchedulerAndResetMatchIndependentCoreAndPreserveVisualIds()
        {
            var world = Object.FindAnyObjectByType<R6World>();
            var reference = new SimulationRuntime(SimulationWorld.CreateRenewable());
            var initial = world.CaptureWorld();
            Assert.That(world.TryGetAgentVisual(initial.Agents[0].Id, out var visual), Is.True);
            Assert.That(visual.localPosition, Is.EqualTo(R6World.ToGround(initial.Agents[0].Position, R6World.SceneScale)));

            world.SetSpeed(5);
            reference.SetSpeed(5);
            world.TogglePlayback();
            reference.Run();
            foreach (var milliseconds in new[] { 30, 220, 0, 90, 180, 0 })
            {
                var elapsed = TimeSpan.FromMilliseconds(milliseconds);
                Assert.That(world.Advance(elapsed), Is.EqualTo(reference.Advance(elapsed)));
            }
            world.TogglePlayback();
            reference.Pause();
            Assert.That(world.Step(), Is.EqualTo(reference.StepOnce()));

            var expected = reference.GetSnapshot();
            var actual = world.CaptureWorld();
            Assert.That(actual.Tick, Is.EqualTo(expected.Tick));
            Assert.That(actual.Agents, Is.EqualTo(expected.Agents));
            foreach (var agent in expected.Agents)
                Assert.That(actual.GetAgentMemory(agent.Id), Is.EqualTo(expected.GetAgentMemory(agent.Id)));
            Assert.That(actual.FoodSources, Is.EqualTo(expected.FoodSources));
            Assert.That(actual.FuelSources, Is.EqualTo(expected.FuelSources));
            Assert.That(actual.SourceOperations, Is.EqualTo(expected.SourceOperations));
            Assert.That(actual.Ledger, Is.EqualTo(expected.Ledger));
            Assert.That(actual.RecentTrades, Is.EqualTo(expected.RecentTrades));
            Assert.That(actual.VerifyConservation(out var food, out var fuel), Is.True);
            Assert.That(food, Is.Zero);
            Assert.That(fuel, Is.Zero);
            Assert.That(world.TryGetAgentVisual(1, out var after), Is.True);
            Assert.That(after, Is.SameAs(visual));

            world.ResetWorld();
            Assert.That(world.Tick, Is.Zero);
            Assert.That(world.IsRunning, Is.False);
            Assert.That(world.Speed, Is.EqualTo(1));
            Assert.That(world.CaptureWorld().Agents, Is.EqualTo(initial.Agents));
            Assert.That(world.VisualCount, Is.EqualTo(16));
            Assert.That(visual.localPosition, Is.EqualTo(R6World.ToGround(initial.Agents[0].Position, R6World.SceneScale)));
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator NearbyProbeResolvesAgentIdAndTogglesExistingRenewalCommand()
        {
            var world = Object.FindAnyObjectByType<R6World>();
            var observer = Object.FindAnyObjectByType<R6Observer>();
            Assert.That(world.TryGetAgentVisual(1, out var agent), Is.True);
            Assert.That(world.Inspect(new Ray(agent.position + Vector3.up * 3f, Vector3.down)), Is.True);
            Assert.That(world.SelectedAgentId, Is.EqualTo(1));
            Assert.That(world.ToggleInspectedRenewal(), Is.False);

            var food = world.CaptureWorld().FoodSources[0];
            var site = R6World.ToGround(food.Position, R6World.SceneScale);
            observer.transform.position = site + Vector3.back * 3f;
            Assert.That(world.Inspect(new Ray(site + Vector3.up * 3f, Vector3.down)), Is.True);
            Assert.That(world.ToggleInspectedRenewal(), Is.True);
            Assert.That(world.CaptureWorld().SourceOperations[0].Suspended, Is.True);
            Assert.That(world.DepleteInspectedSite(), Is.True);
            Assert.That(world.CaptureWorld().FoodSources[0].Quantity, Is.Zero);
            Assert.That(world.ToggleInspectedRenewal(), Is.True);
            Assert.That(world.CaptureWorld().SourceOperations[0].Suspended, Is.False);
            Assert.That(world.CaptureWorld().VerifyConservation(out _, out _), Is.True);
            world.ResetWorld();
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }
    }
}
