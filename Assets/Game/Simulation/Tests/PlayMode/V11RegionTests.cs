using System.Collections;
using Game.Simulation.Unity;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class V11RegionTests
    {
        [UnitySetUp]
        public IEnumerator LoadRegion()
        {
            yield return SceneManager.LoadSceneAsync(V11Observer.ScenePath, LoadSceneMode.Single);
            yield return null;
        }

        [Test]
        public void TerrainOccludesTheEntranceUntilTheFinalApproach()
        {
            var terrain = Terrain.activeTerrain;
            Assert.That(terrain, Is.Not.Null);
            Vector3 lintel = V11Layout.At(V11Layout.Portal,
                terrain.SampleHeight(V11Layout.At(V11Layout.Portal, 0f)) + 2.43f);
            Vector3 opening = lintel - 0.53f * Vector3.up;
            Vector3 threshold = lintel - 2.23f * Vector3.up;

            Assert.That(Blocked(terrain, V11Layout.Square.center, lintel), Is.True);
            Assert.That(Blocked(terrain, V11Layout.Dungeon[0], lintel), Is.True);
            Assert.That(Blocked(terrain, V11Layout.BeforePortal(105), lintel), Is.True);
            Assert.That(Blocked(terrain, V11Layout.BeforePortal(78), opening), Is.False);
            Assert.That(Blocked(terrain, V11Layout.BeforePortal(28), threshold), Is.False);
        }

        [Test]
        public void RiverIsContinuousWithPhysicalBedAndClearBridgeApproaches()
        {
            var terrain = Terrain.activeTerrain;
            for (int z = 0; z <= 2000; z += 20)
            {
                float center = V11Layout.RiverX(z);
                float water = V11Layout.WaterY(z);
                Assert.That(terrain.SampleHeight(new Vector3(center, 0, z)), Is.LessThan(water - 1.65f));
                Assert.That(terrain.SampleHeight(new Vector3(center - 13f, 0, z)), Is.GreaterThan(water));
                Assert.That(terrain.SampleHeight(new Vector3(center + 13f, 0, z)), Is.GreaterThan(water));
                if (z > 0)
                    Assert.That(water, Is.GreaterThan(V11Layout.WaterY(z - 20)));
            }

            float previous = float.NaN;
            for (float x = V11Layout.BridgeX - 24f; x <= V11Layout.BridgeX + 24f; x += 0.25f)
            {
                Assert.That(Physics.Raycast(new Vector3(x, 100, V11Layout.CrossingZ), Vector3.down,
                    out var hit, 110), Is.True);
                if (!float.IsNaN(previous))
                    Assert.That(Mathf.Abs(hit.point.y - previous), Is.LessThan(0.23f), "Crossing seam at " + x);
                if (Mathf.Abs(x - V11Layout.BridgeX) < 16f)
                {
                    Assert.That(hit.collider.name, Is.EqualTo("Deck"));
                    Assert.That(hit.point.y, Is.EqualTo(V11Layout.BridgeY).Within(0.03f));
                }
                Assert.That(Physics.CheckCapsule(hit.point + 0.45f * Vector3.up, hit.point + 1.5f * Vector3.up,
                    0.28f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.False);
                previous = hit.point.y;
            }
        }

        [Test]
        public void TerrainAndHumanScaleClearanceAreContinuousAlongBothRoutes()
        {
            var collider = Terrain.activeTerrain.GetComponent<TerrainCollider>();
            foreach (var route in new[] { V11Layout.Dungeon, V11Layout.Trade })
            for (int i = 1; i < route.Count; ++i)
            {
                Vector2 start = route[i - 1];
                Vector2 end = route[i];
                Vector2 direction = (end - start).normalized;
                Vector2 offset = new Vector2(-direction.y, direction.x) * 2f;
                int samples = Mathf.CeilToInt(Vector2.Distance(start, end) / 4f);
                for (int j = 0; j <= samples; ++j)
                {
                    Vector2 position = Vector2.Lerp(start, end, (float)j / samples);
                    if (Vector2.Distance(position, V11Layout.Portal) < 4f)
                        continue;
                    foreach (var point in new[] { position, position + offset, position - offset })
                    {
                        Assert.That(collider.Raycast(new Ray(V11Layout.At(point, 160), Vector3.down),
                            out var hit, 165), Is.True, "Missing ground at " + point);
                        Assert.That(Vector3.Angle(hit.normal, Vector3.up), Is.LessThan(25f), point.ToString());
                        Assert.That(Physics.CheckCapsule(hit.point + 0.48f * Vector3.up,
                            hit.point + 1.53f * Vector3.up, 0.28f, Physics.DefaultRaycastLayers,
                            QueryTriggerInteraction.Ignore), Is.False, "Clearance at " + point);
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator KeyboardWaypointsAndWalkingUseGroundedHumanScaleObserver()
        {
            var observer = Object.FindAnyObjectByType<V11Observer>();
            Assert.That(observer.ViewCamera, Is.SameAs(Camera.main));
            Assert.That(observer.ViewCamera.transform.localPosition.y, Is.EqualTo(1.65f));
            var controller = observer.GetComponent<CharacterController>();
            Assert.That(controller.height, Is.EqualTo(1.8f));

            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit5));
                yield return null;
                yield return null;
                Assert.That(observer.transform.position.x, Is.EqualTo(V11Layout.BridgeX + 23f).Within(0.5f));
                Assert.That(Vector3.Dot(observer.transform.forward, Vector3.left), Is.GreaterThan(0.99f));

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab));
                yield return null;
                yield return null;
                Assert.That(observer.InputCaptured, Is.True);
                float xBefore = observer.transform.position.x;
                float time = Time.realtimeSinceStartup;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return new WaitForSecondsRealtime(0.9f);
                float elapsed = Time.realtimeSinceStartup - time;
                Assert.That(xBefore - observer.transform.position.x,
                    Is.EqualTo(1.4f * elapsed).Within(0.35f));
                Assert.That(controller.isGrounded, Is.True);
                Assert.That(Mathf.Abs(observer.transform.position.z - V11Layout.CrossingZ), Is.LessThan(0.15f));

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                yield return null;
                yield return null;
                Assert.That(observer.InputCaptured, Is.False);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }
        }

        private static bool Blocked(Terrain terrain, Vector2 origin, Vector3 target)
        {
            Vector3 eye = V11Layout.At(origin, terrain.SampleHeight(V11Layout.At(origin, 0f)) + 1.65f);
            Vector3 delta = target - eye;
            return terrain.GetComponent<TerrainCollider>().Raycast(new Ray(eye, delta.normalized),
                out _, delta.magnitude);
        }
    }
}
