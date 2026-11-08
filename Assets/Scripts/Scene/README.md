# Scene references and build validation — system map

## Runtime ownership

- `SceneReference`: serialized scene name/GUID pair. Runtime loading uses the name; GUIDs support editor rename synchronization and exact-path validation.
- `SmoothSceneManager` / `LevelChanger`: scene transitions. Their string overloads are not statically validated; serialized loading destinations must opt into validation.
- `RequireSceneInBuildAttribute`: mark a `SceneReference` field, list, or containing field when its values are **loading destinations**. Unannotated references identify scenes as lookup/configuration data and need not be enabled in every build.

### Annotated destinations

- `LevelChanger._toScene`, `IntroManager._toScene`, `Maron._warpScene`.
- `PlayerHealth._respawnScene`, `PlayerEnergyManager._sleepScene`.
- `TwnDetour._detourScene`, `WeightedScene.Scene` (procedural scene pools/forks).

Rain, narrator, drying, camera, fish, and spawn-table scene keys remain lookup-only. `TwnConfig.StartScene` is an activation/comparison key, not a loading call; `InteriorScenes` and `ExcludedFromTwnClear` enumerate persistence data. Actual detour destinations are checked on `TwnDetour`.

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
