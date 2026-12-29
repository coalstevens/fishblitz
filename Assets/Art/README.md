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
- Each terrain or transition-pair folder containing tiles normally has a `Tiles` subfolder for ordinary tiles and RuleTiles. Source sheets and non-tile prefabs stay in the parent; do not create empty `Tiles` folders. **RiverBank is an intentional exception:** its source sheets, RuleTile, allow-set and prefab all live directly in `World/Tilemaps/RiverBank`.
- Building source sheets stay with their building; reusable floor/wall tile assets live in Tilemaps/Architecture.
- `UI/HUD/ChatBubble.aseprite` supplies the shared dialogue, box-request and player-tooltip frame. Legacy `BoxBlurb.aseprite` and its preserved `.meta` live in `Archive`; no active prefab/scene references remain. Box/tooltip bindings: **Tools → World Objects → Rebuild Box And Tooltip Bubbles**.
- Do not infer unused status from WIP/test/placeholder filenames. Check references before archiving or deleting.
- Asset moves can break string paths even when GUID references survive. Search editor tools, runtime loading and documentation; Rotorseed checks and AxeChoppingSetup have explicit art paths.

## Short grass cliffs

The `ShortCliffGrassTop` RuleTile is a 32-PPU, fixed-orientation RuleTile using the artist's 32×32 edge/corner slices. Its fully surrounded rule copies Basic Grass's weighted random sprites and noise settings; cells remain cliff tiles, with grid collision. Rebuild after changing `World/Tilemaps/Grass/Tiles/BasicGrass.asset` to refresh that copy. Unsupported thin shapes still fall back to source slice `_7`; this is not a complete 47-pattern autotile set.

`Assets/Editor/ShortCliffRuleTileSetup.cs` finds the existing RuleTile by GUID so authoring moves do not create a duplicate (new assets default to `Cliffs/Tiles`). It owns rules only: **Tools → Tiles → Set Up Short Cliff Grass Top** rebuilds the existing asset without changing source slicing, importer settings or scene painting. **Run Short Cliff Grass Top Checks** verifies edges/corners against the authored silhouette and a rectangle, all 256 neighbor configurations, and interior output against Basic Grass at 81 positions.

The current asset has 19 hand-tuned rules. Setup resets it to the generated 17-rule template—it does not merge manual rule edits. The setup tool's strict layout checks target that generated template, not arbitrary hand-tuned layouts.

## Tall grass cliffs

`World/Tilemaps/Cliffs/Tiles/CliffGrassTop.asset` is a standard, fixed-orientation RuleTile built by `Assets/Editor/CliffGrassRuleTileSetup.cs`. **Tools → Tiles → Set Up Cliff Grass Top** rebuilds it; **Run Cliff Grass Top Checks** checks the authored silhouette, six rectangles, thin-shape fallback, Basic Grass output, collision/orientation and remote refresh.

Paint a **filled area including the face**, not just its grassy footprint. The straight bottom face occupies four rows; authored sloping corner tips can extend one row lower. The top edge stays one row tall. Regions less than four cells deep cannot fit a face and fall back to the grass/cap slice `_2`; narrow/unsupported configurations also use that fallback. Like the short sheet, this is not a complete 47-pattern autotile set.

The generator treats a grass-level cell as present only when it and the three cells below it are painted. It expands those four-cell predicates into native RuleTile neighbor checks, with dedicated rules for the bottom three face rows. No runtime tile subclass, extra Tilemap or automatic tile placement. Same-asset connectivity and grid collision are retained; grass interiors copy Basic Grass's weighted sprites/noise settings. Rebuild after changing Basic Grass. Setup replaces manual rule edits, but never reslices/reimports source artwork or changes scene painting. `CliffGrassTop2.aseprite` is not used.

## Retired paired-water experiment — LoggersRest recovery

The generated-atlas experiment is retired: setup/rebuild commands, automatic companion synchronization and the Python artwork generator are removed. Existing artist-owned sprites/importers and ordinary tiles were not modified. Generated PairedFullWater/PairedBanks PNGs and tile assets remain temporarily so loaded, unsaved scenes do not lose references before recovery; do not use them for new painting.

`Assets/Editor/PairedWaterSetup.cs` now owns only **Tools → Tiles → Restore Original Water In LoggersRest**. With LoggersRest open, it restores `River/Full` from the inactive `Full (Before Paired Water)` backup and removes only `Banks (Paired)`. The backup is retained. Without a backup, it can restore that one Tilemap from the saved scene via a preview scene, after explicit confirmation; it refuses a saved source containing experimental tiles. If no experiment is present, it does nothing. Per-cell tiles, transforms, colors, flags and collider types are copied and verified; the original Full object/references, material and collider component remain. Recovery is undoable, marks the scene dirty and never saves automatically. Other layers, scene objects and palettes are not reverted. Water painting made after the experiment is replaced only after confirmation.

Any replacement rules must use existing authored water/bank sprite pairs directly: no generated artwork, reslicing or geometry overrides. Random choices must be interchangeable silhouettes, with matching water/bank order and noise settings. Diagonals must follow neighbor topology rather than randomly changing corner shape. The replacement is asset-only, described below. `Assets/Editor/AuthoredWaterSpriteAudit.cs` provides **Tools → Tiles → Inspect Authored Water Sprites** (also runs once per editor session after compilation): it exports imported 32×32 sprite contact sheets and name/rect lists to the OS temp directory for mapping the actual existing pairs. This is diagnostic output only; it does not modify imports, sprites, tile assets or scenes.

