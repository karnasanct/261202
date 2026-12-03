using System.Collections;
using System.IO;
using System.Linq;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class R9SocialSceneTests
    {
        [UnityTest]
        public IEnumerator TurnAndPressRoutesToNewPeerAndRevalidatesAnExpiredOfferAtTheTick()
        {
            yield return SceneManager.LoadSceneAsync("Assets/Game/Simulation/Scenes/R9_World.unity");
            var host = Object.FindAnyObjectByType<R8Host>();
            var player = Object.FindAnyObjectByType<R7Player>();
            var world = SimulationWorld.CreateSocial(npcCount: 0);
            world.SetFoodSources();
            world.SetFuelSources();
            world.SetRestLocations();
            world.RegisterAgent(2, new WorldPosition(28, 31));
            world.RegisterAgent(3, new WorldPosition(32, 27), AgentNeeds.Default, AgentWeights.Default,
                22, new AgentInventory(3, 0), AgentSkills.Default);
            world.PublishOffer(2, ResourceKind.Food, 1, ResourceKind.Fuel, 1);
            var east = world.PublishOffer(3, ResourceKind.Food, 1, ResourceKind.Fuel, 1, lifetimeTicks: 1);
            LoadPausedFixture(host, world);
            world = host.World;
            player.transform.rotation = Quaternion.identity;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                Cursor.lockState = CursorLockMode.None;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab));
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(0, -60) });
                yield return null;
                yield return null;
                Assert.That(ContextStartsWith("NPC 02"), Is.True);
                Assert.That(world.Tick, Is.Zero);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.N));
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(750, 0) });
                yield return null;
                yield return null;
                Assert.That(world.Tick, Is.Zero);
                Assert.That(ContextStartsWith("NPC 03"), Is.True);
                Assert.That(world.DirectedRelationshipCount, Is.Zero);
                Assert.That(host.Runtime.StepOnce(), Is.True);
                Assert.That(world.GetPlayerHistory().Any(entry => entry.Command == PlayerCommand.Refuse &&
                    entry.Target == 3 && entry.Offer == east.OfferId), Is.True);
                Assert.That(world.GetRelationship(3, world.HumanPlayerId).RecentEvidence.Single().Outcome,
                    Is.EqualTo(SocialExperience.Declined));
                Assert.That(world.GetRelationship(2, world.HumanPlayerId), Is.Null);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Y));
                yield return null;
                yield return null;
                Assert.That(world.Tick, Is.EqualTo(1));
                Assert.That(host.Runtime.StepOnce(), Is.True);
                Assert.That(world.GetPlayerHistory().Last(), Is.EqualTo(
                    (2L, PlayerCommand.Accept, 3, east.OfferId, "Offer expired or changed.")));
                Assert.That(world.Player.Inventory, Is.EqualTo(new AgentInventory(1, 1)));

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.B));
                yield return null;
                yield return null;
                Assert.That(world.Tick, Is.EqualTo(2));
                Assert.That(world.SocialFeedback, Is.Empty);
                Assert.That(host.Runtime.StepOnce(), Is.True);
                Assert.That(world.GetPlayerHistory().Any(entry =>
                    entry.Command == PlayerCommand.RequestHelp && entry.Target == 3), Is.True);
                Assert.That(world.GetSnapshot().VerifyConservation(out _, out _), Is.True);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
                Cursor.lockState = CursorLockMode.None;
            }
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator ReleasingMovementAndPressingDepartureInTheSameFrameUsesCurrentInput()
        {
            yield return SceneManager.LoadSceneAsync("Assets/Game/Simulation/Scenes/R9_World.unity");
            var host = Object.FindAnyObjectByType<R8Host>();
            host.Runtime.Pause();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                Cursor.lockState = CursorLockMode.None;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab, Key.W));
                yield return null;
                yield return null;
                Assert.That(host.World.TryDepart(out _), Is.False, "The held key must reach the movement path.");
                long before = host.World.Tick;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.L));
                yield return null;
                yield return null;
                Assert.That(host.World.IsTravelerPresent, Is.False);
                Assert.That(host.World.Tick, Is.EqualTo(before));
                Assert.That(host.World.GetSnapshot().VerifyConservation(out _, out _), Is.True);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                Cursor.lockState = CursorLockMode.None;
            }
            LogAssert.NoUnexpectedReceived();
        }

        private static bool ContextStartsWith(string prefix) =>
            Object.FindObjectsByType<TMP_Text>().Any(label => label.text.StartsWith(prefix));

        private static void LoadPausedFixture(R8Host host, SimulationWorld world)
        {
            string path = Path.Combine(Application.temporaryCachePath, $"R9-input-{System.Guid.NewGuid():N}.slot");
            try
            {
                File.WriteAllBytes(path, world.CaptureSave());
                Assert.That(host.LoadFrom(path), Is.True, host.Feedback);
                host.Runtime.Pause();
            }
            finally
            {
                File.Delete(path);
            }
        }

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

                host.Runtime.Pause();
                Assert.That(host.SaveTo(path), Is.True, host.Feedback);
                byte[] current = File.ReadAllBytes(path);
                Assert.That(current[4], Is.EqualTo(4));
                Assert.That(File.ReadAllBytes(path + ".bak"), Is.EqualTo(contents));
                var attached = host.World;
                current[current.Length - 1] ^= 1;
                File.WriteAllBytes(path, current);
                Assert.That(host.LoadFrom(path), Is.False);
                Assert.That(host.World, Is.SameAs(attached));
                Assert.That(host.LoadFrom(path + ".bak"), Is.True, host.Feedback);
                Assert.That(host.World.SocialEnabled, Is.True);
                Assert.That(host.World.Tick, Is.EqualTo(1));
            }
            finally
            {
                File.Delete(path);
                File.Delete(path + ".bak");
            }
            LogAssert.NoUnexpectedReceived();
        }
    }
}
