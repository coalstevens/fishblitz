# Projectiles — system map

Faction-independent projectiles shared by weapons, carried throws, and traps.

## Lifecycle

1. `ProjectileEmitter.Fire` gets an instance from `ObjectPooling`, positions/orients it, and supplies direction plus a `Damage` payload to `Projectile.Launch`.
2. `Projectile` initializes its child `ContactHitbox`, sets velocity, and checks its travelled path against `ObstacleQuery`.
3. Before a target hit, `CanHitTarget` checks flight/landing state and the latest obstacle segment so tall obstacles win over trigger callbacks. Target crouch/nearby low obstacles do not reject hits; ordinary health vulnerability/faction checks still apply.
4. An accepted hit, obstacle, or expired lifespan returns it to the pool. Optional `IProjectileLanding` payloads must land first; when no safe spot exists, flight stops, target hits are rejected and FixedUpdate retries without losing the payload. Obstacle sweeps report the actual contact point rather than an overshot body position. Return/external disable stops motion, clears the hitbox payload and shot context, and resets its tint. Every launch records a fresh sweep start.

## Wiring and change points

- Prefabs live in `Assets/Combat/Projectiles/`; they need `Projectile`, `Rigidbody2D`, `SpriteRenderer`, and a `ContactHitbox` on an active child or the root to damage targets.
- Damage/faction come from the attacker at fire time, not the projectile prefab. The same prefab can serve multiple factions.
- Spawn/orientation: `ProjectileEmitter`. Base speed, lifespan, configurable per-projectile obstacle mask, and flight lifecycle: `Projectile`. An empty obstacle mask resolves to `FlightAndShotBlocker` only; the Hitbox physics layer does not replace scripted obstacle sweeps. The emitter's per-shot speed multiplier is supplied by `RangedWeaponItem.ProjectileSpeedMultiplier` for shared weapon wielders; pooling never changes the prefab's base speed.
- `MulcherCone.prefab` clones Arrow's flight, pooling, obstacle mask, knockback/hitbox settings and 1.5-second lifespan, using the new **Projectiles_3** cone sprite and a cone-centered hitbox. MulcherWeapon supplies the same enemy damage/knockback and 1.4× speed (28 units/s). Orbiting Mulcher cones are cosmetic ammo children, not live projectiles; see [enemies](../Enemies/README.md).
- `ThrownObject.prefab` clones arrow flight/damage setup, with **Projectiles_1** and a centered hitbox; its empty obstacle mask uses the shared `FlightAndShotBlocker` default, passing ground/low obstacles like ordinary arrows. Landing clearance remains separate from flight blocking. `ThrownObjectPayload` receives the original top-of-stack record after launch, searches up to 8 grid rings for an unoccupied cell with a free solid footprint, then uses normal cell-centred `WorldObjectSpawner.CalculateWorldPosition` placement and record restore under Impermanent. Source prefabs keep art/sorting on Visual while their placement root and independently offset solid collider define the grounded footprint. Box/circle footprints are checked against the same physics scene; no safe space means retain/retry, not item destruction. A normal hit or lifespan expiry restores once; active records are included in scene saves as grounded objects (original ground position is the snapshot fallback if all landing cells are blocked).
- `Projectile.FinishFlight(discardPayload: true)` is the explicit arena-reset path: discard before pooling, never spawn an old wave item. External disable also discards payload data to prevent pool reuse leaks; scene transitions must save first, as normal campaign transitions do. Payload registry resets on subsystem registration.
- Trigger damage and knockback: [Damage](../Damage/README.md). Pool implementation: `Assets/Scripts/Base Systems/ObjectPooling.cs`.
