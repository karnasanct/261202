using System;
using System.IO;
using System.Linq;
using Game.Simulation.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Simulation.Editor
{
    [InitializeOnLoad]
    public static class V12PlacementGuides
    {
        public const string ScenePath = "Assets/Game/Simulation/Scenes/V1_2_Settlement.unity";
        private const string GuideRoot = "Placement Guides (Editor)";
        private const string AuthorRoot = "Director Authored Content";
        private const string VisibilityKey = "261202.V12.ShowPlacementGuides";
        private static readonly (string Id, int X, int Z, int Width, int Depth, int Floors, bool North)[] Sites =
        {
            ("A01",429,748,8,8,1,true), ("A02",451,751,9,8,2,true), ("A03",473,749,7,8,1,true),
            ("A04",426,781,8,9,1,false), ("A05",450,778,10,8,1,false), ("A06",473,783,8,8,1,false),
            ("B01",528,750,8,8,1,true), ("B02",551,752,7,9,1,true), ("B03",574,748,9,8,1,true),
            ("B04",530,783,8,8,1,false), ("B05",552,780,9,9,2,false), ("B06",575,782,8,10,1,false),
            ("C01",428,618,8,8,1,true), ("C02",451,621,9,8,1,true), ("C03",472,619,7,8,1,true),
            ("C04",430,652,8,9,1,false), ("C05",451,650,10,8,1,false), ("C06",472,653,8,8,1,false),
            ("Hall",540,728,12,10,1,false), ("Lodging",540,680,14,12,2,true),
            ("Workshop1",545,650,12,10,1,false), ("Workshop2",568,650,12,10,1,false),
            ("Store1",545,625,10,10,1,true), ("Store2",570,625,10,10,1,true),
            ("Well1",460,720,0,0,0,false), ("Well2",450,590,0,0,0,false),
        };

        static V12PlacementGuides() => SceneView.duringSceneGui += Draw;

        [MenuItem("Game/Simulation/V1.2/Open Settlement Authoring")]
        public static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            bool create = !File.Exists(ScenePath);
            if (create && !AssetDatabase.CopyAsset(V11Observer.ScenePath, ScenePath))
                throw new IOException("The regional scene could not be copied.");
            var scene = EditorSceneManager.OpenScene(ScenePath);
            if (create)
            {
                var terrain = scene.GetRootGameObjects().Select(root => root.GetComponent<Terrain>())
                    .First(item => item != null);
                var guides = new GameObject(GuideRoot) { tag = "EditorOnly" };
                new GameObject(AuthorRoot);
                foreach (var site in Sites)
                {
                    var anchor = new GameObject(site.Id) { tag = "EditorOnly" }.transform;
                    anchor.SetParent(guides.transform, false);
                    var position = new Vector3(site.X, 0, site.Z);
                    position.y = terrain.SampleHeight(position) + terrain.transform.position.y;
                    anchor.SetPositionAndRotation(position, Quaternion.Euler(0, site.North || site.Floors == 0 ? 0 : 180, 0));
                }
                EditorSceneManager.SaveScene(scene);
            }
            var guide = scene.GetRootGameObjects().FirstOrDefault(root => root.name == GuideRoot);
            Selection.activeGameObject = guide;
            SceneView view = SceneView.lastActiveSceneView;
            if (view != null)
                view.LookAt(new Vector3(500, 18, 690), Quaternion.Euler(89.9f, 0, 0), 126, true, true);
        }

        [MenuItem("Game/Simulation/V1.2/Toggle Placement Guides")]
        private static void Toggle()
        {
            SessionState.SetBool(VisibilityKey, !SessionState.GetBool(VisibilityKey, true));
            SceneView.RepaintAll();
        }

        private static void Draw(SceneView view)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !SessionState.GetBool(VisibilityKey, true))
                return;
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                return;
            var root = scene.GetRootGameObjects().FirstOrDefault(item => item.name == GuideRoot);
            if (root == null || !root.activeInHierarchy)
                return;
            var label = new GUIStyle(EditorStyles.whiteMiniLabel) { fontStyle = FontStyle.Bold };
            foreach (var site in Sites)
            {
                Transform anchor = root.transform.Find(site.Id);
                if (anchor == null || !anchor.gameObject.activeInHierarchy)
                    continue;
                Vector3 p = anchor.position + Vector3.up * 0.18f;
                bool well = site.Floors == 0;
                bool detailed = Selection.activeTransform == anchor ||
                    (HandleUtility.WorldToGUIPoint(p + anchor.right * 20f) -
                    HandleUtility.WorldToGUIPoint(p)).magnitude >= 105f;
                Color color = well ? new Color(0.35f, 0.92f, 1f) : new Color(1f, 0.88f, 0.5f);
                using (new Handles.DrawingScope(color))
                {
                    if (well)
                    {
                        Handles.DrawWireDisc(p, Vector3.up, 0.8f);
                        Handles.Label(p + Vector3.right, detailed ? $"{site.Id}  Y {anchor.position.y:F2} m" : site.Id, label);
                        continue;
                    }
                    float w = site.Width / 2f;
                    float d = site.Depth / 2f;
                    Vector3 right = anchor.right * w;
                    Vector3 forward = anchor.forward * d;
                    Handles.DrawAAPolyLine(2, p-right-forward, p+right-forward, p+right+forward,
                        p-right+forward, p-right-forward);
                    Vector3 door = p + forward;
                    Vector3 tip = door + anchor.forward * 3f;
                    Handles.DrawAAPolyLine(2, door, tip);
                    Handles.DrawAAPolyLine(2, tip-anchor.forward+anchor.right*0.7f, tip,
                        tip-anchor.forward-anchor.right*0.7f);
                    string caption = detailed
                        ? $"{site.Id}  {site.Width} × {site.Depth} m  |  {site.Floors}F\nY {anchor.position.y:F2} m"
                        : site.Id;
                    Handles.Label(p - right, caption, label);
                }
            }
        }
    }
}
