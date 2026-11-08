using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// AI aim adapter. Finds a hostile FactionMember in range, checks line of sight,
/// and feeds the shared weapon runtime, or supplies perception-only observations to a chaser.
/// No telemetry view: aim is gizmos only.
/// </summary>
[DefaultExecutionOrder(-30)]
[RequireComponent(typeof(FactionMember))]
public class EnemyAimProvider : MonoBehaviour, IAimProvider
{
    [Header("Targeting")]
    [SerializeField] private float _detectionRange = 12f;
    [Tooltip("Tactical tracking range for an already-seen target. Zero uses detection range; initial acquisition is unchanged.")]
    [SerializeField, Min(0f)] private float _trackingRange;
    [SerializeField] private float _retargetInterval = 0.5f;
    [SerializeField] private LayerMask _obstacleLayers;
    [SerializeField] private float _stationaryVelocityThreshold = 0.01f;
    [SerializeField, Min(0.05f)] private float _observationInterval = 0.2f;
    private readonly List<RaycastHit2D> _sightHits = new();

    private FactionMember _self;
    private Rigidbody2D _rb;
    private FactionMember _target;
    private float _nextRetargetTime;
    private bool _hasLineOfSight;

    private bool _tacticalControl;
    private bool _alerted;
    private bool _attackIntent;
    private Vector2 _tacticalAim;
    private float _nextObservation;
    private Vector2 _observedPosition;
    private Vector2 _observedVelocity;
    private float _lastSeenTime = float.NegativeInfinity;

    public FactionMember Target => _target;
    public bool HasVisualContact => _hasLineOfSight;
    public Vector2 LastSeenPosition => _observedPosition;
    public Vector2 LastSeenVelocity => _observedVelocity;
    public float LastSeenTime => _lastSeenTime;
    public bool WantsToAttack => _tacticalControl ? _attackIntent : _target != null && _hasLineOfSight;
    public bool CanUseWeapon => WantsToAttack;

    public void SetTacticalControl(bool enabled)
    {
        _tacticalControl = enabled;
        _attackIntent = false;
    }

    /// <summary>Damage can alert a pursuer without granting sight through walls.</summary>
    public void Alert()
    {
        _alerted = true;
        _nextObservation = 0f;
    }

    public void SetAttackIntent(Vector2 aimPoint, bool attack)
    {
        _tacticalAim = aimPoint;
        _attackIntent = attack;
    }

    public bool IsStationary
    {
        get
        {
            if (_rb == null)
                return true;

            return _rb.linearVelocity.magnitude <= _stationaryVelocityThreshold;
        }
    }

    private void Awake()
    {
        _self = GetComponent<FactionMember>();
        _rb = GetComponentInParent<Rigidbody2D>();

        ObstacleQuery.FillDefaultIfEmpty(ref _obstacleLayers);
    }

    private void Update()
    {
        if (Time.time >= _nextRetargetTime)
        {
            _nextRetargetTime = Time.time + _retargetInterval;
            if (!_tacticalControl)
                _target = FactionMember.FindClosestHostile(transform.position, _self.Faction, _detectionRange);
        }

        if (!_tacticalControl)
        {
            _hasLineOfSight = _target != null && HasLineOfSight(_target);
            return;
        }

        // Observe at a bounded cadence, never update remembered positions through walls.
        if (Time.time < _nextObservation)
            return;
        _nextObservation = Time.time + _observationInterval;
        _hasLineOfSight = IsVisible(_target, Mathf.Max(_detectionRange, _trackingRange));
        if (!_hasLineOfSight)
        {
            // Keep the known actor when hidden, but never read its position into observation memory.
            // New targets must be visible inside acquisition range (expanded by explicit damage alert).
            FactionMember visible = FindVisibleHostile();
            if (visible != null || !IsValidTarget(_target))
                _target = visible;
            _hasLineOfSight = visible != null;
        }
        if (_hasLineOfSight)
        {
            _observedPosition = _target.transform.position;
            // Sample motion only with sight; consumers predict from this snapshot, not hidden motion.
            var targetBody = _target.GetComponentInParent<Rigidbody2D>();
            _observedVelocity = targetBody != null ? targetBody.linearVelocity : Vector2.zero;
            _lastSeenTime = Time.time;
        }
    }

