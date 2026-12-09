# Arena obstacles (formerly cover)

[← Combat](../README.md)

Crouch-based cover protection has been removed. There is no cover registration, directional protection query, projectile-protection interface, opacity cue, or cover-grace AI behavior.

- `Assets/Combat/Cover.prefab` keeps its existing GUID/name, sprite, 1 × 2 solid box (bottom-pivot offset Y = 1), `LowObstacle` layer and static `YDepthSorter`. It is ordinary movement-blocking scenery, not a protection component.
- Low obstacles block grounded actors; ordinary arrows still pass over them. Tall obstacles/world borders stop arrows through `ObstacleQuery`. Thrown objects also stop at low/ground obstacles and restore their carried record nearby.
- `PlayerCrouch` owns posture input only. Its existing animation/shorter hurtbox remain; crouching grants no special hit rejection or invulnerability. Diving still grants its own timed protection.
- Basic archers retain firing pressure. Flank archers retain far-side/crossfire movement and body-clear obstacle navigation, without scoring protected angles or waiting for a cover grace period.
- TargetRange retains scattered physical obstacles and its serialized `Cover` counts / `_coverPrefab` reference for compatibility. Wave placement and cleanup remain [simulation-owned](../Simulation/README.md).

## Verification

- **Tools → Combat → Run Target Range Simulation Checks**: crouching remains damage-eligible; dive and post-hit/scene invulnerability still work independently; obstacle prefab retains a solid collider.
- **Tools → Combat → Run Wedge Bow AI Checks**: body-clear routes/leash, far-side flanking, perception, release/recovery and cleanup.
- Play Mode: crouch beside an obstacle and take incoming arrows—no automatic protection or opacity change. Confirm dive cyan/immunity, solid movement collisions, ordinary tall-obstacle blocking, thrown-object landing and enemy navigation still work.
