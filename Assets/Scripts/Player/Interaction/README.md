# Player interaction — system map

[← Player overview](../README.md)

Chooses what the player interacts with, highlights pickup targets, and manages heavy objects carried by hand or wheelbarrow. Item-slot inventory is [a separate system](../Inventory/README.md).

## Ownership

| Component | Owns |
| --- | --- |
| `PlayerCursor` | Chooses nearby targets based on facing (e.g. a log, container, or wheelbarrow); finds free putdown tiles. |
| `InteractInput` | Checks whether Interact is allowed, then asks the selected object to handle it. |
| `PlayerInteractionHighlight` | Shows which selected heavy object can be picked up. |
| `PlayerCarry` | Hand-carried objects, pickup/putdown, and dropping an item when hit. |
| `PlayerWheelBarrow` | Held wheelbarrow contents and transfers to/from a parked wheelbarrow. |
| `PlayerStrength` | Pickup progress, strength level, carry capacity, and carrying-penalty scale. |
| `StrengthData` | Strength-level thresholds, capacities, messages, and penalty tuning. |

`WorldObjectOutline` (in `WorldObjects/`) applies/restores the target's visual outline; it does not select targets.

## Connections

```text
Facing → cursor target → Interact → object's interaction
               ↓
            highlight → pickup tooltip

Pickup → hand-carried stack → strength progress
Held wheelbarrow stack ↔ parked wheelbarrow stack
Stack weight + capacity + strength → movement penalties
```

- [Core](../Core/README.md): `PlayerState` controls which actions are allowed; health requests damage drops.
- [Movement](../Movement/README.md): applies load/strength penalties to speed and driving force.
- [Presentation](../Presentation/README.md): displays carried objects and currently ends the pickup action.
- [Tooltips](../Tooltips/README.md): reads the highlighted target; owns hint timing/completion.
- [Tutorial experiment](../../TutorialExperiment/README.md): observes interaction, pickup, and placement events.

## Non-obvious rules

