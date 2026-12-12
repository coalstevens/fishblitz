using System;
using System.Collections.Generic;
using System.Linq;
using ColePersistence;
using Newtonsoft.Json;
using OysterUtils;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.SceneManagement;

public class TheWayNorth : MonoBehaviour, ISaveable
{
    public static TheWayNorth Instance { get; private set; }

    [SerializeField] private TwnConfig _config;
    [SerializeField] private Logger _logger = new();

    private const int SaveVersion = 3;
    private TwnRoutePlan _plan;
    private string _currentId;
    private bool _isActive;
    private bool _transitioning;
    private bool _initialize;
    private HashSet<string> _unlockedBranches = new();
    private DetourOrigin _detour;
    private Dictionary<string, Endpoint> _forwardLinks = new();
    private Dictionary<string, Endpoint> _returnLinks = new();
    private Endpoint _pendingSource;
    private string _pendingPort;
    private string _pendingLabel;
    private bool _pendingArrival;
    private string _expectedScene;

#if UNITY_EDITOR
    private static int _editorLaunchSceneHandle;
    private static bool _editorLaunchNeedsSpawn;
    private static bool _editorLaunchHadPendingSpawn;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CaptureEditorLaunch()
    {
        _editorLaunchSceneHandle = SceneManager.GetActiveScene().handle;
        _editorLaunchHadPendingSpawn = PlayerSceneData.HasPendingSpawn;
        _editorLaunchNeedsSpawn = true;
    }
#endif

    public bool IsActive => _isActive;
    public bool IsInDetour => _detour != null;
    public string CurrentLocationId => _currentId;
    // Null branch ID means all branch states may have changed (restore/reset/start).
    public event Action<string> BranchStateChanged;
    public string SaveableId => "TheWayNorth";

    private class Endpoint
    {
        public string LocationId;
        public string PortId;
        public string Key => LocationId + "|" + PortId;
    }

    private class DetourOrigin
    {
        public string LocationId;
        [JsonConverter(typeof(Vector3Converter))] public Vector3 ReturnPosition;
    }

    private class SaveData
    {
        public int Version;
        public TwnRoutePlan Plan;
        public string CurrentId;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? ForestUnlocked; // Version-2 migration only.
        public HashSet<string> UnlockedBranches;
        public Dictionary<string, Endpoint> ForwardLinks;
        public Dictionary<string, Endpoint> ReturnLinks;
        public DetourOrigin Detour;
    }

    private void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
        Assert.IsNotNull(_config);
        _initialize = true;
    }

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded -= ResolvePlayerSpawn;
    }
    private void OnDestroy() { if (Instance == this) Instance = null; }

    // Wait until Start/player-component restoration has run before creating a new run.
    private void Update()
    {
        if (!_initialize) return;
        _initialize = false;
#if UNITY_EDITOR
        ApplyEditorLaunchSpawn();
#endif
        if (!_isActive && !Bootstrapper.IsStandaloneScene && SceneManager.GetActiveScene().name == _config.StartScene.SceneName)
            StartRun();
    }

#if UNITY_EDITOR
    private void ApplyEditorLaunchSpawn()
    {
        if (!_editorLaunchNeedsSpawn) return;
        _editorLaunchNeedsSpawn = false;
        Scene scene = SceneManager.GetActiveScene();
        if (scene.handle != _editorLaunchSceneHandle || _editorLaunchHadPendingSpawn
            || PlayerSceneData.HasPendingSpawn || _transitioning) return;
        bool isRouteScene = scene.name == _config.StartScene.SceneName
            || scene.name == _config.ForkScene.SceneName || scene.name == _config.MergeScene.SceneName
            || _config.Opening.Scenes.Any(s => s.SceneName == scene.name)
            || _config.Branches.Any(b => b.Path.Scenes.Any(s => s.SceneName == scene.name));
        if (!isRouteScene) return;
        var player = FindFirstObjectByType<PlayerSceneData>();
        Assert.IsNotNull(player);
        Vector3 position = GetEditorLaunchSpawn(scene);
        player.transform.position = position;
        player.SceneSpawnPosition = position;
        if (player.TryGetComponent<Rigidbody2D>(out var body)) body.position = position;
        if (player.TryGetComponent<PhysicsMovementMotor2D>(out var motor)) motor.HardStop();
    }

    // Direct-child port spawns only, matching normal TWN lookup. Never use exit spawns.
    public static Vector3 GetEditorLaunchSpawn(Scene scene)
    {
        var entrances = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<TwnEntrance>())
            .ToArray();
        var preferred = entrances.FirstOrDefault(e => e.EntranceId == "Entrance")?.GetSpawn("A");
        if (preferred != null) return preferred.transform.position;
        foreach (var entrance in entrances)
            foreach (Transform child in entrance.transform)
                if (child.TryGetComponent<TwnSpawn>(out var spawn)) return spawn.transform.position;
        return Vector3.zero;
    }
