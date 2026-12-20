# Player movement — system map

[← Player overview](../README.md)

Turns movement input into facing, running state, and movement requests. The shared physics motor—not this controller—moves the Rigidbody and handles resistance to pushes/impacts.

## Ownership

| Component | Owns |
| --- | --- |
| `PlayerMovement` | Reads movement input, chooses facing, publishes running state, and requests movement based on action state and carried load. Also owns Dive input, direction-locked dive timing/cooldown and motor requests; positions the player on pending-spawn arrival. |
| `PlayerMovementData` | Sole player controller tuning: walking/wheelbarrow speeds, driving/braking forces, velocity gain, and full-load penalties. |
| `PlayerCrouch` | Owns crouch input/posture only; no special projectile protection. |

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

- **Dive is a separate action, not crouching.** `Player/Dive` (Space) starts from Idle/Crouched/BowCharging/ThrowCharging, including hand-carried loads but not wheelbarrows; leaving BowCharging cancels the local weapon charge. Current movement input chooses direction, otherwise facing does. Direction stays locked; attacks/interactions/crouch are blocked. `PlayerMovementData` owns duration (0.2625s), recovery after completion (0.5s), speed (10 units/s) and force limit (100N). FixedUpdate submits dive intent through the same motor; walls/collisions remain physical, and ending brakes normally instead of zeroing velocity. Dive time is physics-tick quantized. Crouch art is reused; crouching itself grants no protection. Diving grants no invulnerability or cyan tint; normal damage/load-drop rules and post-hit/scene protection still apply. Menu/input deactivation, external state changes, death, disable, encounter reset and tutorial hard stops end the dive; disable/reset/hard stop also clear cooldown. No dive state is saved.
- **Crouching is posture only.** Input is Left Shift. The existing crouch sprite/shorter hurtbox remain, but there is no directional cover protection, hit rejection or opacity cue. Release/disable clears Crouched only; starting a bow charge stands the player, and charging prevents re-crouching. The optional child WeaponWielder is resolved through the player hierarchy.
- **Fishing reserves movement input.** Rod charge, bobber cast flight, DriftPhase and TickerPhase use Catching, so the motor brakes the player normally and holds facing. [FishingGame](../../Fishing/README.md) reads Player/Move independently to slide the bobber (A/D or W/S) along the cast-time water axis; input does not change player facing in this restricted state.
- **Input is not physical motion.** `CurrentMotion` is input; `IsRunning` means movement is allowed and input is held. Pushing against a wall can still count as running.
- **Ordinary stops brake; they don't erase impacts.** No input or a restricted state requests braking, leaving the player pushable. `StopMovement()` is the explicit immediate stop used by the tutorial experiment; disabling movement clears input but does not hard-stop the body.
- **Refresh is event-driven.** Wheelbarrow mode, both stack collections/capacities, strength penalty, and data validation invalidate cached parameters. The next physics tick recalculates once against final state; ordinary ticks only submit intent. Hooks are removed on disable; re-enable forces a refresh. `IsCarrying` is not a load dependency.
- **Data owns motor configuration.** `PlayerMovement` has no numeric tuning; its current-value properties are observation only. It resolves `Walking` / `Wheelbarrow` settings from the data, applies load penalties to a copy, and configures the generic motor. The motor retains those settings when requests stop and owns no serialized tuning. Each mode has its own gain. Rigidbody mass/damping remain body configuration.
- **Load means weight relative to capacity, not item count.** Strength helps twice: more capacity lowers the load fraction, and its penalty scale further reduces slowing. Empty loads retain base speed/force; braking is unaffected by load/strength.
- **A full load still permits movement.** Valid tuning keeps desired speed/driving force positive, but obstacles can still stop actual motion. Carrying and wheelbarrowing use separate settings.
- **Facing normally follows input.** With no movement input while BowCharging, the mouse chooses left/right facing instead.
- **Pending spawns are consumed once.** Movement applies the staged position and clears the pending flag. Ordinary named `SceneArrival` requests also reapply their resolved marker under the scene fade after all Start/global restoration, resetting body/motor; that final handoff belongs to [Scene](../../Scene/README.md). Input, facing, and calculated movement modifiers have no save payload.

## Tuning and checks

Wiring: `Assets/Core/Player/Player.prefab`. Movement tuning: `Assets/Core/Player/PlayerMovementData.asset` (forces in Newtons); strength tuning: `Assets/Core/Player/StrengthData.asset`.

**Tools → Combat → Run Target Range Simulation Checks** checks the Dive/Space binding, tuning validity, preserved enum values, state eligibility/action gates and encounter-reset cleanup. Physics, damage immunity and animation still require Play Mode.

In Play Mode, check Space while moving/stationary/crouched/charging; locked direction, crouch visuals, normal bullet/contact damage during and after the dive, no dodge-only cyan tint, wall blocking, cooldown, roll while carrying (a hit still drops the load normally), no roll while wheelbarrowing, throw-charge cancellation without consuming an object, no firing/reload attempts during dive, menu interruption and death/retry cleanup. Check that starting/ending a dive does not grant or cancel post-hit invulnerability. Also check release/reverse, crouch, bow facing, full hand/wheelbarrow loads, pushes/impacts, and tutorial hard stops. Level-ups and save restore should immediately affect load penalties.
