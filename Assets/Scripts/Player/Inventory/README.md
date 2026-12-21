# Player inventory and capture records — system map

[← Player overview](../README.md)

Two separate responsibilities: item slots (e.g. selecting an axe or bow) and capture history (which birds/fish were caught and when). Heavy objects carried by hand or wheelbarrow belong to [Interaction](../Interaction/README.md), not this inventory.

## Ownership

| Component | Owns |
| --- | --- |
| `Inventory` | Shared inventory asset: ten item slots, stack quantities, selected slot, and optional per-stack data (e.g. weapon ammo). |
| `HUDInputManager` | Selects hotbar slots from number keys or left/right input. |
| `PlayerCaptureLogs` | The player's separate birding/fishing logs and their save/restore. |
| `CaptureLog` | Timestamped capture entries and counts (e.g. first capture, total catches, seasonal history). |

Item definitions derive from `Inventory.Item`; their behavior lives in feature scripts, not the inventory itself.

## Connections

```text
Hotbar input / UI → Inventory selection → item use + weapon binding + animation
Item gains / consumption → Inventory contents → slot UI + weapon binding

Bird/fish capture → PlayerCaptureLogs → CaptureLog → journal
```

- `UseItemInput` (in `Base Systems/`) uses the selected item.
- [Weapons](../../Combat/Weapons/README.md): binds the selected bow and its per-stack ammo/reload data.
- [Presentation](../Presentation/README.md): chooses item-dependent animations.
- `ItemSlot` / `Journal` (in `UI/`): display inventory slots and capture history respectively, in the separate `Assets/Core/PlayerUI.prefab`. Slots retain their shared Inventory asset; `PlayerUI.Bind` explicitly supplies Journal's player capture logs.

## Non-obvious rules

- **Share the same Inventory asset.** Hotbar input, item use, weapon binding, animation, and slot UI must agree on which inventory they read.
- **Selection and contents change separately.** `ActiveItemSlot` reports selection; `SlotUpdated` reports contents. Replacing an item in the selected slot must also refresh consumers such as weapon binding.
- **Item names are save keys.** Definitions resolve under `Resources/Items/{asset name}`. Renaming an asset can break saved-item lookup; its display label is separate.
- **Fishing catches are heavy objects, not item-slot rewards.** [Fishing](../../Fishing/README.md) pushes an identified fish directly into hands and still writes the species label to `FishingLog` once. Legacy inventory fish assets remain; existing inventory entries are not converted.
- **Firewood is heavy-object-only.** No inventory item asset or conversion path exists. Old inventory firewood entries follow the existing missing-item behavior: log an error and skip the entry. [Firewood flow/checks](../../WorldObjects/README.md#heavy-firewood).
- Item icon/stack capacity getters preserve authored data through serialized backing fields. Linked bow variants inherit those values from their original; `FlipInventorySprite` is presentation-only. `ItemSlot` horizontally flips both the icon and drag ghost, resetting orientation when contents change.
- **Starting items are added on every inventory enable**, even after loading saved contents; re-enabling can grant them again.

## Persistence

- Inventory writes `Application.persistentDataPath/InventoryData.json`, independently of player save slots. It loads that file only when `_newInventoryOnLoad` is false; otherwise starts fresh.
- Adds, ordinary removals, and swaps save immediately. `TryRemoveActiveItem` currently changes contents without saving. Selected slot is not saved.
- `BeginTemporaryLoadout(params items)` replaces slots/selection in memory and returns an idempotent restoration action. Only one scope may be active; restore it on scene cleanup. Saves are suppressed during this scope and in transient scenes. Zero to ten non-null items fill consecutive slots with fresh instance data; slot zero is selected. Passing no items creates an empty temporary inventory. TargetRange currently uses this empty loadout for throwing practice, without touching campaign inventory files; six-bow loadouts remain supported.
- Capture records use normal player persistence under `PlayerLogs`. Their `ResetState()` is currently a no-op; do not assume player reset clears capture history.

Check slot selection against item use/equipped weapon, save/reload per-stack data, and journal history after capture-log restore. Inventory-file persistence and player-log persistence need separate checks.
