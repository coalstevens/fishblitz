using System;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Loaded fire behaviour and ordinary scene-saved fuel rules. Unloaded time is replayed on return.</summary>
[RequireComponent(typeof(LocalHeatSource))]
public abstract class FireWorldObject : MonoBehaviour, IWeightyObjectReceiver, UseItemInput.IUsableTarget, GameClock.ITickable, ISceneSaveable
{
    public enum FireStatus { Dead, Ready, Hot, Embers }

    /// <summary>Fire-local saved fuel rules.</summary>
    public sealed class StateData
    {
        public FireStatus State;
        public int FireDurationCounterGameMinutes;
        [JsonProperty(Required = Required.Always)] public int HotDuration = 60;
        [JsonProperty(Required = Required.Always)] public int EmbersDuration = 60;

        [JsonIgnore] public bool ProvidesHeat => State is FireStatus.Hot or FireStatus.Embers;
        [JsonIgnore] public int TotalDuration => HotDuration + EmbersDuration;
        [JsonIgnore] public int RemainingMinutes => ProvidesHeat
            ? Math.Max(0, TotalDuration - FireDurationCounterGameMinutes) : State == FireStatus.Ready ? TotalDuration : 0;

        public bool TryAddFuel()
        {
            if (State == FireStatus.Ready) return false;
            State = State == FireStatus.Dead ? FireStatus.Ready : FireStatus.Hot;
            FireDurationCounterGameMinutes = 0;
            return true;
        }

        public bool TryIgnite()
        {
            if (State != FireStatus.Ready) return false;
            State = FireStatus.Hot;
            FireDurationCounterGameMinutes = 0;
            return true;
        }

        public void AdvanceMinute()
        {
            if (!ProvidesHeat) return;
            FireDurationCounterGameMinutes++;
            if (FireDurationCounterGameMinutes >= TotalDuration) State = FireStatus.Dead;
            else if (FireDurationCounterGameMinutes >= HotDuration) State = FireStatus.Embers;
        }

        public void Validate()
        {
            if (HotDuration < 1 || EmbersDuration < 1 || (long)HotDuration + EmbersDuration > int.MaxValue
                || FireDurationCounterGameMinutes < 0 || !Enum.IsDefined(typeof(FireStatus), State))
                throw new InvalidOperationException("Invalid saved fire state.");
        }
    }

    [Tooltip("Animator on the Visual child; root remains the placement anchor.")]
    [SerializeField] private Animator _animator;
    [SerializeField] private SoundData _fireSound;
    [SerializeField] private AudioSource _audioSource;
    [Header("Embers Settings")]
    [SerializeField] private float _embersMinIntensity = 0.2f;
    [SerializeField] private float _embersMaxIntensity = 1f;
    [SerializeField] private int _embersDurationGameMinutes = 60;
    [Header("Hot Fire Settings")]
    [SerializeField] private float _fireMinIntensity = 1.3f;
    [SerializeField] private float _fireMaxIntensity = 2f;
    [SerializeField] private int _hotFireDurationGameMinutes = 60;
    [Header("Fuel display")]
    [SerializeField, Min(0f)] private float _fuelBarHeight = 2f;

    private StateData _state;
    private GameClock _clock;
    private bool _started;
    private LocalHeatSource _heat;
    private PulseLight _light;
    private Action _stopAudio;
    private FireStatus? _displayedState;
    private StoveFuelBar _fuelBar;
    private bool _showBarPending;
    private string _persistentID;
    public abstract string PrefabId { get; }
    protected virtual bool HasFuelDisplay => false;
    protected virtual bool HasColdMessage => false;
    public string PersistentID { get => _persistentID; set => _persistentID = value; }
    public LocalHeatSource HeatSource => _heat != null ? _heat : GetComponent<LocalHeatSource>();
    public StateData SavedState => _state ??= new StateData { HotDuration = Mathf.Max(1, _hotFireDurationGameMinutes),
        EmbersDuration = Mathf.Max(1, _embersDurationGameMinutes) };

    protected virtual void Awake()
    {
        if (_animator == null) _animator = WorldObjectVisual.AnimatorFor(this);
        Assert.IsNotNull(_animator);
        _heat = GetComponent<LocalHeatSource>();
        _light = GetComponentInChildren<PulseLight>(true);
        Assert.IsNotNull(_light);
    }