- **World interaction regions are non-solid.** Doors and the mill use WorldSensors trigger colliders; `IInteractable` remains authoritative, with no separate Interactable layer. Existing solid props remain on obstacle tiers. The cursor's mask still includes those tiers and slot 8. Auto-pickup uses a separate buffered `Magnetosphere` overlap query, not trigger contacts; [sensor ownership](../../Base%20Systems/README.md#character-bodies-and-world-sensors).
- **Targeting is query-based.** The retired physics-layer `Cursor` and directional cursor colliders are removed; `PlayerCursor` remains the interaction/putdown owner. Binocular frame/cursor query geometry, fishing ticker and menu cursors are unrelated and retained. [Bird observation](../../Birding/README.md) now uses the query-only BirdObservation layer (slot 11), not body contact callbacks.
- **Highlight must agree with Interact.** Select `IInteractable` first, then check whether it is a pickup-capable heavy object. Never select a different object just to show an outline.
- **Not every interactable outlines.** Containers and wheelbarrows do not; heavy targets also need available carry capacity and an allowed player state.
- **Doors allow hand-carried loads, not wheelbarrowing.** `InteractInput` exempts `SceneTransition` from the hand-carry restriction; the normal `CanInteract` state gate still blocks Barrowing and busy actions. Walk-through transitions bypass Interact and allow both hand-carrying and wheelbarrowing.
- **Pickup storage and action completion are separate.** World pickup stores the object after a delay; animation schedules the return to Idle. `TryReceiveWeightyObject` is the capacity-checked, immediate source-to-hand path for firewood piles and dry logs from woodracks: no delayed record/temporary world object; it still enters PickingUp. `IWeightyObjectSource` permits Interact while carrying so piles/racks can top up a stack without bypassing capacity. Woodracks also receive carried Wet/Dry Logs via tap Use; per-log drying and legacy-save migration belong to [woodracks](../../WorldObjects/README.md#heavy-log-woodracks).
- **Tap puts down; hold throws.** `UseItemInput` reserves a fire-button press begun while hand-carrying. Release before its configurable `_throwHoldThreshold` (0.2s on the player prefab) uses existing putdown/receiver transfer. `IWeightyObjectReceiver` accepts the peeked record; only the caller pops on success. Containers inherit that contract, while fires consume fuel without a storage stack. Rejection consumes the use action but leaves the record carried. Holding past the threshold enters `ThrowCharging` and shows the medium-bow cone; focus begins then, release launches the top stack record through `ThrownObject.prefab`. `_throwWeapon` points to `SimulationBow.asset` for live focus/damage/speed-multiplier/shot-cooldown tuning, ignoring ammo/reload. Source cooldown still applies between throws. Inventory bows remain blocked while carrying; a final putdown/throw press cannot also fire them. Wheelbarrow putdown remains immediate and cannot throw. See [weapons](../../Combat/Weapons/README.md).
- **Carry input is deferred, not rerouted.** Action callbacks reserve the carried press and snapshot its record/time/release; LateUpdate validates permissions and the unchanged top record after EventSystem.Update. Same-frame tap edges are retained. Only pointer-origin UseItem is blocked by UI; keyboard/controller use ignores the idle mouse position. Health/disable cancellation discards pending edges too; the reserved press cannot fall through into inventory use.
- **Throw ownership changes only at launch.** A pending tap/charge does not pop the stack. Dive, damage/top-record changes, menu/input deactivation, disable and action restrictions cancel it without a putdown or throw. `ThrowCharging` permits ordinary loaded movement and diving; hand-carried loads also permit diving. Successful launch uses `PlayerCarry.Pop`, immediately updating weight/presentation, then [projectile payload](../../Combat/Projectiles/README.md) owns the original record until landing. A missing source-world prefab leaves the item carried.
- **Manual placement is not a damage drop.** `ItemPlaced` reports a successful manual putdown's record and destination cell; hit-driven drops and projectile landings do not emit it. A blocked putdown leaves the object carried. These placement paths use cell-centred roots through `WorldObjectSpawner.CalculateWorldPosition`; per-object art/sorting offsets now live on Visual, not a spawn-offset component. [World-object anchors](../../WorldObjects/README.md#placement-and-visual-anchors).
- **Fishing rewards go directly to hands.** The [DriftPhase/TickerPhase minigame](../../Fishing/README.md) checks species capacity at touchdown and again on victory, creates one unique heavy fish record and pushes it immediately. Its water-to-hand lob is visual only: mid-lob saves keep the fish, and interruption restores its carried sprite without duplicating/transferring it again. Rod UseItem now charges without a nearby tile target: hold one second for full power, release to lob 1–8 units along the captured InteractDirection axis. The exact landing must satisfy fishable water collider clearance; only valid landings commit energy. Drift starts there and stays in connected water within 8 units of the original player origin; with no eligible species, casts still work and spend energy but no silhouettes appear. The eventual catch lob starts at the hooked silhouette's position. Charge/flight/Drift reserve E/Interact to cancel/reel in while Catching blocks ordinary interactions. All water is eligible through the unified `Water` layer, never tags; collider geometry/clearance and species availability still apply.
- **Stack notifications observe updated weight.** `WeightyObjectStack.StoredObjects.OnChange` reports push/pop/clear; `ReactiveCapacity` reports capacity changes. `Clear` resets weight before notifying. Movement observes these plus strength's read-only `ReactiveCarryingPenaltyScale`, not item-count polling.
- **Strength improves both capacity and movement penalties.** Pickup credit is deduplicated by persistent object ID within the runtime seen-ID set, not awarded on every repeated pickup.
- **Training overrides are temporary, not strength levels.** `PlayerStrength.BeginTemporaryCarryOverride(capacity, penaltyScale)` returns an idempotent cleanup action. While active, capacity and the reactive penalty scale stay fixed across level refreshes; pickup progression and seen-ID registration are paused. No override data enters strength saves. The scene owner clears carried contents before reducing/restoring capacity, then invokes cleanup. TargetRange uses capacity 3 and penalty scale 1/3; shared strength/movement assets and wheelbarrow capacity are unchanged.
- **Held and parked wheelbarrows must share capacity tuning.** Transferring between them must preserve stored object records. Putdown remains continuous: convert the held visual origin into the static prefab's placement-root position using its Visual reference, preserving art alignment rather than applying grid snapping or an extra hardcoded half-tile offset.

## Persistence

- `PlayerCarry` / `PlayerWheelBarrow`: save holding state and stored object records. Restoring contents does not award pickup progress; wheelbarrow restore also updates action state and can trigger holding-state callbacks.
- `PlayerStrength`: saves pickup count; level/capacity/penalties are derived. Seen object IDs are not saved and currently are not cleared by reset.
- In-flight thrown records belong to the scene, not the carry save: `SceneInitializer` includes them in world snapshots, restored as grounded objects with original IDs/state. No tap/charge timer is persisted.
- Target selection and outlines are transient. Clear highlights when targets/player are disabled, destroyed, or scenes change.

## Wiring and quick checks

Player wiring: `Assets/Core/Player/Player.prefab`. Strength tuning: `Assets/Core/Player/StrengthData.asset`; wheelbarrow capacity: shared `WheelBarrowData.asset`. Targeting/placement need the scene Grid; spawning needs the Impermanent container.

Heavy-object prefabs under `Assets/Resources/WorldObjects/` need `WorldObjectOutline` with visible sprites assigned, excluding shadows/effects. Material: `Assets/Shaders/Outline/WorldObjectHighlight.mat`.

**Tools → Combat → Run Carried Throw Checks** covers source tuning/sprite, shared focus, cancellation, state gates, landing identity/once-only restoration, blocked landing retry, save registry and cleanup. Play Mode: quick tap putdown/transfer; hold/release throw; final-item bow suppression; moving/stationary accuracy; hit/dive/menu cancellation; repeated throws without reload; wall/actor/lifespan landings; pickup of landed items; save/leave scene mid-flight; arena retry with no old logs/projectiles.

Check competing targets, full capacity, blocked putdown tiles, damage drops, and loaded wheelbarrow transfers. Save/reload loads and strength; confirm outlines clear on scene changes. Verify load penalties and matching held/parked wheelbarrow capacities in Play Mode.
