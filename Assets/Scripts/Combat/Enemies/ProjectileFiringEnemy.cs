using System.Collections;
using UnityEngine;
using UnityEngine.Assertions;

[RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer), typeof(EnemyHealth))]
[RequireComponent(typeof(PhysicsMovementMotor2D))]
public class ProjectileFiringEnemy : MonoBehaviour
{
    public enum FiringPattern
    {
        SingleShot,
        SpreadShot,
        ParallelSpread,
        BurstFire,
        AimedShot,
        RingShot
    }

    private enum EnemyState
    {
        Idle,
        Engaging,
        Firing
    }

    [Header("Firing")]
    [SerializeField] private FiringPattern _firingPattern = FiringPattern.SingleShot;
    [SerializeField] private GameObject _projectilePrefab;
    [SerializeField] private float _damage = 1f;
    [SerializeField] private float _knockbackForce = 15f;
    [SerializeField] private float _fireRate = 1f;
    [SerializeField] private float _projectileSpawnRadius = 0.5f;
    [SerializeField] private Vector2 _projectileSpawnOffset = Vector2.zero;

    [Header("Pattern: Spread")]
    [SerializeField] private int _spreadCount = 3;
    [SerializeField] private float _spreadAngle = 30f;

    [Header("Pattern: Parallel")]
    [SerializeField] private int _parallelCount = 3;
    [SerializeField] private float _parallelSpacing = 0.5f;

    [Header("Pattern: Burst")]
    [SerializeField] private int _burstCount = 3;
    [SerializeField] private float _burstInterval = 0.1f;

    [Header("Pattern: Aimed")]
    [SerializeField] private float _chargeDuration = 0.8f;
    [SerializeField] private float _aimedSpeedMult = 2f;
    [SerializeField] private float _aimedDamageMult = 2f;

    [Header("Pattern: Ring")]
    [SerializeField] private int _ringCount = 8;

    [SerializeField] private LayerMask _obstacleLayers;
    [SerializeField] private ProjectileFiringEnemyMovementData _movementData;
    [SerializeField] private float _wanderRadius = 5f;
    [SerializeField] private float _idleWaitMin = 1f;
    [SerializeField] private float _idleWaitMax = 3f;
    [SerializeField] private float _detectionInterval = 0.5f;
    [SerializeField] private float _approachRadius = 10f;
    [SerializeField] private float _retreatRadius = 3f;
    [SerializeField] private float _firing_radius = 7f;

    [Header("Debug")]
    [SerializeField] private Logger _logger = new();

    private EnemyState _state = EnemyState.Idle;
    private PhysicsMovementMotor2D _motor;
    private SpriteRenderer _spriteRenderer;
    private EnemyHealth _enemyHealth;
    private FactionMember _factionMember;
    private Transform _playerTransform;

    private Vector2 _wanderTarget;
    private bool _isWaiting;
    private Coroutine _waitCoroutine;

    private float _lastDetectionTime;
    private float _lastFireTime;
    private bool _isFiringActive;
    private Coroutine _activeFireCoroutine;

    private float _lastHealth;
    private bool _aggressive;
    private Color _originalColor;

    private void Awake()
    {
        _motor = GetComponent<PhysicsMovementMotor2D>();
        Assert.IsNotNull(_movementData);
        _movementData.ValidateConfiguration();
        _motor.Configure(_movementData.Motor);
        _spriteRenderer = GetComponent<SpriteRenderer>();
        _enemyHealth = GetComponent<EnemyHealth>();
        _factionMember = GetComponent<FactionMember>();
        _lastHealth = _enemyHealth.CurrentHealth.Value;
        _enemyHealth.CurrentHealth.OnChange(OnHealthChanged);

        _originalColor = _spriteRenderer.color;

        ObstacleQuery.FillDefaultIfEmpty(ref _obstacleLayers);
    }

    private void Start()
    {
        RefreshTarget();
        PickNewWanderTarget();
    }

    private Faction GetFaction() => _factionMember != null ? _factionMember.Faction : Faction.Enemy;

    private void RefreshTarget()
    {
        FactionMember target = FactionMember.FindClosestHostile(
            transform.position,
            GetFaction(),
            _approachRadius);

        _playerTransform = target != null ? target.transform : null;
    }

    private void Update()
    {
        HandleDetection();

        switch (_state)
        {
            case EnemyState.Firing:
                HandleFiring();
                break;
        }
    }

