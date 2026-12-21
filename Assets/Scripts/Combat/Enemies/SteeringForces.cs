using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public interface IFlockMate
{
    Vector2 Position { get; }
    Vector2 Velocity { get; }
}

public static class SteeringForces
{
    // Main-thread synchronous queries; reused across bird/chaser calls.
    private static readonly List<RaycastHit2D> _avoidanceHits = new();
    public static Vector2 Seek(Vector2 position, Vector2 velocity, Vector2 targetPosition, float speedLimit, float steerForceLimit)
    {
        Vector2 desired = (targetPosition - position).normalized * speedLimit;
        Vector2 steer = desired - velocity;
        if (steer.magnitude >= steerForceLimit)
            steer = steer.normalized * steerForceLimit;

        return steer;
    }

    public static Vector2 CalculateWanderForce(
        Vector2 position,
        Vector2 velocity,
        float speedLimit,
        float steerForceLimit,
        float wanderRingDistance,
        float wanderRingRadius,
        ref Vector2 targetPosition,
        out Vector2 ringCenter)
    {
        ringCenter = position + velocity.normalized * wanderRingDistance;
        targetPosition = ringCenter + wanderRingRadius * Random.insideUnitCircle.normalized;
        return Seek(position, velocity, targetPosition, speedLimit, steerForceLimit);
    }

    public static Vector2 CalculateAvoidanceForce(
        Vector2 position,
        Vector2 velocity,
        float circleCastRadius,
        float circleCastRange,
        float avoidanceWeight,
        LayerMask interactionLayers,
        out Vector2 obstaclePosition,
        Transform ignoredObstacleRoot = null,
        PhysicsScene2D physicsScene = default)
    {
        obstaclePosition = Vector2.zero;

        if (circleCastRange <= 0 || circleCastRadius <= 0)
        {
            Debug.LogWarning("CircleCast parameters should be greater than zero.");
            return Vector2.zero;
        }

        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(interactionLayers);
        _avoidanceHits.Clear();
        if (!physicsScene.IsValid()) physicsScene = Physics2D.defaultPhysicsScene;
        physicsScene.CircleCast(position, circleCastRadius, velocity.normalized, circleCastRange,
            filter, _avoidanceHits);
        RaycastHit2D nearest = default;
        float distance = float.PositiveInfinity;
        foreach (var hit in _avoidanceHits)
        {
            if (hit.collider == null || (ignoredObstacleRoot != null
                && hit.collider.transform.IsChildOf(ignoredObstacleRoot))) continue;
            if (hit.distance < distance) { nearest = hit; distance = hit.distance; }
        }
        if (nearest.collider != null)
        {
            obstaclePosition = nearest.point;
            return (1 - nearest.fraction) * avoidanceWeight * nearest.normal;
        }

        return Vector2.zero;
    }

    public static Vector2 CalculateBoidForce<T>(
        Vector2 position,
        Vector2 velocity,
        IEnumerable<T> flockMates,
        float boidForceWeight,
        float maxMates,
        float separationWeight,
        float alignmentWeight,
        float cohesionWeight) where T : IFlockMate
    {
        Vector2 separation = Vector2.zero;
        Vector2 alignment = Vector2.zero;
        Vector2 cohesion = Vector2.zero;
        int count = 0;

        var sortedMates = flockMates
            .Where(m => m != null)
            .OrderBy(m => Vector2.Distance(position, m.Position));

        foreach (var mate in sortedMates)
        {
            float distance = Vector2.Distance(position, mate.Position);
            if (distance > 0.0001f) separation += (position - mate.Position) / distance;
            alignment += mate.Velocity;
            cohesion += mate.Position;
            count++;

            if (count >= maxMates)
                break;
        }

        if (count > 0)
        {
            separation /= count;
            alignment /= count;
            cohesion /= count;
            cohesion = (cohesion - position).normalized;
            Vector2 boidForce =
                (separation.normalized * separationWeight +
                alignment.normalized * alignmentWeight +
                cohesion * cohesionWeight).normalized;
            return boidForce * boidForceWeight;
        }

        return Vector2.zero;
    }

}
