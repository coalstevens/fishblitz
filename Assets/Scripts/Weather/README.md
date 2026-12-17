# Weather — daylight map

| Owner | Responsibility |
| --- | --- |
| `DaylightSettings` / `Assets/Core/Outside/DaylightSettings.asset` | Shared update cadence, day/night intensity and color, sunrise/sunset windows and gradients, and rain tint. Evaluates fractional game hours without mutable runtime state. |
| `SunLightControl` | Required same-object Light2D; shared settings reference plus local intensity multiplier. Reads GameClock/WorldState, applies evaluated color/intensity, owns temporary fades. |
| `MatchLightWithSun` | Legacy optional follower of the Sun-tagged light's unfaded target/color; currently unwired. |

```text
GameClock minute + WorldState rain → DaylightSettings.Evaluate
    → SunLightControl × local intensity multiplier → Light2D
```

- All ten authored controllers reference the same asset: shared outdoor Sunlight prefab; Outside/WheelBarrow_Test sunlight; SawmillInterior's two windows; AbandonedShed's border/window/ceiling hole; WaterfallCave's border/entrance. All multipliers are 1 at migration; Light2D shapes, placement, sorting and other authored properties are unchanged. Fire/stove lights do not participate.
- Outdoor settings are canonical. Migration deliberately replaces the older indoor twilight gradients and white rain overlays with the shared outdoor gradients/tint. Shared intensities remain day 1 / night 0.08; sunrise 06–10, sunset 18–22, one-game-minute updates.
- Per-light changes belong in the intensity multiplier, not duplicated settings assets. The multiplier affects both day and night. `Intensity` exposes the multiplied, unfaded target for followers; `LightColor` exposes the evaluated color.
- Minute updates align to absolute game minutes, not time since component enable. Rain changes refresh immediately, even during day/night; disable/re-enable unsubscribes/resubscribes and reapplies current settings. Asset edits take effect on the next scheduled update or rain change.
- Fades use scaled real seconds and retain the historical 0.005 fade-out floor. A new fade cancels the old coroutine; minute/weather refreshes do not overwrite an active fade. Fade-in follows the current daylight target if time changes mid-fade. No cycle/fade state is persisted.
- Sunrise/sunset are ordered within one day, not overnight windows. Inspector validation keeps each twilight interval at least one game minute long; evaluation wraps hours at midnight.
- **Tools → Weather → Run Daylight Checks** exercises the shared asset's phase boundaries/midpoints, every game minute, rain tint and midnight wrapping. Play-test outdoor/indoor lights through dawn/day/dusk/night; change rain during day/night; alter one multiplier without affecting others; disable/re-enable; interrupt fade-out/in across clock updates. Menu checks do not open scenes or write assets/saves.

Bootstrap-owned outdoor spawning: [base systems](../Base%20Systems/README.md). Cloud rendering/shadows: [clouds](../../Shaders/Clouds/README.md).
