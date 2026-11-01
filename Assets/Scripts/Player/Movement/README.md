# Player movement — system map

[← Player overview](../README.md)

Turns movement input into facing, running state, and movement requests. The shared physics motor—not this controller—moves the Rigidbody and handles resistance to pushes/impacts.

## Ownership

| Component | Owns |
| --- | --- |
| `PlayerMovement` | Reads movement input, chooses facing, publishes running state, and requests movement based on action state and carried load. Also positions the player on pending-spawn arrival. |
| `PlayerMovementData` | Sole player controller tuning: walking/wheelbarrow speeds, driving/braking forces, velocity gain, and full-load penalties. |
| `PlayerCrouch` | Starts crouching when allowed; returns to Idle on release only if still Crouched. |

`PhysicsMovementMotor2D` (in Combat) applies forces; `CompassDirection` is declared in `PlayerMovement.cs` and shared with targeting/animation.

## Connections

```text
Movement input + PlayerState permissions + load/strength
                         ↓
                   PlayerMovement
                    ├─ desired velocity + force → motor → Rigidbody
                    └─ facing / running → targeting + animation / sound

Pending spawn → PlayerMovement → player position
Crouch input → PlayerCrouch → PlayerState
```

- [Core](../Core/README.md): owns action permissions and pending-spawn data.
- [Interaction](../Interaction/README.md): owns hand/wheelbarrow stacks, strength, and carry capacity.
- [Combat physics](../../Combat/README.md#actor-movement-and-physics): owns the shared motor and body setup.
- [Presentation](../Presentation/README.md) / [Tooltips](../Tooltips/README.md): consume movement state/input for visuals, sound, and hints.

## Non-obvious rules

- **Input is not physical motion.** `CurrentMotion` is input; `IsRunning` means movement is allowed and input is held. Pushing against a wall can still count as running.
- **Ordinary stops brake; they don't erase impacts.** No input or a restricted state requests braking, leaving the player pushable. `StopMovement()` is the explicit immediate stop used by the tutorial experiment; disabling movement clears input but does not hard-stop the body.
- **Refresh is event-driven.** Wheelbarrow mode, both stack collections/capacities, strength penalty, and data validation invalidate cached parameters. The next physics tick recalculates once against final state; ordinary ticks only submit intent. Hooks are removed on disable; re-enable forces a refresh. `IsCarrying` is not a load dependency.
- **Data owns motor configuration.** `PlayerMovement` has no numeric tuning; its current-value properties are observation only. It resolves `Walking` / `Wheelbarrow` settings from the data, applies load penalties to a copy, and configures the generic motor. The motor retains those settings when requests stop and owns no serialized tuning. Each mode has its own gain. Rigidbody mass/damping remain body configuration.
- **Load means weight relative to capacity, not item count.** Strength helps twice: more capacity lowers the load fraction, and its penalty scale further reduces slowing. Empty loads retain base speed/force; braking is unaffected by load/strength.
- **A full load still permits movement.** Valid tuning keeps desired speed/driving force positive, but obstacles can still stop actual motion. Carrying and wheelbarrowing use separate settings.
- **Facing normally follows input.** With no movement input while BowCharging, the mouse chooses left/right facing instead.
- **Pending spawns are consumed once.** Movement applies the staged position and clears the pending flag. Input, facing, and calculated movement modifiers have no save payload.

## Tuning and checks

Wiring: `Assets/Core/Player/Player.prefab`. Movement tuning: `Assets/Core/Player/PlayerMovementData.asset` (forces in Newtons); strength tuning: `Assets/Core/Player/StrengthData.asset`.

**Tools → Combat → Check Physics Movement** checks motor behavior, load math, reactive load/capacity/strength refresh, lifecycle and retained configuration, and prefab/capacity wiring. In Play Mode, check release/reverse, crouch, bow facing, full hand/wheelbarrow loads, pushes/impacts, and tutorial hard stops. Level-ups and save restore should immediately affect load penalties.
