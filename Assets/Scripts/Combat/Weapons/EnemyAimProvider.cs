using UnityEngine;

/// <summary>
/// AI aim adapter. Finds a hostile FactionMember in range, checks line of sight,
/// and feeds the shared weapon runtime. No telemetry view: aim is gizmos only.
/// </summary>
[RequireComponent(typeof(FactionMember))]
public class EnemyAimProvider : MonoBehaviour, IAimProvider
{
    [Header("Targeting")]
    [SerializeField] private float _detectionRange = 12f;
    [SerializeField] private float _retargetInterval = 0.5f;
    [SerializeField] private LayerMask _obstacleLayers;
    [SerializeField] private float _stationaryVelocityThreshold = 0.01f;

    private FactionMember _self;
    private Rigidbody2D _rb;
    private FactionMember _target;
    private float _nextRetargetTime;
    private bool _hasLineOfSight;

    public FactionMember Target => _target;
    public bool WantsToAttack => _target != null && _hasLineOfSight;
    public bool CanUseWeapon => WantsToAttack;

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
            _target = FactionMember.FindClosestHostile(transform.position, _self.Faction, _detectionRange);
        }

        _hasLineOfSight = _target != null && HasLineOfSight(_target);
    }

    private bool HasLineOfSight(FactionMember target)
    {
        return !ObstacleQuery.IsBlocked(transform.position, target.transform.position, _obstacleLayers);
    }

    public bool TryGetAimPoint(out Vector2 worldPoint)
    {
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
