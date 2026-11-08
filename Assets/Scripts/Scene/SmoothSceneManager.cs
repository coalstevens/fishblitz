using UnityEngine;

namespace OysterUtils
{
    public static class SmoothSceneManager
    {
        private static GameObject SceneTransitionOverlayPrefab;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnAfterSceneLoad()
        {
            SceneTransitionOverlayPrefab = Resources.Load<GameObject>("Scene/scene-transition-overlay");
        }

        public static void LoadScene(string toSceneName, string loadSuffix = "")
        {
            if (Bootstrapper.IsStandaloneScene)
            {
                PlayerSceneData.HasPendingSpawn = false;
                Debug.LogWarning($"Standalone scene: transition to '{toSceneName}' blocked.");
                return;
            }

            SceneSaveLoadManager _saveLoadManager = GameObject.FindFirstObjectByType<SceneSaveLoadManager>();
            if (_saveLoadManager != null) {
                _saveLoadManager.SaveScene();
            }
            SceneSaveLoadManager.SavePlayerComponents();
            SceneSaveLoadManager.SceneSaveSuffix = loadSuffix;
            GameObject transitionObject = GameObject.Instantiate(SceneTransitionOverlayPrefab, Vector3.zero, Quaternion.identity);
            transitionObject.GetComponent<SceneTransitionOverlay>().LoadScene(toSceneName);
        }

        public static void LoadScene(SceneReference scene, string loadSuffix = "")
        {
            LoadScene(scene.SceneName, loadSuffix);
        }
    }
}