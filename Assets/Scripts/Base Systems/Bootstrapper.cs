using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-2000)]
public class Bootstrapper : MonoBehaviour
{
    public enum SceneType { Inside, Outside }

    [SerializeField] private BootstrapperConfig _config;
    [SerializeField] private SceneType _sceneType;
    [Tooltip("Self-contained test scene: block scene transitions, use local death/sleep behavior, and skip scene/player-component saves. Single-scene builds may omit campaign destinations.")]
    [SerializeField] private bool _standaloneScene;

    public bool StandaloneScene => _standaloneScene;
    private static ulong? _standaloneSceneHandle;
    public static bool IsStandaloneScene => _standaloneSceneHandle == SceneManager.GetActiveScene().handle.GetRawData();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStandaloneScene() => _standaloneSceneHandle = null;

    private void Awake()
    {
        if (_standaloneScene)
        {
            _standaloneSceneHandle = gameObject.scene.handle.GetRawData();
            SceneSaveLoadManager.RegisterTransientScene(gameObject.scene);
            PlayerSceneData.HasPendingSpawn = false;
        }
        InstantiatePrefabs(_config.PersistentPrefabs, persistent: true);
        InstantiatePrefabs(_config.AllScenePrefabs);
        InstantiatePrefabs(_sceneType == SceneType.Inside ? _config.InsidePrefabs : _config.OutsidePrefabs);
        Destroy(gameObject);
    }

    private void InstantiatePrefabs(GameObject[] prefabs, bool persistent = false)
    {
        if (prefabs == null) return;
        foreach (var prefab in prefabs)
        {
            if (prefab == null) continue;
            if (persistent && PersistentExists(prefab.name)) continue;
            var instance = Instantiate(prefab);
            if (persistent)
                DontDestroyOnLoad(instance);
        }
    }

    private static bool PersistentExists(string prefabName)
    {
        if (GameObject.Find(prefabName) != null) return true;
        if (GameObject.Find(prefabName + "(Clone)") != null) return true;
        return false;
    }
}
