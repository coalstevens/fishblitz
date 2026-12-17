# World objects — containers and fallen trees

| Owner | Responsibility |
| --- | --- |
| `Box` / `BoxData` | Required carried-object type/count, deposit UI, win animation and prize delivery. Scene save stores data asset name and deposited object records; data must live in Resources/BoxPrizes. |
| `BoxAnimator` | Box alert/closed/win presentation. |
| `Mill` | Saw on/off, dry-log feeding and collectible plank stack; serialized animator/stack/type refs. Scene save stores saw state/plank count. |

```text
UseItemInput → receiver.TryAddItem(Peek()) → accepted → caller.Pop()
Repair Box → SawmillRepairProgress → wheel + mill access
```

- Boxes currently use the first RequiredObjects entry, not multi-requirement recipes. Items beyond its required count are rejected.
- `BoxData.CompletesSawmillRepair` replaces physical prize delivery for the repair box only. Completion updates campaign progression before its win animation finishes. After startup restoration, a stale repair box removes itself if repair is already complete; an incomplete box cannot accept another payment once globally repaired.
- Other boxes keep their existing prize-prefab/item behavior. Repair cost/type belongs to its dedicated BoxData, not the shared Box prefab.
- Mill access is gated only when `_requiresSawmillRepair` is enabled (SawmillInterior). Locked clicks/deposits return false; contents are not consumed. Saved Running state cannot animate/run a locked mill. Repaired saw idle/off behavior stays separate from the always-spinning repaired exterior wheel.

## Placement and visual anchors

| Owner | Responsibility |
| --- | --- |
| `WorldObjectVisual` on the root | Explicit Visual Transform, primary SpriteRenderer (optional for multipart SortingGroups), and optional Animator. Lookup helpers retain root/child fallback for legacy scene-owned objects. |
| Placement root | Gameplay, scene identity/state, authored occupancy footprint and main ground/interaction colliders. Grid spawning, putdown, damage drops and thrown landings use cell centres. |
| `Visual` child | Presentation offset, renderers/SortingGroups, Animator, YDepthSorter, subdivision/randomization and the existing presentation hierarchy. Imported pivots stay unchanged. |
| `Editor/WorldObjectAnchorGizmo.cs` | Selected roots/children show cyan Placement Anchor and yellow Sort Anchor. |

- All 60 prefabs under `Resources/WorldObjects` use this layout: 57 concrete assets (including the three earlier prototypes), plus three archived rod variants inheriting their base. `Contained_E` is an embedded wheelbarrow presentation helper: its Visual offset is zero so nesting does not apply a second placement correction. Its slot-rendering script enumerates Visual children, not the wrapper.
- `SceneSpawner.CalculateWorldPosition` uses `Grid.GetCellCenterWorld` / `Tilemap.GetCellCenterWorld`; no prefab-specific placement offset exists. The former offset component is removed. On the standard unit grid, other Visual offsets are former authored spawn offset minus `(0, 0.5)`; ordinary bottom-pivot props use `(0, -0.5)`, weighty logs/firewood/fish `(0, -0.25)`, planks `(0, -0.125)`, and mushrooms retain their individual XY alignment.
- Sprite/Animator/sorter component IDs, controllers, sprite pivots, outline renderer references and gameplay IDs/state schemas are preserved. Existing root children move together under Visual so Animator-relative paths remain unchanged, including falling-tree clips and the nested wheelbarrow display. Root collider offsets compensate independently to retain fresh-spawn world geometry; colliders do not follow later Visual edits. Visual fade/heat/perch targets and existing child interactables retain their references and relative positions.
- Gameplay scripts resolve renderers/Animators through explicit binding references instead of requiring root rendering components. Shake effects animate Visual, never placement/occupancy. Falling-log bounce lands at the primary renderer's actual world anchor. Box lid proximity and stump split origins follow Visual; barrel/boat collectible removal targets children inside Visual rather than deleting the wrapper.
- Wheelbarrow putdown remains continuous (not newly snapped to a grid): the held presentation origin is converted back into a placement-root position using the static prefab's Visual reference, preserving artwork/collider alignment in both facing directions. Explicit authored tree-fall offsets and box prize offsets remain placement-root-relative; they do not acquire a second half-tile correction.
- Occupancy footprints are not inferred from artwork, expanded or added automatically. FirewoodPile/WoodRackSmall retain their authored one-cell reservations. Occupancy still registers on enable and releases on disable; moving a placement root live does not automatically update its reservation. Static YDepthSorter refreshes on enable/start, not every Visual movement.
- `OccupyWorldObjectSpace` draws a bright pink 2-pixel outer footprint boundary (no internal grid lines, fill or labels) when selected (Scene view Gizmos enabled). Edit Mode previews the authored footprint using the scene's occupancy Tilemap; Prefab Mode uses an origin-aligned 1×1 grid preview because no scene occupancy map exists there. Play Mode shows the cached registered cells, even after root movement or Inspector footprint edits. Disabled/unregistered components show no runtime footprint. This is per-object reservation visualization, not a scene-wide occupancy/terrain-blocker overlay; drawing never reserves cells.
- **Existing scenes/saves are not repositioned.** Concrete prefab preview roots were compensated to preserve authored presentation, but scene overrides/saved roots keep old coordinates and can inherit shifted art/colliders. Moving a legacy root to the intended cell centre requires a separate, explicit scene/save migration; do not blindly add 0.5 to every object because former offsets differ. New snapshots store placement-root coordinates. Fresh spawns must be tested separately from legacy scene/save instances.
- **Tools → World Objects → Run All Placement Anchor Checks** covers all prefabs (including variants), component ownership/references, animation binding paths, actual Grid/Tilemap centres on negative/transformed/non-unit grids, root-collider independence, held-to-static wheelbarrow alignment and occupancy release using inactive fixtures. Existing WoodStove/Wood Storage menu commands run subsets of the shared checks. Play Mode: fresh spawning; front/back overlap; fires and lights; pile/rack interactions and drying; collectibles/box; trees shaking/falling/replacing stumps and log bounce; wheelbarrow orientation/contents; pickup/putdown/hit-drop/throw; fresh save/reload. No menu check performs scene/save migration.

