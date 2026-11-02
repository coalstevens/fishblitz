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
- Proximity uses the player's Rigidbody position and the collider's nearest edge, not transform-center distance or the shot's entry point. A thick obstacle does not consume the allowed gap.
- `ProtectsAgainst(shotOrigin, shotPosition, targetPosition)` separates actual arrow geometry from player proximity. Cast length is limited to distance travelled and the target's projection onto the shot direction, so cover beyond the target cannot protect it. Merely drawing a line toward the player's center is insufficient.
- Origins or target body positions inside the collider are rejected. Inactive/disabled cover, disabled colliders, and triggers do not protect. Enabled components register/unregister on enable/disable; queries ignore other physics scenes.
- Arrow path endpoints use the hit collider's transformed offset, not the sprite center. Launch resets the origin for every pooled shot; return/external disable clears flight state and payload. Straight flight only: curved/ricocheting arrows would require path history.
- Eligibility is evaluated on projectile entry, matching existing projectile damage behavior. Standing up after an arrow already entered a protected hurtbox does not retroactively hit that same overlap. Later arrows use the new posture.
- This is a hit-time geometry query, not a record of historical cover crossings. Moving/breaking cover before impact changes eligibility. Durability, flanking, and lob attacks are not implemented.

## Playtest wiring

`Assets/Scenes/TargetRange.unity` uses its existing **Cover** object at **(-17.43, 21.13)**. Its 1 × 2 solid box matches the sprite (bottom-pivot offset: Y = 1), on `LowObstacle`, with `CoverObject` and static `YDepthSorter`. Existing WedgeBowEnemy is east of it, around **(-8.19, 22.66)**. The arrow prefab already excludes low cover from its obstacle mask.

1. Enter Play Mode and stand immediately west of Cover, approximately **(-18.4, 22.1)**; adjust vertically so incoming arrows visibly cross the box.
2. Stand: arrows should damage/knock you back. Hold **Left Shift**: arrows should pass without damage, knockback, or despawning.
3. Release Shift, step beyond the 0.75-unit edge gap, or expose yourself above/below the cover: new arrows should hit again.
4. With a bow equipped, start charging while crouched: protection ends. Crouching is unavailable during charging.
5. Disable `CoverObject` or its collider during play: crouching no longer protects. Re-enable: protection returns.
6. Verify exposed-side shots, melee, multiple hurtboxes, arrows continuing into another target, tall obstacle blocking, and pooled-arrow reuse. No editor check scripts are installed.

## Gameplay TODOs

- [ ] **Temporary cover:** destructible crates/shields with visibly readable deterioration; cover buys time rather than providing permanent safety. Decide durability/damage and destruction ownership before adding health. Broken cover must stop protecting immediately.
- [ ] **Enemy flanking:** enemies reposition for an exposed firing angle instead of repeatedly shooting into protected positions. Keep ordinary arrow/cover rules reliable.
- [ ] **Flush-out attacks:** selected enemies lob slow, clearly telegraphed attacks behind cover. These must bypass low cover explicitly; give the player time to leave rather than silently ignoring protection on ordinary arrows.

The encounter should establish a readable hide → volley → expose/move rhythm. If waiting indefinitely is optimal, add encounter pressure before adding more crouch mechanics.
