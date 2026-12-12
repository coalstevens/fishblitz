using System;
using UnityEngine;

namespace OysterUtils
{
    public static class SmoothSceneManager
    {
        private static GameObject SceneTransitionOverlayPrefab;
        public static bool IsLoading { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetLoading() => IsLoading = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnAfterSceneLoad()
        {
            SceneTransitionOverlayPrefab = Resources.Load<GameObject>("Scene/scene-transition-overlay");
        }

        public static void LoadScene(string toSceneName, string loadSuffix = "") =>
            TryLoadScene(toSceneName, loadSuffix);

        // The boundary hook runs between the source-world save and the global-component save.
        public static bool TryLoadScene(string toSceneName, string loadSuffix = "", Action afterSourceSaved = null)
        {
            if (Bootstrapper.IsStandaloneScene)
            {
                PlayerSceneData.HasPendingSpawn = false;
                SceneArrival.Clear();
                Debug.LogWarning($"Standalone scene: transition to '{toSceneName}' blocked.");
                return false;
            }
            if (IsLoading) return false;
            if (string.IsNullOrEmpty(toSceneName) || !Application.CanStreamedLevelBeLoaded(toSceneName)
                || SceneTransitionOverlayPrefab == null)
            {
                Debug.LogError($"Cannot transition to '{toSceneName}': destination is not in the build or transition overlay is missing.");
                return false;
            }

            IsLoading = true;
            try
            {
                var saveLoadManager = UnityEngine.Object.FindFirstObjectByType<SceneSaveLoadManager>();
                if (saveLoadManager != null) saveLoadManager.SaveScene();
                afterSourceSaved?.Invoke();
                SceneSaveLoadManager.SavePlayerComponents();
                if (string.IsNullOrEmpty(loadSuffix) && TheWayNorth.Instance != null)
                    loadSuffix = TheWayNorth.Instance.GetSceneSaveSuffix(toSceneName);
                SceneSaveLoadManager.SceneSaveSuffix = loadSuffix;
                var transitionObject = UnityEngine.Object.Instantiate(SceneTransitionOverlayPrefab, Vector3.zero, Quaternion.identity);
                transitionObject.GetComponent<SceneTransitionOverlay>().LoadScene(toSceneName);
                return true;
            }
            catch
            {
                FinishTransition();
                throw;
            }
        }

        public static void FinishTransition()
        {
            IsLoading = false;
            if (SceneArrival.IsPending) PlayerSceneData.HasPendingSpawn = false;
            SceneArrival.Clear();
        }

        public static void LoadScene(SceneReference scene, string loadSuffix = "") => LoadScene(scene.SceneName, loadSuffix);
    }
}
