# World objects — containers and fallen trees

| Owner | Responsibility |
| --- | --- |
| `Box` / `BoxData` | Required carried-object type/count, deposit UI, win animation and prize delivery. Scene save stores data asset name and deposited object records; data must live in Resources/BoxPrizes. |
| `BoxAnimator` | Box alert/closed/win presentation. |
| `Mill` | Saw on/off, dry-log feeding and collectible plank stack; serialized animator/stack/type refs. Scene save stores saw state/plank count. |

```text
UseItemInput → container.TryAddItem(Peek()) → accepted → caller.Pop()
Repair Box → SawmillRepairProgress → wheel + mill access
```

- Boxes currently use the first RequiredObjects entry, not multi-requirement recipes. Items beyond its required count are rejected.
- `BoxData.CompletesSawmillRepair` replaces physical prize delivery for the repair box only. Completion updates campaign progression before its win animation finishes. After startup restoration, a stale repair box removes itself if repair is already complete; an incomplete box cannot accept another payment once globally repaired.
- Other boxes keep their existing prize-prefab/item behavior. Repair cost/type belongs to its dedicated BoxData, not the shared Box prefab.
- Mill access is gated only when `_requiresSawmillRepair` is enabled (SawmillInterior). Locked clicks/deposits return false; contents are not consumed. Saved Running state cannot animate/run a locked mill. Repaired saw idle/off behavior stays separate from the always-spinning repaired exterior wheel.

## Fallen-tree log drops

- `FallenTree` owns final-chop drops. Its existing `SpawnLooseItemsOnDisable` supplies yield/spawn-area/scatter tuning but automatic disable drops are suppressed: scene unload, restoration and ordinary disable never create logs.
- `FallenTreeLogBounce` plans distinct nearby cells through `WorldObjectOccupancyMap`, checking the prefab's full occupancy footprint and honoring `SpawnOffset`. Search extends eight cells; if the entire yield cannot fit, the tree remains for another chop after clearing space. Existing integer quantity ranges are unchanged (exclusive maximum).
- Final chop → optionally release trunk occupancy → plan all drops → instantiate Wet Log world prefabs under Impermanent → hide their sprites/colliders while visual-only children scatter with deceleration and play the existing LooseItem controller's `BounceItem` clip → reveal grounded logs after the clip. No inventory pickups or magnetism.
- The real logs reserve their landing cells immediately and are saved normally at those positions, even mid-bounce. Visual children/runtime animation state are not saved; reload yields grounded logs, with no extra flight records or duplicate drops.
- Check east/west spruce and larch: original two-hop bounce, distinct valid cells, pickup only after settling; obstruct nearby terrain and fill the search area; disable/unload a tree without chopping; save/leave mid-bounce and reload with the same yield and grounded logs.

Repair ownership, persistence and checks: [Sawmill repair](../Buildings/README.md). General object-record save/load: [persistence](../Base%20Systems/README.md). Carry transfers: [player interaction](../Player/Interaction/README.md).
