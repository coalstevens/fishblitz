using System;
using UnityEngine;
using UnityEngine.Assertions;

[RequireComponent(typeof(Rigidbody2D), typeof(EnemyHealth), typeof(PhysicsMovementMotor2D))]
[RequireComponent(typeof(EnemyAimProvider), typeof(FactionMember))]
public class FlyingChaser : MonoBehaviour
{
    private enum ChaserState { Wandering, Chasing, Charging, Recovering }

    [SerializeField] private FlyingChaserMovementData _movementData;
    [SerializeField] private ContactHitbox _contactHitbox;

    [Header("Wander")]
    [SerializeField] private float _wanderRingDistance = 3f;
    [SerializeField] private float _wanderRingRadius = 2f;
    [SerializeField] private float _wanderForceUpdateInterval = 1f;

    [Header("Pursuit")]
    [SerializeField, Min(0.1f)] private float _memoryTime = 12f;
    [SerializeField, Min(0.01f)] private float _arrivalDistance = 0.35f;

    [Header("Flying obstacle avoidance")]
    [Tooltip("Tall geometry / world borders. Low cover remains flyable.")]
    [SerializeField] private LayerMask _obstacleLayers;
    [SerializeField] private float _circleCastRadius = 0.25f;
    [SerializeField] private float _circleCastRange = 2f;
    [SerializeField] private float _avoidanceWeight = 5f;

    [Header("Debug")]
    [SerializeField] private Logger _logger = new();

    private ChaserState _state = ChaserState.Wandering;
    private Vector2 _wanderTarget;
    private Vector2 _wanderRingCenter;
    private Vector2 _wanderForce;
    private Vector2 _avoidForce;
    private Vector2 _gizAvoidTarget;
    private float _lastWanderForceUpdateTime;
    private Rigidbody2D _rb;
    private PhysicsMovementMotor2D _motor;
    private EnemyAimProvider _perception;
    private EnemyHealth _enemyHealth;
    private Action _unsubscribeHealth;
    private Vector2 _chargeDirection;
    private Vector2 _chargePoint;
    private float _chargeStartedAt;
    private float _recoverUntil;
    private float _recoveryStartedAt;
    private Vector2 _recoveryCenter;
    private float _orbitDirection;

