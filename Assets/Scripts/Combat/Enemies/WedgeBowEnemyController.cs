using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.SceneManagement;

/// <summary>Shared basic/flanking bow tactics. Owns intent, never damage, ammunition or body velocity.</summary>
[DefaultExecutionOrder(-20)]
[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyAimProvider), typeof(WeaponWielder), typeof(PhysicsMovementMotor2D))]
[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(FactionMember))]
public class WedgeBowEnemyController : MonoBehaviour, IAIWeaponControl
{
    public enum CombatState { Acquire, Reposition, Settle, Draw, Recover }
    private enum MoveReason { Flank, Retreat, Approach, Investigate, Return }

    [SerializeField] private WedgeBowEnemyData _data;
    private EnemyAimProvider _aim;
    private WeaponWielder _weapon;
    private PhysicsMovementMotor2D _motor;
    private Rigidbody2D _body;
    private FactionMember _faction;
    private EnemyTacticalNavigation _navigation;
    private PhysicsScene2D _scene;
    private LayerMask _shotObstacles;
    private readonly List<RaycastHit2D> _sightHits = new();
    private readonly List<Vector2> _route = new();
    private Vector2 _home;
    private Vector2 _aimDirection = Vector2.right;
    private Vector2 _lockedAim;
    private Vector2 _moveObservation;
    private Vector2 _progressPosition;
    private float _stateSince;
    private float _nextDecision;
    private float _nextGroupMove;
    private float _recoverUntil;
    private float _coverSince = float.PositiveInfinity;
    private float _lockedSince;
    private float _progressSince;
    private bool _aimLocked;
    private bool _coverProtected;
    private int _retreats;
    private int _routeIndex;
    private MoveReason _moveReason;

    public CombatState State { get; private set; }
    public bool CanFlank => _data.EnableFlanking;
    public FactionMember Target => _aim != null ? _aim.Target : null;
    public Faction Faction => _faction.Faction;
    public bool IsFlanking => State == CombatState.Reposition && _moveReason == MoveReason.Flank;
    public Vector2 ReservedPosition => State == CombatState.Reposition && _route.Count > 0
        ? _route[_route.Count - 1] : _body.position;
    public bool CanReleaseShot => isActiveAndEnabled && State == CombatState.Draw && _aimLocked
        && Time.time >= _lockedSince + _data.AimCommitTime;

    private void Awake()
    {
        _aim = GetComponent<EnemyAimProvider>();
        _weapon = GetComponent<WeaponWielder>();
        _motor = GetComponent<PhysicsMovementMotor2D>();
        _body = GetComponent<Rigidbody2D>();
        _faction = GetComponent<FactionMember>();
        Assert.IsNotNull(_data);
        _motor.Configure(_data.Motor);
        _scene = gameObject.scene.GetPhysicsScene2D();
        _shotObstacles = _data.ShotObstacles;
        ObstacleQuery.FillDefaultIfEmpty(ref _shotObstacles);
        LayerMask movement = _data.MovementObstacles;
        if (movement.value == 0)
            movement = LayerMask.GetMask("LowObstacle", "HighObstacle", "WorldBorder");
        _navigation = new EnemyTacticalNavigation(GetComponent<BoxCollider2D>(), movement);
    }

    private void OnEnable()
    {
        _home = _body.position;
        _aim.SetTacticalControl(true);
        _weapon.ShotFired += OnShotFired;
        _retreats = 0;
        _coverSince = float.PositiveInfinity;
        _recoverUntil = Time.time + Random.Range(0.15f, 0.65f);
        _nextDecision = _recoverUntil;
        _nextGroupMove = Time.time + Random.Range(2f, 3f);
        Enter(CombatState.Acquire);
        EnemyPositionCoordinator.Register(this);
    }

    private void OnDisable()
    {
        EnemyPositionCoordinator.Unregister(this);
        _weapon.ShotFired -= OnShotFired;
        _aim.SetAttackIntent(default, false);
        _weapon.CancelCharge();
        _route.Clear();
        // Keep the adapter in passive tactical mode: disabling this brain must not enable turret fire.
    }

    private bool HasMemory => Time.time - _aim.LastSeenTime <= _data.MemoryTime;

