# Player movement — system map

[← Player overview](../README.md)

Turns movement input into facing, running state, and movement requests. The shared physics motor—not this controller—moves the Rigidbody and handles resistance to pushes/impacts.

## Ownership

| Component | Owns |
| --- | --- |
| `PlayerMovement` | Reads movement input, chooses facing, publishes running state, and requests movement based on action state and carried load. Also owns Dive input, direction-locked dive timing/cooldown and motor requests; positions the player on pending-spawn arrival. |
| `PlayerMovementData` | Sole player controller tuning: walking/wheelbarrow speeds, driving/braking forces, velocity gain, and full-load penalties. |
| `PlayerCrouch` | Owns crouch input and player-side projectile protection; reads posture from PlayerState and proximity from the Rigidbody position. |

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
Projectile hit → PlayerCrouch → CoverObject geometry → accept hit or pass overhead
```

- [Core](../Core/README.md): owns action permissions and pending-spawn data.
- [Interaction](../Interaction/README.md): owns hand/wheelbarrow stacks, strength, and carry capacity.
- [Combat physics](../../Combat/README.md#actor-movement-and-physics): owns the shared motor and body setup.
- [Presentation](../Presentation/README.md) / [Tooltips](../Tooltips/README.md): consume movement state/input for visuals, sound, and hints.

## Non-obvious rules

- **Dive is a separate action, not crouching.** `Player/Dive` (Space) starts from Idle/Crouched/BowCharging/ThrowCharging, including hand-carried loads but not wheelbarrows; leaving BowCharging cancels the local weapon charge. Current movement input chooses direction, otherwise facing does. Direction stays locked; attacks/interactions/crouch are blocked. `PlayerMovementData` owns duration (0.2625s), recovery after completion (0.5s), speed (10 units/s) and force limit (100N). FixedUpdate submits dive intent through the same motor; walls/collisions remain physical, and ending brakes normally instead of zeroing velocity. Dive time is physics-tick quantized. Crouch art is reused, but cover queries remain Crouched-only. Health reads `IsDiving` independently of post-hit/scene invulnerability and applies the same cyan protection tint during the dive. Menu/input deactivation, external state changes, death, disable, encounter reset and tutorial hard stops remove protection; disable/reset/hard stop also clear cooldown. No dive state is saved.
- **Crouching is not invulnerability.** [Cover](../../Combat/Cover/README.md) protects against straight projectiles only when their actual path crosses nearby active cover. Melee and exposed-side shots still hit. Release/disable clears Crouched only; starting a bow charge exposes the player, and charging prevents re-crouching. The player prefab enables crouch; input is Left Shift. `HasCoverProtection` supplies a presentation-only hint: crouched and protected from all visible same-physics-scene archers targeting this player, with at least one threat required. Health uses it for reduced opacity; actual projectile eligibility remains path-specific.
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

**Tools → Combat → Run Target Range Simulation Checks** checks the Dive/Space binding, tuning validity, preserved enum values, state eligibility/action gates and encounter-reset cleanup. Physics, damage immunity and animation still require Play Mode.

In Play Mode, check Space while moving/stationary/crouched/charging; locked direction, crouch visuals, bullet/contact immunity for the whole dive, normal damage afterward, wall blocking, cooldown, roll while carrying without changing the stack, no roll while wheelbarrowing, throw-charge cancellation without consuming an object, no firing/reload attempts during dive, menu interruption and death/retry cleanup. Check overlaps with post-hit invulnerability (neither protection should cancel the other). Also check release/reverse, crouch, bow facing, full hand/wheelbarrow loads, pushes/impacts, and tutorial hard stops. Level-ups and save restore should immediately affect load penalties.
