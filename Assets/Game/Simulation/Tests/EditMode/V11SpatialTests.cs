using System;
using System.Linq;
using Game.Simulation.Editor;
using Game.Simulation.Unity;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Game.Simulation.Tests.EditMode
{
    public sealed class V11SpatialTests
    {
        [Test]
        public void RegionUsesApprovedMeterBoundsAndConnectedAnchors()
        {
            Assert.That(V11Layout.Region, Is.EqualTo(new Rect(0, 0, 2000, 2000)));
            Assert.That(V11Layout.Square, Is.EqualTo(new Rect(482, 682, 36, 36)));
            Assert.That(V11Layout.MainBuilt, Is.EqualTo(new Rect(335, 525, 330, 350)));
            Assert.That(V11Layout.MainLiving, Is.EqualTo(new Rect(150, 350, 700, 700)));
            Assert.That(V11Layout.NeighborBuilt, Is.EqualTo(new Rect(1650, 900, 200, 200)));
            Assert.That(V11Layout.NeighborCenter, Is.EqualTo(new Vector2(1750, 1000)));
            CollectionAssert.AreEqual(new[]
            {
                new Vector2(500, 875), new Vector2(520, 1000), new Vector2(570, 1110),
                new Vector2(600, 1220), new Vector2(650, 1320),
            }, V11Layout.Dungeon);
            CollectionAssert.AreEqual(new[]
            {
                new Vector2(665, 700), new Vector2(850, 650), new Vector2(1050, 560),
                new Vector2(1200, 780), new Vector2(1400, 800), new Vector2(1550, 1000),
                new Vector2(1650, 1000),
            }, V11Layout.Trade);
            Assert.That(V11Layout.RoadWidth, Is.EqualTo(5f));
            Assert.That(V11Layout.NorthRoad.Last(), Is.EqualTo(V11Layout.Dungeon[0]));
            Assert.That(V11Layout.Roads[1].Last(), Is.EqualTo(V11Layout.Trade[0]));
            Assert.That(V11Layout.Roads[6][0], Is.EqualTo(V11Layout.Trade.Last()));
            Assert.That(V11Layout.Roads.SelectMany(road => road)
                .All(point => V11Layout.Region.Contains(point)), Is.True);
        }

        [Test]
        public void BakedTerrainMatchesSurveyAndBothRouteGradesAreWalkable()
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(V11SceneBuilder.TerrainPath);
            Assert.That(data, Is.Not.Null);
            Assert.That(data.size, Is.EqualTo(new Vector3(2000, 180, 2000)));
            Assert.That(data.heightmapResolution, Is.EqualTo(1025));
            var temporary = Terrain.CreateTerrainGameObject(data);
            try
            {
                var terrain = temporary.GetComponent<Terrain>();
                var dungeon = V11Survey.Measure(terrain, V11Layout.Dungeon);
                var trade = V11Survey.Measure(terrain, V11Layout.Trade);
                Assert.That(dungeon.Horizontal, Is.EqualTo(473.241f).Within(0.01f));
                Assert.That(trade.Horizontal, Is.EqualTo(1228.223f).Within(0.01f));
                Assert.That(dungeon.Walking, Is.GreaterThan(dungeon.Horizontal));
                Assert.That(trade.Walking, Is.GreaterThan(trade.Horizontal));
                Assert.That(dungeon.MaximumGrade, Is.LessThan(21f));
                Assert.That(trade.MaximumGrade, Is.LessThan(8f));
                Assert.That(dungeon.MaximumEdgeGrade, Is.LessThan(23f));
                Assert.That(trade.MaximumEdgeGrade, Is.LessThan(9f));
                Assert.That(dungeon.MaximumCrossfall, Is.LessThan(15f));
                Assert.That(trade.MaximumCrossfall, Is.LessThan(8f));

                foreach (var point in V11Layout.Roads.SelectMany(road => road))
                    Assert.That(V11Survey.SurfaceY(terrain, point),
                        Is.EqualTo(V11Layout.GroundHeight(point.x, point.y)).Within(0.15f), point.ToString());
            }
            finally
            {
                Object.DestroyImmediate(temporary);
            }
        }

        [Test]
        public void SceneBuilderReproducesHierarchyAndSharedAssetBindings()
        {
            var saved = EditorSceneManager.OpenPreviewScene(V11Observer.ScenePath);
            var scratch = EditorSceneManager.NewPreviewScene();
            try
            {
                var originals = Describe(saved);
                V11SceneBuilder.AssembleFromAssets(scratch);
                CollectionAssert.AreEqual(originals, Describe(scratch));
                Assert.That(EditorBuildSettings.scenes.Count(scene =>
                    scene.enabled && scene.path == V11Observer.ScenePath), Is.EqualTo(1));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scratch);
                EditorSceneManager.ClosePreviewScene(saved);
            }
        }

        private static string[] Describe(Scene scene) => scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
            .Select(DescribeNode)
            .OrderBy(line => line, StringComparer.Ordinal).ToArray();

        private static string DescribeNode(Transform node)
        {
            // A screen-space Canvas derives its root transform from the current Game view size.
            string position = node.localPosition.ToString("F3");
            string rotation = node.localRotation.eulerAngles.ToString("F3");
            string scale = node.localScale.ToString("F3");
            if (node is RectTransform rectangle && rectangle.parent == null)
            {
                position = "Canvas";
                rotation = "";
                scale = "";
            }
            else if (node is RectTransform child)
            {
                position = $"{child.anchorMin:F3}|{child.anchorMax:F3}|{child.offsetMin:F3}|{child.offsetMax:F3}";
            }
            string components = string.Join(",", node.GetComponents<Component>().Select(item => item.GetType().Name));
            string terrainAsset = node.TryGetComponent<Terrain>(out var terrain)
                ? AssetDatabase.GetAssetPath(terrain.terrainData) : "";
            string materialAsset = node.TryGetComponent<MeshRenderer>(out var renderer)
                ? AssetDatabase.GetAssetPath(renderer.sharedMaterial) : "";
            return $"{node.name}|{position}|{rotation}|{scale}|{components}|{terrainAsset}|{materialAsset}";
        }
    }
}
