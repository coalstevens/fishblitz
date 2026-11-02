using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Low cover geometry. Callers own whether the target is crouched and whether
/// the attack can be avoided; this component only answers the spatial question.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public class CoverObject : MonoBehaviour
{
    [Tooltip("Maximum gap between the target point and the cover's nearest edge, in world units.")]
    [SerializeField, Min(0f)] private float _protectionDistance = 0.75f;

    private static readonly HashSet<CoverObject> ActiveCover = new();
    private readonly List<RaycastHit2D> _hits = new();
    private Collider2D _collider;

    public float ProtectionDistance => _protectionDistance;

    private void Awake()
    {
        _collider = GetComponent<Collider2D>();
    }

    private void OnEnable() => ActiveCover.Add(this);

    private void OnDisable() => ActiveCover.Remove(this);

    public static bool IsProtected(PhysicsScene2D physicsScene, Vector2 shotOrigin,
        Vector2 shotPosition, Vector2 targetPosition)
    {
        foreach (CoverObject cover in ActiveCover)
        {
            if (cover != null && cover.gameObject.scene.GetPhysicsScene2D() == physicsScene
                && cover.ProtectsAgainst(shotOrigin, shotPosition, targetPosition))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Checks the arrow's actual straight path, separately from the target's
    /// body position used for proximity. Cover beyond the target cannot protect it.
    /// </summary>
    public bool ProtectsAgainst(Vector2 shotOrigin, Vector2 shotPosition, Vector2 targetPosition)
    {
        if (!isActiveAndEnabled || !_collider.enabled || _collider.isTrigger)
            return false;

        // Neither shooting out of cover nor standing inside it grants protection.
        if (_collider.OverlapPoint(shotOrigin) || _collider.OverlapPoint(targetPosition))
            return false;

        Vector2 nearestEdge = _collider.ClosestPoint(targetPosition);
        if ((targetPosition - nearestEdge).sqrMagnitude > _protectionDistance * _protectionDistance)
            return false;

        Vector2 path = shotPosition - shotOrigin;
        float travelledDistance = path.magnitude;
        if (travelledDistance <= ObstacleQuery.START_OVERLAP_EPSILON)
            return false;

        Vector2 direction = path / travelledDistance;
        float targetDistance = Vector2.Dot(targetPosition - shotOrigin, direction);
        float distance = Mathf.Min(travelledDistance, targetDistance);
        if (distance <= ObstacleQuery.START_OVERLAP_EPSILON)
            return false;

        var filter = new ContactFilter2D();
        filter.SetLayerMask(1 << gameObject.layer);
        filter.useTriggers = false;
        _hits.Clear();
        gameObject.scene.GetPhysicsScene2D().Raycast(shotOrigin, direction, distance, filter, _hits);
        foreach (RaycastHit2D hit in _hits)
        {
            if (hit.collider == _collider && hit.distance > ObstacleQuery.START_OVERLAP_EPSILON)
                return true;
        }

        return false;
    }

    private void OnValidate()
    {
        _protectionDistance = Mathf.Max(0f, _protectionDistance);
        if (TryGetComponent<Collider2D>(out var collider) && collider.isTrigger)
            Debug.LogWarning($"{nameof(CoverObject)} on {name} requires a solid collider.", this);
    }
}
