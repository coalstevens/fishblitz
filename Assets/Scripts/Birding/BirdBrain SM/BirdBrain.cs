using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.Assertions;
using ReactiveUnity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;

// TODOS
// Water Landing? Ducks?
// might be a bug when the bird is hopping on the ground and the state changes during this process?
// ^ does this make the bird slide along the ground in idle positon?

[Serializable]
[RequireComponent(typeof(Rigidbody2D), typeof(BirdAnimatorController))]
[RequireComponent(typeof(SortingGroup), typeof(DynamicSpriteSorting))]
[RequireComponent(typeof(BirdContactProfile))]
public partial class BirdBrain : MonoBehaviour, IFlockMate
{
    public class BirdInstanceData
    {
        [SerializeField] public GameClock.DayPeriods PeriodSpawned;
        [SerializeField] public GameClock.Seasons SeasonSpawned;
        public Vector3 SpawnPosition;
        public Reactive<bool> IsTagged = new Reactive<bool>(false);

        public void Tag(BirdSpeciesData SpeciesData)
        {
            IsTagged.Value = true;
            if (SpeciesData.CaptureSoundData != null)
                AudioManager.PlaySFX(AudioManager.Instance.GetComponent<AudioSource>(), SpeciesData.CaptureSoundData);
            FindAnyObjectByType<PlayerCaptureLogs>().BirdingLog.AddToLog(SpeciesData.SpeciesName);
        }
    }

    public interface IBirdState
    {
        public void Enter(BirdBrain bird);
        public void FixedUpdate(BirdBrain bird);
        public void Exit(BirdBrain bird);
        public void DrawGizmos(BirdBrain bird);
    }

    public interface IBirdLandingSpot
    {
        public Vector2 GetPositionTarget();
        public void OnBirdEntry(BirdBrain bird);
        public void OnBirdExit(BirdBrain bird);
        public int GetSortingOrder();
    }

    public interface IShelterable : IBirdLandingSpot { };

    public interface IPerchable : IBirdLandingSpot
    {
        public bool IsThereSpace();
        public void ReserveSpace(BirdBrain bird);
    }
    public interface IPerchableLowElevation : IPerchable { };
    public interface IPerchableHighElevation : IPerchable { };

    [Header("General")]
    [SerializeField] private Animator _TAG;
    [SerializeField] private float _flyingDrag = 2f;
    [SerializeField] private float _groundedDrag = 10f;

    [Header("Water terrain lookup")]
    [SerializeField] private LayerMask _water;

    [Header("Monitor")]
    public BirdSpeciesData SpeciesData;
    private CircleCollider2D ViewDistance => _nearbyBirdsTracker.Range;

    private delegate void BirdStateChangeHandler(BirdBrain bird, Vector2 targetPosition, IBirdState newState);
    private static event BirdStateChangeHandler BirdStateChanged;

    // Properties
    public IBirdState BirdState { get => _birdState; }
    public BirdBehaviourConfig Config { get => SpeciesData.BehaviourConfig; }
    private static readonly List<BirdBrain> _activeBirds = new();
    public static IReadOnlyList<BirdBrain> ActiveBirds => _activeBirds;
    public bool IsLowFlying => _birdState is LowFlyingState or FleeingState;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry()
    {
        _activeBirds.Clear();
        BirdStateChanged = null;
    }

    // State
    public string _stateName;
    public string _previousStateName;
    private IBirdState _birdState;
    private IBirdState _previousBirdState;
    private CompassDirection _facingDirection = CompassDirection.West;
    public float _behaviorDuration = 0;
    private float _behaviorElapsed = 0;
    public Vector2 TargetPosition = Vector2.zero;
    public IBirdLandingSpot LandingTargetSpot;
    private float _lastFlockReactionTime = 0;
    private bool _isReacting = false;
    private bool _isFrightened = false;

    // States
    [HideInInspector] public BirdInstanceData InstanceData;
    private LowFlyingState LowFlying = new();
    private LandingState Landing = new();
    private ShelteredState Sheltered = new();
    private PerchedState Perched = new();
    private GroundedState Grounded = new();
    private FleeingState Fleeing = new();
    private HighFlyingState HighFlying = new();
    private HighLandingState HighLanding = new();

