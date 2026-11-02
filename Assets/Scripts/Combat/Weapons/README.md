# Weapons — system map

Players and AI share a charging/firing runtime, with different aim and attack-intent adapters.

## Ownership and flow

- `IAimProvider`: aim point, attack intent, action eligibility, and stationary state.
- `PlayerAimProvider`: mouse aim and held `UseItem` input; gates weapon use against player state, carrying, wheelbarrow use, and UI.
- `EnemyAimProvider`: closest hostile target in range, checked for line of sight. Does not control enemy locomotion.
- `WeaponWielder`: owns charge/focus state, samples a shot direction inside the current cone, and fires through `ProjectileEmitter`. `_fireOnRelease` selects release-to-fire versus automatic firing once focused.
- `RangedWeaponItem`: shared asset configuration; its `InstanceData` holds per-instance clip, reload, and cooldown state. `WedgeBow` adds focus angles/timing and movement-while-charging settings.
- `Reloader`: advances reload/cooldown on the active instance. `ReloadBar` displays reload progress; `WedgeBowView` displays the aiming cone.
- `PlayerWeaponStateBinder`: supplies the inventory's active `WedgeBow` and existing instance data to the wielder, retaining clip state across slot swaps. Listens to both active-slot selection and active-slot content updates; empty/non-weapon slots and binder disable unequip the weapon. Updates to the same equipped instance do not interrupt charging.

## Wiring

- Owner needs `WeaponWielder`, `Reloader`, and an `IAimProvider` on the same object. View components are optional; faction and optional `IEnergyUser` are resolved from the owner hierarchy.
- Player setup: `Assets/Core/Player/Player.prefab`, with an inventory reference on the binder and no default weapon on the wielder. Inventory is the authority; the player cannot fire without an equipped weapon.
- `WeaponWielder.Awake` uses a default weapon only if no explicit `SetWeapon` call has occurred. An explicit null assignment must suppress the fallback too, regardless of binder/Awake initialization order.
- AI example: `Assets/Combat/WedgeBowEnemy.prefab`, with a default weapon and `EnemyAimProvider`.
- Weapon assets live in `Assets/Resources/Items/`. The runtime currently equips `WedgeBow`, not arbitrary `RangedWeaponItem` subclasses.
- Only the player's wielder should enable `_controlsPlayerState`; it allows charge transitions into/out of `BowCharging`. Starting any player bow charge leaves Crouched, including movement-enabled bows; `PlayerCrouch` rejects re-crouching during charging so attacks cannot retain cover protection.

## Where to change things

- Weapon balance: item asset. Charge/fire behavior: `WeaponWielder`.
- Input/targeting: aim provider. Inventory switching: binder.
- Ammo timing/state: `Reloader` and `RangedWeaponItem.InstanceData`.
- Energy spending is optional via `IEnergyUser`; the player's implementation lives outside this folder.
