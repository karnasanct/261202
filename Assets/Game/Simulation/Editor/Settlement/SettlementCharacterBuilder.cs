using System;
using System.IO;
using System.Linq;
using Game.Simulation.Unity;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Game.Simulation.Editor
{
    public static class SettlementCharacterBuilder
    {
        private const string Output = "Assets/Game/Simulation/Scenes/V1_ResidentPresentation";
        private const string Source = "Assets/ThirdParty/Animations/Kevin Iglesias/Human Animations";

        [MenuItem("Game/Simulation/Settlement/Bind Resident Characters")]
        public static void Bind()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != LivingSettlementBuilder.ScenePath || EditorApplication.isPlayingOrWillChangePlaymode || scene.isDirty)
                throw new InvalidOperationException("Open the saved living settlement in Edit Mode.");
            Directory.CreateDirectory(Output);
            AssetDatabase.Refresh();
            var controller = BuildController();
            var male = BuildResident("male", "M", controller);
            var female = BuildResident("female", "F", controller);
            var presenter = scene.GetRootGameObjects().Select(root => root.GetComponent<R6World>())
                .Single(item => item != null);
            presenter.BindResidentPresentation(male, female);
            EditorUtility.SetDirty(presenter);
            var player = scene.GetRootGameObjects().Select(root => root.GetComponent<R7Player>())
                .Single(item => item != null);
            var controls = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .SingleOrDefault(item => item.name == "Settlement Controls");
            player.BindTravelerControls(controls != null ? controls.gameObject : null);
            EditorUtility.SetDirty(player);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        private static AnimatorController BuildController()
        {
            string path = Output + "/Resident.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path) ??
                AnimatorController.CreateAnimatorControllerAtPath(path);
            if (!controller.parameters.Any(parameter => parameter.name == "Rate"))
                controller.AddParameter("Rate", AnimatorControllerParameterType.Float);
            var machine = controller.layers[0].stateMachine;
            machine.defaultState = WriteState("Idle", "Idles/HumanM@Idle01.fbx", true);
            WriteState("Walk", "Movement/Walk/HumanM@Walk01_Forward.fbx", true);
            WriteState("Run", "Movement/Run/HumanM@Run01_Forward.fbx", true);
            WriteState("Gather", "Work/Gathering/HumanM@Gathering01.fbx", true);
            return controller;

            AnimatorState WriteState(string name, string source, bool loop)
            {
                string clipPath = Source + "/Animations/Male/" + source;
                var motion = AssetDatabase.LoadAllAssetsAtPath(clipPath).OfType<AnimationClip>()
                    .FirstOrDefault(clip => clip.humanMotion && !clip.name.StartsWith("__preview", StringComparison.Ordinal));
                if (motion == null || AnimationUtility.GetAnimationEvents(motion).Length > 0)
                    throw new InvalidOperationException("Missing or unsuitable Humanoid motion " + clipPath);
                if (motion.isLooping != loop)
                    throw new InvalidOperationException("Unexpected loop setting on " + clipPath);
                var state = machine.states.Select(child => child.state).FirstOrDefault(item => item.name == name)
                    ?? machine.AddState(name);
                state.motion = motion;
                state.speedParameter = "Rate";
                state.speedParameterActive = true;
                return state;
            }
        }

        private static ResidentPresentation BuildResident(string kind, string rig, AnimatorController controller)
        {
            string source = $"Assets/Game/Characters/Models/world_{kind}_test.vrm";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(source);
            var sourceAnimator = model != null ? model.GetComponentInChildren<Animator>() : null;
            bool isVroid = sourceAnimator != null && sourceAnimator.avatar != null &&
                sourceAnimator.avatar.isValid && sourceAnimator.avatar.isHuman;
            if (!isVroid)
            {
                source = $"{Source}/Models/Human{rig}_Model.fbx";
                model = AssetDatabase.LoadAssetAtPath<GameObject>(source);
            }
            if (model == null)
                throw new InvalidOperationException("Missing resident model " + source);

            var root = new GameObject(kind + " resident presentation");
            try
            {
                var figure = Object.Instantiate(model, root.transform, false);
                var animator = figure.GetComponentInChildren<Animator>();
                if (animator == null || animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
                    throw new InvalidOperationException("Invalid resident avatar " + source);
                foreach (var behaviour in figure.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour != null)
                        Object.DestroyImmediate(behaviour);
                foreach (var collider in figure.GetComponentsInChildren<Collider>(true))
                    Object.DestroyImmediate(collider);
                var renderers = figure.GetComponentsInChildren<SkinnedMeshRenderer>();
                if (renderers.Length == 0)
                    throw new InvalidOperationException("No skinned resident geometry " + source);
                foreach (var renderer in renderers)
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(material => Adapt(material, kind)).ToArray();
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers)
                    bounds.Encapsulate(renderer.bounds);
                float scale = bounds.size.y >= 1.45f && bounds.size.y <= 2.05f ? 1 : 1.7f / bounds.size.y;
                figure.transform.localScale *= scale;
                figure.transform.localPosition = -Vector3.up * bounds.min.y * scale;
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                var presentation = root.AddComponent<ResidentPresentation>();
                presentation.Bind(animator, root.transform, isVroid ? "VRoid " + kind : "Kevin Iglesias " + kind);
                string path = Output + "/" + kind + ".prefab";
                return PrefabUtility.SaveAsPrefabAsset(root, path).GetComponent<ResidentPresentation>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static Material Adapt(Material source, string variant)
        {
            if (source != null && source.shader != null &&
                (source.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal) ||
                 source.shader.name == "VRM10/Universal Render Pipeline/MToon10"))
                return source;
            string identity = source != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long id)
                ? guid + "_" + id : "default";
            string path = $"{Output}/{variant}_{identity}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            if (source != null)
            {
                if (source.HasProperty("_BaseMap"))
                    material.SetTexture("_BaseMap", source.GetTexture("_BaseMap"));
                else if (source.HasProperty("_MainTex"))
                    material.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
                if (source.HasProperty("_Color"))
                    material.SetColor("_BaseColor", source.GetColor("_Color"));
                if (source.HasProperty("_Cutoff") && source.renderQueue >= 2450)
                {
                    material.SetFloat("_AlphaClip", 1);
                    material.SetFloat("_Cutoff", source.GetFloat("_Cutoff"));
                    material.EnableKeyword("_ALPHATEST_ON");
                    material.renderQueue = 2450;
                }
            }
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
