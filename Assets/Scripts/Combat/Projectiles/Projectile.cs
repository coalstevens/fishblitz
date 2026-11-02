using UnityEngine;

/// <summary>
/// Projectile with no opinions about who fired it. The attacker's payload is
/// supplied on Launch, so the same prefab is valid for every faction.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer))]
public class Projectile : MonoBehaviour
{
    [SerializeField] private float _lifespan = 5f;
    [SerializeField] private float _speed = 10f;

    [Header("Obstacle Collision")]
    [Tooltip("Layers that stop the projectile. Defaults to the sight/level-bound blockers when left empty.")]
    [SerializeField] private LayerMask _obstacleLayers;

    private Rigidbody2D _rb;
    private ContactHitbox _hitbox;
    private Collider2D _hitCollider;
    private SpriteRenderer _spriteRenderer;
    private Vector2 _previousPosition;
    private Vector2 _shotOrigin;
    private Coroutine _lifespanTimeoutCoroutine;
    private bool _isFlying;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _spriteRenderer = GetComponent<SpriteRenderer>();
        _hitbox = GetComponentInChildren<ContactHitbox>();

        if (_hitbox != null)
        {
            _hitCollider = _hitbox.GetComponent<Collider2D>();
            _hitbox.OnHit += OnHitTarget;
        }

        ObstacleQuery.FillDefaultIfEmpty(ref _obstacleLayers);
    }

    private void OnDestroy()
    {
        if (_hitbox != null)
            _hitbox.OnHit -= OnHitTarget;
    }

    public void Launch(Vector2 direction, in Damage damage, float speedMultiplier = 1f)
    {
        if (_lifespanTimeoutCoroutine != null)
            StopCoroutine(_lifespanTimeoutCoroutine);

        _hitbox?.Initialize(damage);

        if (_spriteRenderer != null)
            _spriteRenderer.color = damage.IsCrit ? Color.yellow : Color.white;

        _isFlying = true;

        // Pooled projectiles are repositioned while inactive, so drive the body from
        // the transform explicitly instead of trusting a possibly stale rb.position.
        _rb.position = transform.position;
        _rb.angularVelocity = 0f;
        _previousPosition = _rb.position;
        _shotOrigin = ShotPosition;
        _rb.linearVelocity = direction.normalized * _speed * speedMultiplier;

        _lifespanTimeoutCoroutine = StartCoroutine(DisableProjectileAfterLifespan());
    }

    private void FixedUpdate()
    {
        if (!_isFlying || _rb == null)
            return;

        Vector2 currentPosition = _rb.position;

        if (ObstacleQuery.IsBlocked(_previousPosition, currentPosition, _obstacleLayers))
        {
            DisableProjectile();
            return;
        }

        _previousPosition = currentPosition;
    }

    private Vector2 ShotPosition => _hitCollider != null
        ? (Vector2)_hitCollider.transform.TransformPoint(_hitCollider.offset)
        : _rb.position;

    /// <summary>Called before damage, knockback, or the hit event that returns this arrow.</summary>
    public bool CanHitTarget(Collider2D target)
    {
        if (!isActiveAndEnabled || !_isFlying)
            return false;

        // Trigger callbacks can arrive before the next FixedUpdate sweep. Check
        // the latest physics movement so tall obstacles still win over actor hits.
        if (ObstacleQuery.IsBlocked(_previousPosition, _rb.position, _obstacleLayers))
        {
            DisableProjectile();
            return false;
        }

        var protection = target.GetComponentInParent<IProjectileProtection>();
        return protection == null || !protection.IsProtectedFromProjectile(_shotOrigin, ShotPosition);
    }

    private void OnHitTarget(IHurtbox _)
    {
        DisableProjectile();
    }

    private System.Collections.IEnumerator DisableProjectileAfterLifespan()
    {
        yield return new WaitForSeconds(_lifespan);
        DisableProjectile();
    }

    private void DisableProjectile()
    {
        if (!_isFlying)
            return;

        ResetFlight();
        ObjectPooling.ReturnObjectToPool(gameObject);
    }

    private void OnDisable() => ResetFlight();

    private void ResetFlight()
    {
        if (_lifespanTimeoutCoroutine != null)
        {
            StopCoroutine(_lifespanTimeoutCoroutine);
            _lifespanTimeoutCoroutine = null;
        }

        _isFlying = false;
        _shotOrigin = default;
        _previousPosition = default;

        if (_rb != null)
            _rb.linearVelocity = Vector2.zero;

        if (_spriteRenderer != null)
            _spriteRenderer.color = Color.white;

        _hitbox?.ClearPayload();
    }
}
