# Environment

| Owner | Responsibility |
| --- | --- |
| `BorderForestRenderer.cs` | Visual-only tilemap forest: inward depth mask, imported tree sprite bindings, transient full-canopy row caches sorted like YDepthSorter, background underfill and nonserialized source-renderer visibility override. Edit and Play Mode. |
| `RiverBankRuleTile.cs` | One logical RuleTile: shoreline topology and deterministic variation select a unique preview sprite, which identifies matching Grass/Dirt/Water outputs: authored sprite tiles at the shoreline, basic Dirt RuleTile for ground interiors. |
| `RiverBankController.cs` | Authoritative Logical footprint → derived Ground/Water tilemaps. One state shared by all controllers **in the same scene**; other scenes independent. Runtime painting API, sprite collision and initialized terrain-occupancy refresh. Edit and Play Mode. |
| `RiverBankState.cs` | Persisted enum: `GrassWater`, `Grass`, `Dirt`, `DirtWater`. Keep numeric values stable. |
| [`RiverBankSetup.cs`](../../Editor/RiverBankSetup.cs) | Asset-only setup: native Aseprite slices, paired outputs, dry-interior allow-set and empty prefab. Existing RiverBank rules/interior references are authoritative and retained. Never paints/converts an existing scene or modifies old artwork imports. |
| [`RiverBankPhysicsSetup.cs`](../../Editor/RiverBankPhysicsSetup.cs) | Saves missing native physics as editable outlines and verifies saved/native coordinates; preserves existing custom outlines and slice IDs. |
| [`RiverBankCliffPhysicsSetup.cs`](../../Editor/RiverBankCliffPhysicsSetup.cs) | Explicit ground-only replacement: simple four-pixel cliff ribbons shared by Grass/Dirt and cosmetic variants; real collider walkability and seam checks. |
| [`RiverBankRuleDefinitions.cs`](../../Editor/RiverBankRuleDefinitions.cs) | RiverBank-owned bootstrap topology: neighbor predicates, diagonals and source-grid variant keys; captures/rebinds existing rules without sprite-name/rect lookups into older water artwork. |
| [`RiverBankControllerEditor.cs`](../../Editor/RiverBankControllerEditor.cs) | Paint/erase/Undo and sprite/rule edits schedule derived rebuild; source imports defer a guarded slice realignment before rebuilding. Inspector state changes propagate across the scene with Undo. |
| [`SceneInitializer`](../Base%20Systems/SceneInitializer.cs) | Restores optional scene state **before terrain occupancy/spawning/catch-up**; captures it in the existing per-scene save DTO. |

```text
Border: painted mask → CPU row roots → HLSL bake → Main canopy / Forebackground underfill
RiverBank art edit → import → deferred native layer packing + stable slice realignment → derived refresh
RiverBank: painted Logical → one topology + variation result → Grass or Dirt / optional Water
Scene entry: read scene save → restore RiverBank → terrain occupancy → world objects / catch-up
State API: set scene state → rebuild sprite layers + physics → refresh initialized occupancy
Scene exit: capture shared enum → existing scene save; legacy missing enum → authored state
```

## RiverBank workflow

1. **Tools → Tiles → Set Up Stateful RiverBank Assets** (explicit, rerunnable).
2. Drag `Assets/Art/World/Tilemaps/RiverBank/RiverBank.prefab` into a scene. Paint `RiverBank Rules.asset` on its **Logical** tilemap. Erase there too; never paint the derived outputs.
3. On Logical's controller, set **Scene State**, or call:
   ```csharp
   riverBank.SetState(RiverBankState.DirtWater);
   riverBank.ReplaceState(RiverBankState.DirtWater, RiverBankState.GrassWater);
   RiverBankController.SetSceneState(scene, RiverBankState.Grass);
   // Optional runtime footprint edits; unlike the enum, these are not persisted:
   riverBank.SetCell(cell, occupied: true);
   ```
4. For spawning on dry interiors, add `RiverBank Ground Interiors.asset` to the relevant `TerrainOccupancyQuery.OccupiableTileSets`. Existing query assets are not silently changed; unlisted tiles remain blockers. Shoreline allow-list policy remains authored by each query.

All RiverBank-owned assets live directly in `Assets/Art/World/Tilemaps/RiverBank/`: `RiverBank.aseprite`, `BasicWater.aseprite`, `RiverBank Rules.asset`, `RiverBank Ground Interiors.asset`, and `RiverBank.prefab`. The RuleTile intentionally has no `Tiles/` subfolder. Basic Dirt and shared materials remain in their existing locations.

### Invariants / limits