## Heavy-log woodracks

| Owner | Responsibility |
| --- | --- |
| `WoodRack` | Per-log heavy records and drying progress, capacity, fill sprites, source/receiver transfers and scene persistence. Small holds 6; Medium holds 18. |
| `LogHeavyObjects` | Canonical Wet Log / Dry Log heavy types and prefab IDs; new unique records; wet-to-dry conversion preserving persistent ID and position. |
| `StoredWeightyObjectSaveData` | Rack entries use the same record/type serialization as carrying and wheelbarrows. |

- Carried **Use** → `IWeightyObjectReceiver.TryAddItem(Peek())` → accept one Wet/Dry Log → caller pops only on success. Full racks, disabled racks, non-logs, mismatched type/prefab pairs and duplicate identities reject without consuming the load. A rack is also an `IUsableTarget`, but not an unrestricted `IWeightyObjectContainer`.
- **Interact** → first available dry log → immediate, capacity-checked `PlayerCarry.TryReceiveWeightyObject`; no inventory item or temporary world pickup. Sources remain usable with hand-carried loads. Empty racks do nothing; wet-only/full-hand/full-rack/drying-complete feedback goes to Narrator. Successful source transfer removes rack ownership before carry notifications, so a synchronous save never sees the same log in both owners.
- Each wet log dries after 2880 game minutes, advancing 12 minutes per tick while Warm/Hot. Drying replaces type/prefab with Dry Log while retaining identity; generic log records have no extended state. Sprites depend on total count, not wet/dry ratio. `ITickable` retains elapsed-scene/offline drying through SceneSaveLoadManager.
- Starting contents initialize once, never on re-enable. New saves store `Logs` entries (record/type + `DryingMinutes`), including an explicit empty list. Legacy `NumWetLogs` / `NumDryLogs` / `LogTimers` saves synthesize uniquely identified logs and preserve per-wet-log progress; subsequent saves retain those IDs. Over-capacity legacy contents are retained with a clamped fill sprite, not truncated. Restore does not emit drying notifications or award pickup credit.
- Medium keeps historical save ID `WoodRack`; `SceneObjectRecord` falls back to `WoodRackMedium` when loading it. Small stays `WoodRackSmall`. Prefab GUIDs, placement/occupancy, heat refs and fill artwork remain unchanged. Old inventory WetLog/DryLog scripts no longer deposit into racks; their unrelated legacy interactions remain separate.
- **Tools → World Objects → Run Heavy Woodrack Checks** runs outside Play Mode with isolated fixtures: both prefab contracts, counts/empty restore, identity/timer round-trips, wet-to-dry conversion, heated drying, deposit/retrieval/capacity rejection, enable cycles and legacy IDs/saves. Play-test carried tap versus throw, full hands/rack/wrong item, mixed wet/dry racks, pickup animation/sounds, warm/cold drying, sleep/leave/reload and repeat pickup without farming strength.

## Heavy firewood