    private void FixedUpdate()
    {
        switch (_state)
        {
            case EnemyState.Idle:
                UpdateIdleMovement();
                break;
            case EnemyState.Engaging:
                UpdateEngagingMovement();
                break;
            case EnemyState.Firing:
                UpdateFiringMovement();
                break;
        }
    }

    private void OnDisable()
    {
        StopIdleWait();
        StopActiveFireCoroutine();
    }

    private void HandleDetection()
    {
        if (Time.time - _lastDetectionTime < _detectionInterval)
            return;

        _lastDetectionTime = Time.time;

        RefreshTarget();

        if (_playerTransform == null)
            return;

        float distance = Vector2.Distance(transform.position, _playerTransform.position);

        if (distance <= _approachRadius)
        {
            bool blocked = ObstacleQuery.IsBlocked(
                transform.position,
                _playerTransform.position,
                _obstacleLayers);

            if (!blocked)
            {
                if (_state == EnemyState.Idle)
                {
                    _state = EnemyState.Engaging;
                    _aggressive = true;
                    StopIdleWait();
                    _logger.Info("Changed state: Idle -> Engaging (detected player)");
                }
            }
        }
        else if (_state != EnemyState.Idle && !_aggressive)
        {
            _state = EnemyState.Idle;
            StopActiveFireCoroutine();
            PickNewWanderTarget();
            _logger.Info("Changed state: Engaging/Firing -> Idle (player lost)");
        }
    }

    private void UpdateIdleMovement()
    {
        if (_isWaiting)
            return;

        Vector2 currentPos = (Vector2)transform.position;
        float distance = Vector2.Distance(currentPos, _wanderTarget);

        if (distance < 0.3f)
        {
            if (_waitCoroutine == null)
                _waitCoroutine = StartCoroutine(IdleWaitCoroutine());
            return;
        }

        Vector2 direction = (_wanderTarget - currentPos).normalized;
        _motor.Drive(direction * _movementData.IdleSpeed);
    }

    private IEnumerator IdleWaitCoroutine()
    {
        _isWaiting = true;

        float waitTime = Random.Range(_idleWaitMin, _idleWaitMax);
        yield return new WaitForSeconds(waitTime);

        PickNewWanderTarget();
        _isWaiting = false;
        _waitCoroutine = null;
    }

    private void PickNewWanderTarget()
    {
        Vector2 randomOffset = Random.insideUnitCircle * _wanderRadius;
        _wanderTarget = (Vector2)transform.position + randomOffset;
    }

    private void StopIdleWait()
    {
        _isWaiting = false;
        if (_waitCoroutine != null)
        {
            StopCoroutine(_waitCoroutine);
            _waitCoroutine = null;
        }
    }

    private void UpdateEngagingMovement()
    {
        if (_playerTransform == null)
            return;

        float distance = Vector2.Distance(transform.position, _playerTransform.position);

        if (distance <= _firing_radius && distance >= _retreatRadius)
        {
            _state = EnemyState.Firing;
            _motor.Drive(Vector2.zero);
            _lastFireTime = Time.time;
            _logger.Info("Changed state: Engaging -> Firing (in range)");
            return;
        }

        Vector2 direction;
        if (distance < _retreatRadius)
            direction = ((Vector2)transform.position - (Vector2)_playerTransform.position).normalized;
        else
            direction = ((Vector2)_playerTransform.position - (Vector2)transform.position).normalized;

        _motor.Drive(direction * _movementData.EngageSpeed);
    }

    private void UpdateFiringMovement()
    {
        _motor.Drive(Vector2.zero);

        if (_playerTransform == null)
            return;

        float distance = Vector2.Distance(transform.position, _playerTransform.position);

        if (distance < _retreatRadius)
        {
            _state = EnemyState.Engaging;
            StopActiveFireCoroutine();
            _logger.Info("Changed state: Firing -> Engaging (too close)");
        }
        else if (distance > _firing_radius)
        {
            _state = EnemyState.Engaging;
            StopActiveFireCoroutine();
            _logger.Info("Changed state: Firing -> Engaging (too far)");
        }
    }

    private void HandleFiring()
    {
        if (_isFiringActive)
            return;

        if (Time.time - _lastFireTime < _fireRate)
            return;

        ExecuteFiringPattern();
    }

