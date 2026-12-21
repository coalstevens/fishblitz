using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>Charge/cast/Drift/Ticker lifecycle, unlit views, and immediate heavy-fish rewards.</summary>
public class FishingGame : MonoBehaviour
{
    private static FishingGame _instance;
    public static FishingGame Instance => _instance;

    public enum RodPose { None, Charge, Cast, Casting, Fishing }
    public RodPose CurrentRodPose { get; private set; }
    public event Action RodPoseChanged;

    private void SetRodPose(RodPose pose)
    {
        if (CurrentRodPose == pose) return;
        CurrentRodPose = pose;
        RodPoseChanged?.Invoke();
    }

    [Header("Authored child views")]
    [SerializeField] private FishingPowerView _powerView;
    [SerializeField] private FishingDriftView _driftView;
    [SerializeField] private FishingTickerView _tickerView;
    [SerializeField] private FishingCatchView _catchView;

    [Header("Ticker Phase (model units)")]
    [SerializeField, Min(0.1f)] private float _barLength = 5f;
    [SerializeField, Min(0.01f)] private float _cursorSpeed = 2f;
    [SerializeField] private float[] _targetWidths = { 0.9f, 0.6f, 0.3f };
    [SerializeField, Min(0.01f)] private float _tickerDuration = 10f;
    [Header("Species")]
    [SerializeField] private GameObject _fishTypeContainer;

    [Header("Casting")]
    [SerializeField, Min(0.01f)] private float _castChargeDuration = 1f;
    [SerializeField, Min(0.01f)] private float _minimumCastDistance = 1f;
    [SerializeField, Min(0.01f)] private float _maximumCastDistance = 8f;
    [SerializeField, Min(0.01f)] private float _castGravity = 32f;
    [SerializeField, Min(1f)] private float _shortCastGravityMultiplier = 1.5f;
    [SerializeField, Min(0f)] private float _castLaunchHeight = 0.75f;

    [Header("Drift Phase")]
    [SerializeField, Min(0.01f)] private float _bobberSpeed = 1.75f;
    [SerializeField, Min(0f)] private float _bobberAcceleration = 5f;
    [SerializeField, Min(1f)] private float _bobberWidthPixels = 5f;
    [SerializeField, Min(0f)] private float _bankClearancePixels = 5f;
    private float _bobberRadius = 0.1f;
    [SerializeField, Min(0.01f)] private float _fishSwimSpeed = 2f;
    [SerializeField] private Vector2 _fishSpawnInterval = new(10f, 18f);
    [SerializeField, Min(0.01f)] private float _fishPassHalfRange = 3f;
    [SerializeField, Min(0f)] private float _silhouetteFadeDuration = 0.35f;

    [Header("Catch lob (visual only; hands own the fish immediately)")]
    [SerializeField, Min(0.01f)] private float _lobDuration = 0.65f;
    [SerializeField, Min(0f)] private float _lobHeight = 1.5f;

    [Header("Input diagnostics")]
    [SerializeField] private bool _logInputDiagnostics;

    [Header("Optional sounds")]
    [SerializeField] private SoundData _missedSound;
    [SerializeField] private SoundData _caughtSound;
    [SerializeField] private SoundData _hitTriggerSound;
    [SerializeField] private SoundData _reelingInSound;

    private PlayerCarry _carry;
    private PlayerState _state;
    private PlayerInput _input;
    private PlayerCaptureLogs _captureLogs;
    private PlayerEnergyManager _energy;
    private CarriedObjectsAnimatorController _carryView;
    private InputAction _useAction;
    private InputAction _moveAction;
    private InputAction _cancelAction;
    private CastPhase _castPhase;
    private Rod _castRod;
    private bool _isCharging;
    private bool _isCasting;
    private bool _isWindingUp;
    private PlayerAnimatorController _presentation;
    private Vector3 _castStart;
    private CastFlight _castFlight;
    private bool _castReleaseQueued;
    private float _chargeStartedAt;
    private float _releaseHeldSeconds;
    private float _castElapsed;
    private Vector3 _castOrigin;
    private Vector3 _castDirection;
    private Vector3 _castLanding;
    public bool IsCasting => _isCharging || _isWindingUp || _isCasting;
    private bool IsBusy => IsCasting || _isDrifting || _isTicking || _landing;