#endif

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Additive) return;
        if (!_transitioning && _isActive && !IsInDetour)
        {
            // External loads (death/sleep) may return to an authored location.
            var matches = _plan.Locations.Where(n => n.SceneName == scene.name).ToList();
            if (matches.Count == 1)
                _currentId = matches[0].Id;
        }
        _initialize = true;
        if (_expectedScene == scene.name) _transitioning = false;
    }

    public string CaptureState() => !_isActive ? null : JsonConvert.SerializeObject(new SaveData
    {
        Version = SaveVersion, Plan = _plan, CurrentId = _currentId, UnlockedBranches = _unlockedBranches,
        ForwardLinks = _forwardLinks, ReturnLinks = _returnLinks, Detour = _detour
    });

    public void RestoreState(string json)
    {
        if (_isActive || Bootstrapper.IsStandaloneScene) return;
        if (_config.AlwaysRegenerateRoute && SceneManager.GetActiveScene().name == _config.StartScene.SceneName) return;
        var data = JsonConvert.DeserializeObject<SaveData>(json);
        if (data == null || (data.Version != 2 && data.Version != SaveVersion) || data.Plan == null || !data.Plan.IsValid()
            || data.Plan.Find(data.CurrentId) == null || (data.Detour != null && data.Plan.Find(data.Detour.LocationId) == null))
        {
            _logger.Warning("TWN: incompatible route save ignored. Start from Sawmill to create an authored run.");
            return;
        }
        _plan = data.Plan;
        _currentId = data.CurrentId;
        _unlockedBranches = data.Version == 2
            ? new HashSet<string> { "cave" }
            : data.UnlockedBranches ?? new();
        if (data.Version == 2 && data.ForestUnlocked == true) _unlockedBranches.Add("forest");
        _forwardLinks = data.ForwardLinks ?? new();
        _returnLinks = data.ReturnLinks ?? new();
        _detour = data.Detour;
        _isActive = true;
        string activeScene = SceneManager.GetActiveScene().name;
        if (!IsInDetour && _plan.Find(_currentId).SceneName != activeScene)
        {
            var matches = _plan.Locations.Where(n => n.SceneName == activeScene).ToList();
            if (matches.Count == 1) _currentId = matches[0].Id;
        }
        if (IsInDetour || _plan.Find(_currentId).SceneName == activeScene)
            SceneSaveLoadManager.SceneSaveSuffix = Suffix(_currentId);
        BranchStateChanged?.Invoke(null);
    }

    public void ResetState()
    {
        SceneManager.sceneLoaded -= ResolvePlayerSpawn;
        _isActive = false;
        _plan = null;
        _currentId = null;
        _detour = null;
        _transitioning = false;
        _unlockedBranches.Clear();
        _forwardLinks.Clear();
        _returnLinks.Clear();
        ClearPendingSpawn();
        BranchStateChanged?.Invoke(null);
    }

    // Called by the scene loader AFTER saving the departing world and BEFORE saving globals.
    public void EndRun()
    {
        SceneSaveLoadManager.ClearTWNSaves(_config.GetTwnSceneNamesToClear());
        ResetState();
    }

    private bool StartRun()
    {
        if (Bootstrapper.IsStandaloneScene || SceneManager.GetActiveScene().name != _config.StartScene.SceneName) return false;
        string[] errors = _config.Validate().ToArray();
        if (errors.Length > 0) { Debug.LogError("TWN config: " + string.Join("\n", errors), this); return false; }
        _plan = TwnRoutePlan.Resolve(_config, new System.Random(UnityEngine.Random.Range(0, int.MaxValue)));
        SceneSaveLoadManager.ClearTWNSaves(_config.GetTwnSceneNamesToClear());
        _currentId = "sawmill";
        _forwardLinks.Clear();
        _returnLinks.Clear();
        _detour = null;
        _unlockedBranches = new HashSet<string>(_config.Branches.Where(b => b.InitiallyUnlocked).Select(b => b.Id));
        _isActive = true;
        SceneSaveLoadManager.SceneSaveSuffix = Suffix(_currentId);
        BranchStateChanged?.Invoke(null);
        _logger.Info("TWN authored route resolved: " + string.Join(", ", _plan.Locations.Select(n => n.Id + "=" + n.SceneName)));
        return true;
    }

    public bool IsBranchUnlocked(string branchId) => _isActive
        && _config.FindBranch(branchId) != null && _unlockedBranches.Contains(branchId);

    // Hook clearing events here; unlocking never regenerates the resolved path.
    public void UnlockBranch(string branchId)
    {
        if (!_isActive || _config.FindBranch(branchId) == null || !_unlockedBranches.Add(branchId)) return;
        BranchStateChanged?.Invoke(branchId);
        SceneSaveLoadManager.SavePlayerComponents();
    }

    // External death/sleep/LevelChanger loads should use the same location save as route traversal.
    public string GetSceneSaveSuffix(string sceneName)
    {
        // Stable special-scene keys must also work when returning from outside the region.
        if (sceneName == _config.StartScene.SceneName) return Suffix("sawmill");
        if (sceneName == _config.MergeScene.SceneName) return Suffix("loggers-rest");
        if (!_isActive || IsInDetour) return "";
        var current = _plan.Find(_currentId);
        if (current.SceneName == sceneName) return Suffix(current.Id);
        var matches = _plan.Locations.Where(n => n.SceneName == sceneName).ToList();
        return matches.Count == 1 ? Suffix(matches[0].Id) : "";
    }

    private bool CanTravel => !Bootstrapper.IsStandaloneScene && !_transitioning && !SmoothSceneManager.IsLoading;
    private static string Suffix(string id) => "twn-" + id;
    private Endpoint Port(string portId) => new() { LocationId = _currentId, PortId = portId };

    public void TakeExit(string exitId, string transitionLabel)
    {
        if (!CanTravel || IsInDetour) return;
        if (!_isActive && !StartRun()) return;
        if (_plan.Find(_currentId).SceneName != SceneManager.GetActiveScene().name) return;
        var source = Port(exitId);
        string destination = _plan.Find(_currentId).Next;
        if (_currentId == "canyon.fork")
        {
            var branch = _config.Branches.Find(b => b.ExitId == exitId);
            if (branch == null) { Debug.LogError($"TWN: unbound fork exit '{exitId}'.", this); return; }
            if (!IsBranchUnlocked(branch.Id)) { _logger.Info($"TWN: branch '{branch.Id}' is blocked."); return; }
            destination = branch.Id + ".1";
        }
        if (_forwardLinks.TryGetValue(source.Key, out var linked))
        {
            Travel(linked.LocationId, transitionLabel, source, linked.PortId);
            return;
        }
        if (string.IsNullOrEmpty(destination)) { _logger.Info("TWN: end of authored route."); return; }
        Travel(destination, transitionLabel, source);
    }

    public void UseEntrance(string entranceId, string transitionLabel)
    {
        if (!CanTravel || !_isActive || IsInDetour) return;
        if (!_returnLinks.TryGetValue(Port(entranceId).Key, out var source))
        {
            _logger.Warning($"TWN: entrance '{entranceId}' has no previous arrival.");
            return;
        }
        Travel(source.LocationId, transitionLabel, null, source.PortId);
    }

    private void Travel(string destination, string label, Endpoint source = null, string targetPort = null, bool arrival = false)
    {
        var location = _plan.Find(destination);
        if (location == null) { Debug.LogError($"TWN: unknown location '{destination}'.", this); return; }
        var branch = _config.BranchAt(destination);
        if (branch != null && !IsBranchUnlocked(branch.Id))
        {
            _logger.Info($"TWN: branch '{branch.Id}' is blocked.");
            return;
        }
        string sourceSuffix = Suffix(_currentId);
        _currentId = destination;
        _pendingSource = source;
        _pendingPort = targetPort;
        _pendingLabel = label;
        _pendingArrival = arrival;
        Load(location.SceneName, sourceSuffix, Suffix(destination), true);
    }

    private void Load(string sceneName, string sourceSuffix, string targetSuffix, bool resolveSpawn)
    {
        _transitioning = true;
        _expectedScene = sceneName;
        if (resolveSpawn) SceneManager.sceneLoaded += ResolvePlayerSpawn;
        SceneSaveLoadManager.SceneSaveSuffix = sourceSuffix;
        SmoothSceneManager.LoadScene(sceneName, targetSuffix);
    }

    public void TakeDetour(SceneReference interior, Vector3 interiorSpawn, Vector3 returnPosition)
    {
        if (!CanTravel || IsInDetour || !interior.IsValid) return;
        if (!_isActive && !StartRun()) return;
        _detour = new DetourOrigin { LocationId = _currentId, ReturnPosition = returnPosition };
        PlayerSceneData.PendingSpawnPosition = interiorSpawn;
        PlayerSceneData.HasPendingSpawn = true;
        Load(interior.SceneName, Suffix(_currentId), Suffix(_currentId), false);
    }

    public void ReturnFromDetour() => ReturnFromDetour(null);
    public void ReturnFromDetour(TwnTarget target)
    {
        if (!CanTravel || _detour == null) return;
        var origin = _detour;
        if (target != null && TryResolveTarget(target, origin.LocationId, out string destination))
        {
            _detour = null;
            Travel(destination, target.SpawnLabel, arrival: true);
            return;
        }
        _detour = null;
        _currentId = origin.LocationId;
        PlayerSceneData.PendingSpawnPosition = origin.ReturnPosition;
        PlayerSceneData.HasPendingSpawn = true;
        Load(_plan.Find(_currentId).SceneName, Suffix(_currentId), Suffix(_currentId), false);
    }

    public void WarpTo(TwnTarget target, string spawnLabel = null)
    {
        if (!CanTravel || !_isActive || IsInDetour) return;
        if (TryResolveTarget(target, _currentId, out string destination))
            Travel(destination, spawnLabel ?? target.SpawnLabel, arrival: true);
        else _logger.Warning("TWN: warp destination is unavailable or ambiguous; use a location ID.");
    }

    private bool TryResolveTarget(TwnTarget target, string origin, out string destination)
    {
        destination = null;
        if (target == null) return false;
        if (target.Mode == TwnTargetMode.LocationId) destination = target.LocationId;
        else if (target.Mode == TwnTargetMode.Origin) destination = origin;
        else if (target.Mode == TwnTargetMode.NextFork)
        {
            if (_plan.Find(origin).Position < _plan.Find("canyon.fork").Position) destination = "canyon.fork";
        }
        else
        {
            int position = target.Mode == TwnTargetMode.Offset ? _plan.Find(origin).Position + target.Offset : target.Index;
            var matches = _plan.Locations.Where(n => n.Position == position).ToList();
            // Preserve old targets only when their route position is unambiguous.
            if (matches.Count == 1) destination = matches[0].Id;
            else
            {
                var branch = _config.BranchAt(origin);
                if (branch != null) destination = matches.Find(n => _config.BranchAt(n.Id) == branch)?.Id;
            }
        }
        return destination != null && _plan.Find(destination) != null
            && (_config.BranchAt(destination) is not TwnBranch branchTarget || IsBranchUnlocked(branchTarget.Id));
    }

    private void ClearPendingSpawn()
    {
        _pendingSource = null;
        _pendingPort = null;
        _pendingLabel = null;
        _pendingArrival = false;
        _expectedScene = null;
    }

    private void ResolvePlayerSpawn(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Additive || scene.name != _expectedScene) return;
        SceneManager.sceneLoaded -= ResolvePlayerSpawn;
        var source = _pendingSource;
        string targetPort = _pendingPort;
        string label = _pendingLabel;
        bool arrival = _pendingArrival;
        ClearPendingSpawn();
        var entrances = FindObjectsByType<TwnEntrance>(FindObjectsSortMode.None).Where(e => e.gameObject.scene == scene).ToArray();
        var exits = FindObjectsByType<TwnExit>(FindObjectsSortMode.None).Where(e => e.gameObject.scene == scene).ToArray();

        TwnEntrance entrance = null;
        TwnExit exit = null;
        if (!string.IsNullOrEmpty(targetPort))
        {
            entrance = entrances.FirstOrDefault(e => e.EntranceId == targetPort);
            if (entrance == null) exit = exits.FirstOrDefault(e => e.ExitId == targetPort);
        }
        else
        {
            entrance = !string.IsNullOrEmpty(label) ? entrances.FirstOrDefault(e => e.GetSpawn(label) != null) : null;
            if (entrance == null && arrival) entrance = entrances.FirstOrDefault();
        }
        TwnSpawn spawn = entrance != null ? entrance.GetSpawn(label) : exit != null ? exit.GetSpawn(label) : null;
        if (arrival && spawn == null && !string.IsNullOrEmpty(label))
            spawn = FindObjectsByType<TwnSpawn>(FindObjectsSortMode.None).FirstOrDefault(s => s.gameObject.scene == scene && s.Label == label);
        if (entrance == null && exit == null && spawn == null)
        {
            if (arrival) _logger.Info("TWN warp: using default spawn.");
            else Debug.LogError($"TWN: no port/spawn '{targetPort ?? label}' in '{scene.name}'.", this);
            return;
        }
        if (source != null && entrance != null)
        {
            var endpoint = Port(entrance.EntranceId);
            _forwardLinks[source.Key] = endpoint;
            // A shared merge entrance returns along the most recent arrival route.
            _returnLinks[endpoint.Key] = source;
        }
        Vector3 position = spawn != null ? spawn.transform.position : entrance != null ? entrance.transform.position : exit.transform.position;
        PlayerSceneData.PendingSpawnPosition = position;
        PlayerSceneData.HasPendingSpawn = true;
        var player = FindFirstObjectByType<PlayerSceneData>();
        Assert.IsNotNull(player);
        player.SceneSpawnPosition = position;
    }
}
