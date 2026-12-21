# Combat — system map

Shared combat for players, enemies, and traps.

## Flow

```text
PlayerMovement / enemy AI → PhysicsMovementMotor2D → Rigidbody2D forces + solid contacts
IAimProvider → WeaponWielder → ProjectileEmitter → Projectile
ContactHitbox → Hurtbox → IDamageable (PlayerHealth / EnemyHealth)
```

`CannonTrap` fires through `ProjectileEmitter` directly, without `WeaponWielder`.

## Systems

- [Weapons](Weapons/README.md): aim/input adapters, charging, weapon data, reloads, and weapon UI.
- [Projectiles](Projectiles/README.md): pooled spawning, flight, and return lifecycle.
- [Damage](Damage/README.md): hit detection, damage payloads, defensive colliders, and knockback.
- [Arena obstacles](Cover/README.md): physical low obstacles and projectile/navigation rules; crouch-based cover protection has been removed.
- [Enemies](Enemies/README.md): movement, tactical archers, enemy health, and traps.
- [Combat simulation](Simulation/README.md): standalone TargetRange five-level arena, random enemies/logs, death retries, and win loop.

## Shared rules

- `FactionMember` registers active actors for hostile-target lookup. `Faction.cs` defines hostility: different factions are hostile, including Neutral versus Friendly/Enemy.
- `ObstacleQuery` is shared by targeting and projectile flight. Empty masks default to `FlightAndShotBlocker` (slot 18), including arena walls; casts ignore colliders containing their starting point.

## Actor movement and physics

- `PhysicsMovementMotor2D` is the shared player/enemy locomotion motor. Controllers call `Drive` every `FixedUpdate`; the motor runs afterward (`DefaultExecutionOrder(100)`) and consumes the request once. Missing requests mean bounded idle braking, including stationary enemies and disabled controllers. `Configure(PhysicsMovementSettings)` receives a resolved copy from data, retained across missing requests and disable/re-enable. The motor has no serialized tuning or fallback constants. Owners configure it in `Awake`; `Start` asserts setup, and unconfigured motors apply no locomotion force.
- The motor applies velocity-error feedback as a bounded force, without mass compensation or total-velocity clamps. Mass affects acceleration, impacts, and pushing. `VelocityGain` controls responsiveness; driving/braking limits control how strongly movement resists external motion. Passive Rigidbody damping also dissipates motion.
- Controllers own intent, not body velocity. `HardStop` is reserved for resets/teleports/tutorial freezes; ordinary stops and movement-restricted states brake rather than cancel impacts.
- Actor prefabs use dynamic, zero-gravity bodies, frozen rotation, continuous collision detection, mass 1 as an initial reference, and damping 0.5. `Assets/Combat/Physics/ActorBody.physicsMaterial2D` supplies frictionless, non-bouncy body contact; motor braking/damping represent top-down ground resistance. Tune mass and force together per creature.
- Solid colliders supply natural creature pushing/impact momentum. Damage colliders remain separate triggers. Chaser contact damage has no extra scripted impulse; projectiles still supply explicit attack impulses. The Characters/FlyingEnemy/GroundEnemy collision pairs already permit physical contact; faction only filters damage.
- Birds and their shared `SteeringForces` implementation are deliberately not migrated. Fixed cannon traps are not locomoting actors.

### Configuration ownership

| Owner | Authored source |
| --- | --- |
| `PlayerMovement` | `PlayerMovementData.Walking` / `.Wheelbarrow`; applies load penalties to a settings copy |
| `FlyingChaser` | `FlyingChaserMovementData`: motor settings, wander/chase intent, locked fly-by speed/force/overshoot and recovery timing/braking |
| `WedgeBowEnemyController` | `WedgeBowEnemyData`: motor settings plus tactical movement/timing/ranges |
| `PhysicsMovementSetup` | `PhysicsMovementData`: explicit configuration for stationary actors without a locomotion controller |

Each actor has exactly one configuration owner. Enemy motor settings are configured at initialization; player settings refresh reactively. FlyingChaser and bow enemies share `EnemyAimProvider` perception; the chaser only uses observations and retains its flying steering/contact attack, not archer tactics. `Rotorseed.prefab` (formerly FlyingChaserEnemy, GUID preserved) uses its own Aseprite art and imported Idle/Spin controller through `RotorseedView`; Spin during the committed charge and recovery; Idle otherwise. Its half-scale box body/hurtbox are unchanged. Enemy spatial/detection/firing behavior still lives on the behavior components. Runtime configuration is not saved.

## Verification

- Verify player load/strength updates and matching held/parked wheelbarrow capacities in Play Mode. See [player movement](../Player/Movement/README.md) for load/strength ownership and tuning.
- Play Mode feel checks: walk/release/reverse; carry/use wheelbarrow; push idle and moving enemies; hit player/enemies with arrows while moving, charging, waiting, and firing. Strong impacts may exceed authored walking speed and should decay rather than disappear in one tick. Verify tutorial hard stops still stop immediately. Tune force limits/mass/damping for feel.

## Wiring

- Player: `Assets/Core/Player/Player.prefab`; [health/state](../Player/Core/README.md) and [energy/survival](../Player/Survival/README.md) implementations remain player-owned.
- `Assets/Combat/Enemies/Archers/`: Mulcher/Flank prefabs and tuning data, plus enemy-only `MulcherWeapon.asset` / `EnemyWedgeBow.asset` (player balance stays separate).
- `Assets/Combat/Enemies/Chasers/`: flying chaser prefab and `ChaserMovementData.asset`.
- `Assets/Combat/Projectiles/`: Arrow, MulcherCone, Cannon_Shot and ThrownObject prefabs. `Physics/`: actor body material and stationary movement data. `UI/`: reload frame. `Simulation/`: six practice bow assets.
- Obsolete Cover/SingleShot/SpreadShot/ParallellShot prefabs, pattern-firing controller and its movement data were removed. TargetRange no longer spawns cover; general obstacle physics/navigation remain.
- Weapon assets: `Assets/Resources/Items/`.
