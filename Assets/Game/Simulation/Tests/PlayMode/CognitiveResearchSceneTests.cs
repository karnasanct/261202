using System.Collections;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class CognitiveResearchSceneTests
    {
        private const string LocalReasoningFlag = "R10_LLM_ENABLED";
        private string previousLocalReasoningFlag;

        [SetUp]
        public void UseAdaptiveResearchMode()
        {
            previousLocalReasoningFlag = System.Environment.GetEnvironmentVariable(LocalReasoningFlag);
            System.Environment.SetEnvironmentVariable(LocalReasoningFlag, "0");
        }

        [TearDown]
        public void RestoreLocalReasoningSetting()
        {
            System.Environment.SetEnvironmentVariable(LocalReasoningFlag, previousLocalReasoningFlag);
        }

        [UnityTest]
        public IEnumerator ResearchInspectorReadsAnyResidentWithoutChangingSimulation()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/Game/Simulation/Scenes/R10_CognitiveResearch.unity", new LoadSceneParameters(LoadSceneMode.Single));
            var host = Object.FindAnyObjectByType<R8Host>();
            var inspector = Object.FindAnyObjectByType<CognitiveResearchInspector>(FindObjectsInactive.Include);
            Assert.That(host.World.ResearchMode, Is.EqualTo(CognitiveResearchMode.Adaptive));
            Assert.That(host.SavePath.Replace('\\', '/'), Does.EndWith("/R10Adaptive/world.slot"));
            Assert.That(host.Runtime.Speed, Is.EqualTo(1));
            Assert.That(host.World.TicksPerSecond, Is.EqualTo(10));
            Assert.That(Object.FindObjectsByType<ResidentPresentation>(), Has.Length.EqualTo(50));
            host.Runtime.Pause();
            host.Runtime.StepOnce();
            var before = host.World.CaptureSave();
            var input = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(input, new KeyboardState(Key.F3));
                yield return null;
                yield return null;
                Assert.That(inspector.gameObject.activeInHierarchy, Is.True);
                Assert.That(inspector.KoreanFontReady, Is.True);
                Assert.That(inspector.DisplayText, Does.Contain("NPC 01").And.Contain("인지 관측소").And.Contain("최근 판단"));
                var residentOneRows = host.Observatory.Rows(1).Count;
                Assert.That(host.Observatory.ResidentCoverage, Is.EqualTo(50));
                InputSystem.QueueStateEvent(input, new KeyboardState(Key.PageDown, Key.Digit5, Key.W, Key.E, Key.L));
                yield return null;
                yield return null;
                Assert.That(inspector.DisplayText, Does.Contain("NPC 50").And.Contain("[5 LLM 통신]").And.Contain("LLM 꺼짐"));
                Assert.That(host.Observatory.Rows(1).Count, Is.EqualTo(residentOneRows));
                Assert.That(host.World.CaptureSave(), Is.EqualTo(before));
                InputSystem.QueueStateEvent(input, new KeyboardState(Key.F3));
                yield return null;
                yield return null;
                Assert.That(inspector.gameObject.activeInHierarchy, Is.False);
            }
            finally
            {
                InputSystem.RemoveDevice(input);
                Cursor.lockState = CursorLockMode.None;
            }
            host.Runtime.Run();
            long ticksBefore = host.World.Tick;
            long maxBacklog = 0;
            double start = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble - start < 4)
            {
                yield return null;
                maxBacklog = System.Math.Max(maxBacklog, host.Runtime.Backlog);
            }
            double elapsed = Time.realtimeSinceStartupAsDouble - start;
            TestContext.WriteLine($"R10 50-resident Editor @ 1x: {host.World.Tick - ticksBefore} ticks in {elapsed:F3} s, peak backlog {maxBacklog}.");
            Assert.That(host.World.Tick - ticksBefore, Is.InRange(36L, 45L));
            Assert.That(host.World.GetSnapshot().VerifyConservation(out _, out _), Is.True);
            LogAssert.NoUnexpectedReceived();
#else
            Assert.Ignore("The opt-in research scene is an Editor research asset.");
            yield break;
#endif
        }
    }
}
