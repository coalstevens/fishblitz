using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using ColePersistence;
using System.Collections.Generic;
using System.IO;

// Owns scene-entry ordering and persistence. Unloaded time is replayed only on restoration.
[DefaultExecutionOrder(-100)]
public class SceneInitializer : MonoBehaviour
{
    [SerializeField] private Logger _logger = new();
    private const string PLAYER_SAVE_FILE = "PlayerComponents.json";
    private static SceneInitializer _instance;
    private static bool? _hasSceneSave;
    private static readonly HashSet<ulong> TransientScenes = new();
    public static string SceneSaveSuffix { get; set; } = "";
    public static bool IsCurrentSceneTransient => TransientScenes.Contains(SceneManager.GetActiveScene().handle.GetRawData());
    public static void RegisterTransientScene(Scene scene) => TransientScenes.Add(scene.handle.GetRawData());
    public static void UnregisterTransientScene(Scene scene) => TransientScenes.Remove(scene.handle.GetRawData());
    private ulong? _loadedSceneHandle;
    private bool _initializing;
    private Transform _impermanentContainer;
    private Transform ImpermanentContainer
    {
        get
        {
            if (_impermanentContainer == null)
            {
                var container = FindSceneObject(SceneManager.GetActiveScene(), "Impermanent");
                UnityEngine.Assertions.Assert.IsNotNull(container);
                _impermanentContainer = container.transform;
                if (!_impermanentContainer.TryGetComponent<OccupancyMap>(out _)) Debug.LogError("Impermanent container is missing OccupancyMap.");
                if (!_impermanentContainer.TryGetComponent<Tilemap>(out _)) Debug.LogError("Impermanent container is missing Tilemap.");
                if (!_impermanentContainer.TryGetComponent<TilemapRenderer>(out _)) Debug.LogError("Impermanent container is missing TilemapRenderer.");
            }
            return _impermanentContainer;
        }
    }
    private class SceneSaveData
    {
        public List<SceneObjectRecord> Records = new();
        public int SceneExitGameTime;
        public RiverBankState? RiverBankState;
    }
    private class PlayerComponentsSaveData
    {
        public Dictionary<string, string> ComponentStates = new();
        public int? GameMinute;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        TransientScenes.Clear();
        SceneSaveSuffix = "";
        _instance = null;
        _hasSceneSave = null;
    }
    public static bool HasSceneSave
    {
        get
        {
            if (_instance == null) { Debug.LogError("No SceneInitializer in scene — cannot determine HasSceneSave."); return false; }
            return _hasSceneSave ??= JsonPersistence.JsonExists(_instance.GetSceneFileName());
        }
    }
    public static int? RestoreGameMinute()
    {
        if (!JsonPersistence.JsonExists(PLAYER_SAVE_FILE)) return null;
        return JsonPersistence.FromJson<PlayerComponentsSaveData>(PLAYER_SAVE_FILE)?.GameMinute;
    }
    private void Awake()
    {
        _instance = this;
        _hasSceneSave = null;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }
    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (_instance == this) _instance = null;
    }
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Additive && scene == SceneManager.GetActiveScene()) InitializeScene();
    }
    private void Start()
    {
        var scene = SceneManager.GetActiveScene();
        if (_loadedSceneHandle != scene.handle.GetRawData()) InitializeScene();
    }

    public void InitializeScene()
    {
        var scene = SceneManager.GetActiveScene();
        if (_initializing || _loadedSceneHandle == scene.handle.GetRawData()) return;
        _initializing = true;
        try
        {
            var global = !IsCurrentSceneTransient && JsonPersistence.JsonExists(PLAYER_SAVE_FILE)
                ? JsonPersistence.FromJson<PlayerComponentsSaveData>(PLAYER_SAVE_FILE) : null;
            // Resolve identity BEFORE deciding which scene/location save exists.
            LoadPlayerComponents(global, locationOnly: true);
            if (!IsCurrentSceneTransient && string.IsNullOrEmpty(SceneSaveSuffix) && TheWayNorth.Instance != null)
                SceneSaveSuffix = TheWayNorth.Instance.GetSceneSaveSuffix(scene.name);
            _impermanentContainer = null;
            _hasSceneSave = null;
            bool restore = !IsCurrentSceneTransient && HasSceneSave;
            var data = restore ? JsonPersistence.FromJson<SceneSaveData>(GetSceneFileName()) : null;
            if (restore && data?.Records == null) throw new System.InvalidOperationException("Invalid scene save: " + GetSceneFileName());

            // Authored terrain state must be restored before occupancy, spawning or catch-up queries it.
            RiverBankController.RestoreSceneState(scene, data?.RiverBankState);
            var worldObjects = FindSceneObject(scene, "Impermanent");
            if (worldObjects != null)
            {
                _impermanentContainer = worldObjects.transform;
                InitializeWorldObjects(scene, data);
            }
            else if (restore && (data.Records.Count > 0 || !data.RiverBankState.HasValue))
                throw new System.InvalidOperationException("Cannot restore a world save without an Impermanent container: " + scene.name);
            // The persistent initializer also sees menus/non-world scenes; they have no world work.
            // Restore scene-local global owners once, on the final objects, just as before.
            LoadPlayerComponents(global, locationOnly: false);
            foreach (var generator in GetSceneComponents<GroundCoverGenerator>(scene))
                if (generator.isActiveAndEnabled) generator.RebuildGroundCover();
            _loadedSceneHandle = scene.handle.GetRawData();
        }
        finally { _initializing = false; }
    }

    private void InitializeWorldObjects(Scene scene, SceneSaveData data)
    {
        // Shared prerequisite. Early authored OnEnable reservations do not initialize terrain.
        var occupancy = ImpermanentContainer.GetComponent<OccupancyMap>();
        UnityEngine.Assertions.Assert.IsNotNull(occupancy);
        occupancy.RebuildTerrainOccupancy();
        var spawners = GetSceneComponents<WorldObjectSpawner>(scene);
        if (data != null)
        {
            foreach (var spawner in spawners) spawner.gameObject.SetActive(false);
            RestoreWorldObjects(data);
        }
        else
        {
            foreach (var spawner in spawners)
                if (spawner.isActiveAndEnabled) spawner.GenerateWorldObjects();
            _logger.Info($"{scene.name} generated initial world objects.");
        }
    }

    internal static GameObject FindSceneObject(Scene scene, string tag)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var child in root.GetComponentsInChildren<Transform>())
                if (child.CompareTag(tag)) return child.gameObject;
        return null;
    }

    private static List<T> GetSceneComponents<T>(Scene scene) where T : Component
    {
        var components = new List<T>();
        foreach (var root in scene.GetRootGameObjects()) components.AddRange(root.GetComponentsInChildren<T>(true));
        return components;
    }
    private void OnApplicationQuit()
    {
        // A transition may have staged a destination suffix while the source is still active.
        if (!OysterUtils.SmoothSceneManager.IsLoading) SaveScene();
        SavePlayerComponents();
    }

    public void SaveScene()
    {
        if (IsCurrentSceneTransient) return;
        var scene = SceneManager.GetActiveScene();
        var world = FindSceneObject(scene, "Impermanent");
        var bankState = RiverBankController.CaptureSceneState(scene);
        if (world == null && !bankState.HasValue) return;
        var data = new SceneSaveData { Records = world != null ? GatherChildRecords(world.transform) : new List<SceneObjectRecord>(),
            SceneExitGameTime = GameClock.Instance != null ? GameClock.Instance.GameMinutesElapsed : 0,
            RiverBankState = bankState };
        if (world != null) data.Records.AddRange(ThrownObjectPayload.CaptureInFlight(scene));
        JsonPersistence.PersistJsonAtomic(data, GetSceneFileName());
        _hasSceneSave = true;
    }
    private void RestoreWorldObjects(SceneSaveData data)
    {
        DestroyChildren(ImpermanentContainer);
        InstantiateAndLoadSavedObjects(data.Records, ImpermanentContainer);
        ProcessElapsedTimeForChildren(data.SceneExitGameTime, ImpermanentContainer);
        _logger.Info($"{SceneManager.GetActiveScene().name} loaded from save.");
    }

    public static void SavePlayerComponents()
    {
        if (IsCurrentSceneTransient) return;
        var data = JsonPersistence.JsonExists(PLAYER_SAVE_FILE)
            ? JsonPersistence.FromJson<PlayerComponentsSaveData>(PLAYER_SAVE_FILE) ?? new PlayerComponentsSaveData()
            : new PlayerComponentsSaveData();
        data.ComponentStates ??= new Dictionary<string, string>();
        foreach (var owner in FindAllSaveables())
        {
            string json = owner.CaptureState();
            if (!string.IsNullOrEmpty(json)) data.ComponentStates[owner.SaveableId] = json;
            else data.ComponentStates.Remove(owner.SaveableId);
        }
        if (GameClock.Instance != null) data.GameMinute = GameClock.Instance.GameMinutesElapsed;
        JsonPersistence.PersistJsonAtomic(data, PLAYER_SAVE_FILE);
    }
