using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Assertions;

[RequireComponent(typeof(HeatSensitive))]
public class WoodRack : MonoBehaviour, IWeightyObjectReceiver, IWeightyObjectSource,
    UseItemInput.IUsableTarget, GameClock.ITickable, ISceneSaveable
{
    private sealed class StoredLog
    {
        public StoredWeightyObject Item;
        public float DryingMinutes;
    }

    private sealed class StoredLogSaveData
    {
        public StoredWeightyObjectSaveData Item;
        public float DryingMinutes;
    }

    private sealed class WoodRackSaveData
    {
        // Null distinguishes legacy count/timer saves from a new, empty rack.
        public List<StoredLogSaveData> Logs;
    }

    private sealed class LegacySaveData
    {
        public int NumWetLogs;
        public int NumDryLogs;
        public List<float> LogTimers;
    }

    [SerializeField] private string _identifier = "WoodRack";
    [SerializeField] private Sprite[] _rackSprites;
    [SerializeField, Min(0)] private int _rackLogCapacity = 18;
    [SerializeField, Min(0)] private int _startingWetLogs;
    [SerializeField, Min(0)] private int _startingDryLogs;
    [Tooltip("Renderer on the Visual sort-anchor child, or the root on legacy racks.")]
    [SerializeField] private SpriteRenderer _spriteRenderer;

    private const float TimeToDryGameMinutes = 2880f;
    private const float HeatedDryingMultiplier = 12f;
    private readonly List<StoredLog> _logs = new();
    private HeatSensitive _heatSensitive;
    private GameClock _clock;
    private bool _initialized;
    private bool _started;

    public int LogCount { get { EnsureInitialized(); return _logs.Count; } }

    private void Awake()
    {
        _heatSensitive = GetComponent<HeatSensitive>();
        EnsureInitialized();
        UpdateRackSprite();
    }

    private void Start()
    {
        _started = true;
        SubscribeClock();
    }

    private void OnEnable()
    {
        if (_started) SubscribeClock();
    }

    private void SubscribeClock()
    {
        _clock = GameClock.Instance;
        Assert.IsNotNull(_clock);
        _clock.OnGameMinuteTick += OnGameMinuteTick;
    }

    private void OnDisable()
    {
        if (_clock != null) _clock.OnGameMinuteTick -= OnGameMinuteTick;
        _clock = null;
    }

    private void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;
        int wetCount = Mathf.Clamp(_startingWetLogs, 0, _rackLogCapacity);
        int dryCount = Mathf.Clamp(_startingDryLogs, 0, _rackLogCapacity - wetCount);
        for (int i = 0; i < wetCount; i++) AddStartingLog(true);
        for (int i = 0; i < dryCount; i++) AddStartingLog(false);
    }

    private void AddStartingLog(bool wet, float dryingMinutes = 0f)
    {
        _logs.Add(new StoredLog
        {
            Item = LogHeavyObjects.CreateStored(wet, transform.position),
            DryingMinutes = Mathf.Max(0f, dryingMinutes)
        });
    }

    private void UpdateRackSprite()
    {
        if (_spriteRenderer == null) _spriteRenderer = WorldObjectVisual.RendererFor(this);
        Assert.IsNotNull(_spriteRenderer);
        Assert.IsNotNull(_rackSprites);
        Assert.IsTrue(_rackSprites.Length > _rackLogCapacity, "Rack needs a sprite for every fill count, including empty.");
        // Preserve over-capacity legacy contents rather than silently deleting logs.
        _spriteRenderer.sprite = _rackSprites[Mathf.Clamp(_logs.Count, 0, _rackSprites.Length - 1)];
    }

    public void OnGameMinuteTick()
    {
        EnsureInitialized();
        if (_logs.Count == 0) return;
        if (_heatSensitive == null) _heatSensitive = GetComponent<HeatSensitive>();
        var temperature = _heatSensitive.Temperature;
        float increment = temperature is Temperature.Warm or Temperature.Hot ? HeatedDryingMultiplier : 1f;
        bool hadWetLogs = false;
        bool stillWetLogs = false;
        foreach (var log in _logs)
        {
            if (!LogHeavyObjects.IsWet(log.Item)) continue;
            hadWetLogs = true;
            log.DryingMinutes += increment;
            if (log.DryingMinutes >= TimeToDryGameMinutes)
            {
                log.Item = LogHeavyObjects.Dry(log.Item);
                log.DryingMinutes = 0f;
            }
            else stillWetLogs = true;
        }
        if (hadWetLogs && !stillWetLogs)
            Narrator.Instance?.PostMessage("All logs on the woodrack have dried out.");
    }

    // The carried-use caller pops only after acceptance; rejection never puts the item down.
    public bool TryAddItem(StoredWeightyObject item)
    {
        if (!isActiveAndEnabled || !LogHeavyObjects.IsLog(item)) return false;
        EnsureInitialized();
        if (_logs.Exists(log => log.Item.Record.PersistentID == item.Record.PersistentID)) return false;
        if (_logs.Count >= _rackLogCapacity)
        {
            Narrator.Instance?.PostMessage("the rack is full.");
            return false;
        }
        _logs.Add(new StoredLog { Item = item });
        UpdateRackSprite();
        return true;
    }

    public bool CursorInteract(Vector3 cursorLocation)
    {
        if (!isActiveAndEnabled) return false;
        EnsureInitialized();
        if (_logs.Count == 0) return false;
        if (!_logs.Exists(log => LogHeavyObjects.IsDry(log.Item)))
        {
            Narrator.Instance?.PostMessage("this wood is wet");
            return true;
        }
        var player = GameObject.FindGameObjectWithTag("Player");
        Assert.IsNotNull(player);
        var carry = player.GetComponent<PlayerCarry>();
        Assert.IsNotNull(carry);
        if (TryTakeDryLog(carry)) return true;
        Narrator.Instance?.PostMessage("I'm all full up");
        return false;
    }

    public bool TryTakeDryLog(PlayerCarry carry)
    {
        if (!isActiveAndEnabled || carry == null) return false;
        EnsureInitialized();
        int index = _logs.FindIndex(log => LogHeavyObjects.IsDry(log.Item));
        if (index < 0) return false;
        var log = _logs[index];
        if (!carry.HasEnoughSpace(log.Item.Type.Weight)) return false;
        // Remove before carry notifications, so a synchronous save sees exactly one owner.
        _logs.RemoveAt(index);
        if (!carry.TryReceiveWeightyObject(log.Item))
        {
            _logs.Insert(index, log);
            return false;
        }
        UpdateRackSprite();
        return true;
    }

    private string _persistentID;
    public string PrefabId => _identifier;
    public string PersistentID { get => _persistentID; set => _persistentID = value; }

    public string CaptureState()
    {
        EnsureInitialized();
        var saved = new WoodRackSaveData { Logs = new List<StoredLogSaveData>() };
        foreach (var log in _logs)
            saved.Logs.Add(new StoredLogSaveData
            {
                Item = StoredWeightyObjectSaveData.Capture(log.Item),
                DryingMinutes = log.DryingMinutes
            });
        return JsonConvert.SerializeObject(saved);
    }

    public void RestoreState(string json)
    {
        var saved = JsonConvert.DeserializeObject<WoodRackSaveData>(json);
        var restored = new List<StoredLog>();
        if (saved?.Logs != null)
        {
            var ids = new HashSet<string>();
            foreach (var entry in saved.Logs)
            {
                var item = entry?.Item?.Restore();
                if (!LogHeavyObjects.IsLog(item) || !ids.Add(item.Record.PersistentID))
                    throw new JsonSerializationException("WoodRack save contains an invalid or duplicate log record.");
                restored.Add(new StoredLog { Item = item, DryingMinutes = Mathf.Max(0f, entry.DryingMinutes) });
            }
        }
        else
        {
            var legacy = JsonConvert.DeserializeObject<LegacySaveData>(json);
            if (legacy == null) throw new JsonSerializationException("WoodRack save is empty.");
            for (int i = 0; i < legacy.NumWetLogs; i++)
                restored.Add(new StoredLog
                {
                    Item = LogHeavyObjects.CreateStored(true, transform.position),
                    DryingMinutes = legacy.LogTimers != null && i < legacy.LogTimers.Count
                        ? Mathf.Max(0f, legacy.LogTimers[i]) : 0f
                });
            for (int i = 0; i < legacy.NumDryLogs; i++)
                restored.Add(new StoredLog { Item = LogHeavyObjects.CreateStored(false, transform.position) });
        }
        _logs.Clear();
        _logs.AddRange(restored);
        _initialized = true;
        UpdateRackSprite();
    }

    public void ResetState()
    {
        _logs.Clear();
        _initialized = false;
        EnsureInitialized();
        UpdateRackSprite();
    }
}
