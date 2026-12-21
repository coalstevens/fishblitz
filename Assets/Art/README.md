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
| `World/Tilemaps` | Grass, Water, Dirt, Sand, Stone, Cliffs, Architecture and Mixed; source sheets stay at the terrain root, Tile/RuleTile assets in its `Tiles` subfolder. Transition pairs use the same layout; `Palettes` holds editor palette prefabs. |
| `Items` | Inventory/carried-object sheets and loose-item bounce/controller. |
| `Combat/Projectiles` | Projectile artwork. |
| `Effects` | Bubbles, rain splashes and falling needles. |
| `UI` | HUD, menus, birding/fishing overlays, cursors and transitions. |
| `Fonts` / `Palettes` | Font sources/assets/materials and the shared art palette. |
| `Debug` | SpawnMarker art referenced by scenes; deliberately not in Unity's editor-only `Editor` folder. |
| `Archive` | Flat collection of historical art, including former font/terrain/Fishblitz archives. Archived does not mean unreferenced or excluded from builds. |

## Placement rules

- Cross-terrain assets live in `World/Tilemaps/Transitions`: GrassToDirt, GrassToSand, GrassToStone, GrassToWater, StoneToWater, DryToWetStone and PathToWater. Banks live with GrassToWater; legacy WaterOutline tiles live with StoneToWater.
- Each terrain or transition-pair folder containing tiles has a `Tiles` subfolder for both ordinary tiles and RuleTiles. Source sheets and non-tile prefabs stay in the parent; do not create empty `Tiles` folders.
- Building source sheets stay with their building; reusable floor/wall tile assets live in Tilemaps/Architecture.
- `UI/HUD/ChatBubble.aseprite` supplies the shared dialogue, box-request and player-tooltip frame. Legacy `BoxBlurb.aseprite` and its preserved `.meta` live in `Archive`; no active prefab/scene references remain. Box/tooltip bindings: **Tools → World Objects → Rebuild Box And Tooltip Bubbles**.
- Do not infer unused status from WIP/test/placeholder filenames. Check references before archiving or deleting.
- Asset moves can break string paths even when GUID references survive. Search editor tools, runtime loading and documentation; Rotorseed checks and AxeChoppingSetup have explicit art paths.

## Short grass cliffs

The `ShortCliffGrassTop` RuleTile is a 32-PPU, fixed-orientation RuleTile using the artist's 32×32 edge/corner slices. Its fully surrounded rule copies Basic Grass's weighted random sprites and noise settings; cells remain cliff tiles, with grid collision. Rebuild after changing `World/Tilemaps/Grass/Tiles/BasicGrass.asset` to refresh that copy. Unsupported thin shapes still fall back to source slice `_7`; this is not a complete 47-pattern autotile set.

`Assets/Editor/ShortCliffRuleTileSetup.cs` finds the existing RuleTile by GUID so authoring moves do not create a duplicate (new assets default to `Cliffs/Tiles`). It owns rules only: **Tools → Tiles → Set Up Short Cliff Grass Top** rebuilds the existing asset without changing source slicing, importer settings or scene painting. **Run Short Cliff Grass Top Checks** verifies edges/corners against the authored silhouette and a rectangle, all 256 neighbor configurations, and interior output against Basic Grass at 81 positions.

The current asset has 19 hand-tuned rules. Setup resets it to the generated 17-rule template—it does not merge manual rule edits. The setup tool's strict layout checks target that generated template, not arbitrary hand-tuned layouts.

## Checks after moves

Let Unity reimport; check for missing sprites/controllers and compile errors. Run **Tools → Player → Run Axe Chopping Checks** and **Tools → Combat → Run Rotorseed Checks**. Open a terrain-heavy scene and a tile palette; check transitions, building interiors, tree falling, player/enemy animation and archived font references. No serialized scene/prefab changes should be needed solely for a move.
