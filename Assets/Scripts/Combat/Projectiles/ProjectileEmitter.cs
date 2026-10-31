using UnityEngine;

/// <summary>
/// One place that spawns, aims and launches a pooled projectile. Every attacker
/// (weapons, traps, legacy projectile enemies) goes through this so faction and
/// damage are always supplied at fire time.
/// </summary>
public static class ProjectileEmitter
{
    public static Projectile Fire(
        GameObject projectilePrefab,
        Vector2 position,
        Vector2 direction,
        in Damage damage,
        float speedMultiplier = 1f)
    {
        if (projectilePrefab == null || direction.sqrMagnitude <= 0.0001f)
            return null;

        direction = direction.normalized;

        GameObject projectileObject = ObjectPooling.SpawnObject(projectilePrefab, position, Quaternion.identity);
        projectileObject.transform.localRotation = Quaternion.FromToRotation(Vector2.left, direction);

        Projectile projectile = projectileObject.GetComponent<Projectile>();
        if (projectile == null)
        {
            Debug.LogError($"{projectilePrefab.name} has no {nameof(Projectile)} component.", projectileObject);
            return null;
        }

        projectile.Launch(direction, damage, speedMultiplier);
        return projectile;
    }
}
