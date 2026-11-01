# Enemies and traps — system map

Actor behavior and health; shared weapon aiming lives in [Weapons](../Weapons/README.md).

## Behaviors

- `FlyingChaser`: wanders, detects hostile actors, and supplies desired velocity to `PhysicsMovementMotor2D`. Avoidance modifies intent against level obstacles only, allowing natural actor contact. `FlyingChaserMovementData` owns motor settings and wander/chase speeds/force caps; the controller configures the motor in Awake. Contact damage is a separate `ContactHitbox` concern; physical contact supplies knockback without an extra hitbox impulse.
- `SteeringForces`: movement helpers for seeking, wandering, avoidance, and flocking; also used outside combat.
- `ProjectileFiringEnemy`: owns idle/engage/fire behavior and single, spread, parallel, burst, aimed, and ring patterns. `ProjectileFiringEnemyMovementData` owns motor settings and idle/engage speeds; the controller configures the motor in Awake. Sends velocity intent to `PhysicsMovementMotor2D`; waiting/firing brake without zeroing physical velocity. Disable cancels waiting/firing coroutines. Fires directly through `ProjectileEmitter`; it does not use `WeaponWielder`.
- `CannonTrap`: fires at a fixed interval in an authored direction, also directly through `ProjectileEmitter`.
- `EnemyHealth`: implements `IDamageable`, owns health and temporary invulnerability, and destroys the actor on death. Disabled/dead actors reject hits; invulnerability is claimed before health notifications. Disable stops health coroutines and clears invulnerability; enable resets health.

## Wiring and change points

- Actor/trap prefabs live in `Assets/Combat/`. Tune motor settings/speeds in movement data assets beside the prefabs; detection, spatial behavior, patterns, and firing cadence remain on behavior components. Ranged actors currently share `ProjectileEnemyMovementData.asset`.
- `FlyingChaser` and `ProjectileFiringEnemy` require rigidbodies and enemy health. Faction membership participates in shared hostile-target lookup; defensive colliders use `Hurtbox`.
- `WedgeBowEnemy.prefab` uses `EnemyAimProvider` plus `WeaponWielder` instead of the pattern-firing controller. It has no locomotion intent: `PhysicsMovementSetup` configures its motor from `StationaryMovementData.asset` for bounded idle braking, so it remains pushable. No motor defaults are implied. The prefab now owns health and a child hurtbox; TargetRange retains its existing scene-added health via its removed-prefab-health override. Weapon charge/aim changes belong in `../Weapons/`.
- Health/death behavior: `EnemyHealth`. Shared hit filtering and knockback: `../Damage/`. Body/motor invariants, tuning, and automated checks: [Combat](../README.md#actor-movement-and-physics).