    // References
    private BirdAnimatorController _animator;
    private SortingGroup _sortingGroup;
    private DynamicSpriteSorting _spriteSorting;
    private NearbyBirdTracker _nearbyBirdsTracker;
    private ParticleSystem _leafSplash;
    private Renderer _leafSplashRenderer;
    private Rigidbody2D _rb;
    private BirdContactProfile _contacts;
    private bool _started;
    private SceneBounds _sceneBounds;
    private List<Tilemap> _waterTilemaps;

    // Hooks
    public Func<Vector2> GetNewSpawnPoint;
    private Action _unsubscribe;

    private void Start()
    {
        _rb = GetComponent<Rigidbody2D>();
        _animator = GetComponent<BirdAnimatorController>();
        _sortingGroup = GetComponent<SortingGroup>();
        _spriteSorting = GetComponent<DynamicSpriteSorting>();
        _nearbyBirdsTracker = GetComponentInChildren<NearbyBirdTracker>();
        _leafSplash = GetComponentInChildren<ParticleSystem>();
        _leafSplashRenderer = _leafSplash.GetComponent<Renderer>();
        _sceneBounds = SceneBounds.FindInScene(gameObject.scene);
        _waterTilemaps = GetTilemapsInLayerMask(_water);

        Assert.IsNotNull(_sceneBounds, "Birds need a SceneBounds owner in their scene.");
        Assert.IsNotNull(_nearbyBirdsTracker);
        Assert.IsNotNull(_leafSplash);
        Assert.IsNotNull(_leafSplashRenderer);

        TargetPosition = transform.position;
        _started = true;
        TransitionToState(LowFlying);
    }


    public List<Tilemap> GetTilemapsInLayerMask(LayerMask mask)
    {
        List<Tilemap> results = new List<Tilemap>();

        Tilemap[] allTilemaps = FindObjectsByType<Tilemap>();
        foreach (var tilemap in allTilemaps)
        {
            if (((1 << tilemap.gameObject.layer) & mask) != 0)
            {
                results.Add(tilemap);
            }
        }
        return results;
    }

    private void FixedUpdate()
    {
        if (_isFrightened && _birdState is not FleeingState)
            TransitionToState(Fleeing);
        UpdateStateText();
        CheckWorldExit();
        UpdateFacingDirection();
        _birdState?.FixedUpdate(this);
    }

    private void OnEnable()
    {
        if (!_activeBirds.Contains(this)) _activeBirds.Add(this);
        BirdStateChanged -= ReactToNearbyBirdStateChange;
        BirdStateChanged += ReactToNearbyBirdStateChange;
        if (_started)
        {
            TransitionToState(LowFlying);
            if (InstanceData != null) SetTagListener();
        }
    }

    private void OnDisable()
    {
        _activeBirds.Remove(this);
        BirdStateChanged -= ReactToNearbyBirdStateChange;
        StopAllCoroutines();
        _isReacting = false;
        _birdState?.Exit(this);
        _birdState = null;
        // Also release a perch reserved during an interrupted landing.
        LandingTargetSpot?.OnBirdExit(this);
        LandingTargetSpot = null;
        if (_contacts != null && _contacts.Solid != null) _contacts.Solid.enabled = false;
        _unsubscribe?.Invoke();
        _unsubscribe = null;
    }

    public void SetTagListener()
    {
        _unsubscribe?.Invoke();
        _unsubscribe = InstanceData.IsTagged.OnChange((curr) => PlayTagAnimation(curr));
    }

    private void PlayTagAnimation(bool isTagged)
    {
        if (!isTagged)
            return;
        _TAG.gameObject.SetActive(true);
        _TAG.Play("TAG!");
        StartCoroutine(WaitForAnimationToEnd());
    }

    private IEnumerator WaitForAnimationToEnd()
    {
        // wait for animation to start
        yield return null;

        while (_TAG.GetCurrentAnimatorStateInfo(0).normalizedTime < 0.99f)
            yield return null;
        _TAG.gameObject.SetActive(false);
    }

