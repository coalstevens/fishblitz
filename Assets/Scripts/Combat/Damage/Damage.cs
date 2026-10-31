using UnityEngine;

/// <summary>
/// Everything the defender needs to know about a hit. Built by the attacker at
/// fire time so projectile prefabs stay generic and poolable across factions.
/// </summary>
public readonly struct Damage
{
    public readonly float Amount;
    public readonly Faction Source;
    public readonly KnockbackMode Knockback;
    public readonly float KnockbackForce;
    public readonly Vector2 Direction;
    public readonly bool IsCrit;

    public Damage(
        float amount,
        Faction source,
        KnockbackMode knockback = KnockbackMode.None,
        float knockbackForce = 0f,
        Vector2 direction = default,
        bool isCrit = false)
    {
        Amount = amount;
        Source = source;
        Knockback = knockback;
        KnockbackForce = knockbackForce;
        Direction = direction;
        IsCrit = isCrit;
    }

    public bool IsValid => Amount > 0f;

    public Damage WithDirection(Vector2 direction)
        => new Damage(Amount, Source, Knockback, KnockbackForce, direction, IsCrit);
}
