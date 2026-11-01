using UnityEngine;
using UnityEngine.Assertions;

[RequireComponent(typeof(Rigidbody2D), typeof(EnemyHealth), typeof(PhysicsMovementMotor2D))]
public class FlyingChaser : MonoBehaviour
{
    private enum ChaserState { Wandering, Chasing }

    [SerializeField] private FlyingChaserMovementData _movementData;

    [Header("Wander")]
    [SerializeField] private float _wanderRingDistance = 3f;
    [SerializeField] private float _wanderRingRadius = 2f;
    [SerializeField] private float _wanderForceUpdateInterval = 1f;

    [Header("Detection")]
    [SerializeField] private float _viewRadius = 8f;
    [SerializeField] private LayerMask _obstacleLayers;
    [SerializeField] private float _circleCastRadius = 0.5f;
    [SerializeField] private float _circleCastRange = 2f;
    [SerializeField] private float _avoidanceWeight = 5f;

    [Header("Combat")]
    [SerializeField] private float _detectionInterval = 0.5f;

    [Header("Debug")]
    [SerializeField] private Logger _logger = new();

    private ChaserState _state = ChaserState.Wandering;
    private Vector2 _wanderTarget;
    private Vector2 _wanderRingCenter;
    private Vector2 _wanderForce;
    private Vector2 _avoidForce;
    private Vector2 _gizAvoidTarget;
    private float _lastWanderForceUpdateTime;
    private float _lastDetectionTime;

    private Rigidbody2D _rb;
    private PhysicsMovementMotor2D _motor;
    private FactionMember _factionMember;
    private FactionMember _target;
    private EnemyHealth _enemyHealth;
    private float _lastHealth;
    private bool _aggressive;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _motor = GetComponent<PhysicsMovementMotor2D>();
        Assert.IsNotNull(_movementData);
        _movementData.ValidateConfiguration();
        _motor.Configure(_movementData.Motor);
        _enemyHealth = GetComponent<EnemyHealth>();
        _factionMember = GetComponent<FactionMember>();
        _lastHealth = _enemyHealth.CurrentHealth.Value;
        _enemyHealth.CurrentHealth.OnChange(OnHealthChanged);

        ObstacleQuery.FillDefaultIfEmpty(ref _obstacleLayers);
    }

    private Faction GetFaction() => _factionMember != null ? _factionMember.Faction : Faction.Enemy;

    private void Start()
    {
        _wanderTarget = transform.position;
    }

    private void Update()
    {
        if (Time.time - _lastDetectionTime >= _detectionInterval)
        {
            _lastDetectionTime = Time.time;
            _target = FactionMember.FindClosestHostile(transform.position, GetFaction(), _viewRadius);

            if (_target != null)
            {
                bool blocked = ObstacleQuery.IsBlocked(
                    transform.position,
                    _target.transform.position,
                    _obstacleLayers);

                if (!blocked && _state != ChaserState.Chasing)
                {
                    _state = ChaserState.Chasing;
                    _aggressive = true;
                    _logger.Info("Changed state: Wandering -> Chasing (detected hostile)");
                }
            }
            else if (_state != ChaserState.Wandering && !_aggressive)
            {
                _state = ChaserState.Wandering;
                _logger.Info("Changed state: Chasing -> Wandering");
            }
        }
    }

    private void FixedUpdate()
    {
        switch (_state)
        {
            case ChaserState.Wandering:
                UpdateWandering();
                break;
            case ChaserState.Chasing:
                UpdateChasing();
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
            _wanderTarget = _wanderRingCenter + Random.insideUnitCircle.normalized * _wanderRingRadius;
        }

        _wanderForce = (_wanderTarget - _rb.position).normalized * _movementData.WanderSpeed;
        DriveWithAvoidance(_wanderForce, _movementData.WanderSpeed, _movementData.WanderDriveForce);
    }

    private void UpdateChasing()
    {
        if (_target == null)
        {
            _state = ChaserState.Wandering;
            return;
        }

        Vector2 desired = ((Vector2)_target.transform.position - _rb.position).normalized * _movementData.ChaseSpeed;
        DriveWithAvoidance(desired, _movementData.ChaseSpeed, _movementData.ChaseDriveForce);
    }

    private void DriveWithAvoidance(Vector2 desired, float speed, float forceLimit)
    {
        // Avoid level geometry, not actors: solid body contact supplies pushing.
        // Fold steering into intent so the motor does not fight a separate force.
        _avoidForce = SteeringForces.CalculateAvoidanceForce(
            _rb.position,
            desired,
            _circleCastRadius,
            _circleCastRange,
            _avoidanceWeight,
            _obstacleLayers,
            out _gizAvoidTarget);

        _motor.Drive(Vector2.ClampMagnitude(desired + _avoidForce, speed), forceLimit);
    }

    private void OnHealthChanged(float newHealth)
    {
        if (newHealth < _lastHealth && !_aggressive)
        {
            _aggressive = true;
            _state = ChaserState.Chasing;
            _logger.Info("Changed state: * -> Chasing (took damage)");
        }
        _lastHealth = newHealth;
    }

    private void OnDrawGizmos()
    {
        Vector2 origin = transform.position;
        float visualScaling = 5f;
        float dotSize = 0.1f;

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(origin, _viewRadius);

        Gizmos.color = Color.blue;
        Gizmos.DrawWireSphere(_wanderRingCenter, _wanderRingRadius);
        Gizmos.DrawSphere(_wanderTarget, dotSize);
        Gizmos.DrawLine(origin, origin + _wanderForce * visualScaling);

        Gizmos.color = Color.red;
        Gizmos.DrawLine(origin, origin + _avoidForce * visualScaling);
        Gizmos.DrawSphere(_gizAvoidTarget, dotSize);
    }
}
