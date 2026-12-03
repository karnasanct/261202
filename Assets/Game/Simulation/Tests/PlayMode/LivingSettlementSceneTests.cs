using System.Collections;
using System.Linq;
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
    public sealed class LivingSettlementSceneTests
    {
        [UnityTest]
        public IEnumerator NpcExperienceUsesEmbodiedResidentsWithoutSendingCommands()
        {
            yield return SceneManager.LoadSceneAsync("Assets/Game/Simulation/Scenes/V1_LivingSettlement.unity");
            var host = Object.FindAnyObjectByType<R8Host>();
            var world = host.World;
            var player = Object.FindAnyObjectByType<R7Player>();
            var residents = Object.FindObjectsByType<ResidentPresentation>();
            Assert.That(residents, Has.Length.EqualTo(50));
            Assert.That(residents.Select(item => item.SourceKind).Distinct().Count(), Is.EqualTo(2));
            TestContext.WriteLine(string.Join(", ", residents.GroupBy(item => item.SourceKind)
                .Select(group => $"{group.Key}: {group.Count()}")));
            Assert.That(residents.All(item =>
            {
                var animator = item.GetComponentInChildren<Animator>();
                return animator.avatar.isHuman && animator.avatar.isValid && !animator.applyRootMotion;
            }), Is.True);
            host.Runtime.Pause();
            byte[] before = world.CaptureSave();
            var input = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(input, new KeyboardState(Key.F3));
                yield return null;
                yield return null;
                Assert.That(player.ExperiencedNpc, Is.EqualTo(1));
                InputSystem.QueueStateEvent(input, new KeyboardState(Key.W, Key.LeftShift, Key.E, Key.X, Key.L, Key.I, Key.PageUp));
                yield return null;
                yield return null;
                Assert.That(player.ExperiencedNpc, Is.EqualTo(2));
                Assert.That(world.IsTravelerPresent, Is.True);
                Assert.That(player.InventoryOpen, Is.False);
                Assert.That(world.CaptureSave(), Is.EqualTo(before));
                var scenario = SettlementScenario.Read(UnityEngine.Resources.FindObjectsOfTypeAll<TextAsset>()
                    .Single(asset => asset.name == "V1_LivingSettlementNavigation").bytes);
                var control = SimulationWorld.RestoreSave(before, scenario);
                for (int i = 0; i < 15; ++i)
                {
                    host.Runtime.StepOnce();
                    control.Step();
                    yield return null;
                }
                Assert.That(world.CaptureSave(), Is.EqualTo(control.CaptureSave()));
                Assert.That(residents.Any(resident => resident.RealizedSpeed > 0.1f && resident.Motion == "Walk"), Is.True);
                Assert.That(residents.Where(resident => resident.RealizedSpeed == 0).All(resident =>
                    resident.Motion == "Idle" || resident.Motion == "Gather"), Is.True);
                InputSystem.QueueStateEvent(input, new KeyboardState(Key.F3));
                yield return null;
                yield return null;
                Assert.That(player.ExperiencedNpc, Is.Zero);
                Assert.That(world.Player.Position, Is.EqualTo(control.Player.Position));
                Assert.That(world.TryDepart(out _), Is.True);
                yield return null;
                InputSystem.QueueStateEvent(input, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(input, new KeyboardState(Key.F3));
                yield return null;
                yield return null;
                Assert.That(player.ExperiencedNpc, Is.Positive);
                InputSystem.QueueStateEvent(input, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(input, new KeyboardState(Key.F3));
                yield return null;
                yield return null;
                Assert.That(player.ExperiencedNpc, Is.Zero);
                Assert.That(world.IsTravelerPresent, Is.False);
            }
            finally
            {
                InputSystem.RemoveDevice(input);
                Cursor.lockState = CursorLockMode.None;
            }
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator FiftyResidentPresentationFrameAndCoreSample()
        {
            yield return SceneManager.LoadSceneAsync("Assets/Game/Simulation/Scenes/V1_LivingSettlement.unity");
            var host = Object.FindAnyObjectByType<R8Host>();
            var residents = Object.FindObjectsByType<ResidentPresentation>();
            Assert.That(residents, Has.Length.EqualTo(50));
            yield return new WaitForSecondsRealtime(1f);
            var frames = new System.Collections.Generic.List<float>();
            double start = Time.realtimeSinceStartupAsDouble;
            long initialTick = host.World.Tick, backlog = 0;
            while (Time.realtimeSinceStartupAsDouble - start < 10)
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000);
                backlog = System.Math.Max(backlog, host.Runtime.Backlog);
            }
            frames.Sort();
            TestContext.WriteLine($"Animated Editor 1x: {frames.Count} frames, median {frames[frames.Count / 2]:F3} ms, " +
                $"P95 {frames[(int)System.Math.Ceiling(frames.Count * 0.95) - 1]:F3} ms, " +
                $"ticks {host.World.Tick - initialTick}, peak backlog {backlog}.");
            var scenario = SettlementScenario.Read(Resources.FindObjectsOfTypeAll<TextAsset>()
                .Single(asset => asset.name == "V1_LivingSettlementNavigation").bytes);
            var clone = SimulationWorld.RestoreSave(host.World.CaptureSave(), scenario);
            var ticks = new double[300];
            var watch = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < ticks.Length; ++i)
            {
                watch.Restart();
                clone.Step();
                watch.Stop();
                ticks[i] = watch.Elapsed.TotalMilliseconds;
            }
            System.Array.Sort(ticks);
            TestContext.WriteLine($"Independent Core replay, 300 ticks: median {ticks[150]:F3} ms, P95 {ticks[284]:F3} ms.");
            Assert.That(clone.GetSnapshot().VerifyConservation(out _, out _), Is.True);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator BuiltSceneRunsWithRealInputAndFiftyIndependentlyEmbodiedResidents()
        {
            yield return SceneManager.LoadSceneAsync("Assets/Game/Simulation/Scenes/V1_LivingSettlement.unity");
            var host = Object.FindAnyObjectByType<R8Host>();
            var presentation = Object.FindAnyObjectByType<R6World>();
            var player = Object.FindAnyObjectByType<R7Player>();
            Assert.That(host.Settlement, Is.True);
            Assert.That(host.SavePath.Replace('\\', '/'), Does.EndWith("/V1Settlement/world.slot"));
            Assert.That(host.World.GetSnapshot().Agents, Has.Count.EqualTo(51));
            Assert.That(Enumerable.Range(1, 50).All(id => presentation.TryGetAgentVisual(id, out _)), Is.True);
            Assert.That(presentation.TryGetAgentVisual(host.World.HumanPlayerId, out _), Is.False);
            Assert.That(host.Runtime.Speed, Is.EqualTo(1));

            float upper = host.World.GetSettlementPose(4).Point.Y;
            Assert.That(upper, Is.GreaterThan(22));
            var input = InputSystem.AddDevice<Keyboard>();
            try
            {
                Cursor.lockState = CursorLockMode.None;
                InputSystem.QueueStateEvent(input, new KeyboardState(Key.Tab, Key.W));
                yield return null;
                yield return null;
                var begin = host.World.Player.Position;
                long tick = host.World.Tick;
                yield return new WaitForSecondsRealtime(0.65f);
                long advanced = host.World.Tick - tick;
                var end = host.World.Player.Position;
                Assert.That(advanced, Is.InRange(4, 11));
                Assert.That((end.Y - begin.Y) / advanced, Is.EqualTo(0.25).Within(0.005));
                TestContext.WriteLine($"Committed walk speed: {(end.Y - begin.Y) * host.World.TicksPerSecond / advanced:F4} m/s.");

                InputSystem.QueueStateEvent(input, new KeyboardState(Key.LeftShift, Key.W, Key.D, Key.F2));
                yield return null;
                yield return null;
                begin = host.World.Player.Position;
                tick = host.World.Tick;
                yield return new WaitForSecondsRealtime(0.65f);
                advanced = host.World.Tick - tick;
                end = host.World.Player.Position;
                double dx = end.X - begin.X, dz = end.Y - begin.Y;
                Assert.That(advanced, Is.InRange(4, 11));
                Assert.That(dx, Is.EqualTo(dz).Within(0.005));
                double runSpeed = System.Math.Sqrt(dx * dx + dz * dz) * host.World.TicksPerSecond / advanced;
                Assert.That(runSpeed, Is.EqualTo(4.5).Within(0.03));
                TestContext.WriteLine($"Committed diagonal run speed: {runSpeed:F4} m/s.");
                InputSystem.QueueStateEvent(input, new KeyboardState(Key.L));
                yield return null;
                yield return null;
                Assert.That(host.World.IsTravelerPresent, Is.False);
                Assert.That(host.World.GetSnapshot().Agents, Has.Count.EqualTo(50));
                InputSystem.QueueStateEvent(input, new KeyboardState(Key.K));
                yield return null;
                yield return null;
                Assert.That(host.World.IsTravelerPresent, Is.True);
                Assert.That(host.World.GetSnapshot().VerifyConservation(out _, out _), Is.True);
                Assert.That(player.ViewCamera.transform.position.y, Is.GreaterThan(18.5f));
            }
            finally
            {
                InputSystem.RemoveDevice(input);
                Cursor.lockState = CursorLockMode.None;
            }
            LogAssert.NoUnexpectedReceived();
        }
    }
}
