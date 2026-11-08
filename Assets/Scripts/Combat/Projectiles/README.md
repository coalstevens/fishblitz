# Projectiles — system map

Faction-independent projectiles shared by weapons, pattern-firing enemies, and traps.

## Lifecycle

1. `ProjectileEmitter.Fire` gets an instance from `ObjectPooling`, positions/orients it, and supplies direction plus a `Damage` payload to `Projectile.Launch`.
2. `Projectile` initializes its child `ContactHitbox`, records the launched hit-collider center, sets velocity, and checks its travelled path against `ObstacleQuery`.
3. Before a target hit, `CanHitTarget` checks the latest obstacle segment and optional `IProjectileProtection`. [Crouch cover](../Cover/README.md) uses the actual straight hit-collider path, not a ray aimed at the target center. Protected arrows continue without damage, knockback, or a hit event.
4. An accepted hit, obstacle, or expired lifespan returns it to the pool. Return/external disable stops motion, clears the hitbox payload and shot context, and resets its tint. Every launch records a fresh origin.

## Wiring and change points

- Prefabs live in `Assets/Combat/`; they need `Projectile`, `Rigidbody2D`, `SpriteRenderer`, and a `ContactHitbox` on an active child or the root to damage targets.
- Damage/faction come from the attacker at fire time, not the projectile prefab. The same prefab can serve multiple factions.
- Spawn/orientation: `ProjectileEmitter`. Base speed, lifespan, obstacle mask, and flight lifecycle: `Projectile`. The emitter's per-shot speed multiplier is supplied by `RangedWeaponItem.ProjectileSpeedMultiplier` for shared weapon wielders; pooling never changes the prefab's base speed.
- Trigger damage and knockback: [Damage](../Damage/README.md). Pool implementation: `Assets/Scripts/Base Systems/ObjectPooling.cs`.