    private void ExecuteFiringPattern()
    {
        _lastFireTime = Time.time;

        switch (_firingPattern)
        {
            case FiringPattern.SingleShot:
                FireSingleShot();
                break;
            case FiringPattern.SpreadShot:
                FireSpreadShot();
                break;
            case FiringPattern.ParallelSpread:
                FireParallelSpread();
                break;
            case FiringPattern.BurstFire:
                _activeFireCoroutine = StartCoroutine(BurstFireCoroutine());
                break;
            case FiringPattern.AimedShot:
                _activeFireCoroutine = StartCoroutine(AimedShotCoroutine());
                break;
            case FiringPattern.RingShot:
                FireRingShot();
                break;
        }
    }

    private void StopActiveFireCoroutine()
    {
        if (_activeFireCoroutine != null)
        {
            StopCoroutine(_activeFireCoroutine);
            _activeFireCoroutine = null;
            _isFiringActive = false;
            _spriteRenderer.color = _originalColor;
        }
    }

    private Vector2 GetDirectionToPlayer()
    {
        return ((Vector2)_playerTransform.position - (Vector2)transform.position).normalized;
    }

    private void SpawnAndLaunchProjectile(Vector2 direction, float speedMult = 1f, float damageMult = 1f)
    {
        Vector2 spawnPos = (Vector2)transform.position + direction * _projectileSpawnRadius + _projectileSpawnOffset;

        Damage damage = new Damage(
            _damage * damageMult,
            GetFaction(),
            KnockbackMode.KnockTarget,
            _knockbackForce,
            direction);

        ProjectileEmitter.Fire(_projectilePrefab, spawnPos, direction, damage, speedMult);
    }

    private void FireSingleShot()
    {
        SpawnAndLaunchProjectile(GetDirectionToPlayer());
    }

    private void FireSpreadShot()
    {
        Vector2 baseDirection = GetDirectionToPlayer();
        float baseAngle = Mathf.Atan2(baseDirection.y, baseDirection.x) * Mathf.Rad2Deg;
        float startAngle = baseAngle - _spreadAngle / 2f;
        float angleStep = _spreadCount > 1 ? _spreadAngle / (_spreadCount - 1) : 0f;

        for (int i = 0; i < _spreadCount; i++)
        {
            float angle = startAngle + angleStep * i;
            Vector2 dir = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            SpawnAndLaunchProjectile(dir);
        }
    }

    private void FireParallelSpread()
    {
        Vector2 baseDirection = GetDirectionToPlayer();
        Vector2 perpendicular = new Vector2(-baseDirection.y, baseDirection.x);
        float totalWidth = (_parallelCount - 1) * _parallelSpacing;
        Vector2 startPos = (Vector2)transform.position - perpendicular * (totalWidth / 2f);

        for (int i = 0; i < _parallelCount; i++)
        {
            Vector2 spawnPos = startPos + perpendicular * (_parallelSpacing * i);
            Damage damage = new Damage(
                _damage,
                GetFaction(),
                KnockbackMode.KnockTarget,
                _knockbackForce,
                baseDirection);

            ProjectileEmitter.Fire(_projectilePrefab, spawnPos, baseDirection, damage);
        }
    }

    private IEnumerator BurstFireCoroutine()
    {
        _isFiringActive = true;

        for (int i = 0; i < _burstCount; i++)
        {
            SpawnAndLaunchProjectile(GetDirectionToPlayer());
            yield return new WaitForSeconds(_burstInterval);
        }

        _isFiringActive = false;
        _activeFireCoroutine = null;
    }

    private IEnumerator AimedShotCoroutine()
    {
        _isFiringActive = true;
        _spriteRenderer.color = Color.red;

        yield return new WaitForSeconds(_chargeDuration);

        SpawnAndLaunchProjectile(GetDirectionToPlayer(), _aimedSpeedMult, _aimedDamageMult);

        _spriteRenderer.color = _originalColor;
        _isFiringActive = false;
        _activeFireCoroutine = null;
    }

    private void FireRingShot()
    {
        float angleStep = 360f / _ringCount;

        for (int i = 0; i < _ringCount; i++)
        {
            float angle = angleStep * i * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            SpawnAndLaunchProjectile(dir);
        }
    }

    private void OnHealthChanged(float newHealth)
    {
        if (newHealth < _lastHealth && !_aggressive)
        {
            _aggressive = true;
            if (_state == EnemyState.Idle)
            {
                StopIdleWait();
                _state = EnemyState.Engaging;
                _logger.Info("Changed state: Idle -> Engaging (took damage)");
            }
        }
        _lastHealth = newHealth;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, _approachRadius);

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, _firing_radius);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, _retreatRadius);
    }
}