    protected virtual void Start()
    {
        _started = true;
        ApplyPresentation();
        SubscribeClock();
    }
    private void SubscribeClock()
    {
        if (_clock != null) return;
        _clock = GameClock.Instance;
        Assert.IsNotNull(_clock);
        _clock.OnGameMinuteTick += OnGameMinuteTick;
    }
    public void OnGameMinuteTick()
    {
        SavedState.AdvanceMinute();
        ApplyPresentation();
    }

    protected virtual void LateUpdate()
    {
        ApplyPresentation();
        if (!_showBarPending) return;
        if (_fuelBar == null)
        {
            var player = GameObject.FindGameObjectWithTag("Player");
            var reload = player != null ? player.GetComponentInChildren<ReloadBar>(true) : null;
            if (reload == null || reload.ProgressSprite == null) return;
            _fuelBar = StoveFuelBar.Create(this, reload.ProgressSprite, _fuelBarHeight);
        }
        _fuelBar.Reveal();
        _showBarPending = false;
    }

    public bool CursorInteract(Vector3 cursorLocation)
    {
        if (!isActiveAndEnabled) return false;
        if (SavedState.TryIgnite())
        {
            ApplyPresentation();
            Narrator.TryPost("the room grows warm.");
            RevealFuel();
            return true;
        }
        if (SavedState.ProvidesHeat)
        {
            RevealFuel();
            return HasFuelDisplay;
        }
        if (HasColdMessage) Narrator.TryPost("the stove is cold.");
        return true;
    }

    public bool TryAddItem(StoredWeightyObject item)
    {
        if (!isActiveAndEnabled || !FirewoodHeavyObjects.IsFirewood(item)) return false;
        bool wasBurning = SavedState.ProvidesHeat;
        if (!SavedState.TryAddFuel()) return false;
        ApplyPresentation();
        if (wasBurning) Narrator.TryPost("you stoke the flames.");
        RevealFuel();
        return true;
    }

    private void RevealFuel() { if (HasFuelDisplay) _showBarPending = true; }
    public void RefreshPresentation() => ApplyPresentation();

    private void ApplyPresentation()
    {
        if (!isActiveAndEnabled || _animator == null || _light == null || _displayedState == SavedState.State) return;
        _displayedState = SavedState.State;
        bool hot = SavedState.State == FireStatus.Hot;
        bool burning = SavedState.ProvidesHeat;
        _animator.speed = SavedState.State == FireStatus.Embers ? 0.05f : 1f;
        if (SavedState.State == FireStatus.Dead) _animator.Play("");
        _animator.Play(hot ? "HotFire" : SavedState.State.ToString());
        _heat.Temperature = Temperature.Warm;
        _heat.enabled = burning;
        _light.gameObject.SetActive(burning);
        if (burning) _light.SetIntensity(hot ? _fireMinIntensity : _embersMinIntensity, hot ? _fireMaxIntensity : _embersMaxIntensity);
        if (!hot) StopAudio();
        else if (_fireSound != null && _audioSource != null && _stopAudio == null)
            _stopAudio = AudioManager.PlayLoopingSFX(_audioSource, _fireSound);
    }

    protected virtual void OnEnable()
    {
        _displayedState = null;
        if (_started) SubscribeClock();
    }
    protected virtual void OnDisable()
    {
        StopAudio();
        _displayedState = null;
        _showBarPending = false;
        if (_fuelBar != null) _fuelBar.Hide();
        if (_clock != null) _clock.OnGameMinuteTick -= OnGameMinuteTick;
        _clock = null;
    }
    private void StopAudio() { _stopAudio?.Invoke(); _stopAudio = null; }

    public string CaptureState() => JsonConvert.SerializeObject(SavedState);

    public void RestoreState(string json)
    {
        var restored = JsonConvert.DeserializeObject<StateData>(json);
        if (restored == null) throw new JsonSerializationException("Empty fire state.");
        restored.Validate();
        _state = restored;
        _displayedState = null;
        ApplyPresentation();
    }

    public void ResetState() { }
}
