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

- Use `TransitionTo`, not direct state writes; leaving BowCharging aborts the weapon charge.
- Animation still schedules action resets after pickup, chopping, and celebration.
- Idle is the neutral action state, including while walking. `IsRunning` means permitted movement input, not physical velocity.
- A successful load drop absorbs damage; a blocked drop does not.
- `PlayerScene` saves position/scene key. Pending spawn and staged respawn health are transient; action state and health have no save payload. Scene-data reset is a no-op.
- Health re-enable starts a fresh lifecycle: maximum health unless explicitly staged by `RespawnAtDeathPosition()`.

Wiring/tuning: `Assets/Core/Player/Player.prefab`. Check damage/drop behavior and death/spawn handoffs when changing these connections.
