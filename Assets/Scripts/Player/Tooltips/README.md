# Player tooltips — system map

One-time contextual hints for movement, pickup, and putdown. [Player overview](../README.md); gameplay ownership: [movement](../Movement/README.md) and [interaction/carrying](../Interaction/README.md).

## Ownership and flow

- `PlayerTooltips.cs`: coordinator. In `LateUpdate`, ticks enabled lessons, then asks every registered lesson to update its visibility. Owns save/load/reset.
- `TooltipLesson.cs`: shared completion and visibility state, tooltip root and offset, show/hide and positioning hooks. Each hint independently shows when enabled, incomplete, and requesting visibility. Emits `VisibilityChanged` only on actual view-active transitions and `CompletionChanged` when seen state changes; completion and exposure are distinct.
- Each concrete lesson owns its conditions, timers, and progress.
- Wiring lives on the **Tooltips** object in `Assets/Core/Player/Player.prefab`. The `_lessons` array registers lessons.

## Lesson rules

| Lesson | Requests visibility | Completes |
| --- | --- | --- |
| `MovementTooltipLesson` | Player can move, after inactivity or arrow-key input | Cumulative distance travelled with movement input reaches the requirement, whether or not the hint appeared |
| `PickupTooltipLesson` | The same heavy object remains outlined for `_highlightDuration` seconds (default 2s) | Any `PlayerCarry.ItemPickedUp`, even before the hint appears |
| `PutdownTooltipLesson` | Player is carrying something and a short delay elapses, including after loading a save | Putdown/no longer carrying, or visible duration expires |

Pickup reads `PlayerInteractionHighlight.CurrentTarget`; it does not perform a separate proximity query. The highlighter runs before the tooltip coordinator in `LateUpdate` (execution order -10), so the hint follows this frame's outlined Interact target. Changing/losing the target resets the delay; paused time does not advance it. Only pickup repositions its root, following the object's top bounds; other roots keep authored transforms. Pickup completion listens independently of hint visibility, so picking up before the delay expires still marks the lesson seen.

Movement distance starts accumulating immediately with input-driven movement, not at first hint exposure, and is not reset when a hint is requested. Paused ticks update position baselines but cannot contribute distance. `RequestTrigger` records arrow key, inactivity, or both if simultaneous; `ShowReason` exposes this to analytics. Read-only tuning properties expose the run's settings.

[The scene-local tutorial experiment](../../TutorialExperiment/README.md) subscribes to exposure/completion events. It resets lesson state for its own run, bypasses normal persistence, and restores pre-run completion state on exit.

## Wiring and persistence

- Saveable ID is `PlayerTooltips`. Save capture collects completed lesson IDs into `Seen`; timers/partial movement are not saved.
- `TooltipId` values are persisted. Never renumber existing IDs.
- Lessons live on the player's Tooltips child and read gameplay state from parent components (`PlayerCarry`, `PlayerInteractionHighlight`, `PlayerMovement`).
- Pickup's `_highlightDuration` is configured on the `PickupTooltipLesson` component, default 2 seconds. Completion persists through the existing `Seen` list; target/delay progress is transient.

## Where to change things

- Conditions/timing: concrete lesson; tune serialized values on the prefab.
- View behavior: `TooltipLesson`; assign root/offset on each lesson.
- Registration: coordinator's prefab array. New lessons need a stable ID, component, view, and array entry.
- Save/reset/ticking: `PlayerTooltips`.
- Debug reset: `Editor/PlayerTooltipsEditor.cs` exposes a Play Mode reset button. Coordinator's editor-only reset-on-play toggle also clears its saved component data.
