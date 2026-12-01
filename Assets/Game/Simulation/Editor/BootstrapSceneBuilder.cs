using System;
using System.Linq;
using Game.Simulation.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Simulation.Editor
{
    public static class BootstrapSceneBuilder
    {
        private const string SimulationFolder = "Assets/Game/Simulation";
        private const string SceneFolder = SimulationFolder + "/Scenes";
        private const string MaterialPath = SceneFolder + "/BootstrapIndicator.mat";

        [MenuItem("Game/Simulation/Rebuild R0 Bootstrap Scene")]
        private static void RebuildFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                Build();
        }

        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(SceneFolder))
                AssetDatabase.CreateFolder(SimulationFolder, "Scenes");

            var material = GetIndicatorMaterial();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cameraObject = new GameObject("Main Camera", typeof(Camera));
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(0f, 0f, -8f);
            var camera = cameraObject.GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 3f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.045f, 0.065f, 0.10f);

            var marker = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.DestroyImmediate(marker.GetComponent<Collider>());
            var indicator = marker.AddComponent<BootstrapIndicator>();
            marker.name = indicator.IndicatorName;
            marker.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            marker.transform.localScale = Vector3.one * 1.5f;
            marker.GetComponent<MeshRenderer>().sharedMaterial = material;

            string scenePath = SceneFolder + "/" + indicator.SceneName + ".unity";
            if (!EditorSceneManager.SaveScene(scene, scenePath))
                throw new InvalidOperationException("Could not save " + scenePath);

            var buildScenes = EditorBuildSettings.scenes;
            var registeredScene = buildScenes.FirstOrDefault(entry => entry.path == scenePath);
            if (registeredScene == null)
            {
                EditorBuildSettings.scenes = buildScenes
                    .Append(new EditorBuildSettingsScene(scenePath, true)).ToArray();
            }
            else if (!registeredScene.enabled)
            {
                registeredScene.enabled = true;
                EditorBuildSettings.scenes = buildScenes;
            }

            AssetDatabase.SaveAssets();
        }

        private static Material GetIndicatorMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                throw new InvalidOperationException("The URP Unlit shader is unavailable.");

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }

            material.shader = shader;
            material.SetColor("_BaseColor", new Color(0.18f, 0.84f, 0.72f));
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
