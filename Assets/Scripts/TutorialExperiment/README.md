# Tutorial experiment — system map

Single-scene experiment in `Assets/Scenes/TutorialTest.unity`. Results are screen-only: no JSON export, file writes, or retained event timeline.

## Ownership and wiring

Both custom experiment components are on **Place** (`1484903326`):

- `TutorialExperiment`: run lifecycle, grid-cell goal, in-memory analytics, and gameplay lock at completion. References the scene's original Dry Log transform and has a configurable player start position (currently -17.5, 5.5). Default execution order **-1000** registers persistence isolation before the bootstrapper creates its save/load manager.
- `TutorialExperimentResults`: creates an opaque black screen-space overlay with white, auto-sized TMP analytics text after success. The native Canvas is a runtime scene-root object named `Place — Experiment Results` (avoids inheriting world transforms); the custom script remains on Place and owns cleanup.

Place's existing trigger is visual/nonblocking setup only. Collider overlap does not determine success.

## Lifecycle and persistence

1. `Awake`: start wall-clock timing; register the scene as transient with `SceneSaveLoadManager`; discard pending cross-scene spawn. No normal scene or player-component save reads/writes (including editor tooltip reset writes) occur while this scene is active.
2. `Start`: after bootstrap-created player Awake/OnEnable, capture pre-run tooltip/carry state and enabled/input state. Move to the configured start, clear carry, reset player state and all tooltip lessons, give the original log a persistent ID if needed, and subscribe to gameplay/tooltip events.
3. Track the displayed statistics in memory. The experiment does not change tooltip trigger conditions.
4. `PlayerCarry.ItemPlaced`: count placement; complete only if the persistent ID matches the assigned log **and** the exact destination cell equals `Grid.WorldToCell(Place.position)`. Pickup destroys the log and putdown recreates it; do not compare Unity object references. Other placements do not complete the goal; there is no incorrect-placement metric.
5. Completion is one-shot: stop the task timer; deactivate PlayerInput; abort weapon charge; enter Celebrating; disable movement/highlighting/tooltips and zero rigidbody motion. Display results. Global timeScale is not changed.
6. Quit/unload/disable before success discards the run without exporting results. Unsubscribe and restore pre-run tooltip/carry state and player control flags on exit; unregister transient scene on destruction. Normal save files are not deleted. This scene is intended to be loaded singly, not as an additive experiment alongside gameplay.

Disabling/re-enabling Place is not a restart command; reload TutorialTest for a new run.

## Displayed observations

- Task elapsed time begins at experiment Awake, before player readiness.
- First move: elapsed time at the first actual input-driven displacement after spawning. A key press against a wall does not count; paused ticks update the baseline without recording movement.
- First pickup/putdown and pickup/putdown counts.
- Interaction attempts/failures and no-space putdown failures.
- Movement and pickup tooltips: a single status line and first-shown timestamp. Putdown hint status/timing is omitted from results. Pickup uses `SHOWN` or `NOT-SHOWN`. Movement uses `NOT-SHOWN`, `SHOWN-ARROWS`, or `SHOWN-INACTIVITY`, based on its first appearance. If both movement trigger conditions occur simultaneously, arrows take display priority. No trigger detail lines, exposure counts/durations, or lesson-seen timestamps are collected or displayed.
- No settings line, footer, run ID, or save path.

Not collected: active/inactive timers, travel distance, first log outline, pickup-before-hint flag, outline-to-pickup duration, pickup-to-goal duration, or incorrect placements. Movement's lesson still internally counts distance to determine completion, independently of experiment analytics and hint visibility.

Completion is not proof of learning: the putdown lesson can complete by timeout, and the outline itself provides pickup assistance.

## Verification

- Move the required distance before any hint: movement marked seen, movement hint exposure false.
- Press arrow early / remain stationary: movement status `SHOWN-ARROWS` / `SHOWN-INACTIVITY`. Both conditions on one frame display `SHOWN-ARROWS`; no appearance displays `NOT-SHOWN`.
- Pick up before the configured outline delay: pickup status `NOT-SHOWN`. Wait for the delay: status `SHOWN` with first-shown time.
- Walk over Place carrying the log: no success. Put down elsewhere: continue playing. Place the original log on Place: one completion, black screen and disabled controls.
- First move is recorded on actual movement, not initial spawning or input without displacement. Paused movement cannot set first move or complete a lesson; task wall time continues through pauses/focus loss.
- Repeat scene: clean hints and log position. Leave early: no exported result. Existing normal scene/player-component saves stay unchanged.
- Check readability at the intended display resolution; no settings, trigger/exposure/visible detail, or lesson-seen lines.
