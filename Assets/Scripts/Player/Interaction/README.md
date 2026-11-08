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

- **Highlight must agree with Interact.** Select `IInteractable` first, then check whether it is a pickup-capable heavy object. Never select a different object just to show an outline.
- **Not every interactable outlines.** Containers and wheelbarrows do not; heavy targets also need available carry capacity and an allowed player state.
- **Pickup storage and action completion are separate.** Carry stores the object after a delay; animation schedules the return to Idle.
- **Item use requires free hands.** `UseItemInput` puts down/transfers carried objects (or puts down the wheelbarrow) instead of using an inventory item. Every carried object must be put down first. The bow also cancels any active charge if hands become occupied; the last putdown press cannot start a charge—release and press again. See [weapons](../../Combat/Weapons/README.md).
- **Manual placement is not a damage drop.** `ItemPlaced` reports a successful manual putdown's record and destination cell; hit-driven drops do not emit it. A blocked putdown leaves the object carried.
- **Stack notifications observe updated weight.** `WeightyObjectStack.StoredObjects.OnChange` reports push/pop/clear; `ReactiveCapacity` reports capacity changes. `Clear` resets weight before notifying. Movement observes these plus strength's read-only `ReactiveCarryingPenaltyScale`, not item-count polling.
- **Strength improves both capacity and movement penalties.** Pickup credit is deduplicated by persistent object ID within the runtime seen-ID set, not awarded on every repeated pickup.
- **Held and parked wheelbarrows must share capacity tuning.** Transferring between them must preserve stored object records.

## Persistence

- `PlayerCarry` / `PlayerWheelBarrow`: save holding state and stored object records. Restoring contents does not award pickup progress; wheelbarrow restore also updates action state and can trigger holding-state callbacks.
- `PlayerStrength`: saves pickup count; level/capacity/penalties are derived. Seen object IDs are not saved and currently are not cleared by reset.
- Target selection and outlines are transient. Clear highlights when targets/player are disabled, destroyed, or scenes change.

## Wiring and quick checks

Player wiring: `Assets/Core/Player/Player.prefab`. Strength tuning: `Assets/Core/Player/StrengthData.asset`; wheelbarrow capacity: shared `WheelBarrowData.asset`. Targeting/placement need the scene Grid; spawning needs the Impermanent container.

Heavy-object prefabs under `Assets/Resources/WorldObjects/` need `WorldObjectOutline` with visible sprites assigned, excluding shadows/effects. Material: `Assets/Shaders/Outline/WorldObjectHighlight.mat`.

Check competing targets, full capacity, blocked putdown tiles, damage drops, and loaded wheelbarrow transfers. Save/reload loads and strength; confirm outlines clear on scene changes. Verify load penalties and matching held/parked wheelbarrow capacities in Play Mode.
