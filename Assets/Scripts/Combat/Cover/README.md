# Cover — system map

[← Combat](../README.md)

Crouching close behind low cover lets ordinary straight projectiles pass overhead. Standing, exposed-side shots, and melee remain dangerous. No sticky cover mode or saved cover state.

## Ownership

| Owner | Responsibility |
| --- | --- |
| `CoverObject` | Solid collider footprint, maximum target-to-edge gap, and enabled-cover lookup scoped to the target's physics scene. |
| `IProjectileProtection` | Optional target-side contract queried only by projectiles; does not alter health vulnerability. |
| `PlayerCrouch` (`../../Player/Movement/`) | Crouch input/state and player protection eligibility; checks current posture, weapon charging, and body position. |
| `Projectile` (`../Projectiles/`) | Supplies the launched hit-collider center and its current center as the straight shot path. Rejects hits on protected targets. |
| `ContactHitbox` (`../Damage/`) | Calls projectile eligibility before damage, knockback, and `OnHit`; rejected hits leave the arrow flying. Melee does not query cover. |

```text
Crouch input → PlayerState.Crouched
Arrow enters hurtbox → faction/vulnerability checks → Projectile.CanHitTarget
  → PlayerCrouch.IsProtectedFromProjectile
  → CoverObject: enabled solid cover crossed by actual path + player near edge?
      protected → no hit consequences; arrow continues
      exposed   → damage + knockback + normal projectile return
```

## Invariants and wiring

- Put `CoverObject` beside exactly one solid `Collider2D` representing the cover footprint. Size/shape belongs to the collider; maximum protection gap belongs to the component (initial default: 0.75 world units).
- Use `LowObstacle` for low cover. Existing collision layers block the player's body but allow projectile hitboxes through. Keep low cover out of projectile obstacle masks; `HighObstacle` remains ordinary shot-blocking geometry.
- `PlayerCrouch` requires `PlayerInput`, `PlayerState`, and `Rigidbody2D` on the same object. The player prefab enables it. Releasing crouch or disabling the component returns Crouched to Idle; disabling never overwrites another action state.
- Protection requires the current Crouched state and no active weapon charge. Starting a player bow charge leaves crouch even for movement-enabled bows. Holding crouch does not automatically re-enter it after attacking; release/press again.
- Cover opacity is a presentation hint, not a new protection rule: `PlayerCrouch.HasCoverProtection` checks cover from every visible same-scene archer currently targeting the player (at least one required). Health multiplies player alpha by 0.75 while eligible, composing with damage tints. Flanking removes the cue; actual arrows still use their own paths and melee remains dangerous.
- Proximity uses the player's Rigidbody position and the collider's nearest edge, not transform-center distance or the shot's entry point. A thick obstacle does not consume the allowed gap.
- `ProtectsAgainst(shotOrigin, shotPosition, targetPosition)` separates actual arrow geometry from player proximity. Cast length is limited to distance travelled and the target's projection onto the shot direction, so cover beyond the target cannot protect it. Merely drawing a line toward the player's center is insufficient.
- Origins or target body positions inside the collider are rejected. Inactive/disabled cover, disabled colliders, and triggers do not protect. Enabled components register/unregister on enable/disable; queries ignore other physics scenes.
- Arrow path endpoints use the hit collider's transformed offset, not the sprite center. Launch resets the origin for every pooled shot; return/external disable clears flight state and payload. Straight flight only: curved/ricocheting arrows would require path history.
- Eligibility is evaluated on projectile entry, matching existing projectile damage behavior. Standing up after an arrow already entered a protected hurtbox does not retroactively hit that same overlap. Later arrows use the new posture.
- This is a hit-time geometry query, not a record of historical cover crossings. Moving/breaking cover before impact changes eligibility. Durability and lob attacks are not implemented. Wedge bow AI uses this same geometry for hypothetical crouched-target firing angles, never to override actual projectile eligibility; see [enemy tactics](../Enemies/README.md#wedge-bow-tactical-opponent).

## Playtest wiring

`Assets/Scenes/TargetRange.unity` now runs the [five-level combat simulation](../Simulation/README.md): random cover and right-side archers, fixed left player spawn, same-layout death retries. Original hand-placed enemy/cover are inactive. Random cover uses `Assets/Combat/Cover.prefab`: its 1 × 2 solid box matches the sprite (bottom-pivot offset Y = 1), on `LowObstacle`, with `CoverObject` and static `YDepthSorter`. The arrow prefab excludes low cover from its obstacle mask.

1. Enter Play Mode and approach a generated cover object's west edge; adjust vertically so incoming arrows visibly cross the box.
2. Stand: arrows should damage/knock you back. Hold **Left Shift**: initial arrows should pass without damage, knockback, or despawning. A FlankBowEnemy will then reposition (BasicBowEnemy keeps firing from its angle); circle the cover to keep incoming paths protected. Use the isolated editor checks below for static geometry verification.
3. Release Shift, step beyond the 0.75-unit edge gap, or expose yourself above/below the cover: new arrows should hit again.
4. With a bow equipped, start charging while crouched: protection ends. Crouching is unavailable during charging.
5. Disable `CoverObject` or its collider during play: crouching no longer protects. Re-enable: protection returns.
6. Verify exposed-side shots, melee, multiple hurtboxes, arrows continuing into another target, tall obstacle blocking, and pooled-arrow reuse. The enemy's **Tools → Combat → Run Wedge Bow AI Checks** menu also checks hypothetical protected/flanked angles and disabled-cover behavior in an isolated physics scene.

## Gameplay TODOs

- [ ] **Temporary cover:** destructible crates/shields with visibly readable deterioration; cover buys time rather than providing permanent safety. Decide durability/damage and destruction ownership before adding health. Broken cover must stop protecting immediately.
- [x] **FlankBowEnemy flanking:** cover grace, exposed-angle scoring, body-clear routes, committed repositioning, and soft group crossfire coordination. Ordinary arrow/cover rules are unchanged. Complex encounters may need authored firing-position links; playtest/tune navigation and pressure.
- [ ] **Flush-out attacks:** selected enemies lob slow, clearly telegraphed attacks behind cover. These must bypass low cover explicitly; give the player time to leave rather than silently ignoring protection on ordinary arrows.

The encounter should establish a readable hide → volley → expose/move rhythm. If waiting indefinitely is optimal, add encounter pressure before adding more crouch mechanics.
