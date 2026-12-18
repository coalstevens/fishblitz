using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Assertions;

[RequireComponent(typeof(HeatSensitive))]
public class WoodRack : MonoBehaviour, IWeightyObjectReceiver, IWeightyObjectSource,
    UseItemInput.IUsableTarget, GameClock.ITickable, ISceneSaveable
{
    public sealed class LogState
    {
        public StoredWeightyObjectSaveData Item;
        public float DryingMinutes;
    }

    /// <summary>Rack-local saved contents and drying rules.</summary>
    public sealed class StateData
    {
        public const float DryingDuration = 2880f;
        public const float HeatedMultiplier = 12f;
        [JsonProperty(Required = Required.Always)] public int Capacity;
        [JsonProperty(Required = Required.Always)] public List<LogState> Logs = new();

        public bool TryStore(StoredWeightyObjectSaveData item)
        {
            if (!IsLog(item) || Logs.Count >= Capacity || Logs.Exists(log => log.Item.PersistentID == item.PersistentID)) return false;
            Logs.Add(new LogState { Item = item });
            return true;
        }

        public static bool IsLog(StoredWeightyObjectSaveData item) => item != null && !string.IsNullOrEmpty(item.PersistentID)
            && (item.TypeName == LogHeavyObjects.WetPrefabId && item.PrefabId == LogHeavyObjects.WetPrefabId
                || item.TypeName == LogHeavyObjects.DryPrefabId && item.PrefabId == LogHeavyObjects.DryPrefabId);

        public void Validate()
        {
            if (Capacity < 0 || Logs == null)
                throw new InvalidOperationException("Invalid saved woodrack state.");
            var ids = new HashSet<string>();
            foreach (var log in Logs)
                if (log == null || !IsLog(log.Item) || !ids.Add(log.Item.PersistentID)
                    || float.IsNaN(log.DryingMinutes) || float.IsInfinity(log.DryingMinutes) || log.DryingMinutes < 0f)
                    throw new InvalidOperationException("Invalid or duplicate stored log.");
        }

        public int AdvanceMinute(Temperature temperature)
        {
            int dried = 0;
            foreach (var log in Logs)
            {
                if (log.Item.TypeName != LogHeavyObjects.WetPrefabId) continue;
                log.DryingMinutes += temperature >= Temperature.Warm ? HeatedMultiplier : 1f;
                if (log.DryingMinutes < DryingDuration) continue;
                log.Item.TypeName = log.Item.PrefabId = LogHeavyObjects.DryPrefabId;
                log.Item.StateJson = null;
                log.DryingMinutes = 0f;
                dried++;
            }
            return dried;
        }
    }

    [SerializeField] private string _identifier = "WoodRackMedium";
    [SerializeField] private Sprite[] _rackSprites;
    [SerializeField, Min(0)] private int _rackLogCapacity = 18;
    [SerializeField, Min(0)] private int _startingWetLogs;
    [SerializeField, Min(0)] private int _startingDryLogs;
    [Tooltip("Renderer on the Visual sort-anchor child.")]
    [SerializeField] private SpriteRenderer _spriteRenderer;
    private StateData _state;
    private string _persistentID;
    private HeatSensitive _heatSensitive;
    private GameClock _clock;
    private bool _started;
    private bool _pendingDryingMessage;
    public string PrefabId => _identifier;
    public string PersistentID { get => _persistentID; set => _persistentID = value; }
    public int LogCount => SavedState.Logs.Count;
    public StateData SavedState
    {
        get
        {
            if (_state != null) return _state;
            _state = new StateData { Capacity = _rackLogCapacity };
            int wet = Mathf.Clamp(_startingWetLogs, 0, _rackLogCapacity);
            int dry = Mathf.Clamp(_startingDryLogs, 0, _rackLogCapacity - wet);
            for (int i = 0; i < wet; i++) AddStartingLog(true);
            for (int i = 0; i < dry; i++) AddStartingLog(false);
            return _state;
        }
    }

    private void Awake()
    {
        _heatSensitive = GetComponent<HeatSensitive>();
        UpdateRackSprite();
    }
    private void Start() { _started = true; SubscribeClock(); }
    private void OnEnable() { if (_started) SubscribeClock(); }
    private void SubscribeClock()
    {
        if (_clock != null) return;
        _clock = GameClock.Instance;
        Assert.IsNotNull(_clock);
        _clock.OnBeforeGameMinuteTick += OnGameMinuteTick;
    }
    private void OnDisable()
    {
        if (_clock != null) _clock.OnBeforeGameMinuteTick -= OnGameMinuteTick;
        _clock = null;
    }
    private void LateUpdate()
    {
        if (!_pendingDryingMessage || !Narrator.IsAvailable || OysterUtils.SmoothSceneManager.IsLoading) return;
        if (Narrator.TryPost("All logs on the woodrack have dried out.")) _pendingDryingMessage = false;
    }
    public void OnGameMinuteTick()
    {
        int dried = SavedState.AdvanceMinute(_heatSensitive.Temperature);
        if (dried > 0 && !SavedState.Logs.Exists(log => log.Item.TypeName == LogHeavyObjects.WetPrefabId))
            _pendingDryingMessage = true;
    }

    private void AddStartingLog(bool wet, float dryingMinutes = 0f) => _state.Logs.Add(new LogState
    {
        Item = StoredWeightyObjectSaveData.Capture(LogHeavyObjects.CreateStored(wet, transform.position)),
        DryingMinutes = Mathf.Max(0f, dryingMinutes)
    });

    private void UpdateRackSprite()
    {
        if (_spriteRenderer == null) _spriteRenderer = WorldObjectVisual.RendererFor(this);
        Assert.IsNotNull(_spriteRenderer);
        Assert.IsNotNull(_rackSprites);
        Assert.IsTrue(_rackSprites.Length > _rackLogCapacity, "Rack needs a sprite for every fill count, including empty.");
        _spriteRenderer.sprite = _rackSprites[Mathf.Clamp(LogCount, 0, _rackSprites.Length - 1)];
    }

    public bool TryAddItem(StoredWeightyObject item)
    {
        if (!isActiveAndEnabled || !LogHeavyObjects.IsLog(item)) return false;
        if (SavedState.Logs.Count >= SavedState.Capacity)
        {
            Narrator.TryPost("the rack is full.");
            return false;
        }
        if (!SavedState.TryStore(StoredWeightyObjectSaveData.Capture(item))) return false;
        UpdateRackSprite();
        return true;
    }

    public bool CursorInteract(Vector3 cursorLocation)
    {
        if (!isActiveAndEnabled) return false;
        if (LogCount == 0) return false;
        if (!SavedState.Logs.Exists(log => log.Item.TypeName == LogHeavyObjects.DryPrefabId))
        {
            Narrator.TryPost("this wood is wet.");
            return true;
        }
        var player = GameObject.FindGameObjectWithTag("Player");
        Assert.IsNotNull(player);
        var carry = player.GetComponent<PlayerCarry>();
        Assert.IsNotNull(carry);
        return TryTakeDryLog(carry);
    }

    public bool TryTakeDryLog(PlayerCarry carry)
    {
        if (!isActiveAndEnabled || carry == null) return false;
        int index = SavedState.Logs.FindIndex(log => log.Item.TypeName == LogHeavyObjects.DryPrefabId);
        if (index < 0) return false;
        var log = SavedState.Logs[index];
        var item = log.Item.Restore();
        if (item == null || !carry.HasEnoughSpace(item.Type.Weight)) return false;
        // Commit removal before carry notifications, including synchronous saves.
        SavedState.Logs.RemoveAt(index);
        if (!carry.TryReceiveWeightyObject(item))
        {
            SavedState.Logs.Insert(index, log);
            return false;
        }
        UpdateRackSprite();
        return true;
    }

    public string CaptureState() => JsonConvert.SerializeObject(SavedState);

    public void RestoreState(string json)
    {
        var restored = JsonConvert.DeserializeObject<StateData>(json);
        if (restored == null) throw new JsonSerializationException("Empty woodrack state.");
        restored.Validate();
        _state = restored;
        _pendingDryingMessage = false;
        UpdateRackSprite();
    }

    public void ResetState()
    {
        _pendingDryingMessage = false;
        if (_state == null) _state = new StateData { Capacity = _rackLogCapacity };
        else _state.Logs.Clear();
        int wet = Mathf.Clamp(_startingWetLogs, 0, _rackLogCapacity);
        int dry = Mathf.Clamp(_startingDryLogs, 0, _rackLogCapacity - wet);
        for (int i = 0; i < wet; i++) AddStartingLog(true);
        for (int i = 0; i < dry; i++) AddStartingLog(false);
        UpdateRackSprite();
    }
}
