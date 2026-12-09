using UnityEngine;

/// <summary>
/// Shared "can a shot or a line of sight get from A to B" queries.
/// Scene-wide bounds boxes (the World layer) contain every spawn point, and a
/// linecast that starts inside a collider reports a zero-distance hit, so those
/// are ignored here. Only colliders genuinely entered count as blocking.
/// </summary>
public static class ObstacleQuery
{
    public const float START_OVERLAP_EPSILON = 0.0001f;

    private static readonly string[] DEFAULT_OBSTACLE_LAYERS = { "HighObstacle", "WorldBorder" };

    /// <summary>What blocks a shot when a prefab leaves its mask empty.</summary>
    public static LayerMask DefaultObstacleLayers => LayerMask.GetMask(DEFAULT_OBSTACLE_LAYERS);

    public static void FillDefaultIfEmpty(ref LayerMask layers)
    {
        if (layers.value == 0)
            layers = DefaultObstacleLayers;
    }

    public static bool IsBlocked(Vector2 from, Vector2 to, LayerMask layers)
        => TryGetHit(from, to, layers, out _);

    public static bool TryGetHit(Vector2 from, Vector2 to, LayerMask layers, out RaycastHit2D obstacle)
    {
        obstacle = default;
        if (layers.value == 0) return false;
        foreach (RaycastHit2D hit in Physics2D.LinecastAll(from, to, layers))
        {
            if (hit.collider == null || hit.distance <= START_OVERLAP_EPSILON) continue;
            obstacle = hit;
            return true;
        }
        return false;
    }
}