    private void Update()
    {
        bool visible = _aim.HasVisualContact;
        bool remembered = HasMemory;
        Vector2 observed = _aim.LastSeenPosition;
        float distance = Vector2.Distance(_body.position, observed);
        _coverProtected = visible && ProtectedFrom(_weapon.FirePoint.position, observed);
        if (_coverProtected)
        {
            if (float.IsPositiveInfinity(_coverSince))
                _coverSince = Time.time;
        }
        else
            _coverSince = float.PositiveInfinity;

        _aim.SetAttackIntent(default, false);
        if (State == CombatState.Reposition)
        {
            UpdateMovement(visible, observed);
            return;
        }

        if (State == CombatState.Draw)
        {
            // Once committed, shoot the chosen point even if the target ducks out of sight.
            if (!remembered || (!visible && !_aimLocked))
            {
                Recover();
                return;
            }
            if (!_aimLocked)
            {
                Vector2 desired = observed - (Vector2)_weapon.FirePoint.position;
                float current = Mathf.Atan2(_aimDirection.y, _aimDirection.x) * Mathf.Rad2Deg;
                float target = Mathf.Atan2(desired.y, desired.x) * Mathf.Rad2Deg;
                float angle = Mathf.MoveTowardsAngle(current, target, _data.AimDegreesPerSecond * Time.deltaTime);
                _aimDirection = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                if (Time.time >= _stateSince + _data.DrawTime && _weapon.IsCharging)
                {
                    _aimLocked = true;
                    _lockedSince = Time.time;
                    _lockedAim = (Vector2)_weapon.FirePoint.position + _aimDirection * 100f;
                }
            }
            _aim.SetAttackIntent(_aimLocked ? _lockedAim : (Vector2)_weapon.FirePoint.position + _aimDirection * 100f, true);
            // A rush may interrupt an uncommitted draw, but never produce repeated instant retreats.
            if (!_aimLocked && distance < _data.MinimumRange * 0.65f && Time.time >= _nextDecision
                && _retreats < _data.MaximumConsecutiveRetreats)
            {
                _nextDecision = Time.time + _data.DecisionInterval;
                if (TryMove(MoveReason.Retreat))
                    _retreats++;
            }
            return;
        }

        if (Time.time < _recoverUntil)
            return;
        if (Time.time >= _nextDecision)
        {
            _nextDecision = Time.time + _data.DecisionInterval;
            if (!remembered)
            {
                if (Vector2.Distance(_body.position, _home) > _data.ArrivalDistance && TryMove(MoveReason.Return))
                    return;
                Enter(CombatState.Acquire);
                return;
            }
            if (!visible)
            {
                if (TryMove(MoveReason.Investigate))
                    return;
            }
            else
            {
                if (distance > _data.MinimumRange + 1f)
                    _retreats = 0;
                if (distance < _data.MinimumRange && _retreats < _data.MaximumConsecutiveRetreats
                    && TryMove(MoveReason.Retreat))
                {
                    _retreats++;
                    return;
                }
                // Flankers cross to the far side even when their current shot is unobstructed.
                bool wrongSide = Vector2.Dot(_body.position - observed, FlankDirection) < _data.FlankDistance * 0.7f;
                bool coverPressure = _coverProtected && Time.time >= _coverSince + _data.CoverGraceTime;
                bool crowdedAngle = Time.time >= _nextGroupMove && EnemyPositionCoordinator.PositionPenalty(this,
                    _body.position, observed, _data.ReservationSeparation, _data.PreferredCrossfireAngle) > 2.5f;
                if (CanFlank && (wrongSide || coverPressure || crowdedAngle)
                    && EnemyPositionCoordinator.CanFlank(this, _data.MaximumSimultaneousFlankers)
                    && TryMove(MoveReason.Flank))
                {
                    _nextGroupMove = Time.time + 4f;
                    return;
                }
                if (distance > _data.MaximumRange && TryMove(MoveReason.Approach))
                    return;
            }
        }
        if (!visible || !_weapon.IsReadyForShot)
            return;
        if (State != CombatState.Settle)
            Enter(CombatState.Settle);
        if (_body.linearVelocity.magnitude > _data.StationarySpeed)
            return;
        _aimDirection = (observed - (Vector2)_weapon.FirePoint.position).normalized;
        if (_aimDirection.sqrMagnitude < 0.001f)
            _aimDirection = Vector2.right;
        Enter(CombatState.Draw);
    }

    private void FixedUpdate()
    {
        Vector2 velocity = Vector2.zero;
        if (State == CombatState.Reposition && _routeIndex < _route.Count)
            velocity = (_route[_routeIndex] - _body.position).normalized * _data.MoveSpeed;
        _motor.Drive(velocity);
    }

    private void UpdateMovement(bool visible, Vector2 observed)
    {
        if (!HasMemory && _moveReason != MoveReason.Return)
        {
            Recover();
            return;
        }
        while (_routeIndex < _route.Count && Vector2.Distance(_body.position, _route[_routeIndex]) <= _data.ArrivalDistance)
            _routeIndex++;
        if (_routeIndex >= _route.Count || Time.time >= _stateSince + _data.MoveTimeout)
        {
            Recover();
            return;
        }
        if (Vector2.Distance(_body.position, _progressPosition) > 0.2f)
        {
            _progressPosition = _body.position;
            _progressSince = Time.time;
        }
        bool committed = Time.time < _stateSince + _data.PositionCommitment;
        if (!committed && (Time.time - _progressSince > 1f
            || (visible && (_moveReason == MoveReason.Investigate || _moveReason == MoveReason.Return
                || Vector2.Distance(observed, _moveObservation) > 2f))))
        {
            Recover();
            return;
        }
        // Dynamic blockers invalidate a segment immediately; minimum commitment never means pushing a wall.
        if (Time.time >= _nextDecision)
        {
            _nextDecision = Time.time + _data.DecisionInterval;
            if (!_navigation.CanTravel(_body.position, _route[_routeIndex]))
                Recover();
        }
    }

