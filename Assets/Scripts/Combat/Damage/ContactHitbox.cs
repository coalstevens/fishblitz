using System;
using UnityEngine;

/// <summary>
/// Attack collider. Faction comes from the Damage payload when one was supplied
/// (projectiles), otherwise from the owning FactionMember (melee contact).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public class ContactHitbox : MonoBehaviour
{
    [SerializeField] private float _damage = 1f;
    [SerializeField] private KnockbackMode _knockbackMode = KnockbackMode.None;
    [SerializeField] private float _knockbackForce = 15f;
    [SerializeField] private Logger _logger = new();

    public event Action<IHurtbox> OnHit;

    private Rigidbody2D _parentRb;
    private FactionMember _ownerFaction;
    private Projectile _projectile;
    private Damage _payload;
    private bool _hasPayload;

    public float Damage => _hasPayload ? _payload.Amount : _damage;

    private void Awake()
    {
        _parentRb = GetComponentInParent<Rigidbody2D>();
        _ownerFaction = GetComponentInParent<FactionMember>();
        _projectile = GetComponentInParent<Projectile>();
    }

    /// <summary>Carries the attacker's payload through a pooled projectile.</summary>
    public void Initialize(in Damage damage)
    {
        _payload = damage;
        _hasPayload = true;
    }

    /// <summary>Must be called when a pooled object is returned, so it can't leak its last hit.</summary>
    public void ClearPayload()
    {
        _hasPayload = false;
        _payload = default;
    }

    private void OnValidate()
    {
        if (TryGetComponent<Collider2D>(out var collider) && !collider.isTrigger)
            Debug.LogWarning($"{nameof(ContactHitbox)} on {name} requires a trigger collider.", this);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryHit(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        // Contact attacks retry after invulnerability expires. Projectile payloads
        // retain entry-only behavior, including passing through invulnerable actors.
        if (!_hasPayload)
            TryHit(other);
    }

    private void TryHit(Collider2D other)
    {
        // Unity may deliver trigger messages to disabled MonoBehaviours.
        if (!isActiveAndEnabled)
            return;

        IHurtbox hurtbox = other.GetComponent<IHurtbox>();
        if (hurtbox == null)
            hurtbox = other.GetComponentInParent<IHurtbox>();

        if (hurtbox == null || !hurtbox.IsVulnerable)
            return;

        Faction attackerFaction = _hasPayload
            ? _payload.Source
            : (_ownerFaction != null ? _ownerFaction.Faction : Faction.Neutral);

        if (!Factions.AreHostile(attackerFaction, hurtbox.Faction))
            return;

        Damage damage = BuildDamage(attackerFaction, other);
        if (!damage.IsValid)
            return;

        if (_projectile != null && !_projectile.CanHitTarget(other))
            return;

        _logger.Info($"Dealt {damage.Amount} damage to {other.name}");
        hurtbox.TakeDamage(damage);
        ApplyKnockback(other, damage);
        OnHit?.Invoke(hurtbox);
    }

    private Damage BuildDamage(Faction attackerFaction, Collider2D other)
    {
        Vector2 direction = ((Vector2)other.transform.position - (Vector2)transform.position).normalized;

        if (_hasPayload)
            return _payload.Direction.sqrMagnitude > 0.0001f
                ? _payload
                : _payload.WithDirection(direction);

        return new Damage(_damage, attackerFaction, _knockbackMode, _knockbackForce, direction);
    }

    private void ApplyKnockback(Collider2D other, in Damage damage)
    {
        if (damage.KnockbackForce <= 0f || damage.Knockback == KnockbackMode.None)
            return;

        Vector2 direction = damage.Direction.sqrMagnitude > 0.0001f
            ? damage.Direction.normalized
            : ((Vector2)other.transform.position - (Vector2)transform.position).normalized;

        switch (damage.Knockback)
        {
            case KnockbackMode.KnockSelf:
                DoKnockback(_parentRb, -direction, damage.KnockbackForce);
                break;
            case KnockbackMode.KnockTarget:
                DoKnockback(GetTargetRb(other), direction, damage.KnockbackForce);
                break;
            case KnockbackMode.KnockBoth:
                DoKnockback(_parentRb, -direction, damage.KnockbackForce);
                DoKnockback(GetTargetRb(other), direction, damage.KnockbackForce);
                break;
        }
    }

    private static Rigidbody2D GetTargetRb(Collider2D other)
    {
        return other.attachedRigidbody;
    }

    private static void DoKnockback(Rigidbody2D rb, Vector2 direction, float force)
    {
        if (rb == null)
            return;

        rb.AddForce(direction * force, ForceMode2D.Impulse);
    }
}
