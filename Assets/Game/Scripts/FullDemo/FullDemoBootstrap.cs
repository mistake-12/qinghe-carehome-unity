using UnityEngine;
using UnityEngine.SceneManagement;

namespace BattleCity
{
    public static class FullDemoBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void RegisterSceneBootstrap()
        {
            SceneManager.sceneLoaded-=OnSceneLoaded;SceneManager.sceneLoaded+=OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene,LoadSceneMode mode){EnsureManager(scene);}

        public static FullDemoManager EnsureManager(Scene scene)
        {
            // The existing CityDemo entry point now hosts the nursing home map.
            // Keep the old systems available without starting them in this scene.
            if (!scene.IsValid() || !scene.isLoaded) return null;
            foreach (var root in scene.GetRootGameObjects())
                if (root.GetComponentInChildren<CareHome.NursingHomeMap>(true)) return null;
            if(scene.name!="CityDemo")return null;var existing=Object.FindObjectOfType<FullDemoManager>();return existing?existing:new GameObject("Full Demo Manager").AddComponent<FullDemoManager>();
        }
    }
}
