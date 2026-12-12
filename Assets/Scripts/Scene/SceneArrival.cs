using UnityEngine;
using UnityEngine.SceneManagement;

// A named arrival stays pending through Start/player restoration. Additive scenes cannot consume it.
public static class SceneArrival
{
    private static string _scene;
    private static string _spawnId;
    public static bool IsPending => !string.IsNullOrEmpty(_scene);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Initialize()
    {
        Clear();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    public static void Request(string scene, string spawnId)
    {
        _scene = scene;
        _spawnId = spawnId;
        // Suppress TWN's direct-launch fallback until the actual marker is available.
        PlayerSceneData.HasPendingSpawn = true;
    }

    public static void Clear()
    {
        _scene = null;
        _spawnId = null;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single || scene.name != _scene) return;
        var spawns = SceneSpawn.Find(scene, _spawnId);
        if (spawns.Length != 1)
        {
            Debug.LogError($"Scene arrival: expected exactly one spawn '{_spawnId}' in '{scene.name}', found {spawns.Length}.");
            PlayerSceneData.HasPendingSpawn = false;
            Clear();
            return;
        }
        PlayerSceneData.PendingSpawnPosition = spawns[0].transform.position;
        PlayerSceneData.HasPendingSpawn = true;
    }

    // Called under the fade after all destination Start methods have restored saved state.
    public static void Complete(Scene scene)
    {
        if (scene.name != _scene) return;
        var spawns = SceneSpawn.Find(scene, _spawnId);
        var player = Object.FindFirstObjectByType<PlayerSceneData>();
        if (spawns.Length == 1 && player != null)
        {
            Vector3 position = spawns[0].transform.position;
            player.transform.position = position;
            player.SceneSpawnPosition = position;
            if (player.TryGetComponent<Rigidbody2D>(out var body)) body.position = position;
            if (player.TryGetComponent<PhysicsMovementMotor2D>(out var motor)) motor.HardStop();
        }
        else Debug.LogError($"Scene arrival: could not apply '{_spawnId}' in '{scene.name}'.");
        PlayerSceneData.HasPendingSpawn = false;
        Clear();
    }
}