## Authored water rules — asset-only replacement

`Assets/Editor/AuthoredWaterRuleTileSetup.cs` owns **Tools → Tiles → Create Authored Water Rule Assets Only** and **Run Authored Water Checks**. It creates `Water/Tiles/Authored Full Water.asset`, plus `Transitions/GrassToWater/Tiles/Authored Grass Banks.asset` and `Authored Dirt Banks.asset`. It never changes scene painting, palettes, sprite imports, geometry or source artwork. **Fix Authored Bank Palette Visibility** patches only the no-neighbor rule on existing assets (preserving other manual tuning), then refreshes loaded palette/Tilemap sprite caches without repainting or saving scene/palette cells. These assets are separate from the retired generated-atlas experiment.

- **Art:** 27 nonempty FullWater shoreline sprites map directly to existing Banks sprites (legacy names `GrassToDryStone_*`). Grass and dirt sets share water variants. Empty `_26` and guide slices are excluded. The original Water RuleTile's existing `GrassToWater.png` sprite named `water` supplies flat interiors/fallback; bank interiors use existing transparent `FullWater_0`. No new sprites/textures are created. In a raw-sprite preview that older interior has a different blue; actual rendering still depends on the chosen water material.
- **Rules:** reuse the existing `Water.asset` edge/corner predicates with direct sprite substitutions. Authored south, east and west straight-edge alternatives use deterministic native random output; override tiles inherit identical sprite ordering/noise settings. Corners are never randomly changed to a different silhouette. Twelve fixed diagonal rules recognize the artist's diamond neighborhood; the four near-full pieces also inspect two-cell cardinal neighbors to distinguish broad slopes from isolated diagonal holes. A dedicated all-eight-neighbors-absent rule uses the existing `FullWater_3`/bank corner pair so isolated palette stamps are visible; this does not change transparent filled interiors. All orientation/shading is artist-owned; no runtime rotation or quarter-tile synthesis.
- **Limits:** this is not a complete 47-pattern shoreline set. Unsupported/thin combinations fall back to the original flat-water sprite, not invented art, except isolated cells use the visible authored corner pair. Native same-asset connectivity is retained: mixing these tiles into a StandingWater region is not a safe conversion strategy. There is no automatic painting synchronization or scene-conversion command; separate water/bank maps must have matching occupied cells and coordinates, with banks below water. Restored LoggersRest is deliberately left untouched.
- **Checks:** isolated preview Tilemaps test paired output for all 256 immediate neighborhoods (grass and dirt), and all 12 authored diamond positions. Checks also verify visible isolated corner pairs, transparent 3×3 bank interiors, direct source references, original slice alignment/pivots and random variant ordering/settings. Coverage checks establish pairing, not artistic correctness of every unsupported shape. Inspect rectangles/slopes and the selected material before using these on production terrain.

## Stateful RiverBank — paint once

`World/Tilemaps/RiverBank/RiverBank.aseprite` supplies Grass/Dirt/Water layers; Template is not rendered. All owned assets sit directly in `World/Tilemaps/RiverBank`: both `RiverBank.aseprite` and `BasicWater.aseprite`, `RiverBank Rules.asset`, `RiverBank Ground Interiors.asset` and `RiverBank.prefab`. **Tools → Tiles → Set Up Stateful RiverBank Assets** slices only the RiverBank source through Unity's native importer and binds local output tiles. Drag the prefab into a scene; paint its Logical tilemap only. Ground/water outputs share one topology/variation result, use their sprites' physics, and switch among Grass + Water, Grass, Dirt and Dirt + Water. Water renders on **Forebackground** with `FullWater.mat`; ground on **Background**.

State is shared within a scene and saved independently per scene through SceneInitializer. Original LoggersRest painting, palette, artwork and older source imports are not converted or saved by setup. Existing per-slice IDs/custom physics survive reruns. Saving the RiverBank source schedules a guarded slice realignment against current named-layer packing: atlas repacking must not make Grass slices point into Dirt artwork. **Tools → Tiles → Refresh RiverBank Source Slices** performs the same targeted recovery without resetting rule/interior tuning. No synthesized textures or geometry overrides. The current sheet has no separate flat interior pieces; ground interiors reference the actual basic Dirt RuleTile in all states (including its native variations/collider policy), while water interiors use the single 32×32 sprite from `RiverBank/BasicWater.aseprite`, with its authored physics and non-destructive tile-transform pivot alignment. The creator no longer reads Authored Full Water, FullWater.aseprite or GrassToWater artwork. RiverBank-owned bootstrap definitions identify output variants directly by source-grid coordinates. Existing `RiverBank Rules.asset` tuning/interior references survive setup; bootstrap defaults seed a missing asset only. Shared Basic Dirt and materials remain outside this folder. Runtime API, authoring, dry-interior occupancy allow-list and checks: [Environment map](../Scripts/Environment/README.md).

## Checks after moves

Let Unity reimport; check for missing sprites/controllers and compile errors. Run **Tools → Player → Run Axe Chopping Checks** and **Tools → Combat → Run Rotorseed Checks**. Open a terrain-heavy scene and a tile palette; check transitions, building interiors, tree falling, player/enemy animation and archived font references. No serialized scene/prefab changes should be needed solely for a move.
