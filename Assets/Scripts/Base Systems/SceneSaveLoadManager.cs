using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using ColePersistence;
using System.Collections.Generic;
using System.IO;

// Scene objects own their state. Unloaded time is replayed only when that scene is restored.
[DefaultExecutionOrder(100)]
public class SceneSaveLoadManager : MonoBehaviour
{
    [SerializeField] private Logger _logger = new();
    private const string PLAYER_SAVE_FILE = "PlayerComponents.json";
    private static SceneSaveLoadManager _instance;
    private static bool? _isFirstVisit;
    private static readonly HashSet<ulong> TransientScenes = new();
    public static string SceneSaveSuffix { get; set; } = "";
    public static bool IsCurrentSceneTransient => TransientScenes.Contains(SceneManager.GetActiveScene().handle.GetRawData());
    public static void RegisterTransientScene(Scene scene) => TransientScenes.Add(scene.handle.GetRawData());
    public static void UnregisterTransientScene(Scene scene) => TransientScenes.Remove(scene.handle.GetRawData());
    private ulong? _loadedSceneHandle;
    private Transform _impermanentContainer;
    private Transform ImpermanentContainer
    {
        get
        {
            if (_impermanentContainer == null)
            {
                _impermanentContainer = GameObject.FindGameObjectWithTag("Impermanent").transform;
                if (!_impermanentContainer.TryGetComponent<WorldObjectOccupancyMap>(out _)) Debug.LogError("Impermanent container is missing WorldObjectOccupancyMap.");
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
        _isFirstVisit = null;
    }
    public static bool IsFirstVisit
    {
        get
        {
            if (IsCurrentSceneTransient) return true;
            if (_instance == null) { Debug.LogError("No SceneSaveLoadManager in scene — cannot determine IsFirstVisit."); return false; }
            return _isFirstVisit ??= !JsonPersistence.JsonExists(_instance.GetSceneFileName());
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
        _isFirstVisit = null;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }
    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (_instance == this) _instance = null;
    }
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Additive && scene == SceneManager.GetActiveScene()) LoadCurrentScene(scene);
    }
    private void Start()
    {
        var scene = SceneManager.GetActiveScene();
        if (_loadedSceneHandle != scene.handle.GetRawData()) LoadCurrentScene(scene);
    }
    private void LoadCurrentScene(Scene scene)
    {
        var global = !IsCurrentSceneTransient && JsonPersistence.JsonExists(PLAYER_SAVE_FILE)
            ? JsonPersistence.FromJson<PlayerComponentsSaveData>(PLAYER_SAVE_FILE) : null;
        // TWN location identity must be restored before choosing this scene's save variant.
        LoadPlayerComponents(global, locationOnly: true);
        if (!IsCurrentSceneTransient && string.IsNullOrEmpty(SceneSaveSuffix) && TheWayNorth.Instance != null)
            SceneSaveSuffix = TheWayNorth.Instance.GetSceneSaveSuffix(scene.name);
        _impermanentContainer = null;
        _isFirstVisit = null;
        LoadScene();
        // Scene-local global owners may have been replaced. Restore once, on the final objects.
        LoadPlayerComponents(global, locationOnly: false);
        _loadedSceneHandle = scene.handle.GetRawData();
    }
    private void OnApplicationQuit()
    {
        // A transition may have staged a destination suffix while the source is still active.
        if (!OysterUtils.SmoothSceneManager.IsLoading) SaveScene();
        SavePlayerComponents();
    }

    public void SaveScene()
    {
        if (IsCurrentSceneTransient || GameObject.FindGameObjectWithTag("Impermanent") == null) return;
        var data = new SceneSaveData { Records = GatherChildRecords(ImpermanentContainer),
            SceneExitGameTime = GameClock.Instance.GameMinutesElapsed };
        data.Records.AddRange(ThrownObjectPayload.CaptureInFlight(SceneManager.GetActiveScene()));
        JsonPersistence.PersistJsonAtomic(data, GetSceneFileName());
    }
    private void LoadScene()
    {
        if (IsCurrentSceneTransient) return;
        string file = GetSceneFileName();
        if (!JsonPersistence.JsonExists(file))
        {
            _logger.Info($"{SceneManager.GetActiveScene().name} initial scene visit.");
            return;
        }
        var data = JsonPersistence.FromJson<SceneSaveData>(file);
        if (data?.Records == null) throw new System.InvalidOperationException("Invalid scene save: " + file);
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
            Destroy(child.gameObject);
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
        if (SceneManager.GetActiveScene().name == sceneName && (SceneSaveSuffix ?? "") == (suffix ?? "")) _isFirstVisit = null;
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
