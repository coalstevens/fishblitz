# Scene references and build validation — system map

## Runtime ownership

- `SceneReference`: serialized scene name/GUID pair. Runtime loading uses the name; GUIDs support editor rename synchronization and exact-path validation.
- `LevelChanger`: destination scene/spawn ID and optional **End TWN Run On Exit** boundary effect. `SceneTransition` children own walk-through/interact activation; `SceneSpawn` children label local arrivals with stable scene-unique IDs. `Core/SceneConnection.prefab` is the reusable authoring layout. LevelChanger no longer owns activation callbacks or coordinate spawns: every connection requires a destination spawn ID and a child SceneTransition.
- `SceneArrival`: stages a named arrival, resolves only in the intended non-additive scene, then reapplies position/body/motor under the fade after Start/player restoration. Missing/duplicate markers log errors, never choose an arbitrary match.
- `SceneInitializer` restores TWN identity before checking the resolved scene/location save. It restores optional per-scene RiverBank state before rebuilding terrain occupancy, then either generates initial world objects or restores saved records and replays elapsed minutes (racks before fires)—never both. Remaining global state restores next; derived ground cover rebuilds last. Transient scenes generate without campaign persistence. Completion messages wait for Narrator after the return fade. No unloaded scene simulation or retained record cache. [Persistence/catch-up](../Base%20Systems/README.md#scene-time-catch-up).
- `SmoothSceneManager` / `SceneTransitionOverlay`: validate destination availability and serialize loading through one global guard. Save source world → optional boundary hook → save player/global components → assign target suffix → fade/load → complete named arrival → fade in. String overloads are not statically validated; serialized destinations must opt into validation.
- `RequireSceneInBuildAttribute`: mark a `SceneReference` field, list, or containing field when its values are **loading destinations**. Unannotated references identify scenes as lookup/configuration data and need not be enabled in every build.

### Annotated destinations

- `LevelChanger._toScene`, `IntroManager._toScene`, `Maron._warpScene`.
- `PlayerHealth._respawnScene`, `PlayerEnergyManager._sleepScene`.
- `TwnDetour._detourScene`, `TwnRouteSection.Scenes`, and `TwnConfig.StartScene` / `ForkScene` / `MergeScene` (authored route destinations).

Rain, narrator, drying, camera, fish, and spawn-table scene keys remain lookup-only. TWN `InteriorScenes` and `ExcludedFromTwnClear` enumerate persistence data; actual detour destinations are checked on `TwnDetour`. TWN config shape errors (empty required scenes, empty/duplicate path scenes, ambiguous fork bindings) also block scoped builds. [TWN](../TheWayNorth/README.md) owns authored topology and location identity; `SmoothSceneManager` asks it for a unique location's save suffix on external campaign loads with no explicit suffix.

## Ordinary scene connections

```text
Sawmill / To Lobby (Ends TWN Run)        Lobby / To Sawmill
  Spawn [from-lobby]                      Spawn [from-sawmill]
  Transition [walk-through collider]      Transition [walk-through collider]
```

- LevelChanger's **Trigger: Interact / Walkthrough** dropdown edits its single child SceneTransition directly; multiple transitions are configured individually. No `OnInteract` compatibility field remains. Both modes use non-blocking WorldSensors trigger colliders. Walkthrough accepts only the player's solid Characters body; Interact still requires the cursor command, never auto-travels on overlap. Collider layers/geometry stay on the Transition, so player-cursor lookup finds the activation component on the collider object.
- Root LevelChanger targets the **other scene's** spawn ID; its own Spawn is for return arrivals. Move roots/children freely; keep spawns outside walk-through sensors, allowing room for the player's body. Non-blocking Interact regions may contain arrivals because they require an explicit command. Gizmos distinguish orange transitions from cyan spawns; root labels and Inspector describe destination and reset effect.
- Lobby's shed entrance targets `AbandonedShed / from-lobby`; the shed exit targets `Lobby / from-abandoned-shed`. Named arrivals sit inside the shed and outside the Lobby entrance, clear of the transition colliders. Lobby's marker is a child of Abandoned Shed; the interior marker is under Room beside the existing exit trigger. Activation now belongs to child SceneTransitions; existing repair scripts, sound references and collider geometry are preserved; interaction colliders no longer physically block movement. Outside's older shed entrance shares the interior `from-lobby` doorway arrival; the shed exit still leads to Lobby.
- Outside ↔ WaterfallCave now targets `from-outside` (cave) / `from-waterfall-cave` (Outside), replacing coordinate destinations. Outside's arrival is farther south of the cave mouth to avoid immediate re-entry; both markers live beside their connections under World/Room.
- `Assets/Archive/Level Change Trigger Zone.prefab` remains referenced by AbandonedShed/Outside/WaterfallCave, but is migrated: its original LevelChanger/collider IDs remain stable while the collider now belongs to its child Transition. Scene prefab overrides still address the same collider.
- Only Sawmill → Lobby ends TWN. Normal backtracking, Maron, death/sleep and detours do not. Special-scene world saves and campaign components are retained; see [TWN](../TheWayNorth/README.md).
- Lobby is enabled in global and School scene lists. School also includes Lobby's existing shed/outside/cave destinations; standalone TrainingGrounds remains unchanged.
- **Tools → Scene Connections → Run Connection And Region Reset Checks** inspects Sawmill/Lobby, Lobby/shed and Outside/cave reciprocal wiring, named arrivals, transition ownership, collider/spawn separation, active build inclusion, wilderness-only clear scope and an isolated restore/reset fixture. It does not touch campaign save files. Actual fade/arrival timing and exit/reload/reentry need Play Mode testing.

## Build flow

1. `SceneReferenceBuildGuard` is a `BuildPlayerProcessor`. `PrepareForBuild` receives the **actual** `BuildPlayerContext.BuildPlayerOptions.scenes`, respecting active-profile overrides and scripted builds. It does not use a global list of scene names.
2. `SceneReferenceEditorUtility.ValidateBuild` starts from those scenes, preloaded assets, and every asset under `Assets/**/Resources/`. Resources are conservatively included because Unity packages them even without serialized dependencies. Recursive `AssetDatabase.GetDependencies` discovers referenced prefabs/configs. The optional `additionalRoots` argument supports custom dynamic loading outside Resources.
3. Scan ScriptableObjects/sub-assets, prefab components (including inactive children), and components in the actual build scenes. Merely referencing a `SceneAsset` does not include that scene's contents in the scan unless it is in the build list.
4. Resolve scene GUID/name. A nonempty annotated loading destination blocks the build if unresolved, if its runtime name is stale, or if its resolved **asset path** is absent from the actual build list. Empty references remain optional. Lookup-only unresolved/stale references produce warnings, not build failures. References outside the scoped content do not participate.
5. Build validation is read-only: it does not synchronize, save scenes, or save assets. Scenes opened internally for inspection are closed; the previously active scene is restored.

This is conservative content validation, not runtime reachability analysis. A shared player prefab's configured respawn/sleep destinations still count even if a small test scene rarely exercises them. All Resources are similarly conservative; remote Addressables/asset bundles require their own validation or explicit roots.

### Explicit standalone scenes

- Bootstrapper's **Standalone Scene** flag blocks `SmoothSceneManager` transitions at runtime, before save/suffix/overlay work. Pending spawn requests from blocked transitions are cleared. Player death/sleep have local fallback behavior; scene-owned death overrides retain priority.
- Only when the actual build list has **one scene**, containing exactly one active/enabled Bootstrapper with this flag, validation permits resolved, correctly named loading destinations outside the build. Missing/deleted and stale references still block; mixed/multiple Bootstrapper wiring and multi-scene builds retain strict validation. Scene inspection is read-only and restores the active scene.
- `Assets/Scenes/TargetRange.unity` opts in for the TrainingGrounds build profile. The shared Bootstrapper prefab stays campaign-mode. Inspector inclusion warnings remain conservative/profile-based, even for shared assets used by a standalone scene.
- This is a scene-transition policy, not dependency stripping: shared configs/prefabs can still be packaged. Any future loader bypassing `SmoothSceneManager` must respect this policy too.

## Project maintenance and inspector

- **Tools → Scene References → Validate** remains project-wide. It synchronizes valid GUID/name pairs and reports unresolved references as **warnings**. Exclusion from one build profile is not a project-wide error.
- `SceneReferencePostprocessor` synchronizes references by GUID when scene assets move/rename. This includes scenes and nested prefab components, not just ScriptableObjects.
- Synchronization saves changed asset/prefab references and internally opened scenes. Already-open scenes are marked dirty rather than silently saving the user's unrelated edits.
- `SceneReferenceDrawer` auto-synchronizes assigned scene assets. It warns for unresolved references; inclusion warnings apply only to annotated loading destinations. Inspector membership uses enabled scene paths from the active profile's overridden scene list, otherwise the enabled global scene list.
- Field annotation lookup traverses nested classes, lists/arrays, and private inherited fields. An annotation on a containing field propagates to contained references.

## Verification

- TrainingGrounds/TargetRange alone with Standalone Scene enabled: valid omitted SleepMenu/Sawmill/Canyon destinations do not block. Disable the flag or add a second build scene: those destinations must be included again. Deleted/stale destinations still fail in standalone mode.
- Standalone Play Mode: death/sleep stay local, exits do not load scenes, and scene/player-component saves remain untouched. Campaign behavior remains unchanged with the flag off.
- A tutorial-only build is not blocked by Rain or spawn-table references to excluded scenes.
- A stale lookup such as CaveStart remains a warning; repair it through project maintenance, not by adding unrelated scenes.
- An included LevelChanger pointing to an excluded/deleted scene blocks the build; the same object in unrelated non-Resources content does not.
- A loading reference on a nested/inactive prefab component or a scene component is checked.
- Disabled scenes do not satisfy inclusion; profile overrides and scripted scene lists win over global Build Settings.
- Rename synchronization includes nested lists and scene objects. Read-only build validation leaves scene/asset content unchanged.