- `FirewoodHeavyObjects` owns the canonical `Resources/WeightyObjects/Firewood` type (weight 1), new unique world records and all-or-nothing nearby drop planning. World prefab: `Resources/WorldObjects/Firewood` / `GenericWeightyObject`; ordinary pickup, putdown, throw, wheelbarrow and carry/world persistence apply unchanged.
- `FirewoodPile` is an `IWeightyObjectSource`: Interact → capacity-checked immediate `PlayerCarry.TryReceiveWeightyObject` → decrement pile. Full hands leave it untouched; empty piles deactivate immediately to release occupancy before destruction. No temporary pickup prefab or delayed hand transfer.
- `WoodStove` and `Campfire` are `IWeightyObjectReceiver` + carried-use targets, not storage containers. Tap carried Use → validate firewood type/record → existing fuel state transition → caller pops one record only on acceptance. Ready rejects additional fuel; Dead becomes Ready, Hot resets its timer, Embers becomes Hot. Interact still ignites Ready fires. Wrong types/rejection remain carried, rather than falling through to putdown.
- `LarchStump` splitting produces three heavy pieces, never inventory pickups. At animation completion, plan all distinct free cells within eight rings using actual prefab spawn positions/occupancy footprints, then instantiate all under Impermanent. If blocked, retain the loaded log for another chop. Disable stops the coroutine; re-enable/restoring Splitting resumes the animation, with yield and stump state committed in the same frame.
- Firewood has no inventory item asset/class or conversion layer. Old inventory entries are skipped by the existing missing-item loader; no migration or inventory special cases. See [inventory persistence](../Player/Inventory/README.md).
- **Tools → World Objects → Run Heavy Firewood Checks**: assets, record identity/save round-trip, fuel validation, receiver/source contracts, full-hand rejection and atomic drop planning. Play Mode: take multiple pieces/full hands/deplete pile; tap fuel with Firewood/wrong type in every fire state (rejection must not drop/pop); ignite Ready while carrying; stump clear/blocked/disable-mid-split; putdown/pickup/throw/wheelbarrow; save and reload both scene and player contents with no extra/lost pieces. No automatic migration of old roots/saves.

## Larch and spruce falling versus resting

| Owner | Responsibility |
| --- | --- |
| `Resources/WorldObjects/Larch.prefab` / `Spruce.prefab` / `TreePlant` | Choose direction, spawn stump and resting tree; **East/West Fallen Offset** place the final root independently of animation. |
| `Assets/Prefabs/Effects/FallingLarch.prefab` / `FallingSpruce.prefab` / `FallingTreeEffect` | Species-specific falling sprite, shared existing E/W clips/controller. **East/West Animation Offset** align the animation origin relative to the stump; defaults preserve existing clip coordinates. No gameplay, sorting component or persistence. |
| `Resources/WorldObjects/LarchFallen_E.prefab` / `LarchFallen_W.prefab` / `SpruceFallen_E.prefab` / `SpruceFallen_W.prefab` | Resting sprite/Visual transforms, collider, chopping and save identity. Resting Only bypasses Animator lookup and transform resets. Edit these directly in Prefab Mode; no idle-offset workaround. |

- Flow: standing tree chopped → spawn stump + resting tree → hide resting renderer/disable collider while the effect plays → destroy effect and reveal resting object. The resting root/footprint never follows animation. The effect is positioned at the stump but parented beneath its grounded owner, keeping it outside the scene save's direct-child records. Owner disable cancels the coroutine/destroys the effect and restores resting visibility/collision; axe hits while waiting are ignored.
- Both species always save grounded Idle, including mid-fall. Historical Falling state also restores grounded; no animation progress is persisted. Prefab GUIDs and legacy IDs `E_FallenLarch` / `W_FallenLarch` / `E_FallenSpruce` / `W_FallenSpruce` remain; `SceneObjectRecord` resolves those IDs to the renamed resting assets. Existing root positions are not migrated.
- Resting art/pivots and authored Visual transforms are independent of the fall. Both effects retain their dedicated falling frames; do not delete these from the Aseprite assets. Adjust resting Visuals independently; adjust falling presentation on the effect. TreePlant's final offsets and the effect's animation offsets are intentionally separate.
- **Tools → World Objects → Run Tree Fall Checks** (also available through the old Run Larch Fall Checks entry) checks both species' effect wiring/animation paths, visual-only contents, resting prefab configuration, grounded captures, legacy save-key resolution and preserved Visual transforms. Play-test east/west alignment, reveal timing, owner disable/destroy, chopping and mid-fall save/reload.

## Fallen-tree log drops

- `FallenTree` owns final-chop drops. Its existing `SpawnLooseItemsOnDisable` supplies yield/spawn-area/scatter tuning but automatic disable drops are suppressed: scene unload, restoration and ordinary disable never create logs.
- `FallenTreeLogBounce` plans distinct nearby cells through `WorldObjectOccupancyMap`, checking the prefab's full occupancy footprint and using cell-centred placement. Search extends eight cells; if the entire yield cannot fit, the tree remains for another chop after clearing space. Existing integer quantity ranges are unchanged (exclusive maximum).
- Final chop → optionally release trunk occupancy → plan all drops → instantiate Wet Log world prefabs under Impermanent → hide their sprites/colliders while visual-only children scatter with deceleration and play the existing LooseItem controller's `BounceItem` clip → reveal grounded logs after the clip. No inventory pickups or magnetism.
- The real logs reserve their landing cells immediately and are saved normally at those positions, even mid-bounce. Visual children/runtime animation state are not saved; reload yields grounded logs, with no extra flight records or duplicate drops.
- Check east/west spruce and larch: original two-hop bounce, distinct valid cells, pickup only after settling; obstruct nearby terrain and fill the search area; disable/unload a tree without chopping; save/leave mid-bounce and reload with the same yield and grounded logs.

Repair ownership, persistence and checks: [Sawmill repair](../Buildings/README.md). General object-record save/load: [persistence](../Base%20Systems/README.md). Carry transfers: [player interaction](../Player/Interaction/README.md).
