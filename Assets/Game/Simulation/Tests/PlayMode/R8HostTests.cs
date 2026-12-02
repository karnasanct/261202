using System;
using System.Collections;
using System.IO;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class R8HostTests
    {
        [UnityTest]
        public IEnumerator SceneHostRunsDetachedAndRestoresBothPresenceStatesFromDisk()
        {
            yield return SceneManager.LoadSceneAsync("Assets/Game/Simulation/Scenes/R8_World.unity");
            var host = Object.FindAnyObjectByType<R8Host>();
            var presentation = Object.FindAnyObjectByType<R6World>();
            var player = Object.FindAnyObjectByType<R7Player>();
            Assert.That(host.Runtime.Speed, Is.EqualTo(1));
            Assert.That(host.Runtime.IsRunning, Is.True);
            Assert.That(host.World.IsTravelerPresent, Is.True);

            string path = Path.Combine(Application.temporaryCachePath, "R8-" + Guid.NewGuid().ToString("N") + ".slot");
            try
            {
                Assert.That(host.SaveTo(path), Is.True, host.Feedback);
                var present = File.ReadAllBytes(path);
                Assert.That(host.World.TryDepart(out _), Is.True);
                yield return null;
                Assert.That(presentation.CaptureWorld().Agents, Has.Count.EqualTo(8));
                Assert.That(player.EatSelected(), Is.False);
                var frozen = player.State;
                long departedAt = host.World.Tick;
                presentation.enabled = false;
                player.gameObject.SetActive(false);
                yield return new WaitForSecondsRealtime(0.35f);
                Assert.That(host.World.Tick, Is.GreaterThan(departedAt));
                Assert.That(host.World.Player, Is.EqualTo(frozen));
                Assert.That(host.SaveTo(path), Is.True, host.Feedback);
                Assert.That(File.ReadAllBytes(path + ".bak"), Is.EqualTo(present));
                var absent = File.ReadAllBytes(path);
                Assert.That(host.SaveTo(Application.temporaryCachePath), Is.False, host.Feedback);
                Assert.That(File.ReadAllBytes(path), Is.EqualTo(absent));
                var previousWorld = host.World;
                Assert.That(host.LoadFrom(path), Is.True, host.Feedback);
                Assert.That(host.World, Is.Not.SameAs(previousWorld));
                Assert.That(host.World.CaptureSave(), Is.EqualTo(absent));
                Assert.That(host.World.Player, Is.EqualTo(frozen));
                Assert.That(host.LoadFrom(path + ".bak"), Is.True, host.Feedback);
                Assert.That(host.World.CaptureSave(), Is.EqualTo(present));
                Assert.That(host.World.IsTravelerPresent, Is.True);

                previousWorld = host.World;
                File.WriteAllBytes(path, new byte[] { 1, 2 });
                Assert.That(host.LoadFrom(path), Is.False, host.Feedback);
                Assert.That(host.World, Is.SameAs(previousWorld));
                player.gameObject.SetActive(true);
                presentation.enabled = true;
                yield return null;
                Assert.That(presentation.CaptureWorld().Agents, Has.Count.EqualTo(9));
                Assert.That(presentation.VisualCount, Is.EqualTo(16));
                Assert.That(presentation.CaptureWorld().VerifyConservation(out _, out _), Is.True);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                File.Delete(path);
                File.Delete(path + ".bak");
            }
        }
    }
}
