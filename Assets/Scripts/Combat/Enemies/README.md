# Enemies and traps — system map

Actor behavior and health; shared weapon aiming lives in [Weapons](../Weapons/README.md).

## Behaviors

- `FlyingChaser`: wanders, detects hostile actors, and chases using steering and obstacle avoidance. Contact damage is a separate `ContactHitbox` concern.
- `SteeringForces`: movement helpers for seeking, wandering, avoidance, and flocking; also used outside combat.
- `ProjectileFiringEnemy`: owns idle/engage/fire behavior and single, spread, parallel, burst, aimed, and ring patterns. Fires directly through `ProjectileEmitter`; it does not use `WeaponWielder`.
- `CannonTrap`: fires at a fixed interval in an authored direction, also directly through `ProjectileEmitter`.
- `EnemyHealth`: implements `IDamageable`, owns health and temporary invulnerability, and destroys the actor on death.

## Wiring and change points

- Actor/trap prefabs live in `Assets/Combat/`. Tune movement, detection, patterns, and firing cadence on their behavior components.
- `FlyingChaser` and `ProjectileFiringEnemy` require rigidbodies and enemy health. Faction membership participates in shared hostile-target lookup; defensive colliders use `Hurtbox`.
- `WedgeBowEnemy.prefab` uses `EnemyAimProvider` plus `WeaponWielder` instead of the pattern-firing controller. Weapon charge/aim changes belong in `../Weapons/`.
- Health/death behavior: `EnemyHealth`. Shared hit filtering and knockback: `../Damage/`.