    private Vector2 FlankDirection => _data.FlankDirection.sqrMagnitude > 0.001f
        ? _data.FlankDirection.normalized : Vector2.left;

    private bool TryMove(MoveReason reason)
    {
        _moveReason = reason;
        bool planned = reason == MoveReason.Flank
            ? _navigation.TryPlanFlank(_body.position, _home, _data.LeashRadius,
                _aim.LastSeenPosition, _aim.LastSeenPosition + FlankDirection * _data.FlankDistance,
                _data.MinimumRange + 1f, _data.FlankDetourDistance, _route)
            : _navigation.TryPlan(_body.position, _home, _data.LeashRadius, ScorePosition, _route);
        if (!planned)
            return false;
        _weapon.CancelCharge();
        _aim.SetAttackIntent(default, false);
        _routeIndex = 0;
        _moveObservation = _aim.LastSeenPosition;
        _progressPosition = _body.position;
        _progressSince = Time.time;
        Enter(CombatState.Reposition);
        return true;
    }

    private float ScorePosition(Vector2 position, float travel)
    {
        Vector2 target = _aim.LastSeenPosition;
        if (_moveReason == MoveReason.Return)
            return -Vector2.Distance(position, _home) * 3f - travel * 0.1f;
        if (_moveReason == MoveReason.Investigate)
            return -Vector2.Distance(position, target) * 3f - travel * 0.2f;
        float distance = Vector2.Distance(position, target);
        float score = -Mathf.Abs(distance - _data.PreferredRange) - travel * 0.25f;
        if (distance < _data.MinimumRange)
            score -= (_data.MinimumRange - distance) * 3f;
        if (ShotBlocked(position, target))
            score -= 18f;
        else if (ProtectedFrom(position, target))
            score -= 12f;
        if (_moveReason == MoveReason.Retreat)
            score += Mathf.Min(distance, _data.PreferredRange) * 2f;
        score -= EnemyPositionCoordinator.PositionPenalty(this, position, target,
            _data.ReservationSeparation, _data.PreferredCrossfireAngle);
        return score;
    }

    private bool ProtectedFrom(Vector2 origin, Vector2 target)
        => CoverObject.IsProtected(_scene, origin, target, target);

    private bool ShotBlocked(Vector2 origin, Vector2 target)
    {
        Vector2 delta = target - origin;
        if (delta.sqrMagnitude < 0.0001f)
            return false;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(_shotObstacles);
        filter.useTriggers = false;
        _sightHits.Clear();
        _scene.Raycast(origin, delta.normalized, delta.magnitude, filter, _sightHits);
        foreach (RaycastHit2D hit in _sightHits)
            if (hit.distance > ObstacleQuery.START_OVERLAP_EPSILON)
                return true;
        return false;
    }

    private void OnShotFired() => Recover();

    private void Recover()
    {
        _weapon.CancelCharge();
        _aim.SetAttackIntent(default, false);
        _route.Clear();
        _recoverUntil = Time.time + _data.RecoveryTime + Random.Range(0f, 0.2f);
        _nextDecision = _recoverUntil;
        Enter(CombatState.Recover);
    }

    private void Enter(CombatState state)
    {
        State = state;
        _stateSince = Time.time;
        _aimLocked = false;
    }

    private void OnDrawGizmosSelected()
    {
        if (!Application.isPlaying || _data == null || _body == null)
            return;
        Gizmos.color = Color.gray;
        Gizmos.DrawWireSphere(_home, _data.LeashRadius);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(_body.position, _data.MinimumRange);
        Gizmos.color = _coverProtected ? Color.green : Color.red;
        Gizmos.DrawLine(_weapon.FirePoint.position, _aim.LastSeenPosition);
        Gizmos.DrawWireSphere(_aim.LastSeenPosition, 0.2f);
        Gizmos.color = Color.cyan;
        Vector2 previous = _body.position;
        for (int i = _routeIndex; i < _route.Count; i++)
        {
            Gizmos.DrawLine(previous, _route[i]);
            previous = _route[i];
        }
        Gizmos.DrawWireSphere(ReservedPosition, 0.35f);
        if (_aimLocked)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(_weapon.FirePoint.position, _lockedAim);
        }
    }
}