    private void ReactToNearbyBirdStateChange(BirdBrain thatBird, Vector2 thatBirdTargetPosition, IBirdState thatBirdNewState)
    {
        // AKA GoBeWithYourFlockieBoys()
        if (Time.time - _lastFlockReactionTime < Config.ReactionCooldownSecs) return;
        if (thatBird == null) return; // that bird don't be
        if (_nearbyBirdsTracker == null) return;
        if (thatBird == this) return; // that bird be this bird 
        if (!SpeciesData.FlockableSpecies.Contains(thatBird.SpeciesData)) return;
        if (!_nearbyBirdsTracker.NearbyBirds.Contains(thatBird)) return; // that bird ain't nearby 

        // Fleeing beats following the flock
        if (_birdState is FleeingState)
            return;

        // Flee with the flock!
        if (thatBirdNewState is FleeingState && _birdState is not FleeingState)
        {
            StartCoroutine(ReactiveTransitionToStateWithDelay(Fleeing));
            return;
        }

        // React to a landing flockmate by landing near them, from Low Flying
        if (thatBirdNewState is LandingState && _birdState is LowFlyingState)
        {
            Landing.SetLandingTargetArea(Config.LowLanding.FlockLandingCircleRadius, thatBirdTargetPosition);
            StartCoroutine(ReactiveTransitionToStateWithDelay(Landing));
            return;
        }

        // React to a landing flockmate by landing near them, from High Flying
        if (thatBirdNewState is HighLandingState && _birdState is HighFlyingState)
        {
            HighLanding.SetLandingCircle(Config.HighLanding.FlockLandingAreaRadius, thatBirdTargetPosition); // react by landing near that bird
            StartCoroutine(ReactiveTransitionToStateWithDelay(HighLanding));
            return;
        }

        // Fly Low with that bird
        if (thatBirdNewState is LowFlyingState && _birdState is not LowFlyingState)
        {
            StartCoroutine(ReactiveTransitionToStateWithDelay(LowFlying));
            return;
        }

        // Fly High with that bird
        if (thatBirdNewState is HighFlyingState && _birdState is not HighFlyingState)
        {
            StartCoroutine(ReactiveTransitionToStateWithDelay(HighFlying));
            return;
        }
    }

    private IEnumerator ReactiveTransitionToStateWithDelay(IBirdState newState)
    {
        _lastFlockReactionTime = Time.time;
        _isReacting = true;
        float _delay = UnityEngine.Random.Range(Config.ReactionTimeRangeSecs.x, Config.ReactionTimeRangeSecs.y);
        yield return new WaitForSeconds(_delay);
        _isReacting = false;
        TransitionToState(newState);
    }

    private void TransitionToState(IBirdState newState)
    {
        if (newState == null)
        {
            Debug.LogError("Unexpected code path.");
            return;
        }

        // ignore any other transitions while bird is reacting
        if (_isReacting)
            return;

        _birdState?.Exit(this);
        if ((_birdState is LandingState or HighLandingState) && newState is not PerchedState
            && newState is not ShelteredState && LandingTargetSpot != null)
        {
            LandingTargetSpot.OnBirdExit(this);
            LandingTargetSpot = null;
        }
        _previousBirdState = _birdState;
        _birdState = newState;
        _birdState.Enter(this);
        ApplyContactProfile();
        BirdStateChanged?.Invoke(this, TargetPosition, newState); // after state and contacts agree
    }

    private void ApplyContactProfile()
    {
        var band = _birdState switch
        {
            GroundedState => BirdContactProfile.Bands.Grounded,
            HighFlyingState or HighLandingState => BirdContactProfile.Bands.Soaring,
            PerchedState => BirdContactProfile.Bands.Perched,
            ShelteredState => BirdContactProfile.Bands.Sheltered,
            _ => BirdContactProfile.Bands.LowFlight
        };
        Transform shelter = _birdState is LandingState && Landing.IsShelterApproach(this)
            ? (LandingTargetSpot as Component)?.transform : null;
        _contacts.Apply(band, Config.Grounded.CanSwim, shelter);
    }