#if UNITY_EDITOR
    public static void ClearPlayerComponentSave(string saveableId)
    {
        if (IsCurrentSceneTransient || !JsonPersistence.JsonExists(PLAYER_SAVE_FILE)) return;
        var data = JsonPersistence.FromJson<PlayerComponentsSaveData>(PLAYER_SAVE_FILE);
        if (data?.ComponentStates == null || !data.ComponentStates.Remove(saveableId)) return;
        JsonPersistence.PersistJsonAtomic(data, PLAYER_SAVE_FILE);
    }
#endif
    private void LoadPlayerComponents(PlayerComponentsSaveData data, bool locationOnly)
    {
        if (IsCurrentSceneTransient || data?.ComponentStates == null) return;
        foreach (var owner in FindAllSaveables())
        {
            if ((owner is TheWayNorth) != locationOnly) continue;
            if (!data.ComponentStates.TryGetValue(owner.SaveableId, out string json)) continue;
            try { owner.RestoreState(json); }
            catch (System.Exception ex) { Debug.LogWarning($"Failed to restore component '{owner.SaveableId}': {ex.Message}"); }
        }
    }
    private static List<ISaveable> FindAllSaveables()
    {
        var owners = new List<ISaveable>();
        foreach (var component in FindObjectsByType<MonoBehaviour>())
            if (component is not ISceneSaveable && component is ISaveable owner) owners.Add(owner);
        return owners;
    }
    private void DestroyChildren(Transform parent)
    {
        var children = new List<Transform>();
        foreach (Transform child in parent) children.Add(child);
        foreach (var child in children)
        {
            child.gameObject.SetActive(false); // Stop old tick subscriptions before restoring replacements.
            child.SetParent(null, true);
            if (Application.isPlaying) Destroy(child.gameObject);
            else DestroyImmediate(child.gameObject); // Disposable editor check fixtures.
        }
    }
    private List<SceneObjectRecord> GatherChildRecords(Transform parent)
    {
        var records = new List<SceneObjectRecord>();
        foreach (Transform child in parent)
            records.Add(child.TryGetComponent<ISceneSaveable>(out var owner) ? SceneObjectRecord.Capture(owner, child.position)
                : new SceneObjectRecord { PrefabId = child.gameObject.name.Replace("(Clone)", ""), Position = child.position });
        return records;
    }
    private void InstantiateAndLoadSavedObjects(List<SceneObjectRecord> records, Transform container)
    {
        foreach (var record in records)
        {
            var instance = record.Instantiate(container);
            if (instance != null && instance.TryGetComponent<ISceneSaveable>(out var owner)) record.Restore(owner);
        }
    }
    private void ProcessElapsedTimeForChildren(int pastTime, Transform parent)
    {
        // Restored geometry must be queryable before the first physics/trigger callbacks.
        Physics2D.SyncTransforms();
        foreach (var source in parent.GetComponentsInChildren<LocalHeatSource>(true)) source.RefreshOverlaps();
        var racks = new List<GameClock.ITickable>();
        var others = new List<GameClock.ITickable>();
        foreach (Transform child in parent)
        {
            if (!child.TryGetComponent<GameClock.ITickable>(out var tickable)) continue;
            if (tickable is WoodRack) racks.Add(tickable);
            else others.Add(tickable);
        }
        if (racks.Count > 0 || others.Count > 0)
            ReplayMinutes(racks, others, GameClock.CalculateElapsedGameMinutesSinceTime(pastTime));
    }
    private static void ReplayMinutes(IReadOnlyList<GameClock.ITickable> racks, IReadOnlyList<GameClock.ITickable> others, int minutes)
    {
        for (int minute = 0; minute < minutes; minute++)
        {
            // Same order as live ticks: racks consume starting heat, then fires consume fuel.
            foreach (var rack in racks) rack.OnGameMinuteTick();
            foreach (var other in others) other.OnGameMinuteTick();
        }
    }
    private string GetSceneFileName() => GetSceneSaveFileName(SceneManager.GetActiveScene().name, SceneSaveSuffix);
    public static string GetSceneSaveFileName(string sceneName, string suffix = "") =>
        sceneName + (string.IsNullOrEmpty(suffix) ? "" : "_" + suffix) + "_savedData.json";
