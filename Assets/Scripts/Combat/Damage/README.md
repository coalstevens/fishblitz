# Damage — system map

Attack colliders deliver a `Damage` payload through defensive colliders to health implementations.

## Flow and ownership

- `ContactHitbox`: handles trigger hits, rejects invulnerable/non-hostile targets, delivers damage, applies knockback, and emits `OnHit`.
- `Damage`: immutable attack payload carrying amount, source faction, knockback, direction, and critical-hit flag. `KnockbackMode` selects which body is pushed.
- `Hurtbox` / `IHurtbox`: defensive collider interface and implementation. `Hurtbox` forwards to a parent `IDamageable` and reads faction from a parent `FactionMember`.
- `IDamageable`: health/vulnerability contract. Implemented by `EnemyHealth` in `../Enemies/` and `PlayerHealth` in `../../Player/`.

## Wiring and change points

- Put `ContactHitbox` on the attacking trigger collider and `Hurtbox` on the receiving collider; health and faction components belong on the owning actor hierarchy.
- Contact attacks use hitbox-authored damage and the owner's faction. Projectiles supply a complete payload at launch; returning to the pool clears that payload.
- Hit eligibility and physical knockback: `ContactHitbox`. Health, invulnerability, and death consequences: the relevant `IDamageable` implementation.
