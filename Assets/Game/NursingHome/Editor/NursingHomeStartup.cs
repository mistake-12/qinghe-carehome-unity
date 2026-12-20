using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CareHome.Editor
{
    // Establishes the same main map for editor Play, project reopening and builds.
    [InitializeOnLoad]
    public static class NursingHomeStartup
    {
        static NursingHomeStartup() { EditorApplication.delayCall += Configure; }

        static void Configure()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/QingHeCareHome/Scenes/QingHeCareHome.unity") != null)
            {
                return;
            }
            var main = AssetDatabase.LoadAssetAtPath<SceneAsset>(NursingHomeBuilder.ScenePath);
            if (!main) return;
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(NursingHomeBuilder.ScenePath, true) };
            EditorSceneManager.playModeStartScene = main;
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var current = SceneManager.GetActiveScene();
            bool needsReload = (current.path == NursingHomeBuilder.ScenePath && !Object.FindObjectOfType<NursingHomeMap>())
                || current.name == "SampleScene" || current.name == "NursingHome";
            bool cleanUntitled = string.IsNullOrEmpty(current.path) && !current.isDirty;
            if ((needsReload || cleanUntitled) && !current.isDirty)
                OpenMainMap();
        }

        [MenuItem("Care Home/Open Main Map")]
        public static void OpenMainMap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(NursingHomeBuilder.ScenePath, OpenSceneMode.Single);
            if (SceneView.lastActiveSceneView)
            {
                SceneView.lastActiveSceneView.in2DMode = true;
                SceneView.lastActiveSceneView.LookAt(Vector3.zero, Quaternion.identity, 42);
            }
        }
    }
}