#if UNITY_EDITOR
    public static bool DeleteSceneSave(string sceneName, string suffix = "")
    {
        if (Application.isPlaying) throw new System.InvalidOperationException("Delete scene saves outside Play Mode.");
        if (string.IsNullOrWhiteSpace(sceneName)) throw new System.ArgumentException("A scene name is required.", nameof(sceneName));
        string file = GetSceneSaveFileName(sceneName, suffix);
        if (file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || file.Contains('/') || file.Contains('\\'))
            throw new System.ArgumentException("Scene name and suffix must form a filename, not a path.");
        if (!JsonPersistence.JsonExists(file)) return false;
        JsonPersistence.DeleteFile(file);
        if (SceneManager.GetActiveScene().name == sceneName && (SceneSaveSuffix ?? "") == (suffix ?? "")) _hasSceneSave = null;
        return true;
    }
#endif
    public static void ClearTWNSaves(HashSet<string> twnSceneNames)
    {
        foreach (string file in Directory.GetFiles(Application.persistentDataPath, "*_savedData.json"))
        {
            string name = Path.GetFileName(file);
            string baseName = name.Substring(0, name.Length - "_savedData.json".Length);
            int split = baseName.LastIndexOf('_');
            if (split < 0) continue;
            string scene = baseName.Substring(0, split), suffix = baseName.Substring(split + 1);
            if ((int.TryParse(suffix, out _) || suffix.StartsWith("twn-", System.StringComparison.Ordinal)) && twnSceneNames.Contains(scene))
                JsonPersistence.DeleteFile(name);
        }
    }
}
