using System.Collections;
using System.IO;
using System.Linq;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class R9SocialSceneTests
    {
        [UnityTest]
        public IEnumerator SocialHostContinuesWithResearchOverlayAndResumesTraveler()
        {
            yield return SceneManager.LoadSceneAsync("Assets/Game/Simulation/Scenes/R9_World.unity");
            var host = Object.FindAnyObjectByType<R8Host>();
            var player = Object.FindAnyObjectByType<R7Player>();
            Assert.That(host.Social, Is.True);
            Assert.That(host.World.SocialEnabled, Is.True);
            Assert.That(host.SavePath.Replace('\\', '/'), Does.EndWith("/R9/world.slot"));
            Assert.That(host.World.IsTravelerPresent, Is.True);
            Assert.That(host.World.TryDepart(out _), Is.True);
            long before = host.World.Tick;
            yield return new WaitForSecondsRealtime(0.25f);
            Assert.That(host.World.Tick, Is.GreaterThan(before));
            Assert.That(player.InventoryOpen, Is.False);
            Assert.That(Object.FindObjectsByType<TMP_Text>().Any(label => label.text.Contains("Directed ties")), Is.True);
            Assert.That(host.World.CommunicateHelp(HelpKind.RequestFood, 2), Is.False);
            Assert.That(host.World.TryReturn(out _), Is.True);
            yield return null;
            Assert.That(player.State.Id, Is.EqualTo(9));
            Assert.That(host.World.GetSnapshot().VerifyConservation(out _, out _), Is.True);

            string path = Path.Combine(Application.temporaryCachePath, $"R9-import-{System.Guid.NewGuid():N}.slot");
            try
            {
                var legacy = SimulationWorld.CreatePlayable(-17);
                legacy.Step();
                byte[] contents = legacy.CaptureSave();
                File.WriteAllBytes(path, contents);
                Assert.That(host.LoadFrom(path), Is.True, host.Feedback);
                Assert.That(host.World.SocialEnabled, Is.True);
                Assert.That(host.World.DirectedRelationshipCount, Is.Zero);
                Assert.That(host.World.Tick, Is.EqualTo(1));
                Assert.That(File.ReadAllBytes(path), Is.EqualTo(contents));
            }
            finally
            {
                File.Delete(path);
            }
            LogAssert.NoUnexpectedReceived();
        }
    }
}
