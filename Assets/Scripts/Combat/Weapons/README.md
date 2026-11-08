# Weapons — system map

Players and AI share a charging/firing runtime, with different aim and attack-intent adapters.

## Ownership and flow

- `IAimProvider`: aim point, attack intent, action eligibility, and stationary state.
- `PlayerAimProvider`: mouse aim and held `UseItem` input; gates weapon use against player state, carrying, wheelbarrow use, and UI. Hands must stay empty throughout charging/release. A press begun while carrying/holding a wheelbarrow is reserved for putdown; release and press again after emptying hands to charge. BowCharging permits continuation of the current bow, not other item use.
- `EnemyAimProvider`: standalone closest-hostile/line-of-sight adapter, or tactical perception/intent adapter for `WedgeBowEnemyController` and perception-only adapter for `FlyingChaser` (no weapon required). Tactical mode acquires only visible hostiles in the same physics scene inside `_detectionRange`. `_trackingRange` optionally extends visibility checks for an already-acquired target (BasicBowEnemy: 80 vs 24 acquisition); zero retains the acquisition range. Visible observations also snapshot target Rigidbody velocity (`LastSeenVelocity`, zero without a body), used only by the chaser's bounded lunge prediction; bow aim is unchanged. Occlusion retains the known actor for reacquisition but never updates its observed position/velocity/time through walls. Another visible hostile inside acquisition range can replace it. `Alert()` (chaser nonlethal damage) expands acquisition to tracking range without bypassing sight. Disable clears the target, alert flag, observed velocity and observation timestamp. Does not control locomotion. Execution order: provider (-30), tactical controller (-20), shared weapon runtime (default).
- `WeaponWielder`: owns charge/focus state, samples a shot direction inside the current cone, and fires through `ProjectileEmitter`. `_fireOnRelease` selects release-to-fire versus automatic firing once focused. An optional same-object `IAIWeaponControl` additionally gates AI release, not player release-to-fire. `IsReadyForShot` exposes ammo/cooldown/energy readiness; `ShotFired` fires only after a real shot. `CancelCharge`, lost aim-provider eligibility (including occupied hands), and disable end charging without shooting.
- `RangedWeaponItem`: shared asset configuration; its `InstanceData` holds per-instance clip, reload, and cooldown state. `WedgeBow` adds focus angles/timing and movement-while-charging settings.
- `Reloader`: advances reload/cooldown on the active instance. `ReloadBar` displays reload progress; `WedgeBowView` displays the aiming cone.
- `PlayerWeaponStateBinder`: supplies the inventory's active `WedgeBow` and existing instance data to the wielder, retaining clip state across slot swaps. Listens to both active-slot selection and active-slot content updates; empty/non-weapon slots and binder disable unequip the weapon. Updates to the same equipped instance do not interrupt charging.

## Wiring

- Owner needs `WeaponWielder`, `Reloader`, and an `IAimProvider` on the same object. View components are optional; faction and optional `IEnergyUser` are resolved from the owner hierarchy.
- Player setup: `Assets/Core/Player/Player.prefab`, with an inventory reference on the binder and no default weapon on the wielder. Weapon runtime lives on the **Weapon** child, not the root movement object; external owners must resolve it through the player hierarchy. Inventory is the authority; the player cannot fire without an equipped weapon.
- `WeaponWielder.Awake` uses a default weapon only if no explicit `SetWeapon` call has occurred. An explicit null assignment must suppress the fallback too, regardless of binder/Awake initialization order.
- AI examples: `Assets/Combat/BasicBowEnemy.prefab` and `Assets/Combat/FlankBowEnemy.prefab`, with its own `Assets/Combat/EnemyWedgeBow.asset`, `EnemyAimProvider`, tactical controller, and red `WedgeBowView` draw telegraph. See [enemy tactics](../Enemies/README.md#wedge-bow-tactical-opponent). The view rotates its wedge even without a bow pivot and destroys its runtime mesh/materials on teardown.
- Weapon assets live in `Assets/Resources/Items/`. The runtime currently equips `WedgeBow`, not arbitrary `RangedWeaponItem` subclasses.
- Only the player's wielder should enable `_controlsPlayerState`; it allows charge transitions into/out of `BowCharging`. Starting any player bow charge leaves Crouched, including movement-enabled bows; `PlayerCrouch` rejects re-crouching during charging so attacks cannot retain cover protection.

## Where to change things

- Weapon balance: item asset. `RangedWeaponItem.ProjectileSpeedMultiplier` defaults to 1 and is passed through the emitter at launch; tune an individual weapon without changing the shared projectile prefab or other wielders. EnemyWedgeBow uses 1.4 (28 units/s with Arrow); player bows keep the default 20 units/s. Charge/fire behavior: `WeaponWielder`.
- Input/targeting: aim provider. Inventory switching: binder.
- Ammo timing/state: `Reloader` and `RangedWeaponItem.InstanceData`.
- Energy spending is optional via `IEnergyUser`; the player's implementation lives outside this folder.
