# Projectiles — system map

Faction-independent projectiles shared by weapons, pattern-firing enemies, and traps.

## Lifecycle

1. `ProjectileEmitter.Fire` gets an instance from `ObjectPooling`, positions/orients it, and supplies direction plus a `Damage` payload to `Projectile.Launch`.
2. `Projectile` initializes its child `ContactHitbox`, sets velocity, and checks its travelled path against `ObstacleQuery`.
3. An accepted hit, obstacle, or expired lifespan returns it to the pool. Return stops motion, clears the hitbox payload, and resets its tint.

## Wiring and change points

- Prefabs live in `Assets/Combat/`; they need `Projectile`, `Rigidbody2D`, `SpriteRenderer`, and a `ContactHitbox` on an active child or the root to damage targets.
- Damage/faction come from the attacker at fire time, not the projectile prefab. The same prefab can serve multiple factions.
- Spawn/orientation: `ProjectileEmitter`. Speed, lifespan, obstacle mask, and flight lifecycle: `Projectile`.
- Trigger damage and knockback: [Damage](../Damage/README.md). Pool implementation: `Assets/Scripts/Base Systems/ObjectPooling.cs`.