    private bool IsValidTarget(FactionMember target)
        => target != null && target.isActiveAndEnabled
            && target.gameObject.scene.GetPhysicsScene2D() == gameObject.scene.GetPhysicsScene2D()
            && target.IsHostileTo(_self.Faction);

    private bool IsVisible(FactionMember target, float range)
    {
        return IsValidTarget(target)
            && ((Vector2)target.transform.position - (Vector2)transform.position).sqrMagnitude <= range * range
            && HasLineOfSight(target);
    }

    private FactionMember FindVisibleHostile()
    {
        FactionMember closest = null;
        float range = _alerted ? Mathf.Max(_detectionRange, _trackingRange) : _detectionRange;
        float best = range * range;
        foreach (FactionMember candidate in FactionMember.All)
        {
            if (!IsVisible(candidate, range))
                continue;
            float distance = ((Vector2)candidate.transform.position - (Vector2)transform.position).sqrMagnitude;
            if (distance <= best)
            {
                closest = candidate;
                best = distance;
            }
        }
        return closest;
    }

    private void OnDisable()
    {
        _attackIntent = false;
        _alerted = false;
        _nextObservation = 0f;
        _target = null;
        _hasLineOfSight = false;
        _lastSeenTime = float.NegativeInfinity;
        _observedVelocity = Vector2.zero;
    }

    private bool HasLineOfSight(FactionMember target)
    {
        if (!_tacticalControl)
            return !ObstacleQuery.IsBlocked(transform.position, target.transform.position, _obstacleLayers);
        Vector2 origin = transform.position;
        Vector2 delta = (Vector2)target.transform.position - origin;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(_obstacleLayers);
        filter.useTriggers = false;
        _sightHits.Clear();
        gameObject.scene.GetPhysicsScene2D().Raycast(origin, delta.normalized, delta.magnitude, filter, _sightHits);
        foreach (RaycastHit2D hit in _sightHits)
            if (hit.distance > ObstacleQuery.START_OVERLAP_EPSILON)
                return false;
        return true;
    }

    public bool TryGetAimPoint(out Vector2 worldPoint)
    {
        if (_tacticalControl)
        {
            worldPoint = _tacticalAim;
            return _attackIntent;
        }
        worldPoint = default;
        if (_target == null)
            return false;

        worldPoint = _target.transform.position;
        return true;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, _detectionRange);

        if (!Application.isPlaying || _target == null)
            return;

        WeaponWielder wielder = GetComponent<WeaponWielder>();
        Vector2 origin = wielder != null ? (Vector2)wielder.FirePoint.position : (Vector2)transform.position;
        float currentAngle = wielder != null ? wielder.CurrentAngle : 0f;

        Vector2 baseDirection = ((Vector2)_target.transform.position - origin).normalized;
        float baseAngle = Mathf.Atan2(baseDirection.y, baseDirection.x) * Mathf.Rad2Deg;
        float halfAngle = currentAngle * 0.5f;
        int segments = Mathf.Max(8, Mathf.RoundToInt(currentAngle / 5f));

        Gizmos.color = new Color(1f, 1f, 0.6f, 0.6f);
        Vector3 previous = origin;
        for (int i = 0; i <= segments; i++)
        {
            float angle = (baseAngle - halfAngle + (currentAngle * i / Mathf.Max(1, segments))) * Mathf.Deg2Rad;
            Vector3 point = origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 2f;
            if (i > 0)
                Gizmos.DrawLine(previous, point);
            previous = point;
        }

        Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.8f);
        Vector3 originV3 = origin;
        Vector3 leftDirection = Quaternion.Euler(0f, 0f, baseAngle - halfAngle) * Vector3.right;
        Vector3 rightDirection = Quaternion.Euler(0f, 0f, baseAngle + halfAngle) * Vector3.right;
        Gizmos.DrawLine(originV3, originV3 + leftDirection * 2f);
        Gizmos.DrawLine(originV3, originV3 + rightDirection * 2f);
        Gizmos.DrawLine(originV3, originV3 + (Vector3)(baseDirection * 2f));
    }
}
