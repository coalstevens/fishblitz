# Player inventory and capture records — system map

[Player overview](../README.md). Item slots and collection records; these are separate from [heavy-object carrying](../Interaction/README.md).

## Ownership and flow

- `Inventory`: shared ScriptableObject containing ten slots, stack quantities, optional per-item instance data, reactive `ActiveItemSlot`, and `SlotUpdated` events. Adds merge stacks then fill empty slots; removes consume smallest stacks first. Failed capacity/quantity checks leave normal add/remove operations unchanged. `AddItemOrDrop` spawns world items if the full addition cannot fit.
- `HUDInputManager`: maps numbered selection to zero-based slots and wraps left/right hotbar movement. Updates the inventory asset; it does not own item state or use actions.
- Item definitions derive from `Inventory.Item`; items that implement `IInstancedItem<T>` create per-stack instance data. Definitions remain in feature folders and `Assets/Resources/Items/`.
- Inventory selection feeds item-use adapters, [weapon binding](../../Combat/Weapons/README.md), and player animation. Keep those consumers wired to the same Inventory asset.
- `CaptureLog`: timestamped entries and queries for totals, unique names, counts, and seasonal/week tables, using `GameClock` when adding records.
- `PlayerCaptureLogs`: owns separate birding/fishing logs and implements their player-save capture/restore. Capture records are not inventory stacks.

## Wiring and identity

- Assign the shared Inventory asset to HUD input, interaction, animation, weapon binder, and relevant UI. Slots are indices 0–9; item callbacks/selection operate on that convention.
- Items resolve by asset name under `Resources/Items/{name}`. Names/resource paths are persistence keys, not cosmetic labels; renaming requires migration consideration.
- Per-instance data is serialized as JSON and reconstructed using the definition's instance-data type. Preserve serialized fields/type contracts.

## Persistence and current caveats

- Inventory is **not `ISaveable`**. It writes `Application.persistentDataPath/InventoryData.json`, independently of player save slots/reset.
- OnEnable loads that file only when `_newInventoryOnLoad` is false; otherwise starts empty. Starting stacks are added afterward in either case, so re-enabling/loading can add them again.
- Add, ordinary remove, and swap paths save immediately. `TryRemoveActiveItem` currently emits `SlotUpdated` without writing the file. Active slot selection is not persisted. These asymmetries are existing behavior, not corrected by this organization pass.
- `PlayerLogs` saves birding/fishing entry lists through normal player persistence. Restore replaces those lists; `ResetState()` is currently a no-op.

## Verification

- Fill/merge/split stacks, reject an oversized addition without partial changes, remove across stacks, swap occupied/empty slots, and exercise overflow drops.
- Select slots 1–10 and wrap in both directions; animation, item use, and equipped weapon must agree with the selected slot.
- Reload inventory with `_newInventoryOnLoad` both true and false; distinguish auto-save operations from the active-item removal caveat. Test instance-data round trips.
- Record bird/fish captures and verify timestamps/count tables after player save/restore. Do not assume player reset clears capture logs or the separate inventory file.
