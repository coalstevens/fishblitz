# Combat — system map

Shared combat for players, enemies, and traps.

## Flow

```text
PlayerMovement / enemy AI → PhysicsMovementMotor2D → Rigidbody2D forces + solid contacts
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

## Actor movement and physics

- `PhysicsMovementMotor2D` is the shared player/enemy locomotion motor. Controllers call `Drive` every `FixedUpdate`; the motor runs afterward (`DefaultExecutionOrder(100)`) and consumes the request once. Missing requests mean bounded idle braking, including stationary enemies and disabled controllers. `Configure(PhysicsMovementSettings)` receives a resolved copy from data, retained across missing requests and disable/re-enable. The motor has no serialized tuning or fallback constants. Owners configure it in `Awake`; `Start` asserts setup, and unconfigured motors apply no locomotion force.
- The motor applies velocity-error feedback as a bounded force, without mass compensation or total-velocity clamps. Mass affects acceleration, impacts, and pushing. `VelocityGain` controls responsiveness; driving/braking limits control how strongly movement resists external motion. Passive Rigidbody damping also dissipates motion.
- Controllers own intent, not body velocity. `HardStop` is reserved for resets/teleports/tutorial freezes; ordinary stops and movement-restricted states brake rather than cancel impacts.
- Actor prefabs use dynamic, zero-gravity bodies, frozen rotation, continuous collision detection, mass 1 as an initial reference, and damping 0.5. `Assets/Combat/ActorBody.physicsMaterial2D` supplies frictionless, non-bouncy body contact; motor braking/damping represent top-down ground resistance. Tune mass and force together per creature.
- Solid colliders supply natural creature pushing/impact momentum. Damage colliders remain separate triggers. Chaser contact damage has no extra scripted impulse; projectiles still supply explicit attack impulses. The People/FlyingEnemy/GroundEnemy collision pairs already permit physical contact; faction only filters damage.
- Birds and their shared `SteeringForces` implementation are deliberately not migrated. Fixed cannon traps are not locomoting actors.

### Configuration ownership

| Owner | Authored source |
| --- | --- |
| `PlayerMovement` | `PlayerMovementData.Walking` / `.Wheelbarrow`; applies load penalties to a settings copy |
| `FlyingChaser` | `FlyingChaserMovementData`: motor settings plus wander/chase speeds and force caps |
| `ProjectileFiringEnemy` | `ProjectileFiringEnemyMovementData`: motor settings plus idle/engage speeds |
| `PhysicsMovementSetup` | `PhysicsMovementData`: explicit configuration for stationary actors (currently WedgeBowEnemy) |

Each actor has exactly one configuration owner. Enemy motor settings are configured at initialization; player settings refresh reactively. Enemy spatial/detection/firing behavior still lives on the behavior components. Runtime configuration is not saved.

## Verification

- Run **Tools → Combat → Check Physics Movement**, or Unity batch mode with `-executeMethod PhysicsMovementChecks.Run -quit`. Checks also cover reactive player load/capacity/strength/data updates, clear ordering, re-enable refresh, retained controller configuration, data-backed prefab owners, and force-free behavior before configuration. Physics checks use an isolated preview physics scene: mass-dependent motor acceleration/impulses, preserved high-speed impacts, gradual braking/rest, reset/lifecycle intent clearing, solid momentum transfer, and actor prefab wiring/collision layers.
- The same check command validates player carrying/strength math and held/parked wheelbarrow capacity configuration. See [player movement](../Player/Movement/README.md) for load/strength ownership and tuning.
- Play Mode feel checks: walk/release/reverse; carry/use wheelbarrow; push idle and moving enemies; hit player/enemies with arrows while moving, charging, waiting, and firing. Strong impacts may exceed authored walking speed and should decay rather than disappear in one tick. Verify tutorial hard stops still stop immediately. Tune force limits/mass/damping for feel.

## Wiring

- Player: `Assets/Core/Player/Player.prefab`; [health/state](../Player/Core/README.md) and [energy/survival](../Player/Survival/README.md) implementations remain player-owned.
- Combat actor/projectile prefabs: `Assets/Combat/`. Movement assets alongside them: `ChaserMovementData.asset`, shared `ProjectileEnemyMovementData.asset` (SingleShot/SpreadShot/ParallellShot), and `StationaryMovementData.asset` (WedgeBowEnemy).
- Weapon assets: `Assets/Resources/Items/`.
