using System;
using System.IO;
using System.Linq;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.Simulation.Editor
{
    public static class CognitiveResearchSceneBuilder
    {
        public const string ScenePath = "Assets/Game/Simulation/Scenes/R10_CognitiveResearch.unity";

        [MenuItem("Game/Simulation/Settlement/Open R10 Cognitive Research")]
        public static void Compose()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Save open scene edits before composing the R10 scene.");

            if (!File.Exists(ScenePath) && !AssetDatabase.CopyAsset(LivingSettlementBuilder.ScenePath, ScenePath))
                throw new IOException("Could not copy the living settlement for research.");
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(root => root.GetComponent<R8Host>()).Single(item => item != null);
            var player = roots.Select(root => root.GetComponent<R7Player>()).Single(item => item != null);
            var canvas = roots.Select(root => root.GetComponentInChildren<Canvas>())
                .First(item => item != null && item.renderMode == RenderMode.ScreenSpaceOverlay);
            var playerSettings = new SerializedObject(player);
            var inspectorProperty = playerSettings.FindProperty("cognitiveInspector");
            if (inspectorProperty.objectReferenceValue != null)
                return;

            var status = (TMP_Text)playerSettings.FindProperty("status").objectReferenceValue;
            var label = R6SceneBuilder.Panel((RectTransform)canvas.transform, status.font, "Cognitive Research",
                Vector2.one, new Vector2(-20, -20), new Vector2(690, 516), 17);
            label.raycastTarget = false;
            var panel = label.transform.parent.gameObject;
            var inspector = panel.AddComponent<CognitiveResearchInspector>();
            var inspectorSettings = new SerializedObject(inspector);
            inspectorSettings.FindProperty("label").objectReferenceValue = label;
            inspectorSettings.ApplyModifiedPropertiesWithoutUndo();
            panel.SetActive(false);

            inspectorProperty.objectReferenceValue = inspector;
            playerSettings.ApplyModifiedPropertiesWithoutUndo();
            var hostSettings = new SerializedObject(host);
            hostSettings.FindProperty("cognitiveResearch").intValue = (int)CognitiveResearchMode.Adaptive;
            hostSettings.ApplyModifiedPropertiesWithoutUndo();
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("Could not save the R10 research scene.");
        }
    }
}
