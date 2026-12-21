# The Way North — authored route map

TWN authors the topology and scene lists; each path can optionally shuffle its order. Content map: [TheWayNorth](../../../docs/TheWayNorth.md).

| Owner | Responsibility |
| --- | --- |
| `TwnConfig` / `TwnBranch` / `TwnRouteSection` | Start, opening, configurable fork branches, shared merge. Each branch binds a stable ID, fork exit ID, path and initial unlock. Each path owns its scene list and `RandomizeOrder` checkbox. |
| `TwnRoutePlan` | Resolve both branches once into concrete locations and onward connections. |
| `TheWayNorth` | Traversal, learned return links, saved run, branch unlocks, detours/warps, and Editor direct-launch spawn fallback. |
| `TwnExit` / `TwnEntrance` / `TwnTransition` / `TwnSpawn` | Scene-local ports and labeled trigger/spawn handoff. Port IDs are GameObject names. |
| `TwnBranchGate` / `Editor/TwnBranchGateEditor` | Explicit branch marker on each fork exit, with an optional blocked-state visual reference. Inspector and selected Scene View label show exit → branch and OPEN/BLOCKED state (initial state in Edit Mode, current run in Play Mode). Manager independently enforces access. `Unlock()` can be wired to a clearing interaction's UnityEvent. |
| `Editor/TwnRouteTools` | Read-only content validation, seeded plan/save checks, Play Mode unlock-all-branches command and disposable Editor launch spawn checks. |

```text
Sawmill → Canyon0 → Canyon1 → Canyon2 → Canyon3 → CanyonFork
                                                    ├─ cave.1 → cave.2 → cave.3 → cave.4 ─────┐
                                                    └─ forest.1 → forest.2 → forest.3 → forest.4 ┤
                                                                                               ↓
                                                                                          LoggersRest
```

## Configuration and invariants

- Configure everything in `Assets/TheWayNorth/TwnConfig.asset`.
- Each path uses **every listed scene exactly once**. `RandomizeOrder` off preserves inspector order; on performs a Fisher–Yates shuffle once per run, without changing the serialized list. Empty lists, empty references and duplicate scenes within a path are invalid. Adding a scene extends the path; it does not add an optional candidate.
- Campaign configuration: Opening = Canyon0–3, randomize off; Cave = Cave1–4 and Forest = Forest1–4, randomize on. Area themes remain authored in scene content; there is no unused biome metadata layer.
- All paths resolve when a run starts and are saved as concrete scene names. Unlocking/revisiting/loading never rerolls. `AlwaysRegenerateRoute` is a development-only fresh-Sawmill override; it is off in the campaign asset.
- Fork bindings are explicit: `Exit Right` → `cave.1`; `Exit Left` → `forest.1`. No random biome picks, depth pools, or left/right child trees.
- IDs (`cave.2`, `forest.2`) identify locations; numbers 0–10 describe route position and are not unique across branches. Both routes share exactly one `loggers-rest` location and world save.
- `Branches` is the single fork's configurable branch list, not an arbitrary route graph. IDs become location prefixes and must remain stable (letters/digits/hyphens, excluding reserved `canyon`); exit IDs must be distinct. Every branch rejoins the shared merge.
- Unlocks are saved separately from the resolved plan. Call `TheWayNorth.UnlockBranch("forest")` or the corresponding `TwnBranchGate.Unlock()` from a clearing event. `IsBranchUnlocked(id)` and `BranchStateChanged` expose state (null event ID = refresh all). Initial unlock flags apply only to fresh runs. Traversal and warps enforce the same access state; each fork exit has a gate component even when initially open, so both connections are visible. Gate state is read-only in the Inspector; change `InitiallyUnlocked` in Route Config for fresh runs or use Unlock in Play Mode.
- Fork gates have no physical blocker colliders. All transition regions are WorldSensors triggers accepting the player's solid Characters body; the manager rejects travel through locked branches. Forest/left starts logically locked, cave/right unlocked. Final blocked-state art/event are not authored yet. Test through **Tools → The Way North → Unlock All Branches (Play Mode)**, or the branch's `InitiallyUnlocked` before a fresh run.
- Labels must match exactly one destination entrance's direct-child `TwnSpawn`. Return exits need all labels exposed by destination entrance transitions. Both fork exits expose A/B return labels; each pair currently shares one position.
- Merge's single entrance returns along the **most recent arrival branch**. It does not provide a cross-branch exit menu. LoggersRest is the endpoint; the copied forward trigger logs end-of-route rather than loading another scene.

## Persistence and transitions