    private void CheckWorldExit()
    {
        if (!_sceneBounds.Contains(transform.position))
        {
            transform.position = GetNewSpawnPoint(); // respawn 
            // Destroy(gameObject);
        }
    }

    private bool HasBehaviorTimerElapsed()
    {
        _behaviorElapsed += Time.fixedDeltaTime;
        if (_behaviorElapsed >= _behaviorDuration)
        {
            _behaviorElapsed = 0;
            return true;
        }
        return false;
    }

    private void UpdateFacingDirection()
    {
        CompassDirection previousDirection = _facingDirection;

        if (_rb.linearVelocity.x > 0)
            _facingDirection = CompassDirection.East;
        else if (_rb.linearVelocity.x < 0)
            _facingDirection = CompassDirection.West;

        if (previousDirection != _facingDirection)
            _animator.MatchAnimationToFacingDirection(_facingDirection);
    }

    public void FrightenBird()
    {
        return;
        _isFrightened = true;
    }

    private void UpdateStateText()
    {
        _stateName = _birdState?.GetType().Name.Replace("State", "") ?? "";
        _previousStateName = _previousBirdState?.GetType().Name.Replace("State", "") ?? "";
    }

    private bool TrySetLandingSpotOfType<T>(Vector2 landingCircleCenter, float landingCircleRadius) where T : IBirdLandingSpot
    {
        List<Collider2D> _collidersInLandingCircle = Physics2D.OverlapCircleAll(landingCircleCenter, landingCircleRadius).ToList();
        List<T> _availableSpots = new();

        foreach (var _collider in _collidersInLandingCircle)
            if (_collider.TryGetComponent<T>(out var spot) && (spot is IShelterable || (spot is IPerchable perchable && perchable.IsThereSpace())))
                _availableSpots.Add(spot);

        if (_availableSpots.Count == 0)
            return false;

        LandingTargetSpot = _availableSpots[UnityEngine.Random.Range(0, _availableSpots.Count)];
        TargetPosition = LandingTargetSpot.GetPositionTarget();
        if (LandingTargetSpot is IPerchable perch)
            perch.ReserveSpace(this);

        return true;
    }
    private bool IsObstacleInTheWay(Vector2 targetPosition)
    {
        return ObstacleQuery.IsBlocked(transform.position, targetPosition,
            LayerMask.GetMask("LowFlightBlocker", "FlightAndShotBlocker"));
    }

    private bool IsTargetOverWater(Vector2 targetPosition)
    {
        foreach (Tilemap tilemap in _waterTilemaps)
            if (IsPositionWithinTilemap(tilemap, targetPosition))
                return true;
        return false;
    }

    private bool IsPositionWithinTilemap(Tilemap tilemap, Vector2 worldPosition)
    {
        Vector3Int cellPosition = tilemap.WorldToCell(worldPosition);
        return tilemap.GetTile(cellPosition) != null;
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _contacts = GetComponent<BirdContactProfile>();
    }

    public Vector2 Position => transform.position;
    public Vector2 Velocity => _rb.linearVelocity;

    private void OnDrawGizmos()
    {
        _birdState?.DrawGizmos(this);
    }

}

/**********************************************************************
BEHAVIOR NOTES

Chickadee
- Active, inquisitive
- Approach humans and feeders boldly
- Shrub forager
- They form and lead mixed-species flocks in Winter

Juncos
- Ground Feeders
- Active in winter
- Shy of humans, but tolerant of feeders.
- Often flocking in winter, sometimes mixed with sparrows or other species

Bluebirds
- Territorial cavity nester
- Aggresively defend nesting sites
- Aeriel foragers
- Berry eaters
- Found in small family groups or pairs

Kinglets
- Hyperactive, tiny and constantly moving
- Terriortial singing, especially during breeding
- Winter resilient
- Mixed flocks with chickadees or titmice

House Sparrows
- Highly Social
- Large flocks
- Very urban
- Aggresive

White Crowned Sparrows
- Ground foragers
- Migratory
- Shy to humans, regular feeders

***********************************************************************/