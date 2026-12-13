# Enemies and traps — system map

Actor behavior and health; shared weapon aiming lives in [Weapons](../Weapons/README.md).

## Behaviors

- `FlyingChaser`: wanders until shared `EnemyAimProvider` perception sees a hostile, then approaches sampled observations with a small tangential bias near the target. Tracks known visible targets across the arena; when occluded, pursues the last-seen position for 12 seconds, waits if it reaches that point, then returns to wandering. Nonlethal damage calls perception `Alert` to search at tracking range, still requiring sight. Avoidance modifies motor intent against tall geometry/world borders only; low cover stays flyable. `FlyingChaserMovementData` owns motor settings, wander/chase speeds and force caps, plus committed fly-by/recovery tuning. Contact damage stays on `ContactHitbox`, with ordinary physical pushing rather than extra scripted knockback. Disable removes health/hit subscriptions and disables contact damage; whole-actor disable also clears perception/alert memory.
- `SteeringForces`: movement helpers for seeking, wandering, avoidance, and flocking; also used outside combat.
- `CannonTrap`: fires at a fixed interval in an authored direction, also directly through `ProjectileEmitter`.
- `EnemyHealth`: implements `IDamageable`, owns health and temporary invulnerability, and destroys the actor on death. Disabled/dead actors reject hits; invulnerability is claimed before health notifications. Disable stops health coroutines and clears invulnerability; enable resets health.

## Wiring and change points

