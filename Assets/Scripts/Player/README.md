# Player interaction — system map

## Ownership and flow

- `PlayerCursor.cs`: facing-based target selection. Scores nearby colliders by angle/distance, deduplicates rigidbodies, and caches candidates per frame. `FindTarget<T>()` selects the first candidate implementing T; it also sets the collider used by `ResolvePoint`.
- `InteractInput.cs`: queries `FindTarget<IInteractable>()` when Interact is pressed. Checks player state and carrying restrictions, then calls `CursorInteract(ResolvePoint)`.
- `PlayerInteractionHighlight.cs`: presentation-only coordinator on `Assets/Core/Player/Player.prefab`. In `LateUpdate`, performs the **same IInteractable query**, then highlights only active `IWeighty` targets that fit `PlayerCarry.HasEnoughSpace`. Clears on state/target changes, disable, and scene load. Does not select another object when the chosen interactable cannot be highlighted.
- `WorldObjects/WorldObjectOutline.cs`: material swapping for an explicit list of sprite renderers. Captures/restores normal shared materials and renderer property blocks on each highlight cycle; restores on disable. Explicitly binds the sprite texture and `_MainTex_TexelSize` through a property block because automatic SpriteRenderer binding can leave texture dimensions incorrect on runtime material swaps. Uses full texture/atlas dimensions, not sprite-rectangle dimensions. No material instancing or per-object polling.
- `PlayerCarry.cs`: owns carry capacity and pickup/putdown. Pickup immediately enters `PickingUp`, suppressing highlighting before delayed storage/destruction. After a successful manual putdown, `ItemPlaced` reports the stored item record and exact destination cell (after spawning/state updates). Existing pickup/putdown events remain unchanged; `PutDownAttempted` reports placed/no-space outcomes.
- `InteractInput.InteractAttempted` reports accepted/rejected attempts with a reason. `PlayerInteractionHighlight.TargetChanged` reports actual outline selection changes. The [tutorial experiment](../TutorialExperiment/README.md) consumes these events without owning normal gameplay.

`PlayerMovement` turns input/state/carrying/wheelbarrow settings into desired velocity for `PhysicsMovementMotor2D`; it does not write Rigidbody velocity each tick. Restricted states request bounded braking, leaving actors pushable. `PlayerMovementData` owns base speeds, driving/braking force limits, and separate full-load speed/force multipliers for carrying and wheelbarrows. Force limits are authored in Newtons; the movement data asset uses their current field names. Desired velocity is normalized input times the current speed. The obsolete wind speed multiplier and `CardinalVector` have been removed; wind only affects environmental visuals/particles/audio, not player movement.

Load is `WeightyObjectStack.CurrentWeight / Capacity`, not object count. Movement multiplier = `1 - load * (1 - fullLoadMultiplier) * strengthPenaltyScale`. Positive full-load endpoints guarantee positive desired speed/driving force without clamps; assertions validate capacity/load/configuration. Braking is independent of carrying/strength. Actual physical velocity can still reach zero against obstacles.

`StrengthData` owns the zero-based strength-level → carrying-penalty `AnimationCurve` (`1` = full penalty, `0` = none); `PlayerStrength` exposes the current level/scale and applies carry capacity. Empty loads always retain base speed/force. Strength intentionally benefits movement twice: more capacity makes the same weight a smaller load fraction, while the curve additionally reduces penalties. Current curve goes from 1 at level 0 to 0.5 at level 5. Movement tuning lives in `Assets/Core/Player/PlayerMovementData.asset`; progression/curve tuning in `Assets/Core/Player/StrengthData.asset`.

Strength saves still contain only pickup count. Restore/reset refresh derived level and, once the carry stack is initialized, capacity; movement modifiers are derived, not persisted. Initialization completes before the first movement physics tick.

`PlayerWheelBarrow` initializes its held stack capacity in Awake from the same `WheelBarrowData.asset` used by the parked wheelbarrow (currently 20 weight units). Its stack config is now explicitly wired on the player prefab.

`PlayerMovement.StopMovement()` clears input and calls the motor's explicit `HardStop`, clearing pending intent and body velocity. The experiment uses it at initialization and completion so disabling input alone cannot leave motion behind. Disabling the movement component otherwise clears input and lets the motor brake naturally. Shared physics ownership and verification: [Combat](../Combat/README.md#actor-movement-and-physics).

`PlayerHealth` rejects damage while disabled, dead, or invulnerable. It claims invulnerability before drop/health notifications. Disable stops its coroutines, clears temporary invulnerability, and restores interrupted flash colors; enable resets death state and initializes health through the existing respawn/max-health path. See [damage](../Combat/Damage/README.md) for contact-hit rules and verification.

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

- Empty-handed movement is identical at every strength level. The same carried weight gets easier at higher levels; a full stack retains positive desired speed and driving force. Check carrying and a full wheelbarrow separately.
- Current full-load defaults before strength: carrying 70% speed/60% force; wheelbarrow 80% speed/70% force. At the highest strength level these become 85%/80% and 90%/85%, respectively. Verify save/restore and level-ups apply immediately.
- **Tools → Combat → Check Physics Movement** also checks load interpolation, positive outputs at every valid carry weight/strength level, unchanged empty-load movement, and matching held/parked wheelbarrow capacity tuning.

- Face a log inside the cursor region: outline appears; face away/move out: normal material returns.
- Compete two heavy objects and a non-heavy interactable: only the selected heavy object outlines; a selected non-heavy object suppresses heavy outlines.
- Fill carry capacity, start pickup, or enter a non-interactable player state: outline clears.
- Disable/destroy the target or player; change scenes: no stale outline/material.
- Check logs, fish, and planks under scene lighting: outline is one pixel, respects sorting, and does not bleed from neighboring atlas sprites or clip at mesh edges. Sprite import/packing may need adjustment if clipping is observed.