- Rectangular 32×32 art, 32 PPU. Ground: **Background** / order -4 (above usual -5 base ground) / Tilemap layer; water: **Forebackground** / Water layer / `FullWater.mat`.
- Logical renderer hidden; no logical collider. Shoreline output tiles use **Sprite** colliders. Ground shoreline outlines are manually authored on the Grass slices, then copied to the matching Dirt slices by source-grid key; each Grass/Dirt pair has identical physics. These custom cliff-face blockers, rather than full-sprite alpha, leave flat ground walkable. Water retains its own saved native outlines. Ground interiors reference the actual basic `Dirt/Tiles/Dirt.asset` RuleTile in every state, retaining its native variations and collider policy. Dry states clear water tiles and disable its renderer **and collider**, but leave the object active for cached terrain discovery/fishing queries.
- Edit individual per-layer slice physics on `RiverBank.aseprite` in Sprite Editor. Setup/source refresh retains slice IDs and custom physics; native alpha-based physics is the default only where no outline exists. No runtime geometry/physics overrides.
- RiverBank always imports hidden source layers: Aseprite visibility is an editing aid, not a terrain-state selection. Variant lookup validates the whole mapping before caching it. Failed rebuilds consume their pending request; fix the asset and request another rebuild rather than retrying every frame.
- Only this **new** Aseprite importer is sliced. Original artwork, older imports, palette and LoggersRest painting stay untouched. Setup refreshes temporary native whole-layer packing before writing stable aligned sprite rects; it does not synthesize images or quarter-tile art.
- RiverBank has no creator/runtime dependency on the old FullWater source, Authored Full Water tile or GrassToWater artwork. Bootstrap topology is frozen in `RiverBankRuleDefinitions`; an existing `RiverBank Rules.asset` owns authored rule order, conditions, repeated variation entries, noise/transform settings, default key and interior references. Setup rebuilds sprite bindings without resetting that tuning. Source-grid keys directly identify RiverBank column/row; no legacy sprite names/anchor rectangles are consulted.
- Shoreline rules retain the absorbed topology/diagonals and paired variation ordering; this remains an incomplete 47-pattern set. Unsupported thin shapes use the explicit Interior fallback; isolated cells use the authored visible corner. The current new sheet has no solid interior cell: explicit `Interior` ground references use the basic Dirt RuleTile for both Grass and Dirt shoreline states; water uses the single authored sprite from `RiverBank/BasicWater.aseprite`. Its pivot is aligned through the output Tile transform, without changing the sprite/importer/physics. These seed a new asset; rerunning setup retains existing interior references.
- Saving RiverBank artwork can move whole layers within Unity's atlas. The Edit Mode source-import watcher defers **Refresh RiverBank Source Slices**, recomputing rects from current named-layer packing and the shared source grid. A reimport guard ignores its own packing passes; a failed refresh restores the previous import mode. It does not swap Grass/Dirt states, recreate output tiles, reset rule tuning/interiors or save scene painting. Run the same menu manually if alignment needs recovery; full setup is not required.
- Saves store **one enum per scene**, not derived tilemaps or runtime footprint edits. Requires the existing `SceneInitializer` save/transition flow; transient scenes deliberately do not persist. RiverBank-only scenes may save an empty world-object record list without an Impermanent container. Deleting that scene save removes its enum along with its object records.
- Multiple controllers in one scene must agree on initial state. Inspector/API changes propagate to all of them; inconsistent authored states fail loudly. The API is required for runtime logical painting/state changes; inspector painting is editor-watched.
- Rebuilds refresh the whole footprint and then initialized `OccupancyMap` terrain blockers, preserving live world-object reservations. Intended for authoring and infrequent environmental state changes, not per-frame animation. Sorting/materials remain independently configurable on output renderers.

**Tools → Tiles → Set Up RiverBank Cliff Physics** explicitly replaces only the 54 used Grass/Dirt shoreline outlines with authored source-grid cliff ribbons (four or eight vertices per tile). It does not trace full sprite alpha: both flat ground surfaces remain physically walkable, with at least 75% of each tile free. Border crossings are shared across corners/diagonals; cosmetic alternatives and corresponding Grass/Dirt slices use identical polygons. Water, roots/Template, interiors, sprite IDs, art, rules and painting are retained. Rerunning resets manual ground-outline tuning to these templates; ordinary setup/source refresh still preserves it. **Check RiverBank Cliff Physics** verifies that generated template's saved/native outlines, simple polygons, variant equality, physical TilemapCollider surface/blocking probes, and rectangle/diamond seams; it intentionally rejects later hand-tuned outlines. Use **Check RiverBank Saved Physics Outlines** for general saved/imported outline validation after manual edits. Terrain occupancy/spawning remains the existing conservative cell-level policy; partial physical walkability does not automatically allow shoreline spawns.

**Tools → Tiles → Generate Missing RiverBank Physics Outlines** saves the current native alpha-based physics into Sprite Editor metadata for used Grass/Dirt/Water shoreline slices. Existing outlines, roots/Template, BasicWater and shared Dirt interiors are untouched. It does not change collision policy, rules, slicing or scene painting. **Check RiverBank Saved Physics Outlines** validates saved/native coordinates and nonempty polygons; generation also checks sprite IDs, slice geometry, retained custom outlines and unchanged native colliders after reimport. Saved outlines are now custom data: later artwork edits retain them rather than automatically retracing them. Regenerate deliberately in Sprite Editor when the silhouette changes; rerunning this command fills only missing outlines.

**Tools → Tiles → Use BasicWater For RiverBank Interiors** patches only the interior water tile. Its sprite collider uses BasicWater's authored physics, and setup also uses BasicWater by default. Shoreline water remains sourced from RiverBank's Water layer.

**Tools → Tiles → Fix RiverBank Ground Interiors** patches only existing interior references, preview sprites and the generated allow-set. It preserves shoreline tuning, water, imports and scene painting; full setup also generates dirt interiors by default.

Checks: **Tools → Tiles → Run Stateful RiverBank Checks** covers hidden-layer import policy, failed variant-cache rejection/recovery, 256 neighborhoods, the authored diamond, four states, paired shoreline variation, native Dirt interior variation/stability, BasicWater source/pivot/physics, collision/layer policy, terrain occupancy, painting/erasure, scene isolation and in-memory current/legacy save round trips. **Check RiverBank Slice Identity Stability** reruns setup and compares IDs/custom physics metadata plus authored rule tuning/interior bindings. **Check RiverBank Source Refresh** verifies that realigning edited artwork preserves sprite/tile IDs, custom physics and the serialized rule/variant asset. No checks write campaign saves; state/render checks use disposable preview scenes.

## Border forest

Configuration, limits, shader ownership, preview lifecycle and checks:
[Border forest map](../../Shaders/BorderForest/README.md).

BorderForestRenderer does not spawn gameplay trees, reserve occupancy, generate collision or persist state. Original tilemap colliders remain untouched.
