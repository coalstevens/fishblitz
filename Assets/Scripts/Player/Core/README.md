# Player core — system map

[Player overview](../README.md). Shared action state, scene/spawn state, and player health.

## Ownership and flow

- `PlayerStateController`: reactive `PlayerState` and `IsRunning`, guarded `TransitionTo`, and reset to `Default`. Exiting `BowCharging` aborts the current `WeaponWielder` charge. Transition side effects should go through this API rather than writing the reactive state directly.
- `PlayerStateCapabilities`: shared movement, interaction, crouch, bow-charge, and item-use predicates. Movement is permitted in Default/Birding/BowCharging/Barrowing; Interact and crouch entry require Default. Item-use has its own exclusion list, not simply the inverse of movement permission.
- `PlayerSceneData`: position/scene persistence plus static pending-spawn handoff. Scene-changing callers set `PendingSpawnPosition`/`HasPendingSpawn`; `PlayerMovement.Start` consumes it once and updates `SceneSpawnPosition`.
- `PlayerHealth`: `IDamageable` implementation. Rejects damage while disabled, dead, or invulnerable; claims invulnerability before drop/health notifications. First tries to absorb a hit by dropping carried load (hand-carry takes priority over wheelbarrow), then reduces health if no drop succeeds. Losing health flashes the active sprite; lethal damage initiates respawn once.
- Death sets the configured pending spawn and calls `LevelChanger`. `RespawnAtDeathPosition` additionally stages current health in static fields for the next health lifecycle.

## Wiring and invariants

- Core components live on `Assets/Core/Player/Player.prefab`. Health requires carry/wheelbarrow and looks up the child animation controller for flash renderers.
- Health tuning and respawn destination/position are serialized on the prefab. `_respawnScene` is `[RequireSceneInBuild]`; see [scene validation](../../Scene/README.md).
- Disable stops health coroutines, clears temporary invulnerability, and restores interrupted flash colors. Enable clears death state and initializes health from the staged respawn value or configured maximum.
- Action completion is not wholly owned here: [animation](../Presentation/README.md) schedules resets after pickup, chopping, and celebration; other feature controllers also drive transitions.
- `IsRunning` reflects allowed movement input, not actual displacement. Do not use it as physical-speed telemetry.
- Shared hit eligibility/knockback belongs to [Combat damage](../../Combat/Damage/README.md), not player health.

## Persistence

- `PlayerScene` saves world XYZ and `SceneOnAwake`; restore updates transform, spawn position, and scene key. Its `ResetState()` is currently a no-op.
- Pending spawn and staged respawn health are transient static handoffs, not serialized save fields.
- Action state/running and `PlayerHealth` are not `ISaveable` components. Health enable initializes a new lifecycle; do not assume normal save restore supplies health.

## Verification

- Check state-gated movement/Interact/crouch and bow-charge cancellation on state exit.
- Hit while carrying, holding a loaded wheelbarrow, and empty-handed; also block available drop tiles to exercise health loss.
- Repeated overlapping hits respect invulnerability; lethal multi-collider hits transition once. Disable during a flash and re-enable: no stale color, invulnerability, or death flag.
- Restore a saved position and enter through a pending-spawn transition; confirm the handoff is consumed once. Verify death and explicit respawn destinations/health behavior separately.
