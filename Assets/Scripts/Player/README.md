# Player — system map

Player gameplay and its presentation adapters. Character wiring: `Assets/Core/Player/Player.prefab`; screen-space HUD/menu/Narrator: sibling `Assets/Core/PlayerUI.prefab` ([UI map](../UI/README.md)), spawned and explicitly bound by Bootstrapper. Tuning assets remain in `Assets/Core/Player/`. Scripts are grouped by responsibility, not by input/update mechanism.

## Systems

| Map | Ownership |
| --- | --- |
| [Core](Core/README.md) | Action state/capabilities, scene/spawn state, health and respawn |
| [Movement](Movement/README.md) | Movement input, facing, force/speed requests, crouching |
| [Interaction](Interaction/README.md) | Targeting, Interact, highlighting, carrying, wheelbarrows, strength |
| [Survival](Survival/README.md) | Energy, diet, sleep, temperature, wetness |
| [Inventory](Inventory/README.md) | Item slots/selection and birding/fishing capture records |
| [Presentation](Presentation/README.md) | Animation, sound, dialogue, energy UI, menu input |
| [Tooltips](Tooltips/README.md) | One-time contextual lessons and their persistence |

## Cross-system flow

```text
Input → action-state capabilities → movement / interaction / item use
Movement + carry/wheelbarrow load + strength → PhysicsMovementMotor2D → Rigidbody2D
Cursor → Interact target → gameplay action; same target → highlight → pickup tooltip
Gameplay reactive properties/events → animation / sound / HUD / lessons
Damage → PlayerHealth → drop carried load or lose health → respawn scene/spawn handoff
Weather + heat + game-minute ticks → wetness / temperature → sleep recovery
```

- `PlayerState` tracks what the player is doing and answers what that state allows. `Current` is reactive; capability checks such as `CanMove()` are instance methods. `IsRunning` is driven by permitted movement input, not measured Rigidbody speed.
- [Combat](../Combat/README.md) owns the shared motor, damage contracts, weapons, and projectiles. Player movement supplies intent; it does not overwrite physical velocity.
- Item-use input remains outside this folder (`UseItemInput`); item definitions live in their feature folders. Inventory and world-heavy-object stacks are separate systems. [Fishing](../Fishing/README.md) coordinates hold-to-charge → bobber cast lob → DriftPhase → TickerPhase and heavy fish rewards/lob presentation.
- [Scene](../Scene/README.md) owns transitions and scene-reference build validation. Player scene data provides saved position and pending-spawn handoff, not loading itself.
- [Tutorial experiment](../TutorialExperiment/README.md) observes interaction/lesson events and temporarily overrides normal tutorial persistence.
- Presentation is not yet purely passive: `PlayerAnimatorController` schedules some action-state resets. See its map before changing action duration or disabling animation.

## Persistence and maintenance rules

- Per-player `ISaveable` IDs/payloads belong to their subsystem maps. Inventory instead writes its own `InventoryData.json`; do not assume a player save/reset covers it.
- Preserve persisted IDs, enum values, item resource names, and record formats when reorganizing. Derived movement/strength values and highlight state are not save data.
- Script moves must include their `.meta` files; preserve class names and Unity input/animation callback names. Folder organization does not change namespaces or assemblies.
- Update the owning map when flow, wiring, persistence, or invariants change; keep this page an index rather than duplicating subsystem detail.

## Verification after structural changes

- Let Unity reimport; confirm no compile errors or missing scripts on the player prefab and its children/UI.
- In Play Mode, smoke-test movement/crouch, targeting/pickup/putdown, wheelbarrow transfer, hotbar/item use, menu switching, and tooltips.
- Exercise damage/respawn and sleep/return transitions; save/reload carrying, strength, survival state, and capture logs. Inventory reload is a separate check.
