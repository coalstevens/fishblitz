# Combat — system map

Shared combat for players, enemies, and traps.

## Flow

```text
IAimProvider → WeaponWielder → ProjectileEmitter → Projectile
ContactHitbox → Hurtbox → IDamageable (PlayerHealth / EnemyHealth)
```

`ProjectileFiringEnemy` and `CannonTrap` fire through `ProjectileEmitter` directly, without `WeaponWielder`.

## Systems

- [Weapons](Weapons/README.md): aim/input adapters, charging, weapon data, reloads, and weapon UI.
- [Projectiles](Projectiles/README.md): pooled spawning, flight, and return lifecycle.
- [Damage](Damage/README.md): hit detection, damage payloads, defensive colliders, and knockback.
- [Enemies](Enemies/README.md): movement, firing patterns, enemy health, and traps.

## Shared rules

- `FactionMember` registers active actors for hostile-target lookup. `Faction.cs` defines hostility: different factions are hostile, including Neutral versus Friendly/Enemy.
- `ObstacleQuery` is shared by targeting and projectile flight. Empty masks default to `HighObstacle` and `WorldBorder`; casts ignore colliders containing their starting point.

## Wiring

- Player: `Assets/Core/Player/Player.prefab`; player health/energy implementations remain under `Assets/Scripts/Player/`.
- Combat actor/projectile prefabs: `Assets/Combat/`.
- Weapon assets: `Assets/Resources/Items/`.
