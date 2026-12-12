# Sawmill repair — system map

Repair is campaign progression, not TWN route state or the interior mill's on/off state.

| Owner | Responsibility |
| --- | --- |
| `SawmillRepairProgress` on `Core/Persistent/WorldState.prefab` | Saved `SawmillRepair` component in PlayerComponents.json; repair flag and change event across scenes. |
| `WorldObjects/Box` + `Resources/BoxPrizes/SawmillRepair.asset` | Existing `Impermanent/Box (Sawmill Repair)` accepts exactly 10 Dry Logs, completes repair, then disappears after its win animation. No physical prize. |
| `WorldObjects/Mill` | Interior mill opts into `_requiresSawmillRepair`; rejects clicks and deposits until repaired. Normal saw controls, dry-log feeding and planks remain unchanged afterward. |
| `SawmillWaterwheel` on the Sawmill scene's imported waterwheel root | Plays `Stopped` before repair, `Spinning` afterward. Requires the imported root Animator (previous removed-component override restored). |

```text
10 Dry Logs → Box completion → SawmillRepairProgress.CompleteRepair()
                                    ├─ waterwheel → Spinning
                                    ├─ interior mill → operational
                                    └─ LateUpdate → save world + player components
```

- Repair defaults false for saves without the new component. Restoration runs once per progress-owner lifetime; later scene/additive loads cannot roll back a live repair.
- World and player saves are deferred to LateUpdate because container acceptance happens before the caller removes the final carried log. Saving the world alongside progression also persists pickup/deposit changes instead of leaving old ground logs in its snapshot. Saving inside `TryAddItem` would retain that log in the carry save.
- Partial deposits remain in the box's normal scene save. Completed/restored repair boxes remove themselves after startup global restoration; a saved completed box also repairs progression if needed. Repair boxes cannot accept more items after repair.
- The repair flag survives new TWN routes/world-save clearing; normal `ISaveable.ResetState` clears it. No automatic legacy-save migration from a repair box formerly saved as BinosPrize (which is indistinguishable from a binocular box).
- Waterwheel spins whenever repaired, even if the interior saw is switched off or idle. Other mill instances stay ungated unless opted in.
- Existing AbandonedShed scripts in this folder remain separate; no change to their behavior.

## Verification

- **Tools → Buildings → Run Sawmill Repair Checks**: read-only authored wiring, imported animation states, cost, and isolated progression save/reset/idempotence checks.
- Play Sawmill: before repair, wheel stopped; interior rejects clicks/dry-log deposits without consuming logs. Wet logs never count toward the repair. Deposit 9 dry logs, leave/reload, then deposit the tenth: wheel spins and box finishes/disappears, no binocular reward. Enter interior: saw controls and log → plank conversion work.
- Quit/reload immediately after completion; final log must stay consumed, wheel spinning, mill available and repair box absent. Revisit both scenes and reload partial/completed box saves. Test a fresh save (stopped/locked) and an old save without repair state (also stopped/locked).

Related: [world-object boxes/mill](../WorldObjects/README.md), [bootstrap/persistence](../Base%20Systems/README.md), [TWN](../TheWayNorth/README.md).
