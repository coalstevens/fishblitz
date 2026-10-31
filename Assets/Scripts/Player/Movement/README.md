# Player movement — system map

[Player overview](../README.md). Input/facing and locomotion intent; shared physics belongs to [Combat](../../Combat/README.md#actor-movement-and-physics).

## Ownership and flow

- `PlayerMovement`: caches `OnMove` input; Update publishes input-based `IsRunning` and facing when movement is allowed. When idle in BowCharging, mouse position chooses left/right facing.
- Each FixedUpdate selects hand-carry or wheelbarrow settings, calculates load/strength modifiers, and submits desired velocity/driving force to `PhysicsMovementMotor2D`. Restricted states or no input request zero velocity with bounded braking, leaving the actor pushable.
- Desired velocity is normalized input times current speed. Movement does not write Rigidbody velocity, clamp external impacts, or apply wind modifiers. Wind only affects environmental visuals/particles/audio.
- `PlayerMovementData`: base speeds, driving/braking limits, separate full-load speed/force multipliers for carrying and wheelbarrows, and load interpolation helpers/validation. Force limits are authored in Newtons.
- `PlayerCrouch`: subscribes to the PlayerInput `Crouch` action. Starts crouch only when capabilities permit; cancel returns to Default only if still Crouched.
- `CompassDirection` remains declared in `PlayerMovement.cs`; consumers include targeting and animation.

## Load and strength invariants

- Load is `WeightyObjectStack.CurrentWeight / Capacity`, not object count.
- Multiplier = `1 - load * (1 - fullLoadMultiplier) * strengthPenaltyScale`.
- Positive full-load endpoints guarantee positive desired speed/driving force without clamps; assertions validate capacity/load/configuration. Braking is independent of carrying weight and strength. Actual physical velocity can still reach zero against obstacles.
- Empty loads retain their base speed/force at every strength level. Strength benefits movement twice: higher capacity lowers the same weight's load fraction; its curve additionally reduces penalties.
- [Interaction](../Interaction/README.md) owns stacks, strength progression/capacity, and the penalty curve. Modifiers are derived each physics tick, never persisted.

## Wiring and lifecycle

- `Assets/Core/Player/Player.prefab`: dynamic Rigidbody2D, shared motor, movement, core state/scene data, carry, wheelbarrow, and strength. Serialized movement tuning: `Assets/Core/Player/PlayerMovementData.asset`.
- Strength/carry capacity initialization completes before the first movement physics tick. Held and parked wheelbarrow capacities must agree.
- Start consumes a pending spawn from `PlayerSceneData`; see [Core](../Core/README.md).
- `StopMovement()` clears input and invokes motor `HardStop`, clearing intent/body velocity. The tutorial experiment uses it at initialization/completion. Merely disabling movement clears input and leaves natural motor braking; disabling input alone is not an immediate physics stop.
- Crouch requires PlayerInput and a named `Crouch` action; callbacks are paired on enable/disable. Movement/crouch have no save payloads.

## Tuning and verification

- Current full-load defaults before strength: carrying 70% speed/60% force; wheelbarrow 80% speed/70% force. Current strength curve runs from 1 at level 0 to 0.5 at level 5, making highest-level full-load values 85%/80% and 90%/85% respectively.
- Run **Tools → Combat → Check Physics Movement** for motor/prefab checks, load interpolation, positive outputs across valid weights/strength levels, unchanged empty-load movement, and matching wheelbarrow capacities.
- Play Mode: walk/release/reverse, diagonal input, crouch/release, restricted actions, bow facing, hand-carry/full wheelbarrow, and pushing/being hit. External impulses must decay rather than disappear in one tick.
- Level up and save/restore: capacity and movement penalties update immediately. Verify explicit tutorial stops remain immediate.
