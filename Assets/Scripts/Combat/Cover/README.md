# Arena obstacles (formerly cover)

[← Combat](../README.md)

Crouch-based cover protection has been removed. There is no cover registration, directional protection query, projectile-protection interface, opacity cue, or cover-grace AI behavior.

- The legacy `Cover.prefab` and its TargetRange scene instance/spawning have been removed. This map retains the shared rules for other authored low/tall obstacles.
- Low obstacles block grounded actors; ordinary arrows still pass over them. Tall obstacles/world borders stop arrows through `ObstacleQuery`. Thrown objects also stop at low/ground obstacles and restore their carried record nearby.
- `PlayerCrouch` owns posture input only. Its existing animation/shorter hurtbox remain; crouching grants no special hit rejection or invulnerability. Diving likewise grants no invulnerability.
- Basic archers retain firing pressure. Flank archers retain far-side/crossfire movement and body-clear obstacle navigation, without scoring protected angles or waiting for a cover grace period.
- TargetRange scatters enemies and carryable logs, not cover. Placement and cleanup remain [simulation-owned](../Simulation/README.md). General obstacle masks/navigation are unchanged.

## Verification

- **Tools → Combat → Run Target Range Simulation Checks**: crouching remains damage-eligible; diving remains damage-eligible; post-hit/scene invulnerability still works; enemy/log placement succeeds without a cover prefab.
- **Tools → Combat → Run Wedge Bow AI Checks**: body-clear routes/leash, far-side flanking, perception, release/recovery and cleanup.
- Play Mode: crouch beside an obstacle and take incoming arrows—no automatic protection or opacity change. Confirm normal damage during dives, no dodge-only cyan tint, solid movement collisions, ordinary tall-obstacle blocking, thrown-object landing and enemy navigation still work.
