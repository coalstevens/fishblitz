using UnityEngine;

/// <summary>Optional target-side protection against ordinary straight projectiles, not melee.</summary>
public interface IProjectileProtection
{
    bool IsProtectedFromProjectile(Vector2 shotOrigin, Vector2 shotPosition);
}
