# World-object containers — boxes and mill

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

Repair ownership, persistence and checks: [Sawmill repair](../Buildings/README.md). General object-record save/load: [persistence](../Base%20Systems/README.md). Carry transfers: [player interaction](../Player/Interaction/README.md).
