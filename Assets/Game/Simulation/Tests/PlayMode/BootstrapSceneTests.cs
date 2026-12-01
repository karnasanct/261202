using System.Collections;
using Game.Simulation.Unity;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class BootstrapSceneTests
    {
        [UnityTest]
        public IEnumerator BootstrapSceneStartsWithOneCameraAndVisibleIndicator()
        {
            const string scenePath = "Assets/Game/Simulation/Scenes/R0_Bootstrap.unity";
            var startup = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single);
            Assert.That(startup, Is.Not.Null);
            yield return startup;
            yield return null;

            var scene = SceneManager.GetActiveScene();
            Assert.That(scene.path, Is.EqualTo(scenePath));
            Assert.That(Camera.allCamerasCount, Is.EqualTo(1));
            var camera = Camera.main;
            Assert.That(camera, Is.Not.Null);

            var indicators = Object.FindObjectsByType<BootstrapIndicator>();
            Assert.That(indicators, Has.Length.EqualTo(1));
            var indicator = indicators[0];
            Assert.That(indicator.gameObject.name, Is.EqualTo("R0.1 Bootstrap Indicator"));
            Assert.That(indicator.SceneName, Is.EqualTo(scene.name));

            var renderer = indicator.GetComponent<MeshRenderer>();
            Assert.That(renderer, Is.Not.Null);
            Assert.That(renderer.enabled, Is.True);
            Assert.That(renderer.sharedMaterial, Is.Not.Null);
            Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo("Universal Render Pipeline/Unlit"));
            Assert.That(GeometryUtility.TestPlanesAABB(
                GeometryUtility.CalculateFrustumPlanes(camera), renderer.bounds), Is.True);
            LogAssert.NoUnexpectedReceived();
        }
    }
}
