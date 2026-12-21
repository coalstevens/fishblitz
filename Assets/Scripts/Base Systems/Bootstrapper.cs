using UnityEngine;
using UnityEngine.Assertions;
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
    private ToggleMenuInput _playerMenuInput;
    private static ulong? _standaloneSceneHandle;
    public static bool IsStandaloneScene => _standaloneSceneHandle == SceneManager.GetActiveScene().handle.GetRawData();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStandaloneScene() => _standaloneSceneHandle = null;

    private void Awake()
    {
        if (_standaloneScene)
        {
            _standaloneSceneHandle = gameObject.scene.handle.GetRawData();
            SceneInitializer.RegisterTransientScene(gameObject.scene);
            PlayerSceneData.HasPendingSpawn = false;
        }
        InstantiatePrefabs(_config.PersistentPrefabs, persistent: true);
        InstantiatePrefabs(_config.AllScenePrefabs);
        InstantiatePrefabs(_sceneType == SceneType.Inside ? _config.InsidePrefabs : _config.OutsidePrefabs);
        if (_config.PlayerUIPrefab != null)
        {
            Assert.IsNotNull(_playerMenuInput, "Player UI needs a player spawned by this Bootstrapper.");
            Assert.IsFalse(_config.PlayerUIPrefab.gameObject.activeSelf, "Player UI must be bound before activation.");
            var ui = Instantiate(_config.PlayerUIPrefab);
            ui.Bind(_playerMenuInput);
            ui.gameObject.SetActive(true);
        }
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
            if (!persistent && instance.TryGetComponent<ToggleMenuInput>(out var menuInput))
            {
                Assert.IsNull(_playerMenuInput, "Bootstrapper must spawn only one player.");
                _playerMenuInput = menuInput;
            }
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