- Archer prefabs/tuning live in `Assets/Combat/Enemies/Archers/`; chaser prefab/tuning in `Assets/Combat/Enemies/Chasers/`. Chaser/archer detection and tracking ranges live on `EnemyAimProvider`; spatial behavior and firing cadence remain on behavior components. The old SingleShot/SpreadShot/ParallellShot prefabs, pattern-firing controller and movement data were removed.
- `FlyingChaser` requires a rigidbody, enemy health, `FactionMember` and `EnemyAimProvider` (tactical, perception-only: no bow/weapon runtime). `FlyingChaserEnemy.prefab` uses the archers' simple sprite in orange at half scale: a 0.5 × 0.5 world-space solid box and matching trigger hurtbox; its contact trigger is slightly larger (0.55 × 0.55). Health is 2 HP; the FlyingEnemy layer and original contact damage/wander/pursuit tuning are retained; fly-by attacks add separate speed/force settings. The controller's inspector-assigned `_contactHitbox` must reference its child attack component. Its solid collider explicitly includes WorldBorder collisions (the global FlyingEnemy/WorldBorder pair is disabled), keeping it inside the simulation while still flying over low cover. Faction membership participates in shared hostile-target lookup; defensive colliders use `Hurtbox`.
- `BasicBowEnemy.prefab` (renamed from WedgeBowEnemy, preserving its GUID) and `FlankBowEnemy.prefab` use the shared tactical controller described below, `EnemyAimProvider`, and `WeaponWielder`, not the pattern-firing controller. It owns health and a child hurtbox; TargetRange retains its existing scene-added health via its removed-prefab-health override. Shared charge/aim changes belong in `../Weapons/`.
- Health/death behavior: `EnemyHealth`. Shared hit filtering and knockback: `../Damage/`. Body/motor invariants and tuning: [Combat](../README.md#actor-movement-and-physics).

## Chaser committed fly-by

```text
Wander → observed target → Chase → within 6 units: predict movement, lock strike point + direction
  → Charge (no target steering) → miss: fly 8 units past locked point → Recover/arc 2.75s
  → actual ContactHitbox.OnHit: Recover/arc 1s
  → resume chase / wander after recovery
```

- Lunge aim leads the last visible velocity by estimated travel time plus observation age, capped at **0.3 seconds / 1.5 units**. Only the initial strike point changes: no mid-charge homing, no hidden-motion extrapolation, and no lead for stationary targets. Velocity is sampled by `EnemyAimProvider` only with sight; the chaser never reads live player input or velocity itself. Overshoot starts beyond the predicted strike point.
- Fly-by speed is 14 units/s with drive force 18; regular pursuit is unchanged. A 2.5-second charge timeout prevents grinding against tall geometry or arena borders. Obstacle avoidance remains active; hidden/player movement never bends a committed attack back toward the target.
- Recovery disables the attack component (not the solid body/hurtbox) and ignores target reacquisition/damage alerts until its timer ends. The first 0.6s coast/brake with force 3, then the remaining recovery curves sideways at speed 4/force 6 around the locked observation, softly maintaining a 9-unit radius. This changes the next attack angle instead of reversing down the same line. A clockwise/counterclockwise sign is picked once on enable, never flipped per decision. Visible-target approach adds up to 0.3 tangential bias inside 18 units; hidden-position investigation and committed charges stay direct. Impacts and overshoot momentum are not zeroed. Charge, miss/hit recovery, memory and subscriptions reset on disable/re-enable.
- `ChaserMovementData.asset` owns range, charge speed/force, lead horizon/distance cap, overshoot distance, safety timeout, miss/hit delay, recovery coast/braking, orbit radius/speed/force and approach-sideways weight. The child `ContactHitbox` owns damage and reports only successful hits; rejected invulnerable contacts count as misses.

## Wedge bow tactical opponent

```text
EnemyAimProvider observations → WedgeBowEnemyController
  → acquire / reposition / settle / draw / recover
  → PhysicsMovementMotor2D velocity intent
  → aim + attack intent → WeaponWielder → ShotFired → recovery
```

| Owner | Responsibility |
| --- | --- |
| `WedgeBowEnemyController` | State, limited-rate aiming, pre-release aim commitment, recovery, bounded retreats, last-seen investigation, home leash, motor configuration |
| `EnemyAimProvider` | Visible hostile acquisition, sticky visible target, periodic observations; hidden motion never updates memory |
| `EnemyTacticalNavigation` | Bounded visibility graph, shortest reachable routes, full box-footprint sweeps against movement geometry |
| `EnemyFiringPosition` | Optional authored positions and directed connections; put reciprocal links on return routes |
| `EnemyPositionCoordinator` | Same-scene/faction/visible-target destination penalties, angle separation, simultaneous-flanker limit |
| `BasicBowEnemyData.asset` / `FlankBowEnemyData.asset` | Shared `WedgeBowEnemyData` schema: movement, timing, range, memory, group pressure, obstacle masks and `EnableFlanking` |
| `EnemyWedgeBow.asset` | Enemy-only ammo/charge/spread/cadence; player bow is unchanged |

- **BasicBowEnemy** (red) holds firing pressure: `EnableFlanking = false` disables far-side/crossfire repositioning, but keeps approach, bounded retreats and last-seen investigation. After first sight within 24 units, it can track that known visible target out to 80 units and pursue across the arena (80-unit spawn leash, 12-second last-seen memory). Occlusion never reveals new positions; it investigates the last observation and returns home after memory expires. Disable forgets acquisition. **FlankBowEnemy** (purple) proactively crosses to the player's left side, even with an already-clear shot. `FlankDirection` is world-space left, `FlankDistance` is 6; this is encounter orientation, not the player's sprite facing. It uses a 5-unit target exclusion radius to bypass rather than rush straight through the player. Both have 9 HP and share `WedgeBowEnemyController`, navigation, health and the enemy bow; there is no duplicated combat brain.
- Both archers detect visible hostiles within 24 units; tactical preferred range is 14 and approach threshold is 22 (minimum retreat range remains 4). Initial detection and known-target tracking ranges belong to the aim-provider prefab component; tactical ranges belong to WedgeBowEnemyData. The maximum range is an approach threshold, not a strict firing cutoff.
- Low obstacles remain visible and block grounded navigation, but no longer protect crouched targets. There is no protected-angle scoring or cover-grace timer; flank archers reposition for far-side/crossfire goals, basic archers keep firing pressure. Tall shot blockers still affect visibility and firing-position scores.
- `WedgeBowEnemyController` accepts any same-object `Collider2D` attached to its Rigidbody2D, not just a box. Author exactly one enabled, non-trigger body collider on the root (hurtboxes stay on children); Unity cannot auto-add the abstract Collider2D type. Navigation conservatively sweeps its cached world-space bounding box, including collider offset: capsules/circles work, but paths may reject gaps their true shapes fit through. Body shape/size are sampled at initialization, not updated during play. Geometry checks cover box and offset capsule bodies.
- Drawing tracks only sampled observations at a bounded angular speed; the final aim point locks before release. The optional `IAIWeaponControl` gate delays the shared runtime's focused auto-shot. Actual `ShotFired`, not charge cancellation, starts post-shot recovery.
- Approach/retreat/investigation navigation includes local samples up to six units from the actor, plus optional scene-authored positions inside its spawn-centered leash. Flank moves instead use bounded A* (2-unit grid, at most 2048 expansions) from the actor to a far-side goal, with 12 units of detour space and full body/target-clearance checks. A reachable nearby far-side point can substitute for a blocked ideal goal. Both archetypes use an 80-unit leash and 12-second observation memory. Flank data uses a 45-second movement timeout for its long bypass; basic pursuit keeps short local moves with a 5-second timeout. Every route segment is swept; static navigation masks exclude actors and enclosing `World` bounds. Temporary actor blockage uses progress timeout. This is bounded encounter navigation, not general level pathfinding; routes outside the search bounds can fail. Local connectors can join authored nodes within 4.1 units; explicit authored-to-authored links can be longer if unobstructed.
- Destinations remain reserved while moving. Replanning waits for commitment except blocked segments; timeout, stuck detection and meaningful observed target movement end a move. No repeated per-frame flank reversal. Recovery is also applied after movement/cancellation.
- Retreats are capped while crowded; sufficient regained distance resets the count. The leash bounds all chosen destinations. Crossfire is a soft preference, not a guarantee; one default flanker leaves other archers holding pressure. Initial/recovery timing jitter avoids identical attack cycles.
- Disable releases coordination, cancels charge, and leaves the aim adapter passive rather than restoring turret behavior. Runtime tactical state is not saved.

### Verification

- Outside Play Mode: **Tools → Combat → Run Wedge Bow AI Checks** (`Assets/Editor/Combat/WedgeBowEnemyChecks.cs`). Disposable isolated physics scene; checks obstacle geometry, body-clear local routes/leash, perception memory, release gate, recovery and unregister behavior. No test package required.
- TargetRange level 5 is two flying contact chasers. Simulation checks cover its half-size sprite/body/hurtbox, contact trigger, damage alert, persistent visible tracking, occluded memory, bounded lateral-movement prediction with stationary/hidden cases, locked fly-by direction, overshoot, miss/hit recovery and damage gating, blocked-charge timeout, impact preservation and disable cleanup. Play Mode: start on 5, approach to alert it, run left and over low cover, and check contact damage, arrow hits, tall-geometry avoidance and death/retry/win. Sidestep inside 6 units: it should fly well past the old position, coast then curve sideways harmlessly, and re-approach from a new angle after recovery. Verify several consecutive dodges do not produce straight back-and-forth attacks; check circling near borders/tall geometry in a suitable obstacle scene. Compare a successful hit's shorter recovery and a wall-blocked miss.
- TargetRange uses explicit basic/flank/chaser compositions via the [combat simulation](../Simulation/README.md); tune wave counts there, shared archer behavior here. AI checks also verify only the flank archetype seeks the visible target's far side.
- Play Mode, TargetRange level 3: after acquiring the player, the purple archer should take a wide route from the right to the player's left, keeping its bypass even after finding a clear shot. Verify routes around logs and the left boundary; use an obstacle scene for tall-geometry detours. Move around low obstacles; the archer should navigate to the far side rather than merely shuffle nearby. Watch route commitment; crouching does not affect shot eligibility or flank decisions. Peek after firing; verify recovery. Rush repeatedly; verify bounded retreats and catchability. Hide behind tall geometry; verify last-seen investigation then return home.
- Play Mode, basic archer: get spotted, then retreat left beyond the original 24-unit detection range and 14-unit spawn leash. It should follow while retaining ranged spacing. Break sight behind tall geometry: only last-seen pursuit, no hidden motion tracking; peek beyond 24 units to reacquire. AI checks cover these acquisition/tracking/leash/reset distinctions.
- Duplicate the enemy with nearby starting positions: verify staggered shots, separation, one flanker at a time, and cleanup on disable/death. Push enemies mid-draw/move; velocity must not snap. Block a route; it must abandon rather than grind forever.
- Select an enemy for leash/range, remembered target, observed-target line, route/reservation, and locked-aim gizmos. `State` is available to debuggers. Tune feel and profile navigation with the intended encounter enemy count.
