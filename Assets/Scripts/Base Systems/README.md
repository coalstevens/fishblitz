# Bootstrap and scene persistence — system map

| Owner | Responsibility |
| --- | --- |
| `Bootstrapper` / `BootstrapperConfig` | Spawn shared and inside/outside prefabs; skip existing persistent prefabs; destroy the Bootstrapper after `Awake`. |
| `SceneSaveLoadManager` | Save/load direct children of the Impermanent container; separately persist global player components. |
| `JsonPersistence` in `Persistence.cs` | JSON file operations beneath `Application.persistentDataPath`. |
| `Editor/BootstrapperEditor.cs` | Edit Mode button to delete the selected Bootstrapper's scene save, with confirmation and optional suffix. |

## Flow

- Bootstrapper → configured prefabs → scene manager loads saved world-object records, if present.
- `SaveScene()` → Impermanent child records + exit game time → `<scene>[_<suffix>]_savedData.json`.
- Load → replace Impermanent children with saved objects → process elapsed game minutes.
- Player components → `PlayerComponents.json`; world objects implementing `ISceneSaveable` are excluded.
- Inspector deletion → Bootstrapper's **own scene**, not the active scene → shared filename builder → delete exactly one file. Missing files are harmless; player/global saves and other suffixes are untouched.

## Invariants and gotchas

- Runtime scene save/load uses the active scene and `SceneSaveSuffix`. Transient scenes skip scene and player persistence.
- Inspector deletion is editor-only and unavailable during Play Mode, on prefab assets/stages, or in unsaved scenes. Its optional suffix is editor state, not serialized Bootstrapper configuration; blank targets the normal save, a number targets that TWN variant.
- Deletion has no Undo and does not modify scene objects. The next scene entry without a save uses authored objects; saving loaded objects again would recreate the file.
- `ClearTWNSaves` separately clears numbered variants for a supplied set of scene names.

See also [scene references/build validation](../Scene/README.md) and [player systems](../Player/README.md).
