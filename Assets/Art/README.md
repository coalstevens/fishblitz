# Art — asset map

Organized by subject, not Unity asset class. Keep related Aseprite sheets, clips, controllers and tile assets together. Filenames and existing asset GUIDs are preserved when moving assets; always move their `.meta` files too.

| Folder | Contents |
| --- | --- |
| `Characters` | Main Character, NPCs and enemies. Player controller/import paths: [presentation](../Scripts/Player/Presentation/README.md). |
| `Wildlife/Birds` | Bird species, shared shadow and template. |
| `World/Vegetation` | Trees with falling animations/controllers; ground-cover plants. |
| `World/Buildings` | Building-specific exterior/interior art together, including sawmill machinery and log piles. |
| `World/Props` | Furniture, containers, carryable world materials and other objects. |
| `World/Water` | Waterfall/cave art and water textures, not terrain tiles. |
| `World/Tilemaps` | Grass, Water, Dirt, Sand, Stone, Cliffs, Architecture and Mixed; each combines source sheets and tile assets. `Transitions` groups sheets/rules/tiles by terrain pair; `Palettes` holds editor palette prefabs. |
| `Items` | Inventory/carried-object sheets and loose-item bounce/controller. |
| `Combat/Projectiles` | Projectile artwork. |
| `Effects` | Bubbles, rain splashes and falling needles. |
| `UI` | HUD, menus, birding/fishing overlays, cursors and transitions. |
| `Fonts` / `Palettes` | Font sources/assets/materials and the shared art palette. |
| `Debug` | SpawnMarker art referenced by scenes; deliberately not in Unity's editor-only `Editor` folder. |
| `Archive` | Flat collection of historical art, including former font/terrain/Fishblitz archives. Archived does not mean unreferenced or excluded from builds. |

## Placement rules

- Cross-terrain assets live in `World/Tilemaps/Transitions`: GrassToDirt, GrassToSand, GrassToStone, GrassToWater, StoneToWater, DryToWetStone and PathToWater. Banks live with GrassToWater; legacy WaterOutline tiles live with StoneToWater.
- No separate Rule Tiles, Sources or Tiles buckets. RuleTile assets, ordinary tiles and their source sheets share the relevant terrain folder.
- Building source sheets stay with their building; reusable floor/wall tile assets live in Tilemaps/Architecture.
- Do not infer unused status from WIP/test/placeholder filenames. Check references before archiving or deleting.
- Asset moves can break string paths even when GUID references survive. Search editor tools, runtime loading and documentation; Rotorseed checks and AxeChoppingSetup have explicit art paths.

## Checks after moves

Let Unity reimport; check for missing sprites/controllers and compile errors. Run **Tools → Player → Run Axe Chopping Checks** and **Tools → Combat → Run Rotorseed Checks**. Open a terrain-heavy scene and a tile palette; check transitions, building interiors, tree falling, player/enemy animation and archived font references. No serialized scene/prefab changes should be needed solely for a move.