- `ISaveable` ID remains `TheWayNorth`; schema version **3** stores resolved plan, current location ID, learned forward/return links, unlocked branch IDs, and optional detour origin/position. Version-2 runs migrate cave to unlocked and forest from `ForestUnlocked`, without rerolling or changing world-save IDs; obsolete per-location biome metadata is ignored.
- Old tree saves are explicitly rejected, not migrated. Begin at Sawmill to create a new run; other player-component progress is not deleted. A direct launch into a non-start scene without a compatible run cannot start traversal.
- World saves use `<scene>_twn-<location-id>_savedData.json`. Reused Unity scenes get distinct per-location state; both arrivals at LoggersRest reuse one state. `SceneInitializer` resolves this identity before checking `HasSceneSave`: no location save → generate world objects; existing save (including an empty world) → restore, never reroll. Terrain occupancy and decorative ground cover rebuild on either path.
- New runs clear **wilderness only**: opening canyons, fork, cave/forest (all configured branch paths), respecting exclusions. Legacy numbered and `twn-` variants are cleared; unsuffixed saves remain untouched. Start/merge hubs and `InteriorScenes` are persistent, not reset targets.
- Sawmill → Lobby is the explicit region boundary: `LevelChanger` asks `SmoothSceneManager` to save the departing world, call `EndRun` (clear wilderness + reset route/order/links/detour/branch unlocks), then save player/global components with no active TWN payload. It never globally calls `ISaveable.ResetState`; Maron, sawmill repair, inventory and other campaign progress survive. Other transitions do not end the run.
- Sawmill, SawmillInterior and LoggersRest retain world saves across runs. Existing keys are preserved (`twn-sawmill`, `twn-loggers-rest`, interior detour origin suffix); start/merge suffix lookup also works while TWN is inactive, so Lobby → Sawmill restores its world before starting a fresh route.
- Editor-only direct Play launch into a configured route scene overrides the restored player position once, in the first TWN Update after Start: exact `Entrance` port's direct-child Spawn A → any direct-child spawn of any entrance in that scene → `(0,0,0)`. Exit spawns and other additive scenes are excluded. A pending spawn captured at initial scene load (or still pending at application time) suppresses this fallback. Later loads and player builds are unchanged; no route or unlock is created by the fallback. Body position and motor are reset alongside player spawn data.
- Startup waits until player-component restoration has had a chance to run. `RestoreState` restores the location suffix before the persistence manager's subsequent scene load. External loads to unique route scenes (death/sleep/Maron) use `GetSceneSaveSuffix` through `SmoothSceneManager`; repeated-scene destinations need an explicit TWN location target.
- Detours remain depth-one, keyed to the origin location. Return uses the saved position; warp exits can select another location. New warp targets should use `LocationId`; legacy offset/index targets resolve only within a known branch or at an unambiguous route position. Enum values are preserved.
- Changing fork exit bindings requires a fresh run if those exits have already been traversed: learned forward/return links in existing saves retain their original ports.
- Standalone scenes do not create runs or mutate traversal state. Duplicate trigger calls are ignored while loading. Additive scene loads do not consume pending arrivals.

## Verification

- **Tools → The Way North → Validate Authored Route**: read-only scene/build/port/spawn checks plus 100 seeded plan/save round trips. **Run Route Plan Checks** skips scene inspection. Config shape errors also participate in the normal scene-reference build guard.
- **Tools → The Way North → Run Editor Launch Spawn Checks**: isolated, unsaved scenes exercise A/B priority, alternative entrance, origin fallback, exit exclusion and additive-scene isolation. Play directly from a route scene with a saved player position to check the one-shot override; normal transitions must retain their pending spawn.
- **Tools → Scene Connections → Run Connection And Region Reset Checks** verifies reciprocal Lobby/Sawmill wiring, wilderness-only reset scope, isolated route/gate reset and persistent hub keys without touching campaign saves.
- Change objects in wilderness and all special scenes; leave Sawmill → Lobby, quit/reload, return. Wilderness and gate unlocks must reset, route rerolls once, special-scene objects/Maron/repair progress remain. Move the authored Spawn/Transition children into their intended positions before testing traversal.
- Play from Sawmill: strict opening, cave traversal to endpoint, backwards through every entrance, Maron return, detour return/warp, reload mid-branch. Verify scene objects stay changed on revisit.
- Unlock forest, backtrack to fork, traverse forest to the **same** LoggersRest state; reverse follows the last arrival branch. Save/reload unlock and verify selections do not change.
- Content renames preserve GUIDs: old Canyon4 → Cave2; old Proto1 → Canyon4. Cave3/4, Forest1–4 and LoggersRest are exact Proto1-content placeholders, not finished biome art.

Related: [scene loading/build validation](../Scene/README.md), [world persistence](../Base%20Systems/README.md).
