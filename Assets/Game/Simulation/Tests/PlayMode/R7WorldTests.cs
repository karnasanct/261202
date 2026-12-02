using System;
using System.Collections;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class R7WorldTests
    {
        [UnityTest]
        public IEnumerator SceneStartsAtNormalTimeAndPackDoesNotPauseAuthoritativeWorld()
        {
            yield return SceneManager.LoadSceneAsync("Assets/Game/Simulation/Scenes/R7_World.unity");
            var world = Object.FindAnyObjectByType<R6World>();
            var player = Object.FindAnyObjectByType<R7Player>();
            Assert.That(Object.FindAnyObjectByType<R6Observer>(), Is.Null);
            Assert.That(Camera.main, Is.SameAs(player.ViewCamera));
            Assert.That(world.IsRunning, Is.True);
            Assert.That(world.Speed, Is.EqualTo(1));
            Assert.That(world.CaptureWorld().Agents, Has.Count.EqualTo(9));
            Assert.That(player.State.Id, Is.EqualTo(9));
            Assert.That(player.State.Inventory, Is.EqualTo(new AgentInventory(1, 1)));
            Assert.That(player.EatSelected(), Is.False);

            player.ToggleInventory();
            Assert.That(player.InventoryOpen, Is.True);
            Assert.That(player.EatSelected(), Is.True);
            long start = world.Tick;
            world.Advance(TimeSpan.FromSeconds(1));
            world.Advance(TimeSpan.Zero);
            Assert.That(world.Tick, Is.EqualTo(start + 10));
            Assert.That(player.State.Inventory.Food, Is.Zero);
            Assert.That(world.CaptureWorld().VerifyConservation(out _, out _), Is.True);
            world.TogglePlayback();
            world.SetSpeed(5);
            world.ResetWorld();
            Assert.That(world.IsRunning, Is.True);
            Assert.That(world.Speed, Is.EqualTo(1));
            Assert.That(world.Tick, Is.GreaterThanOrEqualTo(start + 10));
            Assert.That(world.DepleteInspectedSite(), Is.False);
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }
    }
}

