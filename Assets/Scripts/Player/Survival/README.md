# Player survival — system map

[Player overview](../README.md). Energy/diet/sleep and game-minute temperature/wetness simulation.

## Ownership and flow

- `PlayerEnergyManager`: reactive current energy, maximum energy, daily nutrient totals, and sleep bookkeeping. Implements `IEnergyUser`; spending delegates to energy depletion and recovery caps at maximum.
- `Diet`: food contract and nutrient accumulation (each daily category caps at its required amount), averaged nutrient recovery ratio, messages, and daily reset. Food item scripts call it; it does not own a separate save state.
- `SleepQuality`: temperature-based recovery ratios, wake hours, messages, and a late-curfew penalty. Sleep and diet each contribute 50% of maximum energy before their respective ratios.
- `PlayerEnergyManager.Sleep`: instantly tries to match dry temperature to ambient, records return-scene name and sleep time, then loads the sleep scene. In Bootstrapper standalone mode it only refills energy locally: no scene transition, clock/diet reset, or overnight bookkeeping.
- `Assets/Scripts/Base Systems/SleepMenu.cs` owns the actual overnight routine: marks sleeping, pauses clock, computes recovery, waits for narration, resets diet, replaces current energy, emits `PlayerSlept`, skips to next morning, resumes clock, clears sleeping, and returns to `SceneOnAwake`. This orchestration remains outside Player.
- `PlayerTemperatureManager`: `HeatSensitive` ambient input plus dry/actual temperatures. Game-minute ticks shift dry temperature one step toward ambient after 60 minutes when heat sources exist and the player is awake. Wetness normally makes actual temperature one step colder, with Freezing as the floor. Reactive changes drive narration and timing resets.
- `PlayerDryingManager`: weather/scene-driven Wet/Dry/Drying/Wetting state machine. Heavy rain outdoors starts wetting (30 game minutes); shelter/no rain starts drying. Drying accumulates temperature-dependent points to 720. Sleeping suspends wetting/drying ticks. Scene load reevaluates after one frame.

## Wiring and invariants

- Energy, temperature, and drying require each other on the player; energy also requires `PlayerSceneData`. Their existing mutual dependency/lifecycle structure is unchanged by folder organization.
- Temperature/drying subscribe to `GameClock` and reactive inputs on enable and unsubscribe on disable. Ambient heat comes from `HeatSensitive`; rain comes from `WorldState.RainState`.
- Energy maximum and sleep destination live on `Assets/Core/Player/Player.prefab`; drying uses a configured outdoor scene key. Temperature/drying durations and sleep/diet tables currently live in code.
- Sleep is a loading destination (`[RequireSceneInBuild]`); drying's outdoor scene is lookup-only. See [scene validation](../../Scene/README.md).
- Energy permission APIs differ intentionally in current code: `CanSpend(amount)` checks the full amount; `IsSufficientEnergyAvailable(...)` only requires a non-null action and positive energy. Depletion can consume a last partial balance. Do not silently make these equivalent during cleanup.
- Drying/Wet count as wet; Dry/Wetting count as not yet wet. State changes reset wetting/drying counters.

## Persistence

| Saveable ID | Payload |
| --- | --- |
| `PlayerEnergy` | Current/max energy, three daily nutrient totals, sleeping flag, last sleep time |
| `PlayerTemperature` | Actual/dry temperature enum values and ambient-adjustment counter |
| `PlayerWetness` | Wetness enum, wet flag, drying points, wetting counter |

Reset restores full energy/zero diet/not sleeping, Normal dry/actual temperature, and Dry/false wetness with zero counters. Energy reset currently leaves last sleep time unchanged. Enum integers are persisted; preserve their meanings. Reactive restore can fire normal listeners; assignment order matters.

## Verification

- Spend with full, partial, and zero energy; recover past maximum. Check both full-cost and positive-energy permission paths.
- Eat different nutrients, save/reload, and sleep before/after curfew at different temperatures. Verify morning energy, diet reset, clock resume, and return scene.
- Enter heavy rain, wait 30 game minutes, move to shelter, and compare drying at hot/cold temperatures. Verify wet/dry affects actual temperature and sleeping suspends simulation.
- Save/reload partway through wetting, drying, and ambient adjustment; disable/re-enable components and confirm no duplicate ticks/messages.
