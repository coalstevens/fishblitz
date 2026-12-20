# Player core — system map

[← Player overview](../README.md)

Three responsibilities grouped together: action state, health, and scene/spawn data. Movement and scene loading live elsewhere.

## Ownership

| Component | Owns |
| --- | --- |
| `PlayerState` | Tracks what the player is doing (e.g. Idle, Birding, Fishing) and answers what that state allows (`CanMove`, `CanInteract`, `CanCrouch`). |
| `PlayerHealth` | Damage consequences, invulnerability, load-drop protection, respawn requests |
| `PlayerSceneData` | Saved position/scene key and pending-spawn handoff |

API: `PlayerState.Instance.Current.Value` reads the state; `PlayerState.Instance.CanMove()` (likewise `CanInteract`, `CanCrouch`, `CanUseItem`) checks what it allows.

## Connections

```text
Action controllers → PlayerState → gameplay checks + animation/sound
Combat hits → health → drop load OR lose health → respawn request
Scene-changing caller → pending spawn → PlayerMovement.Start positions player
```

- [Movement](../Movement/README.md): locomotion, running flag, pending-spawn consumption.
- [Interaction](../Interaction/README.md): carried loads and wheelbarrows.
- [Presentation](../Presentation/README.md): animation, damage-flash sprite selection, sound.
- [Combat damage](../../Combat/Damage/README.md): hit detection and knockback.
- [Scene](../../Scene/README.md): loading and destination validation.

## Non-obvious rules

- Use `TransitionTo`, not direct state writes; leaving BowCharging aborts the same player's child weapon charge. `Diving` is appended to the enum (existing values preserved), starts only from Idle/Crouched/BowCharging/ThrowCharging (hand-carrying allowed, wheelbarrow blocked), and blocks ordinary movement, crouching, interactions and item use; [movement](../Movement/README.md) owns its timed motor override. Diving grants no invulnerability; normal hit/scene protection remains independent of dodge state. Death/health disable/encounter reset clear dive state and cooldown.
- `ThrowCharging` is appended after Diving; it permits loaded movement and diving but blocks inventory item use, interactions and crouching. `UseItemInput` owns its tap/hold timer and shared bow-cone focus, canceling on interruption without consuming the carried item. [Carrying](../Interaction/README.md) owns the stack; projectile payload owns a thrown record only after launch.
- Animation still schedules action resets after pickup and celebration. `UseItemInput` owns chopping: enters Axing, applies one final-frame impact at 0.480s, returns to Idle at 0.550s. State interruption, health change, input deactivation or component disable cancels pending impact; cancellation only resets Idle while still Axing.
- Idle is the neutral action state, including while walking. `IsRunning` means permitted movement input, not physical velocity.
- Every accepted positive hit emits `PlayerHealth.HitTaken` under its reentrancy guard, before drop/health consequences. `PlayerState.InterruptOnHit` returns Fishing/Catching/Birding/BowCharging/ThrowCharging to Idle; crouch/dive remain unchanged. FishingGame and BirdingGame subscribe to state changes to hide/cancel immediately. PlayerAimProvider also cancels movement-enabled bows (which can remain Idle) and reserves a held UseItem press until release. Invulnerable/invalid hits do not interrupt; successful load-absorbed hits do. **Tools → Player → Run Focus Interruption Checks** covers accepted/invulnerable/reentrant hits, focused states, fishing/binocular cleanup and aiming's release latch.
- A successful hand/wheelbarrow load drop absorbs damage but grants no invulnerability or cyan tint: the next hit can immediately drop another item or hurt the player. A synchronous reentrancy guard prevents nested hits during drop notifications only. A blocked drop instead loses health. Only health-loss hits grant post-hit protection with brief red flashes over a subtle cyan tint. Health's LateUpdate follows the animator's selected sprite, preserves base colors/alpha, and restores colors on expiry, sprite swap, disable, or encounter reset. Diving grants no cyan tint and does not grant or clear post-hit invulnerability; health-loss hits during a dive still flash red/cyan normally. Scene-granted invulnerability alone does not tint the player. Tune `_invulnerabilityTint` on the player health prefab component. Crouching grants no damage protection or opacity cue; only hit-earned protection drives the color pass. See [presentation](../Presentation/README.md) for cue eligibility and checks.
- `PlayerScene` saves position/scene key. Pending spawn and staged respawn health are transient; action state and health have no save payload. Ordinary named arrivals are resolved by `SceneArrival` and reapplied under the scene fade after Start/global restoration, including body/motor reset; `PlayerMovement.Start` still consumes coordinate/TWN pending positions. Scene-data reset is a no-op. Editor direct Play launches in configured TWN scenes apply a one-shot entrance/origin fallback after startup restoration; [TWN](../../TheWayNorth/README.md) owns that editor-only override, not normal movement/transition spawn consumption.
- Health re-enable starts a fresh lifecycle: maximum health unless explicitly staged by `RespawnAtDeathPosition()`.
- Bootstrapper standalone mode restores full health in place instead of requesting campaign respawn (also for `RespawnAtDeathPosition`). A scene-owned death override still takes priority. See [bootstrap/persistence](../../Base%20Systems/README.md).
- A scene-owned `PlayerHealth.DeathOverride` can replace campaign respawn; its owner must clear it on cleanup. `ResetForEncounter` clears death/flash/invulnerability coroutines and restores full health, or a scene-supplied optional health value without modifying prefab maximum health (TargetRange: 10). [TargetRange simulation](../../Combat/Simulation/README.md) uses these for local retries; normal campaign behavior is unchanged when no override is assigned.

Wiring/tuning: `Assets/Core/Player/Player.prefab`. Check damage/drop behavior and death/spawn handoffs when changing these connections.
