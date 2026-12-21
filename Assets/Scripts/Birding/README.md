# Birds and binoculars — system map

| Owner | Responsibility |
| --- | --- |
| `BirdBrain SM/BirdBrain` + states | Movement/landing decisions, reservations, enabled-bird registry and state notifications. Applies the complete body profile after each state entry, before notifying flock mates. Disable cancels reactions and releases landing/perch occupancy. |
| `BirdContactProfile` | Root solid collider only: grounded, low flight, soaring, perched or sheltered. Owns collider-local water exceptions, destination-only shelter exclusions and explicit steering masks. Never recursively relayers children or changes Rigidbody masks. |
| `NearbyBirdTracker` | Cached proximity samples every 0.2 seconds from enabled birds in the same physics scene. Disabled authored circle retains range/offset/scale, not contacts. Low-flight steering filters species and low-flight/fleeing state; state reactions check compatible species. |
| `BirdObservation` | Stable query-only child collider on layer 11. Grounded/flying/perched birds remain observable independently of body contacts; sheltered/disabled birds do not. |
| `BirdingGame` / `BirdOutliner` | Explicit authored cursor overlap on tagging; authored frame overlap each LateUpdate while binoculars are enabled. Closest untagged candidate wins (entity-ID tie-break). Frame exit/close clears outlines; mask boundary is local x = 0. Queries sync transform-authored geometry before overlap. |
| `BirdMaterialController` | Outline colors and tagged highlight/wipe lock. Observation requests never bypass the lock or require material setup to have finished. Actor disable clears interrupted locks; enable restores the tag subscription. |
| `BirdHitEligibility` + `Hurtbox` + `EnemyHealth` | Independent hit-state flags and ordinary combat health/invulnerability/death. Default hits: grounded + low flight; soaring/perched/sheltered remain opt-in. Birds have no `FactionMember`, so neutral damageability does not enroll them in hostile acquisition. |

```text
Bird state entry → complete body profile → state notification → nearby flock reactions
Enabled bird registry → periodic distance cache → species/state filters → steering
Binocular frame/cursor geometry → observation-only overlaps → outline/tag
Hitbox → Hurtbox → independent bird hit policy + health vulnerability → damage/death
```

## Layers and prefab wiring

- Compact slots: GroundedBird **9**, BirdObservation **11**, Hurtbox **12**, Hitbox **13**, LowFlyingBird **14**, SoaringBird **15**. Full [layer layout](../Base%20Systems/README.md#layer-layout).
- BirdObservation belongs only to bird target colliders. Binocular artwork/HUD and authored query probes use UI **5**; disabled flock-range shapes use Default. Explicit frame/cursor overlaps still filter bird targets, independent of the probe's own layer.
- Terrain tiers remain distinct: GroundBlocker **16** blocks grounded bodies; LowFlightBlocker **17** blocks ground + low flight; FlightAndShotBlocker **18** blocks every flight tier and ordinary shots, including arena walls. Water **4** is the sole swimming/avoidance category. Throw rules remain separate. Grounded/low-flight bodies contact Characters; soaring bodies do not. Flying bodies pass grounded birds.
- Perched/sheltered profiles disable only the root solid collider, never the Rigidbody or actor. Shelter approach ignores only its actual destination's solid shapes, not all obstacles of that height; transition/disable restores those pairs.
- `Resources/Birds/{Songbird,Waterfowl,Raptor}.prefab` retain authored solid geometry and disabled View Distance circles. Nested `Assets/Core/BirdTargets.prefab` supplies separate observation/hurtbox shapes scaled/offset to match each bird. Root health uses existing EnemyHealth defaults (2 HP, 1.5-second invulnerability); no new loot, persistent health/death record or acquisition faction.
- Shared `Combat/Enemies/SteeringForces` filters triggers inside its cast, considers the nearest remaining solid, and accepts the caller's physics scene. Coincident flock mates cannot divide separation by zero.
- Frightening remains unfinished (`FrightenBird` early return); this work does not repair it or its detector.
- `BirdBrain` checks its scene-local `SceneBounds` for world exit and retains the existing teleport-to-spawn behavior. No physics region collider or global World-tag lookup. `BirdSpawner` still chooses authored tilemap points outside the camera; its unused world-collider dependency is removed. [Scene extents](../Base%20Systems/README.md#scene-extents-not-physics).
- Spawning/session persistence remains with `BirdSpawner` / `BirdSceneSaveManager`; health is per spawned actor, not additional save state. [Combat damage](../Combat/Damage/README.md).

## Verification

**Tools → Birding → Run Layer and Detection Checks** (`Assets/Editor/BirdLayerChecks.cs`): disposable preview scene with isolated physics; fixed slots/matrix/tiers and actual body contacts, all prefab geometry, repeated profile mappings, swimmer cleanup, event ordering, destination-only shelter exclusion, registry range/disable, observation vs hit eligibility, nearest untagged selection/misses, outline exit/close/lock and trigger-safe steering. Never saves scenes/assets/campaign data.

Play Mode: ground/low/soaring contacts against all three terrain tiers and player; land on a perch and in shelter, then leave; tagged highlight/wipe while panning/closing binoculars; flock after disable/death; grounded/low-flight projectile hits without birds becoming enemy acquisition targets. Profile actual bird counts before introducing spatial partitioning.