    private TickerPhase _tickerPhase;
    private DriftPhase _driftPhase;
    private FishingWaterArea _water;
    private bool _horizontal;
    private float _controlPlane;
    private float _nextFish;
    private bool _isDrifting;
    private bool _cancelQueued;
    private FishType _fishType;
    private readonly List<FishType> _fishTypes = new();
    private Action _unsubscribeState;
    private Vector3 _fishPosition;
    private bool _isTicking;
    private bool _clickQueued;
    private bool _clickWasReady;
    private bool _usePointerInput;
    private bool _landing;
    private float _lobElapsed;
    private StoredWeightyObject _caughtFish;
    private Action _stopReeling;

    private void Awake()
    {
        _instance = this;
        _carry = GetComponentInParent<PlayerCarry>();
        Assert.IsNotNull(_carry);
        _state = _carry.GetComponent<PlayerState>();
        _input = _carry.GetComponent<PlayerInput>();
        _captureLogs = _carry.GetComponent<PlayerCaptureLogs>();
        _energy = _carry.GetComponent<PlayerEnergyManager>();
        _carryView = _carry.GetComponentInChildren<CarriedObjectsAnimatorController>(true);
        _presentation = _carry.GetComponentInChildren<PlayerAnimatorController>(true);
        Assert.IsNotNull(_presentation);
        Assert.IsNotNull(_state);
        Assert.IsNotNull(_input);
        Assert.IsNotNull(_captureLogs);
        Assert.IsNotNull(_energy);
        Assert.IsNotNull(_carryView);
        Assert.IsNotNull(_fishTypeContainer);
        Assert.IsNotNull(_powerView);
        Assert.IsNotNull(_driftView);
        Assert.IsNotNull(_tickerView);
        Assert.IsNotNull(_catchView);
        foreach (var fish in _fishTypeContainer.GetComponentsInChildren<FishType>(true))
            if (fish.HasValidHeavyCatch()) _fishTypes.Add(fish);
        _powerView.SetVisible(false);
        _driftView.SetVisible(false);
        _tickerView.SetVisible(false);
        _catchView.Hide();
    }

    private void OnEnable()
    {
        _useAction = _input.actions.FindAction("Player/UseItem", true);
        _moveAction = _input.actions.FindAction("Player/Move", true);
        _cancelAction = _input.actions.FindAction("Player/Interact", true);
        // Callbacks only queue; UI checks and state changes happen after input processing.
        _useAction.started += OnClickStarted;
        _useAction.canceled += OnCastReleased;
        _cancelAction.started += OnCancelStarted;
        _unsubscribeState = _state.Current.OnChange(next =>
        {
            if (IsBusy && next != PlayerStates.Catching) CancelGame();
        });
    }

