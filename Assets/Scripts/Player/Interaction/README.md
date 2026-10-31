# Player interaction — system map

[Player overview](../README.md). Target selection, interaction feedback, heavy-object storage, and carrying progression.

## Ownership and flow

- `PlayerCursor`: facing-based selection. Scores nearby colliders by angle/distance, deduplicates rigidbodies, and caches candidates per frame. `FindTarget<T>()` selects the first candidate implementing T and sets the collider used by `ResolvePoint`. Also owns nearby unoccupied putdown-tile queries.
- `InteractInput`: on Interact, queries `FindTarget<IInteractable>()`, checks state/carrying restrictions, and calls `CursorInteract(ResolvePoint)`. Its `InteractAttempted` event reports accepted/rejected attempts with a reason.
- `PlayerInteractionHighlight`: presentation-only coordinator. In LateUpdate performs the same IInteractable query, then highlights only active `IWeighty` targets that fit `PlayerCarry.HasEnoughSpace`. Clears on state/target changes, disable, and scene load. Does not choose a different target if the selected interactable cannot be highlighted. `TargetChanged` reports actual outline selection changes.
- `WorldObjects/WorldObjectOutline`: owns explicit sprite-renderer material swapping. Captures/restores normal shared materials and property blocks per highlight cycle; restores on disable. Explicitly binds sprite texture and `_MainTex_TexelSize` using full texture/atlas dimensions, not sprite rectangles. No material instancing or per-object polling.
- `PlayerCarry`: owns hand-carry stack and pickup/putdown. Pickup immediately enters PickingUp (suppressing highlight), then pushes the stored object after a short delay and registers strength progress. Manual putdown spawns/restores the record in a free cell and updates state before emitting events.
- `ItemPickedUp`/`ItemPutDown` retain their existing semantics. `ItemPlaced` reports the stored record and exact cell after successful manual placement; `PutDownAttempted` reports placed/no-space outcomes. Damage drops use separate methods and do not emit manual placement events.
- `PlayerWheelBarrow`: owns held stack and holding state; transfers records between held and parked stacks. Putting down clears holding state, spawns/orients a parked barrow, transfers contents, and returns to Default.
- `PlayerStrength`: counts pickups once per nonempty persistent object ID in its runtime seen-ID set, derives level, updates hand-carry capacity, and exposes the movement penalty scale. `StrengthData` owns level thresholds/capacity/messages and the zero-based level→penalty curve (`1` = full penalty, `0` = none).
- [Tutorial experiment](../../TutorialExperiment/README.md) observes interaction/placement events without owning normal gameplay.

## Wiring and invariants

- Player-side components and references: `Assets/Core/Player/Player.prefab`. Targeting requires facing, physics masks, and a scene Grid; carry placement also requires the Player-tagged input object and Impermanent container.
- Heavy-object prefabs in `Assets/Resources/WorldObjects/` (Dry Log, Wet Log, Firewood, Plank, Rock, Kokanee, Rainbow Trout) have `WorldObjectOutline` beside `GenericWeightyObject`, with visible sprites assigned. New heavy prefabs need the same wiring; exclude shadows/effects.
- Highlight material: `Assets/Shaders/Outline/WorldObjectHighlight.mat`, using the existing sprite-lit `Outline.shadergraph`. White one-texture-pixel outline; no bird tagging/wipe dependencies.
- Always query IInteractable before filtering IWeighty. Querying IWeighty directly could outline something Interact would not select. No independent highlight hysteresis; stabilize cursor selection for both if needed.
- Containers (boxes, mills, wheelbarrows) and non-heavy interactables are not highlighted. Destroyed targets use Unity object null checks.
- [Pickup tooltips](../Tooltips/README.md) read `CurrentTarget`, not a separate query. Highlighter execution order -10 resolves this frame's target before tooltip LateUpdate; default hint delay is 2s. Any successful pickup completes the lesson, even without a hint.
- Held wheelbarrow stack capacity initializes in Awake from the same `WheelBarrowData.asset` as the parked barrow (currently 20 weight units); its stack config is explicitly wired on the player prefab.
- Progression/curve tuning: `Assets/Core/Player/StrengthData.asset`. [Movement](../Movement/README.md) owns application of the load/strength formula; strength deliberately improves both load fraction and penalty scale.
- Pickup action completion is currently scheduled by `PlayerAnimatorController`; storage delay and animation duration are separate. See [Presentation](../Presentation/README.md) before adjusting timing.

## Persistence

- `PlayerCarry` and `PlayerWheelBarrow` save holding state and `StoredWeightyObjectSaveData` records via `StackContentsSaveData`; restore reconstructs stacks without normal pickup progression. Reset clears stack/holding state; wheelbarrow restore/reset also drives action state. Holding-state changes can invoke parked-barrow side effects; restore suppresses lift sound, not all callbacks.
- `PlayerStrength` saves only `TotalPickupCount`. Restore/reset refresh derived level and capacity once its stack reference is initialized; Start completes initialization before physics ticks. Seen object IDs are not persisted, and reset currently does not clear that runtime set.
- Target, highlight, query cache, and movement modifiers are transient.

## Verification

- Face a log in range: outline appears; turn/move away: normal material returns. Competing heavy objects and a non-heavy interactable must agree with Interact selection.
- Fill capacity, begin pickup, or enter a restricted state: highlight clears. Disable/destroy target/player and change scenes: no stale outline/material.
- Under scene lighting, logs/fish/planks retain a one-pixel outline with correct sorting, no atlas bleed, and no mesh-edge clipping; sprite import/packing may need adjustment if clipping occurs.
- Put down with/without space; confirm records/cell events reflect successful manual placements only. Test hit-driven drops separately.
- Transfer a loaded wheelbarrow both ways; save/restore hand and wheelbarrow contents/holding state. Level up and restore strength; check capacity immediately and movement via **Tools → Combat → Check Physics Movement**.
