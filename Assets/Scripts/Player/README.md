# Player interaction — system map

## Ownership and flow

- `PlayerCursor.cs`: facing-based target selection. Scores nearby colliders by angle/distance, deduplicates rigidbodies, and caches candidates per frame. `FindTarget<T>()` selects the first candidate implementing T; it also sets the collider used by `ResolvePoint`.
- `InteractInput.cs`: queries `FindTarget<IInteractable>()` when Interact is pressed. Checks player state and carrying restrictions, then calls `CursorInteract(ResolvePoint)`.
- `PlayerInteractionHighlight.cs`: presentation-only coordinator on `Assets/Core/Player/Player.prefab`. In `LateUpdate`, performs the **same IInteractable query**, then highlights only active `IWeighty` targets that fit `PlayerCarry.HasEnoughSpace`. Clears on state/target changes, disable, and scene load. Does not select another object when the chosen interactable cannot be highlighted.
- `WorldObjects/WorldObjectOutline.cs`: material swapping for an explicit list of sprite renderers. Captures/restores normal shared materials and renderer property blocks on each highlight cycle; restores on disable. Explicitly binds the sprite texture and `_MainTex_TexelSize` through a property block because automatic SpriteRenderer binding can leave texture dimensions incorrect on runtime material swaps. Uses full texture/atlas dimensions, not sprite-rectangle dimensions. No material instancing or per-object polling.
- `PlayerCarry.cs`: owns carry capacity and pickup/putdown. Pickup immediately enters `PickingUp`, suppressing highlighting before delayed storage/destruction. After a successful manual putdown, `ItemPlaced` reports the stored item record and exact destination cell (after spawning/state updates). Existing pickup/putdown events remain unchanged; `PutDownAttempted` reports placed/no-space outcomes.
- `InteractInput.InteractAttempted` reports accepted/rejected attempts with a reason. `PlayerInteractionHighlight.TargetChanged` reports actual outline selection changes. The [tutorial experiment](../TutorialExperiment/README.md) consumes these events without owning normal gameplay.

`PlayerMovement.StopMovement()` clears cached input/velocity and rigidbody velocity. The experiment uses it at initialization and completion so disabling input alone cannot leave motion behind.

Scene-loading destinations (`PlayerHealth` respawn and `PlayerEnergyManager` sleep) are marked `[RequireSceneInBuild]`; lookup-only scene keys are not. See [scene build validation](../Scene/README.md) for build/profile scope.

## Wiring and invariants

- Loose-heavy-object prefabs in `Assets/Resources/WorldObjects/`: Dry Log, Wet Log, Firewood, Plank, Rock, Kokanee, Rainbow Trout. Each has `WorldObjectOutline` beside `GenericWeightyObject`, with its visible sprite assigned. New heavy prefabs need the same wiring; exclude shadows/effects.
- Shared highlight material: `Assets/Shaders/Outline/WorldObjectHighlight.mat`, using the existing sprite-lit `Outline.shadergraph`. The shader adds a white one-texture-pixel outline; no bird tagging/wipe dependencies or shader changes.
- Targeting always queries `IInteractable` **before** filtering for `IWeighty`. Querying `IWeighty` directly could highlight an object that Interact would not select.
- No independent highlight hysteresis: visual target must agree with gameplay targeting. Change cursor selection for both if stabilization is needed.
- Containers (boxes, mills, wheelbarrows) and non-heavy interactables are not highlighted.
- Highlight state is transient, never saved. Destroyed targets use Unity object null checks.
- [Pickup tooltips](Tooltips/README.md) read `PlayerInteractionHighlight.CurrentTarget`, waiting a configurable duration (default 2s) on the same outlined object. Highlighter execution order -10 resolves selection before the tooltip coordinator's `LateUpdate`. Any successful pickup completes the lesson, even if no hint appeared.

## Verification in Play Mode

- Face a log inside the cursor region: outline appears; face away/move out: normal material returns.
- Compete two heavy objects and a non-heavy interactable: only the selected heavy object outlines; a selected non-heavy object suppresses heavy outlines.
- Fill carry capacity, start pickup, or enter a non-interactable player state: outline clears.
- Disable/destroy the target or player; change scenes: no stale outline/material.
- Check logs, fish, and planks under scene lighting: outline is one pixel, respects sorting, and does not bleed from neighboring atlas sprites or clip at mesh edges. Sprite import/packing may need adjustment if clipping is observed.
