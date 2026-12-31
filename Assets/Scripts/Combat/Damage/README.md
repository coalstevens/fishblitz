# Damage — system map

Attack colliders deliver a `Damage` payload through defensive colliders to health implementations.

## Flow and ownership

- `ContactHitbox`: handles trigger hits, rejects invulnerable/non-hostile targets, delivers damage, applies knockback, and emits `OnHit`. Contact attacks retry on trigger stay (health owns the invulnerability interval); payload-driven projectiles only attempt hits on entry.
- `Damage`: immutable attack payload carrying amount, source faction, knockback, direction, and critical-hit flag. `KnockbackMode` selects which body is pushed.
- `Hurtbox` / `IHurtbox`: defensive collider interface and implementation. `Hurtbox` forwards to a parent `IDamageable`, reads faction from a parent `FactionMember` (otherwise Neutral), and optionally consults parent `IHurtboxEligibility` independently of body contacts. [Birds](../../Birding/README.md) use this gate for explicit hit-state policy without joining the faction/acquisition registry.
- `IDamageable`: health/vulnerability contract. Implemented by `EnemyHealth` in `../Enemies/`, [PlayerHealth](../../Player/Core/README.md), and [BreakableTarget](../../WorldObjects/README.md#breakable-practice-target). The neutral target advances one art stage per accepted hit instead of subtracting health, then permanently disables its face hurtbox at Broken.

## Wiring and change points

- Put `ContactHitbox` on the attacking trigger collider and `Hurtbox` on the receiving collider; both require a `Collider2D`. The hitbox warns in editor validation if its collider is not a trigger. Health and faction components belong on the owning actor hierarchy. At least one collider in a trigger pair needs an attached `Rigidbody2D`; use the actor's parent body for child colliders.
- Contact attacks use hitbox-authored damage and the owner's faction. Projectiles supply a complete payload at launch; returning to the pool clears that payload.
- Projectile hitboxes cache their parent `Projectile` and call `CanHitTarget` before damage, knockback, or `OnHit`. This rejects stale/inactive flight, pending landings and obstacle-blocked segments. Crouching/nearby low obstacles no longer reject hits; health vulnerability (including dive/post-hit protection) and factions still apply. Projectile entry-only behavior remains unchanged.
- Hit eligibility and explicit attack impulses: `ContactHitbox`. Target knockback uses `Collider2D.attachedRigidbody`; `KnockbackForce` is an impulse magnitude despite the legacy field name. Player/enemy force-based movement motors do not overwrite or clamp impulse velocity. Ordinary creature bumping uses solid-body collisions instead; disable scripted contact knockback to avoid double-counting. Health, invulnerability, and death consequences: the relevant `IDamageable` implementation.
- Disabled hitboxes/hurtboxes and disabled or dead health components reject damage. `FlyingChaser` owns its child attack component's enabled state: active during pursuit/fly-by, disabled while wandering, recovering, or controller-disabled. Only actual `OnHit` starts its short hit recovery; a missed fly-by uses the longer delay (see [enemy behavior](../Enemies/README.md#chaser-committed-fly-by)). Health implementations claim invulnerability before notifying health/drop subscribers, preventing reentrant hits.
- Health components stop their coroutines and clear temporary invulnerability on disable. Player health also restores any interrupted damage-flash colors. Re-enable starts a fresh health lifecycle.

## Verification in Play Mode

- Keep a contact attacker overlapping a target: one hit initially, then another after invulnerability expires, without requiring re-entry.
- Enter contact while invulnerable: damage begins when vulnerability returns. A projectile remains entry-only and does not retry while overlapping.
- Hit a lethal target through multiple colliders in one physics step: health remains zero and death runs once.
- Disable a hitbox or hurtbox component while overlapping: it deals/receives no damage. Re-enable contact: damage resumes when eligible.
- Disable/re-enable an actor during invulnerability: it is not stuck invulnerable. Interrupt a player's red flash: original sprite colors are restored.
- Turn off the attack collider's trigger flag: editor validation warns. Confirm child colliders resolve their owning body through `attachedRigidbody`.