    private void OnDisable()
    {
        if (_useAction != null)
        {
            _useAction.started -= OnClickStarted;
            _useAction.canceled -= OnCastReleased;
        }
        if (_cancelAction != null) _cancelAction.started -= OnCancelStarted;
        _unsubscribeState?.Invoke();
        _unsubscribeState = null;
        CancelGame();
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    /// <summary>Reserve a rod press without requiring nearby water. Release determines the actual landing.</summary>
    public bool BeginCast(Rod rod, Vector2 direction)
    {
        if (IsBusy || !isActiveAndEnabled || rod == null || !_state.CanUseItem()
            || !_input.inputIsActive || !_useAction.enabled || !_energy.IsSufficientEnergyAvailable(rod)) return false;
        _castPhase = new CastPhase(_castChargeDuration, _minimumCastDistance, _maximumCastDistance);
        _castRod = rod;
        _horizontal = Mathf.Abs(direction.x) >= Mathf.Abs(direction.y);
        _castDirection = _horizontal
            ? (direction.x < 0f ? Vector3.left : Vector3.right)
            : (direction.y < 0f ? Vector3.down : Vector3.up);
        _castOrigin = _carry.transform.position;
        _controlPlane = _horizontal ? _castOrigin.y : _castOrigin.x;
        _chargeStartedAt = Time.time;
        _releaseHeldSeconds = 0f;
        // A tap can be pressed/released before this Update handles the queued tool use.
        _castReleaseQueued = !_useAction.IsPressed();
        _isCharging = true;
        _clickQueued = _cancelQueued = false;
        SetRodPose(RodPose.Charge);
        _state.TransitionTo(PlayerStates.Catching);
        _powerView.SetVisible(true);
        _powerView.Render(_castPhase.Power);
        return true;
    }

    private void BeginWindup()
    {
        _isCharging = _castReleaseQueued = false;
        _isWindingUp = true;
        _castElapsed = 0f;
        _powerView.SetVisible(false);
        SetRodPose(RodPose.Cast);
    }

    private void LaunchCast()
    {
        _isWindingUp = false;
        _castLanding = _castOrigin + _castDirection * _castPhase.Distance;
        var maps = FindObjectsByType<Tilemap>();
        // Invalid landings still get a lob, using native art scale if there is no water sprite.
        if (!TryGetWaterPixelSize(maps, _castLanding, out float pixelSize))
            pixelSize = 1f / _driftView.BobberSprite.pixelsPerUnit;
        _bobberRadius = _bobberWidthPixels * pixelSize * 0.5f;
        _isCharging = _castReleaseQueued = false;
        _isCasting = true;
        _castElapsed = 0f;
        _powerView.SetVisible(false);
        _castStart = _presentation != null ? _presentation.CastBobberReleasePosition
            : _castOrigin + Vector3.up * _castLaunchHeight;
        Vector3 releaseVelocity = _presentation != null ? _presentation.CastBobberReleaseVelocity
            : new Vector3(_castDirection.x < 0f ? -32f : 32f, 18f) / (32f * 0.085f);
        _castFlight = new CastFlight(_castOrigin, _castStart, _castLanding, releaseVelocity,
            _castPhase.Power, _castGravity, _shortCastGravityMultiplier);
        SetRodPose(RodPose.Casting);
        _driftView.SetVisible(true);
        _driftView.HideFish();
        RefreshBobberView(_castStart);
    }

    private static bool TryGetWaterPixelSize(IEnumerable<Tilemap> maps, Vector3 target, out float pixelSize)
    {
        foreach (var map in maps)
            if (PlayerCursor.HasTileOnLayer(map, target, Rod.FishableWaterLayer)
                && FishingWaterArea.TryGetPixelSize(map, target, out pixelSize)) return true;
        pixelSize = 0f;
        return false;
    }

    private bool TryPrepareDrift()
    {
        var maps = FindObjectsByType<Tilemap>();
        if (!TryGetWaterPixelSize(maps, _castLanding, out float pixelSize)) return false;
        _bobberRadius = _bobberWidthPixels * pixelSize * 0.5f;
        // Cover the full art, including its slightly greater height, even with reduced bank tuning.
        Sprite bobberSprite = _driftView.BobberSprite;
        float halfHeight = _bobberRadius * bobberSprite.bounds.size.y / bobberSprite.bounds.size.x;
        float clearance = Mathf.Max(_bankClearancePixels * pixelSize, _bobberRadius, halfHeight);
        var water = new FishingWaterArea(maps);
        if (!water.TryGetSpan(_castLanding, _horizontal, out float waterMinimum, out float waterMaximum,
                clearance, requireSeedInside: true)) return false;
        float origin = _horizontal ? _castOrigin.x : _castOrigin.y;
        float landing = _horizontal ? _castLanding.x : _castLanding.y;
        if (!_castPhase.TryLimitSpan(origin, landing, waterMinimum, waterMaximum, out float minimum, out float maximum))
            return false;
        _water = water;
        _driftPhase = new DriftPhase(minimum, maximum, _bobberRadius, _bobberSpeed,
            _driftView.SilhouetteSize.x, _driftView.SilhouetteSize.y, 0f, landing, _bobberAcceleration);
        return _fishType == null || HasCrossingWater();
    }

    private void CompleteCast()
    {
        // Eligibility is sampled at touchdown. Empty waters are still castable.
        _fishType = SelectFish();
        if (_castRod == null || !_energy.IsSufficientEnergyAvailable(_castRod) || !TryPrepareDrift())
        {
            PlaySound(_missedSound);
            CancelGame();
            return;
        }
        // Only a valid, playable water landing commits energy. Nothing is charged for a failed cast.
        _energy.DepleteEnergy(_castRod.EnergyCost);
        _castRod = null;
        _castPhase = null;
        _isCasting = false;
        _castFlight = null;
        _isDrifting = true;
        _clickQueued = _cancelQueued = false;
        _nextFish = NextFishDelay();
        SetRodPose(RodPose.Fishing);
        RefreshDriftView();
    }

    public void ReelInLine() => CancelGame();

    private FishType SelectFish()
    {
        FishType fish = null;
        int count = 0;
        string scene = SceneManager.GetActiveScene().name;
        var clock = GameClock.Instance;
        // Reservoir sampling keeps selection uniform without a temporary candidates list.
        foreach (var candidate in _fishTypes)
            if (candidate != null && candidate.IsCatchableIn(scene)
                && candidate.SpawnableSeasons.Contains(clock.GameSeason)
                && candidate.SpawnablePeriods.Contains(clock.GameDayPeriod)
                && _carry.HasEnoughSpace(candidate.CaughtObject.Weight)
                && UnityEngine.Random.Range(0, ++count) == 0)
                fish = candidate;
        return fish;
    }

    private void BeginTickerPhase()
    {
        _isDrifting = false;
        _driftPhase = null;
        _water = null;
        _driftView.HoldHookedFish(_fishPosition);
        _tickerPhase = new TickerPhase(_barLength, _cursorSpeed, _targetWidths, _tickerDuration);
        _tickerView.BeginIntro(_fishPosition);
        _isTicking = true;
        _clickQueued = false;
        _state.TransitionTo(PlayerStates.Catching);
        if (_reelingInSound != null)
            _stopReeling = PlayerAudioManager.Instance.PlayLooping(_reelingInSound);
        RefreshTickerView();
    }

    private void Update()
    {
        if (!IsBusy) return;
        if (_state.Current.Value != PlayerStates.Catching || !_input.inputIsActive || !_useAction.enabled)
        {
            CancelGame();
            return;
        }
        if (_cancelQueued && (IsCasting || _isDrifting))
        {
            CancelGame();
            return;
        }
        if (_isCharging)
        {
            _castPhase.SetHeldTime(_castReleaseQueued ? _releaseHeldSeconds : Time.time - _chargeStartedAt);
            return;
        }
        if (_isWindingUp || _isCasting)
        {
            _castElapsed += Time.deltaTime;
            return;
        }
        if (_landing)
        {
            _lobElapsed += Time.deltaTime;
            // Damage/load transfers can remove the fish; never recreate it from the visual.
            if (!_carryView.TryGetItemRenderer(_caughtFish, out _) || _lobElapsed >= _lobDuration)
                FinishLanding();
            return;
        }
        // Drift/Ticker advance in LateUpdate, after UseItem is judged against the last render.
    }

    private void AdvanceDrift(float deltaTime)
    {
        Vector2 move = _moveAction.ReadValue<Vector2>();
        bool hadFish = _driftPhase.HasFish;
        _driftPhase.Advance(_horizontal ? move.x : move.y, deltaTime);
        if (hadFish && !_driftPhase.HasFish) _nextFish = NextFishDelay();
        if (_fishType == null || _driftPhase.HasFish) return;
        _nextFish -= deltaTime;
        if (_nextFish > 0f) return;
        SpawnFishPass();
        _nextFish = NextFishDelay();
    }

    private bool IsUseBlockedByUI => _usePointerInput && EventSystem.current != null
        && EventSystem.current.IsPointerOverGameObject();

    private void TraceInput(string reason)
    {
        if (_logInputDiagnostics) Debug.Log($"Fishing UseItem: {reason}", this);
    }

    private void AdvanceTicker(float deltaTime)
    {
        _tickerPhase.Advance(_tickerView.AdvancePresentation(deltaTime));
        if (!_tickerView.IsHookPlaying) _driftView.SetVisible(false);
        if (_tickerPhase.HasTimedOut)
        {
            TraceInput("ticker timed out");
            PlaySound(_missedSound);
            CancelGame();
        }
    }

    private void LateUpdate()
    {
        // EventSystem has updated this frame before LateUpdate. Never query its
        // pointer state inside InputAction callbacks (which run during input processing).
        if (IsCasting)
        {
            if (_state.Current.Value != PlayerStates.Catching || !_input.inputIsActive || !_useAction.enabled)
            {
                CancelGame();
                return;
            }
            if (_isCharging)
            {
                _powerView.Render(_castPhase.Power);
                if (_castReleaseQueued && Time.timeScale > 0f)
                {
                    if (IsUseBlockedByUI)
                    {
                        TraceInput("cast release blocked by UI");
                        CancelGame();
                    }
                    else BeginWindup();
                }
            }
            else if (_isWindingUp)
            {
                if (_castElapsed >= _presentation.CastReleaseTime) LaunchCast();
            }
            else
            {
                RefreshBobberView(_castFlight.Evaluate(_castElapsed));
                if (_castElapsed >= _castFlight.Duration) CompleteCast();
            }
            return;
        }
        if (_isTicking || _isDrifting)
        {
            bool wasTicking = _isTicking;
            if (_clickQueued)
            {
                _clickQueued = false;
                if (!_input.inputIsActive || !_useAction.enabled || Time.timeScale <= 0f)
                    TraceInput("input disabled or paused");
                else if (IsUseBlockedByUI) TraceInput("blocked by UI");
                else if (!_clickWasReady) TraceInput("intro not ready");
                else ProcessClick();
            }
            // Judge against the model that produced the last displayed frame, then move.
            // A hook starts a fresh intro: don't consume the preceding Drift frame's delta.
            if (_isTicking && wasTicking) AdvanceTicker(Time.deltaTime);
            if (_isDrifting) AdvanceDrift(Time.deltaTime);
            if (_isTicking) RefreshTickerView();
            if (_isDrifting) RefreshDriftView();
        }
        if (!_landing || !_carryView.TryGetItemRenderer(_caughtFish, out var hand)) return;
        float t = Mathf.Clamp01(_lobElapsed / _lobDuration);
        _catchView.Render(EvaluateLob(_fishPosition, hand.transform.position, t, _lobHeight), hand.transform);
    }

    public static Vector3 EvaluateLob(Vector3 start, Vector3 end, float t, float height) =>
        Vector3.Lerp(start, end, t) + Vector3.up * (4f * height * t * (1f - t));

    private void OnClickStarted(InputAction.CallbackContext context)
    {
        _usePointerInput = context.control.device is Pointer;
        if (!_isDrifting && !_isTicking) return;
        _clickWasReady = _isDrifting || _tickerView.IsReady;
        _clickQueued = true;
    }

    private void OnCastReleased(InputAction.CallbackContext context)
    {
        if (!_isCharging || _castReleaseQueued) return;
        _releaseHeldSeconds = Time.time - _chargeStartedAt;
        _castReleaseQueued = true;
    }

    private void OnCancelStarted(InputAction.CallbackContext context)
    {
        if (IsCasting || _isDrifting) _cancelQueued = true;
    }

    private void ProcessClick()
    {
        if (_isDrifting)
        {
            if (!_driftPhase.CanHook())
            {
                TraceInput("off-fish press ended cast");
                PlaySound(_missedSound);
                CancelGame();
                return;
            }
            _fishPosition = DriftWorldPosition(_driftPhase.FishAlong, _driftPhase.FishAcross);
            TraceInput("fish hooked");
            PlaySound(_hitTriggerSound);
            BeginTickerPhase();
            return;
        }
        if (!_tickerView.IsReady) return;
        switch (_tickerPhase.Click())
        {
            case TickerPhase.ClickResult.Ignored:
                TraceInput("ticker lockout or finished");
                break;
            case TickerPhase.ClickResult.Hit:
                TraceInput("ticker hit");
                PlaySound(_hitTriggerSound);
                break;
            case TickerPhase.ClickResult.Caught:
                TraceInput("fish caught");
                CatchFish();
                break;
            case TickerPhase.ClickResult.Missed:
                TraceInput("off-target press ended cast");
                PlaySound(_missedSound);
                CancelGame();
                break;
        }
    }

    private void CatchFish()
    {
        _driftView.SetVisible(false);
        _tickerView.SetVisible(false);
        StopReeling();
        // Capacity can change during a cast. Never overflow or fall back to inventory.
        if (!_carry.HasEnoughSpace(_fishType.CaughtObject.Weight))
        {
            PlaySound(_missedSound);
            CancelGame();
            return;
        }
        _isTicking = false;
        _caughtFish = _fishType.CreateCatch(_carry.transform.position);
        _carryView.SetItemInFlight(_caughtFish.Record.PersistentID, true);
        _landing = true;
        _lobElapsed = 0f;
        // Ownership commits before animation: saving/quitting mid-lob keeps exactly one fish.
        _carry.Push(_caughtFish);
        _captureLogs.FishingLog.AddToLog(_fishType.CaughtObject.name);
        PlaySound(_caughtSound);
        _catchView.Show(_caughtFish.Type.NSCarry, _fishPosition);
    }

    private void FinishLanding()
    {
        ClearLandingVisual();
        SetRodPose(RodPose.None);
        if (_state.Current.Value == PlayerStates.Catching) _state.TransitionTo(PlayerStates.Idle);
    }

    private void CancelGame()
    {
        bool ownedState = IsBusy;
        _isCharging = _isWindingUp = _isCasting = _castReleaseQueued = false;
        _castRod = null;
        _castPhase = null;
        _castFlight = null;
        if (_powerView != null) _powerView.SetVisible(false);
        _isDrifting = _isTicking = _clickQueued = _cancelQueued = false;
        _driftPhase = null;
        _water = null;
        _fishType = null;
        if (_driftView != null) _driftView.SetVisible(false);
        StopReeling();
        ClearLandingVisual();
        if (_tickerView != null) _tickerView.SetVisible(false);
        SetRodPose(RodPose.None);
        if (ownedState && _state != null && _state.Current.Value is PlayerStates.Fishing or PlayerStates.Catching)
            _state.TransitionTo(PlayerStates.Idle);
    }

    private void ClearLandingVisual()
    {
        if (_caughtFish != null && _carryView != null)
            _carryView.SetItemInFlight(_caughtFish.Record.PersistentID, false);
        _caughtFish = null;
        _landing = false;
        if (_catchView != null) _catchView.Hide();
    }

    private void StopReeling()
    {
        _stopReeling?.Invoke();
        _stopReeling = null;
    }

    private static void PlaySound(SoundData sound)
    {
        if (sound != null) PlayerAudioManager.Instance.PlayOneShot(sound);
    }

    private Vector3 DriftWorldPosition(float along, float across = 0f) => _horizontal
        ? new Vector3(along, _controlPlane + across, _carry.transform.position.z)
        : new Vector3(_controlPlane + across, along, _carry.transform.position.z);

    private bool TryGetFishPath(float along, out float start, out float end)
    {
        Vector3 crossing = DriftWorldPosition(along);
        // Sweep the full rotated sprite rectangle, not just its centreline. Nearby banks,
        // dry notches and islands must constrain the whole pass, including entry/exit.
        if (!_water.TryGetSpan(crossing, !_horizontal, out start, out end,
                _driftView.SilhouetteSize.x * 0.5f, requireSeedInside: true,
                transverseClearance: _driftView.SilhouetteSize.y * 0.5f)) return false;
        // Limit distance perpendicular to the bobber action line, on either cast axis.
        // Intersect with the footprint-safe water span; never extend a path onto land.
        start = Mathf.Max(start - _controlPlane, -_fishPassHalfRange);
        end = Mathf.Min(end - _controlPlane, _fishPassHalfRange);
        return start < -_bobberRadius && end > _bobberRadius;
    }

    private bool HasCrossingWater()
    {
        for (int i = 0; i <= 16; i++)
            if (TryGetFishPath(Mathf.Lerp(_driftPhase.Minimum, _driftPhase.Maximum, i / 16f), out _, out _))
                return true;
        return false;
    }

    private float NextFishDelay() => UnityEngine.Random.Range(_fishSpawnInterval.x, _fishSpawnInterval.y);

    private void SpawnFishPass()
    {
        if (_fishType == null) return;
        for (int i = 0; i < 29; i++)
        {
            float along = i < 12
                ? UnityEngine.Random.Range(_driftPhase.Minimum, _driftPhase.Maximum)
                : Mathf.Lerp(_driftPhase.Minimum, _driftPhase.Maximum, (i - 12) / 16f);
            if (!TryGetFishPath(along, out float low, out float high)) continue;
            bool forward = UnityEngine.Random.value > 0.5f;
            if (!_driftPhase.TrySpawnFish(along, forward ? low : high, forward ? high : low, _fishSwimSpeed)) continue;
            _driftView.SetFishDirection(forward);
            return;
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!_isDrifting || _driftPhase == null || _carry == null) return;
        Color previousColor = Gizmos.color;
        Gizmos.color = new Color(0.8f, 0.95f, 1f);
        Gizmos.DrawLine(DriftWorldPosition(_driftPhase.Minimum), DriftWorldPosition(_driftPhase.Maximum));
        Gizmos.color = previousColor;
    }
#endif

    private void RefreshDriftView()
    {
        RefreshBobberView(DriftWorldPosition(_driftPhase.Bobber));
        _driftView.RenderFish(_driftPhase.HasFish,
            DriftWorldPosition(_driftPhase.FishAlong, _driftPhase.FishAcross), _horizontal,
            _driftPhase.GetFishOpacity(_silhouetteFadeDuration));
    }

    private void RefreshBobberView(Vector3 position) =>
        _driftView.RenderBobber(position, _bobberRadius,
            _presentation != null ? _presentation.FishingRodTipPosition
                : _carry.transform.position + Vector3.up * _castLaunchHeight, onWater: _isDrifting);

    private void RefreshTickerView() => _tickerView.Render(_tickerPhase, _barLength);
}