    public bool IsChasing => _state == ChaserState.Chasing || IsCharging;
    public bool IsCharging => _state == ChaserState.Charging;
    public bool IsRecovering => _state == ChaserState.Recovering;
    private bool HasMemory => Time.time - _perception.LastSeenTime <= _memoryTime;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _motor = GetComponent<PhysicsMovementMotor2D>();
        _perception = GetComponent<EnemyAimProvider>();
        _enemyHealth = GetComponent<EnemyHealth>();
        Assert.IsNotNull(_movementData);
        Assert.IsNotNull(_contactHitbox);
        _movementData.ValidateConfiguration();
        _motor.Configure(_movementData.Motor);
        ObstacleQuery.FillDefaultIfEmpty(ref _obstacleLayers);
    }

    private void OnEnable()
    {
        // Reuse tactical observations, not the adapter's automatic turret attack intent.
        _perception.SetTacticalControl(true);
        // Keep one circling direction for this lifetime instead of flipping each decision.
        _orbitDirection = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        SetState(ChaserState.Wandering);
        _contactHitbox.OnHit += OnContactHit;
        _wanderTarget = _rb.position;
        _lastWanderForceUpdateTime = float.NegativeInfinity;
        _unsubscribeHealth = _enemyHealth.CurrentHealth.OnChange((previous, current) =>
        {
            if (current > 0f && current < previous)
            {
                _perception.Alert();
                _logger.Info("Took damage: searching for visible hostiles at pursuit range");
            }
        });
    }

    private void OnDisable()
    {
        _unsubscribeHealth?.Invoke();
        _unsubscribeHealth = null;
        _contactHitbox.OnHit -= OnContactHit;
        SetState(ChaserState.Wandering);
        _perception.SetAttackIntent(default, false);
    }

    private void Update()
    {
        // Neither a dodge nor new observations can turn a committed fly-by around.
        if (IsCharging || (IsRecovering && Time.time < _recoverUntil))
            return;
        SetState(_perception.HasVisualContact || HasMemory ? ChaserState.Chasing : ChaserState.Wandering);
    }

    private void SetState(ChaserState state)
    {
        _state = state;
        _contactHitbox.enabled = state == ChaserState.Chasing || state == ChaserState.Charging;
    }

    private void FixedUpdate()
    {
        switch (_state)
        {
            case ChaserState.Charging:
                UpdateCharging();
                break;
            case ChaserState.Recovering:
                UpdateRecovering();
                break;
            case ChaserState.Chasing:
                UpdateChasing();
                break;
            default:
                UpdateWandering();
                break;
        }
    }

    private void UpdateWandering()
    {
        if (Time.time - _lastWanderForceUpdateTime >= _wanderForceUpdateInterval)
        {
            _lastWanderForceUpdateTime = Time.time;
            Vector2 heading = _rb.linearVelocity.sqrMagnitude > 0.01f
                ? _rb.linearVelocity.normalized
                : Vector2.right;
            _wanderRingCenter = _rb.position + heading * _wanderRingDistance;
            _wanderTarget = _wanderRingCenter + UnityEngine.Random.insideUnitCircle.normalized * _wanderRingRadius;
        }

        _wanderForce = (_wanderTarget - _rb.position).normalized * _movementData.WanderSpeed;
        DriveWithAvoidance(_wanderForce, _movementData.WanderSpeed, _movementData.WanderDriveForce);
    }

    private void UpdateChasing()
    {
        Vector2 delta = _perception.LastSeenPosition - _rb.position;
        if ((!_perception.HasVisualContact && !HasMemory)
            || (!_perception.HasVisualContact && delta.magnitude <= _arrivalDistance))
        {
            // Wait at the last observation instead of following hidden movement.
            _motor.Drive(Vector2.zero);
            return;
        }
        if (_perception.HasVisualContact && delta.magnitude <= _movementData.ChargeRange)
        {
            _chargePoint = PredictChargePoint();
            Vector2 strikeDelta = _chargePoint - _rb.position;
            _chargeDirection = strikeDelta.sqrMagnitude > 0.001f ? strikeDelta.normalized
                : _rb.linearVelocity.sqrMagnitude > 0.001f ? _rb.linearVelocity.normalized : Vector2.right;
            _chargeStartedAt = Time.time;
            SetState(ChaserState.Charging);
            UpdateCharging();
            return;
        }
        Vector2 toward = delta.normalized;
        float orbitWeight = _perception.HasVisualContact ? _movementData.ApproachOrbitWeight
            * (1f - Mathf.InverseLerp(_movementData.ChargeRange, _movementData.OrbitRadius * 2f, delta.magnitude)) : 0f;
        Vector2 tangent = new Vector2(-toward.y, toward.x) * _orbitDirection;
        DriveWithAvoidance((toward + tangent * orbitWeight).normalized * _movementData.ChaseSpeed,
            _movementData.ChaseSpeed, _movementData.ChaseDriveForce);
    }

    private Vector2 PredictChargePoint()
    {
        Vector2 observed = _perception.LastSeenPosition;
        if (!_perception.HasVisualContact)
            return observed;
        float travelTime = Vector2.Distance(_rb.position, observed) / _movementData.ChargeSpeed;
        float observationAge = Mathf.Max(0f, Time.time - _perception.LastSeenTime);
        float leadTime = Mathf.Min(_movementData.ChargeLeadTime, observationAge + travelTime);
        Vector2 lead = Vector2.ClampMagnitude(_perception.LastSeenVelocity * leadTime,
            _movementData.MaximumChargeLeadDistance);
        return observed + lead;
    }

    private void UpdateCharging()
    {
        float overshoot = Vector2.Dot(_rb.position - _chargePoint, _chargeDirection);
        if (overshoot >= _movementData.OvershootDistance
            || Time.time >= _chargeStartedAt + _movementData.ChargeTimeout)
        {
            BeginRecovery(false);
            UpdateRecovering();
            return;
        }
        // Avoid walls/borders, but never steer toward the player's new position mid-attack.
        DriveWithAvoidance(_chargeDirection * _movementData.ChargeSpeed,
            _movementData.ChargeSpeed, _movementData.ChargeDriveForce);
    }

    private void OnContactHit(IHurtbox target)
    {
        if (isActiveAndEnabled && (IsChasing || IsCharging))
            BeginRecovery(true);
    }

    private void BeginRecovery(bool hit)
    {
        // Orbit a fixed observation, never hidden/live target motion during recovery.
        _recoveryCenter = IsCharging ? _chargePoint : _perception.LastSeenPosition;
        SetState(ChaserState.Recovering);
        _recoveryStartedAt = Time.time;
        _recoverUntil = Time.time + (hit ? _movementData.HitRecoveryTime : _movementData.MissRecoveryTime);
    }

    private void UpdateRecovering()
    {
        if (Time.time < _recoveryStartedAt + _movementData.RecoveryCoastTime)
        {
            _motor.Drive(Vector2.zero, _movementData.RecoveryBrakingForce);
            return;
        }
        DriveWithAvoidance(RecoveryOrbitVelocity(), _movementData.OrbitSpeed, _movementData.OrbitDriveForce);
    }

    private Vector2 RecoveryOrbitVelocity()
    {
        Vector2 delta = _recoveryCenter - _rb.position;
        Vector2 toward = delta.sqrMagnitude > 0.001f ? delta.normalized : Vector2.right;
        Vector2 tangent = new Vector2(-toward.y, toward.x) * _orbitDirection;
        // A soft radial correction keeps the arc outside charge range without rushing the center.
        float radial = Mathf.Clamp((delta.magnitude - _movementData.OrbitRadius) / _movementData.OrbitRadius, -0.75f, 0.75f);
        return Vector2.ClampMagnitude((tangent + toward * radial) * _movementData.OrbitSpeed, _movementData.OrbitSpeed);
    }

    private void DriveWithAvoidance(Vector2 desired, float speed, float forceLimit)
    {
        // Avoid level geometry, not actors: solid body contact supplies pushing.
        _avoidForce = SteeringForces.CalculateAvoidanceForce(
            _rb.position, desired, _circleCastRadius, _circleCastRange,
            _avoidanceWeight, _obstacleLayers, out _gizAvoidTarget, null, gameObject.scene.GetPhysicsScene2D());
        _motor.Drive(Vector2.ClampMagnitude(desired + _avoidForce, speed), forceLimit);
    }

    private void OnDrawGizmosSelected()
    {
        Vector2 origin = transform.position;
        Gizmos.color = Color.blue;
        Gizmos.DrawWireSphere(_wanderRingCenter, _wanderRingRadius);
        Gizmos.DrawSphere(_wanderTarget, 0.1f);
        Gizmos.DrawLine(origin, origin + _wanderForce * 5f);
        Gizmos.color = Color.red;
        Gizmos.DrawLine(origin, origin + _avoidForce * 5f);
        Gizmos.DrawSphere(_gizAvoidTarget, 0.1f);
        if (Application.isPlaying && IsCharging)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(origin, _chargePoint + _chargeDirection * _movementData.OvershootDistance);
        }
        if (Application.isPlaying && _perception != null && HasMemory)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(origin, _perception.LastSeenPosition);
        }
    }
}
